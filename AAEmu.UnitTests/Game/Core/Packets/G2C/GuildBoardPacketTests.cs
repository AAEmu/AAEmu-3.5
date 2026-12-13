#nullable enable

using AAEmu.Commons.Network;
using AAEmu.Game.Core.Packets.G2C;

namespace AAEmu.UnitTests.Game.Core.Packets.G2C;

public class GuildBoardPacketTests
{
    // 3.5 capture 2026-02-16, decoded with Rules_Archeage3503AAC.xml and IndexDll=7.
    [Test]
    public async Task TodayAssignmentChanged_MatchesCapturedBytes()
    {
        var packet = new SCTodayAssignmentChangedPacket(0x13, 0x52, 0x1E39, 2, 1);
        var payload = packet.Write(new PacketStream()).GetBytes();

        await Assert.That(Convert.ToHexString(payload)).IsEqualTo("1300000052000000391E00000201");
    }

    [Test]
    public async Task TodayAssignmentChanged_InitialSnapshotFlag()
    {
        var packet = new SCTodayAssignmentChangedPacket(0x1A, 0x5D, 0x20B9, 3, 0);
        var payload = packet.Write(new PacketStream()).GetBytes();

        await Assert.That(Convert.ToHexString(payload)).IsEqualTo("1A0000005D000000B92000000300");
    }
}
