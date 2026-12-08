using AAEmu.Commons.Network;
using AAEmu.Game.Core.Network.Game;

namespace AAEmu.Game.Core.Packets.G2C;

/// <summary>
/// Closes the scheduled-event banner/timer.
/// </summary>
/// <remarks>
/// 3.5 wire body (verified against a retail 3.5 capture): <c>u32 id; string closeMessage</c>.
/// </remarks>
public class SCScheduledEventEndedPacket(uint id, string closeMessage)
    : GamePacket(SCOffsets.SCScheduledEventEndedPacket, 5)
{
    public override PacketStream Write(PacketStream stream)
    {
        stream.Write(id);
        stream.Write(closeMessage ?? string.Empty);
        return stream;
    }
}
