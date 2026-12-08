using AAEmu.Game.Models.Game.Duels;

namespace AAEmu.UnitTests.Game.Models;

public class DuelRulesTests
{
    [Test]
    public async Task CanRequest_NormalPair_IsTrue()
    {
        await Assert.That(DuelRules.CanRequest(false, false, false, true, 10f)).IsTrue();
        await Assert.That(DuelRules.CanRequest(false, false, false, true, DuelRules.RequestRange)).IsTrue();
    }

    [Test]
    public async Task CanRequest_SelfOrInDuel_IsFalse()
    {
        await Assert.That(DuelRules.CanRequest(true, false, false, true, 10f)).IsFalse();
        await Assert.That(DuelRules.CanRequest(false, true, false, true, 10f)).IsFalse();
        await Assert.That(DuelRules.CanRequest(false, false, true, true, 10f)).IsFalse();
    }

    [Test]
    public async Task CanRequest_OtherWorldOrTooFar_IsFalse()
    {
        await Assert.That(DuelRules.CanRequest(false, false, false, false, 10f)).IsFalse();
        await Assert.That(DuelRules.CanRequest(false, false, false, true, DuelRules.RequestRange + 0.1f)).IsFalse();
    }
}
