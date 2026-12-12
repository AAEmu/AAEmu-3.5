using AAEmu.Commons.Network;
using AAEmu.Game.Core.Network.Game;

namespace AAEmu.Game.Core.Packets.G2C;

/// <summary>3.5 serializer: bc, bResult, skillType, incStatsKind, decStatsKind, incStatsPoint, decStatsPoint.</summary>
public class SCBlessUthstinConsumeApplyStatsPacket(
    uint objId, bool result, int skillType, int incStatsKind, int decStatsKind, int incStatsPoint, int decStatsPoint)
    : GamePacket(SCOffsets.SCBlessUthstinConsumeApplyStatsPacket, 5)
{
    public override PacketStream Write(PacketStream stream)
    {
        stream.WriteBc(objId);
        stream.Write(result);
        stream.Write(skillType);
        stream.Write(incStatsKind);
        stream.Write(decStatsKind);
        stream.Write(incStatsPoint);
        stream.Write(decStatsPoint);
        return stream;
    }
}
