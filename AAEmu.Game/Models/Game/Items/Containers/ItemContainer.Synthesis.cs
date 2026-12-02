using AAEmu.Game.Core.Network.Game;
using AAEmu.Game.Core.Packets.G2C;
using AAEmu.Game.GameData;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.Items.Actions;

namespace AAEmu.Game.Models.Game.Items.Containers;

public partial class ItemContainer
{
    internal ErrorMessageType EvolveEquipment(Character owner, ulong targetId, ulong firstId, ulong secondId)
    {
        if (targetId == firstId || targetId == secondId || firstId == secondId)
            return ErrorMessageType.BagInvalidItem;

        EquipItem target;
        byte beforeGrade;
        ItemGameData.SynthesisPlan plan;
        List<(int Slot, ItemGameData.SynthesisAttribute Attribute)> added;
        List<ItemTask> tasks = [];
        List<ItemTask> payment = [];
        List<(Item Item, int Count)> consumed;
        List<(Item Item, byte PreviousSlot, GamePacket ExpirationSync)> removed = [];
        lock (_consumeLock)
        {
            var equipment = owner.Inventory.Equipment;
            target = (GetOwnedBagItem(owner.Id, targetId) ?? equipment?.GetItemByItemId(targetId)) as EquipItem;
            if (target is not { Count: 1 } ||
                (!IsCurrentBagSlot(target) && (equipment == null || target.OwnerId != owner.Id ||
                    target.HoldingContainer != equipment || !ReferenceEquals(equipment.GetItemBySlot(target.Slot), target))))
                return ErrorMessageType.BagInvalidItem;

            var first = GetOwnedBagItem(owner.Id, firstId);
            var second = GetOwnedBagItem(owner.Id, secondId);
            if (!IsSynthesisMaterial(first) || !IsSynthesisMaterial(second))
                return ErrorMessageType.BagInvalidItem;

            var synthesis = ItemGameData.Instance;
            if (!synthesis.TryPlanSynthesis(target, first, second, out plan))
                return ErrorMessageType.BagInvalidItem;
            if (owner.Money < plan.Copper)
                return ErrorMessageType.NotEnoughMoney;
            if (!synthesis.TryPickSynthesisAttributes(target, plan, out added))
                return ErrorMessageType.BagInvalidItem;
            if (plan.Copper > 0 && !owner.TryChangeMoney(SlotType.Inventory, SlotType.None, plan.Copper, payment))
                return ErrorMessageType.NotEnoughMoney;

            beforeGrade = target.Grade;
            target.Grade = plan.Grade;
            target.RemainingExperience = plan.Experience;
            foreach (var (slot, attribute) in added)
                target.EvolvedAttributeGroupIds[slot] = attribute.GroupId;

            if (target.Grade != beforeGrade)
                tasks.Add(new ItemGradeChange(target));
            tasks.Add(new ItemUpdate(target));
            consumed = [(first, 1), (second, 1)];
            foreach (var (material, _) in consumed)
                RemoveCommittedBagItem(material, new ItemRemove(material), tasks, removed);
            tasks.AddRange(payment);
            UpdateFreeSlotCount();
        }

        NotifyBagConsumption(owner, consumed, removed);
        owner.SendPacket(new SCItemTaskSuccessPacket(ItemTaskType.Evolving, tasks, []));
        owner.SendPacket(new SCItemEvolvingPacket(target.Id, beforeGrade, plan.Grade, added));
        if (target.SlotType == SlotType.Equipment)
        {
            if (plan.Grade != beforeGrade)
                owner.UpdateGearBonuses(target, null);
            else if (target.EvolvedAttributeGroupIds.ContainsAnyExcept(0u))
                owner.RebuildGearBonuses();
        }
        return ErrorMessageType.NoErrorMessage;

        bool IsSynthesisMaterial(Item item) =>
            item is { Count: 1 } && IsCurrentBagSlot(item) && !item.HasFlag(ItemFlag.Secure) && item.CanDestroy();
    }
}
