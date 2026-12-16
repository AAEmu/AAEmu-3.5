using AAEmu.Game.Core.Managers;
using AAEmu.Game.Models.Game;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Utils.Scripts;
using NLog;

namespace AAEmu.Game.Scripts.Commands;

/// <summary>
/// GM helper used by the headless quest test stand to exercise ActAbilityPoint start requirements:
/// /questactability &lt;actabilityId&gt; &lt;points&gt;.
/// </summary>
public class QuestActability : ICommand
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    public string[] CommandNames { get; set; } = ["questactability", "qactability"];

    public void OnLoad()
    {
        CommandManager.Instance.Register(CommandNames, this);
    }

    public string GetCommandLineHelp()
    {
        return "<actabilityId> <points>";
    }

    public string GetCommandHelpText()
    {
        return "Sets an actability (life skill) point value for quest requirement testing.";
    }

    public void Execute(Character character, string[] args, IMessageOutput messageOutput)
    {
        if (args.Length < 2 || !uint.TryParse(args[0], out var actId) ||
            !int.TryParse(args[1], out var points))
        {
            CommandManager.SendDefaultHelpText(this, messageOutput);
            return;
        }

        if (!character.Actability.Actabilities.TryGetValue(actId, out var actability))
        {
            CommandManager.SendErrorText(this, messageOutput, $"Actability {actId} not found");
            return;
        }

        actability.Point = points;
        character.Actability.Send();
        foreach (var quest in character.Quests.ActiveQuests.Values)
            quest.RequestEvaluation();

        Logger.Debug($"QuestActability GM: character={character.Name} actability={actId} points={points}");
        CommandManager.SendNormalText(this, messageOutput, $"[questactability] actability {actId} points={points}");
    }
}
