using AAEmu.Commons.Utils;
using AAEmu.Game.GameData.Framework;
using AAEmu.Game.Models.Game.Nation;
using AAEmu.Game.Utils.DB;

using Microsoft.Data.Sqlite;

using NLog;

namespace AAEmu.Game.GameData;

/// <summary>
/// Authored nation content from the client's <c>compact.sqlite3</c>:
/// <c>nation_member_limits</c> and the <c>nation_relations</c> timing/cost row.
/// </summary>
[GameData]
public class NationGameData : Singleton<NationGameData>, IGameDataLoader
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    private List<NationMemberLimit> _memberLimits = [];
    private List<NationRelationConfig> _relationConfigs = [];

    public IReadOnlyList<NationMemberLimit> MemberLimits => _memberLimits;
    public IReadOnlyList<NationRelationConfig> RelationConfigs => _relationConfigs;

    public NationRelationConfig RelationConfig => _relationConfigs.FirstOrDefault();

    public void Load(SqliteConnection connection, SqliteConnection connection2)
    {
        _memberLimits = [];
        _relationConfigs = [];

        LoadMemberLimits(connection);
        LoadRelationConfigs(connection);

        Logger.Info("Loaded nation data ({0} member limits, {1} relation configs)",
            _memberLimits.Count, _relationConfigs.Count);
    }

    public void PostLoad()
    {
    }

    public int MaxMembersForDominions(int dominionCount) =>
        NationRules.MaxMembersForDominions(_memberLimits, dominionCount);

    private void LoadMemberLimits(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT * FROM nation_member_limits";
        using var sqliteReader = command.ExecuteReader();
        using var reader = new SQLiteWrapperReader(sqliteReader);
        while (reader.Read())
        {
            _memberLimits.Add(new NationMemberLimit
            {
                Id = reader.GetUInt32("id"),
                DominionCount = reader.GetInt32("dominion_count", 0),
                MemberCount = reader.GetInt32("member_count", 0)
            });
        }

        _memberLimits.Sort((left, right) => left.DominionCount.CompareTo(right.DominionCount));
    }

    private void LoadRelationConfigs(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT * FROM nation_relations";
        using var sqliteReader = command.ExecuteReader();
        using var reader = new SQLiteWrapperReader(sqliteReader);
        while (reader.Read())
        {
            _relationConfigs.Add(new NationRelationConfig
            {
                Id = reader.GetUInt32("id"),
                DefaultMemberCount = reader.GetInt32("default_member_count", 0),
                ItemId = reader.GetUInt32("item_id", 0),
                ItemCount = reader.GetInt32("item_count", 0),
                PerMemberCount = reader.GetInt32("per_member_count", 0),
                PerMemberItemAdd = reader.GetInt32("per_member_item_add", 0),
                RejectChargePercent = reader.GetInt32("reject_charge_percent", 0),

                RequestStartWeek = reader.GetInt32("request_start_week", 0),
                RequestStartHour = reader.GetInt32("request_start_hour", 0),
                RequestStartMinute = reader.GetInt32("request_start_minute", 0),
                RequestEndWeek = reader.GetInt32("request_end_week", 0),
                RequestEndHour = reader.GetInt32("request_end_hour", 0),
                RequestEndMinute = reader.GetInt32("request_end_minute", 0),

                VoteStartWeek = reader.GetInt32("vote_start_week", 0),
                VoteStartHour = reader.GetInt32("vote_start_hour", 0),
                VoteStartMinute = reader.GetInt32("vote_start_minute", 0),
                VoteEndWeek = reader.GetInt32("vote_end_week", 0),
                VoteEndHour = reader.GetInt32("vote_end_hour", 0),
                VoteEndMinute = reader.GetInt32("vote_end_minute", 0),

                HostileStartWeek = reader.GetInt32("hostile_start_week", 0),
                HostileStartHour = reader.GetInt32("hostile_start_hour", 0),
                HostileStartMinute = reader.GetInt32("hostile_start_minute", 0),
                HostileEndWeek = reader.GetInt32("hostile_end_week", 0),
                HostileEndHour = reader.GetInt32("hostile_end_hour", 0),
                HostileEndMinute = reader.GetInt32("hostile_end_minute", 0),

                HousingPack1Id = reader.GetUInt32("housing_pack_1_id", 0),
                HousingPack2Id = reader.GetUInt32("housing_pack_2_id", 0),
                HousingPack3Id = reader.GetUInt32("housing_pack_3_id", 0),
                HousingPack4Id = reader.GetUInt32("housing_pack_4_id", 0),
                HousingPack5Id = reader.GetUInt32("housing_pack_5_id", 0)
            });
        }
    }
}
