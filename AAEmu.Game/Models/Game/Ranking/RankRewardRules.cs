namespace AAEmu.Game.Models.Game.Ranking;

/// <summary>Place-to-scope lookup used by the payout pass.</summary>
public static class RankRewardRules
{
    /// <summary>The first authored scope whose inclusive place range holds <paramref name="place"/>.</summary>
    public static RankScope FindScope(IReadOnlyList<RankScope> scopes, int place)
    {
        foreach (var scope in scopes)
        {
            if (scope.Contains(place))
                return scope;
        }

        return null;
    }
}
