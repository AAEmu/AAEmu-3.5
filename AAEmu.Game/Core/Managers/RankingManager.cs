using AAEmu.Commons.Utils;
using AAEmu.Commons.Utils.DB;
using AAEmu.Game.Core.Managers.World;
using AAEmu.Game.Core.Packets.G2C;
using AAEmu.Game.GameData;
using AAEmu.Game.GameData.Framework;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.Items;
using AAEmu.Game.Models.Game.Mails;
using AAEmu.Game.Models.Game.Ranking;

using NLog;

namespace AAEmu.Game.Core.Managers;

/// <summary>
/// Persistent ranking scores and payouts. The authored board calendar lives in
/// <see cref="RankDefinition"/>; this manager keys each standing by the board and the start of
/// the scoring period so a reset starts a new row while the finished one stays for frozen
/// standings and payouts.
/// </summary>
public class RankingManager(IGameDataManager gameDataManager) : Singleton<RankingManager>, IRankingManager
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    private readonly IGameDataManager _gameDataManager = gameDataManager;
    private readonly object _sync = new();
    private readonly Dictionary<(uint RankId, long PeriodStart), Dictionary<uint, RankScoreEntry>> _scores = [];
    private readonly HashSet<(uint RankId, long PeriodStart)> _paid = [];
    private readonly Dictionary<(uint RankId, byte Kind), long> _alarms = [];
    private DateTime _lastAlarmTick = DateTime.UtcNow;
    private bool _loaded;

    private const string RewardMailSender = "Ranking Rewards";
    private const string RewardMailTitle = "Ranking Reward";

    public void Load()
    {
        if (_loaded)
            return;

        Logger.Info("Loading ranking scores...");
        lock (_sync)
        {
            _scores.Clear();
            _paid.Clear();
            _alarms.Clear();
            LoadScoresLocked();
            LoadPayoutsLocked();
        }

        TickManager.Instance.OnTick.Subscribe(RankingTick, TimeSpan.FromMinutes(1), true);

        Logger.Info("Loaded ranking scores ({0} periods, {1} paid periods)", _scores.Count, _paid.Count);
        _loaded = true;
    }

    public int RecordArena(Character character, uint zoneGroupId, int points, int wins) =>
        Record(character, RankKind.Arena, zoneGroupId, points, wins);

    public int RecordCatch(Character character, uint zoneGroupId, float length, float weight)
    {
        // A catch is measured in whole units; a non-finite or non-positive measure is not a result.
        var roundsLength = float.IsFinite(length) && length > 0f ? (int)MathF.Round(length) : 0;
        var roundsWeight = float.IsFinite(weight) && weight > 0f ? (int)MathF.Round(weight) : 0;
        var changed = 0;

        if (roundsLength > 0)
            changed += Record(character, RankKind.FishingLength, zoneGroupId, roundsLength, 0);
        if (roundsWeight > 0)
            changed += Record(character, RankKind.FishingWeight, zoneGroupId, roundsWeight, 0);

        return changed;
    }

    public bool AddScore(Character character, uint rankId, int v1, int v2)
    {
        if (character == null)
            return false;

        var board = RankingGameData.Instance.GetRank(rankId);
        if (board is not { } rank || rank.Kind is not { } kind || !rank.IsSupported)
            return false;

        // Administrative/testing surface: the caller names the board, so the zone check uses the
        // board's own zone group. The period still follows the authored calendar.
        var now = DateTime.UtcNow;
        var period = rank.PeriodAt(now);
        if (period is not { } winningPeriod)
            return false;

        if (!RankScoreRules.Contributes(kind, v1, v2))
            return false;

        return ApplyLocked(character, rank, kind, winningPeriod, v1, v2, now);
    }

    public RankScoreEntry GetScore(uint rankId, uint characterId)
    {
        var board = RankingGameData.Instance.GetRank(rankId);
        var period = board?.PeriodAt(DateTime.UtcNow);
        if (period is not { } p)
            return null;

        lock (_sync)
        {
            if (!_scores.TryGetValue((rankId, Unix(p.Start)), out var rows))
                return null;
            return rows.GetValueOrDefault(characterId);
        }
    }

    public IReadOnlyList<RankScoreEntry> GetTop(uint rankId, int count, DateTime nowUtc)
    {
        if (count <= 0)
            return [];

        var board = RankingGameData.Instance.GetRank(rankId);
        var period = board?.PeriodAt(nowUtc);
        if (period is not { } p)
            return [];

        lock (_sync)
        {
            if (!_scores.TryGetValue((rankId, Unix(p.Start)), out var rows))
                return [];

            return rows.Values
                .OrderByDescending(row => row.V1)
                .ThenByDescending(row => row.V2)
                .ThenBy(row => row.Updated)
                .Take(count)
                .ToList();
        }
    }

    public bool IsPaid(uint rankId, long periodStart)
    {
        lock (_sync)
            return _paid.Contains((rankId, periodStart));
    }

    public void MarkPaid(uint rankId, long periodStart, long paidAt)
    {
        lock (_sync)
        {
            if (_paid.Contains((rankId, periodStart)))
                return;

            try
            {
                using var connection = MySQL.CreateConnection();
                using var command = connection.CreateCommand();
                command.CommandText =
                    "INSERT INTO `rank_period_payouts` (`rank_id`, `period_start`, `paid_at`) " +
                    "VALUES (@rank, @start, @paid) ON DUPLICATE KEY UPDATE `paid_at` = VALUES(`paid_at`)";
                command.Parameters.AddWithValue("@rank", rankId);
                command.Parameters.AddWithValue("@start", periodStart);
                command.Parameters.AddWithValue("@paid", paidAt);
                command.ExecuteNonQuery();
            }
            catch (Exception exception)
            {
                Logger.Error(exception, "Could not record the paid ranking period {0}/{1}", rankId, periodStart);
                return;
            }

            _paid.Add((rankId, periodStart));
        }
    }

    /// <summary>
    /// Mails the rewards of every closed, unpaid period once. The period is recorded as paid
    /// before the letters are built, so a failing letter is skipped rather than duplicated on
    /// the next tick. Only item rewards are granted; appellations are logged and skipped.
    /// </summary>
    public int PayClosedPeriods(DateTime nowUtc)
    {
        var letters = new List<(uint RankId, uint CharacterId)>();
        lock (_sync)
        {
            foreach (var (key, rows) in _scores)
            {
                if (_paid.Contains(key))
                    continue;

                var board = RankingGameData.Instance.GetRank(key.RankId);
                if (board is not { } rank || !rank.IsSupported)
                    continue;

                if (rows.Values.All(row => row.PeriodEnd > Unix(nowUtc)))
                    continue;

                MarkPaid(key.RankId, key.PeriodStart, Unix(nowUtc));

                var ranked = rows.Values
                    .OrderByDescending(row => row.V1)
                    .ThenByDescending(row => row.V2)
                    .ThenBy(row => row.Updated)
                    .ThenBy(row => row.CharacterId)
                    .ToList();
                var scopes = RankingGameData.Instance.ScopeRewardsOf(key.RankId);

                for (var index = 0; index < ranked.Count; index++)
                {
                    var place = index + 1;
                    var pair = scopes.FirstOrDefault(entry => entry.Scope.Contains(place));
                    if (pair.Reward == null)
                        continue;

                    if (SendReward(rank, ranked[index].CharacterId, place, pair.Reward))
                        letters.Add((key.RankId, ranked[index].CharacterId));
                }
            }
        }

        foreach (var letter in letters)
            WorldManager.Instance.GetCharacterById(letter.CharacterId)?.SendPacket(new SCRankRewardMailPacket(letter.RankId));

        return letters.Count;
    }

    /// <summary>Broadcasts each authored alarm crossing at most once per board, kind and period.</summary>
    public int SendDueAlarms(DateTime prevTick, DateTime nowUtc)
    {
        if (nowUtc <= prevTick)
            return 0;

        var due = new List<(uint RankId, byte Kind)>();
        lock (_sync)
        {
            foreach (var board in RankingGameData.Instance.SupportedRanks)
            {
                var startMessage = !string.IsNullOrWhiteSpace(board.StartTimeAlarmMessage);
                var endMessage = !string.IsNullOrWhiteSpace(board.EndTimeAlarmMessage);
                if (!startMessage && !endMessage)
                    continue;

                var period = board.PeriodAt(nowUtc);
                if (period is not { } p)
                    continue;

                foreach (var window in board.WindowsNear(nowUtc))
                {
                    if (startMessage && Crossed(window.Start.AddMinutes(board.StartTimeAlarm), prevTick, nowUtc))
                        QueueAlarm(due, board.Id, 0, Unix(p.Start));
                    if (endMessage && Crossed(window.End.AddMinutes(board.EndTimeAlarm), prevTick, nowUtc))
                        QueueAlarm(due, board.Id, 1, Unix(p.Start));
                }
            }
        }

        foreach (var (rankId, kind) in due)
            WorldManager.Instance.BroadcastPacketToServer(new SCRankAlarmPacket(rankId, kind));

        return due.Count;
    }

    private void QueueAlarm(List<(uint RankId, byte Kind)> due, uint rankId, byte kind, long periodStart)
    {
        if (_alarms.TryGetValue((rankId, kind), out var sentPeriod) && sentPeriod == periodStart)
            return;

        _alarms[(rankId, kind)] = periodStart;
        due.Add((rankId, kind));
    }

    private static bool Crossed(DateTime moment, DateTime prevTick, DateTime nowUtc) =>
        moment > prevTick && moment <= nowUtc;

    private void RankingTick(TimeSpan delta)
    {
        var now = DateTime.UtcNow;
        var prev = _lastAlarmTick;
        _lastAlarmTick = now;

        try
        {
            var paid = PayClosedPeriods(now);
            if (paid > 0)
                Logger.Info("Ranking: mailed {0} period reward(s)", paid);
        }
        catch (Exception exception)
        {
            Logger.Error(exception, "Ranking payout failed");
        }

        try
        {
            var alarms = SendDueAlarms(prev, now);
            if (alarms > 0)
                Logger.Info("Ranking: sent {0} board alarm(s)", alarms);
        }
        catch (Exception exception)
        {
            Logger.Error(exception, "Ranking alarm tick failed");
        }
    }

    private static bool SendReward(RankDefinition board, uint characterId, int place, RankReward reward)
    {
        if (reward.AppellationId != 0)
            Logger.Warn("Ranking reward {0} grants appellation {1}, which is not supported", reward.Id, reward.AppellationId);

        if (reward.ItemId == 0 || reward.ItemCount <= 0)
            return false;

        var receiverName = NameManager.Instance.GetCharacterName(characterId);
        if (string.IsNullOrEmpty(receiverName))
        {
            Logger.Warn("Ranking reward {0}: character {1} has no name; not mailed", reward.Id, characterId);
            return false;
        }

        var grade = reward.ItemGradeId is >= 0 and <= byte.MaxValue ? (byte)reward.ItemGradeId : (byte)0;
        var item = ItemManager.Instance.Create(reward.ItemId, reward.ItemCount, grade, true);
        if (item == null)
        {
            Logger.Warn("Ranking reward {0}: item template {1} does not exist; not mailed", reward.Id, reward.ItemId);
            return false;
        }

        item.OwnerId = characterId;
        item.SlotType = SlotType.Mail;

        var mail = new BaseMail
        {
            MailType = MailType.SysExpress,
            Title = RewardMailTitle,
            ReceiverName = receiverName
        };
        mail.Header.SenderId = 0;
        mail.Header.SenderName = RewardMailSender;
        mail.Header.ReceiverId = characterId;
        mail.Body.Text = $"Reward for place {place} on the {board.Name} ranking.";
        mail.Body.SendDate = DateTime.UtcNow;
        mail.Body.RecvDate = DateTime.UtcNow;
        mail.Body.Attachments.Add(item);

        if (mail.Send())
            return true;

        Logger.Warn("Ranking reward {0}: letter to {1} ({2}) could not be sent", reward.Id, receiverName, characterId);
        return false;
    }

    private int Record(Character character, RankKind kind, uint zoneGroupId, int addV1, int addV2)
    {
        if (character == null || !RankScoreRules.Contributes(kind, addV1, addV2))
            return 0;

        var now = DateTime.UtcNow;
        var changed = 0;
        foreach (var board in RankingGameData.Instance.SupportedRanks)
        {
            if (board.Kind != kind || board.ZoneGroupId != zoneGroupId || !board.IsOpenAt(now))
                continue;

            if (board.PeriodAt(now) is not { } period)
                continue;

            if (ApplyLocked(character, board, kind, period, addV1, addV2, now))
                changed++;
        }

        return changed;
    }

    private bool ApplyLocked(Character character, RankDefinition board, RankKind kind, RankWindow period,
        int addV1, int addV2, DateTime now)
    {
        lock (_sync)
        {
            var key = (board.Id, Unix(period.Start));
            if (!_scores.TryGetValue(key, out var rows))
            {
                rows = [];
                _scores[key] = rows;
            }

            var current = rows.GetValueOrDefault(character.Id);
            var (v1, v2) = RankScoreRules.Merge(kind, current?.V1 ?? 0, current?.V2 ?? 0, addV1, addV2);
            if (current != null && current.V1 == v1 && current.V2 == v2)
                return false;

            var entry = new RankScoreEntry(
                board.Id,
                key.Item2,
                character.Id,
                Unix(period.End),
                (uint)character.AccountId,
                character.Name,
                (byte)character.Transform.WorldId,
                v1,
                v2,
                Unix(now));

            rows[character.Id] = entry;
            UpsertScore(entry);
            return true;
        }
    }

    private void LoadScoresLocked()
    {
        using var connection = MySQL.CreateConnection();
        using var command = connection.CreateCommand();
        command.CommandText =
            "SELECT `rank_id`, `period_start`, `character_id`, `period_end`, `account_id`, " +
            "`account`, `world_id`, `v1`, `v2`, `updated` FROM `character_rank_scores`";

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            var entry = new RankScoreEntry(
                reader.GetUInt32(0),
                reader.GetInt64(1),
                reader.GetUInt32(2),
                reader.GetInt64(3),
                reader.GetUInt32(4),
                reader.GetString(5),
                (byte)reader.GetInt32(6),
                reader.GetInt32(7),
                reader.GetInt32(8),
                reader.GetInt64(9));

            var key = (entry.RankId, entry.PeriodStart);
            if (!_scores.TryGetValue(key, out var rows))
            {
                rows = [];
                _scores[key] = rows;
            }

            rows[entry.CharacterId] = entry;
        }
    }

    private void LoadPayoutsLocked()
    {
        using var connection = MySQL.CreateConnection();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT `rank_id`, `period_start` FROM `rank_period_payouts`";

        using var reader = command.ExecuteReader();
        while (reader.Read())
            _paid.Add((reader.GetUInt32(0), reader.GetInt64(1)));
    }

    private static void UpsertScore(RankScoreEntry entry)
    {
        using var connection = MySQL.CreateConnection();
        using var command = connection.CreateCommand();
        command.CommandText =
            "INSERT INTO `character_rank_scores` (`rank_id`, `period_start`, `character_id`, " +
            "`period_end`, `account_id`, `account`, `world_id`, `v1`, `v2`, `updated`) VALUES " +
            "(@rank, @start, @character, @end, @accountId, @account, @world, @v1, @v2, @updated) " +
            "ON DUPLICATE KEY UPDATE `period_end` = VALUES(`period_end`), " +
            "`account_id` = VALUES(`account_id`), `account` = VALUES(`account`), " +
            "`world_id` = VALUES(`world_id`), `v1` = VALUES(`v1`), `v2` = VALUES(`v2`), " +
            "`updated` = VALUES(`updated`)";
        command.Parameters.AddWithValue("@rank", entry.RankId);
        command.Parameters.AddWithValue("@start", entry.PeriodStart);
        command.Parameters.AddWithValue("@character", entry.CharacterId);
        command.Parameters.AddWithValue("@end", entry.PeriodEnd);
        command.Parameters.AddWithValue("@accountId", entry.AccountId);
        command.Parameters.AddWithValue("@account", entry.Account);
        command.Parameters.AddWithValue("@world", entry.WorldId);
        command.Parameters.AddWithValue("@v1", entry.V1);
        command.Parameters.AddWithValue("@v2", entry.V2);
        command.Parameters.AddWithValue("@updated", entry.Updated);
        command.ExecuteNonQuery();
    }

    private static long Unix(DateTime moment) => new DateTimeOffset(moment).ToUnixTimeSeconds();
}
