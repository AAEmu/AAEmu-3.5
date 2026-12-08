namespace AAEmu.Game.Models.Game.World.Zones;

/// <summary>Phase of the weekly siege cycle of a territory.</summary>
public enum SiegePhase
{
    /// <summary>After the siege until the next auction: the owner keeps the dominion.</summary>
    Peace = 0,
    Auction = 1,
    Declare = 2,
    Warmup = 3,
    Siege = 4
}

/// <summary>Computes the current siege phase and the next transition from a weekly schedule.</summary>
public static class SiegePhaseRules
{
    /// <summary>How many weeks before and after the reference week are generated (covers wrap).</summary>
    private const int WeeksAround = 2;

    /// <summary>
    /// The phase at <paramref name="now"/> and the time the next phase starts.
    /// </summary>
    public static (SiegePhase Phase, DateTime Until) GetPhase(SiegeSchedule schedule, DateTime now)
    {
        if (schedule == null)
            return (SiegePhase.Peace, DateTime.MaxValue);

        var transitions = BuildTransitions(schedule, now);

        var current = (Phase: SiegePhase.Peace, Start: DateTime.MinValue);
        var until = DateTime.MaxValue;
        foreach (var (start, phase) in transitions)
        {
            if (start <= now)
            {
                current = (phase, start);
                continue;
            }

            until = start;
            break;
        }

        return (current.Phase, until);
    }

    /// <summary>
    /// All phase transitions around <paramref name="now"/>, sorted by start time. A transition
    /// starts its phase; the siege end starts <see cref="SiegePhase.Peace"/>.
    /// </summary>
    public static List<(DateTime Start, SiegePhase Phase)> BuildTransitions(SiegeSchedule schedule, DateTime now)
    {
        var transitions = new List<(DateTime Start, SiegePhase Phase)>();

        // Most recent Sunday 00:00; native weekday numbering is Sunday = 0.
        var weekStart = now.Date.AddDays(-(int)now.DayOfWeek);

        for (var weekOffset = -WeeksAround; weekOffset <= WeeksAround; weekOffset++)
        {
            var start = weekStart.AddDays(7 * weekOffset);
            var auction = At(start, schedule.StartAuctionWeekday, schedule.StartAuctionHour, schedule.StartAuctionMin);
            var declare = At(start, schedule.StartDeclareWeekday, schedule.StartDeclareHour, schedule.StartDeclareMin);
            var warmup = At(start, schedule.StartWarmupWeekday, schedule.StartWarmupHour, schedule.StartWarmupMin);
            var siege = At(start, schedule.StartSiegeWeekday, schedule.StartSiegeHour, schedule.StartSiegeMin);

            transitions.Add((auction, SiegePhase.Auction));
            transitions.Add((declare, SiegePhase.Declare));
            transitions.Add((warmup, SiegePhase.Warmup));
            transitions.Add((siege, SiegePhase.Siege));
            transitions.Add((siege + schedule.SiegeDuration, SiegePhase.Peace));
        }

        transitions.Sort((a, b) => a.Start.CompareTo(b.Start));
        return transitions;
    }

    private static DateTime At(DateTime weekStart, int weekday, int hour, int minute) =>
        weekStart.AddDays(Math.Clamp(weekday, 0, 6))
            .AddHours(Math.Clamp(hour, 0, 23))
            .AddMinutes(Math.Clamp(minute, 0, 59));
}
