using AAEmu.Game.Models.Game.NPChar;

namespace AAEmu.Game.Models.Game.AI;

/// <summary>Who may answer an NPC help call (<c>aggro_link_*</c>).</summary>
public static class NpcHelpRules
{
    /// <summary>
    /// Whether the NPC can answer a help call at all: it must accept links, must not ignore an
    /// NPC attacker, and must not be friendly to the attacker.
    /// </summary>
    public static bool CanAnswer(NpcTemplate template, bool attackerIsNpc, bool friendlyToAttacker)
    {
        if (template == null || !template.AcceptAggroLink || friendlyToAttacker)
            return false;

        return !(template.AggroLinkSpecialIgnoreNpcAttacker && attackerIsNpc);
    }
}
