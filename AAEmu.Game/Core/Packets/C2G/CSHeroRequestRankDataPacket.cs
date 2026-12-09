using AAEmu.Commons.Network;
using AAEmu.Game.Core.Managers;
using AAEmu.Game.Core.Network.Game;
using AAEmu.Game.Core.Packets.G2C;
using AAEmu.Game.GameData;
using AAEmu.Game.Models.Game.Features;
using AAEmu.Game.Models.Game.Ranking;

namespace AAEmu.Game.Core.Packets.C2G;

/// <summary>
/// 0x0EF: the client's hero-ranking request. The 3.5 reader (<c>0x39931440</c>) reads
/// <c>type</c> and <c>division</c> as two 32-bit fields. The answer is SCHeroRankingList 0x014.
/// </summary>
public class CSHeroRequestRankDataPacket() : GamePacket(CSOffsets.CSHeroRequestRankDataPacket, 5)
{
    public uint Type { get; private set; }
    public uint Division { get; private set; }

    public override void Read(PacketStream stream)
    {
        Type = stream.ReadUInt32();
        Division = stream.ReadUInt32();
        Logger.Debug("HeroRequestRankData, Type: {0}, Division: {1}", Type, Division);

        if (!FeaturesManager.Fsets.Check(Feature.ranking) || Connection.ActiveChar == null)
            return;

        var board = ResolveBoard(Type);
        var rows = board == null
            ? []
            : BuildRows(board, Division);

        Connection.ActiveChar.SendPacket(new SCHeroRankingListPacket(Type, 0, 0, rows));
    }

    /// <summary>
    /// The request's <c>type</c> may name the board id or its authored rank kind; accept both.
    /// </summary>
    private static RankDefinition ResolveBoard(uint type)
    {
        var byId = RankingGameData.Instance.GetRank(type);
        if (byId is { IsSupported: true })
            return byId;

        return RankingGameData.Instance.SupportedRanks.FirstOrDefault(rank => rank.RankKindId == type);
    }

    private static List<HeroRankingRow> BuildRows(RankDefinition board, uint division)
    {
        var entries = RankingManager.Instance.GetTop(board.Id, 200, DateTime.UtcNow);
        var scope = RankingGameData.Instance.GetScope(division);
        if (scope != null)
        {
            var skip = Math.Max(0, scope.ScopeFrom - 1);
            var take = Math.Max(0, scope.ScopeTo - scope.ScopeFrom + 1);
            entries = entries.Skip(skip).Take(take).ToList();
        }

        return entries
            .Take(SCHeroRankingListPacket.MaxRows)
            .Select(entry => new HeroRankingRow(board.Id, 0, entry.V1, 0))
            .ToList();
    }
}
