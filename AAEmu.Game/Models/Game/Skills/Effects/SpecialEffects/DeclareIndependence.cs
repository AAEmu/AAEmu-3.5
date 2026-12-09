using AAEmu.Game.Core.Managers;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.Items;
using AAEmu.Game.Models.Game.Items.Actions;
using AAEmu.Game.Models.Game.Items.Templates;
using AAEmu.Game.Models.Game.Skills;
using AAEmu.Game.Models.Game.Units;

namespace AAEmu.Game.Models.Game.Skills.Effects.SpecialEffects;

/// <summary>
/// Special effect 71: the accepted cast of skill 18540 with a castle-claim backpack founds a
/// player nation from the caster's expedition. The nation name is the expedition name, as in the
/// reference client flow.
/// </summary>
public class DeclareIndependence : SpecialEffectAction
{
    private const uint DeclareIndependenceSkillId = 18_540;

    protected override SpecialType SpecialEffectActionType => SpecialType.DeclareIndependence;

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

        if (skill == null || skill.Template.Id != DeclareIndependenceSkillId)
            return;

        var backpack = character.Inventory.Equipment.GetItemBySlot((int)EquipmentItemSlot.Backpack);
        if (backpack?.Template is not BackpackTemplate { BackpackType: BackpackType.CastleClaim })
        {
            character.SendErrorMessage(ErrorMessageType.FactionSeparateRights);
            return;
        }

        if (character.Expedition == null)
        {
            character.SendErrorMessage(ErrorMessageType.FactionSeparateRights);
            return;
        }

        // The independence skill requires the founding expedition to own a dominion.
        if (!DominionManager.Instance.Snapshot().Any(row => row.OwnerExpeditionId == (uint)character.Expedition.Id))
        {
            character.SendErrorMessage(ErrorMessageType.FactionSeparateRights);
            return;
        }

        var result = NationManager.Instance.CreateNation(character, character.Expedition.Name);
        switch (result)
        {
            case NationCreateResult.Success:
                character.Inventory.Equipment.ConsumeItem(ItemTaskType.UseIndependenceRelic,
                    backpack.TemplateId, 1, backpack);
                break;
            case NationCreateResult.AlreadyNation:
                character.SendErrorMessage(ErrorMessageType.FactionSeparateMother);
                break;
            case NationCreateResult.NotExpeditionOwner:
            case NationCreateResult.NoExpedition:
            case NationCreateResult.Disabled:
                character.SendErrorMessage(ErrorMessageType.FactionSeparateRights);
                break;
            case NationCreateResult.NameExists:
                character.SendErrorMessage(ErrorMessageType.ExpeditionNameExist);
                break;
            case NationCreateResult.InvalidName:
                character.SendErrorMessage(ErrorMessageType.ExpeditionNameCharacter);
                break;
            case NationCreateResult.MemberLimit:
                character.SendErrorMessage(ErrorMessageType.FactionSeparateRights);
                break;
        }
    }
}
