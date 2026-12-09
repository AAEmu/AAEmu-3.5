using AAEmu.Commons.Network;
using AAEmu.Game.Core.Network.Game;

namespace AAEmu.Game.Core.Packets.G2C;

/// <summary>0x1A1: the nation title/content were updated.</summary>
public class SCNationInfoSetPacket(string title, string content) : GamePacket(SCOffsets.SCNationInfoSetPacket, 5)
{
    public override PacketStream Write(PacketStream stream)
    {
        stream.Write(title ?? string.Empty);
        stream.Write(content ?? string.Empty);
        return stream;
    }
}
