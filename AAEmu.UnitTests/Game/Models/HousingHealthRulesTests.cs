using AAEmu.Game.Models.Game.Housing;

namespace AAEmu.UnitTests.Game.Models;

public class HousingHealthRulesTests
{
    [Test]
    public async Task RestoreHp_MissingOrZero_StartsAtFull()
    {
        await Assert.That(HousingHealthRules.RestoreHp(0, 5000)).IsEqualTo(5000);
        await Assert.That(HousingHealthRules.RestoreHp(-10, 5000)).IsEqualTo(5000);
    }

    [Test]
    public async Task RestoreHp_ClampsIntoOneToMax()
    {
        await Assert.That(HousingHealthRules.RestoreHp(1234, 5000)).IsEqualTo(1234);
        await Assert.That(HousingHealthRules.RestoreHp(999999, 5000)).IsEqualTo(5000);
        await Assert.That(HousingHealthRules.RestoreHp(1, 5000)).IsEqualTo(1);
    }

    [Test]
    public async Task RestoreHp_InvalidMaxStillAllowsOne()
    {
        await Assert.That(HousingHealthRules.RestoreHp(0, 0)).IsEqualTo(1);
        await Assert.That(HousingHealthRules.RestoreHp(5, 0)).IsEqualTo(1);
    }
}
