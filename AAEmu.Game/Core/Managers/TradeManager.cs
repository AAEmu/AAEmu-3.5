using System.Numerics;

using AAEmu.Commons.Utils;
using AAEmu.Game.Core.Managers.Id;
using AAEmu.Game.Core.Managers.World;
using AAEmu.Game.Core.Packets.G2C;
using AAEmu.Game.Models.Game;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.Items;
using AAEmu.Game.Models.Game.Items.Actions;
using NLog;

namespace AAEmu.Game.Core.Managers;

/// <summary>
/// One item offered in a trade together with the number of units actually offered.
/// </summary>
public class TradeOffer
{
    public Item Item { get; init; }
    public int Amount { get; init; }
}

public class TradeTemplate
{
    public uint Id { get; set; }
    public uint OwnerObjId { get; set; }
    public uint TargetObjId { get; set; }
    public bool LockOwner { get; set; }
    public bool LockTarget { get; set; }
    public bool OkOwner { get; set; }
    public bool OkTarget { get; set; }
    public List<TradeOffer> OwnerItems { get; set; }
    public List<TradeOffer> TargetItems { get; set; }
    public int OwnerMoneyPutup { get; set; }
    public int TargetMoneyPutup { get; set; }
}

public class TradeManager(ITradeIdManager tradeIdManager, IWorldManager worldManager) : Singleton<TradeManager>, ITradeManager
{
    private static Logger Logger { get; } = LogManager.GetCurrentClassLogger();
    private readonly Dictionary<uint, TradeTemplate> _trades = [];

    /// <summary>
    /// Maximum distance between the two trade partners before the trade is cancelled.
    /// </summary>
    private const float TradeRange = 10f;

    private bool _distanceCheckSubscribed;

    private uint GetTradeId(uint objId)
    {
        if (_trades.Count > 0)
        {
            foreach (var (key, value) in _trades)
            {
                if (value.OwnerObjId.Equals(objId)) return key;
                if (value.TargetObjId.Equals(objId)) return key;
            }
        }

        return 0;
    }

    private bool IsTrading(uint objId)
    {
        var tradeId = GetTradeId(objId);
        if (tradeId == 0) return false;

        CancelTrade(objId, 0, tradeId); // TODO - reason?
        return true;
    }

    private void UnlockTrade(Character owner, Character target, uint tradeId)
    {
        if (!_trades[tradeId].LockOwner && !_trades[tradeId].LockTarget) return;

        _trades[tradeId].LockOwner = false;
        _trades[tradeId].LockTarget = false;
        _trades[tradeId].OkOwner = false;
        _trades[tradeId].OkTarget = false;
        owner.SendPacket(new SCTradeLockUpdatePacket(false, false));
        target.SendPacket(new SCTradeLockUpdatePacket(false, false));
        Logger.Info("Trade Id:{0} Lockers opened and Ok undone.", tradeId);
    }

    public void CanStartTrade(Character owner, Character target)
    {
        if (IsTrading(owner.ObjId) || IsTrading(target.ObjId)) return;

        // TODO - Check faction and others
        Logger.Info("{0}({1}) is trying to trade with {2}({3}).", owner.Name, owner.ObjId, target.Name, target.ObjId);
        target.SendPacket(new SCCanStartTradePacket(owner.ObjId));
    }

    public void StartTrade(Character owner, Character target)
    {
        if (IsTrading(owner.ObjId) || IsTrading(target.ObjId)) return;

        var nextId = tradeIdManager.GetNextId();
        var template = new TradeTemplate
        {
            Id = nextId,
            OwnerObjId = owner.ObjId,
            TargetObjId = target.ObjId,
            LockOwner = false,
            LockTarget = false,
            OkOwner = false,
            OkTarget = false,
            OwnerItems = [],
            TargetItems = [],
            OwnerMoneyPutup = 0,
            TargetMoneyPutup = 0

        };
        _trades.Add(nextId, template);
        EnsureDistanceCheck();

        Logger.Info("Trade Id:{4} started between {0}({1}) - {2}({3}).", owner.Name, owner.ObjId, target.Name, target.ObjId, nextId);
        owner.SendPacket(new SCTradeStartedPacket(target.ObjId));
        target.SendPacket(new SCTradeStartedPacket(owner.ObjId));
    }

    public void CancelTrade(uint objId, int reason, uint tradeId = 0u)
    {
        // TODO - All reasons.
        tradeId = tradeId == 0 ? GetTradeId(objId) : tradeId;
        if (tradeId == 0)
        {
            worldManager.GetCharacterByObjId(objId)?.SendPacket(new SCTradeCanceledPacket(reason, true));
            return;
        }

        var owner = worldManager.GetCharacterByObjId(_trades[tradeId].OwnerObjId);
        var target = worldManager.GetCharacterByObjId(_trades[tradeId].TargetObjId);
        _trades.Remove(tradeId);

        Logger.Info("Trade Id:{4} between {0}({1}) - {2}({3}) is canceled.",
            owner?.Name ?? "?", owner?.ObjId ?? 0, target?.Name ?? "?", target?.ObjId ?? 0, tradeId);
        var causedByMe = owner?.ObjId.Equals(objId) ?? false;
        owner?.SendPacket(new SCTradeCanceledPacket(reason, causedByMe));
        target?.SendPacket(new SCTradeCanceledPacket(reason, !causedByMe));
    }

    /// <summary>
    /// Starts the one-second proximity/death check the first time a trade begins.
    /// </summary>
    private void EnsureDistanceCheck()
    {
        if (_distanceCheckSubscribed)
            return;
        _distanceCheckSubscribed = true;
        TickManager.Instance.OnTick.Subscribe(CheckTradeValidity, TimeSpan.FromSeconds(1));
    }

    /// <summary>
    /// Cancels trades whose partners went offline, died, changed instance or moved apart.
    /// </summary>
    private void CheckTradeValidity(TimeSpan delta)
    {
        if (_trades.Count == 0)
            return;

        foreach (var (tradeId, trade) in _trades.ToArray())
        {
            var owner = worldManager.GetCharacterByObjId(trade.OwnerObjId);
            var target = worldManager.GetCharacterByObjId(trade.TargetObjId);
            if (owner == null || target == null || owner.IsDead || target.IsDead)
            {
                CancelTrade(owner?.ObjId ?? trade.OwnerObjId, 0, tradeId);
                continue;
            }

            if (owner.Transform.InstanceId != target.Transform.InstanceId ||
                Vector3.Distance(owner.Transform.World.Position, target.Transform.World.Position) > TradeRange)
            {
                Logger.Info("Trade Id:{0} canceled, partners are too far apart or in different instances.", tradeId);
                CancelTrade(owner.ObjId, 0, tradeId);
            }
        }
    }

    public void AddItem(Character character, SlotType slotType, byte slot, int amount)
    {
        var tradeId = GetTradeId(character.ObjId);
        if (tradeId == 0)
            return;

        var item = character.Inventory.GetItem(slotType, slot);
        if (item == null)
        {
            CancelTrade(character.ObjId, 0, tradeId);
            return;
        }

        // A bag right-click sends 0 for "the whole stack"; a drag sends the picked amount.
        var offeredAmount = amount == 0 ? item.Count : amount;

        if (slotType != SlotType.Inventory || item.ItemFlags.HasFlag(ItemFlag.SoulBound))
        {
            if (item.ItemFlags.HasFlag(ItemFlag.SoulBound))
                character.SendErrorMessage(ErrorMessageType.TradeSoulBoundItem);
            CancelTrade(character.ObjId, 0, tradeId);
            return;
        }

        if (offeredAmount <= 0 || offeredAmount > item.Count)
        {
            CancelTrade(character.ObjId, 0, tradeId);
            return;
        }

        var isOwnerWhoAdd = _trades[tradeId].OwnerObjId.Equals(character.ObjId);
        var owner = worldManager.GetCharacterByObjId(_trades[tradeId].OwnerObjId);
        var target = worldManager.GetCharacterByObjId(_trades[tradeId].TargetObjId);
        if (owner == null || target == null)
        {
            CancelTrade(character.ObjId, 0, tradeId);
            return;
        }

        var offer = new TradeOffer { Item = item, Amount = offeredAmount };
        if (isOwnerWhoAdd)
        {
            Logger.Info("Trade Id:{0} {1}({2}) added item ({3}-{4}) Amount: {5}.", tradeId, owner.Name, owner.ObjId, slotType, slot, offeredAmount);
            _trades[tradeId].OwnerItems.Add(offer);
            owner.SendPacket(new SCTradeItemPutupPacket(slotType, slot, offeredAmount));
            target.SendPacket(new SCOtherTradeItemPutupPacket(ShownItem(item, offeredAmount)));
        }
        else
        {
            Logger.Info("Trade Id:{0} {1}({2}) added item ({3}-{4}) Amount: {5}.", tradeId, target.Name, target.ObjId, slotType, slot, offeredAmount);
            _trades[tradeId].TargetItems.Add(offer);
            owner.SendPacket(new SCOtherTradeItemPutupPacket(ShownItem(item, offeredAmount)));
            target.SendPacket(new SCTradeItemPutupPacket(slotType, slot, offeredAmount));
        }

        // If trade was Locked, unlock both
        UnlockTrade(owner, target, tradeId);
    }

    /// <summary>
    /// Builds the item the other partner sees for a (possibly partial) offer, so the UI shows
    /// the offered quantity instead of the whole stack.
    /// </summary>
    private static Item ShownItem(Item item, int amount)
    {
        if (amount == item.Count)
            return item;

        return new Item(item.WorldId, item.Id, item.Template, amount)
        {
            Grade = item.Grade,
            ItemFlags = item.ItemFlags,
            CreateTime = item.CreateTime,
            LifespanMins = item.LifespanMins,
            MadeUnitId = item.MadeUnitId,
            UnpackTime = item.UnpackTime,
            UnsecureTime = item.UnsecureTime,
            ChargeUseSkillTime = item.ChargeUseSkillTime,
            ExpirationTime = item.ExpirationTime,
            DetailType = item.DetailType,
            Slot = item.Slot,
            SlotType = item.SlotType
        };
    }

    public void AddMoney(Character character, int moneyAmount)
    {
        var tradeId = GetTradeId(character.ObjId);
        if (tradeId != 0 && character.Money >= moneyAmount)
        {
            var isOwnerWhoAdd = _trades[tradeId].OwnerObjId.Equals(character.ObjId);
            var owner = worldManager.GetCharacterByObjId(_trades[tradeId].OwnerObjId);
            var target = worldManager.GetCharacterByObjId(_trades[tradeId].TargetObjId);
            if (isOwnerWhoAdd)
            {
                Logger.Info("Trade Id:{0} {1}({2}) changed Money: {3}.", tradeId, owner.Name, owner.ObjId, moneyAmount);
                _trades[tradeId].OwnerMoneyPutup = moneyAmount;
                owner.SendPacket(new SCTradeMoneyPutupPacket(moneyAmount));
                target.SendPacket(new SCOtherTradeMoneyPutupPacket(moneyAmount));
            }
            else
            {
                Logger.Info("Trade Id:{0} {1}({2}) changed Money: {3}.", tradeId, target.Name, target.ObjId, moneyAmount);
                _trades[tradeId].TargetMoneyPutup = moneyAmount;
                owner.SendPacket(new SCOtherTradeMoneyPutupPacket(moneyAmount));
                target.SendPacket(new SCTradeMoneyPutupPacket(moneyAmount));
            }

            // If trade was Locked, unlock both
            UnlockTrade(owner, target, tradeId);
        }
        else
        {
            CancelTrade(character.ObjId, 0, tradeId); // TODO - Reason
        }
    }

    public void RemoveItem(Character character, SlotType slotType, byte slot)
    {
        var tradeId = GetTradeId(character.ObjId);
        var item = character.Inventory.GetItem(slotType, slot);
        if (tradeId != 0 && item != null)
        {
            var isOwnerWhoAdd = _trades[tradeId].OwnerObjId.Equals(character.ObjId);
            var owner = worldManager.GetCharacterByObjId(_trades[tradeId].OwnerObjId);
            var target = worldManager.GetCharacterByObjId(_trades[tradeId].TargetObjId);
            if (owner == null || target == null)
            {
                CancelTrade(character.ObjId, 0, tradeId);
                return;
            }

            var offers = isOwnerWhoAdd ? _trades[tradeId].OwnerItems : _trades[tradeId].TargetItems;
            var offer = offers.FirstOrDefault(o => ReferenceEquals(o.Item, item));
            if (offer == null)
            {
                // Not currently offered (already taken down): keep the trade consistent.
                CancelTrade(character.ObjId, 0, tradeId);
                return;
            }

            offers.Remove(offer);
            var shown = ShownItem(item, offer.Amount);
            if (isOwnerWhoAdd)
            {
                Logger.Info("Trade Id:{0} {1}({2}) tookdown item ({3}-{4}) Amount: {5}.", tradeId, owner.Name, owner.ObjId, slotType, slot, offer.Amount);
                owner.SendPacket(new SCTradeItemTookdownPacket(slotType, slot));
                target.SendPacket(new SCOtherTradeItemTookdownPacket(shown));
            }
            else
            {
                Logger.Info("Trade Id:{0} {1}({2}) tookdown item ({3}-{4}) Amount: {5}.", tradeId, target.Name, target.ObjId, slotType, slot, offer.Amount);
                owner.SendPacket(new SCOtherTradeItemTookdownPacket(shown));
                target.SendPacket(new SCTradeItemTookdownPacket(slotType, slot));
            }

            // If trade was Locked, unlock both
            UnlockTrade(owner, target, tradeId);
        }
        else
        {
            CancelTrade(character.ObjId, 0, tradeId); // TODO - Reason
        }
    }

    public void LockTrade(Character character, bool _lock)
    {
        var tradeId = GetTradeId(character.ObjId);
        if (tradeId != 0)
        {
            var isOwnerWhoAdd = _trades[tradeId].OwnerObjId.Equals(character.ObjId);

            // Check if already locked
            if (isOwnerWhoAdd && _trades[tradeId].LockOwner && _lock) return;
            if (!isOwnerWhoAdd && _trades[tradeId].LockTarget && _lock) return;

            var owner = worldManager.GetCharacterByObjId(_trades[tradeId].OwnerObjId);
            var target = worldManager.GetCharacterByObjId(_trades[tradeId].TargetObjId);

            if (!_lock)
            {
                _trades[tradeId].LockOwner = false;
                _trades[tradeId].LockTarget = false;
                Logger.Info("Trade Id:{0} {1}({2}) - {3}({4}) unlocked trade.", tradeId, owner.Name, owner.ObjId, target.Name, target.ObjId);
            }
            else if (isOwnerWhoAdd)
            {

                _trades[tradeId].LockOwner = true;
                Logger.Info("Trade Id:{0} {1}({2}) locked trade.", tradeId, owner.Name, owner.ObjId);
            }
            else
            {
                _trades[tradeId].LockTarget = true;
                Logger.Info("Trade Id:{0} {1}({2}) locked trade.", tradeId, target.Name, target.ObjId);
            }

            owner.SendPacket(new SCTradeLockUpdatePacket(_trades[tradeId].LockOwner, _trades[tradeId].LockTarget));
            target.SendPacket(new SCTradeLockUpdatePacket(_trades[tradeId].LockTarget, _trades[tradeId].LockOwner));
        }
        else
        {
            CancelTrade(character.ObjId, 0, tradeId); // TODO - Reason
        }
    }

    public void OkTrade(Character character)
    {
        var tradeId = GetTradeId(character.ObjId);
        if (tradeId != 0)
        {
            var isOwnerWhoAdd = _trades[tradeId].OwnerObjId.Equals(character.ObjId);
            // Check if both locked
            if (!_trades[tradeId].LockOwner && !_trades[tradeId].LockTarget) return;

            var owner = worldManager.GetCharacterByObjId(_trades[tradeId].OwnerObjId);
            var target = worldManager.GetCharacterByObjId(_trades[tradeId].TargetObjId);

            if (isOwnerWhoAdd)
            {

                _trades[tradeId].OkOwner = true;
                Logger.Info("Trade Id:{0} {1}({2}) ok trade.", tradeId, owner.Name, owner.ObjId);
            }
            else
            {
                _trades[tradeId].OkTarget = true;
                Logger.Info("Trade Id:{0} {1}({2}) ok trade.", tradeId, target.Name, target.ObjId);
            }

            // Send ok status
            owner.SendPacket(new SCTradeOkUpdatePacket(_trades[tradeId].OkOwner, _trades[tradeId].OkTarget));
            target.SendPacket(new SCTradeOkUpdatePacket(_trades[tradeId].OkTarget, _trades[tradeId].OkOwner));

            // If both ok finish trade
            if (_trades[tradeId].OkOwner && _trades[tradeId].OkTarget)
            {
                // Check inventory space
                if (owner.Inventory.FreeSlotCount(SlotType.Inventory) < _trades[tradeId].TargetItems.Count) CancelTrade(owner.ObjId, 0, tradeId);
                if (target.Inventory.FreeSlotCount(SlotType.Inventory) < _trades[tradeId].OwnerItems.Count) CancelTrade(target.ObjId, 0, tradeId);

                // Finish trade
                FinishTrade(owner, target, tradeId);
            }
        }
        else
        {
            CancelTrade(character.ObjId, 0, tradeId); // TODO - Reason
        }
    }

    public void FinishTrade(Character owner, Character target, uint tradeId)
    {
        var tradeInfo = _trades[tradeId];

        // Validate Money (custom client protection)
        if (tradeInfo.OwnerMoneyPutup > owner.Money)
        {
            CancelTrade(owner.ObjId, 0, tradeId); // Reason?
            Logger.Error($"{owner.Name} ({owner.Id}) is putting up more money for trade than have {tradeInfo.OwnerMoneyPutup} > {owner.Money}, possible exploit or modified client!");
            return;
        }
        if (tradeInfo.TargetMoneyPutup > target.Money)
        {
            CancelTrade(target.ObjId, 0, tradeId); // Reason?
            Logger.Error($"{target.Name} ({target.Id}) is putting up more money for trade than have {tradeInfo.TargetMoneyPutup} > {target.Money}, possible exploit or modified client!");
            return;
        }

        // Preflight every offer before any money or item moves: the source stacks must still
        // exist in the giver's bag with at least the offered amount.
        if (!ValidateOffers(tradeInfo.OwnerItems) || !ValidateOffers(tradeInfo.TargetItems))
        {
            CancelTrade(owner.ObjId, 0, tradeId);
            Logger.Error($"Trade Id:{tradeId} aborted, an offered item disappeared or shrank before the trade completed.");
            return;
        }

        var hasErrors = 0;
        var tasksOwner = new List<ItemTask>();
        var tasksTarget = new List<ItemTask>();

        // Handle Money from Owner
        if (tradeInfo.OwnerMoneyPutup > 0)
        {
            owner.Money -= tradeInfo.OwnerMoneyPutup;
            tasksOwner.Add(new MoneyChange(-tradeInfo.OwnerMoneyPutup));
            target.Money += tradeInfo.OwnerMoneyPutup;
            tasksTarget.Add(new MoneyChange(tradeInfo.OwnerMoneyPutup));
        }

        // Handle Money from Target
        if (tradeInfo.TargetMoneyPutup > 0)
        {
            owner.Money += tradeInfo.TargetMoneyPutup;
            tasksOwner.Add(new MoneyChange(tradeInfo.TargetMoneyPutup));
            target.Money -= tradeInfo.TargetMoneyPutup;
            tasksTarget.Add(new MoneyChange(-tradeInfo.TargetMoneyPutup));
        }

        // Handle Items from Owner
        foreach (var offer in tradeInfo.OwnerItems)
        {
            if (MoveOfferToBag(target, offer, tasksOwner, tasksTarget) != 0)
                hasErrors++;
        }
        // Handle Items from Target
        foreach (var offer in tradeInfo.TargetItems)
        {
            if (MoveOfferToBag(owner, offer, tasksTarget, tasksOwner) != 0)
                hasErrors++;
        }

        // Trade complete, remove ID and send item task packets
        _trades.Remove(tradeId);
        owner.SendPacket(new SCTradeMadePacket(ItemTaskType.Trade, tasksOwner, []));
        target.SendPacket(new SCTradeMadePacket(ItemTaskType.Trade, tasksTarget, []));
        Logger.Info($"Trade Id:{tradeId} finished. Owner {owner.Name} ({owner.Id}) Items/Money: {tradeInfo.OwnerItems.Count}/{tradeInfo.OwnerMoneyPutup} <=> Target {target.Name} ({target.Id}) Items/Money: {tradeInfo.TargetItems.Count}/{tradeInfo.TargetMoneyPutup}");
        if (hasErrors > 0)
        {
            Logger.Error($"{hasErrors}item(s) could not be trade for tradeId: {tradeId} between {owner.Name} ({owner.Id}) and {target.Name} ({target.Id}), possible exploit or modified client!");
        }
    }

    /// <summary>
    /// Checks that every offered stack still exists in the giver's bag with the offered amount.
    /// </summary>
    private static bool ValidateOffers(IEnumerable<TradeOffer> offers)
    {
        foreach (var offer in offers)
        {
            var item = offer.Item;
            if (item?.HoldingContainer == null ||
                item.HoldingContainer.ContainerType != SlotType.Inventory ||
                offer.Amount <= 0 ||
                item.Count < offer.Amount)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Moves one (possibly partial) offer from the giver's bag to the receiver's bag.
    /// </summary>
    /// <returns>0 on success, -1 when the move failed.</returns>
    private static int MoveOfferToBag(Character receiver, TradeOffer offer,
        List<ItemTask> giverTasks, List<ItemTask> receiverTasks)
    {
        var item = offer.Item;
        if (item?.HoldingContainer == null || offer.Amount <= 0 || item.Count < offer.Amount)
            return -1;

        if (offer.Amount == item.Count)
        {
            if (!receiver.Inventory.Bag.AddOrMoveExistingItem(ItemTaskType.Trade, item))
                return -1;
            giverTasks.Add(new ItemRemove(item));
            receiverTasks.Add(new ItemAdd(item));
            return 0;
        }

        var split = ItemManager.Instance.Create(item.TemplateId, offer.Amount, item.Grade);
        if (split == null)
        {
            Logger.Error($"Trade split failed for item template {item.TemplateId} x{offer.Amount}.");
            return -1;
        }

        split.ItemFlags = item.ItemFlags;
        split.CreateTime = item.CreateTime;
        split.LifespanMins = item.LifespanMins;
        split.MadeUnitId = item.MadeUnitId;
        split.UnpackTime = item.UnpackTime;
        split.UnsecureTime = item.UnsecureTime;
        split.ChargeUseSkillTime = item.ChargeUseSkillTime;
        split.ExpirationTime = item.ExpirationTime;
        split.DetailType = item.DetailType;

        if (!receiver.Inventory.Bag.AddOrMoveExistingItem(ItemTaskType.Trade, split))
        {
            ItemManager.Instance.ReleaseId(split.Id);
            return -1;
        }

        var sourceContainer = item.HoldingContainer;
        item.Count -= offer.Amount;
        if (item.Count <= 0)
        {
            sourceContainer.RemoveItem(ItemTaskType.Trade, item, true);
            giverTasks.Add(new ItemRemove(item));
        }
        else
        {
            giverTasks.Add(new ItemCountUpdate(item, -offer.Amount));
        }

        receiverTasks.Add(new ItemAdd(split));
        return 0;
    }
}
