namespace AAEmu.Game.Models.Game.World.Zones;

/// <summary>
/// Dominion property-tax rules: the authored rate range and the one-hour change cooldown.
/// </summary>
/// <remarks>
/// The reference server accepts 0..=50 for the property rate and rejects another change within
/// 3600 s; the national rate is a separate 0..=1000 value with a 86400 s cooldown.
/// </remarks>
public static class DominionTaxRules
{
    public const int MaxPropertyTaxRate = 50;
    public const int PropertyTaxRateChangeCooldownSeconds = 60 * 60;
    public const int MaxNationalTaxRate = 1000;
    public const int NationalTaxRateChangeCooldownSeconds = 24 * 60 * 60;

    public static bool IsValidPropertyRate(int rate) => rate is >= 0 and <= MaxPropertyTaxRate;

    /// <summary>GM changes must stay inside the same range the tax assessment accepts.</summary>
    public static int ClampPropertyRate(int rate) => Math.Clamp(rate, 0, MaxPropertyTaxRate);

    public static bool IsValidNationalRate(int rate) => rate is >= 0 and <= MaxNationalTaxRate;

    public static bool CanChangePropertyRate(long lastChangedAt, long now) =>
        lastChangedAt <= 0 || now - lastChangedAt >= PropertyTaxRateChangeCooldownSeconds;

    public static bool CanChangeNationalRate(long lastChangedAt, long now) =>
        lastChangedAt <= 0 || now - lastChangedAt >= NationalTaxRateChangeCooldownSeconds;

    /// <summary>
    /// A property surcharge only applies to ordinary heavy-tax buildings. Forts and guard
    /// towers carry a guard-tower setting and are excluded, matching the reference quote.
    /// </summary>
    public static bool IsTaxableProperty(bool heavyTax, uint guardTowerSettingId) =>
        heavyTax && guardTowerSettingId == 0;

    /// <summary>
    /// Revenue of one weekly property payment: the authored percentage of the weekly tax
    /// after the multiple-property heavy-tax scaling. Integer copper, never rounded up.
    /// </summary>
    public static int GetPropertyRevenue(int oneWeekTaxCount, int taxRate)
    {
        if (oneWeekTaxCount <= 0 || !IsValidPropertyRate(taxRate))
            return 0;

        return (int)((long)oneWeekTaxCount * taxRate / 100);
    }
}

/// <summary>Outcome of a property-tax rate change request.</summary>
public enum DominionTaxChangeResult
{
    Success,
    NotOwner,
    InvalidRate,
    ChangeLater
}
