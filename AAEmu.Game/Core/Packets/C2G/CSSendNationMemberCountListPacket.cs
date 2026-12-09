using AAEmu.Commons.Network;
using AAEmu.Game.Core.Managers;
using AAEmu.Game.Core.Network.Game;
using AAEmu.Game.Core.Packets.G2C;

namespace AAEmu.Game.Core.Packets.C2G;

/// <summary>0x055: asks for the member counters of the player nations (empty body).</summary>
public class CSSendNationMemberCountListPacket() : GamePacket(CSOffsets.CSSendNationMemberCountListPacket, 5)
{
    public override void Read(PacketStream stream)
    {
        var counts = NationManager.Instance.MemberCounts()
            .Select(row => new NationMemberCount(
                row.Nation.Id,
                (ushort)Math.Clamp(row.Members, 0, ushort.MaxValue),
                (ushort)Math.Clamp(row.MaxMembers, 0, ushort.MaxValue)))
            .ToList();

        Connection.ActiveChar?.SendPacket(new SCNationMemberCountListPacket(counts));
    }
}
