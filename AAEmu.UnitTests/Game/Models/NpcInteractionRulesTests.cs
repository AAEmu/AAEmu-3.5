using AAEmu.Game.Models.Game.Skills;

namespace AAEmu.UnitTests.Game.Models;

public class NpcInteractionRulesTests
{
    [Test]
    public async Task MenuSkill_Wins()
    {
        await Assert.That(NpcInteractionRules.BuildSkillList(12081, [21498, 21520]))
            .IsEquivalentTo(new uint[] { 12081 });
    }

    [Test]
    public async Task AuthoredSet_IsSentWhenThereIsNoMenuSkill()
    {
        await Assert.That(NpcInteractionRules.BuildSkillList(0, [21498, 21520]))
            .IsEquivalentTo(new uint[] { 21498, 21520 });
    }

    [Test]
    public async Task NoSet_SendsTheZeroPlaceholder()
    {
        await Assert.That(NpcInteractionRules.BuildSkillList(0, [])).IsEquivalentTo(new uint[] { 0 });
        await Assert.That(NpcInteractionRules.BuildSkillList(0, null)).IsEquivalentTo(new uint[] { 0 });
    }
}
