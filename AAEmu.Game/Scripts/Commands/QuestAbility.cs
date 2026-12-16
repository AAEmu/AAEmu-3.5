using AAEmu.Game.Core.Managers;
using AAEmu.Game.Models.Game;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.Skills;
using AAEmu.Game.Utils.Scripts;
using NLog;

namespace AAEmu.Game.Scripts.Commands;

/// <summary>
/// Test helper for quest objectives/requirements that check ability (class) levels.
/// Usage: /questability &lt;abilityId&gt; &lt;level&gt;
/// </summary>
public class QuestAbility : ICommand
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    public string[] CommandNames { get; set; } = ["questability", "qability"];

    public void OnLoad()
    {
        CommandManager.Instance.Register(CommandNames, this);
    }

    public string GetCommandLineHelp()
    {
        return "<abilityId> <level>";
    }

    public string GetCommandHelpText()
    {
        return "Test helper: sets an ability (class) experience to the requested level.";
    }

    public void Execute(Character character, string[] args, IMessageOutput messageOutput)
    {
        if (args.Length < 2 || !byte.TryParse(args[0], out var abilityId) ||
            !byte.TryParse(args[1], out var level))
        {
            CommandManager.SendDefaultHelpText(this, messageOutput);
            return;
        }

        if (!character.Abilities.Abilities.TryGetValue((AbilityType)abilityId, out var ability))
        {
            CommandManager.SendErrorText(this, messageOutput, $"Ability {abilityId} not found");
            return;
        }

        ability.Exp = ExperienceManager.Instance.GetExpForLevel(Math.Clamp(level, (byte)1, (byte)99));
        foreach (var quest in character.Quests.ActiveQuests.Values)
            quest.RequestEvaluation();

        Logger.Debug($"QuestAbility GM: character={character.Name} ability={abilityId} level={level} exp={ability.Exp}");
        CommandManager.SendNormalText(this, messageOutput,
            $"[questability] ability {abilityId} level={level} exp={ability.Exp}");
    }
}
