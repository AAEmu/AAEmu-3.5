using AAEmu.Commons.Network;
using AAEmu.Game.Core.Packets.G2C;

namespace AAEmu.UnitTests.Game.Core.Packets.G2C;

public class AuctionMessagePacketWireFormatTests
{
    [Test]
    public async Task MessageIsTypeItemMoney()
    {
        var bytes = new SCAuctionMessagePacket(1, 0x11223344, 12345)
            .Write(new PacketStream()).GetBytes();

        await Assert.That(Convert.ToHexString(bytes)).IsEqualTo("014433221139300000");
    }
}
