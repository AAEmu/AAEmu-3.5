namespace AAEmu.Game.Models.Game.Achievement;

/// <summary>
/// One objective of an achievement: the record whose value counts towards it.
/// </summary>
/// <param name="ObjectiveId">The <c>achievement_objectives</c> row.</param>
/// <param name="RecordId">The <c>char_records</c> counter this objective watches.</param>
public readonly record struct AchievementObjective(uint ObjectiveId, uint RecordId);

/// <summary>How far a character has got with one achievement.</summary>
/// <param name="Progress">What to report as the character's amount for the achievement.</param>
/// <param name="Required">The amount the achievement asks for.</param>
/// <param name="Satisfied">How many of its objectives have been touched at all.</param>
/// <param name="Complete">Whether the amount has been reached.</param>
public readonly record struct AchievementEvaluation(int Progress, int Required, int Satisfied, bool Complete);

/// <summary>
/// What an achievement's <c>complete_num</c> and <c>complete_or</c> mean, and when it is complete.
/// </summary>
/// <remarks>
/// <c>complete_or</c> picks one of two shapes: true counts objectives (a house row lists 116 designs
/// and one is enough), false sums the objectives' record values (1,200 quests split over 11
/// records). <c>complete_num</c> 0 means "all of them" under either flag.
/// </remarks>
public static class AchievementRules
{
    /// <summary>Evaluates an achievement against the character's record values.</summary>
    public static AchievementEvaluation Evaluate(int completeNum, bool completeOr,
        IReadOnlyList<AchievementObjective> objectives, Func<uint, int> recordValue)
    {
        objectives ??= [];
        recordValue ??= _ => 0;

        // Achievements without objectives are the parents whose children carry them; nothing can
        // complete them directly.
        if (objectives.Count == 0)
            return new AchievementEvaluation(0, completeNum > 0 ? completeNum : 0, 0, false);

        var allOfThem = completeNum <= 0;
        var required = allOfThem ? objectives.Count : completeNum;

        var total = 0;
        var satisfied = 0;
        // Duplicate objectives exist in the content (the same record listed twice); each row is its
        // own objective, so they are counted separately.
        foreach (var objective in objectives)
        {
            var value = recordValue(objective.RecordId);
            if (value <= 0)
                continue;

            satisfied++;
            total += completeOr || allOfThem ? 1 : value;
        }

        var complete = total >= required;
        return new AchievementEvaluation(Math.Min(total, required), required, satisfied, complete);
    }

    /// <summary>
    /// Whether every prerequisite achievement is already complete. An empty list is no gate.
    /// </summary>
    public static bool PrerequisitesMet(IReadOnlyList<uint> prerequisites, Func<uint, bool> isComplete)
    {
        if (prerequisites == null || prerequisites.Count == 0)
            return true;

        isComplete ??= _ => false;
        foreach (var prerequisiteId in prerequisites)
        {
            if (!isComplete(prerequisiteId))
                return false;
        }

        return true;
    }
}
