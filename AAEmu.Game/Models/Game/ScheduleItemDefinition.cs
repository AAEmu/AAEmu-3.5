namespace AAEmu.Game.Models.Game;

/// <summary>
/// One authored <c>schedule_items</c> row: an event timer that pays an item after a term of
/// online time.
/// </summary>
public class ScheduleItemDefinition
{
    public uint Id { get; init; }

    /// <summary>Audience: 1 = every character, 2 = PC bang, 3 = premium, 5 = other.</summary>
    public int KindId { get; init; }

    public int KindValue { get; init; }

    /// <summary>Online minutes needed for one receipt.</summary>
    public int GiveTermMinutes { get; init; }

    /// <summary>How many receipts the row can pay.</summary>
    public int GiveMax { get; init; }

    public uint ItemId { get; init; }
    public int ItemCount { get; init; }
    public bool ActiveTake { get; init; }
    public bool OnAir { get; init; }
    public uint AutoTakeDelay { get; init; }
    public string Name { get; init; } = string.Empty;
    public string MailTitle { get; init; } = string.Empty;
    public string MailBody { get; init; } = string.Empty;
    public DateTime? StartUtc { get; init; }
    public DateTime? EndUtc { get; init; }

    /// <summary>Seconds of online time needed for one receipt.</summary>
    public int TermSeconds => ScheduleItemRules.TermSeconds(GiveTermMinutes);

    /// <summary>Whether the row is enabled and the current UTC instant is inside its window.</summary>
    public bool IsOpenAt(DateTime nowUtc) =>
        OnAir &&
        (StartUtc == null || nowUtc >= StartUtc.Value) &&
        (EndUtc == null || nowUtc < EndUtc.Value);
}
