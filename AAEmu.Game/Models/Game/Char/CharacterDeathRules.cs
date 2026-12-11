namespace AAEmu.Game.Models.Game.Char;

/// <summary>
/// Pure death-penalty arithmetic: durability loss from <c>item_configs.death_durability_loss_ratio</c>
/// (2 in 3.5), revival vitals (buff 239 restores 10/10 percent) and the experience lost on death.
/// The live durability math and resurrection packets are deliberately left untouched pending a 3.5 capture.
/// </summary>
public static class CharacterDeathRules
{
    /// <summary>
    /// Loss is truncated to whole points, then adjusted by percent points; a negative modifier increases
    /// the loss. Death with an empty or already broken slot loses nothing.
    /// </summary>
    public static int DurabilityLoss(int current, int max, int deathRatio, int mul)
    {
        if (current <= 0 || max <= 0 || deathRatio <= 0)
            return 0;

        var factor = 100 - mul;
        if (factor <= 0)
            return 0;

        var loss = (int)((long)max * deathRatio * factor / 10000);
        return Math.Min(current, loss);
    }

    /// <summary>The given share of each maximum, rounded up, with at least 1 HP.</summary>
    public static (int Hp, int Mp) RevivalVitals(int maxHp, int maxMp, uint hpPercent, uint mpPercent) =>
        (Math.Max(1, (int)Math.Ceiling(maxHp * (hpPercent / 100.0))),
            Math.Max(0, (int)Math.Ceiling(maxMp * (mpPercent / 100.0))));

    /// <summary>Experience lost on death cannot reach below the floor of the current level.</summary>
    public static int ClampLostExp(int experience, int levelFloor, int lost)
    {
        if (lost <= 0)
            return 0;

        var intoLevel = Math.Max(0, experience - Math.Max(0, levelFloor));
        return Math.Min(intoLevel, lost);
    }
}
