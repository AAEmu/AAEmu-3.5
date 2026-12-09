using System.Text.RegularExpressions;

using AAEmu.Commons.Utils;
using AAEmu.Commons.Utils.DB;
using AAEmu.Game.Core.Managers.Id;
using AAEmu.Game.Core.Managers.World;
using AAEmu.Game.Core.Packets.G2C;
using AAEmu.Game.GameData;
using AAEmu.Game.GameData.Framework;
using AAEmu.Game.Models;
using AAEmu.Game.Models.Game;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.Expeditions;
using AAEmu.Game.Models.Game.Faction;
using AAEmu.Game.Models.Game.Features;
using AAEmu.Game.Models.Game.Nation;
using AAEmu.Game.Models.StaticValues;

using MySql.Data.MySqlClient;

using NLog;

namespace AAEmu.Game.Core.Managers;

/// <summary>
/// Player nations. The persisted record is authoritative; the dynamic <see cref="SystemFaction"/>
/// is rebuilt into <see cref="FactionManager"/> on startup and whenever a nation is created or
/// renamed. Membership pointers are the founding expedition's <c>MotherId</c> and each member's
/// <c>faction_id</c>.
/// </summary>
public class NationManager(
    IFactionManager factionManager,
    IGameDataManager gameDataManager) : Singleton<NationManager>, INationManager
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    /// <summary>Authored template faction of an independent nation (<c>system_factions</c> 166).</summary>
    private const uint IndependenceTemplateFaction = 166;

    private static readonly Regex NameRegex =
        new(AppConfiguration.Instance.Expedition.NameRegex, RegexOptions.Compiled);

    private readonly IFactionManager _factionManager = factionManager;
    private readonly IGameDataManager _gameDataManager = gameDataManager;
    private readonly Dictionary<uint, Nation> _nations = [];
    private readonly object _sync = new();
    private bool _loaded;

    public IReadOnlyCollection<Nation> All => _nations.Values;

    public void Load()
    {
        if (_loaded)
            return;

        Logger.Info("Loading player nations...");
        lock (_sync)
        {
            _nations.Clear();
            LoadNationsLocked();
            foreach (var nation in _nations.Values)
                RestoreFactionLocked(nation);
        }

        TickManager.Instance.OnTick.Subscribe(RelationTick, TimeSpan.FromMinutes(1), true);
        Logger.Info("Loaded {0} player nation(s)", _nations.Count);
        _loaded = true;
    }

    public Nation GetNation(uint id)
    {
        lock (_sync)
            return _nations.GetValueOrDefault(id);
    }

    public Nation GetNationForExpedition(uint expeditionId)
    {
        lock (_sync)
            return _nations.Values.FirstOrDefault(nation => nation.ExpeditionId == expeditionId);
    }

    public Nation GetNationForCharacter(Character character)
    {
        if (character == null)
            return null;

        var factionId = (uint)(character.Faction?.Id ?? 0);
        lock (_sync)
        {
            if (_nations.TryGetValue(factionId, out var nation))
                return nation;
        }

        return character.Expedition == null
            ? null
            : GetNationForExpedition((uint)character.Expedition.Id);
    }

    public int MaxMembersForDominions(int dominionCount) =>
        NationGameData.Instance.MaxMembersForDominions(dominionCount);

    public NationCreateResult CreateNation(Character founder, string name)
    {
        if (!FeaturesManager.Fsets.Check(Feature.nations))
            return NationCreateResult.Disabled;
        if (founder?.Expedition == null)
            return NationCreateResult.NoExpedition;
        if (founder.Expedition.OwnerId != founder.Id)
            return NationCreateResult.NotExpeditionOwner;
        if (!NationRules.IsValidName(name, NameRegex))
            return NationCreateResult.InvalidName;

        Nation nation;
        SystemFaction faction;
        lock (_sync)
        {
            var expedition = founder.Expedition;
            if (_nations.Values.Any(existing => existing.ExpeditionId == (uint)expedition.Id))
                return NationCreateResult.AlreadyNation;
            if (NameInUseLocked(name, 0, expedition))
                return NationCreateResult.NameExists;

            var limit = MaxMembersForDominions(0);
            if (limit > 0 && expedition.Members.Count > limit)
                return NationCreateResult.MemberLimit;

            var now = DateTime.UtcNow;
            nation = new Nation
            {
                Id = ExpeditionIdManager.Instance.GetNextId(),
                ExpeditionId = (uint)expedition.Id,
                OwnerCharacterId = founder.Id,
                OwnerName = founder.Name,
                Name = name,
                CreatedAt = Helpers.UnixTime(now),
                AllowChangeName = true
            };
            faction = BuildFaction(nation);
            CopyTemplateRelationsLocked(nation, faction);
            _nations[nation.Id] = nation;
            PersistCreationLocked(nation, expedition);
        }

        // The online members move with the expedition; offline rows were written above.
        ApplyMembership(nation, faction);
        BroadcastCreated(nation, faction);
        Logger.Info("Nation: expedition {0} declared nation {1} '{2}'", nation.ExpeditionId, nation.Id, nation.Name);
        return NationCreateResult.Success;
    }

    public NationRenameResult RenameNation(Character character, string name)
    {
        if (character == null)
            return NationRenameResult.NotFound;
        if (!NationRules.IsValidName(name, NameRegex))
            return NationRenameResult.InvalidName;

        Nation nation;
        lock (_sync)
        {
            nation = GetNationForCharacter(character);
            if (nation == null)
                return NationRenameResult.NotFound;
            if (nation.OwnerCharacterId != character.Id)
                return NationRenameResult.NotOwner;
            if (string.Equals(nation.Name, name, StringComparison.Ordinal))
                return NationRenameResult.Success;
            if (NameInUseLocked(name, nation.Id))
                return NationRenameResult.NameExists;

            nation.Name = name;
            var faction = _factionManager.GetFaction((FactionsEnum)nation.Id);
            if (faction != null)
            {
                faction.Name = name;
                faction.DbName = name;
            }

            PersistNameLocked(nation.Id, name);
        }

        WorldManager.Instance.BroadcastPacketToServer(
            new SCFactionRenamedPacket(nation.Id, name, false));
        Logger.Info("Nation {0} renamed to '{1}'", nation.Id, name);
        return NationRenameResult.Success;
    }

    public IReadOnlyList<(Nation Nation, int Members, int MaxMembers)> MemberCounts()
    {
        var dominions = DominionManager.Instance.Snapshot();
        lock (_sync)
        {
            return _nations.Values
                .Select(nation =>
                {
                    var expedition = ExpeditionManager.Instance.GetExpedition((FactionsEnum)nation.ExpeditionId);
                    var dominionCount = dominions.Count(row => row.OwnerExpeditionId == nation.ExpeditionId);
                    return (nation, expedition?.Members.Count ?? 0, MaxMembersForDominions(dominionCount));
                })
                .ToList();
        }
    }

    public bool SetNationInfo(Character character, string title, string content)
    {
        if (character == null)
            return false;

        title ??= string.Empty;
        content ??= string.Empty;
        if (title.Length > 1024 || content.Length > 1024)
            return false;

        Nation nation;
        lock (_sync)
        {
            nation = GetNationForCharacter(character);
            if (nation == null || nation.OwnerCharacterId != character.Id)
                return false;

            nation.Title = title;
            nation.Content = content;
            PersistInfoLocked(nation.Id, title, content);
        }

        WorldManager.Instance.BroadcastPacketToServer(new SCNationInfoSetPacket(title, content));
        return true;
    }

    public bool SetRelation(uint nationId, uint otherFactionId, RelationState state, int minutes)
    {
        if (state is not (RelationState.Hostile or RelationState.Neutral or RelationState.Friendly))
            return false;

        Nation nation;
        lock (_sync)
        {
            if (!_nations.TryGetValue(nationId, out nation))
                return false;

            var row = nation.Relations.FirstOrDefault(relation => relation.OtherFactionId == otherFactionId);
            if (row == null)
            {
                row = new NationRelationRow { OtherFactionId = otherFactionId };
                nation.Relations.Add(row);
            }

            var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var expireAt = minutes > 0 ? now + minutes * 60L : 0;
            row.State = state;
            row.ExpireAt = expireAt;
            row.NextState = expireAt > 0 ? (byte)RelationState.Neutral : (byte)0;

            ApplyRelationLocked(nation, row);
            PersistRelationLocked(nationId, row);
        }

        WorldManager.Instance.BroadcastPacketToServer(new SCFactionRelationListPacket(
        [
            new FactionRelation
            {
                Faction1Id = (FactionsEnum)nationId,
                Faction2Id = (FactionsEnum)otherFactionId,
                State = state
            }
        ]));
        return true;
    }

    private void RestoreFactionLocked(Nation nation)
    {
        var faction = BuildFaction(nation);
        foreach (var row in nation.Relations)
            ApplyRelationLocked(nation, row);

        Logger.Debug("Restored nation {0} '{1}' with {2} relation(s)", nation.Id, nation.Name, faction.Relations.Count);
    }

    private SystemFaction BuildFaction(Nation nation)
    {
        var faction = new SystemFaction
        {
            Id = (FactionsEnum)nation.Id,
            Name = nation.Name,
            DbName = nation.Name,
            OwnerId = nation.OwnerCharacterId,
            OwnerName = nation.OwnerName,
            MotherId = 0,
            PoliticalSystem = 1,
            AggroLink = true,
            GuardHelp = true,
            DiplomacyTarget = true,
            Created = FromUnix(nation.CreatedAt),
            AllowChangeName = (byte)(nation.AllowChangeName ? 1 : 0)
        };

        _factionManager.AddFaction(faction);
        return faction;
    }

    private void CopyTemplateRelationsLocked(Nation nation, SystemFaction faction)
    {
        foreach (var (other, state) in _factionManager.GetTemplateRelations(IndependenceTemplateFaction))
        {
            var row = new NationRelationRow
            {
                OtherFactionId = (uint)other,
                State = state
            };
            nation.Relations.Add(row);
            ApplyRelationLocked(nation, row);
        }
    }

    private void ApplyRelationLocked(Nation nation, NationRelationRow row)
    {
        var faction = _factionManager.GetFaction((FactionsEnum)nation.Id);
        if (faction == null)
            return;

        _factionManager.SetRelation(faction.Id, (FactionsEnum)row.OtherFactionId, row.State);
    }

    private bool NameInUseLocked(string name, uint exceptNationId = 0, Expedition exceptExpedition = null)
    {
        if (_nations.Values.Any(nation => nation.Id != exceptNationId &&
                                          string.Equals(nation.Name, name, StringComparison.OrdinalIgnoreCase)))
            return true;

        return ExpeditionManager.Instance.Expeditions.Any(expedition =>
            (uint)expedition.Id != (uint)(exceptExpedition?.Id ?? 0) &&
            (uint)expedition.Id != exceptNationId &&
            string.Equals(expedition.Name, name, StringComparison.OrdinalIgnoreCase));
    }

    private void ApplyMembership(Nation nation, SystemFaction faction)
    {
        var expedition = ExpeditionManager.Instance.GetExpedition((FactionsEnum)nation.ExpeditionId);
        expedition?.MotherId = faction.Id;

        foreach (var member in expedition?.Members.ToArray() ?? [])
        {
            // The housing manager holds every house, including offline owners' houses; move
            // them too so the next house save cannot write the old faction back.
            HousingManager.Instance.UpdateOwnedHousingFaction(member.CharacterId, faction.Id);

            var online = WorldManager.Instance.GetCharacterById(member.CharacterId);
            online?.SetFaction(faction.Id);
        }
    }

    private void BroadcastCreated(Nation nation, SystemFaction faction)
    {
        WorldManager.Instance.BroadcastPacketToServer(new SCSystemFactionListPacket(faction));
        WorldManager.Instance.BroadcastPacketToServer(
            new SCFactionIndependencePacket(nation.Id, nation.ExpeditionId, nation.Name, FromUnix(nation.CreatedAt)));

        var relations = nation.Relations
            .Select(row => new FactionRelation
            {
                Faction1Id = faction.Id,
                Faction2Id = (FactionsEnum)row.OtherFactionId,
                State = row.State
            })
            .ToArray();
        if (relations.Length > 0)
            WorldManager.Instance.BroadcastPacketToServer(new SCFactionRelationListPacket(relations));
    }

    private void RelationTick(TimeSpan delta)
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var expired = new List<(uint NationId, uint Other, byte Previous, byte Current)>();

        lock (_sync)
        {
            foreach (var nation in _nations.Values)
            {
                foreach (var row in nation.Relations)
                {
                    if (row.ExpireAt <= 0 || row.ExpireAt > now)
                        continue;

                    var previous = (byte)row.State;
                    row.State = (RelationState)row.NextState;
                    row.ExpireAt = 0;
                    row.NextState = 0;
                    ApplyRelationLocked(nation, row);
                    PersistRelationLocked(nation.Id, row);
                    expired.Add((nation.Id, row.OtherFactionId, previous, (byte)row.State));
                }
            }
        }

        foreach (var (nationId, other, previous, current) in expired)
        {
            WorldManager.Instance.BroadcastPacketToServer(
                new SCFactionRelationExpiredPacket(nationId, other, previous, current));
            Logger.Info("Nation {0} relation to {1} expired: {2} -> {3}", nationId, other, previous, current);
        }
    }

    private void LoadNationsLocked()
    {
        using var connection = MySQL.CreateConnection();
        using (var command = connection.CreateCommand())
        {
            command.CommandText =
                "SELECT `id`, `expedition_id`, `owner_character_id`, `owner_name`, `name`, " +
                "`title`, `content`, `created_at`, `allow_change_name` FROM `nations`";
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                var nation = new Nation
                {
                    Id = reader.GetUInt32(0),
                    ExpeditionId = reader.GetUInt32(1),
                    OwnerCharacterId = reader.GetUInt32(2),
                    OwnerName = reader.GetString(3),
                    Name = reader.GetString(4),
                    Title = reader.GetString(5),
                    Content = reader.GetString(6),
                    CreatedAt = reader.GetInt64(7),
                    AllowChangeName = reader.GetBoolean(8)
                };
                _nations[nation.Id] = nation;
            }
        }

        using (var command = connection.CreateCommand())
        {
            command.CommandText =
                "SELECT `nation_id`, `other_faction_id`, `state`, `expire_at`, `next_state` " +
                "FROM `nation_relations`";
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                var nationId = reader.GetUInt32(0);
                if (!_nations.TryGetValue(nationId, out var nation))
                    continue;

                nation.Relations.Add(new NationRelationRow
                {
                    OtherFactionId = reader.GetUInt32(1),
                    State = (RelationState)reader.GetByte(2),
                    ExpireAt = reader.GetInt64(3),
                    NextState = reader.GetByte(4)
                });
            }
        }
    }

    private static void PersistCreationLocked(Nation nation, Expedition expedition)
    {
        using var connection = MySQL.CreateConnection();
        using var transaction = connection.BeginTransaction();

        using (var command = connection.CreateCommand())
        {
            command.Transaction = transaction;
            command.CommandText =
                "REPLACE INTO `nations` (`id`, `expedition_id`, `owner_character_id`, `owner_name`, " +
                "`name`, `title`, `content`, `created_at`, `allow_change_name`) VALUES (@id, @expedition, @owner, " +
                "@ownerName, @name, @title, @content, @created, @allow)";
            command.Parameters.AddWithValue("@id", nation.Id);
            command.Parameters.AddWithValue("@expedition", nation.ExpeditionId);
            command.Parameters.AddWithValue("@owner", nation.OwnerCharacterId);
            command.Parameters.AddWithValue("@ownerName", nation.OwnerName);
            command.Parameters.AddWithValue("@name", nation.Name);
            command.Parameters.AddWithValue("@title", nation.Title);
            command.Parameters.AddWithValue("@content", nation.Content);
            command.Parameters.AddWithValue("@created", nation.CreatedAt);
            command.Parameters.AddWithValue("@allow", nation.AllowChangeName);
            command.ExecuteNonQuery();
        }

        using (var command = connection.CreateCommand())
        {
            command.Transaction = transaction;
            command.CommandText = "DELETE FROM `nation_relations` WHERE `nation_id` = @id";
            command.Parameters.AddWithValue("@id", nation.Id);
            command.ExecuteNonQuery();
        }

        foreach (var row in nation.Relations)
        {
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText =
                "INSERT INTO `nation_relations` (`nation_id`, `other_faction_id`, `state`, " +
                "`expire_at`, `next_state`) VALUES (@nation, @other, @state, @expire, @next)";
            command.Parameters.AddWithValue("@nation", nation.Id);
            command.Parameters.AddWithValue("@other", row.OtherFactionId);
            command.Parameters.AddWithValue("@state", (byte)row.State);
            command.Parameters.AddWithValue("@expire", row.ExpireAt);
            command.Parameters.AddWithValue("@next", row.NextState);
            command.ExecuteNonQuery();
        }

        using (var command = connection.CreateCommand())
        {
            command.Transaction = transaction;
            command.CommandText = "UPDATE `expeditions` SET `mother` = @nation WHERE `id` = @id";
            command.Parameters.AddWithValue("@nation", nation.Id);
            command.Parameters.AddWithValue("@id", nation.ExpeditionId);
            command.ExecuteNonQuery();
        }

        var memberIds = expedition.Members.Select(member => member.CharacterId).Distinct().ToList();
        if (memberIds.Count > 0)
        {
            var list = string.Join(",", memberIds);
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = $"UPDATE `characters` SET `faction_id` = @nation WHERE `id` IN ({list})";
                command.Parameters.AddWithValue("@nation", nation.Id);
                command.ExecuteNonQuery();
            }

            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = $"UPDATE `housings` SET `faction_id` = @nation WHERE `owner` IN ({list})";
                command.Parameters.AddWithValue("@nation", nation.Id);
                command.ExecuteNonQuery();
            }
        }

        transaction.Commit();
    }

    private static void PersistNameLocked(uint nationId, string name)
    {
        using var connection = MySQL.CreateConnection();
        using var command = connection.CreateCommand();
        command.CommandText = "UPDATE `nations` SET `name` = @name WHERE `id` = @id";
        command.Parameters.AddWithValue("@name", name);
        command.Parameters.AddWithValue("@id", nationId);
        command.ExecuteNonQuery();
    }

    private static void PersistInfoLocked(uint nationId, string title, string content)
    {
        using var connection = MySQL.CreateConnection();
        using var command = connection.CreateCommand();
        command.CommandText = "UPDATE `nations` SET `title` = @title, `content` = @content WHERE `id` = @id";
        command.Parameters.AddWithValue("@title", title);
        command.Parameters.AddWithValue("@content", content);
        command.Parameters.AddWithValue("@id", nationId);
        command.ExecuteNonQuery();
    }

    private static void PersistRelationLocked(uint nationId, NationRelationRow row)
    {
        using var connection = MySQL.CreateConnection();
        using var command = connection.CreateCommand();
        command.CommandText =
            "REPLACE INTO `nation_relations` (`nation_id`, `other_faction_id`, `state`, " +
            "`expire_at`, `next_state`) VALUES (@nation, @other, @state, @expire, @next)";
        command.Parameters.AddWithValue("@nation", nationId);
        command.Parameters.AddWithValue("@other", row.OtherFactionId);
        command.Parameters.AddWithValue("@state", (byte)row.State);
        command.Parameters.AddWithValue("@expire", row.ExpireAt);
        command.Parameters.AddWithValue("@next", row.NextState);
        command.ExecuteNonQuery();
    }

    private static DateTime FromUnix(long seconds) =>
        seconds <= 0 ? DateTime.MinValue : DateTimeOffset.FromUnixTimeSeconds(seconds).UtcDateTime;
}
