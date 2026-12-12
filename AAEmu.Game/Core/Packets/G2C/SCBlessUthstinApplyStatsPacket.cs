using AAEmu.Commons.Network;
using AAEmu.Game.Core.Network.Game;
using AAEmu.Game.Models.Game.Char;

namespace AAEmu.Game.Core.Packets.G2C;

/// <summary>3.5 serializer: bc, bResult, 5x stats, normalApplyCount, specialApplyCount, bLogin.</summary>
public class SCBlessUthstinApplyStatsPacket(
    uint objId, bool result, int[] stats, int normalApplyCount, int specialApplyCount, bool login)
    : GamePacket(SCOffsets.SCBlessUthstinApplyStatsPacket, 5)
{
    public override PacketStream Write(PacketStream stream)
    {
        stream.WriteBc(objId);
        stream.Write(result);
        for (var i = 0; i < BlessUthstinRules.StatCount; i++)
            stream.Write(i < stats.Length ? stats[i] : 0);
        stream.Write(normalApplyCount);
        stream.Write(specialApplyCount);
        stream.Write(login);
        return stream;
    }
}
