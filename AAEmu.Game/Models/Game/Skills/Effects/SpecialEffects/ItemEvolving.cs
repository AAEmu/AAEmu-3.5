using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.Units;

namespace AAEmu.Game.Models.Game.Skills.Effects.SpecialEffects;

public class ItemEvolving : SpecialEffectAction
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
        if (caster is not Character owner || targetObj is not SkillCastItemTarget equipment ||
            skillObject is not SkillObjectItemEvolvingSupport { ChangeIndex: -1, AutoUseAaPoint: false } support ||
            owner.Inventory?.Bag is not { } bag)
        {
            skill.Cancelled = true;
            if (caster is Character character)
                character.SendErrorMessage(ErrorMessageType.BagInvalidItem);
            return;
        }

        var result = bag.EvolveEquipment(owner, equipment.Id, support.FirstMaterialId, support.SecondMaterialId);
        if (result != ErrorMessageType.NoErrorMessage)
        {
            skill.Cancelled = true;
            owner.SendErrorMessage(result);
        }
    }
}
