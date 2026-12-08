using AAEmu.Game.Models.Game.Achievement;

namespace AAEmu.UnitTests.Game.Models.Achievement;

public class AchievementRulesTests
{
    private static AchievementObjective Objective(uint id, uint recordId) => new(id, recordId);

    private static Func<uint, int> Values(params (uint RecordId, int Value)[] values)
    {
        var map = values.ToDictionary(value => value.RecordId, value => value.Value);
        return recordId => map.GetValueOrDefault(recordId);
    }

    [Test]
    public async Task SummingShape_AddsRecordValuesAndClampsProgress()
    {
        var objectives = new[] { Objective(1, 10), Objective(2, 11), Objective(3, 12) };

        var evaluation = AchievementRules.Evaluate(10, completeOr: false, objectives,
            Values((10, 4), (11, 3), (12, 0)));

        await Assert.That(evaluation.Satisfied).IsEqualTo(2);
        await Assert.That(evaluation.Progress).IsEqualTo(7);
        await Assert.That(evaluation.Required).IsEqualTo(10);
        await Assert.That(evaluation.Complete).IsFalse();
    }

    [Test]
    public async Task SummingShape_CompletesAtTheAuthoredTotal()
    {
        var objectives = new[] { Objective(1, 10), Objective(2, 11) };

        var evaluation = AchievementRules.Evaluate(10, completeOr: false, objectives,
            Values((10, 6), (11, 4)));

        await Assert.That(evaluation.Progress).IsEqualTo(10);
        await Assert.That(evaluation.Complete).IsTrue();
    }

    [Test]
    public async Task CountingShape_CountsTouchedObjectivesNotTheirValues()
    {
        var objectives = new[] { Objective(1, 10), Objective(2, 11), Objective(3, 12) };

        var evaluation = AchievementRules.Evaluate(2, completeOr: true, objectives,
            Values((10, 50), (11, 1), (12, 0)));

        await Assert.That(evaluation.Satisfied).IsEqualTo(2);
        await Assert.That(evaluation.Progress).IsEqualTo(2);
        await Assert.That(evaluation.Complete).IsTrue();
    }

    [Test]
    public async Task CompleteNumZero_RequiresEveryObjective()
    {
        var objectives = new[] { Objective(1, 10), Objective(2, 11), Objective(3, 12) };

        var missing = AchievementRules.Evaluate(0, completeOr: false, objectives,
            Values((10, 5), (11, 5), (12, 0)));
        var complete = AchievementRules.Evaluate(0, completeOr: true, objectives,
            Values((10, 1), (11, 1), (12, 1)));

        await Assert.That(missing.Progress).IsEqualTo(2);
        await Assert.That(missing.Complete).IsFalse();
        await Assert.That(complete.Progress).IsEqualTo(3);
        await Assert.That(complete.Complete).IsTrue();
    }

    [Test]
    public async Task AchievementWithoutObjectives_NeverCompletes()
    {
        var evaluation = AchievementRules.Evaluate(5, completeOr: false, [], _ => int.MaxValue);

        await Assert.That(evaluation.Progress).IsEqualTo(0);
        await Assert.That(evaluation.Complete).IsFalse();
    }

    [Test]
    public async Task PrerequisitesMet_RequiresEveryListedAchievement()
    {
        var completed = new HashSet<uint> { 1, 2 };

        await Assert.That(AchievementRules.PrerequisitesMet([1, 2], completed.Contains)).IsTrue();
        await Assert.That(AchievementRules.PrerequisitesMet([1, 3], completed.Contains)).IsFalse();
        await Assert.That(AchievementRules.PrerequisitesMet([], completed.Contains)).IsTrue();
    }
}
