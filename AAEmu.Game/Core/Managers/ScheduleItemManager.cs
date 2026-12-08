using AAEmu.Commons.Utils;
using AAEmu.Commons.Utils.DB;
using AAEmu.Game.Core.Managers.World;
using AAEmu.Game.Core.Packets.G2C;
using AAEmu.Game.GameData;
using AAEmu.Game.Models.Game;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.Items.Actions;
using AAEmu.Game.Models.Game.Mails;

using MySql.Data.MySqlClient;

using NLog;

namespace AAEmu.Game.Core.Managers;

/// <summary>
/// Account-wide progress and claims for the bottom-bar event timer (<c>schedule_items</c>).
/// </summary>
/// <remarks>
/// Progress is account wide: every character of an account shares one <c>gave</c>/<c>cumulated</c>
/// row and only one clock runs while at least one of them is in world. The HUD row is
/// <c>{u32 schedule id, u8 gave, i32 cumulated, i64 updated}</c> (verified against a 3.5 capture).
/// Rows without a take button (<c>active_take = false</c>) are paid automatically once their term
/// is full; rows with one wait for <see cref="Claim"/>.
/// </remarks>
public class ScheduleItemManager : Singleton<ScheduleItemManager>
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    private const int MaxRowsInPacket = 32;

    private sealed class AccountScheduleState
    {
        public byte Gave;
        public int Cumulated;
        public long Updated;
    }

    private readonly object _sync = new();
    private readonly Dictionary<ulong, Dictionary<uint, AccountScheduleState>> _states = [];
    private readonly HashSet<ulong> _loadedAccounts = [];
    private bool _tickStarted;

    /// <summary>Loads the account state (once), resets a stale day and pushes the HUD rows.</summary>
    public void OnEnterWorld(Character character)
    {
        if (character == null)
            return;

        lock (_sync)
        {
            EnsureLoadedLocked(character.AccountId);
            ResetDailyLocked(character.AccountId, DateTime.UtcNow);
            SendActiveLocked(character);
        }

        EnsureTick();
    }

    /// <summary>Persists the account rows when the last character leaves the world.</summary>
    public void OnLeaveWorld(Character character)
    {
        if (character == null)
            return;

        lock (_sync)
            SaveAccountLocked(character.AccountId);
    }

    /// <summary>
    /// Handles the client's take request (one schedule id). Only rows with a take button and a
    /// full term pay; the receipt is committed only after the item was actually handed over.
    /// </summary>
    public void Claim(Character character, uint scheduleId)
    {
        if (character == null || scheduleId == 0)
            return;

        lock (_sync)
        {
            var definition = ScheduleItemGameData.Instance.Get(scheduleId);
            var now = DateTime.UtcNow;
            if (definition == null || !IsEligible(definition, now) || !definition.ActiveTake)
            {
                Logger.Debug("ScheduleItem: {0} cannot take {1} (missing, closed or silent row)", character.Name, scheduleId);
                return;
            }

            EnsureLoadedLocked(character.AccountId);
            ResetDailyLocked(character.AccountId, now);
            var state = GetOrCreateLocked(character.AccountId, scheduleId);
            if (!CanTake(state, definition))
            {
                SendActiveLocked(character);
                return;
            }

            if (!GrantItem(character, definition))
            {
                Logger.Warn("ScheduleItem: {0} could not be paid {1}x{2} for row {3}", character.Name,
                    definition.ItemCount, definition.ItemId, scheduleId);
                SendActiveLocked(character);
                return;
            }

            state.Gave++;
            state.Cumulated = 0;
            state.Updated = UnixNow(now);
            SaveAccountLocked(character.AccountId);
            SendActiveLocked(character);
            Logger.Info("ScheduleItem: {0} claimed row {1} ({2} gave)", character.Name, scheduleId, state.Gave);
        }
    }

    private void EnsureTick()
    {
        if (_tickStarted)
            return;

        _tickStarted = true;
        TickManager.Instance.OnTick.Subscribe(OnTick, TimeSpan.FromMinutes(1));
    }

    private void OnTick(TimeSpan delta)
    {
        var now = DateTime.UtcNow;
        var groups = WorldManager.Instance.GetAllCharacters()
            .Where(character => character is { IsOnline: true })
            .GroupBy(character => character.AccountId)
            .ToList();
        if (groups.Count == 0)
            return;

        lock (_sync)
        {
            try
            {
                using var connection = MySQL.CreateConnection();
                using var transaction = connection.BeginTransaction();

                foreach (var group in groups)
                {
                    EnsureLoadedLocked(group.Key);
                    ResetDailyLocked(group.Key, now);
                    var accountStates = _states[group.Key];
                    var tickCharacter = group.First();

                    foreach (var definition in ScheduleItemGameData.Instance.All)
                    {
                        if (!IsEligible(definition, now) || definition.TermSeconds <= 0)
                            continue;

                        var state = GetOrCreate(accountStates, definition.Id);
                        state.Cumulated = ScheduleItemRules.TickCumulated(
                            state.Cumulated, definition.GiveTermMinutes, 60);
                        state.Updated = UnixNow(now);

                        // Silent rows have no take button: pay them as soon as the term is full.
                        if (!definition.ActiveTake && CanTake(state, definition) &&
                            GrantItem(tickCharacter, definition))
                        {
                            state.Gave++;
                            state.Cumulated = 0;
                            state.Updated = UnixNow(now);
                        }
                    }

                    SaveAccount(connection, transaction, group.Key);
                }

                transaction.Commit();
            }
            catch (Exception exception)
            {
                // A database that has not received the update must not stop the HUD updates.
                Logger.Error(exception, "ScheduleItem: tick persistence failed");
            }

            foreach (var group in groups)
            {
                foreach (var character in group)
                    SendActiveLocked(character);
            }
        }
    }

    private static bool IsEligible(ScheduleItemDefinition definition, DateTime nowUtc) =>
        definition.ItemId != 0 && definition.ItemCount > 0 && definition.IsOpenAt(nowUtc);

    private static bool CanTake(AccountScheduleState state, ScheduleItemDefinition definition) =>
        ScheduleItemRules.CanTake(state.Gave, definition.GiveMax, state.Cumulated, definition.GiveTermMinutes);

    private static bool GrantItem(Character character, ScheduleItemDefinition definition)
    {
        var bag = character.Inventory?.Bag;
        if (bag == null)
            return false;

        if (bag.SpaceLeftForItem(definition.ItemId) >= definition.ItemCount)
            return bag.AcquireDefaultItem(ItemTaskType.TakeScheduleItem, definition.ItemId, definition.ItemCount);

        var attachments = character.Inventory.MailAttachments;
        if (attachments == null)
            return false;

        var mail = new BaseMail
        {
            MailType = MailType.Promotion,
            Title = string.IsNullOrEmpty(definition.MailTitle) ? definition.Name : definition.MailTitle,
            ReceiverName = character.Name
        };
        mail.Header.SenderName = ".scheduleItem";
        mail.Header.ReceiverId = character.Id;
        mail.Body.Text = definition.MailBody;
        mail.Body.SendDate = DateTime.UtcNow;
        mail.Body.RecvDate = DateTime.UtcNow;
        return mail.SendWithItem(attachments, definition.ItemId, definition.ItemCount);
    }

    private void SendActiveLocked(Character character)
    {
        if (character == null)
            return;

        var rows = BuildRowsLocked(character.AccountId, DateTime.UtcNow);
        for (var offset = 0; offset < rows.Count; offset += MaxRowsInPacket)
        {
            var count = Math.Min(MaxRowsInPacket, rows.Count - offset);
            character.SendPacket(new SCScheduleItemUpdatePacket(rows.GetRange(offset, count)));
        }
    }

    private List<ScheduleItem> BuildRowsLocked(ulong accountId, DateTime nowUtc)
    {
        var list = new List<ScheduleItem>();
        var accountStates = _states.GetValueOrDefault(accountId);
        var nowUnix = UnixNow(nowUtc);

        foreach (var definition in ScheduleItemGameData.Instance.All
                     .Where(definition => IsEligible(definition, nowUtc))
                     .OrderByDescending(definition => definition.ActiveTake)
                     .ThenBy(definition => definition.Id))
        {
            var state = accountStates?.GetValueOrDefault(definition.Id);
            if (!definition.ActiveTake && (state == null || (state.Gave == 0 && state.Cumulated == 0)))
                continue;

            list.Add(new ScheduleItem
            {
                ScheduleId = definition.Id,
                Gave = state?.Gave ?? 0,
                Acumulated = state?.Cumulated ?? 0,
                Updated = state is { Updated: > 0 }
                    ? DateTimeOffset.FromUnixTimeSeconds(state.Updated).UtcDateTime
                    : nowUtc
            });
        }

        return list;
    }

    private void EnsureLoadedLocked(ulong accountId)
    {
        if (!_loadedAccounts.Add(accountId))
            return;

        var states = new Dictionary<uint, AccountScheduleState>();
        try
        {
            using var connection = MySQL.CreateConnection();
            using var command = connection.CreateCommand();
            command.CommandText =
                "SELECT `schedule_id`, `gave`, `cumulated`, `updated` FROM account_schedule_items WHERE `account_id` = @account";
            command.Parameters.AddWithValue("@account", (uint)accountId);
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                states[reader.GetUInt32("schedule_id")] = new AccountScheduleState
                {
                    Gave = reader.GetByte("gave"),
                    Cumulated = reader.GetInt32("cumulated"),
                    Updated = reader.GetInt64("updated")
                };
            }
        }
        catch (Exception exception)
        {
            // A database that has not received the update keeps the in-memory state for this run.
            Logger.Error(exception, "ScheduleItem: failed to load account {0}", accountId);
        }

        _states[accountId] = states;
    }

    private void SaveAccountLocked(ulong accountId)
    {
        try
        {
            using var connection = MySQL.CreateConnection();
            using var transaction = connection.BeginTransaction();
            SaveAccount(connection, transaction, accountId);
            transaction.Commit();
        }
        catch (Exception exception)
        {
            Logger.Error(exception, "ScheduleItem: failed to save account {0}", accountId);
        }
    }

    private void SaveAccount(MySqlConnection connection, MySqlTransaction transaction, ulong accountId)
    {
        if (!_states.TryGetValue(accountId, out var states))
            return;

        foreach (var (scheduleId, state) in states)
        {
            using var command = connection.CreateCommand();
            command.Connection = connection;
            command.Transaction = transaction;
            command.CommandText =
                "REPLACE INTO account_schedule_items (`account_id`, `schedule_id`, `gave`, `cumulated`, `updated`) " +
                "VALUES (@account, @schedule, @gave, @cumulated, @updated)";
            command.Parameters.AddWithValue("@account", (uint)accountId);
            command.Parameters.AddWithValue("@schedule", scheduleId);
            command.Parameters.AddWithValue("@gave", state.Gave);
            command.Parameters.AddWithValue("@cumulated", state.Cumulated);
            command.Parameters.AddWithValue("@updated", state.Updated);
            command.ExecuteNonQuery();
        }
    }

    private AccountScheduleState GetOrCreateLocked(ulong accountId, uint scheduleId) =>
        GetOrCreate(_states[accountId], scheduleId);

    private static AccountScheduleState GetOrCreate(
        Dictionary<uint, AccountScheduleState> states, uint scheduleId)
    {
        if (!states.TryGetValue(scheduleId, out var state))
            states[scheduleId] = state = new AccountScheduleState();
        return state;
    }

    private void ResetDailyLocked(ulong accountId, DateTime nowUtc)
    {
        if (!_states.TryGetValue(accountId, out var states))
            return;

        var nowUnix = UnixNow(nowUtc);
        foreach (var state in states.Values)
        {
            if (!ScheduleItemRules.NeedsDailyReset(state.Updated, nowUtc))
                continue;

            state.Gave = 0;
            state.Cumulated = 0;
            state.Updated = nowUnix;
        }
    }

    private static long UnixNow(DateTime nowUtc) => new DateTimeOffset(nowUtc).ToUnixTimeSeconds();
}
