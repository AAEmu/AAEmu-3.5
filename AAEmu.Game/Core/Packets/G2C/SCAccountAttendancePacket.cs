using AAEmu.Commons.Network;
using AAEmu.Game.Core.Network.Game;
using AAEmu.Game.Models.Game;

namespace AAEmu.Game.Core.Packets.G2C;

/// <summary>
/// 0x298: account-wide monthly attendance calendar. The 3.5 body is exactly 31 i64 Unix
/// timestamps; a zero slot is an unattended day.
/// </summary>
public class SCAccountAttendancePacket(long[] days)
    : GamePacket(SCOffsets.SCAccountAttendancePacket, 5)
{
    public override PacketStream Write(PacketStream stream)
    {
        for (var i = 0; i < AttendanceRules.DaysInMonth; i++)
            stream.Write(days is { Length: AttendanceRules.DaysInMonth } ? days[i] : 0L);

        return stream;
    }
}
