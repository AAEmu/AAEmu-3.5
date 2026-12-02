using AAEmu.Game.Core.Network.Game;
using AAEmu.Game.Core.Packets.G2C;
using AAEmu.Game.GameData;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.Items.Actions;

namespace AAEmu.Game.Models.Game.Items.Containers;

public partial class ItemContainer
{
    internal ErrorMessageType CheckSocketing(Character owner, ulong targetId, Item material, out EquipItem target)
    {
        lock (_consumeLock)
        {
            target = GetOwnedEquipmentTarget(owner, targetId);
            return GetSocketingPlan(owner, target, material, out _, out _);
        }
    }

    internal ErrorMessageType SocketEquipment(Character owner, EquipItem target, Item material, out Action notify)
    {
        notify = null;
        List<ItemTask> tasks = [];
        List<ItemTask> reagents = [];
        List<(Item Item, byte PreviousSlot, GamePacket ExpirationSync)> removed = [];
        lock (_consumeLock)
        {
            if (target == null || !ReferenceEquals(GetOwnedEquipmentTarget(owner, target.Id), target))
                return ErrorMessageType.BagInvalidItem;

            var result = GetSocketingPlan(owner, target, material, out var slot, out var copper);
            if (result != ErrorMessageType.NoErrorMessage)
                return result;

            tasks.Add(new ItemUpdate(target));
            if (!owner.TryChangeMoney(SlotType.Inventory, SlotType.None, copper, tasks))
                return ErrorMessageType.NotEnoughMoney;

            target.SocketGemIds[slot] = material.TemplateId;
            target.IsDirty = true;
            if (material.Count == 1)
            {
                RemoveCommittedBagItem(material, new ItemRemove(material), reagents, removed);
                UpdateFreeSlotCount();
            }
            else
            {
                material.Count--;
                reagents.Add(new ItemCountUpdate(material, -1));
            }
        }

        notify = () =>
        {
            NotifyBagConsumption(owner, [(material, 1)], removed);
            owner.SendPacket(new SCItemTaskSuccessPacket(ItemTaskType.SkillReagents, reagents, []));
            owner.SendPacket(new SCItemTaskSuccessPacket(ItemTaskType.Socketing, tasks, []));
            owner.SendPacket(new SCItemSocketingLunagemResultPacket(1, target.Id, material.TemplateId, true));
            if (ReferenceEquals(target.HoldingContainer, owner.Equipment))
                owner.RebuildGearBonuses();
        };
        return ErrorMessageType.NoErrorMessage;
    }

    private ErrorMessageType GetSocketingPlan(Character owner, EquipItem target, Item material, out int slot, out int copper)
    {
        slot = -1;
        copper = 0;
        if (target == null || !IsCurrentBagSlot(material) || material.OwnerId != owner.Id || target.Id == material.Id ||
            material.HasFlag(ItemFlag.Secure) ||
            !IsSkillReagent(material, ItemGameData.OrdinarySocketingSkillId))
            return ErrorMessageType.BagInvalidItem;

        var result = ItemGameData.Instance.GetDeterministicSocketingPlan(target, material, out slot, out copper);
        return result == ErrorMessageType.NoErrorMessage && owner.Money < copper ? ErrorMessageType.NotEnoughMoney : result;
    }
}
