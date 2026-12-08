using AAEmu.Game.Models.Game.InstantGame;
using AAEmu.Game.Models.Game.InstantGame.Static;

namespace AAEmu.UnitTests.Game.Models;

public class InstantGameForfeitRulesTests
{
    [Test]
    public async Task EmptyOpponent_OneSideLeft_IsTheOtherCorps()
    {
        await Assert.That(InstantGameForfeitRules.EmptyOpponent(1, 0, true, false))
            .IsEqualTo(InstantCorps.Corps1);
        await Assert.That(InstantGameForfeitRules.EmptyOpponent(0, 1, true, false))
            .IsEqualTo(InstantCorps.Corps2);
    }

    [Test]
    public async Task EmptyOpponent_BothSidesOrNeither_IsInvalid()
    {
        await Assert.That(InstantGameForfeitRules.EmptyOpponent(1, 1, true, false))
            .IsEqualTo(InstantCorps.Invalid);
        await Assert.That(InstantGameForfeitRules.EmptyOpponent(0, 0, true, false))
            .IsEqualTo(InstantCorps.Invalid);
    }

    [Test]
    public async Task EmptyOpponent_NotStartedOrFinished_IsInvalid()
    {
        await Assert.That(InstantGameForfeitRules.EmptyOpponent(1, 0, false, false))
            .IsEqualTo(InstantCorps.Invalid);
        await Assert.That(InstantGameForfeitRules.EmptyOpponent(1, 0, true, true))
            .IsEqualTo(InstantCorps.Invalid);
    }
}
