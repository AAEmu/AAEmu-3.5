using AAEmu.Commons.Network;
using AAEmu.Game.Core.Network.Game;

namespace AAEmu.Game.Core.Packets.G2C;

/// <summary>
/// Результат операции с пресетом: sbyte responseType, u32 slotIndex, sbyte usedFreeActivationCount.
/// </summary>
public class SCAbilitySetUpdatedPacket(sbyte responseType, uint slotIndex, sbyte usedFreeActivationCount)
    : GamePacket(SCOffsets.SCAbilitySetUpdatedPacket, 5)
{
    public override PacketStream Write(PacketStream stream)
    {
        stream.Write(responseType);
        stream.Write(slotIndex);
        stream.Write(usedFreeActivationCount);
        return stream;
    }
}
