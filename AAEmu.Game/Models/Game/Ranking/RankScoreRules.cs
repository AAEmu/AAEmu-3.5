namespace AAEmu.Game.Models.Game.Ranking;

/// <summary>
/// How a board's two figures move when an event is accepted. Arena sums both, the fishing-weight
/// board sums the primary figure, and the fishing-length board keeps the best primary figure.
/// </summary>
public static class RankScoreRules
{
    public static bool Contributes(RankKind kind, int addV1, int addV2) =>
        kind == RankKind.FishingLength ? addV1 != 0 : addV1 != 0 || addV2 != 0;

    public static (int V1, int V2) Merge(RankKind kind, int currentV1, int currentV2, int addV1, int addV2) =>
        kind switch
        {
            RankKind.Arena => (SaturatingAdd(currentV1, addV1), SaturatingAdd(currentV2, addV2)),
            RankKind.FishingWeight => (SaturatingAdd(currentV1, addV1), currentV2),
            RankKind.FishingLength => (Math.Max(currentV1, addV1), currentV2),
            _ => (currentV1, currentV2)
        };

    private static int SaturatingAdd(int value, int add)
    {
        var result = (long)value + add;
        if (result > int.MaxValue)
            return int.MaxValue;
        if (result < int.MinValue)
            return int.MinValue;
        return (int)result;
    }
}
