using AAEmu.Commons.Network;
using AAEmu.Game.Core.Packets.G2C;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.Units;

namespace AAEmu.UnitTests.Game.Core.Packets.G2C;

public class SCCooldownsPacketTests
{
    [Test]
    public async Task WritesSkillAndTagEntriesWithMatchingTotals()
    {
        var now = DateTime.UtcNow;
        var cooldowns = new UnitCooldowns();
        cooldowns.Cooldowns[100] = now.AddSeconds(5);
        CharacterSkillCooldownPersistence.RestoreTag(cooldowns, 144, now.AddSeconds(7), now);

        var bytes = new SCCooldownsPacket(cooldowns).Write(new PacketStream()).GetBytes();
        var offset = 0;

        await Assert.That(ReadInt(bytes, ref offset)).IsEqualTo(1);
        await Assert.That(ReadUInt(bytes, ref offset)).IsEqualTo(100u);
        var skillTotal = ReadUInt(bytes, ref offset);
        var skillRemaining = ReadUInt(bytes, ref offset);
        await Assert.That(skillTotal).IsEqualTo(skillRemaining);

        await Assert.That(ReadInt(bytes, ref offset)).IsEqualTo(1);
        await Assert.That(ReadUInt(bytes, ref offset)).IsEqualTo(144u);
        var tagTotal = ReadUInt(bytes, ref offset);
        var tagRemaining = ReadUInt(bytes, ref offset);
        await Assert.That(tagTotal).IsEqualTo(tagRemaining);
    }

    [Test]
    public async Task ExpiredEntriesAreOmitted()
    {
        var cooldowns = new UnitCooldowns();
        cooldowns.Cooldowns[100] = DateTime.UtcNow.AddSeconds(-1);

        var bytes = new SCCooldownsPacket(cooldowns).Write(new PacketStream()).GetBytes();
        var offset = 0;

        await Assert.That(ReadInt(bytes, ref offset)).IsEqualTo(0);
        await Assert.That(ReadInt(bytes, ref offset)).IsEqualTo(0);
        await Assert.That(offset).IsEqualTo(bytes.Length);
    }

    private static int ReadInt(byte[] bytes, ref int offset)
    {
        var value = BitConverter.ToInt32(bytes, offset);
        offset += 4;
        return value;
    }

    private static uint ReadUInt(byte[] bytes, ref int offset)
    {
        var value = BitConverter.ToUInt32(bytes, offset);
        offset += 4;
        return value;
    }
}
