using AAEmu.Game.Core.Managers;
using AAEmu.Game.Core.Managers.World;
using AAEmu.Game.Models.Game;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.World.Zones;
using AAEmu.Game.Utils.Scripts;

namespace AAEmu.Game.Scripts.Commands;

/// <summary>Inspection of the weekly siege calendar (server-side state, no client packets yet).</summary>
public class SiegeCmd : ICommand
{
    public string[] CommandNames { get; set; } = ["siege", "sieges"];

    public void OnLoad()
    {
        CommandManager.Instance.Register(CommandNames, this);
    }

    public string GetCommandLineHelp()
    {
        return "list|next <zoneGroupId>";
    }

    public string GetCommandHelpText()
    {
        return "Siege calendar. 'list' shows every siege territory with its current phase and the " +
               "next transition, 'next' shows one territory.";
    }

    public void Execute(Character character, string[] args, IMessageOutput messageOutput)
    {
        if (character == null)
            return;

        var action = args.Length > 0 ? args[0].ToLowerInvariant() : "list";
        switch (action)
        {
            case "list":
                var zones = ZoneManager.Instance.GetSiegeZones().OrderBy(s => s.ZoneGroupId).ToList();
                CommandManager.SendNormalText(this, messageOutput, $"[Siege] {zones.Count} territory(ies)");
                foreach (var zone in zones)
                    PrintZone(zone, messageOutput);
                break;

            case "next":
                if (args.Length < 2 || !uint.TryParse(args[1], out var zoneGroupId))
                {
                    CommandManager.SendErrorText(this, messageOutput, "next <zoneGroupId>");
                    return;
                }

                var schedule = ZoneManager.Instance.GetSiegeZone(zoneGroupId);
                if (schedule == null)
                {
                    CommandManager.SendErrorText(this, messageOutput, $"No siege zone for zone group {zoneGroupId}");
                    return;
                }

                PrintZone(schedule, messageOutput);
                break;

            default:
                CommandManager.SendErrorText(this, messageOutput, $"Unknown action '{action}'. {GetCommandLineHelp()}");
                break;
        }
    }

    private void PrintZone(SiegeSchedule schedule, IMessageOutput messageOutput)
    {
        var (phase, until) = SiegePhaseRules.GetPhase(schedule, DateTime.UtcNow);
        var untilText = until == DateTime.MaxValue ? "-" : $"{until:yyyy-MM-dd HH:mm:ss} UTC";
        CommandManager.SendNormalText(this, messageOutput,
            $"  zoneGroup={schedule.ZoneGroupId} phase={phase} until={untilText} " +
            $"siege={schedule.StartSiegeHour:00}:{schedule.StartSiegeMin:00} " +
            $"weekday={schedule.StartSiegeWeekday} duration={schedule.SiegeDuration}");
    }
}
