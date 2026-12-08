using AAEmu.Commons.Utils;
using AAEmu.Game.Core.Managers.UnitManagers;
using AAEmu.Game.Models;
using AAEmu.Game.Models.Game;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.Items;
using AAEmu.Game.Models.Game.Items.Actions;
using AAEmu.Game.Models.Game.Items.Templates;
using AAEmu.Game.Models.Game.Mails;
using AAEmu.Game.Models.Game.NPChar;
using AAEmu.Game.Models.Game.Skills;
using AAEmu.Game.Models.Game.Trading;
using AAEmu.Game.Models.Tasks.Specialty;
using AAEmu.Game.Utils;
using AAEmu.Game.Utils.DB;
using NLog;

namespace AAEmu.Game.Core.Managers.World;

/// <summary>
/// Менеджер специальной торговли, загружающий данные из таблиц
/// <c>specialties</c>, <c>specialty_bundle_items</c> и <c>specialty_npcs</c> БД <c>compact.sqlite3</c>.
/// </summary>
public class SpecialtyManager : Singleton<SpecialtyManager>, ISpecialtyManager
{
    private static Logger Logger { get; } = LogManager.GetCurrentClassLogger();
    private const int RegionalGoldSaleBaseLabor = 110;
    private const int OtherSaleLabor = 60;

    private Dictionary<uint, Specialty> _specialties;
    private Dictionary<uint, Dictionary<uint, SpecialtyBundleItem>> _specialtyBundleItemsByBundle;
    private Dictionary<uint, SpecialtyNpc> _specialtyNpc;

    private readonly Lock _ratioLock = new();
    //                 itemId           zoneGroupId
    private Dictionary<uint, Dictionary<uint, double>> _priceRatios;
    //                 itemId           zoneId
    private Dictionary<uint, Dictionary<uint, int>> _soldPackAmountInTick;

    public void Load()
    {
        _specialties = [];
        _specialtyBundleItemsByBundle = [];
        _specialtyNpc = [];
        _soldPackAmountInTick = [];

        _priceRatios = [];

        Logger.Info("SpecialtyManager is loading...");

        ItemManager.Instance.OnItemsLoaded += OnItemsLoaded;

        using (var connection = SQLite.CreateConnection())
        {
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT * FROM specialties";
                command.Prepare();
                using (var reader = new SQLiteWrapperReader(command.ExecuteReader()))
                {
                    while (reader.Read())
                    {
                        var template = new Specialty
                        {
                            Id = reader.GetUInt32("id"),
                            RowZoneGroupId = reader.GetUInt32("row_zone_group_id"),
                            ColZoneGroupId = reader.GetUInt32("col_zone_group_id"),
                            Ratio = reader.GetUInt32("ratio"),
                            Profit = reader.GetUInt32("profit"),
                            VendorExist = reader.GetBoolean("vendor_exist", true)
                        };
                        _specialties.Add(template.Id, template);
                    }
                }
            }

            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT * FROM specialty_bundle_items ORDER BY id";
                command.Prepare();
                using (var reader = new SQLiteWrapperReader(command.ExecuteReader()))
                {
                    while (reader.Read())
                    {
                        var template = new SpecialtyBundleItem
                        {
                            Id = reader.GetUInt32("id"),
                            ItemId = reader.GetUInt32("item_id"),
                            SpecialtyBundleId = reader.GetUInt32("specialty_bundle_id"),
                            Profit = reader.GetUInt32("profit"),
                            Ratio = reader.GetUInt32("ratio")
                        };
                        if (!_specialtyBundleItemsByBundle.TryGetValue(template.SpecialtyBundleId, out var bundle))
                        {
                            bundle = [];
                            _specialtyBundleItemsByBundle.Add(template.SpecialtyBundleId, bundle);
                        }
                        bundle.Add(template.ItemId, template);
                    }
                }
            }

            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT * FROM specialty_npcs";
                command.Prepare();
                using (var reader = new SQLiteWrapperReader(command.ExecuteReader()))
                {
                    while (reader.Read())
                    {
                        var template = new SpecialtyNpc
                        {
                            NpcId = reader.GetUInt32("npc_id"),
                            SpecialtyBundleId = reader.GetUInt32("specialty_bundle_id")
                        };

                        // TODO есть повторы
                        // NpcId    SpecialtyBundleId
                        // 15086	25
                        // 15086	8000009
                        _specialtyNpc.TryAdd(template.NpcId, template);
                    }
                }
            }
        }

        Logger.Info("SpecialtyManager loaded");
    }

    public void Initialize()
    {
        var ratioConsumeTask = new SpecialtyRatioConsumeTask();
        TaskManager.Instance.Schedule(ratioConsumeTask, TimeSpan.FromMinutes(AppConfiguration.Instance.Specialty.RatioDecreaseTickMinutes), TimeSpan.FromMinutes(AppConfiguration.Instance.Specialty.RatioDecreaseTickMinutes));

        var ratioRegenTask = new SpecialtyRatioRegenTask();
        TaskManager.Instance.Schedule(ratioRegenTask, TimeSpan.FromMinutes(AppConfiguration.Instance.Specialty.RatioRegenTickMinutes), TimeSpan.FromMinutes(AppConfiguration.Instance.Specialty.RatioRegenTickMinutes));
    }

    private void OnItemsLoaded(object sender, EventArgs e)
    {
        foreach (var bundle in _specialtyBundleItemsByBundle.Values)
        {
            foreach (var item in bundle.Values)
                item.Item = ItemManager.Instance.GetTemplate(item.ItemId);
        }
    }

    public SpecialtySaleOffer[] GetSpecialtySaleOffers(Character player, uint npcTemplateId)
    {
        if (!_specialtyNpc.TryGetValue(npcTemplateId, out var trader) ||
            !_specialtyBundleItemsByBundle.TryGetValue(trader.SpecialtyBundleId, out var bundle))
            return [];

        var equippedPack = player.Equipment.GetItemBySlot((int)EquipmentItemSlot.Backpack);
        var equippedOffer = equippedPack != null ? bundle.GetValueOrDefault(equippedPack.TemplateId) : null;
        var zoneGroupId = ZoneManager.Instance.GetZoneByKey(player.Transform.ZoneId)?.GroupId ?? 0;
        var npc = NpcManager.Instance.GetTemplate(npcTemplateId);
        var isRegionalGoldTrader = false;
        if (npc is { Specialty: true, SpecialtyCoinId: 0 })
        {
            foreach (var offer in bundle.Values)
            {
                if (offer.Item?.SpecialtyZoneId > 0)
                {
                    isRegionalGoldTrader = true;
                    break;
                }
            }
        }

        lock (_ratioLock)
        {
            if (!isRegionalGoldTrader)
                return equippedOffer?.Item == null ? [] : [CreateSaleOffer(equippedOffer, zoneGroupId, false)];

            var offers = new List<SpecialtySaleOffer>(bundle.Count);
            if (equippedOffer?.Item != null)
                offers.Add(CreateSaleOffer(equippedOffer, zoneGroupId, true));
            foreach (var offer in bundle.Values)
            {
                if (offer != equippedOffer && offer.Item != null)
                    offers.Add(CreateSaleOffer(offer, zoneGroupId, true));
            }
            return offers.ToArray();
        }
    }

    private SpecialtySaleOffer CreateSaleOffer(SpecialtyBundleItem bundleItem, uint zoneGroupId, bool includeDemand)
    {
        InitRatioInZoneForPack(bundleItem.ItemId, zoneGroupId);
        var ratio = (int)Math.Floor(_priceRatios[bundleItem.ItemId][zoneGroupId]);
        var basePrice = bundleItem.Item.Refund + bundleItem.Profit * (bundleItem.Ratio / 1000d);
        var price = includeDemand ? (int)Math.Round(basePrice * ratio / 100d) : (int)Math.Floor(basePrice);
        return new SpecialtySaleOffer(bundleItem.ItemId, price, ratio);
    }

    /// <summary>
    /// Returns the Ration rounded down
    /// </summary>
    /// <param name="player"></param>
    /// <returns></returns>
    public int GetRatioForSpecialty(Character player)
    {
        var backpack = player.Inventory.Equipment.GetItemBySlot((int)EquipmentItemSlot.Backpack);
        if (backpack == null)
            return 0;

        var zoneGroupId = ZoneManager.Instance.GetZoneByKey(player.Transform.ZoneId)?.GroupId ?? 0;

        lock (_ratioLock)
        {
            InitRatioInZoneForPack(backpack.TemplateId, zoneGroupId);
            return (int)Math.Floor(_priceRatios[backpack.TemplateId][zoneGroupId]);
        }
    }

    /// <summary>
    /// Gets a list of items and their current trade-rate for given zones
    /// </summary>
    /// <param name="fromZoneGroupId">Zone where the item was made</param>
    /// <param name="toZoneGroupId">Zone where the item is traded in</param>
    /// <returns></returns>
    public List<(uint, uint)> GetRatiosForTargetRoute(uint fromZoneGroupId, uint toZoneGroupId)
    {
        var res = new List<(uint, uint)>();

        var items = ItemManager.Instance.GetAllItems();
        lock (_ratioLock)
        {
            foreach (var item in items)
            {
                if (item.SpecialtyZoneId != fromZoneGroupId)
                    continue;

                InitRatioInZoneForPack(item.Id, toZoneGroupId);
                res.Add((item.Id, (uint)Math.Floor(_priceRatios[item.Id][toZoneGroupId])));
            }
        }

        return res;
    }

    internal static int GetSaleLaborCost(CharacterActability actability, NpcTemplate npc, ItemTemplate pack)
    {
        return npc is { Specialty: true, SpecialtyCoinId: 0 } && pack.SpecialtyZoneId > 0
            ? actability.GetLaborCost(RegionalGoldSaleBaseLabor, (int)ActabilityType.Commerce)
            : OtherSaleLabor;
    }

    private int GetBasePriceForSpecialty(Character player, uint npcId, out Item backpack, out Npc npc)
    {
        npc = null;
        backpack = player.Inventory.Equipment.GetItemBySlot((int)EquipmentItemSlot.Backpack);
        if (backpack == null)
        {
            player.SendErrorMessage(ErrorMessageType.StoreBackpackNogoods);
            return 0;
        }

        npc = player.ParentWorld.GetNpc(npcId);
        if (npc == null)
        {
            player.SendErrorMessage(ErrorMessageType.InvalidTarget);
            return 0;
        }

        if (MathUtil.CalculateDistance(player.Transform.World.Position, npc.Transform.World.Position) > 2.5)
        {
            player.SendErrorMessage(ErrorMessageType.TooFarAway);
            return 0;
        }

        if (!_specialtyNpc.TryGetValue(npc.TemplateId, out var specialtyNpc))
        {
            player.SendErrorMessage(ErrorMessageType.StoreCantSellSameZone);
            return 0;
        }

        if (!_specialtyBundleItemsByBundle.TryGetValue(specialtyNpc.SpecialtyBundleId, out var bundle) ||
            !bundle.TryGetValue(backpack.TemplateId, out var bundleItem) || bundleItem.Item == null)
        {
            player.SendErrorMessage(ErrorMessageType.Invalid);
            return 0;
        }

        return (int)(Math.Floor(bundleItem.Profit * (bundleItem.Ratio / 1000f)) + bundleItem.Item.Refund);
    }

    public int SellSpecialty(Character player, uint npcObjId)
    {
        lock (player.Inventory.Bag.InventoryMutationGate)
            return SellSpecialtyCore(player, npcObjId);
    }

    private int SellSpecialtyCore(Character player, uint npcObjId)
    {
        if (player.LaborPower < OtherSaleLabor)
        {
            player.SendErrorMessage(ErrorMessageType.NotEnoughLaborPower);
            return 0;
        }

        var basePrice = GetBasePriceForSpecialty(player, npcObjId, out var backpack, out var npc);

        if (basePrice == 0) // We had an error, no need to keep going
            return basePrice;

        var laborCost = GetSaleLaborCost(player.Actability, npc.Template, backpack.Template);
        if (player.LaborPower < laborCost)
        {
            player.SendErrorMessage(ErrorMessageType.NotEnoughLaborPower);
            return 0;
        }

        var priceRatio = GetRatioForSpecialty(player);

        // Our backpack isn't null, we have the NPC, time to calculate the profits

        // TODO: Get crafter ID of trade-pack
        var crafterId = backpack.MadeUnitId != player.Id ? backpack.MadeUnitId : 0;
        var sellerShare = 0.80f; // 80% default, set this to 1f for packs that don't share profit

        var interestRate = 5;

        var finalPriceNoInterest = basePrice * (priceRatio / 100f);
        var interest = finalPriceNoInterest * (interestRate / 100f);
        var amountBonus = 0; // TODO: negotiation bonus
        var finalPrice = finalPriceNoInterest + interest + amountBonus;

        var itemTypeToDeliver = npc.Template.SpecialtyCoinId;
        var amountOfItemsTotalPayout = (int)Math.Round(finalPrice);
        var amountOfItemsSeller = amountOfItemsTotalPayout;
        var amountOfItemsCrafter = 0;
        var amountOfItemsBase = basePrice;

        if (npc.Template.SpecialtyCoinId != 0)
        {
            // Items are listed in the DB at the same rate as "amounts of gold" so the value needs to be divided by 10000
            amountOfItemsTotalPayout = (int)Math.Round(amountOfItemsTotalPayout / 10000f);
            amountOfItemsSeller = (int)Math.Round(amountOfItemsSeller / 10000f);
            amountOfItemsBase = (int)Math.Round(basePrice / 10000f);
        }
        else
        {
            itemTypeToDeliver = (uint)ItemConstants.Coins;
        }

        // TODO: implement a global fsets
        var fsets = new Models.Game.Features.FeatureSet();

        // Split up the profit if needed
        if (crafterId != 0 && crafterId != player.Id && fsets.Check(Models.Game.Features.Feature.backpackProfitShare))
        {
            amountOfItemsSeller = (int)Math.Round(amountOfItemsTotalPayout * sellerShare);
            amountOfItemsCrafter = amountOfItemsTotalPayout - amountOfItemsSeller;
        }

        // Mail for seller
        if (amountOfItemsSeller > 0) // This check is here for if you'd create custom packs that give 100% to crafter and 0% for delivery
        {
            var sellerMail = new MailForSpeciality(player, crafterId, backpack.TemplateId, priceRatio, itemTypeToDeliver, amountOfItemsBase, amountBonus, amountOfItemsSeller, amountOfItemsCrafter, interestRate);
            sellerMail.FinalizeForSeller();
            if (!sellerMail.Send())
            {
                player.SendErrorMessage(ErrorMessageType.MailUnknownFailure);
                return basePrice;
            }
        }

        // Mail for crafter. If seller is not crafter, send a crafter mail as well
        if (amountOfItemsCrafter > 0 && crafterId != 0)
        {
            var crafterMail = new MailForSpeciality(player, crafterId, backpack.TemplateId, priceRatio, itemTypeToDeliver, amountOfItemsBase, amountBonus, amountOfItemsSeller, amountOfItemsCrafter, interestRate);
            crafterMail.FinalizeForCrafter();
            if (!crafterMail.Send())
            {
                player.SendErrorMessage(ErrorMessageType.MailUnknownFailure);
                // return; // don't cancel here if we fail to send mail to crafter
            }
        }

        // Delete the backpack
        player.Inventory.Equipment.ConsumeItem(ItemTaskType.SellBackpack, backpack.TemplateId, 1, backpack);
        // TODO: Calculate proper labor by skill level
        player.ChangeLabor((short)-laborCost, (int)ActabilityType.Commerce);

        AchievementManager.Instance.ReportSpecialtySold(player, backpack.TemplateId, npc.TemplateId);

        // Add one pack sold in this zone during this tick
        var zoneGroupId = ZoneManager.Instance.GetZoneByKey(player.Transform.ZoneId)?.GroupId ?? 0;
        lock (_ratioLock)
        {
            if (!_soldPackAmountInTick.TryGetValue(backpack.TemplateId, out var zoneCounts))
            {
                zoneCounts = [];
                _soldPackAmountInTick.Add(backpack.TemplateId, zoneCounts);
            }
            zoneCounts[zoneGroupId] = zoneCounts.GetValueOrDefault(zoneGroupId) + 1;
        }

        return basePrice;
    }

    public void ConsumeRatio()
    {
        lock (_ratioLock)
        {
            foreach (var (itemId, zoneInfo) in _soldPackAmountInTick)
            {
                foreach (var (zoneGroupId, count) in zoneInfo)
                {
                    if (count <= 0)
                        continue;

                    var ratioDecrease = (int)Math.Ceiling(count * AppConfiguration.Instance.Specialty.RatioDecreasePerPack);
                    InitRatioInZoneForPack(itemId, zoneGroupId);
                    zoneInfo[zoneGroupId] = 0;

                    var initialRatio = _priceRatios[itemId][zoneGroupId];
                    _priceRatios[itemId][zoneGroupId] = Math.Max(AppConfiguration.Instance.Specialty.MinSpecialtyRatio, initialRatio - ratioDecrease);
                }
            }
        }
    }

    public void RegenRatio()
    {
        lock (_ratioLock)
        {
            foreach (var soldPackItems in _soldPackAmountInTick)
            {
                foreach (var soldPacksInZone in soldPackItems.Value)
                {
                    InitRatioInZoneForPack(soldPackItems.Key, soldPacksInZone.Key);
                    var initialRatio = _priceRatios[soldPackItems.Key][soldPacksInZone.Key];
                    _priceRatios[soldPackItems.Key][soldPacksInZone.Key] = Math.Min(
                        AppConfiguration.Instance.Specialty.MaxSpecialtyRatio,
                        initialRatio + AppConfiguration.Instance.Specialty.RatioIncreasePerTick);
                }
            }
        }
    }

    /// <summary>
    /// Makes sure a base rate exists for the given item and zone combination
    /// </summary>
    /// <param name="itemId"></param>
    /// <param name="zoneGroupId"></param>
    private void InitRatioInZoneForPack(uint itemId, uint zoneGroupId)
    {
        if (!_priceRatios.ContainsKey(itemId))
            _priceRatios.Add(itemId, []);

        if (!_priceRatios[itemId].ContainsKey(zoneGroupId))
            _priceRatios[itemId].Add(zoneGroupId, AppConfiguration.Instance.Specialty.MaxSpecialtyRatio);
    }

    // Dummy for tests
    public static int GetValueOfOne()
    {
        return 1;
    }
}
