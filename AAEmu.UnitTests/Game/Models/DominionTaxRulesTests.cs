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
    public async Task AdminRateIsClampedToTheAssessedRange()
    {
        await Assert.That(DominionTaxRules.ClampPropertyRate(-5)).IsEqualTo(0);
        await Assert.That(DominionTaxRules.ClampPropertyRate(20)).IsEqualTo(20);
        await Assert.That(DominionTaxRules.ClampPropertyRate(1000)).IsEqualTo(50);
        await Assert.That(DominionTaxRules.IsValidPropertyRate(
            DominionTaxRules.ClampPropertyRate(1000))).IsTrue();
    }

    [Test]
    public async Task RateChangeWaitsOneHour()
    {
        const long now = 1_000_000;

        await Assert.That(DominionTaxRules.CanChangePropertyRate(0, now)).IsTrue();
        await Assert.That(DominionTaxRules.CanChangePropertyRate(now - 3599, now)).IsFalse();
        await Assert.That(DominionTaxRules.CanChangePropertyRate(now - 3600, now)).IsTrue();
    }

    [Test]
    public async Task OnlyOrdinaryHeavyTaxBuildingsPayTheSurcharge()
    {
        await Assert.That(DominionTaxRules.IsTaxableProperty(true, 0)).IsTrue();
        await Assert.That(DominionTaxRules.IsTaxableProperty(false, 0)).IsFalse();
        await Assert.That(DominionTaxRules.IsTaxableProperty(true, 6)).IsFalse();
    }

    [Test]
    public async Task RevenueIsTheAuthoredShareOfTheWeeklyTax()
    {
        await Assert.That(DominionTaxRules.GetPropertyRevenue(250_000, 50)).IsEqualTo(125_000);
        await Assert.That(DominionTaxRules.GetPropertyRevenue(250_000, 1)).IsEqualTo(2_500);
        await Assert.That(DominionTaxRules.GetPropertyRevenue(9_999, 1)).IsEqualTo(99); // truncated, not rounded
        await Assert.That(DominionTaxRules.GetPropertyRevenue(0, 50)).IsEqualTo(0);
        await Assert.That(DominionTaxRules.GetPropertyRevenue(250_000, 0)).IsEqualTo(0);
        await Assert.That(DominionTaxRules.GetPropertyRevenue(250_000, 51)).IsEqualTo(0);
    }

    [Test]
    public async Task NationalRateIsZeroToThousandAndWaitsOneDay()
    {
        const long now = 1_000_000;

        await Assert.That(DominionTaxRules.IsValidNationalRate(0)).IsTrue();
        await Assert.That(DominionTaxRules.IsValidNationalRate(1000)).IsTrue();
        await Assert.That(DominionTaxRules.IsValidNationalRate(1001)).IsFalse();
        await Assert.That(DominionTaxRules.IsValidNationalRate(-1)).IsFalse();

        await Assert.That(DominionTaxRules.CanChangeNationalRate(0, now)).IsTrue();
        await Assert.That(DominionTaxRules.CanChangeNationalRate(now - 86_399, now)).IsFalse();
        await Assert.That(DominionTaxRules.CanChangeNationalRate(now - 86_400, now)).IsTrue();
    }
}
