namespace AAEmu.Game.Models.Game;

/// <summary>Account-wide attendance calendar rules: one slot per day of the current month.</summary>
public static class AttendanceRules
{
    public const int DaysInMonth = 31;

    public static long[] EmptyMonth() => new long[DaysInMonth];

    public static int DayIndex(DateTime now) => Math.Clamp(now.Day - 1, 0, DaysInMonth - 1);

    /// <summary>Applies today's timestamp; an already marked day keeps its first timestamp.</summary>
    public static long[] ApplyDay(long[] days, int dayIndex, long attendedAt)
    {
        var result = days is { Length: DaysInMonth } ? days : EmptyMonth();
        if (dayIndex < 0 || dayIndex >= DaysInMonth || result[dayIndex] != 0)
            return result;

        result[dayIndex] = attendedAt;
        return result;
    }
}
