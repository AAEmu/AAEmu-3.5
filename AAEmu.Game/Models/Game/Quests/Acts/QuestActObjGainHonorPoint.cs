using AAEmu.Game.Models.Game.Quests.Templates;
using AAEmu.Game.Models.Game.Units;

namespace AAEmu.Game.Models.Game.Quests.Acts;

public class QuestActObjGainHonorPoint(QuestComponentTemplate parentComponent) : QuestActTemplate(parentComponent)
{
    public override bool CountsAsAnObjective => true;

    /// <summary>
    /// Checks if the player gained the required amount of honor points
    /// </summary>
    public override bool RunAct(Quest quest, QuestAct questAct, int currentObjectiveCount)
    {
        Logger.Debug($"{QuestActTemplateName}({DetailId}).RunAct: Quest: {quest.TemplateId}, Owner {quest.Owner.Name} ({quest.Owner.Id}), Honor {currentObjectiveCount}/{Count}");
        return currentObjectiveCount >= Count;
    }

    public override void InitializeAction(Quest quest, QuestAct questAct)
    {
        base.InitializeAction(quest, questAct);
        quest.Owner.Events.OnGainHonorPoint += questAct.OnGainHonorPoint;
    }

    public override void FinalizeAction(Quest quest, QuestAct questAct)
    {
        quest.Owner.Events.OnGainHonorPoint -= questAct.OnGainHonorPoint;
        base.FinalizeAction(quest, questAct);
    }

    public override void OnGainHonorPoint(QuestAct questAct, object sender, OnGainHonorPointArgs args)
    {
        if (questAct.Id != ActId)
            return;

        var player = questAct.QuestComponent.Parent.Parent.Owner;
        Logger.Debug($"{QuestActTemplateName}({DetailId}).OnGainHonorPoint: Quest: {questAct.QuestComponent.Parent.Parent.TemplateId}, Owner {player.Name} ({player.Id}), Point {args.Point}");
        AddObjective(questAct.QuestComponent.Parent.Parent, args.Point);
    }
}
