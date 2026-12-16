using AAEmu.Game.Core.Managers;
using AAEmu.Game.Models.Game;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Utils.Scripts;

namespace AAEmu.Game.Scripts.Commands;

public class LeaveInstance : ICommand
{
    public string[] CommandNames { get; set; } = ["leaveinstance"];

    public void OnLoad()
    {
        CommandManager.Instance.Register(CommandNames, this);
    }

    public string GetCommandLineHelp()
    {
        return "";
    }

    public string GetCommandHelpText()
    {
        return "Leaves the current dungeon instance";
    }

    public void Execute(Character character, string[] args, IMessageOutput messageOutput)
    {
        if (IndunManager.Instance.RequestLeaveInstance(character))
            CommandManager.SendNormalText(this, messageOutput, "Leaving instance");
        else
            CommandManager.SendErrorText(this, messageOutput, "Not in an instance");
    }
}
