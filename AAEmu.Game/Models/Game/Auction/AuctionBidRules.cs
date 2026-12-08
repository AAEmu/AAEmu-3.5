namespace AAEmu.Game.Models.Game.Auction;

/// <summary>Money rules of an auction bid or buyout.</summary>
public static class AuctionBidRules
{
    /// <summary>Whether the player already holds the escrowed top bid on this lot.</summary>
    public static bool IsSelfOutbid(uint playerId, uint bidderId, int bidMoney) =>
        bidderId == playerId && bidMoney > 0;

    /// <summary>
    /// How much a bid/buyout must debit now: the full price, or only the difference above the
    /// player's own escrowed bid.
    /// </summary>
    public static int DebitFor(int required, uint playerId, uint bidderId, int bidMoney)
    {
        if (required <= 0)
            return 0;
        return IsSelfOutbid(playerId, bidderId, bidMoney)
            ? Math.Max(0, required - bidMoney)
            : required;
    }
}
