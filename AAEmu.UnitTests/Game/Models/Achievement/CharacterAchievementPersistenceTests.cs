using AAEmu.Game.Models.Game.Char;
using AAEmu.UnitTests.Utils.Mocks;

namespace AAEmu.UnitTests.Game.Models.Achievement;

/// <summary>In-memory state rules shared by the save/load path; no MySQL connection is needed.</summary>
public class CharacterAchievementPersistenceTests
{
    private const uint AchievementId = 1651;
    private const uint OtherAchievementId = 1652;

    private static CharacterAchievements NewState() => new CharacterMock().Achievements;

    [Test]
    public async Task SetAmount_KeepsTheHighWaterMark()
    {
        var state = NewState();

        await Assert.That(state.SetAmount(AchievementId, 5)).IsEqualTo(5);
        await Assert.That(state.SetAmount(AchievementId, 3)).IsEqualTo(5);
        await Assert.That(state.SetAmount(AchievementId, 6)).IsEqualTo(6);
        await Assert.That(state.Amount(AchievementId)).IsEqualTo(6);
        await Assert.That(state.IsComplete(AchievementId)).IsFalse();
    }

    [Test]
    public async Task Complete_IsOneWayAndKeepsTheFirstTimestamp()
    {
        var state = NewState();
        var first = new DateTime(2026, 12, 9, 10, 0, 0, DateTimeKind.Utc);
        var later = first.AddHours(1);

        await Assert.That(state.Complete(AchievementId, first)).IsTrue();
        await Assert.That(state.Complete(AchievementId, later)).IsFalse();
        await Assert.That(state.IsComplete(AchievementId)).IsTrue();
        await Assert.That(state.CompletedAt(AchievementId)).IsEqualTo(first);
    }

    [Test]
    public async Task Reset_DropsAmountCompletionAndTimestamp()
    {
        var state = NewState();
        state.SetAmount(AchievementId, 3);
        state.Complete(AchievementId, DateTime.UtcNow);

        state.Reset(AchievementId);

        await Assert.That(state.Amount(AchievementId)).IsEqualTo(0);
        await Assert.That(state.IsComplete(AchievementId)).IsFalse();
        await Assert.That(state.CompletedAt(AchievementId)).IsNull();
        await Assert.That(state.Snapshot().Count).IsEqualTo(0);
    }

    [Test]
    public async Task Snapshot_IsIsolatedFromLiveProgressAndFromItsCaller()
    {
        var state = NewState();
        var completedAt = new DateTime(2026, 12, 9, 10, 0, 0, DateTimeKind.Utc);
        state.SetAmount(AchievementId, 2);
        state.Complete(AchievementId, completedAt);

        var snapshot = state.Snapshot();
        state.SetAmount(AchievementId, 4);
        state.Complete(OtherAchievementId, completedAt);

        await Assert.That(snapshot.Count).IsEqualTo(1);
        await Assert.That(snapshot[0].AchievementId).IsEqualTo(AchievementId);
        await Assert.That(snapshot[0].Amount).IsEqualTo(2);
        await Assert.That(snapshot[0].CompletedAtUtc).IsEqualTo(completedAt);

        snapshot[0].Amount = 99;
        snapshot[0].CompletedAtUtc = null;

        await Assert.That(state.Amount(AchievementId)).IsEqualTo(4);
        await Assert.That(state.CompletedAt(AchievementId)).IsEqualTo(completedAt);
        await Assert.That(state.Snapshot().Count).IsEqualTo(2);
    }
}
