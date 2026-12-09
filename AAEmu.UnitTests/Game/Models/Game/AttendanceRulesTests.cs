using AAEmu.Game.Models.Game;

namespace AAEmu.UnitTests.Game.Models.Game;

public class AttendanceRulesTests
{
    [Test]
    public async Task EmptyMonthHasThirtyOneSlots()
    {
        var days = AttendanceRules.EmptyMonth();

        await Assert.That(days.Length).IsEqualTo(AttendanceRules.DaysInMonth);
        await Assert.That(days.All(value => value == 0)).IsTrue();
    }

    [Test]
    public async Task ApplyDayKeepsTheFirstTimestamp()
    {
        var days = AttendanceRules.EmptyMonth();

        AttendanceRules.ApplyDay(days, 4, 100);
        AttendanceRules.ApplyDay(days, 4, 200);

        await Assert.That(days[4]).IsEqualTo(100L);
        await Assert.That(days.Count(value => value != 0)).IsEqualTo(1);
    }

    [Test]
    public async Task DayIndexIsZeroBasedAndClamped()
    {
        await Assert.That(AttendanceRules.DayIndex(new DateTime(2026, 12, 1))).IsEqualTo(0);
        await Assert.That(AttendanceRules.DayIndex(new DateTime(2026, 12, 31))).IsEqualTo(30);
    }
}
