using AAEmu.Game.Models.Game.World.Zones;

namespace AAEmu.UnitTests.Game.Models;

public class SiegeSealRulesTests
{
    private static SiegeSchedule Schedule() => new()
    {
        ZoneGroupId = 33,
        DefenseTicketId = 21314,
        OffenseTicketId = 21318
    };

    [Test]
    public async Task SealsComeFromTheAuthoredSideTicket()
    {
        await Assert.That(SiegeSealRules.SealItemId(Schedule(), true)).IsEqualTo(21314u);
        await Assert.That(SiegeSealRules.SealItemId(Schedule(), false)).IsEqualTo(21318u);
    }

    [Test]
    public async Task MissingScheduleOrTicketHasNoSeal()
    {
        await Assert.That(SiegeSealRules.SealItemId(null, true)).IsEqualTo(0u);

        var schedule = Schedule();
        schedule.DefenseTicketId = 0;
        await Assert.That(SiegeSealRules.SealItemId(schedule, true)).IsEqualTo(0u);
    }

    [Test]
    public async Task EntitlementNeedsTheEnlistingExpedition()
    {
        await Assert.That(SiegeSealRules.IsEntitled(77, 77)).IsTrue();
        await Assert.That(SiegeSealRules.IsEntitled(77, 88)).IsFalse();
        await Assert.That(SiegeSealRules.IsEntitled(77, 0)).IsFalse();
    }
}
