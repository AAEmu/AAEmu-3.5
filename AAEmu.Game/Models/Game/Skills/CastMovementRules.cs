namespace AAEmu.Game.Models.Game.Skills;

/// <summary>Whether movement interrupts an active cast.</summary>
public static class CastMovementRules
{
    /// <summary>
    /// A cancelable cast stops when the unit moves; <c>stop_casting_by_turn</c> also stops it
    /// on a turn. Non-cancelable casts continue through movement.
    /// </summary>
    public static bool ShouldCancel(bool castingCancelable, bool stopCastingByTurn, bool moved, bool turned) =>
        castingCancelable && (moved || (stopCastingByTurn && turned));
}
