using AAEmu.Game.Core.Managers;
using AAEmu.Game.Models.Game;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Utils.Scripts;
using NLog;

namespace AAEmu.Game.Scripts.Commands;

/// <summary>
/// GM helper used by the headless quest test stand: /questschedules on|off
/// When enabled, schedule checks are bypassed for GM/fallback spawns so that
/// out-of-season event doodads (game_schedule_doodads) can be spawned for testing.
/// </summary>
public class QuestSchedules : ICommand
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    public string[] CommandNames { get; set; } = ["questschedules", "schedules_override"];

    public void OnLoad()
    {
        CommandManager.Instance.Register(CommandNames, this);
    }

    public string GetCommandLineHelp()
    {
        return "<on|off>";
    }

    public string GetCommandHelpText()
    {
        return "Test helper: bypass game schedule checks for GM spawns.";
    }

    public void Execute(Character character, string[] args, IMessageOutput messageOutput)
    {
        var enable = args.Length > 0 && args[0].Equals("off", System.StringComparison.OrdinalIgnoreCase) ? false : true;
        GameScheduleManager.Instance.IgnoreScheduleChecksForTesting = enable;
        Logger.Debug($"QuestSchedules GM: character={character.Name} ignoreSchedules={enable}");
        CommandManager.SendNormalText(this, messageOutput,
            $"[questschedules] ignore schedule checks = {enable}");
    }
}
