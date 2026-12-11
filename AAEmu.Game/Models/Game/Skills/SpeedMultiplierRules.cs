namespace AAEmu.Game.Models.Game.Skills;

/// <summary>
/// Clamped combat-speed arithmetic shared by the live global-cooldown multiplier and skill timing.
/// </summary>
/// <remarks>
/// 3.5 <c>unit_attribute_limits</c> bounds attributes 54, 55, 74 and 119 to -666..2000. Buff 4343 stores
/// -700 (an unclamped 3.33x interval) and buff 5913 stores +4000 (an unclamped 0.2x interval); clipping
/// to the client bound gives 2.99x and 0.33x. The rates are the per-mille deltas on a 1000 baseline that
/// <c>Character.GlobalCooldownMul</c> already divides into an interval.
/// </remarks>
public static class SpeedMultiplierRules
{
    /// <summary>Set to 0 to restore the previous unclamped interval calculation.</summary>
    public const string EnabledEnvVar = "AAEMU_SPEED_RULES";

    public static bool Enabled { get; } = Environment.GetEnvironmentVariable(EnabledEnvVar) != "0";

    /// <summary>Rating meaning "no change": the interval factor is exactly 1.0.</summary>
    public const int Baseline = 1000;

    /// <summary>Limits carried by the 3.5 <c>unit_attribute_limits</c> rows for the speed attributes.</summary>
    public const long MinRating = -666;
    public const long MaxRating = 2000;

    public static long ClampRating(long rating) => Math.Clamp(rating, MinRating, MaxRating);

    /// <summary>
    /// The interval factor truncated to whole percent points, matching the arithmetic the live
    /// <c>GlobalCooldownMul</c> getter uses for its legacy callers.
    /// </summary>
    public static double DelayFactor(long rating) => (int)(100000f / (ClampRating(rating) + 1000f)) / 100f;

    /// <summary>
    /// The continuous interval factor for a general speed rating. Buff 4899's +177 gives 1000/1177
    /// (the client displays 85%), rather than the truncated 0.85.
    /// </summary>
    public static double AttackSpeedDelayFactor(long rating) => 1000d / (ClampRating(rating) + Baseline);
}
