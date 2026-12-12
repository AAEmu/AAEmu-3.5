#nullable enable

using AAEmu.Commons.Network;
using AAEmu.Game.Core.Packets.G2C;

namespace AAEmu.UnitTests.Game.Core.Packets.G2C;

public class UstinPacketTests
{
    private const uint ObjId = 7;

    [Test]
    public async Task InitStats_WritesBcAndResult()
    {
        var payload = new SCBlessUthstinInitStatsPacket(ObjId, true)
            .Write(new PacketStream()).GetBytes();

        await Assert.That(Convert.ToHexString(payload)).IsEqualTo("07000001");
    }

    [Test]
    public async Task ExtendMaxStats_WritesLimits()
    {
        var payload = new SCBlessUthstinExtendMaxStatsPacket(ObjId, true, 20, 1)
            .Write(new PacketStream()).GetBytes();

        await Assert.That(Convert.ToHexString(payload)).IsEqualTo("070000011400000001000000");
    }

    [Test]
    public async Task ConsumeApplyStats_WritesOffer()
    {
        var payload = new SCBlessUthstinConsumeApplyStatsPacket(ObjId, true, 0, 2, 7, 5, 5)
            .Write(new PacketStream()).GetBytes();

        await Assert.That(Convert.ToHexString(payload))
            .IsEqualTo("070000010000000002000000070000000500000005000000");
    }

    [Test]
    public async Task ApplyStats_WritesFiveStatsAndCounters()
    {
        var payload = new SCBlessUthstinApplyStatsPacket(ObjId, true,
            [5, -5, 0, 0, 0], 1, 0, false).Write(new PacketStream()).GetBytes();

        await Assert.That(Convert.ToHexString(payload)).IsEqualTo(
            "0700000105000000FBFFFFFF000000000000000000000000010000000000000000");
    }
}
