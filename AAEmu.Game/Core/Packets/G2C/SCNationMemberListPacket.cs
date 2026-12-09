using AAEmu.Commons.Network;
using AAEmu.Game.Core.Network.Game;

namespace AAEmu.Game.Core.Packets.G2C;

/// <summary>One nation member line (3.5 serializer <c>sub_39932EB0</c>).</summary>
public readonly record struct NationMemberRow(
    uint Type,
    string Name,
    byte Level,
    byte HeirLevel,
    uint Type2,
    uint Type3,
    byte State);

/// <summary>0x246: the nation member list, capped by the client at 20 entries.</summary>
public class SCNationMemberListPacket(IReadOnlyList<NationMemberRow> members)
    : GamePacket(SCOffsets.SCNationMemberListPacket, 5)
{
    public const int MaxEntries = 20;

    public override PacketStream Write(PacketStream stream)
    {
        var count = Math.Min(members.Count, MaxEntries);
        stream.Write((byte)count);
        for (var index = 0; index < count; index++)
            WriteMember(stream, members[index]);
        return stream;
    }

    internal static void WriteMember(PacketStream stream, NationMemberRow member)
    {
        stream.Write(member.Type);
        stream.Write(member.Name ?? string.Empty);
        stream.Write(member.Level);
        stream.Write(member.HeirLevel);
        stream.Write(member.Type2);
        stream.Write(member.Type3);
        stream.Write(member.State);
    }
}
