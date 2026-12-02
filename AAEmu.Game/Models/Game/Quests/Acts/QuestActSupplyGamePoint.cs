using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.Quests.Templates;
using AAEmu.Game.Models.StaticValues;

namespace AAEmu.Game.Models.Game.Quests.Acts;

internal sealed class QuestActSupplyGamePoint(QuestComponentTemplate parentComponent, GamePointKind kind)
    : QuestActTemplate(parentComponent)
{
    public int Point { get; set; }

    public override bool RunAct(Quest quest, QuestAct questAct, int currentObjectiveCount)
    {
        Logger.Debug($"{DetailType}({DetailId}).RunAct: Quest: {quest.TemplateId}, Owner {quest.Owner.Name} ({quest.Owner.Id}), Point {Point}");
        if (kind == GamePointKind.Contribution)
            quest.QuestRewardContributionPoint += Point;
        else if (quest.Owner is Character player)
            player.ChangeGamePoints(kind, Point);
        return true;
    }
}
