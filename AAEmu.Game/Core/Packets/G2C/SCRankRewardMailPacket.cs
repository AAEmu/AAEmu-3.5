using AAEmu.Commons.Network;
using AAEmu.Game.Core.Network.Game;

namespace AAEmu.Game.Core.Packets.G2C;

/// <summary>0x224: "a ranking reward mail arrived" notice (IDA serializer 0x3992AC70).</summary>
public class SCRankRewardMailPacket(uint rankId) : GamePacket(SCOffsets.SCRankRewardMailPacket, 5)
{
    public override PacketStream Write(PacketStream stream)
    {
        stream.Write(rankId);
        return stream;
    }
}
