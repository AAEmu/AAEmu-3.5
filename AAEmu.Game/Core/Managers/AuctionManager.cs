using System.Collections.Concurrent;
using System.Text;

using AAEmu.Commons.Utils;
using AAEmu.Commons.Utils.DB;
using AAEmu.Game.Core.Managers.Id;
using AAEmu.Game.Core.Managers.World;
using AAEmu.Game.Core.Packets.G2C;
using AAEmu.Game.Models.Game;
using AAEmu.Game.Models.Game.Achievement.Enums;
using AAEmu.Game.Models.Game.Auction;
using AAEmu.Game.Models.Game.Auction.Templates;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.Items;
using AAEmu.Game.Models.Game.Items.Actions;
using AAEmu.Game.Models.Game.Mails;

using MySql.Data.MySqlClient;

using NLog;

namespace AAEmu.Game.Core.Managers;

public class AuctionManager(IItemManager itemManager, INameManager nameManager, IAuctionIdManager auctionIdManager,
    ILocalizationManager localizationManager, ITaskManager taskManager, IAccountManager accountManager)
    : Singleton<AuctionManager>, IAuctionManager
{
    private static Logger Logger { get; } = LogManager.GetCurrentClassLogger();

    public ConcurrentDictionary<ulong, AuctionLot> AuctionLots { get; } = [];
    public ConcurrentBag<long> _deletedAuctionItemIds { get; } = [];

    private static readonly int MaxListingFee = 1000000; // 100g, 100 copper coins = 1 silver, 100 silver = 1 gold.

    // The AAC client can send either duration group for the regular auction UI.
    private static int GetDurationSlot(AuctionDuration duration) =>
        (byte)duration is >= 8 and <= 11 ? (byte)duration - 8 : (byte)duration;

    internal static int CalculateListingFee(AuctionLot lot) =>
        (int)Math.Min(lot.DirectMoney * .01 * (GetDurationSlot(lot.Duration) + 1), MaxListingFee);

    private void RemoveAuctionLotSold(AuctionLot itemToRemove, string buyer, int soldAmount)
    {
        if (AuctionLots.ContainsKey(itemToRemove.Id))
        {
            var newItem = itemManager.GetItemByItemId(itemToRemove.Item.Id);
            if (newItem != null)
            {
                /*
                var itemList = new Item[10].ToList();
                itemList[0] = newItem;
                */

                var moneyAfterFee = soldAmount * .9;
                /*
                var moneyToSend = new int[3];
                moneyToSend[0] = (int)moneyAfterFee;
                */

                var recalculatedFee = CalculateListingFee(itemToRemove);

                if (itemToRemove.ClientName != "")
                {
                    var sellMail = new MailForAuction(newItem, itemToRemove.ClientId, soldAmount, recalculatedFee);
                    sellMail.FinalizeForSaleSeller((int)moneyAfterFee, (int)(soldAmount - moneyAfterFee));
                    sellMail.Send();
                    NotifySeller(itemToRemove.ClientId, 1, newItem.TemplateId, soldAmount);
                }

                var buyMail = new MailForAuction(newItem, itemToRemove.ClientId, soldAmount, recalculatedFee);
                var buyerId = nameManager.GetCharacterId(buyer);
                buyMail.FinalizeForSaleBuyer(buyerId);
                buyMail.Send();
            }

            RemoveAuctionLot(itemToRemove);

            // Auction achievements: credit the online buyer and seller. Offline parties are paid
            // by mail and catch up from their character state at the next entry.
            var buyerCharacter = WorldManager.Instance.GetAllCharacters().FirstOrDefault(c => c.Name == buyer);
            if (buyerCharacter != null)
                AchievementManager.Instance.ReportAuctionBought(buyerCharacter);

            var sellerCharacter = WorldManager.Instance.GetCharacterById(itemToRemove.ClientId);
            if (sellerCharacter != null)
                AchievementManager.Instance.ReportAuctionSold(sellerCharacter);
        }
    }

    private void RemoveAuctionLotFail(AuctionLot itemToRemove)
    {
        if (!AuctionLots.ContainsKey(itemToRemove.Id))
            return;

        if (itemToRemove.BidderName != "") // Player won the bid
        {
            RemoveAuctionLotSold(itemToRemove, itemToRemove.BidderName, itemToRemove.BidMoney);
            return;
        }

        // Item did not sell by end of the timer.
        var newItem = itemManager.GetItemByItemId(itemToRemove.Item.Id);
        if (newItem != null)
        {
            // var itemList = new Item[10].ToList();
            // itemList[0] = newItem;

            // TODO: Read this from saved data
            var recalculatedFee = CalculateListingFee(itemToRemove);

            if (itemToRemove.ClientName != "")
            {
                var failMail = new MailForAuction(newItem, itemToRemove.ClientId, itemToRemove.DirectMoney,
                    recalculatedFee);
                failMail.FinalizeForFail();
                failMail.Send();
            }
        }

        RemoveAuctionLot(itemToRemove);
    }

    public void CancelAuctionLot(Character player, ulong auctionId)
    {
        var auctionLot = GetAuctionLotFromId(auctionId);
        if (auctionLot == null)
        {
            Logger.Warn($"AuctionLot with ID {auctionId} not found.");
            return;
        }

        lock (auctionLot.MutationLock)
        {
            if (GetAuctionLotFromId(auctionId) != auctionLot)
                return;
            if (auctionLot.BidderName != "") // Someone has already bid on the item and we do not want to remove it
            {
                Logger.Warn($"AuctionLot with ID {auctionId} has already been bid on.");
                return;
            }

            var newItem = itemManager.Create(auctionLot.Item.TemplateId, auctionLot.Item.Count, auctionLot.Item.Grade);
            if (newItem != null)
            {
                // TODO: Read this from saved data
                var recalculatedFee = CalculateListingFee(auctionLot);
                var cancelMail = new MailForAuction(newItem, auctionLot.ClientId, auctionLot.DirectMoney, recalculatedFee);
                cancelMail.FinalizeForCancel();
                cancelMail.Send();
            }

            RemoveAuctionLot(auctionLot);
            player.SendPacket(new SCAuctionCanceledPacket(auctionLot));
        }
    }

    private AuctionLot GetAuctionLotFromId(ulong auctionId)
    {
        return AuctionLots.GetValueOrDefault(auctionId);
    }

    public void BidOnAuctionLot(Character player, uint auctioneerId, uint auctioneerId2, AuctionLot lot, AuctionBid bid)
    {
        using var operation = PersistenceOperationScope.Enter();

        if (player == null || lot == null || bid == null)
        {
            Logger.Warn("Invalid arguments passed to BidOnAuctionLot.");
            return;
        }

        var auctionLot = GetAuctionLotFromId(lot.Id);
        if (auctionLot == null)
        {
            Logger.Warn("Invalid auctionItem passed to BidOnAuctionLot.");
            Logger.Warn($"AuctionLot with ID {lot.Id} not found in the list.");
            return;
        }

        lock (auctionLot.MutationLock)
        {
            if (GetAuctionLotFromId(lot.Id) != auctionLot)
                return;

            if (auctionLot.DirectMoney > 0 && bid.Money >= auctionLot.DirectMoney)
                BuyOutAuctionLot(player, auctionLot);
            else if (bid.Money > auctionLot.BidMoney)
                ApplyAuctionBid(player, auctionLot, bid);
        }
    }

    private void BuyOutAuctionLot(Character player, AuctionLot lot)
    {
        var price = lot.DirectMoney;
        if (lot.Item == null || itemManager.GetItemByItemId(lot.Item.Id) == null)
            return;

        // A bidder buying out its own lot already has its bid escrowed: charge only the
        // difference and do not send a refund mail to yourself.
        var selfOutbid = AuctionBidRules.IsSelfOutbid(player.Id, lot.BidderId, lot.BidMoney);
        var debit = AuctionBidRules.DebitFor(price, player.Id, lot.BidderId, lot.BidMoney);

        // Take the money before anything is removed; a refused debit aborts the buyout.
        if (debit > 0 && !player.SubtractMoney(SlotType.Inventory, debit, ItemTaskType.DepositMoney))
            return;

        var result = new AuctionBid
        {
            LotId = lot.Id, WorldId = (byte)player.Transform.WorldId,
            BidderId = player.Id, BidderName = player.Name, Money = price
        };
        player.SendPacket(new SCAuctionBidPacket(result, true, lot.Item.TemplateId));

        if (lot.BidderId != 0 && !selfOutbid)
        {
            var refund = new MailForAuction(lot.Item.TemplateId, lot.ClientId, price, 0);
            refund.FinalizeForBidFail(lot.BidderId, lot.BidMoney);
            refund.Send();
        }

        RemoveAuctionLotSold(lot, player.Name, price);
    }

    private void ApplyAuctionBid(Character player, AuctionLot auctionLot, AuctionBid bid)
    {
        // Raising your own bid only costs the difference; the earlier amount is already
        // escrowed, so it must not be mailed back to the same bidder.
        var selfOutbid = AuctionBidRules.IsSelfOutbid(player.Id, auctionLot.BidderId, auctionLot.BidMoney);
        var debit = AuctionBidRules.DebitFor(bid.Money, player.Id, auctionLot.BidderId, auctionLot.BidMoney);

        // Take the money first. Without it the lot must not record the bid (the old code
        // updated the lot and answered success even when the debit failed).
        if (debit > 0 && !player.SubtractMoney(SlotType.Inventory, debit, ItemTaskType.Auction))
            return;

        if (auctionLot.BidderName != "" && auctionLot.BidderId != 0 && !selfOutbid)
        {
            // TODO: Read this from saved data
            var recalculatedFee = CalculateListingFee(auctionLot);
            var refund = new MailForAuction(auctionLot.Item.TemplateId, auctionLot.ClientId, auctionLot.DirectMoney, recalculatedFee);
            refund.FinalizeForBidFail(auctionLot.BidderId, auctionLot.BidMoney);
            refund.Send();
        }

        bid.BidderName = player.Name;
        bid.BidderId = player.Id;
        bid.WorldId = (byte)player.Transform.WorldId;

        auctionLot.BidderName = bid.BidderName;
        auctionLot.BidderId = bid.BidderId;
        auctionLot.BidWorldId = bid.WorldId;
        auctionLot.BidMoney = bid.Money;

        player.SendPacket(new SCAuctionBidPacket(bid, false, auctionLot.Item.TemplateId));
        auctionLot.IsDirty = true;

        NotifySeller(auctionLot.ClientId, 0, auctionLot.Item.TemplateId, bid.Money);
    }

    /// <summary>Sends a live notice to an online seller (0 = bid, 1 = bought).</summary>
    private void NotifySeller(uint sellerId, byte messageType, uint itemTemplateId, int money)
    {
        var seller = WorldManager.Instance.GetCharacterById(sellerId);
        seller?.SendPacket(new SCAuctionMessagePacket(messageType, itemTemplateId, money));
    }

    public void GetBidAuctionLots(Character player, int page)
    {
        var searchedArticles = AuctionLots.Values.Where(lot => lot.BidderId == player.Id).ToList();
        if (searchedArticles.Count <= 0)
        {
            player.SendPacket(new SCAuctionSearchedPacket(0, 0, [], (short)ErrorMessageType.NoErrorMessage, DateTime.UtcNow));
            return;
        }

        var articles = SortArticles(searchedArticles, AuctionSearchSortKind.Default, AuctionSearchSortOrder.Asc).ToArray();
        var dividedLists = Helpers.SplitArray(articles, 9); // Разделяем массив на массивы по 9 значений
           
        if (page < 0 || page >= dividedLists.Length) //Stops client DC when requesting an out-of-bounds page
        {
            Logger.Warn($"[AH-BIDS] {player.Name} requested an out-of-bounds page: {page}/{dividedLists.Length - 1}");
            player.SendPacket(new SCAuctionSearchedPacket(page, 0, [], (short)ErrorMessageType.NoErrorMessage, DateTime.UtcNow));
            return;
        }
        player.SendPacket(new SCAuctionSearchedPacket(page, dividedLists[page].Length, dividedLists[page].ToList(), (short)ErrorMessageType.NoErrorMessage, DateTime.UtcNow));
    }

    private AuctionLot GetCheapestAuctionLot(uint templateId)
    {
        var tempList = AuctionLots.Values.Where(lot => lot.Item.TemplateId == templateId).ToList();
        if (tempList.Count <= 0)
        {
            return null;
        }

        tempList = tempList.OrderBy(x => x.DirectMoney).ToList();

        return tempList.First();
    }

    public void CheapestAuctionLot(Character player, uint templateId, byte itemGrade = 0)
    {
        var DirectMoney = 0;
        var cheapestItem = GetCheapestAuctionLot(templateId);
        if (cheapestItem != null)
        {
            DirectMoney = cheapestItem.DirectMoney;
        }

        player.SendPacket(new SCAuctionLowestPricePacket(templateId, itemGrade, DirectMoney));
    }

    private string GetLocalizedItemNameById(uint id)
    {
        return localizationManager.Get("items", "name", id, itemManager.GetTemplate(id).Name ?? "");
    }

    /* Unused

    private ulong GetNextId()
    {
        if (AuctionLots.Count == 0)
            return 1;

        var maxId = AuctionLots.Max(item => item.Id);
        if (maxId == ulong.MaxValue)
            throw new OverflowException("No more IDs available.");

        return maxId + 1;
    }
    */

    private void RemoveAuctionLot(AuctionLot itemToRemove)
    {
        if (!AuctionLots.TryRemove(new KeyValuePair<ulong, AuctionLot>(itemToRemove.Id, itemToRemove)))
            return;

        _deletedAuctionItemIds.Add((long)itemToRemove.Id);
        auctionIdManager.ReleaseId((uint)itemToRemove.Id);
    }

    public void AddAuctionLot(AuctionLot lot)
    {
        if (!AuctionLots.TryAdd(lot.Id, lot))
        {
            Logger.Warn($"Unable to add Auction Lot with Id {lot.Id}, possible duplicate Id");
        }
    }

    public void UpdateAuctionHouse()
    {
        Logger.Trace("Updating Auction House!");
        var itemsToRemove = AuctionLots.Values.Where(c => DateTime.UtcNow > c.EndTime).ToList();

        foreach (var item in itemsToRemove)
        {
            lock (item.MutationLock)
            {
                if (GetAuctionLotFromId(item.Id) != item)
                    continue;
                if (item.BidderId != 0)
                    RemoveAuctionLotSold(item, item.BidderName, item.BidMoney);
                else
                    RemoveAuctionLotFail(item);
            }
        }
    }

    public AuctionLot CreateAuctionLot(uint playerId, string playerName, Item itemToList, int startPrice, int buyoutPrice, AuctionDuration duration, int minStack = 1, int maxStack = 1)
    {
        ulong timeLeft;
        switch ((AuctionDuration)GetDurationSlot(duration))
        {
            case AuctionDuration.AuctionDuration6Hours:
                timeLeft = 6; // 6 hours
                break;
            case AuctionDuration.AuctionDuration12Hours:
                timeLeft = 12;
                break;
            case AuctionDuration.AuctionDuration24Hours:
                timeLeft = 24; // 24 hours
                break;
            case AuctionDuration.AuctionDuration48Hours:
                timeLeft = 48; // 48 hours
                break;
            default:
                timeLeft = 6; // default to 6 hours
                break;
        }

        var now = DateTime.UtcNow;
        var newAuctionLot = new AuctionLot
        {
            Id = auctionIdManager.GetNextId(), Duration = duration, Item = itemToList, EndTime = now.AddHours(timeLeft),
            WorldId = 1,
            ClientId = playerId,
            ClientName = playerName,
            StartMoney = startPrice,
            DirectMoney = buyoutPrice,
            PostDate = now,
            BidWorldId = 255,
            BidderId = 0,
            BidderName = "",
            BidMoney = 0,
            Extra = 0,
            //MinStack = minStack, // added in 5+
            //MaxStack = maxStack, // added in 5+
            IsDirty = true
        };

        return newAuctionLot;
    }

    /// <summary>
    /// Загружает активные лоты аукциона из таблицы <c>auction_house</c> БД MySQL.
    /// </summary>
    /// <remarks>
    /// Поля таблицы <c>auction_house</c>, используемые при загрузке:
    /// <c>id</c>, <c>duration</c>, <c>item_id</c>, <c>post_date</c>, <c>end_time</c>,
    /// <c>world_id</c>, <c>client_id</c>, <c>client_name</c>, <c>start_money</c>,
    /// <c>direct_money</c>, <c>bid_world_id</c>, <c>bidder_id</c>, <c>bidder_name</c>,
    /// <c>bid_money</c>, <c>extra</c>.
    /// compact.sqlite3 / compact.server.table.sqlite3 не используются.
    /// Обрабатываемые пакеты (x2game 3.5.0.3):
    /// CSAuctionPost_0x136, CSAuctionSearch_0x033, CSAuctionMyBidList_0x0EA,
    /// CSAuctionLowestPrice_0x15A, SCAuctionPosted_0x0E1, SCAuctionCanceled_0x0BB,
    /// SCAuctionBid_0x264, SCAuctionSearched_0x219, SCAuctionLowestPrice_0x0EF.
    /// </remarks>
    public void Load()
    {
        try
        {
            AuctionLots.Clear();
            _deletedAuctionItemIds.Clear();

            using (var connection = MySQL.CreateConnection())
            {
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = "SELECT * FROM auction_house";
                    command.Prepare();
                    using (var reader = command.ExecuteReader())
                    {
                        while (reader.Read())
                        {
                            var auctionLot = new AuctionLot
                            {
                                Id = reader.GetUInt64("id"),
                                Duration = (AuctionDuration)reader.GetByte("duration"),
                                Item = itemManager.GetItemByItemId(reader.GetUInt32("item_id")),
                                PostDate = reader.GetDateTime("post_date"),
                                EndTime = reader.GetDateTime("end_time"),
                                WorldId = reader.GetByte("world_id"),
                                ClientId = reader.GetUInt32("client_id"),
                                ClientName = reader.GetString("client_name"),
                                StartMoney = reader.GetInt32("start_money"),
                                DirectMoney = reader.GetInt32("direct_money"),
                                BidWorldId = (byte)reader.GetInt32("bid_world_id"),
                                BidderId = reader.GetUInt32("bidder_id"),
                                BidderName = reader.GetString("bidder_name"),
                                BidMoney = reader.GetInt32("bid_money"),
                                Extra = reader.GetInt32("extra"),
                                //MinStack = reader.GetInt32("min_stack"), // added in 5+
                                //MaxStack = reader.GetInt32("max_stack") // added in 5+
                            };

                            AddAuctionLot(auctionLot);
                        }
                    }
                }
            }
            var auctionTask = new AuctionHouseTask();
            taskManager.Schedule(auctionTask, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(5));
        }
        catch (Exception ex)
        {
            Logger.Error($"Failed to load auction data: {ex.Message}");
        }
    }

    public (int, int) Save(MySqlConnection connection, MySqlTransaction transaction)
    {
        var deletedCount = 0;
        var updatedCount = 0;

        if (!_deletedAuctionItemIds.IsEmpty)
        {
            using (var command = connection.CreateCommand())
            {
                command.Connection = connection;
                command.Transaction = transaction;
                command.CommandText = "DELETE FROM auction_house WHERE `id` IN(" + string.Join(",", _deletedAuctionItemIds) + ")";
                command.Prepare();
                deletedCount = command.ExecuteNonQuery();
            }
            _deletedAuctionItemIds.Clear();
        }

        var dirtyItems = AuctionLots.Values.Where(c => c.IsDirty == true);
        foreach (var lot in dirtyItems)
        {
            if (lot.Item == null)
                continue;

            if (lot.Item.SlotType == SlotType.None)
            {
                if (lot.Item.OwnerId <= 0)
                    continue;

                if (lot.Item.HoldingContainer != null)
                {
                    lot.Item.SlotType = itemManager.GetContainerSlotTypeByContainerId(lot.Item.HoldingContainer.ContainerId);
                }

                if (lot.Item.SlotType != SlotType.None)
                {
                    Logger.Warn($"Slot type for {lot.Item.Id} was None, changing to {lot.Item.SlotType}");
                }
                else
                {
                    continue;
                }
            }
            if (!Enum.IsDefined(typeof(SlotType), lot.Item.SlotType))
            {
                Logger.Warn($"Found SlotType.{lot.Item.SlotType} in itemslist, skipping ID:{lot.Item.Id} - Template:{lot.Item.TemplateId}");
                continue;
            }

            var details = new Commons.Network.PacketStream();
            lot.Item.WriteDetails(details);

            using (var command = connection.CreateCommand())
            {
                command.Connection = connection;
                command.Transaction = transaction;
                command.CommandText = BuildInsertQuery(lot);
                AddParametersToCommand(command, lot);
                command.Prepare();
                updatedCount += command.ExecuteNonQuery();
                lot.IsDirty = false;
            }
        }

        return (updatedCount, deletedCount);
    }

    private string BuildInsertQuery(AuctionLot lot)
    {
        var sb = new StringBuilder();
        sb.Append("REPLACE INTO auction_house(");
        sb.Append("`id`, `duration`, `item_id`, `post_date`, `stack_size`, `end_time`, ");
        sb.Append("`world_id`, `client_id`, `client_name`, `start_money`, `direct_money`, ");
        sb.Append("`bid_world_id`, `bidder_id`, `bidder_name`, `bid_money`, `extra`");
        sb.Append(") VALUES (");
        sb.Append("@id, @duration, @item_id, @post_date, @stack_size, @end_time, ");
        sb.Append("@world_id, @client_id, @client_name, @start_money, @direct_money, ");
        sb.Append("@bid_world_id, @bidder_id, @bidder_name, @bid_money, @extra");
        sb.Append(" )");

        return sb.ToString();
    }

    private void AddParametersToCommand(MySqlCommand command, AuctionLot lot)
    {
        command.Parameters.AddWithValue("@id", lot.Id);
        command.Parameters.AddWithValue("@duration", (byte)lot.Duration);
        command.Parameters.AddWithValue("@item_id", lot.Item.Id);
        command.Parameters.AddWithValue("@post_date", lot.PostDate);
        command.Parameters.AddWithValue("@stack_size", lot.Item.Count);
        command.Parameters.AddWithValue("@end_time", lot.EndTime);
        command.Parameters.AddWithValue("@world_id", lot.WorldId);
        command.Parameters.AddWithValue("@client_id", lot.ClientId);
        command.Parameters.AddWithValue("@client_name", lot.ClientName);
        command.Parameters.AddWithValue("@start_money", lot.StartMoney);
        command.Parameters.AddWithValue("@direct_money", lot.DirectMoney);
        command.Parameters.AddWithValue("@bid_world_id", lot.BidWorldId);
        command.Parameters.AddWithValue("@bidder_id", lot.BidderId);
        command.Parameters.AddWithValue("@bidder_name", lot.BidderName);
        command.Parameters.AddWithValue("@bid_money", lot.BidMoney);
        command.Parameters.AddWithValue("@extra", lot.Extra);
        //command.Parameters.AddWithValue("@min_stack", lot.MinStack); // added in 5+
        //command.Parameters.AddWithValue("@max_stack", lot.MaxStack); // added in 5+
    }

    private List<AuctionLot> SortArticles(List<AuctionLot> articles, AuctionSearchSortKind kind, AuctionSearchSortOrder order)
    {
        var sortedArticles = articles.AsQueryable();

        switch (kind)
        {
            case AuctionSearchSortKind.BidPrice:
                sortedArticles = order == AuctionSearchSortOrder.Asc
                    ? sortedArticles.OrderBy(o => o.BidMoney)
                    : sortedArticles.OrderByDescending(o => o.BidMoney);
                break;
            case AuctionSearchSortKind.DirectPrice:
                sortedArticles = order == AuctionSearchSortOrder.Asc
                    ? sortedArticles.OrderBy(o => o.DirectMoney)
                    : sortedArticles.OrderByDescending(o => o.DirectMoney);
                break;
            case AuctionSearchSortKind.ExpireDate:
                sortedArticles = order == AuctionSearchSortOrder.Asc
                    ? sortedArticles.OrderBy(o => o.EndTime)
                    : sortedArticles.OrderByDescending(o => o.EndTime);
                break;
            case AuctionSearchSortKind.ItemLevel:
                sortedArticles = order == AuctionSearchSortOrder.Asc
                    ? sortedArticles.OrderBy(o => o.Item.Template.Level)
                    : sortedArticles.OrderByDescending(o => o.Item.Template.Level);
                break;
        }

        return sortedArticles.ToList();
    }

    public void SearchAuctionLots(Character player, AuctionSearch search)
    {
        var searchedArticles = new List<AuctionLot>();

        var detectedLanguage = LanguageDetector.DetectLanguage(search.Keyword);
        Logger.Info($"Detected language for keyword '{search.Keyword}': {detectedLanguage}");

        foreach (var (lotId, lot) in AuctionLots)
        {
            var template = lot.Item.Template;
            var settings = template.AuctionSettings;

            template.Name = GetLocalizedItemNameById(template.Id);

            // Проверка по ClientId
            if (search.ClientId != 0 && lot.ClientId != search.ClientId)
            {
                continue;
            }

            // Проверка по ключевому слову
            if (!string.IsNullOrEmpty(search.Keyword))
            {
                var itemName = template.Name.ToLower();
                var keyword = search.Keyword.ToLower();

                if (search.ExactMatch)
                {
                    if (itemName != keyword)
                    {
                        continue;
                    }
                }
                else
                {
                    if (!itemName.Contains(keyword))
                    {
                        continue;
                    }
                }
            }
            else
            {
                // Проверка по категориям и другим параметрам
                if (settings.CategoryA != search.CategoryA && search.CategoryA != 0)
                {
                    continue;
                }

                if (settings.CategoryB != search.CategoryB && search.CategoryB != 0)
                {
                    continue;
                }

                if (settings.CategoryC != search.CategoryC && search.CategoryC != 0)
                {
                    continue;
                }

                if (lot.Item.Grade != search.Grade && search.Grade != 0)
                {
                    continue;
                }

                if (template.Level > search.MaxItemLevel && search.MaxItemLevel != 0)
                {
                    continue;
                }

                if (template.Level < search.MinItemLevel && search.MinItemLevel != 0)
                {
                    continue;
                }
            }

            searchedArticles.Add(lot);
        }

        if (searchedArticles.Count == 0)
        {
            player.SendPacket(new SCAuctionSearchedPacket(0, 0, [], (short)ErrorMessageType.NoErrorMessage, DateTime.UtcNow));
            return;
        }

        var articles = SortArticles(searchedArticles, search.SortKind, search.SortOrder).ToArray();
        var dividedLists = Helpers.SplitArray(articles, 9); // Разделяем массив на массивы по 9 значений

        if (search.Page < 0 || search.Page >= dividedLists.Length) // Stops client DC when requesting an out-of-bounds page
        {
            Logger.Warn($"[AH] {player.Name} requested an out-of-bounds page: {search.Page}/{dividedLists.Length - 1}");
            player.SendPacket(new SCAuctionSearchedPacket(search.Page, 0, [], (short)ErrorMessageType.NoErrorMessage, DateTime.UtcNow));
            return;
        }
        player.SendPacket(new SCAuctionSearchedPacket(search.Page, dividedLists[search.Page].Length, dividedLists[search.Page].ToList(), (short)ErrorMessageType.NoErrorMessage, DateTime.UtcNow));
    }

    public void PostLotOnAuction(Character player, uint npcId, uint npcId2, ulong itemId, int startPrice, int buyoutPrice, AuctionDuration duration)
    {
        if (player == null)
            return;

        var postingAccess = accountManager.GetAuctionPostingAccess(player.AccountId);
        if (postingAccess is not { CanPost: true })
        {
            player.SendErrorMessage(postingAccess == null
                ? ErrorMessageType.AucServiceUnavailable
                : ErrorMessageType.AucPostNonAuthority);
            return;
        }

        var item = itemManager.GetItemByItemId(itemId);
        if (item == null)
        {
            return;
        }

        var lot = CreateAuctionLot(player.Id, player.Name, item, startPrice, buyoutPrice, duration);
        if (lot == null)
        {
            return;
        }

        var auctionFee = CalculateListingFee(lot);

        // Deduct AH fee (but only if it's actually generated from an in-game player)
        if (!player.ChangeMoney(SlotType.Inventory, -auctionFee))
        {
            player.SendErrorMessage(ErrorMessageType.CanNotPutupMoney);
            return;
        }

        player?.Inventory.AuctionAttachments.AddOrMoveExistingItem(ItemTaskType.Auction, item);

        AddAuctionLot(lot);
        player?.SendPacket(new SCAuctionPostedPacket(lot));
    }

    private class LanguageDetector
    {
        // private static readonly string[] CyrillicLanguages = ["ru", "uk", "bg", "sr", "mk"];
        // private static readonly string[] LatinLanguages = ["en", "es", "fr", "de", "it"];

        public static string DetectLanguage(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return "unknown";
            }

            // Проверка на кириллицу
            if (text.Any(c => IsCyrillic(c)))
            {
                return "ru"; // Предполагаем русский язык, если есть кириллические символы
            }

            // Проверка на латиницу
            if (text.Any(c => IsLatin(c)))
            {
                return "en"; // Предполагаем английский язык, если есть латинские символы
            }

            return "unknown";
        }

        private static bool IsCyrillic(char c)
        {
            return (c >= '\u0400' && c <= '\u04FF') || (c >= '\u0500' && c <= '\u052F');
        }

        private static bool IsLatin(char c)
        {
            return (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z');
        }
    }
}
