#nullable enable

using AAEmu.Game.Models.Game.Items.Procs;
using AAEmu.Game.Models.Game.Skills;
using AAEmu.Game.Models.Game.Skills.Static;

namespace AAEmu.UnitTests.Game.Models.Game.Items.Procs;

/// <summary>
/// Fixtures are 3.5 <c>item_procs</c> rows from <c>AAEmu.Game/Data/compact.sqlite3</c> (250 rows): row 46 is the
/// only finisher (skill 18867), rows 109/110 answer trigger skills 11943/11934, row 118 has cooldown_sec 0 with
/// skill 31317 on 60 s, and row 117 has cooldown_sec 1 with skill 31090 on 180 s.
/// </summary>
public class ItemProcRulesTests
{
    [Test]
    public async Task FinisherAllows_OnlyTheKillRowNeedsTheKill()
    {
        // Row 46, "적을 죽일 때 마다": a finisher, unlike ordinary rows such as 118.
        await Assert.That(ItemProcRules.FinisherAllows(true, true)).IsTrue();
        await Assert.That(ItemProcRules.FinisherAllows(true, false)).IsFalse();
        await Assert.That(ItemProcRules.FinisherAllows(false, false)).IsTrue();
        await Assert.That(ItemProcRules.FinisherAllows(false, true)).IsTrue();
    }

    [Test]
    public async Task TriggerMatches_NoFilterAnswersAnySkill()
    {
        // 241 of the 250 rows set neither trigger column.
        await Assert.That(ItemProcRules.TriggerMatches(0, 0, 0, false)).IsTrue();
        await Assert.That(ItemProcRules.TriggerMatches(0, 0, 11943, false)).IsTrue();
        await Assert.That(ItemProcRules.TriggerMatches(0, 0, 2, false)).IsTrue();
    }

    [Test]
    public async Task TriggerMatches_SkillFilterNeedsThatSkill()
    {
        // Row 109 answers 11943 (불협 화음), row 110 answers 11934 (매혹의 노래), and nothing else.
        await Assert.That(ItemProcRules.TriggerMatches(11943, 0, 11943, false)).IsTrue();
        await Assert.That(ItemProcRules.TriggerMatches(11943, 0, 11934, false)).IsFalse();
        await Assert.That(ItemProcRules.TriggerMatches(11934, 0, 11943, false)).IsFalse();
        await Assert.That(ItemProcRules.TriggerMatches(11943, 0, 0, false)).IsFalse();
    }

    [Test]
    public async Task TriggerMatches_TagAndBothFiltersMustHold()
    {
        // No 3.5 row sets trigger_tag_id; these check the rule's behaviour for a row that did.
        await Assert.That(ItemProcRules.TriggerMatches(0, 378, 11943, true)).IsTrue();
        await Assert.That(ItemProcRules.TriggerMatches(0, 378, 11943, false)).IsFalse();
        await Assert.That(ItemProcRules.TriggerMatches(11943, 378, 11943, true)).IsTrue();
        await Assert.That(ItemProcRules.TriggerMatches(11943, 378, 11943, false)).IsFalse();
        await Assert.That(ItemProcRules.TriggerMatches(11943, 378, 11934, true)).IsFalse();
    }

    [Test]
    public async Task CooldownBlocks_ZeroAndNeverFiredAreReady()
    {
        var now = new DateTime(2026, 12, 12, 12, 0, 0, DateTimeKind.Utc);

        // Row 118 has cooldown_sec 0, so its own window never blocks.
        await Assert.That(ItemProcRules.CooldownBlocks(now, 0, now)).IsFalse();
        await Assert.That(ItemProcRules.CooldownBlocks(now, 0, now.AddSeconds(1))).IsFalse();
        await Assert.That(ItemProcRules.CooldownBlocks(DateTime.MinValue, 180, DateTime.UtcNow)).IsFalse();
    }

    [Test]
    public async Task CooldownBlocks_InsideTheWindowBlocksUntilItEnds()
    {
        var fired = new DateTime(2026, 12, 12, 12, 0, 0, DateTimeKind.Utc);

        // Row 117: 1 s; row 114: 180 s.
        await Assert.That(ItemProcRules.CooldownBlocks(fired, 1, fired)).IsTrue();
        await Assert.That(ItemProcRules.CooldownBlocks(fired, 1, fired.AddMilliseconds(999))).IsTrue();
        await Assert.That(ItemProcRules.CooldownBlocks(fired, 1, fired.AddSeconds(1))).IsFalse();
        await Assert.That(ItemProcRules.CooldownBlocks(fired, 180, fired.AddSeconds(179))).IsTrue();
        await Assert.That(ItemProcRules.CooldownBlocks(fired, 180, fired.AddSeconds(180))).IsFalse();
        await Assert.That(ItemProcRules.CooldownBlocks(fired, 180, fired.AddSeconds(181))).IsFalse();
    }

    [Test]
    public async Task SkillCooldownBlocks_RefusesAProcWhileItsSkillIsCoolingDown()
    {
        // Nine 3.5 rows cast a skill with a 60-180 s cooldown_time against cooldown_sec 0 or 1; bypassGcd skips
        // the skill's cooldown check in Skill.Use while RecordCooldown still arms it.
        await Assert.That(ItemProcRules.SkillCooldownBlocks(true)).IsTrue();
        await Assert.That(ItemProcRules.SkillCooldownBlocks(false)).IsFalse();
    }

    [Test]
    public async Task SkillCooldownBlocks_IsASeparateGateFromTheProcCooldown()
    {
        var fired = new DateTime(2026, 12, 12, 12, 0, 0, DateTimeKind.Utc);

        // Row 118: cooldown_sec 0, skill 31317 on 60 s. The proc window is clear, the skill gate is not.
        await Assert.That(ItemProcRules.CooldownBlocks(fired, 0, fired.AddSeconds(1))).IsFalse();
        await Assert.That(ItemProcRules.SkillCooldownBlocks(true)).IsTrue();
    }

    [Test]
    public async Task RollPasses_RateZeroNeverAndHundredAlwaysPass()
    {
        for (var roll = 0; roll < 100; roll++)
        {
            await Assert.That(ItemProcRules.RollPasses(0, roll)).IsFalse();
            await Assert.That(ItemProcRules.RollPasses(100, roll)).IsTrue();
        }
    }

    [Test]
    public async Task RollPasses_FifteenPercentPassesFifteenDrawsInAHundred()
    {
        var passed = Enumerable.Range(0, 100).Count(roll => ItemProcRules.RollPasses(15, roll));

        await Assert.That(passed).IsEqualTo(15);
    }

    [Test]
    public async Task TargetSide_SelfIsTheOwner()
    {
        // 190 of the 244 proc rows whose skill resolves are self-targeted, including rows 46, 109, 110 and 118.
        await Assert.That(ItemProcRules.TargetSide(SkillTargetType.Self)).IsEqualTo(ItemProcTargetSide.Owner);
    }

    [Test]
    public async Task TargetSide_UnitTargetsAreTheOtherSide()
    {
        // The 54 non-self proc skills in 3.5: 2 friendly, 41 hostile and 11 any_unit.
        await Assert.That(ItemProcRules.TargetSide(SkillTargetType.Friendly)).IsEqualTo(ItemProcTargetSide.Other);
        await Assert.That(ItemProcRules.TargetSide(SkillTargetType.Hostile)).IsEqualTo(ItemProcTargetSide.Other);
        await Assert.That(ItemProcRules.TargetSide(SkillTargetType.AnyUnit)).IsEqualTo(ItemProcTargetSide.Other);
        await Assert.That(ItemProcRules.TargetSide(SkillTargetType.Others)).IsEqualTo(ItemProcTargetSide.Other);
        await Assert.That(ItemProcRules.TargetSide(SkillTargetType.FriendlyOthers)).IsEqualTo(ItemProcTargetSide.Other);
    }

    [Test]
    public async Task TargetSide_PlacementItemAndDoodadTargetsAreUnsupported()
    {
        // No 3.5 proc skill targets any of these (nor a party, raid or pet).
        await Assert.That(ItemProcRules.TargetSide(SkillTargetType.Pos)).IsEqualTo(ItemProcTargetSide.Unsupported);
        await Assert.That(ItemProcRules.TargetSide(SkillTargetType.Line)).IsEqualTo(ItemProcTargetSide.Unsupported);
        await Assert.That(ItemProcRules.TargetSide(SkillTargetType.Doodad)).IsEqualTo(ItemProcTargetSide.Unsupported);
        await Assert.That(ItemProcRules.TargetSide(SkillTargetType.Item)).IsEqualTo(ItemProcTargetSide.Unsupported);
        await Assert.That(ItemProcRules.TargetSide(SkillTargetType.Party)).IsEqualTo(ItemProcTargetSide.Unsupported);
        await Assert.That(ItemProcRules.TargetSide(SkillTargetType.Raid)).IsEqualTo(ItemProcTargetSide.Unsupported);
        await Assert.That(ItemProcRules.TargetSide(SkillTargetType.Pet)).IsEqualTo(ItemProcTargetSide.Unsupported);
    }

    [Test]
    public async Task RequirementTargetIsOwner_OnlyTheTakeDamageKinds()
    {
        // 3.5 has rows on kinds 9, 10, 13 and 14; kinds 17/18 (rows 124/121) read the other side.
        foreach (var kind in Enum.GetValues<ProcChanceKind>())
        {
            var takeDamage = (int)kind is >= 9 and <= 16;

            await Assert.That(ItemProcRules.RequirementTargetIsOwner(kind)).IsEqualTo(takeDamage);
        }
    }

    [Test]
    public async Task StartsCooldown_OnlyASuccessfulCast()
    {
        await Assert.That(ItemProcRules.StartsCooldown(SkillResult.Success)).IsTrue();

        await Assert.That(ItemProcRules.StartsCooldown(SkillResult.NoTarget)).IsFalse();
        await Assert.That(ItemProcRules.StartsCooldown(SkillResult.InvalidTarget)).IsFalse();
        await Assert.That(ItemProcRules.StartsCooldown(SkillResult.CooldownTime)).IsFalse();
        await Assert.That(ItemProcRules.StartsCooldown(SkillResult.LackMana)).IsFalse();
        await Assert.That(ItemProcRules.StartsCooldown(SkillResult.TooFarRange)).IsFalse();
    }

    [Test]
    public async Task SourceMayProc_ProcSkillsDoNotChain()
    {
        await Assert.That(ItemProcRules.SourceMayProc(false)).IsTrue();
        await Assert.That(ItemProcRules.SourceMayProc(true)).IsFalse();
    }
}
