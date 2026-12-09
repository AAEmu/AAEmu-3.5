using AAEmu.Game.Models.Game.Units;

namespace AAEmu.UnitTests.Game.Models;

public class InteractionReachRulesTests
{
    [Test]
    public async Task Reach_IsThreeMetresPlusTheModelRadius()
    {
        await Assert.That(InteractionReachRules.Reach(0f)).IsEqualTo(3f);
        await Assert.That(InteractionReachRules.Reach(2.5f)).IsEqualTo(5.5f);
        await Assert.That(InteractionReachRules.Reach(-1f)).IsEqualTo(3f);
    }

    [Test]
    public async Task InReach_UsesTheShapeDistance()
    {
        await Assert.That(InteractionReachRules.InReach(3f, 0f)).IsTrue();
        await Assert.That(InteractionReachRules.InReach(3.01f, 0f)).IsFalse();
        await Assert.That(InteractionReachRules.InReach(5f, 2f)).IsTrue();
    }
}
