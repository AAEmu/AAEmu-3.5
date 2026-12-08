using AAEmu.Game.Core.Managers;
using AAEmu.Game.Models.Game;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Utils.Scripts;

namespace AAEmu.Game.Scripts.Commands;

/// <summary>Dominion territory inspection and tax administration.</summary>
public class DominionCmd : ICommand
{
    public string[] CommandNames { get; set; } = ["dominion", "dom"];

    public void OnLoad()
    {
        CommandManager.Instance.Register(CommandNames, this);
    }

    public string GetCommandLineHelp()
    {
        return "list|tax <zoneGroupId> <rate>";
    }

    public string GetCommandHelpText()
    {
        return "Dominion territories. 'list' shows the persisted ownership, 'tax' sets the tax rate " +
               "of one territory as an administrator.";
    }

    public void Execute(Character character, string[] args, IMessageOutput messageOutput)
    {
        if (character == null)
            return;

        var action = args.Length > 0 ? args[0].ToLowerInvariant() : "list";
        switch (action)
        {
            case "list":
                var rows = DominionManager.Instance.Snapshot();
                CommandManager.SendNormalText(this, messageOutput, $"[Dominion] {rows.Count} territory(ies)");
                foreach (var row in rows)
                {
                    CommandManager.SendNormalText(this, messageOutput,
                        $"  zoneGroup={row.ZoneGroupId} expedition={row.OwnerExpeditionId} " +
                        $"towerHouse={row.TowerHouseId} tax={row.TaxRate} nationalTax={row.NationalTaxRate}");
                }

                break;

            case "tax":
                if (args.Length < 3 || !uint.TryParse(args[1], out var zoneGroupId) ||
                    !int.TryParse(args[2], out var rate))
                {
                    CommandManager.SendErrorText(this, messageOutput, "tax <zoneGroupId> <rate>");
                    return;
                }

                CommandManager.SendNormalText(this, messageOutput,
                    DominionManager.Instance.SetTaxRateAdmin(zoneGroupId, rate)
                        ? $"Zone group {zoneGroupId} tax rate set to {rate}"
                        : $"No territory for zone group {zoneGroupId}");
                break;

            default:
                CommandManager.SendErrorText(this, messageOutput, $"Unknown action '{action}'. {GetCommandLineHelp()}");
                break;
        }
    }
}
