using AAEmu.Commons.Network;
using AAEmu.Game.Core.Managers;
using AAEmu.Game.Core.Network.Game;

namespace AAEmu.Game.Core.Packets.C2G;

/// <summary>
/// The client's event-timer take request. The 3.5 UI calls
/// <c>X2Player:TakeScheduleItem(button.scheduleType)</c>, which sends the row's id.
/// </summary>
public class CSTakeScheduleItemPacket() : GamePacket(CSOffsets.CSTakeScheduleItemPacket, 5)
{
    public override void Read(PacketStream stream)
    {
        var scheduleId = stream.ReadUInt32();
        ScheduleItemManager.Instance.Claim(Connection.ActiveChar, scheduleId);
    }
}
