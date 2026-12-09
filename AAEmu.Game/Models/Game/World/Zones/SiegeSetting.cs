namespace AAEmu.Game.Models.Game.World.Zones;

/// <summary>
/// Authored defender roster row of <c>siege_settings</c>, keyed by the number of dominions
/// the defending expedition holds.
/// </summary>
/// <remarks>
/// The 3.5 data ships eleven rows (0..10): 50/0 without a castle, 40/10 with one or more.
/// The row meaning is inferred from the reference server; the values are authored content.
/// </remarks>
public class SiegeSetting
{
    public uint TotalCastles { get; set; }
    public uint NumDefenders { get; set; }
    public uint NumReinforcements { get; set; }
}
