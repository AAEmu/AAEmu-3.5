using AAEmu.Game.Core.Managers;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.Faction;
using AAEmu.Game.Models.Game.Units;

namespace AAEmu.Game.Models.Game.Skills.Utils;

public static class SkillTargetingUtil
{
    // Kill switch: AAEMU_TARGETING_RULES=0 restores the old "everyone is in party" behavior.
    private static readonly bool UseRelationRules = Environment.GetEnvironmentVariable("AAEMU_TARGETING_RULES") != "0";

    internal static bool IsTargetRestricted(BaseUnit targeter, BaseUnit target) =>
        target != null && !ReferenceEquals(targeter, target) &&
        target.Buffs is Units.Buffs collection && collection.RestrictsTargetSelection(targeter);

    internal static bool HasBuffTag(BaseUnit holder, uint tagId, BaseUnit caster, bool fromCaster)
    {
        var ids = SkillManager.Instance.GetBuffsByTagId(tagId);
        return fromCaster ? holder.Buffs.CheckBuffs(ids, caster) : holder.Buffs.CheckBuffs(ids);
    }

    public static IEnumerable<T> FilterWithRelation<T>(SkillTargetRelation relation, T caster, IEnumerable<T> units) where T : BaseUnit
    {
        switch (relation)
        {
            case SkillTargetRelation.Any:
                return units;
            case SkillTargetRelation.Friendly:
                return units.Where(o => caster.GetRelationStateTo(o) == RelationState.Friendly && !caster.CanAttack(o));
            case SkillTargetRelation.Hostile:
                return units.Where(caster.CanAttack);
            case SkillTargetRelation.Party:
                if (!UseRelationRules)
                    return units;
                return FilterParty(caster, units);
            case SkillTargetRelation.Raid:
                if (!UseRelationRules)
                {
                    var legacyTeam = TeamManager.Instance.GetTeamByObjId(caster.ObjId);
                    var legacyMate = caster.ParentWorld.MateManager.GetActiveMates(caster.Id).FirstOrDefault();
                    units = legacyTeam == null
                        ? units.Where(o => o.ObjId == legacyMate?.ObjId)
                        : units.Where(o => legacyTeam.IsObjMember(o.ObjId));
                    return units.Append(caster);
                }
                return FilterRaid(caster, units);
            case SkillTargetRelation.Others:
                return units.Where(o => caster.GetRelationStateTo(o) == RelationState.Neutral);
            case SkillTargetRelation.Family:
                return FilterFamily(caster, units);
            default:
                return units;
        }
    }

    public static bool IsRelationValid(SkillTargetRelation relation, BaseUnit caster, BaseUnit target)
    {
        switch (relation)
        {
            case SkillTargetRelation.Any:
                return true;
            case SkillTargetRelation.Friendly:
                return caster?.GetRelationStateTo(target) == RelationState.Friendly && !caster.CanAttack(target);
            case SkillTargetRelation.Hostile:
                return caster.CanAttack(target);
            case SkillTargetRelation.Party:
                if (!UseRelationRules)
                    return true;
                if (target == null || ReferenceEquals(caster, target))
                    return true;
                var party = TeamManager.Instance.GetTeamByObjId(caster.ObjId);
                return SkillTargetRelationRules.PartyIncludes(caster.ObjId, target.ObjId, (party is null ? null : new Func<uint, bool>(party.IsObjMember)));
            case SkillTargetRelation.Raid:
                if (target == null || ReferenceEquals(caster, target))
                    return true;
                if (!UseRelationRules)
                {
                    var legacyTeam = TeamManager.Instance.GetTeamByObjId(caster.ObjId);
                    return legacyTeam?.IsObjMember(target.ObjId) ?? false;
                }
                var team = TeamManager.Instance.GetTeamByObjId(caster.ObjId);
                var mateIds = caster.ParentWorld?.MateManager.GetActiveMates(caster.Id)
                    .Select(mate => mate.ObjId).ToHashSet() ?? new HashSet<uint>();
                return SkillTargetRelationRules.RaidIncludes(caster.ObjId, target.ObjId, (team is null ? null : new Func<uint, bool>(team.IsObjMember)), mateIds);
            case SkillTargetRelation.Others:
                // return caster.GetRelationStateTo(target) == RelationState.Neutral;
                return caster?.ObjId != target.ObjId;
            case SkillTargetRelation.Family:
                return IsSameFamily(caster, target);
            default:
                return true;
        }
    }

    private static IEnumerable<T> FilterParty<T>(BaseUnit caster, IEnumerable<T> units) where T : BaseUnit
    {
        var team = TeamManager.Instance.GetTeamByObjId(caster.ObjId);
        return units.Where(unit => SkillTargetRelationRules.PartyIncludes(
            caster.ObjId, unit.ObjId, (team is null ? null : new Func<uint, bool>(team.IsObjMember))));
    }

    private static IEnumerable<T> FilterRaid<T>(BaseUnit caster, IEnumerable<T> units) where T : BaseUnit
    {
        var team = TeamManager.Instance.GetTeamByObjId(caster.ObjId);
        var mateIds = caster.ParentWorld?.MateManager.GetActiveMates(caster.Id)
            .Select(mate => mate.ObjId).ToHashSet() ?? new HashSet<uint>();
        return units
            .Where(unit => SkillTargetRelationRules.RaidIncludes(caster.ObjId, unit.ObjId, (team is null ? null : new Func<uint, bool>(team.IsObjMember)), mateIds))
            .Append((T)caster);
    }

    private static IEnumerable<T> FilterFamily<T>(BaseUnit caster, IEnumerable<T> units) where T : BaseUnit
    {
        foreach (var unit in units)
            if (IsSameFamily(caster, unit))
                yield return unit;
    }

    private static bool IsSameFamily(BaseUnit caster, BaseUnit target) =>
        caster is Character { Family: > 0 } source && target is Character other && source.Family == other.Family;
}
