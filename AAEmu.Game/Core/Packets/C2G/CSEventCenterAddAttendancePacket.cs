using AAEmu.Commons.Network;
using AAEmu.Game.Core.Managers;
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

        var now = DateTime.UtcNow;
        var days = AttendanceManager.Instance.MarkToday(Connection.AccountId, now);
        Connection.SendPacket(new SCAccountAttendancePacket(days));
        Connection.SendPacket(new SCDbAttendanceTimePacket(true,
            new DateTimeOffset(DateTime.SpecifyKind(now, DateTimeKind.Utc)).ToUnixTimeSeconds()));
    }
}
