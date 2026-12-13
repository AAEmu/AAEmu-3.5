namespace AAEmu.Game.Models.Game.Skills;

/// <summary>
/// 3.5 <c>passive_buffs.level</c> gate: a passive cannot be learned below its authored level.
/// The shipped compact has 21 rows with level above 1.
/// </summary>
public static class PassiveBuffLevelRules
{
    public static bool CanLearn(int ownerLevel, int templateLevel) => templateLevel <= ownerLevel;
}
