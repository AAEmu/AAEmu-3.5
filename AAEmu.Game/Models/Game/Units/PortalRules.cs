namespace AAEmu.Game.Models.Game.Units;

/// <summary>Portal reuse rules.</summary>
public static class PortalRules
{
    /// <summary>Native reuse delay after a portal use (10 s).</summary>
    public static readonly TimeSpan ReuseCooldown = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Whether a character may use a portal now: not while a position-setting teleport is
    /// pending and not during the reuse cooldown.
    /// </summary>
    public static bool CanUse(bool disabledSetPosition, DateTime now, DateTime availableAt) =>
        !disabledSetPosition && now >= availableAt;
}
