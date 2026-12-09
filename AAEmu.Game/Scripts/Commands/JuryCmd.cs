using AAEmu.Game.Core.Managers;
using AAEmu.Game.Core.Packets.G2C;
using AAEmu.Game.Models.Game;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Utils.Scripts;

namespace AAEmu.Game.Scripts.Commands;

/// <summary>Jury point inspection and administration.</summary>
public class JuryCmd : ICommand
{
    public string[] CommandNames { get; set; } = ["jury"];

    public void OnLoad()
    {
        CommandManager.Instance.Register(CommandNames, this);
    }

    public string GetCommandLineHelp()
    {
        return "show|add <points>";
    }

    public string GetCommandHelpText()
    {
        return "Jury point state. 'show' prints and resends the current point value; 'add' adjusts " +
               "it for testing the client UI.";
    }

    public void Execute(Character character, string[] args, IMessageOutput messageOutput)
    {
        if (character == null)
            return;

        var action = args.Length > 0 ? args[0].ToLowerInvariant() : "show";
        switch (action)
        {
            case "show":
                character.SendPacket(new SCJuryPointChangedPacket(character.JuryPoint));
                CommandManager.SendNormalText(this, messageOutput, $"Jury point: {character.JuryPoint}");
                break;

            case "add":
                if (args.Length < 2 || !int.TryParse(args[1], out var delta))
                {
                    CommandManager.SendErrorText(this, messageOutput, "add <points>");
                    return;
                }

                character.JuryPoint = Math.Max(0, character.JuryPoint + delta);
                character.SendPacket(new SCJuryPointChangedPacket(character.JuryPoint));
                CommandManager.SendNormalText(this, messageOutput, $"Jury point: {character.JuryPoint}");
                break;

            default:
                CommandManager.SendErrorText(this, messageOutput, $"Unknown action '{action}'. {GetCommandLineHelp()}");
                break;
        }
    }
}
