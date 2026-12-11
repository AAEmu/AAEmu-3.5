#nullable enable

using AAEmu.Commons.Network;
using AAEmu.Game.Models.Game.Skills;

namespace AAEmu.UnitTests.Game.Models.Game.Skills;

public class SkillObjectAbilitySetTests
{
    [Test]
    public async Task Type14_ReadsOneByteSlotIndex()
    {
        var stream = new PacketStream([0x0E, 0x02]);

        var skillObject = SkillObject.ReadFrom(stream, stream.ReadByte());

        await Assert.That(skillObject is SkillObjectAbilitySet).IsTrue();
        await Assert.That(((SkillObjectAbilitySet)skillObject).SlotIndex).IsEqualTo((byte)2);
        await Assert.That(stream.Pos).IsEqualTo(2);
    }

    [Test]
    public async Task Type14_WritesFlagAndSlotIndex()
    {
        var stream = new SkillObjectAbilitySet { SlotIndex = 2 }.Write(new PacketStream());

        await Assert.That(Convert.ToHexString(stream.GetBytes())).IsEqualTo("0E02");
    }
}
