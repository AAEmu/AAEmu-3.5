using AAEmu.Game.Core.Managers;
using AAEmu.Game.Core.Managers.World;
using AAEmu.Game.Models.Game;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Utils.Scripts;

namespace AAEmu.Game.Scripts.Commands;

public class DestroyInstances : ICommand
{
    public string[] CommandNames { get; set; } = ["destroyinstances"];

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
        return "Destroys all empty non-system dungeon instances (GM test helper)";
    }

    public void Execute(Character character, string[] args, IMessageOutput messageOutput)
    {
        var destroyed = 0;
        foreach (var world in WorldManager.Instance.GetWorlds())
        {
            var dungeon = world.DungeonInstance;
            if (dungeon == null || dungeon.IsSystem || world.GetCharacterCount() > 0)
                continue;
            if (dungeon.DestroyDungeon())
                destroyed++;
        }
        CommandManager.SendNormalText(this, messageOutput, $"Destroyed {destroyed} empty dungeon instance(s)");
    }
}
