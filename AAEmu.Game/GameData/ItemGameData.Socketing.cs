using AAEmu.Game.Core.Managers;
using AAEmu.Game.Models.Game;
using AAEmu.Game.Models.Game.Formulas;
using AAEmu.Game.Models.Game.Items;
using AAEmu.Game.Models.Game.Items.Templates;
using AAEmu.Game.Models.StaticValues;

using Microsoft.Data.Sqlite;

namespace AAEmu.Game.GameData;

public partial class ItemGameData
{
    private const int LunascaleSocketChanceId = 3;
    private const int SocketingMinimumLevelConfigId = 62;
    internal const uint OrdinarySocketingSkillId = 23728;

    private readonly Dictionary<uint, SocketingMaterial> _deterministicSocketingMaterials = [];
    private readonly HashSet<(uint Group, uint Slot)> _socketingSlotsByGroup = [];
    private readonly Dictionary<(uint Slot, byte Grade), SocketingSlot> _socketingSlots = [];
    private readonly Dictionary<byte, int> _socketingGradeCosts = [];
    private int _socketingMinimumEquipmentLevel;

    private readonly record struct SocketingMaterial(uint SlotGroup, int MinimumLevel, int CostRatio);
    private readonly record struct SocketingSlot(int Capacity, int EnchantCost);

    internal void LoadSocketing(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT COUNT(*) FROM sqlite_schema WHERE type = 'table' AND name IN (
                'items', 'item_sockets', 'item_socket_level_limits', 'item_socket_chances', 'equip_slot_group_maps',
                'item_socket_num_limits', 'equip_slot_enchanting_costs', 'item_enchant_ratios', 'content_configs')
            """;
        if (Convert.ToInt32(command.ExecuteScalar()) != 9)
            return;

        command.CommandText = "SELECT value FROM content_configs WHERE id = @minimumLevelConfig";
        command.Parameters.AddWithValue("@minimumLevelConfig", SocketingMinimumLevelConfigId);
        if (command.ExecuteScalar() is not long minimumLevel || minimumLevel is <= 0 or > int.MaxValue)
            return;

        _socketingMinimumEquipmentLevel = (int)minimumLevel;
        command.Parameters.Clear();
        command.Parameters.AddWithValue("@chance", LunascaleSocketChanceId);
        command.Parameters.AddWithValue("@skill", OrdinarySocketingSkillId);
        command.Parameters.AddWithValue("@socketImplementation", (int)ItemImplEnum.Socket);
        ReadSocketingRows("""
            SELECT socket.item_id, socket.equip_slot_group_id, levels.level, chances.cost_ratio
            FROM item_sockets socket
            JOIN items item ON item.id = socket.item_id
            JOIN item_socket_level_limits levels ON levels.item_id = socket.item_id
            JOIN item_socket_chances chances ON chances.id = socket.item_socket_chance_id
            WHERE socket.item_socket_chance_id = @chance AND socket.equip_item_tag_id = 0 AND socket.equip_item_id = 0
                AND item.use_skill_id = @skill AND item.use_skill_as_reagent = 1 AND item.impl_id = @socketImplementation
            """, row => _deterministicSocketingMaterials.TryAdd((uint)row.GetInt64(0),
                new SocketingMaterial((uint)row.GetInt64(1), row.GetInt32(2), row.GetInt32(3))));

        command.Parameters.Clear();
        ReadSocketingRows("SELECT equip_slot_group_id, equip_slot_type_id FROM equip_slot_group_maps",
            row => _socketingSlotsByGroup.Add(((uint)row.GetInt64(0), (uint)row.GetInt64(1))));
        ReadSocketingRows("""
            SELECT limits.slot_id, limits.grade_id, limits.num_socket, costs.cost
            FROM item_socket_num_limits limits
            JOIN equip_slot_enchanting_costs costs ON costs.slot_type_id = limits.slot_id
            """, row => _socketingSlots.TryAdd(((uint)row.GetInt64(0), row.GetByte(1)),
                new SocketingSlot(row.GetInt32(2), row.GetInt32(3))));
        ReadSocketingRows("""
            SELECT grade, grade_enchant_cost FROM item_enchant_ratios WHERE item_enchant_ratio_group_id = 1
            """, row => _socketingGradeCosts.TryAdd(row.GetByte(0), row.GetInt32(1)));

        void ReadSocketingRows(string sql, Action<SqliteDataReader> read)
        {
            command.CommandText = sql;
            using var rows = command.ExecuteReader();
            while (rows.Read())
                read(rows);
        }
    }

    internal bool IsDeterministicSocketingMaterial(uint itemId) => _deterministicSocketingMaterials.ContainsKey(itemId);

    internal ErrorMessageType GetDeterministicSocketingPlan(EquipItem target, Item material, out int slot, out int copper)
    {
        slot = -1;
        copper = 0;
        if (target?.Template is not EquipItemTemplate equipment || material?.Template is not { } gem ||
            !_deterministicSocketingMaterials.TryGetValue(gem.Id, out var socket) ||
            equipment.Level < _socketingMinimumEquipmentLevel ||
            Math.Max(equipment.Level, equipment.LevelRequirement) < socket.MinimumLevel)
            return ErrorMessageType.BagInvalidItem;

        var slotType = equipment switch
        {
            WeaponTemplate weapon => weapon.HoldableTemplate?.SlotTypeId ?? 0,
            ArmorTemplate armor => armor.SlotTemplate?.SlotTypeId ?? 0,
            AccessoryTemplate accessory => accessory.SlotTemplate?.SlotTypeId ?? 0,
            _ => 0u
        };
        if (!_socketingSlotsByGroup.Contains((socket.SlotGroup, slotType)) ||
            !_socketingSlots.TryGetValue((slotType, target.Grade), out var slotInfo) ||
            !_socketingGradeCosts.TryGetValue(target.Grade, out var gradeCost))
            return ErrorMessageType.BagInvalidItem;

        var sockets = target.SocketGemIds;
        var occupied = 0;
        foreach (var existing in sockets)
            if (existing != 0)
                occupied++;

        if (occupied >= slotInfo.Capacity)
            return ErrorMessageType.ItemSocketsFull;

        var next = sockets[..Math.Min(slotInfo.Capacity, sockets.Length)].IndexOf(0u);
        if (next < 0)
            return ErrorMessageType.ItemSocketsFull;

        var formula = FormulaManager.Instance.GetFormula((uint)FormulaKind.ItemSocketingCost);
        if (formula == null)
            return ErrorMessageType.BagInvalidItem;

        var price = formula.Evaluate(new Dictionary<string, double>
        {
            ["item_level"] = equipment.Level,
            ["item_grade"] = gradeCost,
            ["equip_slot_enchant_cost"] = slotInfo.EnchantCost,
            ["item_used_socket"] = occupied,
            ["socket_item_level"] = gem.Level
        }) * socket.CostRatio / 100;
        if (!double.IsFinite(price) || price is < 1 or > int.MaxValue)
            return ErrorMessageType.BagInvalidItem;

        slot = next;
        copper = (int)price;
        return ErrorMessageType.NoErrorMessage;
    }
}
