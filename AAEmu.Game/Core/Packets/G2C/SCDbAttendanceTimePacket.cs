using AAEmu.Commons.Network;
using AAEmu.Game.Core.Network.Game;

namespace AAEmu.Game.Core.Packets.G2C;

/// <summary>
/// 0x252: attendance acknowledgement. The 3.5 reader is <c>{bool result, i64 dbAttendanceTime}</c>;
/// the time is a Unix timestamp in seconds.
/// </summary>
public class SCDbAttendanceTimePacket(bool result, long dbAttendanceTime)
    : GamePacket(SCOffsets.SCDbAttendanceTimePacket, 5)
{
    public override PacketStream Write(PacketStream stream)
    {
        stream.Write(result);
        stream.Write(dbAttendanceTime);
        return stream;
    }
}
