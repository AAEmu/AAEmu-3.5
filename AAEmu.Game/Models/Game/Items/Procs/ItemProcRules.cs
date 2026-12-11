#nullable enable

using AAEmu.Game.Models.Game.Skills;
using AAEmu.Game.Models.Game.Skills.Static;

namespace AAEmu.Game.Models.Game.Items.Procs;

/// <summary>Which unit an item proc casts its skill at.</summary>
public enum ItemProcTargetSide
{
    /// <summary>The unit wearing the item.</summary>
    Owner,
    /// <summary>The unit on the other side of the event: the victim of the owner's hit, the attacker that hit the
    /// owner, the unit the owner healed, or the target of the skill the owner fired.</summary>
    Other,
    /// <summary>A target type no <c>item_procs</c> row ships (a position, an item, a doodad): the proc does not fire.</summary>
    Unsupported
}

/// <summary>
/// Pure decisions behind <c>item_procs</c> (250 rows in the 3.5 <c>compact.sqlite3</c>, over 14 of the 20
/// <c>enum_proc_chance_type</c> values). The table's twelve columns are id, chance_kind_id, chance_param,
/// chance_rate, cooldown_sec, description, finisher, item_level_based_chance_bonus, or_unit_reqs, skill_id,
/// trigger_skill_id and trigger_tag_id. Rows 46 (finisher), 109/110 (trigger skills 11943/11934) and 118
/// (skill 31317 with a 60 s cooldown against cooldown_sec 0) are the fixtures used by the tests.
/// </summary>
public static class ItemProcRules
{
    /// <summary>
    /// Whether a hit that killed its victim is required. Row 46 is the only finisher in 3.5 and its text reads
    /// "적을 죽일 때 마다" (each time you kill an enemy); every other row fires on a non-killing hit as well.
    /// </summary>
    public static bool FinisherAllows(bool finisher, bool victimDied) => !finisher || victimDied;

    /// <summary>
    /// Whether the skill behind the event is the one the row asks for. Nine rows set <c>trigger_skill_id</c>, all
    /// of kind 19 (rows 109/110 answer 11943 불협 화음 and 11934 매혹의 노래); no 3.5 row sets
    /// <c>trigger_tag_id</c>. A row that sets neither answers any skill; one that sets both would ask for both.
    /// </summary>
    public static bool TriggerMatches(uint triggerSkillId, uint triggerTagId, uint firedSkillId, bool firedSkillHasTriggerTag)
    {
        if (triggerSkillId != 0 && firedSkillId != triggerSkillId)
            return false;
        if (triggerTagId != 0 && !firedSkillHasTriggerTag)
            return false;
        return true;
    }

    /// <summary>
    /// Whether the proc is still inside its <c>cooldown_sec</c> window (0-180 s in 3.5). The window starts at the
    /// last successful fire; a row that never fired is ready.
    /// </summary>
    public static bool CooldownBlocks(DateTime lastProc, uint cooldownSec, DateTime now) =>
        cooldownSec > 0 && now < lastProc.AddSeconds(cooldownSec);

    /// <summary>
    /// Whether the proc skill's own cooldown still refuses the proc. The proc casts with <c>bypassGcd: true</c>:
    /// in <c>Skill.Use</c> that flag skips the block holding <c>CheckSkillCooldown</c>, while
    /// <c>RecordCooldown</c> still arms the skill's own cooldown. Nine 3.5 rows cast a skill with a 60-180 s
    /// <c>cooldown_time</c> against a <c>cooldown_sec</c> of 0 or 1 (row 118 / skill 31317 is one), so without
    /// this gate they answer every roll. This is a separate gate from <see cref="CooldownBlocks"/>: both hold.
    /// </summary>
    public static bool SkillCooldownBlocks(bool skillCooldownActive) => skillCooldownActive;

    /// <summary>
    /// <c>chance_rate</c> is a plain percentage (0-100 across the table), rolled against a draw from 0..99: rate 0
    /// never passes, rate 100 always does, and a 15 % proc passes exactly 15 draws in 100.
    /// </summary>
    public static bool RollPasses(uint chanceRate, int roll) => roll < chanceRate;

    /// <summary>
    /// Which unit the proc skill is cast at, from the proc skill's own <c>skills.target_type_id</c>. Of the 244
    /// rows whose skill resolves, 190 are self (0), 2 friendly (1), 41 hostile (4) and 11 any_unit (5); six rows
    /// reference a missing skill. Self is the wearer, the other three are the unit on the other side of the event.
    /// Target types no row ships are unsupported.
    /// </summary>
    public static ItemProcTargetSide TargetSide(SkillTargetType procSkillTargetType) => procSkillTargetType switch
    {
        SkillTargetType.Self => ItemProcTargetSide.Owner,
        SkillTargetType.Friendly or SkillTargetType.Hostile or SkillTargetType.AnyUnit or
            SkillTargetType.Others or SkillTargetType.FriendlyOthers => ItemProcTargetSide.Other,
        _ => ItemProcTargetSide.Unsupported
    };

    /// <summary>
    /// Whether the <c>unit_reqs</c> check reads the wearer instead of the other side of the event. The take-damage
    /// kinds (9-16) are raised on the unit that was hit, so the requirement band reads that unit, which is the
    /// wearer when the proc rolled on a hit taken. Hit and heal kinds read the other side.
    /// </summary>
    public static bool RequirementTargetIsOwner(ProcChanceKind chanceKind) =>
        chanceKind is >= ProcChanceKind.TakeDamageAny and <= ProcChanceKind.TakeDamageSiege;

    /// <summary>
    /// The cooldown starts only when the proc skill was really cast. A failed chance roll, a missing target, a
    /// requirement that did not hold or a cast the skill itself refused leaves the proc ready for the next event.
    /// </summary>
    public static bool StartsCooldown(SkillResult result) => result == SkillResult.Success;

    /// <summary>
    /// A skill that an item proc cast does not raise procs of its own, on either side. Without this a 100 %
    /// <c>hit_any</c> proc with <c>cooldown_sec</c> 0 (rows exist at both values) would hit, proc, hit, proc
    /// without end.
    /// </summary>
    public static bool SourceMayProc(bool sourceIsItemProc) => !sourceIsItemProc;
}
