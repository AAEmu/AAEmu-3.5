#nullable enable

using AAEmu.Commons.Network;
using AAEmu.Game.Core.Packets.G2C;

namespace AAEmu.UnitTests.Game.Core.Packets.G2C;

public class UstinPacketTests
{
    // 3.5 capture 2026-07-25, decoded with Rules_Archeage3503AAC.xml and IndexDll=7.
    private const uint CapturedObjId = 0x018FB4;
    private const string CapturedBc = "B48F01";

    [Test]
    public async Task InitStats_MatchesCapturedBytes()
    {
        var payload = new SCBlessUthstinInitStatsPacket(CapturedObjId, true)
            .Write(new PacketStream()).GetBytes();

        await Assert.That(Convert.ToHexString(payload)).IsEqualTo(CapturedBc + "01");
    }

    [Test]
    public async Task ExtendMaxStats_MatchesCapturedBytes()
    {
        var payload = new SCBlessUthstinExtendMaxStatsPacket(CapturedObjId, true, 20, 1)
            .Write(new PacketStream()).GetBytes();

        await Assert.That(Convert.ToHexString(payload)).IsEqualTo(CapturedBc + "011400000001000000");
    }

    [Test]
    public async Task ConsumeApplyStats_MatchesCapturedOffer()
    {
        // Captured server offer: skill 8000860, dex->int, +5/-5.
        var payload = new SCBlessUthstinConsumeApplyStatsPacket(CapturedObjId, true, 8000860, 1, 3, 5, 5)
            .Write(new PacketStream()).GetBytes();

        await Assert.That(Convert.ToHexString(payload))
            .IsEqualTo(CapturedBc + "015C157A0001000000030000000500000005000000");
    }

    [Test]
    public async Task ApplyStats_MatchesCapturedFirstConfirmation()
    {
        var payload = new SCBlessUthstinApplyStatsPacket(CapturedObjId, true,
            [0, 5, 0, -5, 0], 1, 0, false).Write(new PacketStream()).GetBytes();

        await Assert.That(Convert.ToHexString(payload)).IsEqualTo(
            CapturedBc + "01000000000500000000000000FBFFFFFF00000000000000000100000000");
    }

    [Test]
    public async Task ApplyStats_AccumulatesTheSecondConfirmation()
    {
        var payload = new SCBlessUthstinApplyStatsPacket(CapturedObjId, true,
            [0, 10, 0, -10, 0], 2, 0, false).Write(new PacketStream()).GetBytes();

        await Assert.That(Convert.ToHexString(payload)).IsEqualTo(
            CapturedBc + "01000000000A00000000000000F6FFFFFF00000000000000000200000000");
    }
}
