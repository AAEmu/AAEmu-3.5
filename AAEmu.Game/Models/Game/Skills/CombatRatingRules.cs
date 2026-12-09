namespace AAEmu.Game.Models.Game.Skills;

/// <summary>
/// Shared combat-rating conversions: Bull's Eye against the target's facets (formula 24),
/// Flexibility against the defender's facets (formula 25) and the critical-damage flexibility
/// bonus (formula 26).
/// </summary>
/// <remarks>
/// The formula argument receives the rating and returns the raw authored value. A missing
/// formula keeps the native fallback: <c>rating / 1000 * 3</c> for the two reductions and
/// <c>rating / 100</c> for the bonus.
/// </remarks>
public static class CombatRatingRules
{
    public static float BullsEyeReduction(int bullsEye, int targetFacets, Func<double, double> formula)
    {
        if (bullsEye <= 0)
            return 0f;

        if (formula != null)
        {
            if (targetFacets <= 0)
                return 0f;

            var raw = formula(bullsEye);
            return double.IsFinite(raw)
                ? (float)Math.Clamp(raw / targetFacets * 100.0, 0.0, 100.0)
                : 0f;
        }

        return bullsEye / 1000f * 3f;
    }

    public static float FlexibilityReduction(int flexibility, int targetFacets, Func<double, double> formula)
    {
        if (flexibility <= 0)
            return 0f;

        if (formula != null)
        {
            if (targetFacets <= 0)
                return 0f;

            var raw = formula(flexibility);
            return double.IsFinite(raw)
                ? (float)Math.Clamp(raw / targetFacets * 100.0, 0.0, 100.0)
                : 0f;
        }

        return flexibility / 1000f * 3f;
    }

    public static float FlexibilityBonus(int flexibility, Func<double, double> formula)
    {
        if (flexibility <= 0)
            return 0f;

        if (formula != null)
        {
            var raw = formula(flexibility);
            return double.IsFinite(raw) ? (float)Math.Max(raw / 10.0, 0.0) : 0f;
        }

        return flexibility / 100f;
    }
}
