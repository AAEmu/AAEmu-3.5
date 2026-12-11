using AAEmu.Commons.Network;
using AAEmu.Game.Core.Network.Game;
using AAEmu.Game.Models.Game.Char;

namespace AAEmu.Game.Core.Packets.C2G;

/// <summary>Клиент запрашивает расширение числа слотов наборов способностей. Тело пустое.</summary>
public class CSRequestExpandAbilitySetSlotPacket() : GamePacket(CSOffsets.CSRequestExpandAbilitySetSlotPacket, 5)
{
    public override void Read(PacketStream stream)
    {
        if (CharacterAbilitySets.Enabled)
            Connection.ActiveChar?.AbilitySetsState?.TryExpand();
    }
}
