using AAEmu.Game.Models.Game.Skills;

namespace AAEmu.UnitTests.Game.Models.Game.Skills;

public class CombatRatingRulesTests
{
    [Test]
    public async Task BullsEyeUsesTheTargetFacetsAndClamps()
    {
        await Assert.That(CombatRatingRules.BullsEyeReduction(100, 50, value => value)).IsEqualTo(100f);
        await Assert.That(CombatRatingRules.BullsEyeReduction(100, 0, value => value)).IsEqualTo(0f);
        await Assert.That(CombatRatingRules.BullsEyeReduction(0, 50, value => value)).IsEqualTo(0f);
    }

    [Test]
    public async Task BullsEyeFallsBackToTheNativeReduction()
    {
        await Assert.That(CombatRatingRules.BullsEyeReduction(100, 50, null)).IsEqualTo(0.3f);
    }

    [Test]
    public async Task FlexibilityUsesTheDefenderFacetsAndClamps()
    {
        await Assert.That(CombatRatingRules.FlexibilityReduction(100, 200, value => value)).IsEqualTo(50f);
        await Assert.That(CombatRatingRules.FlexibilityReduction(100, 0, value => value)).IsEqualTo(0f);
        await Assert.That(CombatRatingRules.FlexibilityReduction(0, 200, value => value)).IsEqualTo(0f);
    }

    [Test]
    public async Task FlexibilityFallsBackToTheNativeReduction()
    {
        await Assert.That(CombatRatingRules.FlexibilityReduction(100, 200, null)).IsEqualTo(0.3f);
    }

    [Test]
    public async Task FlexibilityBonusUsesTheAuthoredFormula()
    {
        await Assert.That(CombatRatingRules.FlexibilityBonus(100, value => value)).IsEqualTo(10f);
        await Assert.That(CombatRatingRules.FlexibilityBonus(100, null)).IsEqualTo(1f);
        await Assert.That(CombatRatingRules.FlexibilityBonus(0, value => value)).IsEqualTo(0f);
    }

    [Test]
    public async Task NonFiniteFormulaResultsAreIgnored()
    {
        await Assert.That(CombatRatingRules.BullsEyeReduction(100, 50, _ => double.NaN)).IsEqualTo(0f);
        await Assert.That(CombatRatingRules.FlexibilityReduction(100, 200, _ => double.PositiveInfinity))
            .IsEqualTo(0f);
        await Assert.That(CombatRatingRules.FlexibilityBonus(100, _ => double.NaN)).IsEqualTo(0f);
    }
}
