using AAEmu.Game.Models.Game.Ranking;

namespace AAEmu.UnitTests.Game.Models;

/// <summary>
/// Pure calendar rules of <see cref="RankDefinition"/>: the authored lifetime, the
/// <c>reset_week</c> scoring period and the day/time slot the board is open in.
/// </summary>
public class RankPeriodRulesTests
{
    private static DateTime Ts(string value) =>
        DateTime.Parse(value, System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.AssumeUniversal | System.Globalization.DateTimeStyles.AdjustToUniversal);

    private static RankDefinition Arena() => new()
    {
        Id = 1,
        Name = "arena",
        StartYear = 2014,
        StartMonth = 1,
        StartDay = 6,
        StartHour = 8,
        StartMinute = 0,
        DayOfWeekId = RankDayOfWeek.NoDay,
        StartTime = 0,
        EndTime = 0,
        ZoneGroupId = 77,
        RankKindId = (int)RankKind.Arena,
        ResetWeek = 4,
        V1 = "score",
        V2 = "wins"
    };

    private static RankDefinition Fishing() => new()
    {
        Id = 2,
        Name = "fishing",
        StartYear = 2013,
        StartMonth = 11,
        StartDay = 4,
        StartHour = 8,
        StartMinute = 0,
        EndYear = 2014,
        EndMonth = 1,
        EndDay = 1,
        EndHour = 0,
        EndMinute = 0,
        DayOfWeekId = RankDayOfWeek.Saturday,
        StartTime = 20,
        EndTime = 22,
        ZoneGroupId = 49,
        RankKindId = (int)RankKind.FishingLength,
        ResetWeek = 1,
        StartTimeAlarm = -5,
        V1 = "length"
    };

    private static RankDefinition Racing() => new()
    {
        Id = 4,
        Name = "racing",
        StartYear = 2020,
        StartMonth = 1,
        StartDay = 1,
        StartHour = 1,
        StartMinute = 1,
        DayOfWeekId = RankDayOfWeek.NoDay,
        StartTime = 8,
        EndTime = 4,
        ZoneGroupId = 49,
        RankKindId = (int)RankKind.Racing,
        ResetWeek = 1,
        V1 = "best"
    };

    [Test]
    public async Task ArenaBoardAnchorsEveryFourWeeks()
    {
        var arena = Arena();

        await Assert.That(arena.IsSupported).IsTrue();
        await Assert.That(arena.IsDisabled).IsFalse();

        var first = arena.PeriodAt(Ts("2014-01-06 08:00:00"));
        await Assert.That(first.HasValue).IsTrue();
        await Assert.That(first!.Value.Start).IsEqualTo(Ts("2014-01-06 08:00:00"));
        await Assert.That(first.Value.End).IsEqualTo(Ts("2014-02-03 08:00:00"));
        await Assert.That(first.Value.Duration).IsEqualTo(TimeSpan.FromDays(28));

        // Strict start boundary: one second earlier the board has not opened.
        await Assert.That(arena.PeriodAt(Ts("2014-01-06 07:59:59"))).IsNull();
        await Assert.That(arena.IsOpenAt(Ts("2014-01-06 07:59:59"))).IsFalse();

        // The second period starts exactly four weeks later; the moment before belongs to the first.
        var second = arena.PeriodAt(Ts("2014-02-03 08:00:00"));
        await Assert.That(second!.Value.Start).IsEqualTo(Ts("2014-02-03 08:00:00"));
        await Assert.That(arena.PeriodAt(Ts("2014-02-03 07:59:59"))!.Value.Start)
            .IsEqualTo(Ts("2014-01-06 08:00:00"));

        // No day/time slot: the window is the whole period.
        var window = arena.WindowAt(Ts("2026-06-10 12:00:00"));
        await Assert.That(window.HasValue).IsTrue();
        await Assert.That(window!.Value.Duration).IsEqualTo(TimeSpan.FromDays(28));
    }

    [Test]
    public async Task FishingBoardUsesHalfOpenSaturdaySlot()
    {
        var fishing = Fishing();

        await Assert.That(fishing.IsSupported).IsTrue();
        await Assert.That(fishing.WindowAt(Ts("2013-11-09 19:59:59"))).IsNull();
        await Assert.That(fishing.IsOpenAt(Ts("2013-11-09 20:00:00"))).IsTrue();

        var window = fishing.WindowAt(Ts("2013-11-09 21:59:59"));
        await Assert.That(window!.Value.Start).IsEqualTo(Ts("2013-11-09 20:00:00"));
        await Assert.That(window.Value.End).IsEqualTo(Ts("2013-11-09 22:00:00"));

        // The end is exclusive and the weekly slot only recurs on Saturday.
        await Assert.That(fishing.IsOpenAt(Ts("2013-11-09 22:00:00"))).IsFalse();
        await Assert.That(fishing.IsOpenAt(Ts("2013-11-08 20:30:00"))).IsFalse();
        await Assert.That(fishing.IsOpenAt(Ts("2013-11-10 20:30:00"))).IsFalse();
        await Assert.That(fishing.IsOpenAt(Ts("2013-11-16 20:30:00"))).IsTrue();

        // The authored end disables the board permanently.
        foreach (var now in new[] { "2014-01-01 00:00:00", "2014-01-04 20:30:00", "2026-06-13 20:30:00" })
        {
            await Assert.That(fishing.PeriodAt(Ts(now))).IsNull();
            await Assert.That(fishing.WindowAt(Ts(now))).IsNull();
            await Assert.That(fishing.IsOpenAt(Ts(now))).IsFalse();
        }
    }

    [Test]
    public async Task RacingBoardIsUnsupportedAndCrossesMidnight()
    {
        var racing = Racing();

        await Assert.That(racing.Kind).IsEqualTo(RankKind.Racing);
        await Assert.That(racing.IsSupported).IsFalse();

        // 08:00 → 04:00 runs into the next day: 02:00 Saturday belongs to Friday's slot.
        var window = racing.WindowAt(Ts("2020-01-11 02:00:00"));
        await Assert.That(window.HasValue).IsTrue();
        await Assert.That(window!.Value.Start).IsEqualTo(Ts("2020-01-10 08:00:00"));
        await Assert.That(window.Value.End).IsEqualTo(Ts("2020-01-11 04:00:00"));
    }

    [Test]
    public async Task InvalidAuthoredDateDisablesTheBoard()
    {
        var broken = new RankDefinition
        {
            Id = 9,
            StartYear = 2014,
            StartMonth = 13,
            StartDay = 1
        };

        await Assert.That(broken.IsDisabled).IsTrue();
        await Assert.That(broken.Lifetime().IsValid).IsFalse();
        await Assert.That(broken.PeriodAt(Ts("2026-01-01 00:00:00"))).IsNull();
    }

    [Test]
    public async Task AuthoredEndHour24MeansMidnight()
    {
        var board = new RankDefinition
        {
            Id = 2,
            StartYear = 2015,
            StartMonth = 2,
            StartDay = 28,
            StartHour = 16,
            DayOfWeekId = RankDayOfWeek.Saturday,
            StartTime = 6,
            EndTime = 24,
            RankKindId = (int)RankKind.FishingLength,
            ResetWeek = 1
        };

        await Assert.That(board.IsOpenAt(Ts("2015-03-07 05:59:59"))).IsFalse();
        await Assert.That(board.IsOpenAt(Ts("2015-03-07 06:00:00"))).IsTrue();
        await Assert.That(board.IsOpenAt(Ts("2015-03-07 23:59:59"))).IsTrue();
        await Assert.That(board.IsOpenAt(Ts("2015-03-08 00:00:00"))).IsFalse();
    }
}
