using AAEmu.Commons.Network;
using AAEmu.Game.Core.Network.Game;

namespace AAEmu.Game.Core.Packets.G2C;

/// <summary>0x1CA: one member joined the nation.</summary>
public class SCNationMemberAddPacket(NationMemberRow member) : GamePacket(SCOffsets.SCNationMemberAddPacket, 5)
{
    public override PacketStream Write(PacketStream stream)
    {
        SCNationMemberListPacket.WriteMember(stream, member);
        return stream;
    }
}
