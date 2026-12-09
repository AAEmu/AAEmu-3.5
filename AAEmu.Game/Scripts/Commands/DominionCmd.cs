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
        return "list|tax <zoneGroupId> <rate>|collect <zoneGroupId>";
    }

    public string GetCommandHelpText()
    {
        return "Dominion territories. 'list' shows the persisted ownership and treasuries, " +
               "'tax' sets the tax rate of one territory as an administrator, and 'collect' " +
               "pays the accumulated property tax to the owning expedition's leader.";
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
                        $"towerHouse={row.TowerHouseId} tax={row.TaxRate} nationalTax={row.NationalTaxRate} " +
                        $"houseTax={row.HouseTaxMoney} huntTax={row.HuntTaxMoney} peaceTax={row.PeaceTaxMoney}");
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

            case "collect":
                if (args.Length < 2 || !ushort.TryParse(args[1], out var collectZoneGroupId))
                {
                    CommandManager.SendErrorText(this, messageOutput, "collect <zoneGroupId>");
                    return;
                }

                switch (DominionManager.Instance.CollectPropertyTax(character, collectZoneGroupId))
                {
                    case DominionCollectResult.Success:
                        CommandManager.SendNormalText(this, messageOutput,
                            $"Collected the property tax of zone group {collectZoneGroupId} by mail.");
                        break;
                    case DominionCollectResult.NotFound:
                        CommandManager.SendErrorText(this, messageOutput,
                            $"No territory for zone group {collectZoneGroupId}");
                        break;
                    case DominionCollectResult.NotOwner:
                        CommandManager.SendErrorText(this, messageOutput,
                            "Only the owning expedition's leader may collect the property tax.");
                        break;
                    case DominionCollectResult.NothingToCollect:
                        CommandManager.SendNormalText(this, messageOutput,
                            $"The property treasury of zone group {collectZoneGroupId} is empty.");
                        break;
                    case DominionCollectResult.MailFailed:
                        CommandManager.SendErrorText(this, messageOutput,
                            "The balance receipt could not be sent; the treasury was not cleared.");
                        break;
                }

                break;

            default:
                CommandManager.SendErrorText(this, messageOutput, $"Unknown action '{action}'. {GetCommandLineHelp()}");
                break;
        }
    }
}
