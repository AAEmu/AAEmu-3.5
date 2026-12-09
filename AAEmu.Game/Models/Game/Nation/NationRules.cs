using System.Text.RegularExpressions;

namespace AAEmu.Game.Models.Game.Nation;

/// <summary>One row of <c>nation_member_limits</c>.</summary>
public class NationMemberLimit
{
    public uint Id { get; init; }
    public int DominionCount { get; init; }
    public int MemberCount { get; init; }
}

/// <summary>The authored <c>nation_relations</c> timings and costs.</summary>
public class NationRelationConfig
{
    public uint Id { get; init; }
    public int DefaultMemberCount { get; init; }
    public uint ItemId { get; init; }
    public int ItemCount { get; init; }
    public int PerMemberCount { get; init; }
    public int PerMemberItemAdd { get; init; }
    public int RejectChargePercent { get; init; }

    public int RequestStartWeek { get; init; }
    public int RequestStartHour { get; init; }
    public int RequestStartMinute { get; init; }
    public int RequestEndWeek { get; init; }
    public int RequestEndHour { get; init; }
    public int RequestEndMinute { get; init; }

    public int VoteStartWeek { get; init; }
    public int VoteStartHour { get; init; }
    public int VoteStartMinute { get; init; }
    public int VoteEndWeek { get; init; }
    public int VoteEndHour { get; init; }
    public int VoteEndMinute { get; init; }

    public int HostileStartWeek { get; init; }
    public int HostileStartHour { get; init; }
    public int HostileStartMinute { get; init; }
    public int HostileEndWeek { get; init; }
    public int HostileEndHour { get; init; }
    public int HostileEndMinute { get; init; }

    public uint HousingPack1Id { get; init; }
    public uint HousingPack2Id { get; init; }
    public uint HousingPack3Id { get; init; }
    public uint HousingPack4Id { get; init; }
    public uint HousingPack5Id { get; init; }
}

/// <summary>Pure nation rules used by the manager and the tests.</summary>
public static class NationRules
{
    public const int MaxNameLength = 32;

    public static bool IsValidName(string name, Regex nameRegex)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > MaxNameLength)
            return false;

        return nameRegex?.IsMatch(name) ?? true;
    }

    /// <summary>
    /// The member cap for a nation holding <paramref name="dominionCount"/> territories. Uses the
    /// exact authored row, then the highest row below the count; falls back to the smallest row.
    /// </summary>
    public static int MaxMembersForDominions(IReadOnlyList<NationMemberLimit> limits, int dominionCount)
    {
        if (limits == null || limits.Count == 0)
            return 0;

        var ordered = limits.OrderBy(limit => limit.DominionCount).ToList();
        var exact = ordered.FirstOrDefault(limit => limit.DominionCount == dominionCount);
        if (exact != null)
            return exact.MemberCount;

        var below = ordered.LastOrDefault(limit => limit.DominionCount <= dominionCount);
        return (below ?? ordered[0]).MemberCount;
    }
}
