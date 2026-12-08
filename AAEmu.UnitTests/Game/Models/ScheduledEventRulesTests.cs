using AAEmu.Game.Models.Game.Schedules;

namespace AAEmu.UnitTests.Game.Models;

public class ScheduledEventRulesTests
{
    [Test]
    public async Task StartedAndEnded_AreTheSetDifferences()
    {
        var previous = new HashSet<int> { 1, 2 };
        var current = new HashSet<int> { 2, 3 };

        await Assert.That(ScheduledEventRules.Started(previous, current)).IsEquivalentTo(new[] { 3 });
        await Assert.That(ScheduledEventRules.Ended(previous, current)).IsEquivalentTo(new[] { 1 });
    }

    [Test]
    public async Task ClampMessage_FitsTheClientBuffer()
    {
        await Assert.That(ScheduledEventRules.ClampMessage(null)).IsEqualTo(string.Empty);
        await Assert.That(ScheduledEventRules.ClampMessage("")).IsEqualTo(string.Empty);
        await Assert.That(ScheduledEventRules.ClampMessage("hello")).IsEqualTo("hello");

        var longText = new string('x', ScheduledEventRules.MaxMessageLength + 10);
        await Assert.That(ScheduledEventRules.ClampMessage(longText).Length)
            .IsEqualTo(ScheduledEventRules.MaxMessageLength);
    }
}
