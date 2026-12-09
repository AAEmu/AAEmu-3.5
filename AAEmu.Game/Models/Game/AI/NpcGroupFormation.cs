using System.Numerics;
using AAEmu.Game.Models.Game.AI.v2.Framework;
using AAEmu.Game.Models.Game.NPChar;
using AAEmu.Game.Models.Game.NpcGroup;

namespace AAEmu.Game.Models.Game.AI;

/// <summary>
/// Runtime formation following of a spawned NPC group: the move leader walks, and every other
/// member walks to the leader position plus its authored <c>formation_offset_*</c>, stopping
/// within <c>formation_tension</c>.
/// </summary>
/// <remarks>
/// The offsets are world-axis deltas (the reference server does not rotate them by the leader's
/// yaw). A member farther than <see cref="MaxFollowDistance"/> from its leader is considered out
/// of the encounter and falls back to its own idle behavior.
/// </remarks>
public static class NpcGroupFormation
{
    public const float MaxFollowDistance = 60f;

    private const float SettleMargin = 0.5f;
    private const float DefaultTension = 1f;
    private const float LeaderMovingStepMetres = 0.02f;

    public static float Tension(NpcGroupMember member) =>
        member?.FormationTension > 0f ? member.FormationTension : DefaultTension;

    public static float Tolerance(NpcGroupMember member, bool leaderMoving) =>
        Tension(member) + (leaderMoving ? 0f : SettleMargin);

    public static Vector3 FormationPoint(Vector3 leaderPosition, NpcGroupMember member) =>
        leaderPosition + new Vector3(member.FormationOffsetX, member.FormationOffsetY, member.FormationOffsetZ);

    /// <summary>
    /// The formation point of this member, when it is a live follower of a live move leader
    /// within the encounter radius.
    /// </summary>
    public static bool TryGetFormationPoint(Npc npc, out Vector3 point)
    {
        point = default;
        if (npc?.Spawner == null || npc.GroupSpawnToken <= 0)
            return false;

        var member = npc.Spawner.GetGroupMember(npc.TemplateId);
        if (member == null || member.IsMoveLeader)
            return false;

        var leader = npc.Spawner.GetGroupMoveLeader(npc.GroupSpawnToken);
        if (leader == null || leader.IsDead)
            return false;

        var leaderPosition = leader.Transform.World.Position;
        if (Vector3.Distance(npc.Transform.World.Position, leaderPosition) > MaxFollowDistance)
            return false;

        point = FormationPoint(leaderPosition, member);
        return true;
    }

    /// <summary>
    /// One idle/roaming tick of a group follower. Returns true when the caller must not run its
    /// own roaming or hold-position movement.
    /// </summary>
    public static bool TryTick(NpcAi ai, TimeSpan delta)
    {
        var npc = ai?.Owner;
        if (npc?.Spawner == null || !TryGetFormationPoint(npc, out var point))
            return false;

        var member = npc.Spawner.GetGroupMember(npc.TemplateId);
        var leader = npc.Spawner.GetGroupMoveLeader(npc.GroupSpawnToken);
        var leaderMoving = leader?.LastWalkerStepMeters >= LeaderMovingStepMetres;
        var tolerance = Tolerance(member, leaderMoving);

        if (Vector3.Distance(npc.Transform.World.Position, point) <= tolerance)
        {
            if (npc.GroupFormationMoving)
            {
                npc.StopMovement();
                npc.GroupFormationMoving = false;
            }
            return true;
        }

        var speed = ai.GetRealMovementSpeed(npc.BaseMoveSpeed) * delta.Milliseconds / 1000.0;
        npc.MoveTowards(point, (float)speed, ai.GetRealMovementFlags(speed));
        npc.GroupFormationMoving = true;
        return true;
    }
}
