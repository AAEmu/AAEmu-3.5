using AAEmu.Game.Core.Managers;
using AAEmu.Game.Models.Game.NPChar;
using AAEmu.Game.Models.Game.Quests.Static;
using AAEmu.Game.Models.Game.Quests.Templates;
using AAEmu.Game.Models.Game.Units;

namespace AAEmu.Game.Models.Game.Quests.Acts;

public class QuestActConReportNpcGroup(QuestComponentTemplate parentComponent) : QuestActTemplate(parentComponent)
{
    public uint QuestMonsterGroupId { get; set; }
    public bool UseAlias { get; set; }
    public uint QuestActObjAliasId { get; set; }

    public override bool RunAct(Quest quest, QuestAct questAct, int currentObjectiveCount)
    {
        Logger.Debug($"{QuestActTemplateName}({DetailId}).RunAct: Quest: {quest.TemplateId}, Owner {quest.Owner.Name} ({quest.Owner.Id}), QuestMonsterGroupId {QuestMonsterGroupId}");
        return questAct.OverrideObjectiveCompleted ||
               (quest.Owner.CurrentTarget is Npc npc &&
                QuestManager.Instance.CheckGroupNpc(QuestMonsterGroupId, npc.TemplateId));
    }

    public override void InitializeQuest(Quest quest, QuestAct questAct)
    {
        base.InitializeQuest(quest, questAct);
        quest.Owner.Events.OnReportNpc += questAct.OnReportNpc;
    }

    public override void FinalizeQuest(Quest quest, QuestAct questAct)
    {
        quest.Owner.Events.OnReportNpc -= questAct.OnReportNpc;
        base.FinalizeQuest(quest, questAct);
    }

    public override void OnReportNpc(QuestAct questAct, object sender, OnReportNpcArgs args)
    {
        if (questAct.Id != ActId || !QuestManager.Instance.CheckGroupNpc(QuestMonsterGroupId, args.NpcId))
            return;

        var minimumProgress = questAct.Template.ParentComponent.ParentQuestTemplate.LetItDone
            ? QuestObjectiveStatus.CanEarlyComplete
            : QuestObjectiveStatus.QuestComplete;
        var quest = questAct.QuestComponent.Parent.Parent;
        var isReady = quest.GetQuestObjectiveStatus() >= minimumProgress;
        Logger.Debug($"QuestActConReportNpcGroup({DetailId}).OnReportNpc: Quest: {quest.TemplateId}, Owner {quest.Owner.Name} ({quest.Owner.Id}), NpcId {args.NpcId}, Selected {args.Selected}, isReady {isReady}");
        if (!isReady)
            return;

        quest.SelectedRewardIndex = args.Selected;
        questAct.OverrideObjectiveCompleted = true;
        if (quest.Step <= QuestComponentKind.Progress)
            quest.Step = QuestComponentKind.Ready;
        questAct.RequestEvaluation();
    }
}
