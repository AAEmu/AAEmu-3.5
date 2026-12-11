namespace AAEmu.Game.Models.Game.Skills;

/// <summary>
/// Resolution of the shared GCD from the authored skill fields. Stage 1 ports only the custom/default
/// priority and the caster's server default; no client-only <c>weapon_gcd_id</c> column is read in 3.5.
/// </summary>
public static class SkillGcdRules
{
    /// <summary>NPC fallback when <c>default_gcd</c> is set and no other length is authored.</summary>
    public const int NpcDefaultGcd = 1500;

    /// <summary>Player fallback when <c>default_gcd</c> is set and no other length is authored.</summary>
    public const int PlayerDefaultGcd = 1000;

    /// <summary>Set to 0 to restore the old unconditional <c>default_gcd</c> overwrite.</summary>
    public const string EnabledEnvVar = "AAEMU_GCD_RULES";

    public static bool Enabled { get; } = Environment.GetEnvironmentVariable(EnabledEnvVar) != "0";

    /// <summary>
    /// A positive <c>custom_gcd</c> wins over <c>default_gcd</c> (3.5 skills 13282, 18131, 10501).
    /// When an equipped weapon speed is supplied it scales the authored length; otherwise the caster's
    /// server default is used. The live 3.5 caller passes 0 for the weapon speed because the column is
    /// absent from the compact database.
    /// </summary>
    public static int ResolveSharedGcd(int customGcd, bool defaultGcd, int weaponGcdSpeed, bool isNpc)
    {
        if (customGcd > 0)
        {
            if (weaponGcdSpeed <= 0)
                return customGcd;

            return (int)Math.Round(
                customGcd * (double)weaponGcdSpeed / PlayerDefaultGcd,
                MidpointRounding.AwayFromZero);
        }
        if (defaultGcd)
        {
            if (weaponGcdSpeed > 0)
                return weaponGcdSpeed;

            return isNpc ? NpcDefaultGcd : PlayerDefaultGcd;
        }
        if (weaponGcdSpeed > 0)
            return weaponGcdSpeed;

        return isNpc ? NpcDefaultGcd : PlayerDefaultGcd;
    }
}
