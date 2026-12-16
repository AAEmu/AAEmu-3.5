using AAEmu.Game.Core.Managers;
using AAEmu.Game.Models.Game;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.StaticValues;
using AAEmu.Game.Utils.Scripts;
using NLog;

namespace AAEmu.Game.Scripts.Commands;

/// <summary>
/// GM helper used by the headless quest test stand to exercise
/// QuestActObjGainHonorPoint / QuestActObjGainLivingPoint: /questpoints &lt;honor|living&gt; &lt;amount&gt;.
/// Uses the normal ChangeGamePoints path so quest events are raised.
/// </summary>
public class QuestPoints : ICommand
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    public string[] CommandNames { get; set; } = ["questpoints", "qpoints"];

    public void OnLoad()
    {
        CommandManager.Instance.Register(CommandNames, this);
    }

    public string GetCommandLineHelp()
    {
        return "<honor|living> <amount>";
    }

    public string GetCommandHelpText()
    {
        return "Grants honor or living (vocation) points using the regular Character.ChangeGamePoints path.";
    }

    public void Execute(Character character, string[] args, IMessageOutput messageOutput)
    {
        if (args.Length < 2 || !int.TryParse(args[1], out var amount) || amount == 0)
        {
            CommandManager.SendDefaultHelpText(this, messageOutput);
            return;
        }

        GamePointKind kind;
        switch (args[0].ToLowerInvariant())
        {
            case "honor":
                kind = GamePointKind.Honor;
                break;
            case "living":
            case "vocation":
                kind = GamePointKind.Vocation;
                break;
            default:
                CommandManager.SendDefaultHelpText(this, messageOutput);
                return;
        }

        character.ChangeGamePoints(kind, amount);
        Logger.Debug($"QuestPoints GM: character={character.Name} kind={kind} amount={amount}");
        CommandManager.SendNormalText(this, messageOutput, $"[questpoints] {kind} +{amount}");
    }
}
