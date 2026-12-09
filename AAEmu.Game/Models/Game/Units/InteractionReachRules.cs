namespace AAEmu.Game.Models.Game.Units;

/// <summary>Reach check for right-click interactions.</summary>
public static class InteractionReachRules
{
    /// <summary>Base reach in metres (native <c>NPC_INTERACTION_REACH_METERS</c>).</summary>
    public const float BaseReach = 3f;

    /// <summary>Reach measured from the target's shape: 3 m plus its model radius.</summary>
    public static float Reach(float actorRadius) => BaseReach + Math.Max(0f, actorRadius);

    /// <summary>Whether a target at <paramref name="distance"/> metres may be interacted with.</summary>
    public static bool InReach(float distance, float actorRadius) => distance <= Reach(actorRadius);
}
