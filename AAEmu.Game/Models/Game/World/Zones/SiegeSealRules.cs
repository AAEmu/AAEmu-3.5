namespace AAEmu.Game.Models.Game.World.Zones;

/// <summary>
/// Rules for the siege participant seals named by <c>siege_zones</c>.
/// </summary>
/// <remarks>
/// The Guardian Seal is the authored defense ticket and the Marching Seal the offense ticket.
/// The reference server hands the matching item to an accepted roster entry and takes it back
/// once the cycle no longer entitles the member; that purpose is inferred from period sources,
/// the item ids themselves are authored 3.5 data.
/// </remarks>
public static class SiegeSealRules
{
    /// <summary>The seal item of one side, or 0 when the schedule names none.</summary>
    public static uint SealItemId(SiegeSchedule schedule, bool defense) =>
        schedule == null ? 0 : defense ? schedule.DefenseTicketId : schedule.OffenseTicketId;

    /// <summary>
    /// A roster entry keeps its seal only while the character still belongs to the expedition
    /// that enlisted it.
    /// </summary>
    public static bool IsEntitled(uint participantExpeditionId, uint currentExpeditionId) =>
        currentExpeditionId != 0 && participantExpeditionId == currentExpeditionId;
}
