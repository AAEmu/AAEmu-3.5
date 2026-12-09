using AAEmu.Game.Models.Game.Ranking;

namespace AAEmu.UnitTests.Game.Models;

public class RankScoreRulesTests
{
    [Test]
    public async Task ArenaSumsBothFigures()
    {
        var (v1, v2) = RankScoreRules.Merge(RankKind.Arena, 100, 4, 25, 1);

        await Assert.That(v1).IsEqualTo(125);
        await Assert.That(v2).IsEqualTo(5);
    }

    [Test]
    public async Task FishingWeightSumsOnlyWeight()
    {
        var (v1, v2) = RankScoreRules.Merge(RankKind.FishingWeight, 300, 7, 45, 99);

        await Assert.That(v1).IsEqualTo(345);
        await Assert.That(v2).IsEqualTo(7);
    }

    [Test]
    public async Task FishingLengthKeepsTheBestCatch()
    {
        var (betterV1, betterV2) = RankScoreRules.Merge(RankKind.FishingLength, 300, 7, 350, 99);
        var (worseV1, worseV2) = RankScoreRules.Merge(RankKind.FishingLength, 300, 7, 250, 99);

        await Assert.That(betterV1).IsEqualTo(350);
        await Assert.That(worseV1).IsEqualTo(300);
        await Assert.That(betterV2).IsEqualTo(7);
        await Assert.That(worseV2).IsEqualTo(7);
    }

    [Test]
    public async Task ZeroContributionIsIgnored()
    {
        await Assert.That(RankScoreRules.Contributes(RankKind.Arena, 0, 0)).IsFalse();
        await Assert.That(RankScoreRules.Contributes(RankKind.Arena, 0, 1)).IsTrue();
        await Assert.That(RankScoreRules.Contributes(RankKind.FishingWeight, 0, 5)).IsTrue();
        await Assert.That(RankScoreRules.Contributes(RankKind.FishingLength, 0, 5)).IsFalse();
        await Assert.That(RankScoreRules.Contributes(RankKind.FishingLength, 5, 0)).IsTrue();
    }

    [Test]
    public async Task SumsSaturateAtTheIntegerLimits()
    {
        var (high, _) = RankScoreRules.Merge(RankKind.Arena, int.MaxValue - 1, 0, 10, 0);
        var (low, _) = RankScoreRules.Merge(RankKind.Arena, int.MinValue + 1, 0, -10, 0);

        await Assert.That(high).IsEqualTo(int.MaxValue);
        await Assert.That(low).IsEqualTo(int.MinValue);
    }

    [Test]
    public async Task RewardScopeIsTheFirstMatchingPlaceBand()
    {
        var scopes = new List<RankScope>
        {
            new() { Id = 1, ScopeFrom = 1, ScopeTo = 3 },
            new() { Id = 2, ScopeFrom = 4, ScopeTo = 10 }
        };

        await Assert.That(RankRewardRules.FindScope(scopes, 2)?.Id).IsEqualTo(1u);
        await Assert.That(RankRewardRules.FindScope(scopes, 5)?.Id).IsEqualTo(2u);
        await Assert.That(RankRewardRules.FindScope(scopes, 11)).IsNull();
    }
}
