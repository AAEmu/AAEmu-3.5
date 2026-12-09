using AAEmu.Game.Models.Game.Skills;

namespace AAEmu.UnitTests.Game.Models;

public class CastMovementRulesTests
{
    [Test]
    public async Task CancelableCast_StopsOnMovement()
    {
        await Assert.That(CastMovementRules.ShouldCancel(true, false, true, false)).IsTrue();
        await Assert.That(CastMovementRules.ShouldCancel(true, false, false, true)).IsFalse();
    }

    [Test]
    public async Task StopByTurn_StopsOnTurn()
    {
        await Assert.That(CastMovementRules.ShouldCancel(true, true, false, true)).IsTrue();
        await Assert.That(CastMovementRules.ShouldCancel(true, true, true, false)).IsTrue();
    }

    [Test]
    public async Task NonCancelableCast_Continues()
    {
        await Assert.That(CastMovementRules.ShouldCancel(false, false, true, true)).IsFalse();
    }
}
