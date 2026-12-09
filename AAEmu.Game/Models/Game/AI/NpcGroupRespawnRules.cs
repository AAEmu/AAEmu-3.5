namespace AAEmu.Game.Models.Game.AI;

/// <summary>Partial respawn rule of a spawned NPC group.</summary>
public static class NpcGroupRespawnRules
{
    /// <summary>
    /// A missing member respawns on its own only for an <c>enable_respawn</c> group whose pack
    /// still has a living member; otherwise the whole placement respawns as one slot.
    /// </summary>
    public static bool ShouldRespawnMember(bool enableRespawn, bool groupSpawner, bool hasLivingMember) =>
        enableRespawn && groupSpawner && hasLivingMember;
}
