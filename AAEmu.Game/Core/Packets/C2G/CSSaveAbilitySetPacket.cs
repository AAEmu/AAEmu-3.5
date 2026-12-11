using AAEmu.Commons.Network;
using AAEmu.Game.Core.Network.Game;
using AAEmu.Game.Models.Game.Char;

namespace AAEmu.Game.Core.Packets.C2G;

/// <summary>Клиент просит сохранить текущий набор способностей в слот.</summary>
public class CSSaveAbilitySetPacket() : GamePacket(CSOffsets.CSSaveAbilitySetPacket, 5)
{
    public sbyte SlotIndex { get; private set; }

    public override void Read(PacketStream stream)
    {
        SlotIndex = stream.ReadSByte();
        if (CharacterAbilitySets.Enabled)
            Connection.ActiveChar?.AbilitySetsState?.TrySave(SlotIndex);
    }
}
