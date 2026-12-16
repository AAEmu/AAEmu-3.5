using AAEmu.Game.Core.Managers;
using AAEmu.Game.Models.Game;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Utils.Scripts;
using NLog;

namespace AAEmu.Game.Scripts.Commands;

/// <summary>
/// GM helper used by the headless quest test stand to exercise QuestActObjCraft
/// without running the full client crafting UI: /questcraft &lt;craftId&gt; [count].
/// It fires the same DoOnCraftEvents callback as CharacterCraft.FinishCraft.
/// </summary>
public class QuestCraft : ICommand
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    public string[] CommandNames { get; set; } = ["questcraft"];

    public void OnLoad()
    {
        CommandManager.Instance.Register(CommandNames, this);
    }

    public string GetCommandLineHelp()
    {
        return "<craftId> [count]";
    }

    public string GetCommandHelpText()
    {
        return "Fires OnCraft quest events for the given craft recipe (test helper).";
    }

    public void Execute(Character character, string[] args, IMessageOutput messageOutput)
    {
        if (args.Length < 1 || !uint.TryParse(args[0], out var craftId))
        {
            CommandManager.SendDefaultHelpText(this, messageOutput);
            return;
        }

        var count = 1;
        if (args.Length >= 2 && int.TryParse(args[1], out var parsed) && parsed > 0)
            count = Math.Min(parsed, 200);

        for (var i = 0; i < count; i++)
            QuestManager.Instance.DoOnCraftEvents(character, craftId);

        Logger.Debug($"QuestCraft GM: character={character.Name} craftId={craftId} count={count}");
        CommandManager.SendNormalText(this, messageOutput,
            $"[questcraft] fired craft event craftId={craftId} x{count}");
    }
}
