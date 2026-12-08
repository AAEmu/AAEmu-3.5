using AAEmu.Game.Models.Game.Units;

namespace AAEmu.UnitTests.Game.Models;

public class TransferBoardingRulesTests
{
    [Test]
    public async Task SeatAndUnboard_Points()
    {
        await Assert.That(TransferBoardingRules.IsUnboard(0)).IsTrue();
        await Assert.That(TransferBoardingRules.IsUnboard(2)).IsFalse();
        await Assert.That(TransferBoardingRules.IsPassengerSeat(1)).IsFalse();
        await Assert.That(TransferBoardingRules.IsPassengerSeat(2)).IsTrue();
        await Assert.That(TransferBoardingRules.IsPassengerSeat(7)).IsTrue();
    }

    [Test]
    public async Task CanBoard_Normal_IsTrue()
    {
        await Assert.That(TransferBoardingRules.CanBoard(false, false, false, true, 3f, 9f)).IsTrue();
        await Assert.That(TransferBoardingRules.CanBoard(false, false, false, true, 9f, 9f)).IsTrue();
    }

    [Test]
    public async Task CanBoard_BlockedStates_AreFalse()
    {
        await Assert.That(TransferBoardingRules.CanBoard(true, false, false, true, 3f, 9f)).IsFalse();
        await Assert.That(TransferBoardingRules.CanBoard(false, true, false, true, 3f, 9f)).IsFalse();
        await Assert.That(TransferBoardingRules.CanBoard(false, false, true, true, 3f, 9f)).IsFalse();
        await Assert.That(TransferBoardingRules.CanBoard(false, false, false, false, 3f, 9f)).IsFalse();
        await Assert.That(TransferBoardingRules.CanBoard(false, false, false, true, 10f, 9f)).IsFalse();
    }
}
