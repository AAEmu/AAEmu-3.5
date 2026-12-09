using AAEmu.Commons.Utils;
using AAEmu.Commons.Utils.DB;
using AAEmu.Game.Core.Managers.World;
using AAEmu.Game.Core.Packets.G2C;
using AAEmu.Game.Models.Game;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.Housing;
using AAEmu.Game.Models.Game.World.Zones;
using AAEmu.Game.Utils.DB;

using MySql.Data.MySqlClient;

using NLog;

namespace AAEmu.Game.Core.Managers;

/// <summary>
/// Persistent territory ownership for the Dominion UI.
/// </summary>
/// <remarks>
/// A territory is keyed by its zone group. The row keeps the owning expedition, the lodestone
/// house, the tax state and the national monument; the guard-tower radii are static content
/// (<c>guard_tower_settings</c>). The siege calendar, participants and outcome are a later phase.
/// </remarks>
public class DominionManager : Singleton<DominionManager>
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    private sealed class DominionRecord
    {
        public uint ZoneGroupId;
        public uint TowerHouseId;
        public uint GuardTowerSettingId = 6;
        public uint OwnerExpeditionId;
        public long ReignStartAt;
        public long LastSiegeEndAt;
        public long LastPaidAt;
        public long LastTaxRateChangedAt;
        public long LastNationalTaxRateChangedAt;
        public int TaxRate = 50;
        public ushort NationalTaxRate = 500;
        public int CurHouseTaxMoney;
        public int CurHuntTaxMoney;
        public int PeaceTaxMoney;
        public int CurHouseTaxAaPoint;
        public int PeaceTaxAaPoint;
        public long NationalMonumentDbId;
        public float NationalMonumentX;
        public float NationalMonumentY;
        public float NationalMonumentZ;
        public uint TowerObjId;
        public float HouseX;
        public float HouseY;
        public float HouseZ;
    }

    private sealed record SiegeParticipantRecord(uint ZoneGroupId, uint ExpeditionId, uint CharacterId, bool Defense, long JoinedAt);

    private sealed record GuardTowerSetting(
        uint Id,
        uint InitialBuffId,
        uint MaxDominionBuildings,
        byte MaxGates,
        byte MaxKeeps,
        byte MaxWalls,
        short RadiusDeclare,
        ushort RadiusDominion,
        short RadiusOffenseHq,
        short RadiusSiege);

    private readonly object _sync = new();
    private readonly Dictionary<uint, DominionRecord> _records = [];
    private readonly Dictionary<uint, GuardTowerSetting> _guardSettings = [];
    private readonly Dictionary<uint, SiegePhase> _lastSiegePhases = [];
    private readonly List<SiegeParticipantRecord> _siegeParticipants = [];
    private readonly object _siegeLock = new();
    private bool _siegeTickSubscribed;
    private bool _loaded;

    /// <summary>Claims a territory for the caster's expedition. Returns false when it is already owned.</summary>
    public bool Declare(Character character, House lodestone)
    {
        if (character?.Expedition == null || lodestone == null)
            return false;

        var zone = ZoneManager.Instance.GetZoneByKey(lodestone.Transform.ZoneId);
        if (zone == null || zone.GroupId == 0)
            return false;

        DominionRecord record;
        lock (_sync)
        {
            EnsureLoadedLocked();
            if (_records.ContainsKey(zone.GroupId))
                return false;

            var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            record = new DominionRecord
            {
                ZoneGroupId = zone.GroupId,
                TowerHouseId = lodestone.Id,
                TowerObjId = lodestone.ObjId,
                OwnerExpeditionId = (uint)character.Expedition.Id,
                ReignStartAt = now,
                LastSiegeEndAt = now,
                LastPaidAt = now,
                LastTaxRateChangedAt = now,
                LastNationalTaxRateChangedAt = now,
                HouseX = lodestone.Transform.World.Position.X,
                HouseY = lodestone.Transform.World.Position.Y,
                HouseZ = lodestone.Transform.World.Position.Z
            };
            _records[zone.GroupId] = record;
            SaveLocked(record);
        }

        Broadcast(record);
        Logger.Info("Dominion: expedition {0} claimed zone group {1} (house {2})",
            record.OwnerExpeditionId, record.ZoneGroupId, record.TowerHouseId);
        return true;
    }

    /// <summary>Sends every persisted territory to one character.</summary>
    public void SendTo(Character character)
    {
        if (character == null)
            return;

        List<DominionRecord> snapshot;
        lock (_sync)
        {
            EnsureLoadedLocked();
            snapshot = _records.Values.ToList();
        }

        foreach (var record in snapshot)
            character.SendPacket(new SCDominionDataPacket(BuildData(record), false, true));

        foreach (var schedule in ZoneManager.Instance.GetSiegeZones())
        {
            var (phase, until) = SiegePhaseRules.GetPhase(schedule, DateTime.UtcNow);
            character.SendPacket(BuildSiegeState(schedule, phase, until));
        }

        List<SiegeParticipantRecord> participants;
        lock (_siegeLock)
            participants = _siegeParticipants.ToList();
        foreach (var participant in participants)
            character.SendPacket(new SCSiegeMemberPacket((ushort)participant.ZoneGroupId,
                participant.ExpeditionId, participant.CharacterId, true));
    }

    /// <summary>
    /// Adds the character's expedition to a siege roster. The owner expedition is the defense;
    /// every other expedition joins as offense. The declaration window is the calendar's
    /// Declare phase.
    /// </summary>
    public bool JoinSiege(Character character, uint zoneGroupId, bool defense)
    {
        if (character?.Expedition == null)
            return false;

        var schedule = ZoneManager.Instance.GetSiegeZone(zoneGroupId);
        if (schedule == null)
            return false;

        var (phase, _) = SiegePhaseRules.GetPhase(schedule, DateTime.UtcNow);
        if (phase != SiegePhase.Declare)
            return false;

        var expeditionId = (uint)character.Expedition.Id;
        var characterId = character.Id;

        SiegeParticipantRecord record;
        lock (_sync)
        {
            EnsureLoadedLocked();
            if (_siegeParticipants.Any(p => p.ZoneGroupId == zoneGroupId && p.CharacterId == characterId))
                return false;

            // The territory owner defends; every other expedition attacks.
            var isDefense = _records.TryGetValue(zoneGroupId, out var territory) &&
                            territory.OwnerExpeditionId == expeditionId;

            record = new SiegeParticipantRecord(zoneGroupId, expeditionId, characterId, isDefense,
                DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            _siegeParticipants.Add(record);
            SaveSiegeParticipantLocked(record);
        }

        WorldManager.Instance.BroadcastPacketToServer(
            new SCSiegeMemberPacket((ushort)zoneGroupId, expeditionId, characterId, true));

        if (!record.Defense)
        {
            var position = character.Transform.World.Position;
            WorldManager.Instance.BroadcastPacketToServer(
                new SCSiegeDeclaredPacket((ushort)zoneGroupId, new DominionUnkData
                {
                    Id = expeditionId,
                    ObjId = character.ObjId,
                    X = position.X,
                    Y = position.Y,
                    Z = position.Z,
                    UnkIds = []
                }));
        }

        Logger.Info("Siege: character {0} (expedition {1}) joined zone group {2} ({3})",
            characterId, expeditionId, zoneGroupId, record.Defense ? "defense" : "offense");
        return true;
    }

    public IReadOnlyList<(uint ZoneGroupId, uint ExpeditionId, uint CharacterId, bool Defense)> GetSiegeParticipants(
        uint zoneGroupId)
    {
        lock (_siegeLock)
        {
            return _siegeParticipants
                .Where(p => p.ZoneGroupId == zoneGroupId)
                .Select(p => (p.ZoneGroupId, p.ExpeditionId, p.CharacterId, p.Defense))
                .ToList();
        }
    }

    /// <summary>Changes the territory tax rate. Only the owning expedition may do this.</summary>
    public bool SetTaxRate(Character character, ushort zoneGroupId, int taxRate)
    {
        if (character?.Expedition == null)
            return false;

        DominionRecord record;
        lock (_sync)
        {
            EnsureLoadedLocked();
            if (!_records.TryGetValue(zoneGroupId, out record))
                return false;
            if (record.OwnerExpeditionId != (uint)character.Expedition.Id)
                return false;

            record.TaxRate = Math.Clamp(taxRate, 0, 1000);
            record.LastTaxRateChangedAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            SaveLocked(record);
        }

        Broadcast(record);
        return true;
    }

    /// <summary>Changes the tax rate without the ownership check (GM surface).</summary>
    public bool SetTaxRateAdmin(uint zoneGroupId, int taxRate)
    {
        DominionRecord record;
        lock (_sync)
        {
            EnsureLoadedLocked();
            if (!_records.TryGetValue(zoneGroupId, out record))
                return false;

            record.TaxRate = Math.Clamp(taxRate, 0, 1000);
            record.LastTaxRateChangedAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            SaveLocked(record);
        }

        Broadcast(record);
        return true;
    }

    /// <summary>All persisted territories, for the GM surface and the Web API.</summary>
    public IReadOnlyList<(uint ZoneGroupId, uint OwnerExpeditionId, uint TowerHouseId, int TaxRate, int NationalTaxRate)> Snapshot()
    {
        lock (_sync)
        {
            EnsureLoadedLocked();
            return _records.Values
                .Select(record => (record.ZoneGroupId, record.OwnerExpeditionId, record.TowerHouseId,
                    record.TaxRate, (int)record.NationalTaxRate))
                .ToList();
        }
    }

    private void Broadcast(DominionRecord record) =>
        WorldManager.Instance.BroadcastPacketToServer(
            new SCDominionDataPacket(BuildData(record), true, true));

    private DominionData BuildData(DominionRecord record)
    {
        var setting = _guardSettings.GetValueOrDefault(record.GuardTowerSettingId)
                      ?? _guardSettings.GetValueOrDefault(6u)
                      ?? new GuardTowerSetting(6, 4771, 35, 1, 1, 50, 250, 110, 100, 250);

        return new DominionData
        {
            ZoneId = (ushort)record.ZoneGroupId,
            ExpeditionId = record.OwnerExpeditionId,
            House = record.TowerHouseId,
            TaxRate = record.TaxRate,
            X = record.HouseX,
            Y = record.HouseY,
            Z = record.HouseZ,
            CurHouseTaxMoney = record.CurHouseTaxMoney,
            CurHuntTaxMoney = record.CurHuntTaxMoney,
            PeaceTaxMoney = record.PeaceTaxMoney,
            CurHouseTaxAaPoint = record.CurHouseTaxAaPoint,
            PeaceTaxAaPoint = record.PeaceTaxAaPoint,
            LastPaidTime = FromUnix(record.LastPaidAt),
            LastSiegeEndTime = FromUnix(record.LastSiegeEndAt),
            ReignStartTime = FromUnix(record.ReignStartAt),
            LastTaxRateChangedTime = FromUnix(record.LastTaxRateChangedAt),
            LastNationalTaxRateChagedTime = FromUnix(record.LastNationalTaxRateChangedAt),
            NationalTaxRate = record.NationalTaxRate,
            NationalMonumentDbId = record.NationalMonumentDbId,
            NationalMonumentX = record.NationalMonumentX,
            NationalMonumentY = record.NationalMonumentY,
            NationalMonumentZ = record.NationalMonumentZ,
            ObjId = record.TowerObjId,
            TerritoryData = new DominionTerritoryData
            {
                Id = setting.Id,
                Id2 = setting.InitialBuffId,
                MaxDominionBuildings = setting.MaxDominionBuildings,
                MaxGates = setting.MaxGates,
                MaxKeeps = setting.MaxKeeps,
                MaxWalls = setting.MaxWalls,
                RadiusDeclare = setting.RadiusDeclare,
                RadiusDominion = setting.RadiusDominion,
                RadiusOffenseHq = setting.RadiusOffenseHq,
                RadiusSiege = setting.RadiusSiege
            },
            SiegeTimers = new DominionSiegeTimers
            {
                Durations = [0, 0, 0, 0, 0],
                Started = DateTime.MinValue,
                Fixed = DateTime.MinValue,
                Bdm = 0,
                SiegePeriod = 0,
                UnkData = new DominionUnkData { UnkIds = [] },
                Unk2Data = new DominionUnkData { UnkIds = [] }
            },
            NonPvPStart = DateTime.UtcNow,
            NonPvPDuration = 0
        };
    }

    private static DateTime FromUnix(long seconds) =>
        seconds <= 0 ? DateTime.MinValue : DateTimeOffset.FromUnixTimeSeconds(seconds).UtcDateTime;

    private DominionTerritoryData BuildTerritory(uint zoneGroupId)
    {
        var settingId = _records.TryGetValue(zoneGroupId, out var record) ? record.GuardTowerSettingId : 6u;
        var setting = _guardSettings.GetValueOrDefault(settingId)
                      ?? _guardSettings.GetValueOrDefault(6u)
                      ?? new GuardTowerSetting(6, 4771, 35, 1, 1, 50, 250, 110, 100, 250);

        return new DominionTerritoryData
        {
            Id = setting.Id,
            Id2 = setting.InitialBuffId,
            MaxDominionBuildings = setting.MaxDominionBuildings,
            MaxGates = setting.MaxGates,
            MaxKeeps = setting.MaxKeeps,
            MaxWalls = setting.MaxWalls,
            RadiusDeclare = setting.RadiusDeclare,
            RadiusDominion = setting.RadiusDominion,
            RadiusOffenseHq = setting.RadiusOffenseHq,
            RadiusSiege = setting.RadiusSiege
        };
    }

    private SCSiegeStatePacket BuildSiegeState(SiegeSchedule schedule, SiegePhase phase, DateTime until)
    {
        var timers = new DominionSiegeTimers
        {
            Durations = [0, 0, 0, 0, 0],
            Started = DateTime.UtcNow,
            Fixed = until == DateTime.MaxValue ? DateTime.MinValue : until,
            Bdm = 0,
            SiegePeriod = (byte)phase,
            UnkData = new DominionUnkData { UnkIds = [] },
            Unk2Data = new DominionUnkData { UnkIds = [] }
        };

        return new SCSiegeStatePacket(
            (ushort)schedule.ZoneGroupId,
            BuildTerritory(schedule.ZoneGroupId),
            timers,
            (uint)phase,
            until == DateTime.MaxValue ? null : until);
    }

    /// <summary>Broadcasts the siege phase on a calendar edge (server-side state only for now).</summary>
    private void SiegeTick(TimeSpan delta)
    {
        foreach (var schedule in ZoneManager.Instance.GetSiegeZones())
        {
            var (phase, until) = SiegePhaseRules.GetPhase(schedule, DateTime.UtcNow);
            bool changed;
            lock (_siegeLock)
            {
                changed = !_lastSiegePhases.TryGetValue(schedule.ZoneGroupId, out var previous) ||
                          previous != phase;
                _lastSiegePhases[schedule.ZoneGroupId] = phase;
            }

            if (!changed)
                continue;

            WorldManager.Instance.BroadcastPacketToServer(BuildSiegeState(schedule, phase, until));
            Logger.Info("Siege: zone group {0} entered phase {1} (until {2})",
                schedule.ZoneGroupId, phase, until);
        }
    }

    private void EnsureLoadedLocked()
    {
        if (_loaded)
            return;

        _loaded = true;
        LoadGuardTowerSettingsLocked();
        try
        {
            using var connection = MySQL.CreateConnection();
            using var command = connection.CreateCommand();
            command.CommandText =
                "SELECT * FROM dominions";
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                var record = new DominionRecord
                {
                    ZoneGroupId = reader.GetUInt32("zone_group_id"),
                    TowerHouseId = reader.GetUInt32("tower_house_id"),
                    GuardTowerSettingId = reader.GetUInt32("guard_tower_setting_id"),
                    OwnerExpeditionId = reader.GetUInt32("owner_expedition_id"),
                    ReignStartAt = reader.GetInt64("reign_start_at"),
                    LastSiegeEndAt = reader.GetInt64("last_siege_end_at"),
                    LastPaidAt = reader.GetInt64("last_paid_at"),
                    LastTaxRateChangedAt = reader.GetInt64("last_tax_rate_changed_at"),
                    LastNationalTaxRateChangedAt = reader.GetInt64("last_national_tax_rate_changed_at"),
                    TaxRate = reader.GetInt32("tax_rate"),
                    NationalTaxRate = reader.GetUInt16("national_tax_rate"),
                    CurHouseTaxMoney = reader.GetInt32("cur_house_tax_money"),
                    CurHuntTaxMoney = reader.GetInt32("cur_hunt_tax_money"),
                    PeaceTaxMoney = reader.GetInt32("peace_tax_money"),
                    CurHouseTaxAaPoint = reader.GetInt32("cur_house_tax_aa_point"),
                    PeaceTaxAaPoint = reader.GetInt32("peace_tax_aa_point"),
                    NationalMonumentDbId = reader.GetInt64("national_monument_db_id"),
                    NationalMonumentX = reader.GetFloat("national_monument_x"),
                    NationalMonumentY = reader.GetFloat("national_monument_y"),
                    NationalMonumentZ = reader.GetFloat("national_monument_z"),
                    TowerObjId = reader.GetUInt32("tower_obj_id"),
                    HouseX = reader.GetFloat("house_x"),
                    HouseY = reader.GetFloat("house_y"),
                    HouseZ = reader.GetFloat("house_z")
                };
                _records[record.ZoneGroupId] = record;
            }
        }
        catch (Exception exception)
        {
            // A database without the update keeps territories in memory for this run.
            Logger.Error(exception, "Dominion: failed to load territories");
        }

        LoadSiegeParticipantsLocked();

        if (!_siegeTickSubscribed)
        {
            _siegeTickSubscribed = true;
            TickManager.Instance.OnTick.Subscribe(SiegeTick, TimeSpan.FromSeconds(30), true);
        }
    }

    private void LoadSiegeParticipantsLocked()
    {
        _siegeParticipants.Clear();
        try
        {
            using var connection = MySQL.CreateConnection();
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT * FROM dominion_siege_participants";
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                _siegeParticipants.Add(new SiegeParticipantRecord(
                    reader.GetUInt32("zone_group_id"),
                    reader.GetUInt32("expedition_id"),
                    reader.GetUInt32("character_id"),
                    reader.GetInt32("side") != 0,
                    reader.GetInt64("joined_at")));
            }
        }
        catch (Exception exception)
        {
            Logger.Error(exception, "Dominion: failed to load siege participants");
        }
    }

    private void SaveSiegeParticipantLocked(SiegeParticipantRecord record)
    {
        try
        {
            using var connection = MySQL.CreateConnection();
            using var command = connection.CreateCommand();
            command.CommandText =
                "REPLACE INTO dominion_siege_participants (`zone_group_id`, `character_id`, `expedition_id`, `side`, `joined_at`) " +
                "VALUES (@zone, @character, @expedition, @side, @joined)";
            command.Parameters.AddWithValue("@zone", record.ZoneGroupId);
            command.Parameters.AddWithValue("@character", record.CharacterId);
            command.Parameters.AddWithValue("@expedition", record.ExpeditionId);
            command.Parameters.AddWithValue("@side", record.Defense ? 1 : 0);
            command.Parameters.AddWithValue("@joined", record.JoinedAt);
            command.ExecuteNonQuery();
        }
        catch (Exception exception)
        {
            Logger.Error(exception, "Dominion: failed to save siege participant {0}/{1}",
                record.ZoneGroupId, record.ExpeditionId);
        }
    }

    private void LoadGuardTowerSettingsLocked()
    {
        try
        {
            using var connection = SQLite.CreateConnection();
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT * FROM guard_tower_settings";
            using var reader = new SQLiteWrapperReader(command.ExecuteReader());
            while (reader.Read())
            {
                var setting = new GuardTowerSetting(
                    reader.GetUInt32("id"),
                    reader.GetUInt32("initial_buff_id", 0),
                    reader.GetUInt32("max_dominion_buildings", 35),
                    (byte)reader.GetInt32("max_gates", 1),
                    (byte)reader.GetInt32("max_keeps", 1),
                    (byte)reader.GetInt32("max_walls", 50),
                    (short)reader.GetInt32("radius_declare", 250),
                    (ushort)reader.GetInt32("radius_dominion", 110),
                    (short)reader.GetInt32("radius_offense_hq", 100),
                    (short)reader.GetInt32("radius_siege", 250));
                _guardSettings[setting.Id] = setting;
            }
        }
        catch (Exception exception)
        {
            Logger.Warn(exception, "Dominion: guard_tower_settings could not be read; using defaults");
        }
    }

    private void SaveLocked(DominionRecord record)
    {
        try
        {
            using var connection = MySQL.CreateConnection();
            using var command = connection.CreateCommand();
            command.CommandText =
                "REPLACE INTO dominions (`zone_group_id`, `tower_house_id`, `guard_tower_setting_id`, " +
                "`owner_expedition_id`, `reign_start_at`, `last_siege_end_at`, `last_paid_at`, " +
                "`last_tax_rate_changed_at`, `last_national_tax_rate_changed_at`, `tax_rate`, " +
                "`national_tax_rate`, `cur_house_tax_money`, `cur_hunt_tax_money`, `peace_tax_money`, " +
                "`cur_house_tax_aa_point`, `peace_tax_aa_point`, `national_monument_db_id`, " +
                "`national_monument_x`, `national_monument_y`, `national_monument_z`, `tower_obj_id`, " +
                "`house_x`, `house_y`, `house_z`) VALUES (" +
                "@zone, @tower, @guard, @owner, @reign, @siegeEnd, @paid, @taxChanged, @nationalChanged, " +
                "@tax, @nationalTax, @houseTax, @huntTax, @peaceTax, @houseAa, @peaceAa, @monumentId, " +
                "@monumentX, @monumentY, @monumentZ, @objId, @x, @y, @z)";
            command.Parameters.AddWithValue("@zone", record.ZoneGroupId);
            command.Parameters.AddWithValue("@tower", record.TowerHouseId);
            command.Parameters.AddWithValue("@guard", record.GuardTowerSettingId);
            command.Parameters.AddWithValue("@owner", record.OwnerExpeditionId);
            command.Parameters.AddWithValue("@reign", record.ReignStartAt);
            command.Parameters.AddWithValue("@siegeEnd", record.LastSiegeEndAt);
            command.Parameters.AddWithValue("@paid", record.LastPaidAt);
            command.Parameters.AddWithValue("@taxChanged", record.LastTaxRateChangedAt);
            command.Parameters.AddWithValue("@nationalChanged", record.LastNationalTaxRateChangedAt);
            command.Parameters.AddWithValue("@tax", record.TaxRate);
            command.Parameters.AddWithValue("@nationalTax", record.NationalTaxRate);
            command.Parameters.AddWithValue("@houseTax", record.CurHouseTaxMoney);
            command.Parameters.AddWithValue("@huntTax", record.CurHuntTaxMoney);
            command.Parameters.AddWithValue("@peaceTax", record.PeaceTaxMoney);
            command.Parameters.AddWithValue("@houseAa", record.CurHouseTaxAaPoint);
            command.Parameters.AddWithValue("@peaceAa", record.PeaceTaxAaPoint);
            command.Parameters.AddWithValue("@monumentId", record.NationalMonumentDbId);
            command.Parameters.AddWithValue("@monumentX", record.NationalMonumentX);
            command.Parameters.AddWithValue("@monumentY", record.NationalMonumentY);
            command.Parameters.AddWithValue("@monumentZ", record.NationalMonumentZ);
            command.Parameters.AddWithValue("@objId", record.TowerObjId);
            command.Parameters.AddWithValue("@x", record.HouseX);
            command.Parameters.AddWithValue("@y", record.HouseY);
            command.Parameters.AddWithValue("@z", record.HouseZ);
            command.ExecuteNonQuery();
        }
        catch (Exception exception)
        {
            Logger.Error(exception, "Dominion: failed to save zone group {0}", record.ZoneGroupId);
        }
    }
}
