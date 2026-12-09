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

    public static bool IsValidPropertyRate(int rate) => rate is >= 0 and <= MaxPropertyTaxRate;

    public static bool CanChangePropertyRate(long lastChangedAt, long now) =>
        lastChangedAt <= 0 || now - lastChangedAt >= PropertyTaxRateChangeCooldownSeconds;
}

/// <summary>Outcome of a property-tax rate change request.</summary>
public enum DominionTaxChangeResult
{
    Success,
    NotOwner,
    InvalidRate,
    ChangeLater
}
