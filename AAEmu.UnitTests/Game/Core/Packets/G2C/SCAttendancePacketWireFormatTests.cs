using AAEmu.Commons.Network;
using AAEmu.Game.Core.Packets.G2C;
using AAEmu.Game.Models.Game;

namespace AAEmu.UnitTests.Game.Core.Packets.G2C;

public class SCAttendancePacketWireFormatTests
{
    [Test]
    public async Task AccountAttendanceIsThirtyOneInt64Timestamps()
    {
        var days = AttendanceRules.EmptyMonth();
        days[0] = 0x1122334455667788;

        var bytes = new SCAccountAttendancePacket(days).Write(new PacketStream()).GetBytes();

        await Assert.That(bytes.Length).IsEqualTo(31 * 8);
        await Assert.That(Convert.ToHexString(bytes, 0, 8)).IsEqualTo("8877665544332211");
        await Assert.That(bytes.Skip(8).All(value => value == 0)).IsTrue();
    }
}
