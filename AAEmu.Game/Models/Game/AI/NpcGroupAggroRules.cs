using AAEmu.Game.GameData;
using AAEmu.Game.Models.Game.NPChar;

namespace AAEmu.Game.Models.Game.AI;

/// <summary>
///Group aggro sharing for one spawned NPC group.
/// </summary>
/// <remarks>
/// <c>npc_groups.aggro_rule_id</c> 1 (<c>aggro_link</c>) and 2 (<c>aggro_share</c>) make the
/// members of one spawned group answer each other's calls like a family, subject to the normal
/// <c>accept_aggro_link</c> / <c>aggro_link_help_dist</c> checks of each member.
/// </remarks>
public static class NpcGroupAggroRules
{
    public const int Link = 1;
    public const int Share = 2;

    /// <summary>Whether both NPCs are live members of the same spawned group with a sharing rule.</summary>
    public static bool SameSpawnedPack(Npc a, Npc b)
    {
        if (a == null || b == null || a.GroupSpawnToken <= 0 || a.GroupSpawnToken != b.GroupSpawnToken)
            return false;

        var rule = GetAggroRule(a);
        return rule is Link or Share;
    }

    private static int GetAggroRule(Npc npc)
    {
        var lines = npc.Spawner?.Template?.Npcs;
        if (lines == null)
            return 0;

        foreach (var line in lines)
        {
            if (!string.Equals(line.MemberType, "NpcGroup", StringComparison.OrdinalIgnoreCase))
                continue;

            return NpcGroupGameData.Instance.GetNpcGroup((int)line.MemberId)?.AggroRuleId ?? 0;
        }

        return 0;
    }
}
