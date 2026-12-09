using AAEmu.Commons.Network;
using AAEmu.Game.Core.Network.Game;

namespace AAEmu.Game.Core.Packets.G2C;

/// <summary>0x0E7: one member left the nation (two 32-bit ids).</summary>
public class SCNationMemberRemovePacket(uint type, uint type2) : GamePacket(SCOffsets.SCNationMemberRemovePacket, 5)
{
    public override PacketStream Write(PacketStream stream)
    {
        stream.Write(type);
        stream.Write(type2);
        return stream;
    }
}
