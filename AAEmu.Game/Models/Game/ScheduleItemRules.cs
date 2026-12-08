namespace AAEmu.Game.Models.Game;

/// <summary>
/// Pure rules of the event timer: term length, claim readiness, accumulation clamp and the UTC
/// day reset key. Kept apart from the manager so they can be tested without a database.
/// </summary>
public static class ScheduleItemRules
{
    /// <summary>Online seconds needed for one receipt of a row.</summary>
    public static int TermSeconds(int giveTermMinutes) => Math.Max(0, giveTermMinutes) * 60;

    /// <summary>A receipt is ready once the term is full and the row still has receipts left.</summary>
    public static bool CanTake(byte gave, int giveMax, int cumulated, int giveTermMinutes) =>
        gave < giveMax && cumulated >= TermSeconds(giveTermMinutes);

    /// <summary>
    /// Adds online seconds, clamped to <c>0..term</c>. A term of 0 never accumulates.
    /// </summary>
    public static int TickCumulated(int cumulated, int giveTermMinutes, int addSeconds)
    {
        var cap = TermSeconds(giveTermMinutes);
        if (cap <= 0)
            return 0;

        var sum = (long)cumulated + addSeconds;
        return (int)Math.Clamp(sum, 0, cap);
    }

    /// <summary>Whether a saved row belongs to an earlier UTC day.</summary>
    public static bool NeedsDailyReset(long updatedUnixSeconds, DateTime nowUtc)
    {
        if (updatedUnixSeconds <= 0)
            return true;

        var updated = DateTimeOffset.FromUnixTimeSeconds(updatedUnixSeconds).UtcDateTime;
        return updated.Date != nowUtc.Date;
    }
}
