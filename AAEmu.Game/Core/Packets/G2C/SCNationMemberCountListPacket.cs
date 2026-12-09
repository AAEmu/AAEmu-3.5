using AAEmu.Commons.Network;
using AAEmu.Game.Core.Network.Game;

namespace AAEmu.Game.Core.Packets.G2C;

/// <summary>One nation's member counters in <see cref="SCNationMemberCountListPacket"/>.</summary>
public readonly record struct NationMemberCount(uint Type, ushort MemberCount, ushort MaxMemberCount);

/// <summary>0x230: member counters, capped by the client at 100 entries.</summary>
public class SCNationMemberCountListPacket(IReadOnlyList<NationMemberCount> counts)
    : GamePacket(SCOffsets.SCNationMemberCountListPacket, 5)
{
    public const int MaxEntries = 100;

    public override PacketStream Write(PacketStream stream)
    {
        var count = Math.Min(counts.Count, MaxEntries);
        stream.Write((uint)count);
        for (var index = 0; index < count; index++)
        {
            var entry = counts[index];
            stream.Write(entry.Type);
            stream.Write(entry.MemberCount);
            stream.Write(entry.MaxMemberCount);
        }

        return stream;
    }
}
