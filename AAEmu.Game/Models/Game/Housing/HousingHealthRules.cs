namespace AAEmu.Game.Models.Game.Housing;

/// <summary>Rules for restoring persistent building health.</summary>
public static class HousingHealthRules
{
    /// <summary>
    /// A saved HP of zero or below means "no health row yet" (or a destroyed building that was
    /// not cleaned up), so the house starts at full HP; otherwise clamp into 1..max.
    /// </summary>
    public static int RestoreHp(int savedHp, int maxHp)
    {
        var max = Math.Max(1, maxHp);
        return savedHp <= 0 ? max : Math.Clamp(savedHp, 1, max);
    }
}
