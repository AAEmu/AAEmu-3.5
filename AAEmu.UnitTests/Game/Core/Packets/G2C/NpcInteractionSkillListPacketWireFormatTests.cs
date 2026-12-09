using AAEmu.Commons.Network;
using AAEmu.Game.Core.Packets.G2C;

namespace AAEmu.UnitTests.Game.Core.Packets.G2C;

public class NpcInteractionSkillListPacketWireFormatTests
{
    [Test]
    public async Task SkillIdsAreDwordsAndModifierKeysAreTrailing()
    {
        // PDEC 3503AAC: bc npc, bc obj, d extraInfo, d pickId, b mouse, d count,
        // count x d skillId, b interactable, d modifierKeys.
        var packet = new SCNpcInteractionSkillListPacket(
            1, 2, 0, 0, 3, 0x11223344, [0x00000007, 0x0000ABCD]);

        var bytes = packet.Write(new PacketStream()).GetBytes();

        await Assert.That(Convert.ToHexString(bytes))
            .IsEqualTo("0100000200000000000000000000030200000007000000CDAB00000144332211");
    }
}
