using AAEmu.Commons.Network;
using AAEmu.Game.Core.Network.Game;
using AAEmu.Game.Core.Packets.G2C;

namespace AAEmu.Game.Core.Packets.C2G;

/// <summary>
/// 0x019: event-center attendance request. The client sends the event id; the 3.5 writer
/// serializes only that u32, so the remaining bytes are fixed padding.
/// </summary>
public class CSEventCenterAddAttendancePacket() : GamePacket(CSOffsets.CSEventCenterAddAttendancePacket, 5)
{
    public override void Read(PacketStream stream)
    {
        var eventId = stream.ReadUInt32();
        Logger.Debug("EventCenterAddAttendance, eventId: {0}", eventId);

        if (Connection.ActiveChar != null)
        {
            Connection.ActiveChar.SendPacket(new SCDbAttendanceTimePacket(true,
                DateTimeOffset.UtcNow.ToUnixTimeSeconds()));
        }
    }
}
