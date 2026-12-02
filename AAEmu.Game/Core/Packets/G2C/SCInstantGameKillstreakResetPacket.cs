using AAEmu.Commons.Network;
using AAEmu.Game.Core.Network.Game;
using AAEmu.Game.Models.Game.World;

namespace AAEmu.Game.Core.Packets.G2C;

public class SCInstantGameKillstreakResetPacket(ZoneInstanceId zoneInstanceId)
    : GamePacket(SCOffsets.SCInstantGameKillstreakResetPacket, 5)
{
    public override PacketStream Write(PacketStream stream) => stream.Write(zoneInstanceId);
}
