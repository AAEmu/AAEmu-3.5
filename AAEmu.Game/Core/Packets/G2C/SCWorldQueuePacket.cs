using AAEmu.Commons.Network;
using AAEmu.Game.Core.Network.Game;

namespace AAEmu.Game.Core.Packets.G2C;

/// <summary>
/// World login queue state.
/// </summary>
/// <remarks>
/// 3.5 wire body (verified against a retail 3.5 capture):
/// <c>u8 worldId, u8 userGrade, u16 myTurn, u16 normalLength, u16 premiumLength, u32 dummyWaitTime</c>.
/// </remarks>
public class SCWorldQueuePacket(byte worldId, byte userGrade, ushort myTurn, ushort normalLenght,
    ushort premiumLenght, uint dummyWaitTime)
    : GamePacket(SCOffsets.SCWorldQueuePacket, 5)
{
    public override PacketStream Write(PacketStream stream)
    {
        stream.Write(worldId);
        stream.Write(userGrade);
        stream.Write(myTurn);
        stream.Write(normalLenght);
        stream.Write(premiumLenght);
        stream.Write(dummyWaitTime);
        return stream;
    }
}
