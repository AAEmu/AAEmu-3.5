using AAEmu.Commons.Network;
using AAEmu.Game.Core.Packets.G2C;

namespace AAEmu.UnitTests.Game.Core.Packets.G2C;

public class AttendancePacketWireFormatTests
{
    [Test]
    public async Task DbAttendanceTimeIsResultAndUnixSeconds()
    {
        var bytes = new SCDbAttendanceTimePacket(true, 0x1122334455667788)
            .Write(new PacketStream()).GetBytes();

        await Assert.That(Convert.ToHexString(bytes)).IsEqualTo("018877665544332211");
    }
}
