using AAEmu.Game.Models.Game.Quests.Templates;
using AAEmu.Game.Models.Game.Units;

namespace AAEmu.Game.Models.Game.Quests.Acts;

public class QuestActObjLaborPower(QuestComponentTemplate parentComponent) : QuestActTemplate(parentComponent)
{
    public override bool CountsAsAnObjective => true;
    public uint ActabilityGroupId { get; set; }
    public bool UseAlias { get; set; }
    public uint QuestActObjAliasId { get; set; }

    /// <summary>
    /// Checks if the player spent the required amount of labor power
    /// (optionally limited to a specific actability group)
    /// </summary>
    public override bool RunAct(Quest quest, QuestAct questAct, int currentObjectiveCount)
    {
        Logger.Debug($"{QuestActTemplateName}({DetailId}).RunAct: Quest: {quest.TemplateId}, Owner {quest.Owner.Name} ({quest.Owner.Id}), Labor {currentObjectiveCount}/{Count}, ActabilityGroupId {ActabilityGroupId}");
        return currentObjectiveCount >= Count;
    }

    public override void InitializeAction(Quest quest, QuestAct questAct)
    {
        base.InitializeAction(quest, questAct);
        quest.Owner.Events.OnLaborSpent += questAct.OnLaborSpent;
    }

    public override void FinalizeAction(Quest quest, QuestAct questAct)
    {
        quest.Owner.Events.OnLaborSpent -= questAct.OnLaborSpent;
        base.FinalizeAction(quest, questAct);
    }

    public override void OnLaborSpent(QuestAct questAct, object sender, OnLaborSpentArgs args)
    {
        if (questAct.Id != ActId)
            return;
        if (ActabilityGroupId != 0 && args.ActabilityId != ActabilityGroupId)
            return;

        var player = questAct.QuestComponent.Parent.Parent.Owner;
        Logger.Debug($"{QuestActTemplateName}({DetailId}).OnLaborSpent: Quest: {questAct.QuestComponent.Parent.Parent.TemplateId}, Owner {player.Name} ({player.Id}), Amount {args.Amount}, ActabilityId {args.ActabilityId}");
        AddObjective(questAct.QuestComponent.Parent.Parent, args.Amount);
    }
}
