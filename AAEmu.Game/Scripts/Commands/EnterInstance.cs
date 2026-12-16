using AAEmu.Game.Core.Managers;
using AAEmu.Game.Core.Managers.World;
using AAEmu.Game.Models.Game;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Utils.Scripts;

namespace AAEmu.Game.Scripts.Commands;

public class EnterInstance : ICommand
{
    public string[] CommandNames { get; set; } = ["enterinstance"];

    public void OnLoad()
    {
        CommandManager.Instance.Register(CommandNames, this);
    }

    public string GetCommandLineHelp()
    {
        return "<zoneId>";
    }

    public string GetCommandHelpText()
    {
        return "Enters the dungeon instance for the given zones.id";
    }

    public void Execute(Character character, string[] args, IMessageOutput messageOutput)
    {
        if (args.Length < 1 || !uint.TryParse(args[0], out var zoneId))
        {
            CommandManager.SendDefaultHelpText(this, messageOutput);
            return;
        }

        if (character.Transform.InstanceId == WorldManager.DefaultInstanceId)
            character.MainWorldPosition = character.Transform.CloneDetached(character);
        if (IndunManager.Instance.RequestDungeonInstance(character, zoneId, 0))
            CommandManager.SendNormalText(this, messageOutput, $"Requesting instance zone {zoneId}");
        else
            CommandManager.SendErrorText(this, messageOutput, $"Failed to request instance zone {zoneId}");
    }
}
