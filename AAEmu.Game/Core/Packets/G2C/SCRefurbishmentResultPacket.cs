using AAEmu.Commons.Network;
using AAEmu.Game.Core.Network.Game;

namespace AAEmu.Game.Core.Packets.G2C;

public class SCRefurbishmentResultPacket(ulong itemId, uint materialTemplateId,
    ushort oldPhysical, ushort oldMagical, ushort physical, ushort magical)
    : GamePacket(SCOffsets.SCRefurbishmentResultPacket, 5)
{
    public override PacketStream Write(PacketStream stream)
    {
        stream.Write((byte)1);
        stream.Write(itemId);
        stream.Write(materialTemplateId);
        stream.Write(oldPhysical);
        stream.Write(oldMagical);
        stream.Write(physical);
        stream.Write(magical);
        return stream;
    }
}
