#nullable enable

namespace AAEmu.Game.Models.Game.Skills.Utils;

/// <summary>
/// Чистые правила групповой/рейдовой фильтрации целей. Группа без команды означает только
/// самого кастера; рейд дополнительно включает всех активных питомцев владельца.
/// </summary>
public static class SkillTargetRelationRules
{
    public static bool PartyIncludes(uint casterObjId, uint targetObjId, Func<uint, bool>? isMember) =>
        casterObjId == targetObjId || isMember?.Invoke(targetObjId) == true;

    public static bool RaidIncludes(uint casterObjId, uint targetObjId, Func<uint, bool>? isMember,
        IReadOnlySet<uint> mateObjIds) =>
        casterObjId == targetObjId || isMember?.Invoke(targetObjId) == true || mateObjIds.Contains(targetObjId);
}
