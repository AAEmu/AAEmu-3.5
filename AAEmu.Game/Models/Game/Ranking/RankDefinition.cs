namespace AAEmu.Game.Models.Game.Ranking;

/// <summary>
/// The authored <c>ranks.rank_kind_id</c> values. The client's table defines arena, racing and
/// two fishing boards; this server runs everything except racing.
/// </summary>
public enum RankKind
{
    Arena = 1,
    Racing = 2,
    FishingWeight = 3,
    FishingLength = 4
}

/// <summary>Day indices used by <c>ranks.day_of_week_id</c> (Sunday = 1 … Saturday = 7).</summary>
public static class RankDayOfWeek
{
    public const int Sunday = 1;
    public const int Monday = 2;
    public const int Tuesday = 3;
    public const int Wednesday = 4;
    public const int Thursday = 5;
    public const int Friday = 6;
    public const int Saturday = 7;

    /// <summary>Names no weekday: the board's slot recurs every day.</summary>
    public const int NoDay = 8;

    public static bool IsWeekday(int id) => id is >= Sunday and <= Saturday;

    public static DayOfWeek ToDayOfWeek(int id) => (DayOfWeek)(id - Sunday);
}

/// <summary>An authored absolute lifetime. <see cref="IsValid"/> false means the board is disabled.</summary>
public readonly record struct RankLifetime(bool IsValid, DateTime? From, DateTime? Until);

/// <summary>A half-open UTC window <c>[Start, End)</c>.</summary>
public readonly record struct RankWindow(DateTime Start, DateTime End)
{
    public bool Contains(DateTime moment) => Start <= moment && moment < End;

    public TimeSpan Duration => End - Start;
}

/// <summary>
/// One <c>ranks</c> row and the pure slot/period rules its calendar columns imply.
/// </summary>
/// <remarks>
/// All moments are UTC. The authored calendar fields are compared against a UTC instant and a
/// window is the half-open interval <c>[start, end)</c>. <c>start_time</c>/<c>end_time</c> are
/// whole hours; an end below the start runs into the next day. A board that names neither a day
/// nor a time window runs for the whole scoring period. The scoring period is anchored at the
/// authored start and repeats every <c>reset_week</c> weeks; <c>0</c> never starts over.
/// </remarks>
public class RankDefinition
{
    public uint Id { get; init; }
    public string Name { get; set; } = string.Empty;

    public int StartYear { get; init; }
    public int StartMonth { get; init; }
    public int StartDay { get; init; }
    public int StartHour { get; init; }
    public int StartMinute { get; init; }

    public int EndYear { get; init; }
    public int EndMonth { get; init; }
    public int EndDay { get; init; }
    public int EndHour { get; init; }
    public int EndMinute { get; init; }

    public int DayOfWeekId { get; init; }
    public int StartTime { get; init; }
    public int EndTime { get; init; }

    public uint ZoneGroupId { get; init; }
    public int RankKindId { get; init; }
    public int ResetWeek { get; init; }

    public string V1 { get; set; } = string.Empty;
    public string V2 { get; set; } = string.Empty;

    public int StartTimeAlarm { get; init; }
    public int EndTimeAlarm { get; init; }
    public string StartTimeAlarmMessage { get; set; } = string.Empty;
    public string EndTimeAlarmMessage { get; set; } = string.Empty;

    public RankKind? Kind => RankKindId switch
    {
        1 => RankKind.Arena,
        2 => RankKind.Racing,
        3 => RankKind.FishingWeight,
        4 => RankKind.FishingLength,
        _ => null
    };

    /// <summary>Whether this server runs the board (everything but racing).</summary>
    public bool IsSupported => Kind is not null and not RankKind.Racing;

    /// <summary>
    /// Reads the authored absolute lifetime (<c>st_*</c> .. <c>ed_*</c>) as UTC. An all-zero side
    /// is unbounded; a side with a positive component that is not a real date/time disables the
    /// board (<see cref="RankLifetime.IsValid"/> false) instead of widening it.
    /// </summary>
    public RankLifetime Lifetime()
    {
        if (!TryAuthoredDate(StartYear, StartMonth, StartDay, StartHour, StartMinute, out var from) ||
            !TryAuthoredDate(EndYear, EndMonth, EndDay, EndHour, EndMinute, out var until))
            return new RankLifetime(false, null, null);

        return new RankLifetime(true, from, until);
    }

    public bool IsDisabled => !Lifetime().IsValid;

    /// <summary>
    /// The <c>reset_week</c>-anchored scoring period containing <paramref name="moment"/>, clipped
    /// to the authored lifetime.
    /// </summary>
    public RankWindow? PeriodAt(DateTime moment)
    {
        var lifetime = Lifetime();
        if (!lifetime.IsValid)
            return null;
        if (lifetime.From.HasValue && moment < lifetime.From.Value)
            return null;
        if (lifetime.Until.HasValue && moment >= lifetime.Until.Value)
            return null;

        DateTime start;
        DateTime end;
        if (ResetWeek > 0)
        {
            var seconds = ResetWeek * 7L * 24L * 60L * 60L;
            var anchor = lifetime.From ?? DateTime.UnixEpoch;
            var periods = FloorDiv((moment - anchor).Ticks / TimeSpan.TicksPerSecond, seconds);
            try
            {
                start = anchor.AddSeconds(periods * seconds);
                end = start.AddSeconds(seconds);
            }
            catch (ArgumentOutOfRangeException)
            {
                return null;
            }
        }
        else
        {
            start = lifetime.From ?? DateTime.MinValue;
            end = lifetime.Until ?? DateTime.MaxValue;
        }

        if (lifetime.From.HasValue && start < lifetime.From.Value)
            start = lifetime.From.Value;
        if (lifetime.Until.HasValue && end > lifetime.Until.Value)
            end = lifetime.Until.Value;

        return start < end ? new RankWindow(start, end) : null;
    }

    /// <summary>
    /// The authored day/time slot that contains <paramref name="moment"/>, clipped to the scoring
    /// period and the authored lifetime. <c>null</c> while the board is closed.
    /// </summary>
    public RankWindow? WindowAt(DateTime moment)
    {
        var period = PeriodAt(moment);
        if (period is not { } p)
            return null;
        var slot = SlotAt(moment);
        if (slot is not { } s)
            return null;

        var start = s.Start > p.Start ? s.Start : p.Start;
        var end = s.End < p.End ? s.End : p.End;
        return start < end ? new RankWindow(start, end) : null;
    }

    public bool IsOpenAt(DateTime moment) => WindowAt(moment) is not null;

    /// <summary>
    /// The authored windows around <paramref name="moment"/> (the previous, current and next
    /// day), clipped to their scoring periods. This is the neighbourhood a ranking alarm needs.
    /// </summary>
    public IReadOnlyList<RankWindow> WindowsNear(DateTime moment)
    {
        var windows = new List<RankWindow>();
        if (IsDisabled)
            return windows;

        if (!RankDayOfWeek.IsWeekday(DayOfWeekId) && StartTime == EndTime)
        {
            foreach (var days in new[] { -1, 0, 1 })
            {
                var period = PeriodAt(moment.AddDays(days));
                if (period is { } p && !windows.Contains(p))
                    windows.Add(p);
            }

            return windows;
        }

        var midnight = moment.Date;
        foreach (var days in new[] { -1, 0, 1 })
        {
            var day = midnight.AddDays(days);
            if (RankDayOfWeek.IsWeekday(DayOfWeekId) && day.DayOfWeek != RankDayOfWeek.ToDayOfWeek(DayOfWeekId))
                continue;

            var slot = SlotOn(day);
            if (slot is not { } s)
                continue;

            // Probe the slot's middle so a slot straddling a period boundary finds the period it
            // mostly runs in; the window is then clipped to that period.
            var period = PeriodAt(s.Start.AddTicks(s.Duration.Ticks / 2));
            if (period is not { } p)
                continue;

            var start = s.Start > p.Start ? s.Start : p.Start;
            var end = s.End < p.End ? s.End : p.End;
            if (start >= end)
                continue;

            var window = new RankWindow(start, end);
            if (!windows.Contains(window))
                windows.Add(window);
        }

        return windows;
    }

    /// <summary>The recurring slot that contains <paramref name="moment"/> (weekly or daily).</summary>
    private RankWindow? SlotAt(DateTime moment)
    {
        if (!RankDayOfWeek.IsWeekday(DayOfWeekId) && StartTime == EndTime)
            return new RankWindow(DateTime.MinValue, DateTime.MaxValue);

        var midnight = moment.Date;
        var candidate = midnight;
        if (RankDayOfWeek.IsWeekday(DayOfWeekId))
        {
            var wanted = RankDayOfWeek.ToDayOfWeek(DayOfWeekId);
            var back = (int)moment.DayOfWeek - (int)wanted;
            candidate = midnight.AddDays(-Mod(back, 7));
        }

        if (SlotOn(candidate) is { } slot && slot.Contains(moment))
            return slot;

        // An end hour below the start hour runs past midnight, so an early-morning moment belongs
        // to the previous day's slot (the previous week's for a weekly board).
        if (EndTime < StartTime)
        {
            var previous = RankDayOfWeek.IsWeekday(DayOfWeekId)
                ? candidate.AddDays(-7)
                : candidate.AddDays(-1);
            if (SlotOn(previous) is { } previousSlot && previousSlot.Contains(moment))
                return previousSlot;
        }

        return null;
    }

    /// <summary>
    /// The slot of the day that starts at <paramref name="day"/>. <c>start == end</c> is the whole
    /// 24 hours; <c>end &lt; start</c> runs into the next day. Hours outside 0..23 are not a slot
    /// the table can mean.
    /// </summary>
    private RankWindow? SlotOn(DateTime day)
    {
        // The authored table uses 24 for "the end of the day"; any other value is an hour.
        if (StartTime is < 0 or > 23 || EndTime is < 0 or > 24)
            return null;

        var start = day.AddHours(StartTime);
        var hours = StartTime == EndTime
            ? 24
            : EndTime > StartTime
                ? EndTime - StartTime
                : 24 - StartTime + EndTime;
        return new RankWindow(start, start.AddHours(hours));
    }

    private static bool TryAuthoredDate(int year, int month, int day, int hour, int minute, out DateTime? value)
    {
        value = null;
        if (year == 0 && month == 0 && day == 0 && hour == 0 && minute == 0)
            return true;

        if (year <= 0 || month is < 1 or > 12 || hour is < 0 or > 23 || minute is < 0 or > 59)
            return false;
        if (day < 1 || day > DateTime.DaysInMonth(year, month))
            return false;

        value = new DateTime(year, month, day, hour, minute, 0, DateTimeKind.Utc);
        return true;
    }

    private static long FloorDiv(long value, long divisor)
    {
        var quotient = value / divisor;
        if (value % divisor != 0 && (value < 0) != (divisor < 0))
            quotient--;
        return quotient;
    }

    private static int Mod(int value, int divisor) => ((value % divisor) + divisor) % divisor;
}

/// <summary>Localized place band of a board (<c>rank_scopes</c>).</summary>
public class RankScope
{
    public uint Id { get; init; }
    public string Name { get; set; } = string.Empty;
    public int ScopeFrom { get; init; }
    public int ScopeTo { get; init; }

    public bool Contains(int place) => place >= ScopeFrom && place <= ScopeTo;
}

/// <summary>What a board's place range pays (<c>rank_rewards</c>).</summary>
public class RankReward
{
    public uint Id { get; init; }
    public uint AppellationId { get; init; }
    public uint ItemId { get; init; }
    public int ItemGradeId { get; init; }
    public int ItemCount { get; init; }
    /// <summary>How many weeks the reward lasts (the client authors 4 on arena rewards).</summary>
    public int Weeks { get; init; }
    public string Name { get; set; } = string.Empty;
}

public readonly record struct RankScopeLink(uint Id, uint RankId, uint RankScopeId);

public readonly record struct RankRewardLink(uint Id, uint RankId, uint RankScopeId, uint RankRewardId);
