using AAEmu.Game.Core.Managers;
using AAEmu.Game.Models.Game;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.Items;
using AAEmu.Game.Models.Game.Items.Actions;
using AAEmu.Game.Models.Game.Items.Containers;
using AAEmu.Game.Models.Game.Items.Templates;
using AAEmu.Game.Utils.Scripts;
using NLog;

namespace AAEmu.Game.Scripts.Commands;

/// <summary>
/// Test helper for quest Progress components that require an equipped item
/// (unit_reqs kind 9, e.g. mandragora hammers in quests 5062-5064).
/// Usage: /questequip &lt;itemTemplateId&gt; [equipmentSlot].
/// </summary>
public class QuestEquip : ICommand
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    public string[] CommandNames { get; set; } = ["questequip", "qequip"];

    public void OnLoad()
    {
        CommandManager.Instance.Register(CommandNames, this);
    }

    public string GetCommandLineHelp()
    {
        return "<itemTemplateId> [equipmentSlot]";
    }

    public string GetCommandHelpText()
    {
        return "Test helper: grants and equips the requested equipment item.";
    }

    public void Execute(Character character, string[] args, IMessageOutput messageOutput)
    {
        if (args.Length < 1 || !uint.TryParse(args[0], out var templateId))
        {
            CommandManager.SendDefaultHelpText(this, messageOutput);
            return;
        }

        var template = ItemManager.Instance.GetTemplate(templateId);
        var slot = EquipmentItemSlot.Mainhand;
        if (template is BackpackTemplate)
        {
            slot = EquipmentItemSlot.Backpack;
        }
        else if (template is EquipItemTemplate equipTemplate)
        {
            slot = EquipmentItemSlot.Mainhand;
            if (args.Length >= 2 && byte.TryParse(args[1], out var slotNumber))
                slot = (EquipmentItemSlot)slotNumber;
            else
            {
                var allowed = EquipmentContainer.GetAllowedGearSlots(equipTemplate.SlotTypeId);
                if (allowed.Count > 0)
                    slot = allowed[0];
            }
        }
        else
        {
            CommandManager.SendErrorText(this, messageOutput, $"Item template {templateId} is not equipment");
            return;
        }

        var currentEquipped = character.Inventory.Equipment.GetItemBySlot((int)slot);
        if (currentEquipped?.TemplateId == templateId)
        {
            RequestEvaluation(character);
            CommandManager.SendNormalText(this, messageOutput, $"[questequip] item {templateId} already equipped in slot {(int)slot}");
            return;
        }

        if (template is BackpackTemplate)
        {
            if (currentEquipped != null)
                character.Inventory.Equipment.RemoveItem(ItemTaskType.Destroy, currentEquipped, true);
            if (!character.Inventory.Equipment.AcquireDefaultItem(ItemTaskType.Gm, templateId, 1, 0))
            {
                CommandManager.SendErrorText(this, messageOutput,
                    $"[questequip] failed to equip backpack/trade-pack item {templateId} in slot {(int)slot}");
                return;
            }
            var equipped = character.Inventory.Equipment.GetItemBySlot((int)slot);
            Logger.Debug($"QuestEquip GM: character={character.Name} template={templateId} slot={(int)slot} itemId={equipped?.Id ?? 0}");
            RequestEvaluation(character);
            CommandManager.SendNormalText(this, messageOutput,
                $"[questequip] equipped item {templateId} (itemId={equipped?.Id ?? 0}) in slot {(int)slot}");
            return;
        }

        var bagItem = character.Inventory.Bag.Items.FirstOrDefault(i => i != null && i.TemplateId == templateId);
        if (bagItem == null)
        {
            var acquired = character.Inventory.Bag.AcquireDefaultItemEx(ItemTaskType.Gm, templateId, 1, 0,
                out var newItems, out _, 0, -1);
            bagItem = newItems?.FirstOrDefault();
            if (!acquired || bagItem == null)
            {
                CommandManager.SendErrorText(this, messageOutput, $"Failed to create item {templateId} in bag");
                return;
            }
        }

        var fromSlot = (byte)bagItem.Slot;
        var toItemId = currentEquipped?.Id ?? 0;
        var moved = character.Inventory.SplitOrMoveItem(ItemTaskType.SwapItems, bagItem.Id,
            SlotType.Inventory, fromSlot, toItemId, SlotType.Equipment, (byte)slot, 0);
        if (!moved)
        {
            CommandManager.SendErrorText(this, messageOutput,
                $"[questequip] failed to move item {templateId} (bagSlot={fromSlot}) to slot {(int)slot}");
            return;
        }

        Logger.Debug($"QuestEquip GM: character={character.Name} template={templateId} slot={(int)slot} itemId={bagItem.Id}");
        RequestEvaluation(character);
        CommandManager.SendNormalText(this, messageOutput,
            $"[questequip] equipped item {templateId} (itemId={bagItem.Id}) in slot {(int)slot}");
    }

    private static void RequestEvaluation(Character character)
    {
        foreach (var quest in character.Quests.ActiveQuests.Values)
            quest.RequestEvaluation();
    }
}
