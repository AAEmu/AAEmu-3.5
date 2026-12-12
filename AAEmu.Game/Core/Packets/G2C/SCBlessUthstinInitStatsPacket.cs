using AAEmu.Commons.Network;
using AAEmu.Game.Core.Network.Game;

namespace AAEmu.Game.Core.Packets.G2C;

/// <summary>3.5 serializer: bc, bResult.</summary>
public class SCBlessUthstinInitStatsPacket(uint objId, bool result)
    : GamePacket(SCOffsets.SCBlessUthstinInitStatsPacket, 5)
{
    public override PacketStream Write(PacketStream stream)
    {
        stream.WriteBc(objId);
        stream.Write(result);
        return stream;
    }
}
