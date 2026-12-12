using AAEmu.Commons.Utils;
using AAEmu.Commons.Utils.DB;
using AAEmu.Game.Core.Managers.UnitManagers;
using AAEmu.Game.Core.Managers.World;
using AAEmu.Game.Core.Packets.G2C;
using AAEmu.Game.Models;
using AAEmu.Game.Models.Game;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.DoodadObj;
using AAEmu.Game.Models.Game.Housing;
using AAEmu.Game.Models.Game.Items;
using AAEmu.Game.Models.Game.Items.Actions;
using AAEmu.Game.Models.Game.Mails;
using AAEmu.Game.Models.Game.World.Zones;
using AAEmu.Game.Utils.DB;

using MySql.Data.MySqlClient;

using NLog;

namespace AAEmu.Game.Core.Managers;

/// <summary>Outcome of collecting the property treasury of a territory.</summary>
public enum DominionCollectResult
{
    Success,
    NotFound,
    NotOwner,
    NothingToCollect,
    MailFailed
}

/// <summary>Outcome of a national tax-rate change.</summary>
public enum DominionNationalTaxChangeResult
{
    Success,
    InvalidRate,
    NotOwner,
    ChangeLater,
    NotFound
}

/// <summary>Outcome of a national monument placement.</summary>
public enum DominionMonumentResult
{
    Success,
    NoPermission,
    NotFound,
    AlreadyExists,
    DuringSiege,
    OutOfRange,
    NoTemplate,
    Failed
}

/// <summary>Authority and revenue of one property-tax payment inside a dominion.</summary>
public readonly record struct DominionPropertyTaxAssessment(bool HasAuthority, uint ZoneGroupId, int TaxRate, int Revenue);

/// <summary>
/// Persistent territory ownership for the Dominion UI.
/// </summary>
/// <remarks>
/// A territory is keyed by its zone group. The row keeps the owning expedition, the lodestone
/// house, the tax state and the national monument; the guard-tower radii are static content
/// (<c>guard_tower_settings</c>). The siege calendar, participants and HQ are implemented here;
/// winner selection and outcome credit still need an evidenced 3.5 capture.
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

    private sealed class HeadquartersRecord
    {
        public uint ZoneGroupId;
        public bool Defense;
        public uint TemplateId;
        public uint ObjId;
        public uint WorldId;
        public float X;
        public float Y;
        public float Z;
        public long BoundAt;
    }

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
    private readonly Dictionary<uint, long> _lastSiegeCycles = [];
    private readonly Dictionary<uint, long> _reinforcedSiegeCycle = [];
    private readonly Dictionary<(uint ZoneGroupId, uint CharacterId), bool> _siegeSeals = [];
    private readonly Dictionary<(uint ZoneGroupId, bool Defense), HeadquartersRecord> _headquarters = [];
    private readonly List<SiegeParticipantRecord> _siegeParticipants = [];
    private readonly object _siegeLock = new();
    private bool _siegeTickSubscribed;
    private bool _loaded;

    /// <summary>Rows of <c>siege_settings</c> cover 0..=10 held dominions.</summary>
    private const uint MaxSiegeSettingCastles = 10;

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

        var territories = snapshot.ToDictionary(record => record.ZoneGroupId);
        foreach (var schedule in ZoneManager.Instance.GetSiegeZones())
        {
            var (phase, _) = SiegePhaseRules.GetPhase(schedule, DateTime.UtcNow);
            territories.TryGetValue(schedule.ZoneGroupId, out var territory);
            character.SendPacket(BuildSiegeState(schedule, phase, territory));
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

        uint ownerExpeditionId;
        lock (_sync)
        {
            EnsureLoadedLocked();
            ownerExpeditionId = _records.TryGetValue(zoneGroupId, out var territory)
                ? territory.OwnerExpeditionId
                : 0;
        }

        // The territory owner defends; every other expedition attacks.
        var isDefense = ownerExpeditionId != 0 && ownerExpeditionId == expeditionId;
        var limits = GetSiegeLimits(ownerExpeditionId);
        var cap = isDefense ? limits.DefenderCap(false) : limits.AttackerCap;

        SiegeParticipantRecord record;
        lock (_siegeLock)
        {
            if (_siegeParticipants.Any(p => p.ZoneGroupId == zoneGroupId && p.CharacterId == characterId))
                return false;

            var sideCount = _siegeParticipants.Count(p =>
                p.ZoneGroupId == zoneGroupId && p.Defense == isDefense);
            if (sideCount >= cap)
            {
                Logger.Info("Siege: zone group {0} {1} roster is full ({2})",
                    zoneGroupId, isDefense ? "defense" : "offense", cap);
                return false;
            }

            record = new SiegeParticipantRecord(zoneGroupId, expeditionId, characterId, isDefense,
                DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            _siegeParticipants.Add(record);
            SaveSiegeParticipantLocked(record);
        }

        WorldManager.Instance.BroadcastPacketToServer(
            new SCSiegeMemberPacket((ushort)zoneGroupId, expeditionId, characterId, true));

        if (!record.Defense)
        {
            List<SiegeParticipantRecord> offense;
            lock (_siegeLock)
            {
                offense = _siegeParticipants
                    .Where(p => p.ZoneGroupId == zoneGroupId && !p.Defense &&
                                p.ExpeditionId == expeditionId)
                    .ToList();
            }

            WorldManager.Instance.BroadcastPacketToServer(
                new SCSiegeDeclaredPacket((ushort)zoneGroupId,
                    BuildAttackerTeam(zoneGroupId, expeditionId, offense, limits)));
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

    /// <summary>
    /// Roster caps of the defending expedition, selected by the number of dominions it holds.
    /// Falls back to the native 100-character capacity without a row or a defender.
    /// </summary>
    public SiegeRosterLimits GetSiegeLimits(uint defenderExpeditionId)
    {
        if (defenderExpeditionId == 0)
            return SiegeRosterLimits.Native;

        uint held;
        lock (_sync)
        {
            EnsureLoadedLocked();
            held = (uint)_records.Values.Count(record =>
                record.OwnerExpeditionId == defenderExpeditionId);
        }

        var setting = ZoneManager.Instance.GetSiegeSetting(Math.Min(held, MaxSiegeSettingCastles));
        return setting == null ? SiegeRosterLimits.Native : SiegeRosterLimits.FromSetting(setting);
    }

    /// <summary>
    /// The <c>siege_items</c> gate: true when the authored row refuses this use right now.
    /// Unlisted items are never refused; a zone without a siege schedule uses the
    /// <c>outside_siege_zone</c> flag.
    /// </summary>
    public bool IsSiegeItemRefused(Character character, uint itemTemplateId)
    {
        var item = ZoneManager.Instance.GetSiegeItem(itemTemplateId);
        if (item == null || character?.Transform == null)
            return false;

        var zone = ZoneManager.Instance.GetZoneByKey(character.Transform.ZoneId);
        var schedule = zone == null ? null : ZoneManager.Instance.GetSiegeZone(zone.GroupId);
        if (schedule == null)
            return !item.OutsideSiegeZone;

        DominionRecord territory = null;
        short radiusSiege = 250;
        short radiusOffenseHq = 100;
        lock (_sync)
        {
            EnsureLoadedLocked();
            if (_records.TryGetValue(zone.GroupId, out territory))
            {
                var setting = _guardSettings.GetValueOrDefault(territory.GuardTowerSettingId)
                              ?? _guardSettings.GetValueOrDefault(6u);
                if (setting != null)
                {
                    radiusSiege = setting.RadiusSiege;
                    radiusOffenseHq = setting.RadiusOffenseHq;
                }
            }
        }

        if (territory == null)
        {
            // The calendar describes the zone but no expedition owns it: no dominion.
            return !SiegeItemRules.Allows(item,
                new SiegeItemSituation(false, 0, false, false, false));
        }

        var (phase, _) = SiegePhaseRules.GetPhase(schedule, DateTime.UtcNow);
        var situation = new SiegeItemSituation(
            false,
            SiegePhaseRules.ToWirePeriod(phase, true),
            false,
            false,
            false);

        if (phase is SiegePhase.Warmup or SiegePhase.Siege)
        {
            var position = character.Transform.World.Position;
            var dx = (double)position.X - territory.HouseX;
            var dy = (double)position.Y - territory.HouseY;
            var distanceToTower = dx * dx + dy * dy;

            var offenseHq = GetHeadquarters(zone.GroupId, false);
            var insideOffenseHq = false;
            if (offenseHq != null)
            {
                var hx = (double)position.X - offenseHq.X;
                var hy = (double)position.Y - offenseHq.Y;
                insideOffenseHq = hx * hx + hy * hy <= (double)radiusOffenseHq * radiusOffenseHq;
            }

            situation = situation with
            {
                InsideSiegeArea = distanceToTower <= (double)radiusSiege * radiusSiege,
                InsideDefenseHq = distanceToTower <= (double)radiusOffenseHq * radiusOffenseHq,
                InsideOffenseHq = insideOffenseHq
            };
        }

        return !SiegeItemRules.Allows(item, situation);
    }

    /// <summary>
    /// Binds the declaration camp doodad as the offense headquarters and refreshes the
    /// declared team. The caller has already accepted the character into the roster.
    /// </summary>
    public bool BindOffenseHeadquarters(Character character, uint zoneGroupId, Doodad doodad)
    {
        if (character?.Expedition == null || doodad?.Transform == null)
            return false;

        var zone = ZoneManager.Instance.GetZoneByKey(doodad.Transform.ZoneId);
        if (zone == null || zone.GroupId != zoneGroupId)
            return false;

        var expeditionId = (uint)character.Expedition.Id;
        lock (_siegeLock)
        {
            if (!_siegeParticipants.Any(p =>
                    p.ZoneGroupId == zoneGroupId && p.CharacterId == character.Id &&
                    p.ExpeditionId == expeditionId))
                return false;
        }

        var position = doodad.Transform.World.Position;
        var record = new HeadquartersRecord
        {
            ZoneGroupId = zoneGroupId,
            Defense = false,
            TemplateId = doodad.TemplateId,
            ObjId = doodad.ObjId,
            WorldId = doodad.Transform.WorldId,
            X = position.X,
            Y = position.Y,
            Z = position.Z,
            BoundAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds()
        };

        uint ownerExpeditionId;
        lock (_sync)
        {
            EnsureLoadedLocked();
            ownerExpeditionId = _records.TryGetValue(zoneGroupId, out var territory)
                ? territory.OwnerExpeditionId
                : 0;
            _headquarters[(zoneGroupId, false)] = record;
            SaveHeadquartersLocked(record);
        }

        List<SiegeParticipantRecord> offense;
        lock (_siegeLock)
        {
            offense = _siegeParticipants
                .Where(p => p.ZoneGroupId == zoneGroupId && !p.Defense &&
                            p.ExpeditionId == expeditionId)
                .ToList();
        }

        var limits = GetSiegeLimits(ownerExpeditionId);
        WorldManager.Instance.BroadcastPacketToServer(
            new SCSiegeDeclaredPacket((ushort)zoneGroupId,
                BuildAttackerTeam(zoneGroupId, expeditionId, offense, limits)));

        Logger.Info("Siege: zone group {0} offense headquarters bound to doodad {1}",
            zoneGroupId, doodad.ObjId);
        return true;
    }

    /// <summary>
    /// The live headquarters binding. The doodad obj id is runtime-only, so after a restart the
    /// persisted template and position are matched against the loaded world.
    /// </summary>
    private HeadquartersRecord GetHeadquarters(uint zoneGroupId, bool defense)
    {
        HeadquartersRecord record;
        lock (_sync)
        {
            EnsureLoadedLocked();
            if (!_headquarters.TryGetValue((zoneGroupId, defense), out record))
                return null;
        }

        var doodads = WorldManager.Instance.GetAllDoodadsFromWorld(record.WorldId);
        var live = doodads.FirstOrDefault(doodad => doodad.ObjId == record.ObjId);
        if (live == null)
        {
            live = doodads.FirstOrDefault(doodad => IsSameHeadquarters(doodad, record));
            if (live == null)
                return null;

            record.ObjId = live.ObjId;
            lock (_sync)
                SaveHeadquartersLocked(record);
        }

        return record;
    }

    private bool IsSameHeadquarters(Doodad doodad, HeadquartersRecord record)
    {
        if (doodad.TemplateId != record.TemplateId || doodad.Transform == null)
            return false;

        var position = doodad.Transform.World.Position;
        var dx = (double)position.X - record.X;
        var dy = (double)position.Y - record.Y;
        var dz = (double)position.Z - record.Z;
        var radius = Math.Max(0f, AppConfiguration.Instance.Dominion?.HeadquartersBindRadius ?? 5f);
        return dx * dx + dy * dy + dz * dz <= (double)radius * radius;
    }

    /// <summary>
    /// The current headquarters of one side: the bound offense camp or the defense lodestone.
    /// </summary>
    public SiegeHeadquarters? GetSiegeHeadquarters(uint zoneGroupId, bool defense)
    {
        if (defense)
        {
            DominionRecord territory;
            lock (_sync)
            {
                EnsureLoadedLocked();
                _records.TryGetValue(zoneGroupId, out territory);
            }

            if (territory == null || territory.OwnerExpeditionId == 0)
                return null;

            return new SiegeHeadquarters(territory.TowerObjId,
                territory.HouseX, territory.HouseY, territory.HouseZ);
        }

        var hq = GetHeadquarters(zoneGroupId, false);
        return hq == null ? null : new SiegeHeadquarters(hq.ObjId, hq.X, hq.Y, hq.Z);
    }

    /// <summary>True when the character is enlisted on the requested side of this siege.</summary>
    public bool IsSiegeParticipantOnSide(Character character, uint zoneGroupId, bool defense)
    {
        if (character?.Expedition == null)
            return false;

        var expeditionId = (uint)character.Expedition.Id;
        lock (_siegeLock)
        {
            return _siegeParticipants.Any(p =>
                p.ZoneGroupId == zoneGroupId && p.CharacterId == character.Id &&
                p.Defense == defense && p.ExpeditionId == expeditionId);
        }
    }

    /// <summary>
    /// Spawns the defense headquarters at the configured lodestone offset when a declared
    /// siege reaches the warmup. A zero offset keeps the reference default: no spawn.
    /// </summary>
    private void EnsureDefenseHeadquarters(DominionRecord territory)
    {
        if (territory == null || territory.OwnerExpeditionId == 0)
            return;

        var config = AppConfiguration.Instance.Dominion;
        var offset = config?.DefenseHqOffset;
        if (offset == null || offset.Length < 3 ||
            (offset[0] == 0f && offset[1] == 0f && offset[2] == 0f))
            return;

        if (GetHeadquarters(territory.ZoneGroupId, true) != null)
            return;

        var house = HousingManager.Instance.GetHouseById(territory.TowerHouseId);
        if (house?.ParentWorld == null)
            return;

        var templateId = config.DefenseHqTemplateId != 0 ? config.DefenseHqTemplateId : 3410;
        var doodad = DoodadManager.Instance.Create(house.ParentWorld, 0, templateId);
        if (doodad == null)
        {
            Logger.Warn("Siege: defense HQ template {0} is missing", templateId);
            return;
        }

        var x = territory.HouseX + offset[0];
        var y = territory.HouseY + offset[1];
        var z = territory.HouseZ + offset[2];
        doodad.Transform.Local.SetPosition(x, y, z);
        doodad.Transform.ZoneId = WorldManager.Instance.GetZoneId(house.ParentWorld.Template, x, y);
        doodad.InitDoodad();
        doodad.Spawn();

        var record = new HeadquartersRecord
        {
            ZoneGroupId = territory.ZoneGroupId,
            Defense = true,
            TemplateId = templateId,
            ObjId = doodad.ObjId,
            WorldId = house.Transform.WorldId,
            X = x,
            Y = y,
            Z = z,
            BoundAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds()
        };

        lock (_sync)
        {
            _headquarters[(territory.ZoneGroupId, true)] = record;
            SaveHeadquartersLocked(record);
        }

        Logger.Info("Siege: defense headquarters spawned for zone group {0} at {1},{2},{3}",
            territory.ZoneGroupId, x, y, z);
    }

    /// <summary>Removes a spawned defense headquarters once its cycle is over.</summary>
    private void ClearDefenseHeadquarters(uint zoneGroupId)
    {
        HeadquartersRecord record;
        lock (_sync)
        {
            EnsureLoadedLocked();
            if (!_headquarters.TryGetValue((zoneGroupId, true), out record))
                return;

            _headquarters.Remove((zoneGroupId, true));
            DeleteHeadquartersLocked(record);
        }

        var doodads = WorldManager.Instance.GetAllDoodadsFromWorld(record.WorldId);
        var live = doodads.FirstOrDefault(doodad => doodad.ObjId == record.ObjId)
                   ?? doodads.FirstOrDefault(doodad => IsSameHeadquarters(doodad, record));
        live?.Delete();
    }

    /// <summary>
    /// Clears the previous cycle's roster and offense camp so a character can enlist again next
    /// week. Called once when the weekly cycle key changes, never on the first observed cycle.
    /// </summary>
    private void ResetSiegeCycle(uint zoneGroupId)
    {
        List<SiegeParticipantRecord> removed;
        HeadquartersRecord offense;
        lock (_siegeLock)
        {
            removed = _siegeParticipants.Where(p => p.ZoneGroupId == zoneGroupId).ToList();
            foreach (var participant in removed)
                _siegeParticipants.Remove(participant);

            foreach (var key in _siegeSeals.Keys.Where(key => key.ZoneGroupId == zoneGroupId).ToList())
                _siegeSeals.Remove(key);

            _reinforcedSiegeCycle.Remove(zoneGroupId);
        }

        lock (_sync)
        {
            EnsureLoadedLocked();
            if (_headquarters.Remove((zoneGroupId, false), out offense))
                DeleteHeadquartersLocked(offense);
        }

        DeleteSiegeParticipantsLocked(zoneGroupId);
        foreach (var participant in removed)
        {
            WorldManager.Instance.BroadcastPacketToServer(
                new SCSiegeMemberPacket((ushort)zoneGroupId, participant.ExpeditionId,
                    participant.CharacterId, false));
        }
        Logger.Info("Siege: zone group {0} cycle reset, {1} roster entries cleared",
            zoneGroupId, removed.Count);
    }

    /// <summary>Changes the territory tax rate. Only the owning expedition may do this.</summary>
    public DominionTaxChangeResult SetTaxRate(Character character, ushort zoneGroupId, int taxRate)
    {
        if (character?.Expedition == null)
            return DominionTaxChangeResult.NotOwner;

        if (!DominionTaxRules.IsValidPropertyRate(taxRate))
            return DominionTaxChangeResult.InvalidRate;

        DominionRecord record;
        lock (_sync)
        {
            EnsureLoadedLocked();
            if (!_records.TryGetValue(zoneGroupId, out record))
                return DominionTaxChangeResult.NotOwner;
            if (record.OwnerExpeditionId != (uint)character.Expedition.Id)
                return DominionTaxChangeResult.NotOwner;

            var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            if (!DominionTaxRules.CanChangePropertyRate(record.LastTaxRateChangedAt, now))
                return DominionTaxChangeResult.ChangeLater;

            record.TaxRate = taxRate;
            record.LastTaxRateChangedAt = now;
            SaveLocked(record);
        }

        // Existing unpaid bills must show the new territory share before they are paid.
        HousingManager.Instance.RefreshTaxMails(zoneGroupId);
        Broadcast(record);
        return DominionTaxChangeResult.Success;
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

            record.TaxRate = DominionTaxRules.ClampPropertyRate(taxRate);
            record.LastTaxRateChangedAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            SaveLocked(record);
        }

        Broadcast(record);
        return true;
    }

    /// <summary>
    /// Sets one territory's national tax rate (0..1000, 86400 s cooldown). Only the king of the
    /// nation that owns the territory's expedition may change it.
    /// </summary>
    public DominionNationalTaxChangeResult SetNationalTaxRate(Character character, ushort zoneGroupId, int rate)
    {
        if (character == null)
            return DominionNationalTaxChangeResult.NotOwner;
        if (!DominionTaxRules.IsValidNationalRate(rate))
            return DominionNationalTaxChangeResult.InvalidRate;

        DominionRecord record;
        int previous;
        long now;
        lock (_sync)
        {
            EnsureLoadedLocked();
            if (!_records.TryGetValue(zoneGroupId, out record))
                return DominionNationalTaxChangeResult.NotFound;
            if (record.OwnerExpeditionId == 0)
                return DominionNationalTaxChangeResult.NotOwner;

            var nation = NationManager.Instance.GetNationForExpedition(record.OwnerExpeditionId);
            if (nation == null || nation.OwnerCharacterId != character.Id)
                return DominionNationalTaxChangeResult.NotOwner;

            now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            if (!DominionTaxRules.CanChangeNationalRate(record.LastNationalTaxRateChangedAt, now))
                return DominionNationalTaxChangeResult.ChangeLater;

            previous = record.NationalTaxRate;
            record.NationalTaxRate = (ushort)rate;
            record.LastNationalTaxRateChangedAt = now;
            SaveLocked(record);
        }

        WorldManager.Instance.BroadcastPacketToServer(
            new SCNationalTaxRatePacket(zoneGroupId, rate, previous, FromUnix(now)));
        Logger.Info("Dominion {0}: national tax rate {1} -> {2}", zoneGroupId, previous, rate);
        return DominionNationalTaxChangeResult.Success;
    }

    /// <summary>
    /// Places the territory's national monument (the authored <c>siege_zones.monument_doodad_id</c>)
    /// when the caller is the king of the nation that owns the territory. The statue must be
    /// within 20 m of the king, in the same zone group, and not during warmup/siege.
    /// </summary>
    public DominionMonumentResult PlaceNationalMonument(Character character, ushort zoneGroupId,
        float x, float y, float z)
    {
        if (character?.ParentWorld == null || !float.IsFinite(x) || !float.IsFinite(y) || !float.IsFinite(z))
            return DominionMonumentResult.Failed;

        var nation = NationManager.Instance.GetNationForCharacter(character);
        if (nation == null || nation.OwnerCharacterId != character.Id)
            return DominionMonumentResult.NoPermission;

        DominionRecord record;
        SiegeSchedule schedule;
        lock (_sync)
        {
            EnsureLoadedLocked();
            if (!_records.TryGetValue(zoneGroupId, out record))
                return DominionMonumentResult.NotFound;
            if (record.OwnerExpeditionId == 0)
                return DominionMonumentResult.NoPermission;

            var ownerNation = NationManager.Instance.GetNationForExpedition(record.OwnerExpeditionId);
            if (ownerNation == null || ownerNation.Id != nation.Id)
                return DominionMonumentResult.NoPermission;
            if (record.NationalMonumentDbId != 0)
                return DominionMonumentResult.AlreadyExists;

            schedule = ZoneManager.Instance.GetSiegeZones()
                .FirstOrDefault(entry => entry.ZoneGroupId == zoneGroupId);
            if (schedule == null || schedule.MonumentDoodadId == 0)
                return DominionMonumentResult.NoTemplate;

            var phase = SiegePhaseRules.GetPhase(schedule, DateTime.UtcNow).Phase;
            if (phase is SiegePhase.Warmup or SiegePhase.Siege)
                return DominionMonumentResult.DuringSiege;
        }

        var here = character.Transform.World.Position;
        var dx = here.X - x;
        var dy = here.Y - y;
        var dz = here.Z - z;
        if (dx * dx + dy * dy + dz * dz > 20f * 20f)
            return DominionMonumentResult.OutOfRange;

        var zone = ZoneManager.Instance.GetZoneByKey(character.Transform.ZoneId);
        if (zone == null || zone.GroupId != zoneGroupId)
            return DominionMonumentResult.OutOfRange;

        var doodad = DoodadManager.Instance.Create(character.ParentWorld, 0, schedule.MonumentDoodadId);
        if (doodad == null)
        {
            Logger.Warn("Nation monument template {0} is missing", schedule.MonumentDoodadId);
            return DominionMonumentResult.NoTemplate;
        }

        doodad.Transform.Local.SetPosition(x, y, z);
        doodad.Transform.ZoneId = WorldManager.Instance.GetZoneId(character.ParentWorld.Template, x, y);
        doodad.IsPersistent = true;
        doodad.InitDoodad();
        doodad.Spawn();
        doodad.Save();

        if (doodad.DbId == 0)
        {
            doodad.Delete();
            return DominionMonumentResult.Failed;
        }

        lock (_sync)
        {
            if (!_records.TryGetValue(zoneGroupId, out record) || record.NationalMonumentDbId != 0)
            {
                doodad.Delete();
                return DominionMonumentResult.AlreadyExists;
            }

            record.NationalMonumentDbId = doodad.DbId;
            record.NationalMonumentX = x;
            record.NationalMonumentY = y;
            record.NationalMonumentZ = z;
            SaveLocked(record);
        }

        WorldManager.Instance.BroadcastPacketToServer(
            new SCNationalMonumentChangedPacket(zoneGroupId, doodad.DbId, x, y, z));
        Logger.Info("Dominion {0}: national monument doodad {1} placed at {2},{3},{4}",
            zoneGroupId, doodad.DbId, x, y, z);
        return DominionMonumentResult.Success;
    }

    /// <summary>
    /// Returns the territory rate and the revenue share of one weekly property payment for a
    /// placed house. Only ordinary heavy-tax buildings inside an owned territory are taxable.
    /// </summary>
    public DominionPropertyTaxAssessment AssessPropertyTax(House house, int oneWeekTaxCount)
    {
        if (house?.Template == null)
            return default;

        var zone = ZoneManager.Instance.GetZoneByKey(house.Transform.ZoneId);
        if (zone == null || zone.GroupId == 0)
            return default;

        return AssessPropertyTax(zone.GroupId, house.Template, oneWeekTaxCount);
    }

    /// <summary>
    /// Zone-group variant used by construction previews, where the house does not exist yet.
    /// </summary>
    public DominionPropertyTaxAssessment AssessPropertyTax(uint zoneGroupId, HousingTemplate template, int oneWeekTaxCount)
    {
        if (template == null || !DominionTaxRules.IsTaxableProperty(template.HeavyTax, template.GuardTowerSettingId))
            return default;

        lock (_sync)
        {
            EnsureLoadedLocked();
            if (!_records.TryGetValue(zoneGroupId, out var record))
                return default;
            if (record.OwnerExpeditionId == 0 || !DominionTaxRules.IsValidPropertyRate(record.TaxRate))
                return default;

            var revenue = DominionTaxRules.GetPropertyRevenue(oneWeekTaxCount, record.TaxRate);
            return new DominionPropertyTaxAssessment(true, zoneGroupId, record.TaxRate, revenue);
        }
    }

    /// <summary>
    /// Adds the collected property share to the territory treasury. The caller must have
    /// charged the same amount to the player; no revenue is fabricated here.
    /// </summary>
    public void CreditPropertyTax(uint zoneGroupId, int amount)
    {
        if (amount <= 0)
            return;

        lock (_sync)
        {
            EnsureLoadedLocked();
            if (!_records.TryGetValue(zoneGroupId, out var record))
                return;

            var total = (long)record.CurHouseTaxMoney + amount;
            if (total > int.MaxValue)
            {
                Logger.Warn("Dominion {0}: property treasury overflow, clamping {1} + {2}",
                    zoneGroupId, record.CurHouseTaxMoney, amount);
                total = int.MaxValue;
            }

            record.CurHouseTaxMoney = (int)total;
            SaveLocked(record);
        }
    }

    /// <summary>
    /// Pays the accumulated property treasury to the current owning expedition's leader as a
    /// balance-receipt mail, then clears the ledger. Nothing is cleared when the mail fails.
    /// </summary>
    public DominionCollectResult CollectPropertyTax(Character character, ushort zoneGroupId)
    {
        if (character?.Expedition == null)
            return DominionCollectResult.NotOwner;

        DominionRecord record;
        lock (_sync)
        {
            EnsureLoadedLocked();
            if (!_records.TryGetValue(zoneGroupId, out record))
                return DominionCollectResult.NotFound;
            if (record.OwnerExpeditionId != (uint)character.Expedition.Id ||
                character.Expedition.OwnerId != character.Id)
                return DominionCollectResult.NotOwner;

            var amount = record.CurHouseTaxMoney;
            if (amount <= 0)
                return DominionCollectResult.NothingToCollect;

            var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var start = Math.Max(record.LastPaidAt, record.ReignStartAt);
            if (!SendBalanceReceipt(character, zoneGroupId, amount, start, now))
                return DominionCollectResult.MailFailed;

            record.CurHouseTaxMoney = 0;
            record.LastPaidAt = now;
            SaveLocked(record);
        }

        BroadcastTaxChanged(record);
        character.SendPacket(new SCDominionDataPacket(BuildData(record), false, true));
        Logger.Info("Dominion: {0} collected the property tax of zone group {1}", character.Name, zoneGroupId);
        return DominionCollectResult.Success;
    }

    private void BroadcastTaxChanged(DominionRecord record) =>
        WorldManager.Instance.BroadcastPacketToServer(
            new SCDominionTaxChangedPacket((ushort)record.ZoneGroupId, record.PeaceTaxMoney, record.PeaceTaxAaPoint, true));

    private static bool SendBalanceReceipt(Character character, ushort zoneGroupId, int amount, long start, long now)
    {
        var mail = new BaseMail
        {
            MailType = MailType.BalanceReceipt,
            Title = $"title({zoneGroupId})",
            ReceiverName = character.Name
        };
        mail.Header.SenderId = 0;
        mail.Header.SenderName = ".balanceReceipt";
        mail.Header.ReceiverId = character.Id;
        // Original 1.2 locale.mail.balanceReceipt.body's eleven arguments.
        mail.Body.Text = $"body('{start}','{now}','{amount}','0','0','0','{amount}','0','0','0','0')";
        mail.Body.CopperCoins = amount;
        mail.Body.SendDate = DateTime.UtcNow;
        mail.Body.RecvDate = DateTime.UtcNow;
        return mail.Send();
    }

    /// <summary>All persisted territories, for the GM surface and the Web API.</summary>
    public IReadOnlyList<(uint ZoneGroupId, uint OwnerExpeditionId, uint TowerHouseId, int TaxRate,
        int NationalTaxRate, int HouseTaxMoney, int HuntTaxMoney, int PeaceTaxMoney, int HouseTaxAaPoint,
        int PeaceTaxAaPoint)> Snapshot()
    {
        lock (_sync)
        {
            EnsureLoadedLocked();
            return _records.Values
                .Select(record => (record.ZoneGroupId, record.OwnerExpeditionId, record.TowerHouseId,
                    record.TaxRate, (int)record.NationalTaxRate, record.CurHouseTaxMoney,
                    record.CurHuntTaxMoney, record.PeaceTaxMoney, record.CurHouseTaxAaPoint,
                    record.PeaceTaxAaPoint))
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
            SiegeTimers = BuildSiegeTimersForZone(record.ZoneGroupId, record),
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

    private SCSiegeStatePacket BuildSiegeState(SiegeSchedule schedule, SiegePhase phase,
        DominionRecord territory)
    {
        var ownerExpeditionId = territory?.OwnerExpeditionId ?? 0;
        return new SCSiegeStatePacket(
            (ushort)schedule.ZoneGroupId,
            BuildTerritory(schedule.ZoneGroupId),
            BuildSiegeTimers(schedule, phase, territory),
            ownerExpeditionId,
            FromUnix(territory?.ReignStartAt ?? 0));
    }

    /// <summary>Builds the timer block shared by the dominion and siege-state snapshots.</summary>
    private DominionSiegeTimers BuildSiegeTimers(SiegeSchedule schedule, SiegePhase phase,
        DominionRecord territory)
    {
        var now = DateTime.UtcNow;
        var cycle = SiegePhaseRules.GetCycle(schedule, now);
        var ownerExpeditionId = territory?.OwnerExpeditionId ?? 0;
        var limits = GetSiegeLimits(ownerExpeditionId);
        var wavePending = IsReinforcementWavePending(schedule, limits, phase, now);

        List<SiegeParticipantRecord> participants;
        lock (_siegeLock)
            participants = _siegeParticipants
                .Where(p => p.ZoneGroupId == schedule.ZoneGroupId)
                .ToList();

        var defender = BuildDefenderTeam(territory, participants, limits, wavePending);

        // The wire carries one attacker team. Multiple expeditions may enlist; the earliest
        // one is the declared offense, matching the single-team snapshot of the client.
        var offense = participants.Where(p => !p.Defense).ToList();
        var attackerExpeditionId = offense.Count == 0
            ? 0u
            : offense.OrderBy(p => p.JoinedAt).First().ExpeditionId;

        var attacker = attackerExpeditionId == 0
            ? new DominionUnkData { UnkIds = [] }
            : BuildAttackerTeam(schedule.ZoneGroupId, attackerExpeditionId, offense, limits);

        return new DominionSiegeTimers
        {
            Durations = cycle == default ? [0, 0, 0, 0, 0] : cycle.Durations,
            Started = cycle == default ? DateTime.MinValue : cycle.AuctionStart,
            Fixed = DateTime.MinValue,
            Bdm = Math.Max(0, schedule.ReinforceDefenseDelayMins) * 60,
            SiegePeriod = SiegePhaseRules.ToWirePeriod(phase, ownerExpeditionId != 0),
            UnkData = defender,
            Unk2Data = attacker
        };
    }

    private static DominionUnkData BuildDefenderTeam(DominionRecord territory,
        List<SiegeParticipantRecord> participants, SiegeRosterLimits limits, bool wavePending)
    {
        var team = new DominionUnkData { UnkIds = [] };
        if (territory == null || territory.OwnerExpeditionId == 0)
            return team;

        team.Id = territory.OwnerExpeditionId;
        team.Ni = limits.Ni;
        team.Nr = limits.Nr;
        team.Limit = (byte)limits.DefenderCap(!wavePending);
        team.ObjId = territory.TowerObjId;
        team.X = territory.HouseX;
        team.Y = territory.HouseY;
        team.Z = territory.HouseZ;
        team.UnkIds = participants
            .Where(p => p.Defense)
            .Select(p => p.CharacterId)
            .ToArray();
        return team;
    }

    private DominionUnkData BuildAttackerTeam(uint zoneGroupId, uint expeditionId,
        List<SiegeParticipantRecord> offense, SiegeRosterLimits limits)
    {
        var team = new DominionUnkData
        {
            Id = expeditionId,
            Ni = limits.Nr,
            Nr = limits.Nr,
            Limit = limits.Nr,
            UnkIds = offense
                .Where(p => p.ExpeditionId == expeditionId)
                .Select(p => p.CharacterId)
                .ToArray()
        };

        var hq = GetHeadquarters(zoneGroupId, false);
        if (hq != null)
        {
            team.ObjId = hq.ObjId;
            team.X = hq.X;
            team.Y = hq.Y;
            team.Z = hq.Z;
        }

        return team;
    }

    private DominionSiegeTimers BuildSiegeTimersForZone(uint zoneGroupId, DominionRecord territory)
    {
        var schedule = ZoneManager.Instance.GetSiegeZone(zoneGroupId);
        if (schedule == null)
        {
            var ownerExpeditionId = territory?.OwnerExpeditionId ?? 0;
            return new DominionSiegeTimers
            {
                Durations = [0, 0, 0, 0, 0],
                Started = DateTime.MinValue,
                Fixed = DateTime.MinValue,
                Bdm = 0,
                SiegePeriod = SiegePhaseRules.ToWirePeriod(SiegePhase.Peace, ownerExpeditionId != 0),
                UnkData = new DominionUnkData { UnkIds = [] },
                Unk2Data = new DominionUnkData { UnkIds = [] }
            };
        }

        var (phase, _) = SiegePhaseRules.GetPhase(schedule, DateTime.UtcNow);
        return BuildSiegeTimers(schedule, phase, territory);
    }

    /// <summary>
    /// True while the defender row schedules a wave that has not arrived yet. The declare and
    /// warmup phases still cap the defender at <c>ni</c>; during the siege the wave arrives at
    /// the authored <c>reinforce_defense_delay_mins</c>.
    /// </summary>
    private static bool IsReinforcementWavePending(SiegeSchedule schedule, SiegeRosterLimits limits,
        SiegePhase phase, DateTime now)
    {
        if (phase is not (SiegePhase.Declare or SiegePhase.Warmup or SiegePhase.Siege))
            return false;

        if (!limits.HasReinforcements)
            return false;

        if (phase != SiegePhase.Siege)
            return true;

        var siegeStart = SiegePhaseRules.GetPhaseStart(schedule, now);
        var deadline = siegeStart.AddMinutes(Math.Max(0, schedule.ReinforceDefenseDelayMins));
        return now < deadline;
    }

    /// <summary>Broadcasts phase changes and the defender reinforcement wave.</summary>
    private void SiegeTick(TimeSpan delta)
    {
        var now = DateTime.UtcNow;
        foreach (var schedule in ZoneManager.Instance.GetSiegeZones())
        {
            var (phase, until) = SiegePhaseRules.GetPhase(schedule, now);

            DominionRecord territory;
            lock (_sync)
            {
                EnsureLoadedLocked();
                territory = _records.GetValueOrDefault(schedule.ZoneGroupId);
            }

            bool changed;
            lock (_siegeLock)
            {
                changed = !_lastSiegePhases.TryGetValue(schedule.ZoneGroupId, out var previous) ||
                          previous != phase;
                _lastSiegePhases[schedule.ZoneGroupId] = phase;
            }

            if (changed)
            {
                WorldManager.Instance.BroadcastPacketToServer(
                    BuildSiegeState(schedule, phase, territory));
                Logger.Info("Siege: zone group {0} entered phase {1} (until {2})",
                    schedule.ZoneGroupId, phase, until);
            }

            var cycleKey = SiegePhaseRules.GetCycle(schedule, now).AuctionStart.Ticks;
            bool cycleChanged;
            lock (_siegeLock)
            {
                cycleChanged = _lastSiegeCycles.TryGetValue(schedule.ZoneGroupId, out var previousCycle) &&
                               previousCycle != cycleKey;
                _lastSiegeCycles[schedule.ZoneGroupId] = cycleKey;
            }
            if (cycleChanged)
                ResetSiegeCycle(schedule.ZoneGroupId);

            if (phase == SiegePhase.Siege)
                TrySendReinforcements(schedule, territory?.OwnerExpeditionId ?? 0, now);

            if (phase == SiegePhase.Warmup)
                EnsureDefenseHeadquarters(territory);
            else if (phase is SiegePhase.Peace or SiegePhase.Auction)
                ClearDefenseHeadquarters(schedule.ZoneGroupId);

            if (phase is SiegePhase.Warmup or SiegePhase.Siege)
                ReconcileSiegeSeals(schedule);
            else
                ReleaseSiegeSeals(schedule.ZoneGroupId);
        }
    }

    /// <summary>
    /// Hands the authored Guardian/Marching seal to every online roster member that still
    /// belongs to its side's expedition. The grant is idempotent: a member who already holds
    /// the item (bought from a merchant or granted before a restart) is left alone.
    /// </summary>
    private void ReconcileSiegeSeals(SiegeSchedule schedule)
    {
        List<SiegeParticipantRecord> participants;
        HashSet<uint> tracked;
        lock (_siegeLock)
        {
            participants = _siegeParticipants
                .Where(p => p.ZoneGroupId == schedule.ZoneGroupId)
                .ToList();
            tracked = _siegeSeals.Keys
                .Where(key => key.ZoneGroupId == schedule.ZoneGroupId)
                .Select(key => key.CharacterId)
                .ToHashSet();
        }

        var online = WorldManager.Instance.GetAllCharacters()
            .ToDictionary(character => character.Id);

        foreach (var participant in participants)
        {
            if (tracked.Contains(participant.CharacterId))
                continue;

            var itemId = SiegeSealRules.SealItemId(schedule, participant.Defense);
            if (itemId == 0)
                continue;

            if (!online.TryGetValue(participant.CharacterId, out var character))
                continue;

            var currentExpeditionId = character.Expedition == null ? 0 : (uint)character.Expedition.Id;
            if (!SiegeSealRules.IsEntitled(participant.ExpeditionId, currentExpeditionId))
                continue;

            if (character.Inventory.Bag.GetAllItemsByTemplate(itemId, -1, out _, out var held) && held > 0)
                continue;

            if (!character.Inventory.Bag.AcquireDefaultItem(
                    ItemTaskType.SkillEffectSiegeTicket, itemId, 1))
                continue;

            lock (_siegeLock)
                _siegeSeals[(schedule.ZoneGroupId, participant.CharacterId)] = participant.Defense;
        }
    }

    /// <summary>
    /// Takes back the seals this server handed out once the siege cycle no longer entitles the
    /// member. A seal held while offline is left to the authored item lifetime.
    /// </summary>
    private void ReleaseSiegeSeals(uint zoneGroupId)
    {
        List<((uint ZoneGroupId, uint CharacterId) Key, bool Defense)> tracked;
        lock (_siegeLock)
        {
            tracked = _siegeSeals
                .Where(entry => entry.Key.ZoneGroupId == zoneGroupId)
                .Select(entry => (entry.Key, entry.Value))
                .ToList();

            foreach (var entry in tracked)
                _siegeSeals.Remove(entry.Key);
        }

        if (tracked.Count == 0)
            return;

        var schedule = ZoneManager.Instance.GetSiegeZone(zoneGroupId);
        if (schedule == null)
            return;

        var online = WorldManager.Instance.GetAllCharacters()
            .ToDictionary(character => character.Id);

        foreach (var (key, defense) in tracked)
        {
            var itemId = SiegeSealRules.SealItemId(schedule, defense);
            if (itemId == 0)
                continue;

            if (!online.TryGetValue(key.CharacterId, out var character))
                continue;

            if (character.Inventory.Bag.GetAllItemsByTemplate(itemId, -1, out _, out var held) && held > 0)
            {
                character.Inventory.ConsumeItem([SlotType.Inventory],
                    ItemTaskType.SkillEffectSiegeTicket, itemId, 1, null);
            }
        }
    }

    /// <summary>
    /// Sends <c>SCSiegeReinforce</c> once per siege cycle at the authored delay. The marker is
    /// keyed by the cycle's start, so repeated ticks cannot repeat the packet.
    /// </summary>
    private void TrySendReinforcements(SiegeSchedule schedule, uint ownerExpeditionId, DateTime now)
    {
        if (ownerExpeditionId == 0)
            return;

        var limits = GetSiegeLimits(ownerExpeditionId);
        if (!limits.HasReinforcements)
            return;

        var siegeStart = SiegePhaseRules.GetPhaseStart(schedule, now);
        var deadline = siegeStart.AddMinutes(Math.Max(0, schedule.ReinforceDefenseDelayMins));
        if (now < deadline)
            return;

        lock (_siegeLock)
        {
            if (_reinforcedSiegeCycle.TryGetValue(schedule.ZoneGroupId, out var sentCycle) &&
                sentCycle == siegeStart.Ticks)
                return;

            _reinforcedSiegeCycle[schedule.ZoneGroupId] = siegeStart.Ticks;
        }

        WorldManager.Instance.BroadcastPacketToServer(
            new SCSiegeReinforcePacket((ushort)schedule.ZoneGroupId));
        Logger.Info("Siege: zone group {0} defender reinforcements arrived", schedule.ZoneGroupId);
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
        LoadHeadquartersLocked();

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

    private void DeleteSiegeParticipantsLocked(uint zoneGroupId)
    {
        try
        {
            using var connection = MySQL.CreateConnection();
            using var command = connection.CreateCommand();
            command.CommandText = "DELETE FROM dominion_siege_participants WHERE `zone_group_id` = @zone";
            command.Parameters.AddWithValue("@zone", zoneGroupId);
            command.ExecuteNonQuery();
        }
        catch (Exception exception)
        {
            Logger.Error(exception, "Dominion: failed to clear siege participants for zone {0}", zoneGroupId);
        }
    }

    private void LoadHeadquartersLocked()
    {
        _headquarters.Clear();
        try
        {
            using var connection = MySQL.CreateConnection();
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT * FROM dominion_headquarters";
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                var record = new HeadquartersRecord
                {
                    ZoneGroupId = reader.GetUInt32("zone_group_id"),
                    Defense = reader.GetInt32("side") != 0,
                    TemplateId = reader.GetUInt32("template_id"),
                    ObjId = reader.GetUInt32("obj_id"),
                    WorldId = reader.GetUInt32("world_id"),
                    X = reader.GetFloat("x"),
                    Y = reader.GetFloat("y"),
                    Z = reader.GetFloat("z"),
                    BoundAt = reader.GetInt64("bound_at")
                };
                _headquarters[(record.ZoneGroupId, record.Defense)] = record;
            }
        }
        catch (Exception exception)
        {
            Logger.Error(exception, "Dominion: failed to load headquarters");
        }
    }

    private void SaveHeadquartersLocked(HeadquartersRecord record)
    {
        try
        {
            using var connection = MySQL.CreateConnection();
            using var command = connection.CreateCommand();
            command.CommandText =
                "REPLACE INTO dominion_headquarters (`zone_group_id`, `side`, `template_id`, `obj_id`, " +
                "`world_id`, `x`, `y`, `z`, `bound_at`) " +
                "VALUES (@zone, @side, @template, @obj, @world, @x, @y, @z, @bound)";
            command.Parameters.AddWithValue("@zone", record.ZoneGroupId);
            command.Parameters.AddWithValue("@side", record.Defense ? 1 : 0);
            command.Parameters.AddWithValue("@template", record.TemplateId);
            command.Parameters.AddWithValue("@obj", record.ObjId);
            command.Parameters.AddWithValue("@world", record.WorldId);
            command.Parameters.AddWithValue("@x", record.X);
            command.Parameters.AddWithValue("@y", record.Y);
            command.Parameters.AddWithValue("@z", record.Z);
            command.Parameters.AddWithValue("@bound", record.BoundAt);
            command.ExecuteNonQuery();
        }
        catch (Exception exception)
        {
            Logger.Error(exception, "Dominion: failed to save headquarters for zone {0}",
                record.ZoneGroupId);
        }
    }

    private void DeleteHeadquartersLocked(HeadquartersRecord record)
    {
        try
        {
            using var connection = MySQL.CreateConnection();
            using var command = connection.CreateCommand();
            command.CommandText =
                "DELETE FROM dominion_headquarters WHERE `zone_group_id` = @zone AND `side` = @side";
            command.Parameters.AddWithValue("@zone", record.ZoneGroupId);
            command.Parameters.AddWithValue("@side", record.Defense ? 1 : 0);
            command.ExecuteNonQuery();
        }
        catch (Exception exception)
        {
            Logger.Error(exception, "Dominion: failed to delete headquarters for zone {0}",
                record.ZoneGroupId);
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
