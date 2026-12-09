using AAEmu.Commons.Network;
using AAEmu.Game.Core.Packets.G2C;

namespace AAEmu.UnitTests.Game.Core.Packets.G2C;

public class SCHeroRankingListWireFormatTests
{
    [Test]
    public async Task HeaderAndOneRowMatchTheSerializer()
    {
        var packet = new SCHeroRankingListPacket(7, 0x11223344, 0x55667788,
            [new HeroRankingRow(9, 10, 11, 12)]);

        var bytes = packet.Write(new PacketStream()).GetBytes();

        await Assert.That(bytes.Length).IsEqualTo(16 + 16);
        await Assert.That(BitConverter.ToUInt32(bytes, 0)).IsEqualTo(7u);
        await Assert.That(BitConverter.ToUInt32(bytes, 4)).IsEqualTo(0x11223344u);
        await Assert.That(BitConverter.ToUInt32(bytes, 8)).IsEqualTo(0x55667788u);
        await Assert.That(BitConverter.ToUInt32(bytes, 12)).IsEqualTo(1u);
        await Assert.That(BitConverter.ToUInt32(bytes, 16)).IsEqualTo(9u);
        await Assert.That(BitConverter.ToUInt32(bytes, 20)).IsEqualTo(10u);
        await Assert.That(BitConverter.ToUInt32(bytes, 24)).IsEqualTo(11u);
        await Assert.That(BitConverter.ToUInt32(bytes, 28)).IsEqualTo(12u);
    }

    [Test]
    public async Task RowsAreCappedAtTheObjectCapacity()
    {
        var rows = Enumerable.Range(0, 150)
            .Select(index => new HeroRankingRow((uint)index, 0, 0, 0))
            .ToList();
        var packet = new SCHeroRankingListPacket(1, 0, 0, rows);

        var bytes = packet.Write(new PacketStream()).GetBytes();

        await Assert.That(bytes.Length).IsEqualTo(16 + SCHeroRankingListPacket.MaxRows * 16);
        await Assert.That(BitConverter.ToUInt32(bytes, 12)).IsEqualTo((uint)SCHeroRankingListPacket.MaxRows);
    }
}
