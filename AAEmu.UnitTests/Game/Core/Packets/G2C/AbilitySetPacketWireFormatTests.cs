using AAEmu.Commons.Network;
using AAEmu.Game.Core.Packets.G2C;
using AAEmu.Game.Models.Game.Char;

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
}
