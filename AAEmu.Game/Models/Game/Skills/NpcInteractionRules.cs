namespace AAEmu.Game.Models.Game.Skills;

/// <summary>Builds the skill list of an NPC interaction window.</summary>
public static class NpcInteractionRules
{
    /// <summary>
    /// A special menu skill (banker, auctioneer, ...) wins; otherwise the authored interaction
    /// set is sent, and a zero placeholder when the NPC has neither (the client accepts it).
    /// </summary>
    public static uint[] BuildSkillList(uint menuSkill, IReadOnlyList<uint> authoredSkills)
    {
        if (menuSkill != 0)
            return [menuSkill];
        if (authoredSkills is { Count: > 0 })
            return authoredSkills.ToArray();
        return [0];
    }
}
