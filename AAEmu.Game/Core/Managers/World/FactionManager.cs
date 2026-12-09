using AAEmu.Commons.Utils;
using AAEmu.Game.Core.Packets.G2C;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.Faction;
using AAEmu.Game.Models.StaticValues;
using AAEmu.Game.Utils.DB;
using NLog;

namespace AAEmu.Game.Core.Managers.World;

/// <summary>
/// Менеджер фракций, загружающий данные из таблиц <c>system_factions</c>
/// и <c>system_faction_relations</c> БД <c>compact.sqlite3</c>.
/// </summary>
public class FactionManager(ILocalizationManager localizationManager) : Singleton<FactionManager>, IFactionManager
{
    private static Logger Logger { get; } = LogManager.GetCurrentClassLogger();
    private bool _loaded = false;

    private Dictionary<FactionsEnum, SystemFaction> _systemFactions;
    private List<FactionRelation> _relations;

    public SystemFaction GetFaction(FactionsEnum id)
    {
        return _systemFactions.GetValueOrDefault(id);
    }

    public void AddFaction(SystemFaction faction)
    {
        _systemFactions.TryAdd(faction.Id, faction);
    }

    /// <summary>The authored and runtime relation rows, as sent by <see cref="SendRelations"/>.</summary>
    public IReadOnlyList<FactionRelation> Relations => _relations;

    /// <summary>
    /// Copies the relations that name <paramref name="templateId"/> as the other faction. Used
    /// when a player nation is created from the authored independence template.
    /// </summary>
    public IReadOnlyList<(FactionsEnum Other, RelationState State)> GetTemplateRelations(uint templateId)
    {
        var result = new List<(FactionsEnum Other, RelationState State)>();
        var seen = new HashSet<FactionsEnum>();
        foreach (var relation in _relations)
        {
            FactionsEnum other;
            if ((uint)relation.Faction1Id == templateId)
                other = relation.Faction2Id;
            else if ((uint)relation.Faction2Id == templateId)
                other = relation.Faction1Id;
            else
                continue;

            if ((uint)other == templateId || !seen.Add(other))
                continue;

            result.Add((other, relation.State));
        }

        return result;
    }

    /// <summary>Registers a runtime relation and mirrors it into both factions' relation maps.</summary>
    public void AddRelation(FactionRelation relation)
    {
        if (!_relations.Contains(relation))
            _relations.Add(relation);

        if (_systemFactions.TryGetValue(relation.Faction1Id, out var faction1))
            faction1.Relations[relation.Faction2Id] = relation;
        if (_systemFactions.TryGetValue(relation.Faction2Id, out var faction2))
            faction2.Relations[relation.Faction1Id] = relation;
    }

    /// <summary>Creates or updates the relation between two factions in both directions.</summary>
    public void SetRelation(FactionsEnum faction1, FactionsEnum faction2, RelationState state)
    {
        var relation = _relations.FirstOrDefault(existing =>
            (existing.Faction1Id == faction1 && existing.Faction2Id == faction2) ||
            (existing.Faction1Id == faction2 && existing.Faction2Id == faction1));

        if (relation == null)
        {
            relation = new FactionRelation
            {
                Id = 0,
                Faction1Id = faction1,
                Faction2Id = faction2,
                State = state
            };
            _relations.Add(relation);
        }
        else
        {
            relation.State = state;
        }

        if (_systemFactions.TryGetValue(faction1, out var first))
            first.Relations[faction2] = relation;
        if (_systemFactions.TryGetValue(faction2, out var second))
            second.Relations[faction1] = relation;
    }

    public void RemoveFaction(FactionsEnum id)
    {
        _systemFactions.Remove(id);
        _relations.RemoveAll(relation => relation.Faction1Id == id || relation.Faction2Id == id);
    }

    /// <summary>
    /// Загружает системные фракции и их отношения.
    /// </summary>
    /// <remarks>
    /// Схемы таблиц (проверены по compact.sqlite3):
    /// <list type="bullet">
    ///   <item>
    ///     <description>
    ///       <c>system_factions</c>: id (PK), owner_name, owner_type_id, owner_id,
    ///       political_system_id, mother_id, aggro_link, guard_help, is_diplomacy_tgt,
    ///       diplomacy_link_id, icon_path, name
       ///     </description>
    ///   </item>
    ///   <item>
    ///     <description>
    ///       <c>system_faction_relations</c>: id (PK), faction1_id, faction2_id, state_id
    ///     </description>
    ///   </item>
    /// </list>
    /// </remarks>
    public void Load()
    {
        if (_loaded)
            return;

        _systemFactions = [];
        _relations = [];
        using (var connection = SQLite.CreateConnection())
        {
            Logger.Info("Loading system factions...");
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT * FROM system_factions";
                command.Prepare();
                using (var sqliteReader = command.ExecuteReader())
                using (var reader = new SQLiteWrapperReader(sqliteReader))
                {
                    while (reader.Read())
                    {
                        var faction = new SystemFaction
                        {
                            Id = (FactionsEnum)reader.GetUInt32("id"),
                            Name = localizationManager.Get("system_factions", "name", reader.GetUInt32("id")),
                            DbName = reader.GetString("name"),
                            OwnerName = reader.GetString("owner_name"),
                            UnitOwnerType = (sbyte)reader.GetInt16("owner_type_id"),
                            OwnerId = reader.GetUInt32("owner_id"),
                            PoliticalSystem = reader.GetByte("political_system_id"),
                            MotherId = (FactionsEnum)reader.GetUInt32("mother_id"),
                            AggroLink = reader.GetBoolean("aggro_link", true),
                            GuardHelp = reader.GetBoolean("guard_help", true),
                            DiplomacyTarget = reader.GetBoolean("is_diplomacy_tgt", true),
                            DiplomacyLinkId = reader.GetUInt32("diplomacy_link_id"),
                            IconPath = reader.GetString("icon_path")
                        };
                        _systemFactions.Add(faction.Id, faction);
                    }
                }
            }

            Logger.Info($"Loaded {_systemFactions.Count} system factions");
            Logger.Info("Loading faction relations...");
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT * FROM system_faction_relations";
                command.Prepare();
                using (var sqliteReader = command.ExecuteReader())
                using (var reader = new SQLiteWrapperReader(sqliteReader))
                {
                    while (reader.Read())
                    {
                        var relation = new FactionRelation
                        {
                            Id = reader.GetUInt32("id"),
                            Faction1Id = (FactionsEnum)reader.GetUInt32("faction1_id"),
                            Faction2Id = (FactionsEnum)reader.GetUInt32("faction2_id"),
                            State = (RelationState)reader.GetByte("state_id")
                        };

                        _relations.Add(relation);

                        var faction1 = _systemFactions[relation.Faction1Id];
                        var faction2 = _systemFactions[relation.Faction2Id];
                        faction1.Relations.TryAdd(relation.Faction2Id, relation);
                        faction2.Relations.TryAdd(relation.Faction1Id, relation);
                    }
                }
            }

            Logger.Info("Loaded {0} faction relations", _relations.Count);
        }

        _loaded = true;
    }

    public void SendFactions(Character character)
    {
        if (_systemFactions.Values.Count == 0)
            character.SendPacket(new SCSystemFactionListPacket());
        else
        {
            var factions = _systemFactions.Values.ToArray();
            var dividedArrays = Helpers.SplitArray(factions, 20); // Разделяем массив на массивы по 20 значений
            foreach (var systemFaction in dividedArrays)
                character.SendPacket(new SCSystemFactionListPacket(systemFaction));
        }
    }

    public void SendRelations(Character character)
    {
        if (_relations.Count == 0)
            character.SendPacket(new SCFactionRelationListPacket());
        else
        {
            var factions = _relations.ToArray();
            var dividedArrays = Helpers.SplitArray(factions, 200); // Разделяем массив на массивы по 200 значений
            foreach (var fr in dividedArrays)
                character.SendPacket(new SCFactionRelationListPacket(fr));
        }
    }
}
