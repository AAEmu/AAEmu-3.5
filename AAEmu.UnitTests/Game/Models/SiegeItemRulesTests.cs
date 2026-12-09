using AAEmu.Game.Models.Game.World.Zones;

namespace AAEmu.UnitTests.Game.Models;

public class SiegeItemRulesTests
{
    /// <summary>Row 26397: a siege weapon usable only inside the siege circle during the siege.</summary>
    private static SiegeItem SiegeCircleOnly() => new()
    {
        ItemId = 26397,
        SiegeCircleDuringSiege = true
    };

    /// <summary>Row 34018: an escape item usable everywhere except the running siege area.</summary>
    private static SiegeItem OutsideSiegeArea() => new()
    {
        ItemId = 34018,
        DuringDeclare = true,
        DuringNoDominion = true,
        DuringPeace = true,
        OutsideSiegeAreaDuringWarmup = true,
        OutsideSiegeAreaDuringSiege = true,
        OutsideSiegeZone = true
    };

    private static SiegeItemSituation Situation(byte period, bool insideArea,
        bool outsideZone = false, bool insideOffenseHq = false, bool insideDefenseHq = false) =>
        new(outsideZone, period, insideArea, insideOffenseHq, insideDefenseHq);

    [Test]
    public async Task UnlistedItemIsAlwaysAllowed()
    {
        await Assert.That(SiegeItemRules.Allows(null, Situation(4, false))).IsTrue();
    }

    [Test]
    public async Task SiegeCircleOnlyItemNeedsTheRunningSiegeCircle()
    {
        var item = SiegeCircleOnly();

        await Assert.That(SiegeItemRules.Allows(item, Situation(4, true))).IsTrue();
        await Assert.That(SiegeItemRules.Allows(item, Situation(4, false))).IsFalse();
        await Assert.That(SiegeItemRules.Allows(item, Situation(3, true))).IsFalse();
        await Assert.That(SiegeItemRules.Allows(item, Situation(5, true))).IsFalse();
        await Assert.That(SiegeItemRules.Allows(item, Situation(4, true, outsideZone: true))).IsFalse();
    }

    [Test]
    public async Task OutsideSiegeAreaItemIsRefusedOnlyInsideTheCircle()
    {
        var item = OutsideSiegeArea();

        await Assert.That(SiegeItemRules.Allows(item, Situation(4, false))).IsTrue();
        await Assert.That(SiegeItemRules.Allows(item, Situation(3, false))).IsTrue();
        await Assert.That(SiegeItemRules.Allows(item, Situation(4, true))).IsFalse();
        await Assert.That(SiegeItemRules.Allows(item, Situation(3, true))).IsFalse();
    }

    [Test]
    public async Task OutsideSiegeZoneUsesItsOwnFlag()
    {
        await Assert.That(SiegeItemRules.Allows(OutsideSiegeArea(),
            Situation(4, false, outsideZone: true))).IsTrue();
        await Assert.That(SiegeItemRules.Allows(SiegeCircleOnly(),
            Situation(4, true, outsideZone: true))).IsFalse();
    }

    [Test]
    public async Task HqCirclesAreAlternativeAllowsInsideTheSiegeArea()
    {
        var item = new SiegeItem
        {
            OffenseHqDuringSiege = true,
            DefenseHqDuringWarmup = true
        };

        await Assert.That(SiegeItemRules.Allows(item, Situation(4, true, insideOffenseHq: true))).IsTrue();
        await Assert.That(SiegeItemRules.Allows(item, Situation(3, true, insideDefenseHq: true))).IsTrue();
        await Assert.That(SiegeItemRules.Allows(item, Situation(4, true))).IsFalse();
        await Assert.That(SiegeItemRules.Allows(item, Situation(3, true, insideOffenseHq: true))).IsFalse();
    }
}
