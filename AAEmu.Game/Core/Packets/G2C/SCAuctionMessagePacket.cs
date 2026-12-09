using AAEmu.Commons.Network;
using AAEmu.Game.Core.Network.Game;

namespace AAEmu.Game.Core.Packets.G2C;

/// <summary>
/// Live auction notice for the seller: <c>u8 msgType, u32 itemType, i32 money</c>.
/// 0 = bid received (<c>AUCTION_BIDDEN</c>), 1 = bought by someone.
/// </summary>
public class SCAuctionMessagePacket(byte msgType, uint itemType, int money)
    : GamePacket(SCOffsets.SCAuctionMessagePacket, 5)
{
    public override PacketStream Write(PacketStream stream)
    {
        stream.Write(msgType);
        stream.Write(itemType);
        stream.Write(money);
        return stream;
    }
}
