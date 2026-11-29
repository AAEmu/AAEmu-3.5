using AAEmu.Commons.Network;
using AAEmu.Game.Core.Network.Game;
using AAEmu.Game.Models.Game.World;

namespace AAEmu.Game.Core.Packets.G2C;

public class SCInstantGameReadyPacket(ZoneInstanceId zoneInstanceId)
    : GamePacket(SCOffsets.SCInstantGameReadyPacket, 5)
{
    public override PacketStream Write(PacketStream stream) => stream.Write(zoneInstanceId);
}
