using AAEmu.Commons.Network;
using AAEmu.Game.Core.Network.Game;
using AAEmu.Game.Models.Game.World;

namespace AAEmu.Game.Core.Packets.G2C;

public class SCInstantGameUpdateTimePacket(ZoneInstanceId instanceId, uint time, int round)
    : GamePacket(SCOffsets.SCInstantGameUpdateTimePacket, 5)
{
    public override PacketStream Write(PacketStream stream)
    {
        stream.Write(instanceId);
        stream.Write(time);
        stream.Write(time);
        stream.Write(round);
        return stream;
    }
}
