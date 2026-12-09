using AAEmu.Game.Models.Game;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.Faction;
using AAEmu.Game.Models.Game.Nation;

namespace AAEmu.Game.Core.Managers;

public enum NationCreateResult
{
    Success,
    Disabled,
    NoExpedition,
    NotExpeditionOwner,
    AlreadyNation,
    InvalidName,
    NameExists,
    MemberLimit
}

public enum NationRenameResult
{
    Success,
    NotFound,
    NotOwner,
    InvalidName,
    NameExists
}

/// <summary>Player nations: persisted records, the dynamic faction view and the relation overlay.</summary>
public interface INationManager : ILoadable
{
    IReadOnlyCollection<Nation> All { get; }

    Nation GetNation(uint id);

    Nation GetNationForExpedition(uint expeditionId);

    Nation GetNationForCharacter(Character character);

    NationCreateResult CreateNation(Character founder, string name);

    NationRenameResult RenameNation(Character character, string name);

    /// <summary>Sets the nation title/content shown in the nation info window (owner only).</summary>
    bool SetNationInfo(Character character, string title, string content);

    /// <summary>One line per nation for the member-count list packet.</summary>
    IReadOnlyList<(Nation Nation, int Members, int MaxMembers)> MemberCounts();

    /// <summary>Changes one overlay row; <paramref name="minutes"/> &gt; 0 schedules a return to neutral.</summary>
    bool SetRelation(uint nationId, uint otherFactionId, RelationState state, int minutes);

    int MaxMembersForDominions(int dominionCount);
}
