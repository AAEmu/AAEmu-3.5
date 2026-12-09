using AAEmu.Commons.Network;
using AAEmu.Game.Core.Network.Game;

namespace AAEmu.Game.Core.Packets.G2C;

/// <summary>0x257: nation info window (type, title, content, relation flag).</summary>
public class SCNationInfoGetPacket(uint type, string title, string content, bool relation)
    : GamePacket(SCOffsets.SCNationInfoGetPacket, 5)
{
    public override PacketStream Write(PacketStream stream)
    {
        stream.Write(type);
        stream.Write(title ?? string.Empty);
        stream.Write(content ?? string.Empty);
        stream.Write(relation);
        return stream;
    }
}
