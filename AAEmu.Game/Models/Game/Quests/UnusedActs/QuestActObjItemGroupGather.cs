using AAEmu.Game.Core.Managers;
using AAEmu.Game.Models.Game.Items.Actions;
using AAEmu.Game.Models.Game.Quests.Templates;
using AAEmu.Game.Models.Game.Units;

#pragma warning disable IDE0130 // Namespace does not match folder structure

namespace AAEmu.Game.Models.Game.Quests.Acts;

public class QuestActObjItemGroupGather(QuestComponentTemplate parentComponent) : QuestActTemplate(parentComponent)
{
    public override bool CountsAsAnObjective => true;
    public uint ItemGroupId { get; set; }
    public bool Cleanup { get; set; }
    public uint HighlightDoodadId { get; set; }
    public int HighlightDoodadPhase { get; set; }
    public bool UseAlias { get; set; }
    public uint QuestActObjAliasId { get; set; }
    public bool DropWhenDestroy { get; set; }
    public bool DestroyWhenDrop { get; set; }

    private int GetGroupItemsCount(Quest quest)
    {
        var count = 0;
        foreach (var itemId in QuestManager.Instance.GetGroupItems(ItemGroupId))
            count += quest.Owner.Inventory.GetItemsCount(itemId);
        return count;
    }

    public override bool RunAct(Quest quest, QuestAct questAct, int currentObjectiveCount)
    {
        Logger.Debug($"{QuestActTemplateName}({DetailId}).RunAct: Quest: {quest.TemplateId}, Owner {quest.Owner.Name} ({quest.Owner.Id}), ItemGroupId {ItemGroupId}, Count {currentObjectiveCount}/{Count}");
        SetObjective(quest, GetGroupItemsCount(quest));
        return GetObjective(quest) >= Count;
    }

    public override void InitializeAction(Quest quest, QuestAct questAct)
    {
        base.InitializeAction(quest, questAct);
        SetObjective(quest, GetGroupItemsCount(quest));
        quest.Owner.Events.OnItemGroupGather += questAct.OnItemGroupGather;
    }

    public override void FinalizeAction(Quest quest, QuestAct questAct)
    {
        base.FinalizeAction(quest, questAct);
        quest.Owner.Events.OnItemGroupGather -= questAct.OnItemGroupGather;
    }

    public override void OnItemGroupGather(QuestAct questAct, object sender, OnItemGroupGatherArgs args)
    {
        if (questAct.Id != ActId || args.ItemGroupId != ItemGroupId)
            return;

        var quest = questAct.QuestComponent.Parent.Parent;
        SetObjective(quest, GetGroupItemsCount(quest));
    }

    private void ConsumeGroupItems(Quest quest)
    {
        var remaining = Math.Min(GetObjective(quest), MaxObjective());
        if (remaining <= 0)
            return;

        foreach (var itemId in QuestManager.Instance.GetGroupItems(ItemGroupId))
        {
            if (remaining <= 0)
                break;
            var owned = quest.Owner.Inventory.GetItemsCount(itemId);
            var take = Math.Min(owned, remaining);
            if (take <= 0)
                continue;
            quest.Owner.Inventory.ConsumeItem(null, ItemTaskType.QuestRemoveSupplies, itemId, take, null);
            remaining -= take;
        }
    }

    public override void QuestCleanup(Quest quest)
    {
        base.QuestCleanup(quest);
        if (!Cleanup)
            return;
        ConsumeGroupItems(quest);
    }

    public override void QuestDropped(Quest quest)
    {
        base.QuestDropped(quest);
        if (!DestroyWhenDrop)
            return;
        ConsumeGroupItems(quest);
    }
}
