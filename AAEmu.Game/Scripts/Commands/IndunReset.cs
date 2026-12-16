using AAEmu.Game.Core.Managers;
using AAEmu.Game.Models.Game;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Utils.Scripts;

namespace AAEmu.Game.Scripts.Commands;

/// <summary>
/// GM helper used by the headless quest test stand to clear dungeon entry attempt history
/// so repeated verified runs do not exhaust the free entry counter. Usage: /indunreset.
/// </summary>
public class IndunReset : ICommand
{
    public string[] CommandNames { get; set; } = ["indunreset", "indun_reset"];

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
        return "Test helper: resets the current character's dungeon entry attempt history.";
    }

    public void Execute(Character character, string[] args, IMessageOutput messageOutput)
    {
        IndunManager.Instance.ClearEntryHistory(character.Id);
        CommandManager.SendNormalText(this, messageOutput, "Dungeon entry history cleared");
    }
}
