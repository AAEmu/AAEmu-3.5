using AAEmu.Commons.Network;

namespace AAEmu.Game.Models.Game;

public class ScheduleItem : PacketMarshaler
{
    /// <summary>
    /// The <c>schedule_items.id</c> of the event row. The wire field is called "type" and is not
    /// an item template id.
    /// </summary>
    public uint ScheduleId { get; set; }

    public byte Gave { get; set; }
    public int Acumulated { get; set; }
    public DateTime Updated { get; set; }

    public override PacketStream Write(PacketStream stream)
    {
        stream.Write(ScheduleId);
        stream.Write(Gave);
        stream.Write(Acumulated);
        stream.Write(Updated);
        return stream;
    }
}
