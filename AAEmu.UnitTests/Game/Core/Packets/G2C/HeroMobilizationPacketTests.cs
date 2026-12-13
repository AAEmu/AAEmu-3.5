#nullable enable

using AAEmu.Commons.Network;
using AAEmu.Game.Core.Packets.G2C;

namespace AAEmu.UnitTests.Game.Core.Packets.G2C;

public class HeroMobilizationPacketTests
{
    // 3.5 capture 2026-02-16, decoded with Rules_Archeage3503AAC.xml and IndexDll=7.
    [Test]
    public async Task HeroMobilizationOrderUpdated_MatchesCapturedBytes()
    {
        var payload = new SCHeroMobilizationOrderUpdatedPacket(0, 0, 0, 0)
            .Write(new PacketStream()).GetBytes();

        await Assert.That(Convert.ToHexString(payload)).IsEqualTo(new string('0', 34));
    }

    [Test]
    public async Task FactionMobilizationOrder_MatchesCapturedBytes()
    {
        var payload = new SCFactionMobilizationOrderPacket(4, 0, 2291, "Arch")
            .Write(new PacketStream()).GetBytes();

        await Assert.That(Convert.ToHexString(payload)).IsEqualTo("0400F3080000040041726368");
    }
}
