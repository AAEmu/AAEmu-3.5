#nullable enable

using AAEmu.Game.Models.Game.Skills.Utils;

namespace AAEmu.UnitTests.Game.Models.Game.Skills;

public class SkillTargetRelationRulesTests
{
    [Test]
    public async Task PartyWithoutTeamIsOnlyTheCaster()
    {
        await Assert.That(SkillTargetRelationRules.PartyIncludes(7, 7, null)).IsTrue();
        await Assert.That(SkillTargetRelationRules.PartyIncludes(7, 8, null)).IsFalse();
    }

    [Test]
    public async Task PartyWithTeamUsesTeamMembership()
    {
        Func<uint, bool> member = id => id is 8 or 9;

        await Assert.That(SkillTargetRelationRules.PartyIncludes(7, 8, member)).IsTrue();
        await Assert.That(SkillTargetRelationRules.PartyIncludes(7, 10, member)).IsFalse();
    }

    [Test]
    public async Task RaidIncludesAllActiveMatesNotJustTheFirst()
    {
        Func<uint, bool> member = id => id == 8;
        HashSet<uint> mates = [20, 21, 22];

        await Assert.That(SkillTargetRelationRules.RaidIncludes(7, 20, member, mates)).IsTrue();
        await Assert.That(SkillTargetRelationRules.RaidIncludes(7, 22, member, mates)).IsTrue();
        await Assert.That(SkillTargetRelationRules.RaidIncludes(7, 8, member, mates)).IsTrue();
        await Assert.That(SkillTargetRelationRules.RaidIncludes(7, 23, member, mates)).IsFalse();
    }
}
