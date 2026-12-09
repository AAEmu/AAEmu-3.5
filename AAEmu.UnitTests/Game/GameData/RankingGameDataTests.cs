using AAEmu.Game.GameData;
using AAEmu.Game.Models.Game.Ranking;

using Microsoft.Data.Sqlite;

namespace AAEmu.UnitTests.Game.GameData;

/// <summary>
/// Smoke test of the loader against the shipped 3.5 client database. It is skipped when the
/// test output has no client data, so a trimmed CI tree does not fail on the missing file.
/// </summary>
public class RankingGameDataTests
{
    [Test]
    public async Task LoadsTheShippedBoardsScopesAndRewards()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Data", "compact.sqlite3");
        if (!File.Exists(path))
            return;

        using var connection = new SqliteConnection($"Data Source={path};Mode=ReadOnly");
        connection.Open();
        RankingGameData.Instance.Load(connection, connection);

        var fishing = RankingGameData.Instance.GetRank(2);
        await Assert.That(fishing).IsNotNull();
        await Assert.That(fishing!.Kind).IsEqualTo(RankKind.FishingLength);
        await Assert.That(fishing.ZoneGroupId).IsEqualTo(49u);
        await Assert.That(fishing.StartTime).IsEqualTo(6);
        await Assert.That(fishing.EndTime).IsEqualTo(24);

        // Boards 4 and 8 use rank kinds this server does not run.
        var supported = RankingGameData.Instance.SupportedRanks;
        await Assert.That(supported.Select(rank => rank.Id).OrderBy(id => id).SequenceEqual(new uint[] { 2, 3 })).IsTrue();

        var scopes = RankingGameData.Instance.ScopesOf(2);
        await Assert.That(scopes.Count).IsGreaterThan(0);

        var rewards = RankingGameData.Instance.ScopeRewardsOf(2);
        await Assert.That(rewards.Count).IsGreaterThan(0);
        await Assert.That(rewards[0].Reward.ItemId).IsGreaterThan(0u);
    }
}
