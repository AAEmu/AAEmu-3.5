using AAEmu.Commons.Network;
using AAEmu.Game.Core.Network.Game;

namespace AAEmu.Game.Core.Packets.G2C;

/// <summary>
/// Opens the scheduled-event banner/timer.
/// </summary>
/// <remarks>
/// 3.5 wire body (verified against a retail 3.5 capture):
/// <c>u32 id; i32 values[21]; i32 changes; u8 priority; u8 startDate; u8 periodDate;
/// u8 hour; u8 minute; i32 periodMinutes; u8 weekDay; string openMessage</c>.
/// </remarks>
public class SCScheduledEventStartedPacket : GamePacket
{
    public const int ValueCount = 21;

    private readonly uint _id;
    private readonly int[] _values;
    private readonly int _changes;
    private readonly byte _priority;
    private readonly byte _startDate;
    private readonly byte _periodDate;
    private readonly byte _hour;
    private readonly byte _minute;
    private readonly int _periodMinutes;
    private readonly byte _weekDay;
    private readonly string _openMessage;

    public SCScheduledEventStartedPacket(
        uint id,
        int[] values,
        int changes,
        byte priority,
        byte startDate,
        byte periodDate,
        byte hour,
        byte minute,
        int periodMinutes,
        byte weekDay,
        string openMessage)
        : base(SCOffsets.SCScheduledEventStartedPacket, 5)
    {
        _id = id;
        _values = values ?? [];
        _changes = changes;
        _priority = priority;
        _startDate = startDate;
        _periodDate = periodDate;
        _hour = hour;
        _minute = minute;
        _periodMinutes = periodMinutes;
        _weekDay = weekDay;
        _openMessage = openMessage ?? string.Empty;
    }

    public override PacketStream Write(PacketStream stream)
    {
        stream.Write(_id);
        for (var i = 0; i < ValueCount; i++)
            stream.Write(i < _values.Length ? _values[i] : 0);
        stream.Write(_changes);
        stream.Write(_priority);
        stream.Write(_startDate);
        stream.Write(_periodDate);
        stream.Write(_hour);
        stream.Write(_minute);
        stream.Write(_periodMinutes);
        stream.Write(_weekDay);
        stream.Write(_openMessage);
        return stream;
    }
}
