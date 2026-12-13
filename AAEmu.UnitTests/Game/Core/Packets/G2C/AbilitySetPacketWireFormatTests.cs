using AAEmu.Commons.Network;
using AAEmu.Game.Core.Packets.G2C;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.Skills;

namespace AAEmu.UnitTests.Game.Core.Packets.G2C;

public class AbilitySetPacketWireFormatTests
{
    [Test]
    public async Task EmptyAbilitySets_WriteThreeEmptySlots()
    {
        var packet = new SCAbilitySetAllInfoPacket(new Character(null));
        var payload = packet.Write(new PacketStream()).GetBytes();

        await Assert.That(Convert.ToHexString(payload)).IsEqualTo(new string('0', 86));
    }

    [Test]
    public async Task SavedAbilitySet_WritesItsTypeCountBeforeTheAbilityPairs()
    {
        var character = new Character(null) { AbilitySetFreeActivationCount = 2 };
        var saved = new AbilitySetInfo();
        saved.SavedAbilitySets[0] = 1;
        saved.SavedAbilitySets[1] = 2;
        saved.SavedAbilitySets[2] = 3;
        saved.SavedHighAbilitySets[0] = 11;
        saved.SavedHighAbilitySets[1] = 12;
        saved.SavedHighAbilitySets[2] = 13;
        saved.Types.AddRange([0x1122u, 0x3344u]);
        saved.ExtraTypes.Add(0x5566u);
        character.AbilitySets.Add(saved);
        var packet = new SCAbilitySetAllInfoPacket(character);

        var payload = packet.Write(new PacketStream()).GetBytes();

        const string firstSlot = "02000000010B020C030D22110000443300000100000066550000";
        await Assert.That(Convert.ToHexString(payload)).IsEqualTo("02" + firstSlot + new string('0', 56));
    }

    [Test]
    public async Task UpdatedPacket_WritesResponseSlotAndFreeCount()
    {
        var packet = new SCAbilitySetUpdatedPacket(2, 1, 0);
        var payload = packet.Write(new PacketStream()).GetBytes();

        await Assert.That(Convert.ToHexString(payload)).IsEqualTo("020100000000");
    }

    // 3.5 capture 2026-02-16: ability swap and two high-ability reassignments.
    [Test]
    public async Task SwappedPacket_MatchesCapturedTriads()
    {
        var first = new SCAbilitySwappedPacket(0x00E543,
            [AbilityType.Wild, AbilityType.Vocation, AbilityType.Will],
            [AbilityType.Wild, AbilityType.Vocation, AbilityType.Will])
            .Write(new PacketStream()).GetBytes();
        var second = new SCAbilitySwappedPacket(0x012B22,
            [AbilityType.Vocation, AbilityType.None, AbilityType.None],
            [AbilityType.Adamant, AbilityType.None, AbilityType.None])
            .Write(new PacketStream()).GetBytes();

        await Assert.That(Convert.ToHexString(first)).IsEqualTo("43E500060608080404");
        await Assert.That(Convert.ToHexString(second)).IsEqualTo("222B0108030D0D0D0D");
    }

    [Test]
    public async Task HighAbilityActived_MatchesCapturedFrames()
    {
        var first = new SCHighAbilityActivedPacket(0x00E543, 1, AbilityType.Wild, 0, AbilityType.None, true)
            .Write(new PacketStream()).GetBytes();
        var second = new SCHighAbilityActivedPacket(0x00E543, 0, AbilityType.None, 1, AbilityType.Wild, true)
            .Write(new PacketStream()).GetBytes();

        await Assert.That(Convert.ToHexString(first)).IsEqualTo("43E5000106000D01");
        await Assert.That(Convert.ToHexString(second)).IsEqualTo("43E500000D010601");
    }

    [Test]
    public async Task SwappedPacket_WritesThreeOldAndNewPairs()
    {
        var packet = new SCAbilitySwappedPacket(7,
            [AbilityType.Fight, AbilityType.Magic, AbilityType.Wild],
            [AbilityType.Illusion, AbilityType.Adamant, AbilityType.Will]);
        var payload = packet.Write(new PacketStream()).GetBytes();

        await Assert.That(Convert.ToHexString(payload)).IsEqualTo("070000010207030604");
    }
}
