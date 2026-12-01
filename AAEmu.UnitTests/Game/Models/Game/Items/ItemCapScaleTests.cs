using AAEmu.Game.Models.Game.Items;

namespace AAEmu.UnitTests.Game.Models.Game.Items;

public class ItemCapScaleTests
{
    [Test]
    [Arguments(0L, 106)]
    [Arguments(26L, 106)]
    [Arguments(27L, 108)]
    [Arguments(54L, 108)]
    [Arguments(55L, 110)]
    [Arguments(59L, 110)]
    public async Task RollUsesTheSumOfEligibleWeights(long ticket, int expected)
    {
        var profile = new ItemCapScale { ScaleMin = 106, ScaleMax = 110 };
        profile.AddWeightedValue(105, 50);
        profile.AddWeightedValue(106, 27);
        profile.AddWeightedValue(107, 0);
        profile.AddWeightedValue(108, 28);
        profile.AddWeightedValue(109, -10);
        profile.AddWeightedValue(110, 5);

        var random = new BoundaryRandom(ticket);
        var value = profile.Roll(random);

        await Assert.That(value).IsEqualTo((ushort)expected);
        await Assert.That(random.TotalWeight).IsEqualTo(60L);
    }

    [Test]
    public async Task ProfileWithoutWeightsKeepsTheOriginalRange()
    {
        var profile = new ItemCapScale { ScaleMin = 106, ScaleMax = 110 };
        var value = profile.Roll(new BoundaryRandom(0));

        await Assert.That(value).IsEqualTo((ushort)109);
    }

    private sealed class BoundaryRandom(long ticket) : Random
    {
        internal long TotalWeight { get; private set; }

        public override long NextInt64(long maxValue)
        {
            TotalWeight = maxValue;
            return ticket;
        }

        public override int Next(int minValue, int maxValue) => maxValue - 1;
    }
}
