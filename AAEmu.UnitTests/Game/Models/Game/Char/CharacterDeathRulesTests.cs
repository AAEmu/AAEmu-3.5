using AAEmu.Game.Models.Game.Char;

namespace AAEmu.UnitTests.Game.Models.Game.Char;

/// <summary>
/// Pure death arithmetic only: the live durability math and resurrection packets are left as they are
/// until a 3.5 capture confirms them.
/// </summary>
public class CharacterDeathRulesTests
{
    [Test]
    public async Task DurabilityLoss_TruncatesToPointsThenAppliesPercentPoints()
    {
        await Assert.That(CharacterDeathRules.DurabilityLoss(80, 80, 2, 0)).IsEqualTo(1);
        await Assert.That(CharacterDeathRules.DurabilityLoss(80, 80, 2, -50)).IsEqualTo(2);
        await Assert.That(CharacterDeathRules.DurabilityLoss(0, 80, 2, 0)).IsEqualTo(0);
        await Assert.That(CharacterDeathRules.DurabilityLoss(80, 0, 2, 0)).IsEqualTo(0);
        await Assert.That(CharacterDeathRules.DurabilityLoss(80, 80, 0, 0)).IsEqualTo(0);
    }

    [Test]
    public async Task ClampLostExp_NeverDropsBelowTheLevelFloor()
    {
        await Assert.That(CharacterDeathRules.ClampLostExp(1200, 1000, 300)).IsEqualTo(200);
        await Assert.That(CharacterDeathRules.ClampLostExp(1000, 1000, 50)).IsEqualTo(0);
        await Assert.That(CharacterDeathRules.ClampLostExp(1500, 1000, 40)).IsEqualTo(40);
        await Assert.That(CharacterDeathRules.ClampLostExp(1500, 1000, -40)).IsEqualTo(0);
    }

    [Test]
    public async Task RevivalVitals_RestoresTheShareOfEachMaximum()
    {
        // Buff 239's resurrection restores 10% of both maxima.
        var (hp, mp) = CharacterDeathRules.RevivalVitals(1000, 500, 10, 10);
        await Assert.That(hp).IsEqualTo(100);
        await Assert.That(mp).IsEqualTo(50);

        var (ceilHp, ceilMp) = CharacterDeathRules.RevivalVitals(55, 41, 10, 10);
        await Assert.That(ceilHp).IsEqualTo(6);
        await Assert.That(ceilMp).IsEqualTo(5);
    }
}
