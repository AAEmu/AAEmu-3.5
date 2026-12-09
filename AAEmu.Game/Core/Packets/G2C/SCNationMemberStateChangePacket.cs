using AAEmu.Commons.Network;
using AAEmu.Game.Core.Network.Game;

namespace AAEmu.Game.Core.Packets.G2C;

/// <summary>0x022: one nation member changed state (level/heir/appearance).</summary>
public class SCNationMemberStateChangePacket(NationMemberRow member)
    : GamePacket(SCOffsets.SCNationMemberStateChangePacket, 5)
{
    public override PacketStream Write(PacketStream stream)
    {
        SCNationMemberListPacket.WriteMember(stream, member);
        return stream;
    }
}
