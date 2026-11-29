using AAEmu.Commons.Network;
using AAEmu.Game.Core.Network.Game;
using AAEmu.Game.Models.Game.Char;

namespace AAEmu.Game.Core.Packets.G2C;

public class SCAbilitySetAllInfoPacket : GamePacket
{
    private readonly Character _character;

    public SCAbilitySetAllInfoPacket(Character character) : base(SCOffsets.SCAbilitySetAllInfoPacket, 5)
    {
        _character = character;
    }

    public override PacketStream Write(PacketStream stream)
    {
        const int SlotCount = 3;
        const int MaxTypesPerSlot = 36;
        const int MaxExtraTypesPerSlot = 32;

        var abilitySets = _character?.AbilitySets;
        stream.Write(_character?.AbilitySetFreeActivationCount ?? (byte)0);

        for (var i = 0; i < SlotCount; i++)
        {
            var abilitySet = abilitySets != null && i < abilitySets.Count ? abilitySets[i] : null;
            var typeCount = Math.Min(abilitySet?.Types.Count ?? 0, MaxTypesPerSlot);
            stream.Write(typeCount);

            for (var j = 0; j < 3; j++)
            {
                stream.Write(abilitySet?.SavedAbilitySets[j] ?? (byte)0);
                stream.Write(abilitySet?.SavedHighAbilitySets[j] ?? (byte)0);
            }

            for (var j = 0; j < typeCount; j++)
                stream.Write(abilitySet.Types[j]);

            var extraTypeCount = Math.Min(abilitySet?.ExtraTypes.Count ?? 0, MaxExtraTypesPerSlot);
            stream.Write(extraTypeCount);
            for (var j = 0; j < extraTypeCount; j++)
                stream.Write(abilitySet.ExtraTypes[j]);
        }

        return stream;
    }
}
