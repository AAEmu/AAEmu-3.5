using AAEmu.Game.Physics.Static;

namespace AAEmu.Game.Models.Game.AI;

/// <summary>
/// Height rules for flying/swimming NPCs (<c>movement_id == 2</c>): they keep the altitude they were given
/// (spawn altitude or path waypoint), but never go below the ground under the point.
/// </summary>
public static class FlyingHeightRules
{
    public static float Resolve(float requestedZ, float spawnerZ, float? groundZ, float ownZ)
    {
        var desired = NpcGroundResolver.IsUsableHeight(requestedZ) ? requestedZ : spawnerZ;
        if (!NpcGroundResolver.IsUsableHeight(desired))
            desired = ownZ;
        if (groundZ is { } ground && NpcGroundResolver.IsUsableHeight(ground))
            return MathF.Max(desired, ground);
        return desired;
    }
}
