#nullable enable

using AAEmu.Commons.Utils.DB;
using AAEmu.Game.Core.Managers;
using AAEmu.Game.Core.Packets.G2C;
using AAEmu.Game.Models.Game.Formulas;
using AAEmu.Game.Models.Game.Items;
using AAEmu.Game.Models.Game.Items.Actions;
using AAEmu.Game.Models.Game.Skills;

using MySql.Data.MySqlClient;

using NLog;

namespace AAEmu.Game.Models.Game.Char;

/// <summary>
/// Состояние «skillsaver» персонажа 3.5: три слота, каждый с тройкой обычных и тройкой
/// высоких способностей. Активацию завершает спецэффект 32189.
/// </summary>
public sealed class CharacterAbilitySets
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    public const byte MaxSlots = 3;
    public const byte DefaultUsableSlots = 1;
    public const uint ActivateSkillId = 32189;
    public const uint ExpandItemId = 39559;
    public const byte EmptyAbility = (byte)AbilityType.None;

    private readonly object _sync = new();
    private readonly AbilitySetInfo[] _slots = [new(), new(), new()];
    private Character Owner { get; }

    public CharacterAbilitySets(Character owner) => Owner = owner;

    // Kill switch: AAEMU_3500_ABILITY_SETS=0 disables the new C2G verbs entirely.
    public static bool Enabled => Environment.GetEnvironmentVariable("AAEMU_3500_ABILITY_SETS") != "0";

    public byte UsableSlotCount { get; private set; } = DefaultUsableSlots;
    public int PendingActivationSlot { get; private set; } = -1;
    internal bool BypassActivationChargeForTests { get; set; }

    public void SetPendingActivationSlot(int slotIndex)
    {
        lock (_sync)
            PendingActivationSlot = slotIndex;
    }

    public bool TrySave(sbyte slotIndex)
    {
        if (!TryResolveSaveSlot(slotIndex, out var slot))
            return Fail(slot);

        if (Owner.Ability1 is AbilityType.None or AbilityType.General ||
            Owner.Ability2 is AbilityType.None or AbilityType.General ||
            Owner.Ability3 is AbilityType.None or AbilityType.General)
            return Fail(slot);

        var snapshot = new AbilitySetInfo();
        snapshot.CopyFrom(Owner);
        foreach (var skill in Owner.Skills.Skills.Values)
        {
            var abilityId = skill.Template?.AbilityId ?? AbilityType.General;
            if (IsActiveTriad(abilityId, snapshot))
                snapshot.Types.Add(skill.Id);
        }
        foreach (var buff in Owner.Skills.PassiveBuffs.Values)
        {
            var abilityId = buff.Template?.AbilityId ?? AbilityType.General;
            if (IsActiveTriad(abilityId, snapshot))
                snapshot.ExtraTypes.Add(buff.Id);
        }

        lock (_sync)
        {
            _slots[slot] = snapshot;
        }
        PersistSlot(slot, snapshot);
        RefreshWireMirror();
        SendUpdated(AbilitySetResponseType.Saved, slot);
        SendAllInfo();
        return true;
    }

    public bool TryDelete(sbyte slotIndex)
    {
        if (!TryValidateWritableSlot(slotIndex, out var slot))
            return Fail(slot);

        var empty = new AbilitySetInfo();
        lock (_sync)
            _slots[slot] = empty;
        PersistSlot(slot, empty);
        RefreshWireMirror();
        SendUpdated(AbilitySetResponseType.Deleted, slot);
        SendAllInfo();
        return true;
    }

    public bool TryExpand()
    {
        lock (_sync)
        {
            if (UsableSlotCount >= MaxSlots)
                return false;

            // 3.5 need counts are not captured; fail closed at one seal per expansion.
            const int needCount = 1;
            if (!Owner.Inventory.CheckItems(SlotType.Inventory, ExpandItemId, needCount))
            {
                Owner.SendErrorMessage(ErrorMessageType.NotEnoughExpandItem);
                return false;
            }
            if (Owner.Inventory.Bag.ConsumeItem(ItemTaskType.AbilityChange, ExpandItemId, needCount, null) != needCount)
                return false;

            UsableSlotCount++;
        }

        PersistCharacterColumns();
        Owner.SendPacket(new SCAbilitySetUsableSlotCountUpdatedPacket(UsableSlotCount));
        return true;
    }

    public bool TryActivatePending()
    {
        int pending;
        lock (_sync)
        {
            pending = PendingActivationSlot;
            PendingActivationSlot = -1;
        }
        return pending >= 0 && TryActivate((byte)pending);
    }

    public bool TryActivate(byte slot)
    {
        AbilitySetInfo saved;
        lock (_sync)
        {
            if (slot >= UsableSlotCount)
                return Fail(slot);
            saved = _slots[slot];
            if (saved.SavedAbilitySets.All(b => b == EmptyAbility || b == (byte)AbilityType.General))
                return Fail(slot);
        }

        if (!TryChargeActivation(slot))
            return false;

        var before = new[] { Owner.Ability1, Owner.Ability2, Owner.Ability3 };
        var after = new[]
        {
            (AbilityType)saved.SavedAbilitySets[0],
            (AbilityType)saved.SavedAbilitySets[1],
            (AbilityType)saved.SavedAbilitySets[2]
        };

        // Wipe silently: SCSkillsReset would cancel the client's learn-ability banner.
        foreach (var oldAbility in before.Distinct())
        {
            if (oldAbility is AbilityType.None or AbilityType.General)
                continue;
            Owner.Skills.Reset(oldAbility, notifyClient: false);
            if (Owner.Abilities.Abilities.TryGetValue(oldAbility, out var ability))
                ability.Order = 255;
        }

        Owner.Ability1 = after[0];
        Owner.Ability2 = after[1];
        Owner.Ability3 = after[2];
        Owner.Abilities.SetAbility(after[0], 0);
        Owner.Abilities.SetAbility(after[1], 1);
        Owner.Abilities.SetAbility(after[2], 2);

        ApplyHighAbilities(saved);
        ApplySnapshotSkills(saved);

        if (!before.SequenceEqual(after))
            Owner.BroadcastPacket(new SCAbilitySwappedPacket(Owner.ObjId, before, after), true);

        RefreshWireMirror();
        SendUpdated(AbilitySetResponseType.Changed, slot);
        return true;
    }

    private void ApplyHighAbilities(AbilitySetInfo saved)
    {
        var current = new[] { Owner.HighAbility1, Owner.HighAbility2, Owner.HighAbility3 };
        var next = new[]
        {
            (AbilityType)saved.SavedHighAbilitySets[0],
            (AbilityType)saved.SavedHighAbilitySets[1],
            (AbilityType)saved.SavedHighAbilitySets[2]
        };
        for (var i = 0; i < 3; i++)
        {
            if (current[i] == next[i])
                continue;
            Owner.Abilities.Abilities[next[i]] = Owner.Abilities.Abilities.TryGetValue(next[i], out var ability)
                ? ability
                : new Ability(next[i]) { Order = (byte)i };
            Owner.Abilities.Abilities[next[i]].Order = (byte)i;
        }
        Owner.HighAbility1 = next[0];
        Owner.HighAbility2 = next[1];
        Owner.HighAbility3 = next[2];
        if (next.Any(a => a != AbilityType.None) && Owner.HighAbilityRsc > Owner.MaxHighAbilityRsc)
            Owner.ChangeHighAbilityResource(Owner.MaxHighAbilityRsc - Owner.HighAbilityRsc);

        Owner.BroadcastPacket(new SCHighAbilityActivedPacket(Owner.ObjId, 1, current[0], 1, next[0], true), true);
        Owner.BroadcastPacket(new SCHighAbilityActivedPacket(Owner.ObjId, 1, current[1], 1, next[1], true), true);
    }

    private void ApplySnapshotSkills(AbilitySetInfo saved)
    {
        foreach (var skillId in saved.Types)
        {
            if (Owner.Skills.Skills.ContainsKey(skillId))
                continue;
            var template = SkillManager.Instance.GetSkillTemplate(skillId);
            if (template != null)
                Owner.Skills.AddSkill(template, 1, false);
        }
        foreach (var buffId in saved.ExtraTypes)
        {
            if (Owner.Skills.PassiveBuffs.ContainsKey(buffId))
                continue;
            Owner.Skills.AddBuff(buffId, notify: false);
        }
    }

    private bool TryChargeActivation(byte slot)
    {
        if (BypassActivationChargeForTests)
            return true;

        var formula = FormulaManager.Instance.GetFormula((uint)FormulaKind.SwapAbilitySetCost);
        if (formula == null)
            return Fail(slot);
        var amount = formula.Evaluate(new Dictionary<string, double>
        {
            ["pc_level"] = Owner.Level,
            ["config_swap_ability_set_cost"] = 600
        });
        if (!double.IsFinite(amount) || amount < 0 || amount > int.MaxValue)
            return Fail(slot);
        var cost = (int)Math.Round(amount);
        return cost == 0 || Owner.ChangeMoney(SlotType.Inventory, SlotType.None, cost, ItemTaskType.AbilityChange);
    }

    private static bool IsActiveTriad(AbilityType abilityId, AbilitySetInfo snapshot) =>
        (byte)abilityId == snapshot.SavedAbilitySets[0] ||
        (byte)abilityId == snapshot.SavedAbilitySets[1] ||
        (byte)abilityId == snapshot.SavedAbilitySets[2];

    private bool TryValidateWritableSlot(sbyte slotIndex, out byte slot)
    {
        slot = 0;
        if (slotIndex < 0 || slotIndex >= MaxSlots)
            return false;
        slot = (byte)slotIndex;
        return slot < UsableSlotCount;
    }

    private bool TryResolveSaveSlot(sbyte slotIndex, out byte slot)
    {
        slot = 0;
        lock (_sync)
        {
            if (slotIndex >= 0 && slotIndex < UsableSlotCount)
            {
                slot = (byte)slotIndex;
                return true;
            }
            for (byte i = 0; i < UsableSlotCount; i++)
            {
                if (_slots[i].SavedAbilitySets.Any(b => b != EmptyAbility && b != (byte)AbilityType.General))
                    continue;
                slot = i;
                return true;
            }
        }
        return false;
    }

    private bool Fail(byte slot)
    {
        SendUpdated(AbilitySetResponseType.Failed, slot);
        return false;
    }

    private void SendUpdated(AbilitySetResponseType responseType, byte slot) =>
        Owner.SendPacket(new SCAbilitySetUpdatedPacket((sbyte)responseType, slot, (sbyte)Owner.AbilitySetFreeActivationCount));

    public void SendAllInfo()
    {
        RefreshWireMirror();
        Owner.SendPacket(new SCAbilitySetAllInfoPacket(Owner));
    }

    public void SendSlotCount() =>
        Owner.SendPacket(new SCAbilitySetUsableSlotCountUpdatedPacket(UsableSlotCount));

    /// <summary>Синхронизирует плоский список, который использует 3.5 G2C-сериализатор.</summary>
    public void RefreshWireMirror()
    {
        lock (_sync)
        {
            Owner.AbilitySets.Clear();
            for (var i = 0; i < MaxSlots; i++)
                Owner.AbilitySets.Add(_slots[i]);
            Owner.AbilitySetFreeActivationCount = 0;
        }
    }

    public void Load(MySqlConnection connection)
    {
        try
        {
            using var command = connection.CreateCommand();
            command.CommandText =
                "SELECT `usable_abil_set_slot_count` FROM characters WHERE `id` = @owner";
            command.Parameters.AddWithValue("@owner", Owner.Id);
            using (var reader = command.ExecuteReader())
            {
                if (reader.Read() && !reader.IsDBNull(0))
                    UsableSlotCount = Math.Clamp(reader.GetByte(0), (byte)1, MaxSlots);
            }

            lock (_sync)
            {
                for (var i = 0; i < MaxSlots; i++)
                    _slots[i] = new AbilitySetInfo();
            }

            command.CommandText =
                "SELECT `slot`, `ability1`, `ability2`, `ability3`, `high_ability1`, `high_ability2`, `high_ability3` " +
                "FROM ability_sets WHERE `owner` = @owner";
            using (var reader = command.ExecuteReader())
            {
                while (reader.Read())
                {
                    var slotIndex = reader.GetByte("slot");
                    if (slotIndex >= MaxSlots)
                        continue;
                    var slot = _slots[slotIndex];
                    slot.SavedAbilitySets[0] = reader.GetByte("ability1");
                    slot.SavedAbilitySets[1] = reader.GetByte("ability2");
                    slot.SavedAbilitySets[2] = reader.GetByte("ability3");
                    slot.SavedHighAbilitySets[0] = reader.GetByte("high_ability1");
                    slot.SavedHighAbilitySets[1] = reader.GetByte("high_ability2");
                    slot.SavedHighAbilitySets[2] = reader.GetByte("high_ability3");
                }
            }

            command.CommandText =
                "SELECT `slot`, `skill_id`, `is_passive` FROM ability_set_skills WHERE `owner` = @owner";
            using (var reader = command.ExecuteReader())
            {
                while (reader.Read())
                {
                    var slotIndex = reader.GetByte("slot");
                    if (slotIndex >= MaxSlots)
                        continue;
                    var skillId = reader.GetUInt32("skill_id");
                    if (reader.GetBoolean("is_passive"))
                        _slots[slotIndex].ExtraTypes.Add(skillId);
                    else
                        _slots[slotIndex].Types.Add(skillId);
                }
            }
            RefreshWireMirror();
        }
        catch (MySqlException ex)
        {
            Logger.Warn(ex, "AbilitySet load skipped for {0}", Owner.Name);
            UsableSlotCount = DefaultUsableSlots;
        }
    }

    public void Save(MySqlConnection connection, MySqlTransaction transaction)
    {
        using var command = connection.CreateCommand();
        command.Connection = connection;
        command.Transaction = transaction;
        command.CommandText =
            "UPDATE characters SET `usable_abil_set_slot_count` = @usable WHERE `id` = @owner";
        command.Parameters.AddWithValue("@usable", UsableSlotCount);
        command.Parameters.AddWithValue("@owner", Owner.Id);
        command.ExecuteNonQuery();
    }

    private void PersistCharacterColumns()
    {
        try
        {
            using var connection = MySQL.CreateConnection();
            using var command = connection.CreateCommand();
            command.CommandText =
                "UPDATE characters SET `usable_abil_set_slot_count` = @usable WHERE `id` = @owner";
            command.Parameters.AddWithValue("@usable", UsableSlotCount);
            command.Parameters.AddWithValue("@owner", Owner.Id);
            command.ExecuteNonQuery();
        }
        catch (Exception ex)
        {
            Logger.Warn(ex, "AbilitySet column persist failed for {0}", Owner.Name);
        }
    }

    private void PersistSlot(byte slot, AbilitySetInfo snapshot)
    {
        try
        {
            using var connection = MySQL.CreateConnection();
            using var transaction = connection.BeginTransaction();
            using (var command = connection.CreateCommand())
            {
                command.Connection = connection;
                command.Transaction = transaction;
                command.CommandText =
                    "REPLACE INTO ability_sets(`owner`,`slot`,`ability1`,`ability2`,`ability3`,`high_ability1`,`high_ability2`,`high_ability3`) " +
                    "VALUES (@owner,@slot,@a1,@a2,@a3,@h1,@h2,@h3)";
                command.Parameters.AddWithValue("@owner", Owner.Id);
                command.Parameters.AddWithValue("@slot", slot);
                for (var i = 0; i < 3; i++)
                {
                    command.Parameters.AddWithValue($"@a{i + 1}", snapshot.SavedAbilitySets[i]);
                    command.Parameters.AddWithValue($"@h{i + 1}", snapshot.SavedHighAbilitySets[i]);
                }
                command.ExecuteNonQuery();
            }

            using (var command = connection.CreateCommand())
            {
                command.Connection = connection;
                command.Transaction = transaction;
                command.CommandText = "DELETE FROM ability_set_skills WHERE `owner` = @owner AND `slot` = @slot";
                command.Parameters.AddWithValue("@owner", Owner.Id);
                command.Parameters.AddWithValue("@slot", slot);
                command.ExecuteNonQuery();
            }

            foreach (var skillId in snapshot.Types)
                InsertSkillRow(connection, transaction, slot, skillId, false);
            foreach (var buffId in snapshot.ExtraTypes)
                InsertSkillRow(connection, transaction, slot, buffId, true);

            transaction.Commit();
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "AbilitySet persist failed for {0} slot {1}", Owner.Name, slot);
        }
    }

    private void InsertSkillRow(MySqlConnection connection, MySqlTransaction transaction, byte slot, uint skillId, bool isPassive)
    {
        using var command = connection.CreateCommand();
        command.Connection = connection;
        command.Transaction = transaction;
        command.CommandText =
            "INSERT INTO ability_set_skills(`owner`,`slot`,`skill_id`,`is_passive`) VALUES (@owner,@slot,@skill,@passive)";
        command.Parameters.AddWithValue("@owner", Owner.Id);
        command.Parameters.AddWithValue("@slot", slot);
        command.Parameters.AddWithValue("@skill", skillId);
        command.Parameters.AddWithValue("@passive", isPassive);
        command.ExecuteNonQuery();
    }

    internal void SeedSlotForTests(byte slot, AbilitySetInfo snapshot, byte usableSlotCount = MaxSlots)
    {
        lock (_sync)
        {
            UsableSlotCount = Math.Clamp(usableSlotCount, (byte)1, MaxSlots);
            _slots[slot] = snapshot;
        }
        RefreshWireMirror();
    }
}
