#nullable enable

using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.Skills.DynamicEffects;
using AAEmu.Game.Models.Game.Units;

using Newtonsoft.Json.Linq;
using AAEmu.UnitTests.Utils.Mocks;

namespace AAEmu.UnitTests.Game.Models.Game.Char;

public class UstinRulesTests
{
    private const string DescriptorJson = """
        {"effect":"bless_uthstin","item_function":"special","rise":5,"drop":5,
         "riseweight":{"dex":1},"dropweight":{"int":1}}
        """;

    [Test]
    public async Task ApplyCost_UsesFormula44()
    {
        await Assert.That(BlessUthstinRules.ApplyCost(0)).IsEqualTo(1);
        await Assert.That(BlessUthstinRules.ApplyCost(1)).IsEqualTo(2);
        await Assert.That(BlessUthstinRules.ApplyCost(2)).IsEqualTo(5);
    }

    [Test]
    public async Task WeightedPick_HonorsTheOnlyNonZeroWeight()
    {
        var descriptor = Descriptor();

        await Assert.That(BlessUthstinRules.Pick(descriptor.RiseWeight, _ => 0)).IsEqualTo(UnitAttribute.Dex);
        await Assert.That(BlessUthstinRules.Pick(descriptor.DropWeight, _ => 0)).IsEqualTo(UnitAttribute.Int);
    }

    [Test]
    public async Task RiseAndDropMustBeDifferentStats()
    {
        await Assert.That(BlessUthstinRules.DistinctStats(UnitAttribute.Dex, UnitAttribute.Int)).IsTrue();
        await Assert.That(BlessUthstinRules.DistinctStats(UnitAttribute.Dex, UnitAttribute.Dex)).IsFalse();
        await Assert.That(BlessUthstinRules.FloorAllows(0, 0, 5)).IsFalse();
        await Assert.That(BlessUthstinRules.FloorAllows(0, 10, 5)).IsTrue();
    }

    [Test]
    public async Task ExtendIsCappedAtOneHundred()
    {
        await Assert.That(BlessUthstinRules.ExtendMaxStats(0, 1)).IsEqualTo(20);
        await Assert.That(BlessUthstinRules.ExtendMaxStats(80, 2)).IsEqualTo(100);
        await Assert.That(BlessUthstinRules.CapAllows(95, 5, 100)).IsTrue();
        await Assert.That(BlessUthstinRules.CapAllows(96, 5, 100)).IsFalse();
    }

    [Test]
    public async Task ConfirmationCommitsTheOfferCancellationDropsIt()
    {
        var state = new CharacterBlessUthstin(new CharacterMock(), [10, 10, 10, 10, 10]);
        await Assert.That(state.TryOffer(Descriptor(), _ => 0)).IsTrue();
        await Assert.That(state.TryApply(true)).IsTrue();

        await Assert.That(state.Applied[BlessUthstinRules.IndexOf(UnitAttribute.Dex)]).IsEqualTo(5);
        await Assert.That(state.Applied[BlessUthstinRules.IndexOf(UnitAttribute.Int)]).IsEqualTo(-5);
        await Assert.That(state.NormalApplyCount).IsEqualTo(1);

        await Assert.That(state.TryOffer(Descriptor(), _ => 0)).IsTrue();
        await Assert.That(state.TryApply(false)).IsFalse();
        await Assert.That(state.NormalApplyCount).IsEqualTo(1);
        await Assert.That(state.Applied[BlessUthstinRules.IndexOf(UnitAttribute.Dex)]).IsEqualTo(5);
    }

    [Test]
    public async Task InitAndExtendUpdateState()
    {
        var state = new CharacterBlessUthstin(new CharacterMock());
        await Assert.That(state.TryExtend()).IsTrue();
        await Assert.That(state.ExtendMaxStats).IsEqualTo(20);
        await Assert.That(state.ApplyExtendCount).IsEqualTo(1);

        state.Reset();
        await Assert.That(state.ExtendMaxStats).IsEqualTo(0);
        await Assert.That(state.ApplyExtendCount).IsEqualTo(0);
    }

    private static BlessUthstin Descriptor()
    {
        var obj = JObject.Parse(DescriptorJson);
        return new BlessUthstin(obj, DescriptorJson);
    }
}
