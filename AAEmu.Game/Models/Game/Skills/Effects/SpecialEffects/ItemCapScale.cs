using AAEmu.Game.Core.Managers;
using AAEmu.Game.Core.Packets.G2C;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.Chat;
using AAEmu.Game.Models.Game.Items;
using AAEmu.Game.Models.Game.Items.Actions;
using AAEmu.Game.Models.Game.Skills.Static;
using AAEmu.Game.Models.Game.Skills.Templates;
using AAEmu.Game.Models.Game.Units;

namespace AAEmu.Game.Models.Game.Skills.Effects.SpecialEffects;

public class ItemCapScale : SpecialEffectAction
{
    protected override SpecialType SpecialEffectActionType => SpecialType.ItemCapScale;

    internal static SkillResult CheckUse(Character owner, SkillTemplate skill, SkillCastTarget target)
    {
        foreach (var effect in skill.Effects)
        {
            if (effect.Template is not SpecialEffect special ||
                special.SpecialEffectTypeId is not (SpecialType.ItemCapScale or SpecialType.ItemRefurbishment))
                continue;

            var equipmentType = special.SpecialEffectTypeId == SpecialType.ItemRefurbishment ? special.Value1 : 0;
            if (GetTarget(owner, target, equipmentType) == null || ItemManager.Instance.GetItemCapScale(skill.Id) == null)
                return SkillResult.InvalidTarget;

            if (owner.LaborPower < owner.Actability.GetLaborCost(skill.ConsumeLaborPower, skill.ActabilityGroupId))
                return SkillResult.NeedLaborPower;
        }

        return SkillResult.Success;
    }

    private static EquipItem GetTarget(Character owner, SkillCastTarget target, int equipmentType)
    {
        if (target is not SkillCastItemTarget itemTarget ||
            owner.Inventory?.GetItemById(itemTarget.Id) is not EquipItem item ||
            item.SlotType is not (SlotType.Inventory or SlotType.Equipment) ||
            ItemManager.Instance.IsCapScaleForbidden(item.TemplateId))
            return null;

        return equipmentType switch
        {
            0 => item,
            1 when item is Weapon => item,
            2 when item is Armor => item,
            _ => null
        };
    }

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
        if (caster is not Character owner || casterObj is not SkillItem source)
            return;

        var refurbishment = SpecialEffectActionType == SpecialType.ItemRefurbishment;
        var equipItem = GetTarget(owner, targetObj, refurbishment ? value1 : 0);
        var scale = ItemManager.Instance.GetItemCapScale(skill.Id);
        if (equipItem == null || scale == null)
            return;

        var oldPhysical = equipItem.TemperPhysical;
        var oldMagical = equipItem.TemperMagical;
        var physicalScale = (ushort)Random.Shared.Next(scale.ScaleMin, scale.ScaleMax);
        var magicalScale = (ushort)Random.Shared.Next(scale.ScaleMin, scale.ScaleMax);

        equipItem.TemperPhysical = physicalScale;
        equipItem.TemperMagical = magicalScale;

        if (refurbishment)
        {
            owner.SendPacket(new SCItemTaskSuccessPacket(ItemTaskType.ScaleCap, new ItemUpdate(equipItem), []));
            owner.SendPacket(new SCRefurbishmentResultPacket(equipItem.Id, source.ItemTemplateId,
                oldPhysical, oldMagical, physicalScale, magicalScale));
            return;
        }

        owner.SendPacket(new SCItemTaskSuccessPacket(ItemTaskType.EnchantPhysical, new ItemUpdate(equipItem), []));
        owner.SendMessage(ChatType.System, $"Temper:\n |cFFFFFFFF{physicalScale}%|r Physical\n|cFFFFFFFF{magicalScale}%|r Magical");
    }
}
