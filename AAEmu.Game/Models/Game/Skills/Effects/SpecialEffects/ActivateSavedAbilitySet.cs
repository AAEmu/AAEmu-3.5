using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.Units;

namespace AAEmu.Game.Models.Game.Skills.Effects.SpecialEffects;

/// <summary>
/// Завершает применение пресета после того, как клиент кастнет навык 32189.
/// Слот сохраняется в CSStartSkill из SkillObject 14.
/// </summary>
public class ActivateSavedAbilitySet : SpecialEffectAction
{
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
        if (caster is not Character character || !CharacterAbilitySets.Enabled)
            return;

        // DB values are all zero and must not mean "slot 0".
        if (character.AbilitySetsState?.PendingActivationSlot < 0)
        {
            var fromObject = skillObject switch
            {
                SkillObjectAbilitySet abilitySet => abilitySet.SlotIndex,
                SkillObjectUnk5 unk5 => unk5.Step,
                SkillObjectUnk1 unk1 => unk1.Id,
                _ => -1
            };
            if (fromObject >= 0)
                character.AbilitySetsState?.SetPendingActivationSlot(fromObject);
        }

        character.AbilitySetsState?.TryActivatePending();
    }
}
