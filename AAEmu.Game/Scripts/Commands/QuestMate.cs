using AAEmu.Game.Core.Managers;
using AAEmu.Game.Core.Packets.G2C;
using AAEmu.Game.Models.Game;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.Items;
using AAEmu.Game.Models.Game.Items.Actions;
using AAEmu.Game.Utils.Scripts;
using NLog;

namespace AAEmu.Game.Scripts.Commands;

/// <summary>
/// GM helper used by the headless quest test stand to exercise QuestActObjMateLevel:
/// /questmate &lt;itemTemplateId&gt; [level]. Adds a summon mate item with the requested detail level.
/// </summary>
public class QuestMate : ICommand
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    public string[] CommandNames { get; set; } = ["questmate", "qmate"];

    public void OnLoad()
    {
        CommandManager.Instance.Register(CommandNames, this);
    }

    public string GetCommandLineHelp()
    {
        return "<itemTemplateId> [level]";
    }

    public string GetCommandHelpText()
    {
        return "Adds a summon-mate item at the given detail level (test helper for mate level quests).";
    }

    public void Execute(Character character, string[] args, IMessageOutput messageOutput)
    {
        if (args.Length < 1 || !uint.TryParse(args[0], out var templateId))
        {
            CommandManager.SendDefaultHelpText(this, messageOutput);
            return;
        }

        byte level = 50;
        if (args.Length >= 2 && byte.TryParse(args[1], out var parsedLevel))
            level = parsedLevel;

        var template = ItemManager.Instance.GetTemplate(templateId);
        if (template == null)
        {
            CommandManager.SendErrorText(this, messageOutput, $"Item template {templateId} does not exist");
            return;
        }

        List<Item> newItems;
        List<Item> updatedItems;
        var ok = character.Inventory.Bag.AcquireDefaultItemEx(ItemTaskType.Gm, templateId, 1, 0,
            out newItems, out updatedItems, 0, -1, item =>
            {
                if (item is SummonMate mate)
                {
                    mate.DetailLevel = level;
                    mate.DetailMateExp = 0;
                    mate.IsDirty = true;
                }
            });

        if (!ok || newItems == null || newItems.Count == 0)
        {
            CommandManager.SendErrorText(this, messageOutput, $"Failed to add mate item {templateId}");
            return;
        }

        var added = newItems[0];
        if (added is SummonMate summonMate)
        {
            summonMate.DetailLevel = level;
            summonMate.DetailMateExp = 0;
            summonMate.IsDirty = true;
            character.SendPacket(new SCItemTaskSuccessPacket(ItemTaskType.Gm,
                new List<ItemTask> { new ItemUpdate(summonMate) }, []));
        }
        else
        {
            CommandManager.SendErrorText(this, messageOutput,
                $"Item {templateId} is not a SummonMate ({added.GetType().Name})");
        }

        foreach (var quest in character.Quests.ActiveQuests.Values)
            quest.RequestEvaluation();

        Logger.Debug($"QuestMate GM: character={character.Name} item={templateId} level={level}");
        CommandManager.SendNormalText(this, messageOutput,
            $"[questmate] added {templateId} level={level} itemId={added.Id}");
    }
}
