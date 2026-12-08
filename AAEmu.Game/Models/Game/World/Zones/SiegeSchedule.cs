namespace AAEmu.Game.Models.Game.World.Zones;

/// <summary>
/// Weekly siege schedule of one territory (<c>siege_zones</c> in <c>compact.sqlite3</c>).
/// </summary>
/// <remarks>
/// Weekdays use the native numbering with Sunday = 0, matching <c>DayOfWeek</c> and the
/// <c>siege_plans</c> week starts. The 3.5 data has four territories (zone groups 33, 34, 43,
/// 44) with the same pattern: auction on Tuesday, declare on Thursday, warmup and siege on
/// Saturday.
/// </remarks>
public class SiegeSchedule
{
    public uint ZoneGroupId { get; set; }

    public uint DeclareItemId { get; set; }
    public uint DefenseMerchantId { get; set; }
    public uint DefenseTicketId { get; set; }
    public uint DominionMerchantId { get; set; }
    public uint MonumentDoodadId { get; set; }
    public uint OffenseMerchantId { get; set; }
    public uint OffenseTicketId { get; set; }

    public int OpenDurationHours { get; set; }
    public int OpenHour { get; set; }
    public int OpenWeekday { get; set; }

    public int PayHour { get; set; }
    public int PayMin { get; set; }
    public int PayWeekday { get; set; }
    public List<(uint ItemId, int Count)> PayItems { get; set; } = [];

    public int ReinforceDefenseDelayMins { get; set; }
    public int SiegeDays { get; set; }
    public int SiegeHours { get; set; }
    public int SiegeMins { get; set; }

    public int StartAuctionHour { get; set; }
    public int StartAuctionMin { get; set; }
    public int StartAuctionWeekday { get; set; }

    public int StartDeclareHour { get; set; }
    public int StartDeclareMin { get; set; }
    public int StartDeclareWeekday { get; set; }

    public int StartSiegeHour { get; set; }
    public int StartSiegeMin { get; set; }
    public int StartSiegeWeekday { get; set; }

    public int StartWarmupHour { get; set; }
    public int StartWarmupMin { get; set; }
    public int StartWarmupWeekday { get; set; }

    public TimeSpan SiegeDuration => new(SiegeDays, SiegeHours, SiegeMins, 0);

    /// <summary>Loads the pay items from the five authored pairs.</summary>
    public void SetPayItem(int index, uint itemId, int count)
    {
        while (PayItems.Count <= index)
        {
            PayItems.Add((0, 0));
        }

        PayItems[index] = (itemId, count);
    }
}
