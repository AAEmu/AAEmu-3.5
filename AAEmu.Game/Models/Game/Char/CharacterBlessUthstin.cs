#nullable enable

using AAEmu.Commons.Network;
using AAEmu.Game.Core.Managers;
using AAEmu.Commons.Utils.DB;
using AAEmu.Game.Core.Packets.G2C;
using AAEmu.Game.Models.Game.Items;
using AAEmu.Game.Models.Game.Items.Actions;
using AAEmu.Game.Models.Game.Skills.DynamicEffects;
using AAEmu.Game.Models.Game.Units;
using AAEmu.Game.Utils.DB;

using Microsoft.Data.Sqlite;
using MySql.Data.MySqlClient;
using Newtonsoft.Json.Linq;

namespace AAEmu.Game.Models.Game.Char;

/// <summary>
/// Состояние Утстина персонажа 3.5. Форматы пакетов взяты из сериализаторов клиента
/// 3.5 (x2game_35_pre.asm): без pageIndex, с пятью характеристиками.
/// </summary>
public sealed class CharacterBlessUthstin
{
    public static bool Enabled => Environment.GetEnvironmentVariable("AAEMU_3500_USTIN") != "0";

    private readonly object _sync = new();
    private readonly int[] _applied = new int[BlessUthstinRules.StatCount];
    private readonly int[] _baseStats;

    private Character Owner { get; }

    public CharacterBlessUthstin(Character owner, int[]? baseStats = null)
    {
        Owner = owner;
        _baseStats = baseStats is { Length: BlessUthstinRules.StatCount }
            ? (int[])baseStats.Clone()
            : new int[BlessUthstinRules.StatCount];
    }

    public int[] Applied => (int[])_applied.Clone();
    public int NormalApplyCount { get; private set; }
    public int SpecialApplyCount { get; private set; }
    public int ExtendMaxStats { get; private set; }
    public int ApplyExtendCount { get; private set; }

    internal UnitAttribute PendingRise { get; private set; } = UnitAttribute.Fai;
    internal UnitAttribute PendingDrop { get; private set; } = UnitAttribute.Fai;
    internal int PendingRisePoints { get; private set; }
    internal int PendingDropPoints { get; private set; }
    internal int PendingSkillType { get; private set; }

    public bool TryOffer(BlessUthstin descriptor, Func<int, int> next, uint skillType = 0)
    {
        var rise = BlessUthstinRules.Pick(descriptor.RiseWeight, next);
        var drop = BlessUthstinRules.Pick(descriptor.DropWeight, next);
        if (!BlessUthstinRules.DistinctStats(rise, drop))
            return false;
        if (!BlessUthstinRules.FloorAllows(_baseStats[BlessUthstinRules.IndexOf(drop)],
                _applied[BlessUthstinRules.IndexOf(drop)], descriptor.Drop))
            return false;
        if (_applied.Sum(v => Math.Max(0, v)) + descriptor.Rise >
            BlessUthstinRules.BaseMaxStats + ExtendMaxStats)
            return false;

        lock (_sync)
        {
            PendingRise = rise;
            PendingDrop = drop;
            PendingRisePoints = descriptor.Rise;
            PendingDropPoints = descriptor.Drop;
            PendingSkillType = (int)skillType;
        }
        return true;
    }

    public bool TryApply(bool apply)
    {
        UnitAttribute rise;
        UnitAttribute drop;
        int risePoints;
        int dropPoints;
        lock (_sync)
        {
            rise = PendingRise;
            drop = PendingDrop;
            risePoints = PendingRisePoints;
            dropPoints = PendingDropPoints;
            PendingRise = UnitAttribute.Fai;
            PendingDrop = UnitAttribute.Fai;
            PendingRisePoints = 0;
            PendingDropPoints = 0;
        }

        if (!apply || !BlessUthstinRules.DistinctStats(rise, drop))
            return false;

        lock (_sync)
        {
            _applied[BlessUthstinRules.IndexOf(rise)] += risePoints;
            _applied[BlessUthstinRules.IndexOf(drop)] -= dropPoints;
            NormalApplyCount++;
        }
        SendApply(false);
        return true;
    }

    public bool TryConfirm(bool apply, int skillType, int incStatsKind, int decStatsKind,
        int incStatsPoint, int decStatsPoint)
    {
        UnitAttribute rise;
        UnitAttribute drop;
        lock (_sync)
        {
            rise = (UnitAttribute)incStatsKind;
            drop = (UnitAttribute)decStatsKind;
            if (apply && PendingRise != UnitAttribute.Fai)
            {
                if (rise != PendingRise || drop != PendingDrop ||
                    incStatsPoint != PendingRisePoints || decStatsPoint != PendingDropPoints ||
                    (PendingSkillType != 0 && skillType != PendingSkillType))
                    return false;
            }
        }

        if (!apply)
        {
            lock (_sync)
            {
                PendingRise = UnitAttribute.Fai;
                PendingDrop = UnitAttribute.Fai;
                PendingRisePoints = 0;
                PendingDropPoints = 0;
            }
            return true;
        }

        if (!BlessUthstinRules.DistinctStats(rise, drop) ||
            !BlessUthstinRules.FloorAllows(_baseStats[BlessUthstinRules.IndexOf(drop)],
                _applied[BlessUthstinRules.IndexOf(drop)], decStatsPoint) ||
            _applied.Sum(v => Math.Max(0, v)) + incStatsPoint > BlessUthstinRules.BaseMaxStats + ExtendMaxStats)
            return false;

        lock (_sync)
        {
            _applied[BlessUthstinRules.IndexOf(rise)] += incStatsPoint;
            _applied[BlessUthstinRules.IndexOf(drop)] -= decStatsPoint;
            NormalApplyCount++;
            PendingRise = UnitAttribute.Fai;
            PendingDrop = UnitAttribute.Fai;
            PendingRisePoints = 0;
            PendingDropPoints = 0;
        }
        SendApply(false);
        return true;
    }

    public bool TryUseInit()
    {
        if (!Consume(BlessUthstinRules.InitItemId, 1, ItemTaskType.BlessUthstinInitStats))
            return false;
        Reset();
        Owner.SendPacket(new SCBlessUthstinInitStatsPacket(Owner.ObjId, true));
        SendApply(false);
        return true;
    }

    public bool TryUseExtend()
    {
        if (!Consume(BlessUthstinRules.ExtendItemId, BlessUthstinRules.ExtendCost(ApplyExtendCount),
                ItemTaskType.AbilityChange))
            return false;
        if (!TryExtend())
            return false;

        Owner.BroadcastPacket(new SCBlessUthstinExtendMaxStatsPacket(Owner.ObjId, true,
            ExtendMaxStats, ApplyExtendCount), true);
        return true;
    }

    public bool TryExtend()
    {
        lock (_sync)
        {
            if (ExtendMaxStats >= BlessUthstinRules.MaxExtend)
                return false;
            ExtendMaxStats = BlessUthstinRules.ExtendMaxStats(ExtendMaxStats, 1);
            ApplyExtendCount++;
            return true;
        }
    }

    public bool TryUseApplyItem(ulong itemInstanceId)
    {
        // 3.5 capture 2026-07-25: the C2G body carries the item instance id, not its template id.
        var item = ItemManager.Instance.GetItemByItemId(itemInstanceId);
        if (item == null || item.TemplateId != BlessUthstinRules.ApplyItemId)
            return false;

        var descriptor = LoadDescriptor(BlessUthstinRules.ApplyItemId, out var skillType);
        if (descriptor == null)
            return false;
        var cost = BlessUthstinRules.ApplyCost(NormalApplyCount);
        if (!Consume(BlessUthstinRules.ApplyItemId, 1, ItemTaskType.AbilityChange))
            return false;

        // Cost is charged as coins with the authored formula; 3.5 reason code is not captured.
        if (cost > 0 && !Owner.ChangeMoney(SlotType.Inventory, SlotType.None, cost, ItemTaskType.AbilityChange))
            return false;

        if (!TryOffer(descriptor, count => Random.Shared.Next(Math.Max(1, count)), skillType))
            return false;

        Owner.SendPacket(new SCBlessUthstinConsumeApplyStatsPacket(Owner.ObjId, true,
            PendingSkillType, (int)PendingRise, (int)PendingDrop, PendingRisePoints, PendingDropPoints));
        return true;
    }

    private BlessUthstin? LoadDescriptor(uint itemTemplateId, out uint skillId)
    {
        skillId = 0;
        try
        {
            using var connection = SQLite.CreateConnection();
            using var command = connection.CreateCommand();
            command.CommandText =
                "SELECT d.effect, d.skill_id FROM skill_dynamic_effects d JOIN items i ON i.use_skill_id = d.skill_id " +
                "WHERE i.id = @item AND d.effect LIKE '%bless_uthstin%' LIMIT 1";
            command.Parameters.AddWithValue("@item", itemTemplateId);
            using var reader = command.ExecuteReader();
            if (!reader.Read())
                return null;

            var json = reader.GetString(0);
            skillId = checked((uint)reader.GetInt32(1));
            return string.IsNullOrEmpty(json) ? null : new BlessUthstin(JObject.Parse(json), json);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private bool Consume(uint itemId, int count, ItemTaskType taskType)
    {
        if (count <= 0)
            return false;
        if (!Owner.Inventory.CheckItems(SlotType.Inventory, itemId, count))
            return false;
        return Owner.Inventory.Bag.ConsumeItem(taskType, itemId, count, null) == count;
    }

    public void SendLoginApply() => SendApply(true);

    private void SendApply(bool login)
    {
        Owner.BroadcastPacket(new SCBlessUthstinApplyStatsPacket(Owner.ObjId, true,
            (int[])_applied.Clone(), NormalApplyCount, SpecialApplyCount, login), true);
    }

    public void WriteStats(PacketStream stream)
    {
        for (var i = 0; i < BlessUthstinRules.StatCount; i++)
            stream.Write(_applied[i]);
        stream.Write(ExtendMaxStats);
        stream.Write(ApplyExtendCount);
        stream.Write(NormalApplyCount);
        stream.Write(SpecialApplyCount);
    }

    public void Reset()
    {
        lock (_sync)
        {
            Array.Clear(_applied);
            NormalApplyCount = 0;
            SpecialApplyCount = 0;
            ExtendMaxStats = 0;
            ApplyExtendCount = 0;
            PendingRise = UnitAttribute.Fai;
            PendingDrop = UnitAttribute.Fai;
            PendingRisePoints = 0;
            PendingDropPoints = 0;
        }
    }

    public void Load(MySqlConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText =
            "SELECT `applied_str`,`applied_dex`,`applied_sta`,`applied_int`,`applied_spi`," +
            "`normal_apply_count`,`special_apply_count`,`extend_max_stats`,`apply_extend_count` " +
            "FROM character_bless_uthstin WHERE `owner` = @owner";
        command.Parameters.AddWithValue("@owner", Owner.Id);
        using var reader = command.ExecuteReader();
        if (!reader.Read())
            return;

        for (var i = 0; i < BlessUthstinRules.StatCount; i++)
            _applied[i] = reader.GetInt32(i);
        NormalApplyCount = reader.GetInt32(5);
        SpecialApplyCount = reader.GetInt32(6);
        ExtendMaxStats = reader.GetInt32(7);
        ApplyExtendCount = reader.GetInt32(8);
    }

    public void Save(MySqlConnection connection, MySqlTransaction transaction)
    {
        using var command = connection.CreateCommand();
        command.Connection = connection;
        command.Transaction = transaction;
        command.CommandText =
            "REPLACE INTO character_bless_uthstin(`owner`,`applied_str`,`applied_dex`,`applied_sta`,`applied_int`,`applied_spi`," +
            "`normal_apply_count`,`special_apply_count`,`extend_max_stats`,`apply_extend_count`) " +
            "VALUES (@owner,@s,@d,@st,@i,@sp,@n,@spc,@e,@ec)";
        command.Parameters.AddWithValue("@owner", Owner.Id);
        command.Parameters.AddWithValue("@s", _applied[0]);
        command.Parameters.AddWithValue("@d", _applied[1]);
        command.Parameters.AddWithValue("@st", _applied[2]);
        command.Parameters.AddWithValue("@i", _applied[3]);
        command.Parameters.AddWithValue("@sp", _applied[4]);
        command.Parameters.AddWithValue("@n", NormalApplyCount);
        command.Parameters.AddWithValue("@spc", SpecialApplyCount);
        command.Parameters.AddWithValue("@e", ExtendMaxStats);
        command.Parameters.AddWithValue("@ec", ApplyExtendCount);
        command.ExecuteNonQuery();
    }
}
