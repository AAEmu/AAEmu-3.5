using AAEmu.Game.Models.Game;

namespace AAEmu.UnitTests.Game.Models;

public class ScheduleItemRulesTests
{
    [Test]
    public async Task TermSeconds_IsMinutesInSeconds()
    {
        await Assert.That(ScheduleItemRules.TermSeconds(30)).IsEqualTo(1800);
        await Assert.That(ScheduleItemRules.TermSeconds(0)).IsEqualTo(0);
        await Assert.That(ScheduleItemRules.TermSeconds(-5)).IsEqualTo(0);
    }

    [Test]
    public async Task CanTake_RequiresAFullTermAndReceiptsLeft()
    {
        await Assert.That(ScheduleItemRules.CanTake(0, 3, 1800, 30)).IsTrue();
        await Assert.That(ScheduleItemRules.CanTake(0, 3, 1799, 30)).IsFalse();
        await Assert.That(ScheduleItemRules.CanTake(3, 3, 1800, 30)).IsFalse();
    }

    [Test]
    public async Task TickCumulated_ClampsToTheTerm()
    {
        await Assert.That(ScheduleItemRules.TickCumulated(1740, 30, 60)).IsEqualTo(1800);
        await Assert.That(ScheduleItemRules.TickCumulated(1799, 30, 60)).IsEqualTo(1800);
        await Assert.That(ScheduleItemRules.TickCumulated(600, 30, 60)).IsEqualTo(660);
        await Assert.That(ScheduleItemRules.TickCumulated(10, 30, -60)).IsEqualTo(0);
        await Assert.That(ScheduleItemRules.TickCumulated(600, 0, 60)).IsEqualTo(0);
    }

    [Test]
    public async Task NeedsDailyReset_UsesTheUtcDay()
    {
        var now = new DateTime(2026, 12, 9, 12, 0, 0, DateTimeKind.Utc);
        var sameDay = new DateTimeOffset(2026, 12, 9, 1, 0, 0, TimeSpan.Zero).ToUnixTimeSeconds();
        var previousDay = new DateTimeOffset(2026, 12, 8, 23, 59, 0, TimeSpan.Zero).ToUnixTimeSeconds();

        await Assert.That(ScheduleItemRules.NeedsDailyReset(sameDay, now)).IsFalse();
        await Assert.That(ScheduleItemRules.NeedsDailyReset(previousDay, now)).IsTrue();
        await Assert.That(ScheduleItemRules.NeedsDailyReset(0, now)).IsTrue();
    }
}
