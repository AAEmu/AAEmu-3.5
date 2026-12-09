using AAEmu.Game.Core.Managers;
using AAEmu.Game.Models.Game;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Utils.Scripts;

using System.Globalization;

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
        return "list|tax <zoneGroupId> <rate>|nationaltax <zoneGroupId> <rate>|" +
               "monument <zoneGroupId> <x> <y> <z>|collect <zoneGroupId>";
    }

    public string GetCommandHelpText()
    {
        return "Dominion territories. 'list' shows the persisted ownership and treasuries, " +
               "'tax' sets the property rate as an administrator, 'nationaltax' sets the national " +
               "rate as the owning nation's king, 'monument' places the national statue as the king, " +
               "and 'collect' pays the accumulated property tax to the owning expedition's leader.";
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

            case "nationaltax":
                if (args.Length < 3 || !ushort.TryParse(args[1], out var nationalZoneGroupId) ||
                    !int.TryParse(args[2], out var nationalRate))
                {
                    CommandManager.SendErrorText(this, messageOutput, "nationaltax <zoneGroupId> <rate>");
                    return;
                }

                switch (DominionManager.Instance.SetNationalTaxRate(character, nationalZoneGroupId, nationalRate))
                {
                    case DominionNationalTaxChangeResult.Success:
                        CommandManager.SendNormalText(this, messageOutput,
                            $"Zone group {nationalZoneGroupId} national tax rate set to {nationalRate}");
                        break;
                    case DominionNationalTaxChangeResult.InvalidRate:
                        CommandManager.SendErrorText(this, messageOutput, "The national rate must be 0..1000.");
                        break;
                    case DominionNationalTaxChangeResult.ChangeLater:
                        CommandManager.SendErrorText(this, messageOutput, "The national rate can change once per day.");
                        break;
                    case DominionNationalTaxChangeResult.NotFound:
                        CommandManager.SendErrorText(this, messageOutput,
                            $"No territory for zone group {nationalZoneGroupId}");
                        break;
                    case DominionNationalTaxChangeResult.NotOwner:
                        CommandManager.SendErrorText(this, messageOutput,
                            "Only the king of the nation owning the territory may change its national rate.");
                        break;
                }

                break;

            case "monument":
                if (args.Length < 5 || !ushort.TryParse(args[1], out var monumentZoneGroupId) ||
                    !float.TryParse(args[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var monumentX) ||
                    !float.TryParse(args[3], NumberStyles.Float, CultureInfo.InvariantCulture, out var monumentY) ||
                    !float.TryParse(args[4], NumberStyles.Float, CultureInfo.InvariantCulture, out var monumentZ))
                {
                    CommandManager.SendErrorText(this, messageOutput, "monument <zoneGroupId> <x> <y> <z>");
                    return;
                }

                switch (DominionManager.Instance.PlaceNationalMonument(character, monumentZoneGroupId,
                            monumentX, monumentY, monumentZ))
                {
                    case DominionMonumentResult.Success:
                        CommandManager.SendNormalText(this, messageOutput,
                            $"National monument placed for zone group {monumentZoneGroupId}.");
                        break;
                    case DominionMonumentResult.NoPermission:
                        CommandManager.SendErrorText(this, messageOutput,
                            "Only the king of the nation owning the territory may place the monument.");
                        break;
                    case DominionMonumentResult.NotFound:
                        CommandManager.SendErrorText(this, messageOutput,
                            $"No territory for zone group {monumentZoneGroupId}");
                        break;
                    case DominionMonumentResult.AlreadyExists:
                        CommandManager.SendErrorText(this, messageOutput,
                            "This territory already has a national monument.");
                        break;
                    case DominionMonumentResult.DuringSiege:
                        CommandManager.SendErrorText(this, messageOutput,
                            "A national monument cannot be placed during warmup or siege.");
                        break;
                    case DominionMonumentResult.OutOfRange:
                        CommandManager.SendErrorText(this, messageOutput,
                            "The placement point must be within 20 m and inside the same zone group.");
                        break;
                    case DominionMonumentResult.NoTemplate:
                        CommandManager.SendErrorText(this, messageOutput,
                            "The territory authors no monument doodad.");
                        break;
                    case DominionMonumentResult.Failed:
                        CommandManager.SendErrorText(this, messageOutput, "The monument could not be placed.");
                        break;
                }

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
