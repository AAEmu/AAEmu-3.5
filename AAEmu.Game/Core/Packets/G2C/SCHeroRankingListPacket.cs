using AAEmu.Commons.Network;
using AAEmu.Game.Core.Network.Game;

namespace AAEmu.Game.Core.Packets.G2C;

/// <summary>One line of the 3.5 hero ranking list.</summary>
public readonly record struct HeroRankingRow(uint Type, uint Leadership, uint Score, uint RankType);

/// <summary>
/// 0x014: the hero ranking list. The 3.5 serializer (<c>0x3992B760</c>) writes
/// <c>type, leadership, score, rankCount</c> and then four 32-bit fields per row.
/// </summary>
/// <remarks>
/// The object is 1628 bytes; the row array starts at <c>+0x20</c> with a 16-byte stride and the
/// count sits at <c>+0x658</c>, so 99 rows fit. The field meaning above is the serializer's
/// attributed names; the request/response semantics are still being confirmed live.
/// </remarks>
public class SCHeroRankingListPacket(uint type, uint leadership, uint score, IReadOnlyList<HeroRankingRow> rows)
    : GamePacket(SCOffsets.SCHeroRankingListPacket, 5)
{
    public const int MaxRows = 99;

    public override PacketStream Write(PacketStream stream)
    {
        stream.Write(type);
        stream.Write(leadership);
        stream.Write(score);

        var count = Math.Min(rows.Count, MaxRows);
        stream.Write((uint)count);
        for (var index = 0; index < count; index++)
        {
            var row = rows[index];
            stream.Write(row.Type);
            stream.Write(row.Leadership);
            stream.Write(row.Score);
            stream.Write(row.RankType);
        }

        return stream;
    }
}
