namespace AAEmu.Game.Models.Game.World.Zones;

/// <summary>
/// Initial state rules of a zone conflict at server start.
/// </summary>
public static class ZoneConflictRules
{
    /// <summary>
    /// Whether the zone starts in <see cref="ZoneConflictType.Conflict"/> instead of the
    /// timerless <see cref="ZoneConflictType.Tension"/>.
    /// </summary>
    /// <remarks>
    /// A zone with a kill counter climbs Tension → Danger → Dispute → Unrest → Crisis →
    /// Conflict from player kills, so it starts at Tension. A closed zone has no cycle. A zone
    /// without a kill counter could never leave Tension (kills are ignored, Tension has no timer
    /// and Peace returns to Conflict), so it starts in Conflict with its authored timer.
    /// </remarks>
    public static bool StartsInConflict(bool closed, IReadOnlyList<int> numKills) =>
        !closed && (numKills == null || numKills.All(killCount => killCount == 0));
}
