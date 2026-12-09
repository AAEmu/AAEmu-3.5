using System.Text;

using AAEmu.Commons.Network;
using AAEmu.Game.Core.Packets.G2C;

namespace AAEmu.UnitTests.Game.Core.Packets.G2C;

public class SCNationPacketsWireFormatTests
{
    [Test]
    public async Task InfoGetWritesTypeTitleContentAndRelationFlag()
    {
        var packet = new SCNationInfoGetPacket(42, "Title", "Body", true);
        var bytes = packet.Write(new PacketStream()).GetBytes();

        await Assert.That(BitConverter.ToUInt32(bytes, 0)).IsEqualTo(42u);
        var titleLength = BitConverter.ToUInt16(bytes, 4);
        await Assert.That(titleLength).IsEqualTo((ushort)5);
        await Assert.That(Encoding.UTF8.GetString(bytes, 6, titleLength)).IsEqualTo("Title");
        var bodyOffset = 6 + titleLength;
        var bodyLength = BitConverter.ToUInt16(bytes, bodyOffset);
        await Assert.That(Encoding.UTF8.GetString(bytes, bodyOffset + 2, bodyLength)).IsEqualTo("Body");
        await Assert.That(bytes[^1]).IsEqualTo((byte)1);
    }

    [Test]
    public async Task InfoSetWritesTwoStrings()
    {
        var packet = new SCNationInfoSetPacket("Title", "Body");
        var bytes = packet.Write(new PacketStream()).GetBytes();

        var titleLength = BitConverter.ToUInt16(bytes, 0);
        await Assert.That(Encoding.UTF8.GetString(bytes, 2, titleLength)).IsEqualTo("Title");
        var bodyOffset = 2 + titleLength;
        var bodyLength = BitConverter.ToUInt16(bytes, bodyOffset);
        await Assert.That(Encoding.UTF8.GetString(bytes, bodyOffset + 2, bodyLength)).IsEqualTo("Body");
    }

    [Test]
    public async Task MemberCountListWritesU32CountThenFourTwoTwoEntries()
    {
        var packet = new SCNationMemberCountListPacket(
        [
            new NationMemberCount(7, 12, 100),
            new NationMemberCount(9, 3, 150)
        ]);

        var bytes = packet.Write(new PacketStream()).GetBytes();

        await Assert.That(bytes.Length).IsEqualTo(4 + 2 * 8);
        await Assert.That(BitConverter.ToUInt32(bytes, 0)).IsEqualTo(2u);
        await Assert.That(BitConverter.ToUInt32(bytes, 4)).IsEqualTo(7u);
        await Assert.That(BitConverter.ToUInt16(bytes, 8)).IsEqualTo((ushort)12);
        await Assert.That(BitConverter.ToUInt16(bytes, 10)).IsEqualTo((ushort)100);
        await Assert.That(BitConverter.ToUInt32(bytes, 12)).IsEqualTo(9u);
        await Assert.That(BitConverter.ToUInt16(bytes, 16)).IsEqualTo((ushort)3);
        await Assert.That(BitConverter.ToUInt16(bytes, 18)).IsEqualTo((ushort)150);
    }
}
