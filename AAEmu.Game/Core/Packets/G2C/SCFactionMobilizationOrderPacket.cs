using AAEmu.Commons.Network;
using AAEmu.Game.Core.Network.Game;

namespace AAEmu.Game.Core.Packets.G2C;

/// <summary>
/// 3.5 capture 2026-02-16: action, type, count, then a length-prefixed faction name.
/// </summary>
public class SCFactionMobilizationOrderPacket(byte action, byte type, uint count, string factionName)
    : GamePacket(SCOffsets.SCFactionMobilizationOrderPacket, 5)
{
    public override PacketStream Write(PacketStream stream)
    {
        stream.Write(action);
        stream.Write(type);
        stream.Write(count);
        stream.Write(factionName);
        return stream;
    }
}
