using AAEmu.Commons.Network;
using AAEmu.Game.Core.Network.Game;
using AAEmu.Game.Models.Game.Char;

namespace AAEmu.Game.Core.Packets.C2G;

/// <summary>Клиент удаляет сохранённый набор способностей.</summary>
public class CSDeleteAbilitySetPacket() : GamePacket(CSOffsets.CSDeleteAbilitySetPacket, 5)
{
    public sbyte SlotIndex { get; private set; }

    public override void Read(PacketStream stream)
    {
        SlotIndex = stream.ReadSByte();
        if (CharacterAbilitySets.Enabled)
            Connection.ActiveChar?.AbilitySetsState?.TryDelete(SlotIndex);
    }
}
