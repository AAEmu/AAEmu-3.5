namespace AAEmu.UnitTests.Game.Models.Game.Skills;

using AAEmu.Game.Models.Game.Skills;

public class PassiveBuffLevelRulesTests
{
    [Test]
    public async Task AuthoredLevelIsAGate()
    {
        await Assert.That(PassiveBuffLevelRules.CanLearn(55, 1)).IsTrue();
        await Assert.That(PassiveBuffLevelRules.CanLearn(55, 55)).IsTrue();
        await Assert.That(PassiveBuffLevelRules.CanLearn(54, 55)).IsFalse();
        await Assert.That(PassiveBuffLevelRules.CanLearn(30, 40)).IsFalse();
    }
}
