using AAEmu.Game.Models.Game.Faction;

namespace AAEmu.Game.Models.Game.Nation;

/// <summary>One persisted player nation (a top-level user faction).</summary>
public class Nation
{
    public uint Id { get; set; }
    public uint ExpeditionId { get; set; }
    public uint OwnerCharacterId { get; set; }
    public string OwnerName { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Content { get; set; } = string.Empty;
    public long CreatedAt { get; set; }
    public bool AllowChangeName { get; set; }

    /// <summary>The relation overlay. A row is also mirrored into <see cref="SystemFaction.Relations"/>.</summary>
    public List<NationRelationRow> Relations { get; } = [];
}

/// <summary>One <c>nation_relations</c> overlay row.</summary>
public class NationRelationRow
{
    public uint OtherFactionId { get; set; }
    public RelationState State { get; set; }
    public long ExpireAt { get; set; }
    public byte NextState { get; set; }
}
