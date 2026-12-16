using AAEmu.Game.Core.Managers;
using AAEmu.Game.Models.Game;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.Items.Actions;
using AAEmu.Game.Utils.Scripts;
using NLog;

namespace AAEmu.Game.Scripts.Commands;

/// <summary>
/// GM helper used by the headless quest test stand to clear junk from the inventory bag.
/// Usage: /questbag clear | /questbag prune id1 id2 ...
/// "prune" keeps only the listed item template ids and removes everything else from the bag.
/// </summary>
public class QuestBag : ICommand
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    public string[] CommandNames { get; set; } = ["questbag", "qbag"];

    public void OnLoad()
    {
        CommandManager.Instance.Register(CommandNames, this);
    }

    public string GetCommandLineHelp()
    {
        return "<clear|prune> [keepTemplateIds...]";
    }

    public string GetCommandHelpText()
    {
        return "Test helper: clears all items (clear) or only removes unneeded items (prune keepIds[]) from the inventory bag.";
    }

    public void Execute(Character character, string[] args, IMessageOutput messageOutput)
    {
        if (args.Length == 0)
        {
            CommandManager.SendErrorText(this, messageOutput, "Usage: /questbag clear | /questbag prune <keepIds...>");
            return;
        }

        var mode = args[0].ToLowerInvariant();
        if (mode != "clear" && mode != "prune")
        {
            CommandManager.SendErrorText(this, messageOutput, "Usage: /questbag clear | /questbag prune <keepIds...>");
            return;
        }

        HashSet<uint> keep = [];
        if (mode == "prune")
        {
            for (var i = 1; i < args.Length; i++)
            {
                if (uint.TryParse(args[i], out var id))
                    keep.Add(id);
            }
        }

        var items = character.Inventory.Bag.Items.ToList();
        var removed = 0;
        foreach (var item in items)
        {
            if (mode == "prune" && keep.Contains((uint)item.TemplateId))
                continue;
            if (character.Inventory.Bag.RemoveItem(ItemTaskType.Destroy, item, true))
                removed++;
        }

        Logger.Debug($"QuestBag GM: character={character.Name} mode={mode} kept={keep.Count} cleared={removed} freeSlots={character.Inventory.Bag.FreeSlotCount}");
        CommandManager.SendNormalText(this, messageOutput, $"[questbag] {mode}: removed {removed} items from bag");
    }
}
