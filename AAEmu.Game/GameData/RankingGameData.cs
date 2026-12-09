using AAEmu.Commons.Utils;
using AAEmu.Game.GameData.Framework;
using AAEmu.Game.Models.Game.Ranking;
using AAEmu.Game.Utils.DB;

using Microsoft.Data.Sqlite;

using NLog;

namespace AAEmu.Game.GameData;

/// <summary>
/// Static ranking content from the client's <c>compact.sqlite3</c>: <c>ranks</c>,
/// <c>rank_scopes</c>, <c>rank_rewards</c>, <c>rank_scope_links</c> and
/// <c>rank_reward_links</c>.
/// </summary>
/// <remarks>
/// This loader owns only authored definitions. Scores, standings and payouts live in the game
/// database and the ranking manager; keeping the two apart lets the definitions load even when
/// the score tables are empty.
/// </remarks>
[GameData]
public class RankingGameData : Singleton<RankingGameData>, IGameDataLoader
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    private Dictionary<uint, RankDefinition> _ranks = [];
    private Dictionary<uint, RankScope> _scopes = [];
    private Dictionary<uint, RankReward> _rewards = [];
    private List<RankScopeLink> _scopeLinks = [];
    private List<RankRewardLink> _rewardLinks = [];

    private Dictionary<uint, List<uint>> _scopesByRank = [];
    private Dictionary<(uint RankId, uint ScopeId), List<uint>> _rewardsByRankScope = [];

    public IReadOnlyCollection<RankDefinition> Ranks => _ranks.Values;
    public IReadOnlyCollection<RankScope> Scopes => _scopes.Values;
    public IReadOnlyCollection<RankReward> Rewards => _rewards.Values;

    public void Load(SqliteConnection connection, SqliteConnection connection2)
    {
        _ranks = [];
        _scopes = [];
        _rewards = [];
        _scopeLinks = [];
        _rewardLinks = [];
        _scopesByRank = [];
        _rewardsByRankScope = [];

        LoadRanks(connection);
        LoadScopes(connection);
        LoadRewards(connection);
        LoadScopeLinks(connection);
        LoadRewardLinks(connection);
        IndexLinks();

        foreach (var rank in _ranks.Values.OrderBy(rank => rank.Id))
        {
            if (rank.IsDisabled)
                Logger.Warn("Ranking board {0} ({1}) has an unusable authored date; it stays disabled", rank.Id, rank.Name);
            else if (!rank.IsSupported)
                Logger.Warn("Ranking board {0} ({1}) has kind {2}, which this server does not run", rank.Id, rank.Name, rank.RankKindId);
        }

        Logger.Info("Loaded rankings ({0} boards, {1} scopes, {2} rewards, {3} scope links, {4} reward links)",
            _ranks.Count, _scopes.Count, _rewards.Count, _scopeLinks.Count, _rewardLinks.Count);
    }

    public void PostLoad()
    {
    }

    public RankDefinition GetRank(uint id) => _ranks.GetValueOrDefault(id);

    public RankScope GetScope(uint id) => _scopes.GetValueOrDefault(id);

    public RankReward GetReward(uint id) => _rewards.GetValueOrDefault(id);

    /// <summary>The boards this server runs, ascending id.</summary>
    public IReadOnlyList<RankDefinition> SupportedRanks =>
        _ranks.Values.Where(rank => rank.IsSupported).OrderBy(rank => rank.Id).ToList();

    /// <summary>The scopes attached to a board, in link-id order.</summary>
    public IReadOnlyList<RankScope> ScopesOf(uint rankId)
    {
        var result = new List<RankScope>();
        if (!_scopesByRank.TryGetValue(rankId, out var ids))
            return result;

        foreach (var id in ids)
        {
            var scope = GetScope(id);
            if (scope != null)
                result.Add(scope);
        }

        return result;
    }

    /// <summary>The rewards attached to a (board, scope) pair, in link-id order.</summary>
    public IReadOnlyList<RankReward> RewardsOf(uint rankId, uint scopeId)
    {
        var result = new List<RankReward>();
        if (!_rewardsByRankScope.TryGetValue((rankId, scopeId), out var ids))
            return result;

        foreach (var id in ids)
        {
            var reward = GetReward(id);
            if (reward != null)
                result.Add(reward);
        }

        return result;
    }

    /// <summary>A board's scopes, each with the reward its first link names.</summary>
    public IReadOnlyList<(RankScope Scope, RankReward Reward)> ScopeRewardsOf(uint rankId)
    {
        var result = new List<(RankScope Scope, RankReward Reward)>();
        foreach (var scope in ScopesOf(rankId))
        {
            var reward = RewardsOf(rankId, scope.Id).FirstOrDefault();
            if (reward != null)
                result.Add((scope, reward));
        }

        return result;
    }

    private void LoadRanks(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT * FROM ranks";
        using var sqliteReader = command.ExecuteReader();
        using var reader = new SQLiteWrapperReader(sqliteReader);
        while (reader.Read())
        {
            var rank = new RankDefinition
            {
                Id = reader.GetUInt32("id"),
                Name = reader.GetString("name", string.Empty),
                StartYear = reader.GetInt32("st_year", 0),
                StartMonth = reader.GetInt32("st_month", 0),
                StartDay = reader.GetInt32("st_day", 0),
                StartHour = reader.GetInt32("st_hour", 0),
                StartMinute = reader.GetInt32("st_min", 0),
                EndYear = reader.GetInt32("ed_year", 0),
                EndMonth = reader.GetInt32("ed_month", 0),
                EndDay = reader.GetInt32("ed_day", 0),
                EndHour = reader.GetInt32("ed_hour", 0),
                EndMinute = reader.GetInt32("ed_min", 0),
                DayOfWeekId = reader.GetInt32("day_of_week_id", RankDayOfWeek.NoDay),
                StartTime = reader.GetInt32("start_time", 0),
                EndTime = reader.GetInt32("end_time", 0),
                ZoneGroupId = reader.GetUInt32("zone_group_id", 0),
                RankKindId = reader.GetInt32("rank_kind_id", 0),
                ResetWeek = reader.GetInt32("reset_week", 0),
                V1 = reader.GetString("v1", string.Empty),
                V2 = reader.GetString("v2", string.Empty),
                StartTimeAlarm = reader.GetInt32("start_time_alarm", 0),
                EndTimeAlarm = reader.GetInt32("end_time_alarm", 0),
                StartTimeAlarmMessage = reader.GetString("start_time_alarm_msg", string.Empty),
                EndTimeAlarmMessage = reader.GetString("end_time_alarm_msg", string.Empty)
            };

            if (!_ranks.TryAdd(rank.Id, rank))
                Logger.Warn("Duplicate ranking board id {0}", rank.Id);
        }
    }

    private void LoadScopes(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT * FROM rank_scopes";
        using var sqliteReader = command.ExecuteReader();
        using var reader = new SQLiteWrapperReader(sqliteReader);
        while (reader.Read())
        {
            var scope = new RankScope
            {
                Id = reader.GetUInt32("id"),
                Name = reader.GetString("name", string.Empty),
                ScopeFrom = reader.GetInt32("scope_from", 0),
                ScopeTo = reader.GetInt32("scope_to", 0)
            };

            if (!_scopes.TryAdd(scope.Id, scope))
                Logger.Warn("Duplicate rank scope id {0}", scope.Id);
        }
    }

    private void LoadRewards(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT * FROM rank_rewards";
        using var sqliteReader = command.ExecuteReader();
        using var reader = new SQLiteWrapperReader(sqliteReader);
        while (reader.Read())
        {
            var reward = new RankReward
            {
                Id = reader.GetUInt32("id"),
                AppellationId = reader.GetUInt32("appellation_id", 0),
                ItemId = reader.GetUInt32("item_id", 0),
                ItemGradeId = reader.GetInt32("item_grade_id", 0),
                ItemCount = reader.GetInt32("item_count", 0),
                Weeks = reader.GetInt32("weeks", 0),
                Name = reader.GetString("name", string.Empty)
            };

            if (!_rewards.TryAdd(reward.Id, reward))
                Logger.Warn("Duplicate rank reward id {0}", reward.Id);
        }
    }

    private void LoadScopeLinks(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT * FROM rank_scope_links ORDER BY id";
        using var sqliteReader = command.ExecuteReader();
        using var reader = new SQLiteWrapperReader(sqliteReader);
        while (reader.Read())
        {
            _scopeLinks.Add(new RankScopeLink(
                reader.GetUInt32("id"),
                reader.GetUInt32("rank_id"),
                reader.GetUInt32("rank_scope_id")));
        }
    }

    private void LoadRewardLinks(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT * FROM rank_reward_links ORDER BY id";
        using var sqliteReader = command.ExecuteReader();
        using var reader = new SQLiteWrapperReader(sqliteReader);
        while (reader.Read())
        {
            _rewardLinks.Add(new RankRewardLink(
                reader.GetUInt32("id"),
                reader.GetUInt32("rank_id"),
                reader.GetUInt32("rank_scope_id"),
                reader.GetUInt32("rank_reward_id")));
        }
    }

    private void IndexLinks()
    {
        foreach (var link in _scopeLinks)
        {
            if (!_scopes.ContainsKey(link.RankScopeId))
                Logger.Warn("rank_scope_links {0}: scope {1} does not exist", link.Id, link.RankScopeId);

            if (!_scopesByRank.TryGetValue(link.RankId, out var ids))
            {
                ids = [];
                _scopesByRank[link.RankId] = ids;
            }

            ids.Add(link.RankScopeId);
        }

        foreach (var link in _rewardLinks)
        {
            if (!_scopes.ContainsKey(link.RankScopeId))
                Logger.Warn("rank_reward_links {0}: scope {1} does not exist", link.Id, link.RankScopeId);
            if (!_rewards.ContainsKey(link.RankRewardId))
                Logger.Warn("rank_reward_links {0}: reward {1} does not exist", link.Id, link.RankRewardId);

            var key = (link.RankId, link.RankScopeId);
            if (!_rewardsByRankScope.TryGetValue(key, out var ids))
            {
                ids = [];
                _rewardsByRankScope[key] = ids;
            }

            ids.Add(link.RankRewardId);
        }
    }
}
