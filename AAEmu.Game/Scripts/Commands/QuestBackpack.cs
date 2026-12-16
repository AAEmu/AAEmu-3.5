using AAEmu.Game.Core.Managers;
using AAEmu.Game.Models.Game;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.Items;
using AAEmu.Game.Models.Game.Items.Actions;
using AAEmu.Game.Utils.Scripts;
using NLog;

namespace AAEmu.Game.Scripts.Commands;

/// <summary>
/// GM helper used by the headless quest test stand to clear the equipped backpack/trade pack slot
/// so trade-pack quest items can be auto-equipped in their place. Usage: /questbackpack clear.
/// </summary>
public class QuestBackpack : ICommand
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    public string[] CommandNames { get; set; } = ["questbackpack", "qbackpack"];

    public void OnLoad()
    {
        CommandManager.Instance.Register(CommandNames, this);
    }

    public string GetCommandLineHelp()
    {
        return "<clear>";
    }

    public string GetCommandHelpText()
    {
        return "Test helper: removes the item currently equipped in the backpack (trade pack) slot.";
    }

    public void Execute(Character character, string[] args, IMessageOutput messageOutput)
    {
        if (args.Length == 0 || !args[0].Equals("clear", StringComparison.OrdinalIgnoreCase))
        {
            CommandManager.SendErrorText(this, messageOutput, "Usage: /questbackpack clear");
            return;
        }

        var backpack = character.Equipment.GetItemBySlot((int)EquipmentItemSlot.Backpack);
        if (backpack == null)
        {
            CommandManager.SendNormalText(this, messageOutput, "[questbackpack] backpack slot is already empty");
            return;
        }

        var templateId = backpack.TemplateId;
        if (!character.Equipment.RemoveItem(ItemTaskType.Destroy, backpack, true))
        {
            CommandManager.SendErrorText(this, messageOutput, $"[questbackpack] failed to remove backpack item {backpack.Id} ({templateId})");
            return;
        }

        Logger.Debug($"QuestBackpack GM: character={character.Name} removed item={backpack.Id} template={templateId}");
        CommandManager.SendNormalText(this, messageOutput, $"[questbackpack] removed backpack item {templateId}");
    }
}
