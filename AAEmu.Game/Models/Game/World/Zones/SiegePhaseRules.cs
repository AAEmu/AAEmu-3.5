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

/// <summary>One weekly auction → declare → warmup → siege → peace cycle.</summary>
public readonly record struct SiegeCycle(
    DateTime AuctionStart,
    DateTime DeclareStart,
    DateTime WarmupStart,
    DateTime SiegeStart,
    DateTime SiegeEnd)
{
    /// <summary>When the next cycle's auction starts and this cycle's peace ends.</summary>
    public DateTime PeaceEnd => AuctionStart.AddDays(7);

    /// <summary>
    /// Wire durations in seconds: [auction, declare, warmup, siege, peace]. The client derives
    /// a period's window as <c>started + sum(durations before/through it)</c>.
    /// </summary>
    public int[] Durations =>
    [
        Seconds(DeclareStart - AuctionStart),
        Seconds(WarmupStart - DeclareStart),
        Seconds(SiegeStart - WarmupStart),
        Seconds(SiegeEnd - SiegeStart),
        Seconds(PeaceEnd - SiegeEnd)
    ];

    private static int Seconds(TimeSpan span) =>
        (int)Math.Clamp(span.TotalSeconds, 0, int.MaxValue);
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

    /// <summary>The start of the phase that contains <paramref name="now"/>.</summary>
    public static DateTime GetPhaseStart(SiegeSchedule schedule, DateTime now)
    {
        if (schedule == null)
            return DateTime.MinValue;

        var start = DateTime.MinValue;
        foreach (var (transition, _) in BuildTransitions(schedule, now))
        {
            if (transition <= now)
                start = transition;
            else
                break;
        }

        return start;
    }

    /// <summary>
    /// The cycle that contains <paramref name="now"/>. After a siege the previous cycle still
    /// describes the peace until the next auction, so that cycle is returned.
    /// </summary>
    public static SiegeCycle GetCycle(SiegeSchedule schedule, DateTime now)
    {
        if (schedule == null)
            return default;

        var weekStart = now.Date.AddDays(-(int)now.DayOfWeek);
        SiegeCycle? next = null;

        for (var weekOffset = -WeeksAround; weekOffset <= WeeksAround; weekOffset++)
        {
            var cycle = BuildCycle(schedule, weekStart.AddDays(7 * weekOffset));
            if (cycle.AuctionStart <= now && now < cycle.PeaceEnd)
                return cycle;

            if (cycle.AuctionStart > now &&
                (next == null || cycle.AuctionStart < next.Value.AuctionStart))
                next = cycle;
        }

        return next ?? default;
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
            var cycle = BuildCycle(schedule, weekStart.AddDays(7 * weekOffset));

            transitions.Add((cycle.AuctionStart, SiegePhase.Auction));
            transitions.Add((cycle.DeclareStart, SiegePhase.Declare));
            transitions.Add((cycle.WarmupStart, SiegePhase.Warmup));
            transitions.Add((cycle.SiegeStart, SiegePhase.Siege));
            transitions.Add((cycle.SiegeEnd, SiegePhase.Peace));
        }

        transitions.Sort((a, b) => a.Start.CompareTo(b.Start));
        return transitions;
    }

    /// <summary>Wire period ids: 0 none, 1 auction, 2 declare, 3 warmup, 4 siege, 5 peace.</summary>
    public static byte ToWirePeriod(SiegePhase phase, bool owned) => phase switch
    {
        SiegePhase.Auction => 1,
        SiegePhase.Declare => 2,
        SiegePhase.Warmup => 3,
        SiegePhase.Siege => 4,
        _ => owned ? (byte)5 : (byte)0
    };

    private static SiegeCycle BuildCycle(SiegeSchedule schedule, DateTime weekStart)
    {
        var auction = At(weekStart, schedule.StartAuctionWeekday, schedule.StartAuctionHour, schedule.StartAuctionMin);
        var declare = At(weekStart, schedule.StartDeclareWeekday, schedule.StartDeclareHour, schedule.StartDeclareMin);
        var warmup = At(weekStart, schedule.StartWarmupWeekday, schedule.StartWarmupHour, schedule.StartWarmupMin);
        var siege = At(weekStart, schedule.StartSiegeWeekday, schedule.StartSiegeHour, schedule.StartSiegeMin);

        return new SiegeCycle(auction, declare, warmup, siege, siege + schedule.SiegeDuration);
    }

    private static DateTime At(DateTime weekStart, int weekday, int hour, int minute) =>
        weekStart.AddDays(Math.Clamp(weekday, 0, 6))
            .AddHours(Math.Clamp(hour, 0, 23))
            .AddMinutes(Math.Clamp(minute, 0, 59));
}
