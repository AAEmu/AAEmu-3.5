using AAEmu.Game.Core.Managers;
using AAEmu.Game.Models.Game;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Utils.Scripts;
using NLog;

namespace AAEmu.Game.Scripts.Commands;

/// <summary>
/// Test helper that raises the same OnItemUse quest event as using an item template.
/// Useful when a quest item has no use_skill_id in the 10.0 data (e.g. item 40096 in quest 7861).
/// Usage: /questuseitem &lt;itemTemplateId&gt; [count].
/// </summary>
public class QuestUseItem : ICommand
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    public string[] CommandNames { get; set; } = ["questuseitem", "quseitem"];

    public void OnLoad()
    {
        CommandManager.Instance.Register(CommandNames, this);
    }

    public string GetCommandLineHelp()
    {
        return "<itemTemplateId> [count]";
    }

    public string GetCommandHelpText()
    {
        return "Test helper: fires OnItemUse quest events for the given item template.";
    }

    public void Execute(Character character, string[] args, IMessageOutput messageOutput)
    {
        if (args.Length < 1 || !uint.TryParse(args[0], out var templateId))
        {
            CommandManager.SendDefaultHelpText(this, messageOutput);
            return;
        }

        if (ItemManager.Instance.GetTemplate(templateId) == null)
        {
            CommandManager.SendErrorText(this, messageOutput, $"Item template {templateId} does not exist");
            return;
        }

        var count = 1;
        if (args.Length >= 2 && int.TryParse(args[1], out var parsed) && parsed > 0)
            count = Math.Min(parsed, 100);

        for (var i = 0; i < count; i++)
            character.ItemUseByTemplate(templateId);

        Logger.Debug($"QuestUseItem GM: character={character.Name} template={templateId} count={count}");
        CommandManager.SendNormalText(this, messageOutput,
            $"[questuseitem] fired item-use event template={templateId} x{count}");
    }
}
