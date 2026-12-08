using AAEmu.Game.Models.Game.Auction;

namespace AAEmu.UnitTests.Game.Models;

public class AuctionBidRulesTests
{
    [Test]
    public async Task DebitFor_OtherBidder_PaysFullPrice()
    {
        await Assert.That(AuctionBidRules.DebitFor(1000, 1, 2, 500)).IsEqualTo(1000);
        await Assert.That(AuctionBidRules.DebitFor(1000, 1, 0, 0)).IsEqualTo(1000);
    }

    [Test]
    public async Task DebitFor_SelfOutbid_PaysOnlyTheDifference()
    {
        await Assert.That(AuctionBidRules.DebitFor(1000, 1, 1, 500)).IsEqualTo(500);
        await Assert.That(AuctionBidRules.DebitFor(1000, 1, 1, 1000)).IsEqualTo(0);
    }

    [Test]
    public async Task DebitFor_NonPositivePrice_IsZero()
    {
        await Assert.That(AuctionBidRules.DebitFor(0, 1, 2, 500)).IsEqualTo(0);
        await Assert.That(AuctionBidRules.DebitFor(-5, 1, 2, 500)).IsEqualTo(0);
    }

    [Test]
    public async Task IsSelfOutbid_NeedsTheSameBidderAndAnEscrowedBid()
    {
        await Assert.That(AuctionBidRules.IsSelfOutbid(1, 1, 500)).IsTrue();
        await Assert.That(AuctionBidRules.IsSelfOutbid(1, 1, 0)).IsFalse();
        await Assert.That(AuctionBidRules.IsSelfOutbid(1, 2, 500)).IsFalse();
    }
}
