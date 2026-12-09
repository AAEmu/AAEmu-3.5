using AAEmu.Game.Models.Game.World.Zones;

namespace AAEmu.UnitTests.Game.Models;

public class DominionTaxRulesTests
{
    [Test]
    public async Task PropertyRateIsZeroToFifty()
    {
        await Assert.That(DominionTaxRules.IsValidPropertyRate(0)).IsTrue();
        await Assert.That(DominionTaxRules.IsValidPropertyRate(50)).IsTrue();
        await Assert.That(DominionTaxRules.IsValidPropertyRate(-1)).IsFalse();
        await Assert.That(DominionTaxRules.IsValidPropertyRate(51)).IsFalse();
    }

    [Test]
    public async Task RateChangeWaitsOneHour()
    {
        const long now = 1_000_000;

        await Assert.That(DominionTaxRules.CanChangePropertyRate(0, now)).IsTrue();
        await Assert.That(DominionTaxRules.CanChangePropertyRate(now - 3599, now)).IsFalse();
        await Assert.That(DominionTaxRules.CanChangePropertyRate(now - 3600, now)).IsTrue();
    }
}
