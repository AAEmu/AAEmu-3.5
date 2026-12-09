namespace AAEmu.Game.Models.Game.DoodadObj;

/// <summary>Occupancy rules of doodad attachments and timed interactions.</summary>
public static class DoodadOccupancyRules
{
    /// <summary>Func kinds that never hold a <c>once_one_man</c> doodad.</summary>
    private static readonly HashSet<string> NonHoldingFuncs = new(StringComparer.Ordinal)
    {
        "DoodadFuncExitIndun",
        "DoodadFuncBinding",
        "DoodadFuncBuff",
        "DoodadFuncFeast",
        "DoodadFuncInsertCounter",
        "DoodadFuncRecoverItem",
        "DoodadFuncLootItem",
        "DoodadFuncFakeUse",
        "DoodadFuncPurchase",
        "DoodadFuncSkillHit"
    };

    /// <summary>
    /// Effective seat count of an attachment. A <c>once_one_man</c> doodad is single-user even
    /// when its attachment authors more seats (<c>once_one_interaction</c> alone is not
    /// enforced; it is set on exits, bind records, buff tables and boxes).
    /// </summary>
    public static int EffectiveSpace(bool onceOneMan, int authoredSpace) =>
        onceOneMan ? 1 : Math.Max(1, authoredSpace);

    /// <summary>
    /// Whether a timed interaction with this func holds a <c>once_one_man</c> doodad. Instant
    /// interaction kinds (loot, fake use, purchase, skill hits) never take an occupancy.
    /// </summary>
    public static bool IsHoldableFunc(string funcType) =>
        !string.IsNullOrEmpty(funcType) && !NonHoldingFuncs.Contains(funcType);
}

