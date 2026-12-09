using AAEmu.Game.Models.Game.Faction;
using AAEmu.Game.Models.StaticValues;

namespace AAEmu.Game.Core.Managers.World;

public interface IFactionManager : ILoadable
{
    IReadOnlyList<FactionRelation> Relations { get; }
    SystemFaction GetFaction(FactionsEnum id);
    void AddFaction(SystemFaction faction);
    IReadOnlyList<(FactionsEnum Other, RelationState State)> GetTemplateRelations(uint templateId);
    void AddRelation(FactionRelation relation);
    void SetRelation(FactionsEnum faction1, FactionsEnum faction2, RelationState state);
    void RemoveFaction(FactionsEnum id);
}
