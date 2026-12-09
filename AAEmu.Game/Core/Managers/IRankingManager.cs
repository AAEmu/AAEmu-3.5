namespace AAEmu.Game.Core.Managers;

/// <summary>One persisted standing of a character on one ranking board and scoring period.</summary>
public sealed record RankScoreEntry(
    uint RankId,
    long PeriodStart,
    uint CharacterId,
    long PeriodEnd,
    uint AccountId,
    string Account,
    byte WorldId,
    int V1,
    int V2,
    long Updated);

/// <summary>
/// Score state of the authored ranking boards. Static definitions come from
/// <see cref="AAEmu.Game.GameData.RankingGameData"/>; this manager owns the scoring periods,
/// the per-character rows and the payout ledger.
/// </summary>
public interface IRankingManager : ILoadable
{
    /// <summary>Records an arena result on every open arena board of the zone group.</summary>
    int RecordArena(Models.Game.Char.Character character, uint zoneGroupId, int points, int wins);

    /// <summary>Records one catch on every open fishing board of the zone group.</summary>
    int RecordCatch(Models.Game.Char.Character character, uint zoneGroupId, float length, float weight);

    /// <summary>Adds a score to one named board (GM/testing surface).</summary>
    bool AddScore(Models.Game.Char.Character character, uint rankId, int v1, int v2);

    RankScoreEntry GetScore(uint rankId, uint characterId);

    /// <summary>The current period's standing, best first.</summary>
    IReadOnlyList<RankScoreEntry> GetTop(uint rankId, int count, DateTime nowUtc);

    bool IsPaid(uint rankId, long periodStart);

    void MarkPaid(uint rankId, long periodStart, long paidAt);

    /// <summary>Mails the rewards of every closed, unpaid period. Returns the number of letters.</summary>
    int PayClosedPeriods(DateTime nowUtc);

    /// <summary>Broadcasts the board alarms crossed between the two tick moments.</summary>
    int SendDueAlarms(DateTime prevTick, DateTime nowUtc);
}
