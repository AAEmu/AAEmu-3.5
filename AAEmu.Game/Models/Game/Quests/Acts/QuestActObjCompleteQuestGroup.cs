using AAEmu.Game.Core.Managers;
using AAEmu.Game.Models.Game.Quests.Templates;
using AAEmu.Game.Models.Game.Units;

namespace AAEmu.Game.Models.Game.Quests.Acts;

public class QuestActObjCompleteQuestGroup(QuestComponentTemplate parentComponent) : QuestActTemplate(parentComponent)
{
    public override bool CountsAsAnObjective => true;
    public uint QuestContextGroupId { get; set; }
    public bool AcceptWith { get; set; }
    public bool UseAlias { get; set; }
    public uint QuestActObjAliasId { get; set; }

    private int GetCompletedCount(Quest quest)
    {
        var count = 0;
        foreach (var questId in QuestManager.Instance.GetGroupQuestContexts(QuestContextGroupId))
        {
            if (quest.Owner.Quests.HasQuestCompleted(questId))
                count++;
        }
        return count;
    }

    private void UpdateObjective(Quest quest)
    {
        if (GetCompletedCount(quest) > 0)
            SetObjective(quest, 1);
    }

    public override bool RunAct(Quest quest, QuestAct questAct, int currentObjectiveCount)
    {
        Logger.Debug($"{QuestActTemplateName}({DetailId}).RunAct: Quest: {quest.TemplateId}, Owner {quest.Owner.Name} ({quest.Owner.Id}), QuestContextGroupId {QuestContextGroupId}, AcceptWith {AcceptWith}, Completed {GetCompletedCount(quest)}, Count {currentObjectiveCount}/{Count}");
        UpdateObjective(quest);
        return GetObjective(quest) >= Count;
    }

    public override void InitializeAction(Quest quest, QuestAct questAct)
    {
        base.InitializeAction(quest, questAct);
        UpdateObjective(quest);
        quest.Owner.Events.OnQuestComplete += questAct.OnQuestComplete;
    }

    public override void FinalizeAction(Quest quest, QuestAct questAct)
    {
        base.FinalizeAction(quest, questAct);
        quest.Owner.Events.OnQuestComplete -= questAct.OnQuestComplete;
    }

    public override void OnQuestComplete(QuestAct questAct, object sender, OnQuestCompleteArgs args)
    {
        if (questAct.Id != ActId)
            return;
        var quest = questAct.QuestComponent.Parent.Parent;
        if (!QuestManager.Instance.GetGroupQuestContexts(QuestContextGroupId).Contains(args.QuestId))
            return;
        UpdateObjective(quest);
        quest.RequestEvaluation();
    }
}
