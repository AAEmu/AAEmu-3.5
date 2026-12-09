namespace AAEmu.Game.Models.Game.World.Zones;

/// <summary>The world situation of one item use, independent of any lookup.</summary>
public readonly record struct SiegeItemSituation(
    bool OutsideSiegeZone,
    byte Period,
    bool InsideSiegeArea,
    bool InsideOffenseHq,
    bool InsideDefenseHq);

/// <summary>
/// The <c>siege_items</c> usage gate. A missing row never refuses the item.
/// </summary>
public static class SiegeItemRules
{
    /// <summary>True when the authored row allows the item in this situation.</summary>
    public static bool Allows(SiegeItem item, SiegeItemSituation situation)
    {
        if (item == null)
            return true;

        if (situation.OutsideSiegeZone)
            return item.OutsideSiegeZone;

        return situation.Period switch
        {
            0 => item.DuringNoDominion,
            2 => item.DuringDeclare,
            5 => item.DuringPeace,
            3 or 4 => AllowsInSiegeArea(item, situation, situation.Period == 3),
            // The auction period has no authored flag: no evidence for a rule, so it passes.
            _ => true
        };
    }

    private static bool AllowsInSiegeArea(SiegeItem item, SiegeItemSituation situation, bool warmup)
    {
        if (!situation.InsideSiegeArea)
        {
            return warmup
                ? item.OutsideSiegeAreaDuringWarmup
                : item.OutsideSiegeAreaDuringSiege;
        }

        return (warmup ? item.SiegeCircleDuringWarmup : item.SiegeCircleDuringSiege)
               || (situation.InsideOffenseHq &&
                   (warmup ? item.OffenseHqDuringWarmup : item.OffenseHqDuringSiege))
               || (situation.InsideDefenseHq &&
                   (warmup ? item.DefenseHqDuringWarmup : item.DefenseHqDuringSiege));
    }
}
