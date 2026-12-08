using AAEmu.Game.Core.Managers;
using AAEmu.Game.Core.Managers.World;
using AAEmu.Game.Core.Packets.G2C;
using AAEmu.Game.GameData;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.Formulas;
using AAEmu.Game.Models.Game.Items;
using AAEmu.Game.Models.Game.Items.Actions;
using AAEmu.Game.Models.Game.Items.ItemEnchants;
using AAEmu.Game.Models.Game.Items.Templates;
using AAEmu.Game.Models.Game.Units;
using ItemGradeEnchantingSupport = AAEmu.Game.Models.Game.Items.ItemGradeEnchantingSupport;

namespace AAEmu.Game.Models.Game.Skills.Effects.SpecialEffects;

public class GradeEnchant : SpecialEffectAction
{
    protected override SpecialType SpecialEffectActionType => SpecialType.GradeEnchant;

    private enum GradeEnchantResult
    {
        Break = 0,
        Downgrade = 1,
        Fail = 2,
        Success = 3,
        GreatSuccess = 4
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
        if (caster is Character) { Logger.Debug("Special effects: GradeEnchant value1 {0}, value2 {1}, value3 {2}, value4 {3}", value1, value2, value3, value4); }

        // Get Player
        if (caster is not Character character || character is null)
        {
            return;
        }

        // Get Regrade Scroll Item
        if (casterObj is not SkillItem scroll || scroll is null)
        {
            return;
        }

        // Get Item to regrade
        if (targetObj is not SkillCastItemTarget itemTarget || itemTarget is null)
        {
            return;
        }

        // Check Charm
        var useCharm = false;
        SkillObjectItemGradeEnchantingSupport charm = null;
        if (skillObject is SkillObjectItemGradeEnchantingSupport)
        {
            charm = (SkillObjectItemGradeEnchantingSupport)skillObject;
            if (charm != null && charm.SupportItemId != 0)
            {
                useCharm = true;
            }
        }

        var isLucky = value1 != 0;
        var item = character.Inventory.GetItemById(itemTarget.Id);
        if (item == null)
        {
            // Invalid item
            return;
        }

        // Regrade eligibility. The client checks these before sending the cast, but a modified
        // client must not be able to bypass them: the template must be gradable, the scroll's
        // required item level and item class must match, and the item must not already sit at
        // its authored (or the global) maximum grade.
        if (!item.Template.Gradable)
        {
            character.SendErrorMessage(ErrorMessageType.InvalidTarget);
            return;
        }

        if (item.Template.LevelRequirement < value2)
        {
            character.SendErrorMessage(ErrorMessageType.LevelLowToUse);
            return;
        }

        if (value3 != -1 && GetGradeEnchantKind(item.Template) != value3)
        {
            character.SendErrorMessage(ErrorMessageType.InvalidTarget);
            return;
        }

        var maxEnchantableGrade = item.Template.MaxEnchantableGrade >= 0
            ? item.Template.MaxEnchantableGrade
            : ItemManager.MaxGradeId;
        if (item.Grade >= maxEnchantableGrade)
        {
            character.SendErrorMessage(ErrorMessageType.GradeEnchantMax);
            return;
        }

        var initialGrade = item.Grade;
        var gradeTemplate = ItemManager.Instance.GetGradeTemplate(item.Grade);

        var tasks = new List<ItemTask>();

        var cost = GoldCost(gradeTemplate, item, value3);
        if (cost == -1)
        {
            // No gold on template, invalid ?
            return;
        }

        if (character.Money < cost)
        {
            character.SendErrorMessage(ErrorMessageType.NotEnoughMoney);
            return;
        }

        if (!character.Inventory.CheckItems(SlotType.Inventory, scroll.ItemTemplateId, 1))
        {
            // No scroll
            character.SendErrorMessage(ErrorMessageType.NotEnoughRequiredItem);
            return;
        }

        ItemGradeEnchantingSupport charmInfo = null;
        Item charmItem = null;
        if (useCharm)
        {
            charmItem = character.Inventory.GetItemById(charm.SupportItemId);
            if (charmItem == null)
            {
                return;
            }

            charmInfo = ItemManager.Instance.GetItemGradEnchantingSupportByItemId(charmItem.TemplateId);
            if (charmInfo.RequireGradeMin != -1 && item.Grade < charmInfo.RequireGradeMin)
            {
                character.SendErrorMessage(ErrorMessageType.NotEnoughRequiredItem);
                return;
            }

            if (charmInfo.RequireGradeMax != -1 && item.Grade > charmInfo.RequireGradeMax)
            {
                character.SendErrorMessage(ErrorMessageType.GradeEnchantMax);
                return;
            }

            // tasksRemove.Add(InventoryHelper.GetTaskAndRemoveItem(character, charmItem, 1));
        }

        // All seems to be in order, roll item, consume items and send the results
        var result = RollRegrade(gradeTemplate, item, isLucky, useCharm, charmInfo);
        if (result == GradeEnchantResult.Break)
        {
            // Poof
            item.HoldingContainer.RemoveItem(ItemTaskType.GradeEnchant, item, true);
        }
        else
        {
            // No Poof
            //character.SendPacket(new SCItemTaskSuccessPacket(ItemTaskType.GradeEnchant, [new ItemGradeChange(item, item.Grade)], []));
        }

        // Consume
        character.SubtractMoney(SlotType.Inventory, cost);
        // TODO: Handled by skill already, do more tests
        // character.Inventory.PlayerInventory.ConsumeItem(ItemTaskType.GradeEnchant, scroll.ItemTemplateId, 1, character.Inventory.GetItemById(scroll.ItemId));
        if (useCharm)
            character.Inventory.Bag.ConsumeItem(ItemTaskType.GradeEnchant, charmItem.TemplateId, 1, charmItem);

        character.SendPacket(new SCGradeEnchantResultPacket((byte)result, item, initialGrade, item.Grade));
        character.BroadcastPacket(new SCSkillEndedPacket(skill.TlId), true);

        // enchant_item counts the resulting grade, enchant_failure counts everything else.
        AchievementManager.Instance.ReportEnchant(character, item.Grade,
            result is GradeEnchantResult.Success or GradeEnchantResult.GreatSuccess);

        // Let the world know if we got lucky enough
        if (item.Grade >= 8 && (result == GradeEnchantResult.Success || result == GradeEnchantResult.GreatSuccess))
        {
            WorldManager.Instance.BroadcastPacketToServer(
                new SCGradeEnchantBroadcastPacket(character.Name, (byte)result, item, initialGrade, item.Grade));
        }
    }

    private static GradeEnchantResult RollRegrade(GradeTemplate gradeTemplate, Item item, bool isLucky, bool useCharm, ItemGradeEnchantingSupport charmInfo)
    {
        var successRoll = Random.Shared.Next(0, 10000);
        var breakRoll = Random.Shared.Next(0, 10000);
        var downgradeRoll = Random.Shared.Next(0, 10000);
        var greatSuccessRoll = Random.Shared.Next(0, 10000);
        int itemEnchantRatioGroupId = 0; // TODO : Get real group id based on item type
        var ratio = ItemGameData.Instance.GetItemEnchantRatio(item.Grade, itemEnchantRatioGroupId);

        // TODO : Refactor
        var successChance = useCharm
            ? GetCharmChance(ratio.GradeEnchantSuccessRatio, charmInfo.AddSuccessRatio, charmInfo.AddSuccessMul)
            : ratio.GradeEnchantSuccessRatio;
        var greatSuccessChance = useCharm
            ? GetCharmChance(ratio.GradeEnchantGreatSuccessRatio, charmInfo.AddGreatSuccessRatio,
                charmInfo.AddGreatSuccessMul)
            : ratio.GradeEnchantGreatSuccessRatio;
        var breakChance = useCharm
            ? GetCharmChance(ratio.GradeEnchantBreakRatio, charmInfo.AddBreakRatio, charmInfo.AddBreakMul)
            : ratio.GradeEnchantBreakRatio;
        var downgradeChance = useCharm
            ? GetCharmChance(ratio.GradeEnchantDowngradeRatio, charmInfo.AddDowngradeRatio,
                charmInfo.AddDowngradeMul)
            : ratio.GradeEnchantDowngradeRatio;

        if (successRoll < successChance)
        {
            if (isLucky && greatSuccessRoll < greatSuccessChance)
            {
                // TODO : Refactor
                var increase = useCharm ? 2 + charmInfo.AddGreatSuccessGrade : 2;
                item.Grade = (byte)GetNextGrade(gradeTemplate, increase).Grade;
                return GradeEnchantResult.GreatSuccess;
            }

            item.Grade = (byte)GetNextGrade(gradeTemplate, 1).Grade;
            return GradeEnchantResult.Success;
        }

        if (breakRoll < breakChance)
        {
            return GradeEnchantResult.Break;
        }

        if (downgradeRoll < downgradeChance)
        {
            var newGrade = (byte)Random.Shared.Next(ratio.GradeEnchantDowngradeMin, ratio.GradeEnchantDowngradeMax);
            if (newGrade < 0)
            {
                return GradeEnchantResult.Fail;
            }

            item.Grade = newGrade;
            return GradeEnchantResult.Downgrade;
        }

        return GradeEnchantResult.Fail;
    }

    private static int GoldCost(GradeTemplate gradeTemplate, Item item, int ItemType)
    {
        uint slotTypeId = 0;
        switch (ItemType)
        {
            case 1:
                var weaponTemplate = (WeaponTemplate)item.Template;
                slotTypeId = weaponTemplate.HoldableTemplate.SlotTypeId;
                break;
            case 2:
                var armorTemplate = (ArmorTemplate)item.Template;
                slotTypeId = armorTemplate.SlotTemplate.SlotTypeId;
                break;
            case 24:
                var accessoryTemplate = (AccessoryTemplate)item.Template;
                slotTypeId = accessoryTemplate.SlotTemplate.SlotTypeId;
                break;
        }

        if (slotTypeId == 0)
        {
            return -1;
        }

        var enchantingCost = ItemManager.Instance.GetEquipSlotEnchantingCost(slotTypeId);

        var itemGrade = 0; // TODO : Get real item grade
        var itemLevel = item.Template.Level;
        var equipSlotEnchantCost = enchantingCost.Cost;

        var parameters = new Dictionary<string, double>
        {
            { "item_grade", itemGrade },
            { "item_level", itemLevel },
            { "equip_slot_enchant_cost", equipSlotEnchantCost }
        };
        var formula = FormulaManager.Instance.GetFormula((uint)FormulaKind.GradeEnchantCost);

        var cost = (int)formula.Evaluate(parameters);

        return cost;
    }

    /// <summary>
    /// Item class compared with the regrade scroll's <c>value3</c>:
    /// 1 = weapon, 2 = armor, 24 = accessory, 0 = other.
    /// </summary>
    private static int GetGradeEnchantKind(ItemTemplate template) => template switch
    {
        WeaponTemplate => 1,
        ArmorTemplate => 2,
        AccessoryTemplate => 24,
        _ => 0
    };

    private static GradeTemplate GetNextGrade(GradeTemplate currentGrade, int gradeChange)
    {
        return ItemManager.Instance.GetGradeTemplateByOrder(currentGrade.GradeOrder + gradeChange);
    }

    private static int GetCharmChance(int baseChance, int charmRatio, int charmMul)
    {
        return baseChance + charmRatio + (int)(baseChance * (charmMul / 100.0));
    }
}
