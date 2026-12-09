namespace AAEmu.Game.Models.Game.DoodadObj;

/// <summary>Occupancy rules of doodad attachments.</summary>
public static class DoodadOccupancyRules
{
    /// <summary>
    /// Effective seat count of an attachment. A <c>once_one_man</c> doodad is single-user even
    /// when its attachment authors more seats (<c>once_one_interaction</c> alone is not
    /// enforced; it is set on exits, bind records, buff tables and boxes).
    /// </summary>
    public static int EffectiveSpace(bool onceOneMan, int authoredSpace) =>
        onceOneMan ? 1 : Math.Max(1, authoredSpace);
}
