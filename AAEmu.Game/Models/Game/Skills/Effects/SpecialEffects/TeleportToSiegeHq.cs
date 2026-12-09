using AAEmu.Game.Core.Managers;
using AAEmu.Game.Core.Managers.World;
using AAEmu.Game.Core.Packets.G2C;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.Teleport;
using AAEmu.Game.Models.Game.Units;
using AAEmu.Game.Models.Game.World.Zones;

namespace AAEmu.Game.Models.Game.Skills.Effects.SpecialEffects;

/// <summary>
/// Teleports a siege participant to its side's headquarters. The offense uses the bound
/// declaration camp; the defense uses the territory lodestone.
/// </summary>
public class TeleportToSiegeHq : SpecialEffectAction
{
    /// <summary>3.5 "진지로 이동" (offense) and its defense counterpart.</summary>
    private const uint OffenseTeleportSkillId = 17046;
    private const uint DefenseTeleportSkillId = 20950;

    public override void Execute(BaseUnit caster,
        SkillCaster casterObj,
        BaseUnit target,
        SkillCastTarget targetObj,
        CastAction castObj,
        Skill skill,
        SkillObject skillObject,
        DateTime time,
        int value1,
        int value2,
        int value3,
        int value4)
    {
        if (caster is not Character character)
            return;

        var skillId = skill?.Template?.Id ?? 0;
        if (skillId is not (OffenseTeleportSkillId or DefenseTeleportSkillId))
            return;

        var defense = skillId == DefenseTeleportSkillId;
        var zone = ZoneManager.Instance.GetZoneByKey(character.Transform.ZoneId);
        var schedule = zone == null ? null : ZoneManager.Instance.GetSiegeZone(zone.GroupId);
        if (schedule == null)
        {
            character.SendErrorMessage(ErrorMessageType.TeleportToSiegeHq);
            return;
        }

        var (phase, _) = SiegePhaseRules.GetPhase(schedule, DateTime.UtcNow);
        if (phase != SiegePhase.Siege ||
            !DominionManager.Instance.IsSiegeParticipantOnSide(character, zone.GroupId, defense))
        {
            character.SendErrorMessage(ErrorMessageType.TeleportToSiegeHq);
            return;
        }

        var hq = DominionManager.Instance.GetSiegeHeadquarters(zone.GroupId, defense);
        if (hq == null)
        {
            character.SendErrorMessage(ErrorMessageType.TeleportToSiegeHq);
            return;
        }

        character.DisabledSetPosition = true;
        character.SendPacket(new SCTeleportUnitPacket(
            defense ? TeleportReason.ToSiegeDefenseHq : TeleportReason.ToSiegeOffenseHq,
            0,
            hq.Value.X,
            hq.Value.Y,
            hq.Value.Z,
            0f));
    }
}
