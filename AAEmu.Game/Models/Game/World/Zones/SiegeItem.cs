namespace AAEmu.Game.Models.Game.World.Zones;

/// <summary>
/// One authored <c>siege_items</c> row: which situations allow using the item.
/// </summary>
/// <remarks>
/// A <c>true</c> flag means "allowed in that situation". The flags and the usage text are 3.5
/// data; mapping them onto the weekly period and the siege/HQ circles follows the reference
/// server.
/// </remarks>
public class SiegeItem
{
    public uint ItemId { get; set; }

    public bool DuringDeclare { get; set; }
    public bool DuringNoDominion { get; set; }
    public bool DuringPeace { get; set; }

    public bool OutsideSiegeZone { get; set; }

    public bool OutsideSiegeAreaDuringWarmup { get; set; }
    public bool OutsideSiegeAreaDuringSiege { get; set; }

    public bool SiegeCircleDuringWarmup { get; set; }
    public bool SiegeCircleDuringSiege { get; set; }

    public bool OffenseHqDuringWarmup { get; set; }
    public bool OffenseHqDuringSiege { get; set; }

    public bool DefenseHqDuringWarmup { get; set; }
    public bool DefenseHqDuringSiege { get; set; }

    /// <summary>The localized refusal text shipped with the row.</summary>
    public string Usage { get; set; } = string.Empty;
}
