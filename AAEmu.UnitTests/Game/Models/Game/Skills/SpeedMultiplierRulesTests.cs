using AAEmu.Game.Models.Game.Skills;

namespace AAEmu.UnitTests.Game.Models.Game.Skills;

/// <summary>
/// The 3.5 speed ratings as the factor an interval is multiplied by. Buff 4343 (-700) and buff 5913
/// (+4000) sit outside the client's -666..2000 range, so they must be clipped before they reach a formula.
/// </summary>
public class SpeedMultiplierRulesTests
{
    private const double Epsilon = 1e-6;

    [Test]
    public async Task ClampRating_KeepsTheUnitAttributeLimitsRange()
    {
        await Assert.That(SpeedMultiplierRules.ClampRating(-700)).IsEqualTo(-666);
        await Assert.That(SpeedMultiplierRules.ClampRating(4000)).IsEqualTo(2000);
        await Assert.That(SpeedMultiplierRules.ClampRating(-666)).IsEqualTo(-666);
        await Assert.That(SpeedMultiplierRules.ClampRating(2000)).IsEqualTo(2000);
        await Assert.That(SpeedMultiplierRules.ClampRating(0)).IsEqualTo(0);
    }

    [Test]
    public async Task DelayFactor_UsesTheClampedGlobalCooldownArithmetic()
    {
        // Old unclamped values: -700 -> 3.33 and +4000 -> 0.2. The clamped ratings give 2.99 and 0.33.
        await Assert.That(SpeedMultiplierRules.DelayFactor(-700)).IsEqualTo(2.99).Within(Epsilon);
        await Assert.That(SpeedMultiplierRules.DelayFactor(500)).IsEqualTo(0.66).Within(Epsilon);
        await Assert.That(SpeedMultiplierRules.DelayFactor(4000)).IsEqualTo(0.33).Within(Epsilon);
        await Assert.That(SpeedMultiplierRules.DelayFactor(0)).IsEqualTo(1.0);
        await Assert.That(SpeedMultiplierRules.DelayFactor(long.MinValue)).IsEqualTo(2.99).Within(Epsilon);
        await Assert.That(SpeedMultiplierRules.DelayFactor(long.MaxValue)).IsEqualTo(0.33).Within(Epsilon);
    }

    [Test]
    public async Task AttackSpeedDelayFactor_KeepsFractionalPercentPoints()
    {
        // Buff 4899's +177 on attribute 218 is 84.96% of the base interval, shown as 85% in game.
        await Assert.That(SpeedMultiplierRules.AttackSpeedDelayFactor(177)).IsEqualTo(1000d / 1177d);
        await Assert.That(SpeedMultiplierRules.AttackSpeedDelayFactor(0)).IsEqualTo(1.0);
        await Assert.That(SpeedMultiplierRules.AttackSpeedDelayFactor(4000)).IsEqualTo(1000d / 3000d);
    }
}
