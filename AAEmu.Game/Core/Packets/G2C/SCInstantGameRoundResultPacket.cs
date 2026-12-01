using AAEmu.Commons.Network;
using AAEmu.Game.Core.Network.Game;
using AAEmu.Game.Models.Game.InstantGame.Static;
using AAEmu.Game.Models.Game.World;

namespace AAEmu.Game.Core.Packets.G2C;

public class SCInstantGameRoundResultPacket(ZoneInstanceId instanceId, BattlefieldEndingReason reason, InstantCorps winner,
    int corps1Wins, int corps2Wins, int round)
    : GamePacket(SCOffsets.SCInstantGameRoundResultPacket, 5)
{
    public override PacketStream Write(PacketStream stream)
    {
        stream.Write(instanceId);
        stream.Write((byte)reason);
        stream.Write((byte)winner);
        stream.Write(corps1Wins);
        stream.Write(corps2Wins);
        stream.Write(round);
        return stream;
    }
}
