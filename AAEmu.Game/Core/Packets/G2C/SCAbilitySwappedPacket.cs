using AAEmu.Commons.Network;
using AAEmu.Game.Core.Network.Game;
using AAEmu.Game.Models.Game.Skills;

namespace AAEmu.Game.Core.Packets.G2C;

public class SCAbilitySwappedPacket : GamePacket
{
    private readonly uint _objId;
    private readonly AbilityType[] _oldAbilities;
    private readonly AbilityType[] _newAbilities;

    public SCAbilitySwappedPacket(uint objId, AbilityType oldAbilityId, AbilityType abilityId)
        : base(SCOffsets.SCAbilitySwappedPacket, 5)
    {
        _objId = objId;
        _oldAbilities = [oldAbilityId, AbilityType.General, AbilityType.General];
        _newAbilities = [abilityId, AbilityType.General, AbilityType.General];
    }

    /// <summary>Полная тройка деревьев: 3.5-клиент ожидает три пары old/new.</summary>
    public SCAbilitySwappedPacket(uint objId, AbilityType[] oldAbilities, AbilityType[] newAbilities)
        : base(SCOffsets.SCAbilitySwappedPacket, 5)
    {
        _objId = objId;
        _oldAbilities = oldAbilities;
        _newAbilities = newAbilities;
    }

    public override PacketStream Write(PacketStream stream)
    {
        stream.WriteBc(_objId);
        for (var i = 0; i < 3; i++)
        {
            stream.Write((byte)_oldAbilities[i]);
            stream.Write((byte)_newAbilities[i]);
        }
        return stream;
    }
}
