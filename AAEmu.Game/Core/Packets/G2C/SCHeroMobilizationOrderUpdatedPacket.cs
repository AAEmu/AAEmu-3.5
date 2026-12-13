using AAEmu.Commons.Network;
using AAEmu.Game.Core.Network.Game;

namespace AAEmu.Game.Core.Packets.G2C;

/// <summary>
/// 3.5 capture 2026-02-16: action, type, todayCount, totalCount plus seven trailing bytes
/// whose meaning is not yet identified. Kept as zeros for byte-exact wire coverage.
/// </summary>
public class SCHeroMobilizationOrderUpdatedPacket(
    byte action, byte type, uint todayCount, uint totalCount)
    : GamePacket(SCOffsets.SCHeroMobilizationOrderUpdatedPacket, 5)
{
    public override PacketStream Write(PacketStream stream)
    {
        stream.Write(action);
        stream.Write(type);
        stream.Write(todayCount);
        stream.Write(totalCount);
        for (var i = 0; i < 7; i++)
            stream.Write((byte)0);
        return stream;
    }
}
