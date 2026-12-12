using AAEmu.Commons.Network;
using AAEmu.Game.Core.Network.Game;

namespace AAEmu.Game.Core.Packets.G2C;

/// <summary>3.5 serializer: bc, bResult, extendMaxStats, applyExtendCount.</summary>
public class SCBlessUthstinExtendMaxStatsPacket(uint objId, bool result, int extendMaxStats, int applyExtendCount)
    : GamePacket(SCOffsets.SCBlessUthstinExtendMaxStatsPacket, 5)
{
    public override PacketStream Write(PacketStream stream)
    {
        stream.WriteBc(objId);
        stream.Write(result);
        stream.Write(extendMaxStats);
        stream.Write(applyExtendCount);
        return stream;
    }
}
