using AAEmu.Commons.Exceptions;
using AAEmu.Game.Core.Managers;
using AAEmu.Game.Core.Managers.Id;
using AAEmu.Game.Core.Managers.World;
using AAEmu.Game.Core.Network.Game;
using AAEmu.Game.Core.Packets.G2C;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.Items.Actions;
using AAEmu.Game.Models.Game.Items.Templates;
using AAEmu.Game.Models.Game.Skills;
using AAEmu.Game.Models.Game.Units;

using NLog;

namespace AAEmu.Game.Models.Game.Items.Containers;

public partial class ItemContainer
{
    protected static Logger Logger { get; } = LogManager.GetCurrentClassLogger();

    private readonly Lock _consumeLock = new();
    internal Lock InventoryMutationGate => _consumeLock;
    private int _containerSize;
    private int _freeSlotCount;
    private ICharacter _owner;
    private uint _ownerId;
    public bool IsDirty { get; set; }
    private readonly SlotType _containerType;
    private ulong _containerId;

    public Unit ParentUnit { get; set; }

    public ICharacter Owner
    {
        get
        {
            if (_owner == null && _ownerId > 0)
            {
                _owner = WorldManager.Instance.GetCharacterById(_ownerId);
            }

            return _owner;
        }
        set
        {
            _owner = value;
            if (value?.Id != _ownerId)
            {
                _ownerId = value?.Id ?? 0;
                IsDirty = true;
            }
        }
    }

    public uint OwnerId
    {
        get => _owner?.Id ?? _ownerId;
        private init
        {
            if (value != _ownerId)
            {
                _ownerId = value;
                IsDirty = true;
            }

            _owner = null; // this will make it so that it will try to fetch on the next query
        }
    }

    public uint MateId { get; set; }

    public SlotType ContainerType
    {
        get => _containerType;
        private init
        {
            if (value != _containerType)
            {
                _containerType = value;
                IsDirty = true;
            }
        }
    }

    public ulong ContainerId
    {
        get => _containerId;
        set
        {
            if (value != _containerId)
            {
                _containerId = value;
                IsDirty = true;
            }
        }
    }

    public List<Item> Items { get; set; }

    private bool PartOfPlayerInventory =>
        ContainerType switch
        {
            SlotType.None => false,
            SlotType.Equipment => true,
            SlotType.Inventory => true,
            SlotType.Bank => true,
            SlotType.Trade => true,
            SlotType.Mail => false,
            SlotType.System => false,
            SlotType.EquipmentMate => false,
            SlotType.Auction => false,
            _ => throw new ArgumentOutOfRangeException()
        };

    public int ContainerSize
    {
        get => _containerSize;
        set
        {
            if (value != _containerSize)
            {
                _containerSize = value;
                IsDirty = true;
            }

            UpdateFreeSlotCount();
        }
    }

    public int FreeSlotCount => _freeSlotCount;

    protected ItemContainer()
    {
        // Only relevant for inheritance
        Owner = null;
        ContainerType = SlotType.None;
        Items = [];
        ContainerSize = 0;
    }

    /// <summary>
    /// Creates a Container
    /// </summary>
    /// <param name="ownerId">Player Id for this container</param>
    /// <param name="containerType"></param>
    /// <param name="createWithNewId"></param>
    /// <param name="parentUnit">Parent that will actually hold this container (can be different from Owner)</param>
    public ItemContainer(uint ownerId, SlotType containerType, bool createWithNewId, Unit parentUnit)
    {
        OwnerId = ownerId;
        ContainerType = containerType;
        ParentUnit = parentUnit;
        Items = [];
        ContainerSize = -1; // Unlimited
        if (createWithNewId)
        {
            ContainerId = ContainerIdManager.Instance.GetNextId();
        }
    }

    public void ReNumberSlots(bool reverse = false)
    {
        for (var c = 0; c < Items.Count; c++)
        {
            var i = Items[reverse ? Items.Count - 1 - c : c];
            i.SlotType = ContainerType;
            i.Slot = c;
        }
    }

    public void UpdateFreeSlotCount()
    {
        if (_containerSize < 0)
        {
            _freeSlotCount = 9999; // Should be more than enough
            return;
        }

        var usedSlotsCount = 0;
        foreach (var item in Items)
        {
            if (item != null)
                usedSlotsCount++;
        }

        _freeSlotCount = _containerSize - usedSlotsCount;
        if (_freeSlotCount < 0)
            Logger.Warn("Inventory overflow for player '{0}' (Max: {1}, Current: {2})", Owner?.Name ?? "Unknown", _containerSize, usedSlotsCount);
    }

    /// <summary>
    /// Returns a slot index number of the first free location in an inventory
    /// </summary>
    /// <param name="preferredSlot">Preferred location if available</param>
    /// <returns>Location if an empty slot was found, or -1 in case the item container is full</returns>
    public int GetUnusedSlot(int preferredSlot)
    {
        // No max size defined, get the highest number and add one
        if (_containerSize < 0)
        {
            var highestSlot = -1;
            foreach (var i in Items)
            {
                if (i.Slot > highestSlot)
                {
                    highestSlot = i.Slot;
                }
            }

            highestSlot++;
            return preferredSlot > highestSlot ? preferredSlot : highestSlot;
        }

        // Check the preferred slot to see if it's free, or if we need to assign a new one
        var needNewSlot = false;
        if (preferredSlot < 0)
        {
            needNewSlot = true;
        }
        else if (preferredSlot >= ContainerSize)
        {
            return -1;
        }
        else
        {
            foreach (var i in Items)
            {
                if (i.Slot == preferredSlot)
                {
                    needNewSlot = true;
                    break;
                }
            }
        }

        // Find a new slot if needed
        if (needNewSlot)
        {
            var usedSlots = new bool[ContainerSize];
            foreach (var item in Items)
            {
                if (item.Slot >= 0 && item.Slot < ContainerSize && item.Slot != preferredSlot)
                    usedSlots[item.Slot] = true;
            }

            for (var i = 0; i < ContainerSize; i++)
            {
                if (!usedSlots[i])
                {
                    return i;
                }
            }

            // inventory container is full
            return -1;
        }
        // Otherwise just return the preferred slot
        else
        {
            return preferredSlot;
        }
    }

    private bool TryGetItemBySlot(int slot, out Item theItem)
    {
        foreach (var i in Items)
        {
            if (i.Slot == slot)
            {
                theItem = i;
                return true;
            }
        }

        theItem = null;
        return false;
    }

    public Item GetItemBySlot(int slot)
    {
        if (TryGetItemBySlot(slot, out var res))
        {
            return res;
        }
        else
        {
            return null;
        }
    }

    private bool TryGetItemByItemId(ulong itemId, out Item theItem)
    {
        foreach (var i in Items)
        {
            if (i.Id == itemId)
            {
                theItem = i;
                return true;
            }
        }

        theItem = null;
        return false;
    }

    public Item GetItemByItemId(ulong itemId)
    {
        if (TryGetItemByItemId(itemId, out var res))
        {
            return res;
        }
        else
        {
            return null;
        }
    }

    /// <summary>
    /// Adds an Item Object to this container and also updates source container, for new items like craft results, use AcquireDefaultItem instead
    /// </summary>
    /// <param name="taskType"></param>
    /// <param name="item">Item Object to add/move to this container</param>
    /// <param name="preferredSlot">preferred slot to place this item in</param>
    /// <returns>Fails on Full Inventory or if target slot is invalid</returns>
    public bool AddOrMoveExistingItem(ItemTaskType taskType, Item item, int preferredSlot = -1)
    {
        var source = item?.HoldingContainer;
        // Normal transfers between players stage the item through trade or mail.
        var bag = source?.ContainerType == SlotType.Inventory ? source : ContainerType == SlotType.Inventory ? this : null;
        if (bag == null)
            return AddOrMoveExistingItemCore(taskType, item, preferredSlot);

        lock (bag._consumeLock)
        {
            if (item is not { Count: > 0 } || item.HoldingContainer != source)
                return false;
            return AddOrMoveExistingItemCore(taskType, item, preferredSlot);
        }
    }

    private bool AddOrMoveExistingItemCore(ItemTaskType taskType, Item item, int preferredSlot)
    {
        if (item == null)
        {
            return false;
        }

        var sourceContainer = item.HoldingContainer;
        var sourceSlot = (byte)item.Slot;
        var sourceSlotType = item.SlotType;
        var movedCount = item.Count;

        var currentPreferredSlotItem = GetItemBySlot(preferredSlot);
        if (ReferenceEquals(currentPreferredSlotItem, item))
            return true;

        // A newly created item has no preferred slot (AcquireDefaultItem uses -1). Fall back to any
        // compatible stack in this container so acquisitions that bypass the direct merge loop in
        // AcquireDefaultItemCore still form a single stack instead of one slot per unit.
        if (preferredSlot < 0 &&
            sourceContainer == null &&
            ContainerType == SlotType.Inventory &&
            item.Template.MaxCount > 1)
        {
            currentPreferredSlotItem = Items.FirstOrDefault(existing =>
                existing != null &&
                !ReferenceEquals(existing, item) &&
                existing.Count + item.Count <= item.Template.MaxCount &&
                ItemStackRules.CanMerge(item, existing, item.Template.MaxCount));
        }

        var newSlot = -1;
        var canAddToSameSlot = false;

        // When adding wearables to equipment container, for the slot numbers if needed
        if (this is EquipmentContainer && item is EquipItem _ && preferredSlot < 0)
        {
            var validSlots = EquipmentContainer.GetAllowedGearSlots(item.Template);
            // find valid empty slot (if any), stop looking if it is the preferred slot
            foreach (var vSlot in validSlots)
            {
                if (GetItemBySlot((int)vSlot) == null)
                {
                    newSlot = (int)vSlot;
                    break;
                }
            }
        }

        // Make sure the item is in container size's range
        if (
            ContainerType == SlotType.Inventory && item.Template.MaxCount > 1 &&
            currentPreferredSlotItem != null &&
            ItemStackRules.CanMerge(item, currentPreferredSlotItem, item.Template.MaxCount) &&
            item.Count + currentPreferredSlotItem.Count <= item.Template.MaxCount)
        {
            newSlot = currentPreferredSlotItem.Slot;
            canAddToSameSlot = true;
        }
        else
        {
            if (newSlot < 0)
            {
                newSlot = GetUnusedSlot(preferredSlot);
            }

            if (newSlot < 0)
            {
                return false; // Inventory Full
            }
        }

        // Check if the newSlot fits
        if (!CanAccept(item, newSlot))
        {
            return false;
        }

        var itemTasks = new List<ItemTask>();
        var sourceItemTasks = new List<ItemTask>();

        if (canAddToSameSlot)
        {
            currentPreferredSlotItem.Count += movedCount;
            if (ContainerType != SlotType.None)
            {
                itemTasks.Add(new ItemCountUpdate(currentPreferredSlotItem, movedCount));
            }
        }
        else
        {
            item.SlotType = ContainerType;
            item.Slot = newSlot;
            item.HoldingContainer = this;
            item.OwnerId = OwnerId;

            Items.Insert(0, item); // insert at front for easy buyback handling

            UpdateFreeSlotCount();

            // Note we use SlotType.None for things like the Item BuyBack Container. Make sure to manually handle the remove for these
            if (ContainerType != SlotType.None)
            {
                itemTasks.Add(new ItemAdd(item));
            }

            if (sourceContainer != this)
            {
                sourceContainer?.OnLeaveContainer(item, this, sourceSlot);
                OnEnterContainer(item, sourceContainer, sourceSlot);
            }
        }

        // Item Tasks
        if (sourceContainer != null && (sourceContainer != this || canAddToSameSlot))
        {
            sourceContainer.Items.Remove(item);
            sourceContainer.UpdateFreeSlotCount();
            if (sourceContainer.ContainerType != SlotType.Mail)
            {
                sourceItemTasks.Add(new ItemRemoveSlot(item.Id, sourceSlotType, sourceSlot));
            }
        }

        if (canAddToSameSlot)
        {
            if (item.Id != 0)
                ItemManager.Instance.ReleaseId(item.Id);
            item.HoldingContainer = null;
            item.Count = 0;
        }

        // We use Invalid when doing internals, don't send to client
        if (taskType != ItemTaskType.Invalid)
        {
            if (itemTasks.Count > 0)
            {
                Owner?.SendPacket(new SCItemTaskSuccessPacket(taskType, itemTasks, []));
            }

            if (sourceItemTasks.Count > 0)
            {
                sourceContainer?.Owner?.SendPacket(new SCItemTaskSuccessPacket(taskType, sourceItemTasks, []));
            }
        }

        ApplyBindRules(taskType);

        // Moved to the end of the method so that the item is already in the inventory
        // Only trigger when moving between containers with different owners except for this being move to Mail container
        //if ((sourceContainer != this) && (item.OwnerId != OwnerId) && (this.ContainerType != SlotType.Mail))
        if (sourceContainer != this && ContainerType != SlotType.Mail)
        {
            Owner?.Inventory.OnAcquiredItem(item, movedCount);
        }
        else
        // Got attachment from Mail
        if (item.SlotType == SlotType.Mail && ContainerType != SlotType.Mail)
        {
            Owner?.Inventory.OnAcquiredItem(item, movedCount);
        }
        else
        // Adding mail attachment
        if (item.SlotType != SlotType.Mail && ContainerType == SlotType.Mail)
        {
            Owner?.Inventory.OnConsumedItem(item, item.Count);
        }

        return itemTasks.Count + sourceItemTasks.Count > 0;
    }

    /// <summary>
    /// Removes (and Destroys if needed) an item from the container
    /// </summary>
    /// <param name="task"></param>
    /// <param name="item">Item object to be removed</param>
    /// <param name="releaseIdAsWell">Set to true if this item needs to be removed from the world</param>
    /// <returns></returns>
    public bool RemoveItem(ItemTaskType task, Item item, bool releaseIdAsWell)
    {
        if (item?.HoldingContainer is not { ContainerType: SlotType.Inventory } bag)
            return RemoveItemCore(task, item, releaseIdAsWell);

        lock (bag._consumeLock)
        {
            if (item.HoldingContainer != bag)
                return false;
            return RemoveItemCore(task, item, releaseIdAsWell);
        }
    }

    private bool RemoveItemCore(ItemTaskType task, Item item, bool releaseIdAsWell)
    {
        if (item?.HoldingContainer == null)
        {
            return false;
        }

        if (!item.CanDestroy())
        {
            return false;
        }

        var oldSlotNumber = (byte)item.Slot;

        var sync = PrepareItemRemovalExpirationSync(item);

        if (sync != null)
        {
            Owner?.SendPacket(sync);
        }

        var res = item.HoldingContainer.Items.Remove(item);
        if (res && task != ItemTaskType.Invalid)
        {
            item.HoldingContainer?.Owner?.SendPacket(new SCItemTaskSuccessPacket(task, [new ItemRemoveSlot(item)], []));
        }

        if (res && releaseIdAsWell)
        {
            item.HoldingContainer = null;
            ItemManager.Instance.ReleaseId(item.Id);
        }

        UpdateFreeSlotCount();

        Owner?.Inventory.OnConsumedItem(item, item.Count);
        OnLeaveContainer(item, null, oldSlotNumber);

        return res;
    }

    private static GamePacket PrepareItemRemovalExpirationSync(Item item)
    {
        var now = DateTime.UtcNow;
        return item.ExpirationOnlineMinutesLeft > 0.0 || item.ExpirationTime > now || item.UnpackTime > now
            ? ItemManager.ExpireItemPacket(item)
            : null;
    }

    /// <summary>
    /// Destroys amountToConsume amount of item units with template templateId from the container
    /// </summary>
    /// <param name="taskType"></param>
    /// <param name="templateId">Item templateId to search for</param>
    /// <param name="amountToConsume">Amount of item units to consume</param>
    /// <param name="preferredItem">If not null, use this Item as primary source for consume</param>
    /// <returns>The amount of items that was actually consumed, 0 when failed or not found</returns>
    public int ConsumeItem(ItemTaskType taskType, uint templateId, int amountToConsume, Item preferredItem)
    {
        lock (_consumeLock)
            return ConsumeItemCore(taskType, templateId, amountToConsume, preferredItem, requireExact: false);
    }

    internal bool TryConsumeExact(ItemTaskType taskType, uint templateId, int amountToConsume, Item preferredItem = null)
    {
        if (amountToConsume <= 0)
            return false;

        lock (_consumeLock)
            return ConsumeItemCore(taskType, templateId, amountToConsume, preferredItem, requireExact: true) == amountToConsume;
    }

    internal bool TryRechargeEquipment(uint ownerId, ulong reagentId, uint skillId, ulong equipmentId, DateTime time,
        out Item reagent, out EquipItem equipment)
    {
        lock (_consumeLock)
        {
            reagent = GetOwnedBagItem(ownerId, reagentId);
            equipment = GetOwnedBagItem(ownerId, equipmentId) as EquipItem;
            if (!IsSkillReagent(reagent, skillId) ||
                equipment?.Template is not EquipItemTemplate { RechargeBuffId: > 0 } template ||
                ReferenceEquals(reagent, equipment))
                return false;

            var restrictedReagentId = template switch
            {
                ArmorTemplate armor => armor.RechargeRestrictItemId,
                WeaponTemplate weapon => weapon.RechargeRestrictItemId,
                AccessoryTemplate accessory => accessory.RechargeRestrictItemId,
                _ => -1
            };
            if (restrictedReagentId != 0 && restrictedReagentId != reagent.TemplateId)
                return false;

            if (ConsumeItemCore(ItemTaskType.SkillReagents, reagent.TemplateId, 1, reagent, requireExact: true) != 1)
                return false;

            equipment.ChargeStartTime = time;
            if (template.BindType == ItemBindType.BindOnUnpack ||
                (template.BindType == ItemBindType.BindOnPickupPack && equipment.HasFlag(ItemFlag.Unpacked)))
                equipment.UnpackTime = time;
            equipment.ChargeTime = time;
            equipment.ChargeCount = template.ChargeCount;
            return true;
        }
    }

    internal ErrorMessageType RevertItemLook(uint ownerId, ulong reagentId, uint skillId, ulong itemId,
        out Item reagent, out Item item, out bool clearedUcc)
    {
        lock (_consumeLock)
        {
            reagent = GetOwnedBagItem(ownerId, reagentId);
            item = GetOwnedBagItem(ownerId, itemId);
            clearedUcc = false;
            var equipment = item as EquipItem;
            var equipTemplate = equipment?.Template as EquipItemTemplate;
            if (!IsSkillReagent(reagent, skillId) || ReferenceEquals(reagent, item) ||
                (equipTemplate == null && item is not Backpack { IsGlider: true }) ||
                item.ImageItemTemplateId == 0 || item.ImageItemTemplateId == item.TemplateId)
                return ErrorMessageType.FailedToChangeItemLook;
            if (item.HasFlag(ItemFlag.Secure))
                return ErrorMessageType.ItemSecureCondition;

            if (ConsumeItemCore(ItemTaskType.SkillReagents, reagent.TemplateId, 1, reagent, requireExact: true) != 1)
                return ErrorMessageType.FailedToUseItem;

            clearedUcc = item.UccId != 0 || item.HasFlag(ItemFlag.HasUCC);
            item.ImageItemTemplateId = 0;
            if (equipTemplate != null)
                equipment.DyeItemId = equipTemplate.DefaultDyeItemId;
            item.UccId = 0;
            return ErrorMessageType.NoErrorMessage;
        }
    }

    private EquipItem GetOwnedEquipmentTarget(Character owner, ulong targetId)
    {
        var equipment = owner.Inventory.Equipment;
        var target = (GetOwnedBagItem(owner.Id, targetId) ?? equipment?.GetItemByItemId(targetId)) as EquipItem;
        if (target is not { Count: 1 })
            return null;

        return IsCurrentBagSlot(target) ||
               (equipment != null && target.OwnerId == owner.Id && target.HoldingContainer == equipment &&
                ReferenceEquals(equipment.GetItemBySlot(target.Slot), target)) ? target : null;
    }

    private Item GetOwnedBagItem(uint ownerId, ulong itemId)
    {
        if (ContainerType == SlotType.Inventory && GetItemByItemId(itemId) is { SlotType: SlotType.Inventory } item &&
            item.OwnerId == ownerId && item.HoldingContainer == this)
            return item;
        return null;
    }

    private static bool IsSkillReagent(Item item, uint skillId) =>
        item is { Count: > 0, Template: { UseSkillId: > 0, UseSkillAsReagent: true } } &&
        item.Template.UseSkillId == skillId && (item.Count != 1 || item.CanDestroy());

    private int ConsumeItemCore(ItemTaskType taskType, uint templateId, int amountToConsume, Item preferredItem, bool requireExact)
    {
        if (!GetAllItemsByTemplate(templateId, -1, out var foundItems, out var available) ||
            (requireExact && available < amountToConsume))
        {
            return 0; // Nothing found
        }

        if (preferredItem != null && templateId != preferredItem.TemplateId)
        {
            return 0; // Preferred item template did not match the requested template
        }

        var totalConsumed = 0;
        var itemTasks = new List<ItemTask>();

        // Try to consume preferred item first
        if (amountToConsume > 0 && preferredItem != null)
        {
            // Remove this entry from our list
            if (!foundItems.Remove(preferredItem))
            {
                // Preferred item was not found in our list of found items, something is wrong here
                return 0;
            }

            var toRemove = ConsumeFromStack(preferredItem, true);
            amountToConsume -= toRemove;
            totalConsumed += toRemove;
        }

        // Check all remaining items
        if (amountToConsume > 0)
        {
            foundItems.Sort((a, b) => a.Slot.CompareTo(b.Slot));
            foreach (var item in foundItems)
            {
                var toRemove = ConsumeFromStack(item, false);
                amountToConsume -= toRemove;
                totalConsumed += toRemove;
                if (amountToConsume <= 0)
                {
                    break; // We are done with the list, leave the rest as is
                }
            }
        }

        // We use Invalid when doing internals, don't send to client
        if (taskType != ItemTaskType.Invalid && (taskType != ItemTaskType.SkillReagents || itemTasks.Count > 0))
        {
            Owner?.SendPacket(new SCItemTaskSuccessPacket(taskType, itemTasks, []));
        }

        UpdateFreeSlotCount();
        return totalConsumed;

        int ConsumeFromStack(Item item, bool preferred)
        {
            var toRemove = Math.Min(item.Count, amountToConsume);
            if (taskType == ItemTaskType.SkillReagents && toRemove == item.Count)
            {
                var removal = new ItemRemove(item);
                if (!RemoveItem(ItemTaskType.Invalid, item, true))
                    return 0;

                item.Count = 0;
                Owner?.SendPacket(new SCItemTaskSuccessPacket(taskType, removal, []));
                return toRemove;
            }

            item.Count -= toRemove;
            if (item.Count > 0)
                itemTasks.Add(new ItemCountUpdate(item, -toRemove));
            else
                RemoveItem(taskType, item, true);

            if (preferred || item.Count > 0)
                Owner?.Inventory.OnConsumedItem(item, toRemove);

            return toRemove;
        }
    }

    /// <summary>
    /// Adds items to container using templateId and gradeToAdd, if items aren't full stacks, those will be updated first, new items will be generated for the remaining amounts
    /// </summary>
    /// <param name="taskType"></param>
    /// <param name="templateId">Item templateId use for adding</param>
    /// <param name="amountToAdd">Number of item units to add</param>
    /// <param name="gradeToAdd">Overrides default grade if possible</param>
    /// <param name="crafterId"></param>
    /// <returns></returns>
    public bool AcquireDefaultItem(ItemTaskType taskType, uint templateId, int amountToAdd, int gradeToAdd = -1,
        uint crafterId = 0)
    {
        return AcquireDefaultItemEx(taskType, templateId, amountToAdd, gradeToAdd, out _, out _, crafterId);
    }

    /// <summary>
    /// Adds items to container using templateId and gradeToAdd, if items aren't full stacks, those will be updated first, new items will be generated for the remaining amounts
    /// </summary>
    /// <param name="taskType"></param>
    /// <param name="templateId">Item templateId use for adding</param>
    /// <param name="amountToAdd">Number of item units to add</param>
    /// <param name="gradeToAdd">Overrides default grade if possible</param>
    /// <param name="newItemsList"></param>
    /// <param name="updatedItemsList">A List of the newly added or updated items</param>
    /// <param name="crafterId"></param>
    /// <param name="preferredSlot"></param>
    /// <returns></returns>
    public bool AcquireDefaultItemEx(ItemTaskType taskType, uint templateId, int amountToAdd, int gradeToAdd, out List<Item> newItemsList, out List<Item> updatedItemsList, uint crafterId, int preferredSlot = -1, Action<Item> prepareNewItem = null)
    {
        if (ContainerType != SlotType.Inventory)
            return AcquireDefaultItemCore(taskType, templateId, amountToAdd, gradeToAdd, out newItemsList, out updatedItemsList, crafterId, preferredSlot, prepareNewItem);

        lock (_consumeLock)
            return AcquireDefaultItemCore(taskType, templateId, amountToAdd, gradeToAdd, out newItemsList, out updatedItemsList, crafterId, preferredSlot, prepareNewItem);
    }

    /// <summary>
    /// Enforces the authored <see cref="ItemTemplate.PickupLimit"/> across the character's
    /// bag, warehouse and equipment. A limit of 0 or less means "unlimited".
    /// </summary>
    /// <summary>
    /// Reports a new acquisition to the achievement runtime. Moves between containers do not come
    /// through here, and staging containers (mail, auction) are left out so an attachment is only
    /// counted when it actually reaches the player.
    /// </summary>
    private void ReportAchievementAcquisition(Item item, int count)
    {
        if (item == null || count <= 0)
            return;
        if (ContainerType is not (SlotType.Inventory or SlotType.Bank or SlotType.Equipment))
            return;
        if (Owner is not Character character)
            return;

        AchievementManager.Instance.ReportItemAcquired(character, item.TemplateId, item.Grade, count);
    }

    private bool CheckPickupLimit(ItemTemplate template, int amountToAdd)
    {
        if (template.PickupLimit <= 0 || amountToAdd <= 0)
            return true;
        if (ContainerType is not (SlotType.Inventory or SlotType.Bank or SlotType.Equipment))
            return true;

        var inventory = Owner?.Inventory;
        if (inventory == null)
            return true;

        long held = Items.Where(i => i.TemplateId == template.Id).Sum(i => (long)i.Count);
        if (ContainerType != SlotType.Inventory)
            held += inventory.Bag?.Items.Where(i => i.TemplateId == template.Id).Sum(i => (long)i.Count) ?? 0;
        if (ContainerType != SlotType.Bank)
            held += inventory.Warehouse?.Items.Where(i => i.TemplateId == template.Id).Sum(i => (long)i.Count) ?? 0;
        if (ContainerType != SlotType.Equipment)
            held += inventory.Equipment?.Items.Where(i => i.TemplateId == template.Id).Sum(i => (long)i.Count) ?? 0;

        if (held + amountToAdd <= template.PickupLimit)
            return true;

        Logger.Warn(
            "Pickup limit refused: owner={0}, template={1}, held={2}, add={3}, limit={4}",
            Owner?.Name ?? OwnerId.ToString(), template.Id, held, amountToAdd, template.PickupLimit);
        Owner?.SendErrorMessage(ErrorMessageType.ItemPickupLimit);
        return false;
    }

    private bool AcquireDefaultItemCore(ItemTaskType taskType, uint templateId, int amountToAdd, int gradeToAdd, out List<Item> newItemsList, out List<Item> updatedItemsList, uint crafterId, int preferredSlot, Action<Item> prepareNewItem)
    {
        newItemsList = [];
        updatedItemsList = [];
        if (amountToAdd <= 0)
        {
            return true;
        }

        GetAllItemsByTemplate(templateId, gradeToAdd, out var currentItems, out var currentTotalItemCount);
        var template = ItemManager.Instance.GetTemplate(templateId);
        if (template == null)
        {
            return false; // Invalid item templateId
        }

        if (!CheckPickupLimit(template, amountToAdd))
        {
            return false;
        }

        var totalFreeSpaceForThisItem = currentItems.Count * template.MaxCount - currentTotalItemCount + FreeSlotCount * template.MaxCount;

        // Trying to add too many item units to this container ?
        if (amountToAdd > totalFreeSpaceForThisItem)
        {
            return false;
        }

        // Calculate grade to actually add for new items
        if (template.FixedGrade >= 0 && template.Gradable == false)
        {
            gradeToAdd = template.FixedGrade;
        }

        if (gradeToAdd == -1)
        {
            gradeToAdd = template.FixedGrade;
        }

        if (gradeToAdd < 0)
        {
            gradeToAdd = 0;
        }

        // First try to add to existing item counts
        var itemTasks = new List<ItemTask>();

        // Never update in mail or auction containers
        if (ContainerType != SlotType.Mail && ContainerType != SlotType.Auction)
        {
            currentItems.Sort((a, b) => a.Slot.CompareTo(b.Slot));
            foreach (var i in currentItems)
            {
                var freeSpace = i.Template.MaxCount - i.Count;
                if (freeSpace > 0)
                {
                    var addAmount = Math.Min(freeSpace, amountToAdd);
                    i.Count += addAmount;
                    amountToAdd -= addAmount;
                    itemTasks.Add(new ItemCountUpdate(i, addAmount));
                    updatedItemsList.Add(i);
                    Owner?.Inventory.OnAcquiredItem(i, addAmount, true);
                    ReportAchievementAcquisition(i, addAmount);
                }

                if (amountToAdd < 0)
                {
                    break;
                }
            }
        }

        // DateTime.UtcNow кэшируется один раз (устранены вызовы внутри цикла)
        var now = DateTime.UtcNow;
        var defaultWorldId = (byte)WorldManager.DefaultWorldTemplateId;
        var syncPackets = new List<GamePacket>();
        while (amountToAdd > 0)
        {
            var addAmount = Math.Min(amountToAdd, template.MaxCount);
            var newItem = ItemManager.Instance.Create(templateId, addAmount, (byte)gradeToAdd);
            if (newItem == null)
            {
                Logger.Error($"Failed to add item with ID {templateId}, possible duplicate entries!");
                return false;
            }

            // Add name if marked as crafter (single stack items only)
            if (crafterId > 0 && newItem.Template.MaxCount == 1)
            {
                newItem.MadeUnitId = crafterId;
                newItem.WorldId = defaultWorldId;
            }

            amountToAdd -= addAmount;
            var prefSlot = preferredSlot;
            if (newItem.Template is BackpackTemplate && ContainerType == SlotType.Equipment)
            {
                prefSlot = (int)EquipmentItemSlot.Backpack;
            }

            // Timers
            if (newItem.Template.ExpAbsLifetime > 0)
            {
                syncPackets.Add(ItemManager.SetItemExpirationTime(newItem, now.AddMinutes(newItem.Template.ExpAbsLifetime)));
            }

            if (newItem.Template.ExpOnlineLifetime > 0)
            {
                syncPackets.Add(ItemManager.SetItemOnlineExpirationTime(newItem, newItem.Template.ExpOnlineLifetime));
            }

            if (newItem.Template.ExpDate > 0)
            {
                syncPackets.Add(ItemManager.SetItemExpirationTime(newItem, now.AddMinutes(newItem.Template.ExpDate)));
            }

            if (newItem is EquipItem equipItem && newItem.Template is EquipItemTemplate equipItemTemplate)
            {
                equipItem.ChargeCount = equipItemTemplate.ChargeCount;
                if (equipItemTemplate.ChargeLifetime > 0 && equipItemTemplate.BindType != ItemBindType.BindOnUnpack)
                {
                    equipItem.ChargeStartTime = DateTime.UtcNow;
                }
            }

            prepareNewItem?.Invoke(newItem);
            if (AddOrMoveExistingItem(ItemTaskType.Invalid, newItem, prefSlot)) // Task set to invalid as we send our own packets inside this function
            {
                itemTasks.Add(new ItemAdd(newItem));
                newItemsList.Add(newItem);
                Owner?.Inventory.OnAcquiredItem(newItem, addAmount);
                ReportAchievementAcquisition(newItem, addAmount);
            }
            else
            {
                throw new GameException("AcquireDefaultItem(); Unable to add new items"); // Inventory should have enough space, something went wrong
            }
        }

        if (taskType != ItemTaskType.Invalid)
        {
            Owner?.SendPacket(new SCItemTaskSuccessPacket(taskType, itemTasks, []));
        }

        UpdateFreeSlotCount();

        // Send item expire packets if needed
        foreach (var sync in syncPackets)
        {
            if (sync != null)
            {
                Owner?.SendPacket(sync);
            }
        }

        return itemTasks.Count > 0;
    }

    /// <summary>
    /// Count the maximum amount of items of a given templateID that can be added to an inventory taking into account the max stack size. Ignores item grade
    /// </summary>
    /// <param name="templateId">Item template ID</param>
    /// <returns>Amount of item units that can be added before the bag is full</returns>
    public int SpaceLeftForItem(uint templateId)
    {
        var template = ItemManager.Instance.GetTemplate(templateId);
        if (template == null)
        {
            return 0; // Invalid item templateId
        }

        // Special handling for money
        if (templateId == (int)ItemConstants.Coins)
        {
            return CalculateSpaceLeftForMoney(template.MaxCount);
        }

        GetAllItemsByTemplate(templateId, -1, out var currentItems, out var currentTotalItemCount);
        return currentItems.Count * template.MaxCount - currentTotalItemCount + FreeSlotCount * template.MaxCount;
    }

    /// <summary>
    /// Count the maximum amount of items of a given item that can be added to an inventory taking into account the max stack size using a specific item to be added. Takes into account item grade
    /// </summary>
    /// <param name="itemToAdd">Item we wish to add for</param>
    /// <param name="currentItems">List of items in the current container that match the itemToAdd criteria (template and grade)</param>
    /// <returns>Amount of item units of the given item that can be added before the bag is full</returns>
    public int SpaceLeftForItem(Item itemToAdd, out List<Item> currentItems)
    {
        if (itemToAdd == null)
        {
            currentItems = [];
            return 0;
        }

        if (SpaceLeftForMoney(itemToAdd, out currentItems, out var spaceLeftForItem))
        {
            return spaceLeftForItem;
        }

        GetAllItemsByTemplate(itemToAdd.TemplateId, itemToAdd.Grade, out currentItems, out var currentTotalItemCount);
        return currentItems.Count * itemToAdd.Template.MaxCount - currentTotalItemCount + FreeSlotCount * itemToAdd.Template.MaxCount;
    }

    private bool SpaceLeftForMoney(Item itemToAdd, out List<Item> currentItems, out int spaceLeftForItem)
    {
        if (itemToAdd.TemplateId == (int)ItemConstants.Coins)
        {
            currentItems = [itemToAdd];
            spaceLeftForItem = CalculateSpaceLeftForMoney(itemToAdd.Template.MaxCount);
            return true;
        }

        currentItems = null;
        spaceLeftForItem = 0;
        return false;
    }

    /// <summary>
    /// Calculates how much more money can be added based on the owner's balance and max stack size.
    /// Always returns value >= 0
    /// </summary>
    /// <param name="maxCount">Maximum stack size for money item</param>
    /// <returns>Space left for money</returns>
    private int CalculateSpaceLeftForMoney(int maxCount)
    {
        // Ensure non-negative money value
        var moneyCount = Math.Max(0L, _owner.Money);

        // Clamp to MaxCount and int range
        var count = (int)Math.Min(moneyCount, maxCount);

        // How many more can be added (always >= 0)
        return maxCount - count;
    }

    /// <summary>
    /// Returns a list of items in the order of their slot, unused slots return null
    /// </summary>
    /// <returns>Ordered list slots with items</returns>
    public List<Item> GetSlottedItemsList()
    {
        var res = new List<Item>(ContainerSize);
        for (var i = 0; i < ContainerSize; i++)
        {
            res.Add(GetItemBySlot(i));
        }

        return res;
    }

    /// <summary>
    /// Searches container for a list of items that have a specified templateId
    /// </summary>
    /// <param name="templateId">templateId to search for</param>
    /// <param name="foundItems">List of found item objects</param>
    /// <param name="gradeToFind">Only lists items of specific grade equal to gradeToFind or any grade if -1 was provided</param>
    /// <param name="unitsOfItemFound">Total count of the count values of the found items</param>
    /// <returns>True if any item was found</returns>
    public bool GetAllItemsByTemplate(uint templateId, int gradeToFind, out List<Item> foundItems, out int unitsOfItemFound)
    {
        foundItems = [];
        unitsOfItemFound = 0;
        foreach (var i in Items)
        {
            if (i.TemplateId == templateId && (gradeToFind < 0 || gradeToFind == i.Grade))
            {
                foundItems.Add(i);
                unitsOfItemFound += i.Count;
            }
        }

        return foundItems.Count > 0;
    }

    /// <summary>
    /// Apply Bound flag to items when needed by the container (BindOnPickup, BindOnEquip)
    /// </summary>
    /// <param name="taskType"></param>
    public void ApplyBindRules(ItemTaskType taskType)
    {
        var itemTasks = new List<ItemTask>();
        foreach (var item in Items)
        {
            if (item.HasFlag(ItemFlag.SoulBound) == false)
            {
                if (ContainerType == SlotType.Inventory && item.Template.BindType == ItemBindType.BindOnPickup)
                {
                    item.SetFlag(ItemFlag.SoulBound);
                }

                if (ContainerType == SlotType.Equipment && item.Template.BindType == ItemBindType.BindOnEquip)
                {
                    item.SetFlag(ItemFlag.SoulBound);
                }

                if (item.HasFlag(ItemFlag.SoulBound))
                {
                    itemTasks.Add(new ItemUpdateBits(item));
                }
            }
        }

        if (itemTasks.Count > 0)
        {
            Owner?.SendPacket(new SCItemTaskSuccessPacket(taskType, itemTasks, []));
        }
    }

    /// <summary>
    /// Removes and released all items
    /// </summary>
    public void Wipe()
    {
        while (Items.Count > 0)
        {
            RemoveItem(ItemTaskType.Invalid, Items[0], true);
        }

        UpdateFreeSlotCount();
    }

    public virtual bool CanAccept(Item item, int targetSlot)
    {
        if (item == null)
        {
            return true;
        }

        // When it's a backpack, allow only gliders by default
        if (PartOfPlayerInventory && item.Template is BackpackTemplate backpackTemplate)
        {
            return backpackTemplate.BackpackType is BackpackType.Glider or BackpackType.ToyFlag;
        }

        return true;
    }

    /// <summary>
    /// Creates a ItemContainer or descendant base of the name of the container type
    /// </summary>
    /// <param name="containerTypeName"></param>
    /// <param name="ownerId">Player Id that owns the items in this container</param>
    /// <param name="slotType"></param>
    /// <param name="createWithNewId"></param>
    /// <param name="parentUnit">Actual unit that will hold this container</param>
    /// <returns></returns>
    public static ItemContainer CreateByTypeName(string containerTypeName, uint ownerId, SlotType slotType, bool createWithNewId, Unit parentUnit)
    {
        if (containerTypeName.EndsWith("MateEquipmentContainer"))
        {
            return new MateEquipmentContainer(ownerId, slotType, createWithNewId, parentUnit);
        }

        if (containerTypeName.EndsWith("EquipmentContainer"))
        {
            return new EquipmentContainer(ownerId, slotType, createWithNewId, parentUnit);
        }

        if (containerTypeName.EndsWith("CofferContainer"))
        {
            return new CofferContainer(ownerId, createWithNewId);
        }

        // Fall-back
        return new ItemContainer(ownerId, slotType, createWithNewId, parentUnit);
    }

    public string ContainerTypeName()
    {
        var cName = GetType().Name;
        if (cName.Contains('.'))
        {
            cName = cName.Substring(cName.LastIndexOf('.') + 1);
        }

        return cName;
    }

    public virtual void Delete()
    {
        ItemManager.Instance.DeleteItemContainer(this);
    }

    public virtual void OnEnterContainer(Item item, ItemContainer lastContainer, byte previousSlot)
    {
        item.HoldingContainer = this;
        item.OwnerId = OwnerId;
    }

    public virtual void OnLeaveContainer(Item item, ItemContainer newContainer, byte previousSlot)
    {
        // Do Nothing
    }
}
