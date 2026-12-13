#nullable enable

using AAEmu.Commons.Network;
using AAEmu.Game.Core.Packets.G2C;
using AAEmu.Game.Models.Game.Units.Static;

namespace AAEmu.UnitTests.Game.Core.Packets.G2C;

public class DeathResurrectionPacketTests
{
    // 3.5 capture 2026-07-11, decoded with Rules_Archeage3503AAC.xml and IndexDll=7.
    [Test]
    public async Task UnitDeath_MatchesCapturedBytes()
    {
        var packet = new SCUnitDeathPacket(105850, KillReason.Damage, null,
            0, 300_000, 650, 2);
        var payload = packet.Write(new PacketStream()).GetBytes();

        await Assert.That(Convert.ToHexString(payload))
            .IsEqualTo("7A9D010100000000E09304008A02000002000000");
    }

    [Test]
    public async Task UnitDeath_UsesTheLaterResurrectionWait()
    {
        var packet = new SCUnitDeathPacket(105850, KillReason.Damage, null,
            45_000, 300_000, 650, 2);
        var payload = packet.Write(new PacketStream()).GetBytes();

        await Assert.That(Convert.ToHexString(payload))
            .IsEqualTo("7A9D0101C8AF0000E09304008A02000002000000");
    }
}
