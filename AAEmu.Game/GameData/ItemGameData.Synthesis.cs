using AAEmu.Game.Models.Game.Items;
using AAEmu.Game.Models.Game.Items.Templates;
using AAEmu.Game.Models.Game.Units;
using AAEmu.Game.Models.StaticValues;

using Microsoft.Data.Sqlite;

namespace AAEmu.Game.GameData;

public partial class ItemGameData
{
    private const int CloakCategoryId = 13;
    private const int CloakMaterialCategoryId = 19;
    private const int HaslaEmeraldCategoryId = 9000001;

    private static readonly byte[] s_gradeOrder = [1, 0, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12];

    private readonly Dictionary<int, Category> _categories = [];
    private readonly Dictionary<(int Category, byte Grade), Grade> _grades = [];
    private readonly HashSet<(int Target, int Material, ItemImplEnum Implementation)> _materials = [];
    private readonly HashSet<int> _synthesisTargets = [];
    private readonly Dictionary<uint, AttributeGroup> _groups = [];
    private readonly Dictionary<int, List<AttributeGroup>> _groupsByCategory = [];
    private readonly Dictionary<(uint Group, byte Grade), (int Minimum, int Maximum)> _attributeRanges = [];

    private readonly record struct Category(int CurrencyId, int MaterialGradeLimit, byte MaxGrade);
    private readonly record struct Grade(int ExperienceThreshold, int Gain, int GoldMultiplier, int AttributeCount);
    private readonly record struct AttributeGroup(uint Id, int Category, UnitAttribute Attribute, UnitModifierType Type, int Weight);
    internal readonly record struct SynthesisPlan(uint Experience, byte Grade, int Copper, int NewAttributes);
    internal readonly record struct SynthesisAttribute(uint GroupId, UnitAttribute Id, UnitModifierType Type, int Value);

    internal void LoadSynthesis(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT COUNT(*) FROM sqlite_schema WHERE type = 'table' AND name IN (
                'item_rnd_attr_categories', 'item_rnd_attr_category_materials', 'item_rnd_attr_category_properties',
                'item_rnd_attr_unit_modifier_group_sets', 'item_rnd_attr_unit_modifier_groups', 'item_rnd_attr_unit_modifiers')
            """;
        if (Convert.ToInt32(command.ExecuteScalar()) != 6)
            return;

        ReadRows("SELECT id, currency_id, material_grade_limit, max_evolving_grade FROM item_rnd_attr_categories",
            row => _categories.Add(row.GetInt32(0), new Category(row.GetInt32(1), row.GetInt32(2), row.GetByte(3))));
        command.Parameters.AddWithValue("@stoneItemImpl", (int)ItemImplEnum.Misc);
        command.Parameters.AddWithValue("@armorItemImpl", (int)ItemImplEnum.Armor);
        command.Parameters.AddWithValue("@weaponItemImpl", (int)ItemImplEnum.Weapon);
        command.Parameters.AddWithValue("@cloakCategory", CloakCategoryId);
        command.Parameters.AddWithValue("@cloakMaterialCategory", CloakMaterialCategoryId);
        command.Parameters.AddWithValue("@haslaCategory", HaslaEmeraldCategoryId);
        ReadRows("""
            SELECT m.item_rnd_attr_category_id, m.material_id, i.impl_id
            FROM item_rnd_attr_category_materials m
            JOIN item_armors a ON a.item_rnd_attr_category_id = m.material_id
            JOIN items i ON i.id = a.item_id
            WHERE i.impl_id = @stoneItemImpl
               OR (i.impl_id = @armorItemImpl AND m.item_rnd_attr_category_id = @cloakCategory
                   AND m.material_id = @cloakMaterialCategory)
            UNION
            SELECT m.item_rnd_attr_category_id, m.material_id, @weaponItemImpl
            FROM item_rnd_attr_category_materials m
            JOIN item_weapons w ON w.item_rnd_attr_category_id = m.material_id
            JOIN items i ON i.id = w.item_id AND i.impl_id = @weaponItemImpl
            WHERE m.item_rnd_attr_category_id = @haslaCategory
            """, row =>
            {
                var target = row.GetInt32(0);
                _materials.Add((target, row.GetInt32(1), (ItemImplEnum)row.GetInt32(2)));
                _synthesisTargets.Add(target);
            });
        command.Parameters.Clear();
        ReadRows("""
            SELECT item_rnd_attr_category_id, grade_id, req_exp, gain_exp, gold_mul, max_unit_modifier_num
            FROM item_rnd_attr_category_properties
            """, row => _grades.TryAdd((row.GetInt32(0), row.GetByte(1)),
                new Grade(row.GetInt32(2), row.GetInt32(3), row.GetInt32(4), row.GetInt32(5))));
        ReadRows("""
            SELECT g.id, s.item_rnd_attr_category_id, g.unit_attribute_id, g.unit_modifier_type_id, g.weight
            FROM item_rnd_attr_unit_modifier_groups g
            JOIN item_rnd_attr_unit_modifier_group_sets s ON s.id = g.item_rnd_attr_unit_modifier_group_set_id
            ORDER BY g.id
            """, row =>
            {
                var group = new AttributeGroup((uint)row.GetInt64(0), row.GetInt32(1), (UnitAttribute)row.GetInt32(2),
                    (UnitModifierType)row.GetInt32(3), row.GetInt32(4));
                _groups.Add(group.Id, group);
                if (!_groupsByCategory.TryGetValue(group.Category, out var groups))
                    _groupsByCategory.Add(group.Category, groups = []);
                groups.Add(group);
            });
        ReadRows("SELECT group_id, grade_id, min, max FROM item_rnd_attr_unit_modifiers",
            row => _attributeRanges.TryAdd(((uint)row.GetInt64(0), row.GetByte(1)), (row.GetInt32(2), row.GetInt32(3))));

        void ReadRows(string sql, Action<SqliteDataReader> read)
        {
            command.CommandText = sql;
            using var rows = command.ExecuteReader();
            while (rows.Read())
                read(rows);
        }
    }

    internal bool TryPlanSynthesis(EquipItem target, Item first, Item second, out SynthesisPlan result)
    {
        result = default;
        if (target.Template is not EquipItemTemplate template ||
            !_categories.TryGetValue(template.ItemRndAttrCategoryId, out var category) || category.CurrencyId != 0)
            return false;

        var categoryId = template.ItemRndAttrCategoryId;
        var current = Array.IndexOf(s_gradeOrder, target.Grade);
        var max = Array.IndexOf(s_gradeOrder, category.MaxGrade);
        if (current < 0 || current > max ||
            !_grades.TryGetValue((categoryId, target.Grade), out var grade) || grade.GoldMultiplier < 0 ||
            !_grades.TryGetValue((categoryId, category.MaxGrade), out var cap) || cap.ExperienceThreshold <= 0 ||
            !TryGetMaterialExperience(categoryId, target.Grade, first, out var firstGain) ||
            !TryGetMaterialExperience(categoryId, target.Grade, second, out var secondGain))
            return false;

        var floor = GetExperienceFloor(categoryId, current);
        var before = (long)target.RemainingExperience;
        if (before < floor)
            before += floor;

        var after = Math.Min(before + firstGain + secondGain, cap.ExperienceThreshold);
        if (after <= before)
            return false;

        var copper = (after - before) * grade.GoldMultiplier / 1000;
        if (copper > int.MaxValue)
            return false;

        var next = current;
        var upgraded = grade;
        while (next < max && upgraded.ExperienceThreshold <= after)
        {
            next++;
            if (!_grades.TryGetValue((categoryId, s_gradeOrder[next]), out upgraded))
                return false;
        }

        result = new SynthesisPlan((uint)after, s_gradeOrder[next], (int)copper, Math.Max(0, upgraded.AttributeCount - grade.AttributeCount));
        return true;
    }

    private bool TryGetMaterialExperience(int targetCategory, byte targetGrade, Item item, out int experience)
    {
        experience = 0;
        if (item.Template is not EquipItemTemplate material ||
            !_materials.Contains((targetCategory, material.ItemRndAttrCategoryId, material.ImplId)) ||
            !_categories.TryGetValue(material.ItemRndAttrCategoryId, out var category) ||
            !_grades.TryGetValue((material.ItemRndAttrCategoryId, item.Grade), out var grade) || grade.Gain <= 0)
            return false;

        var limit = category.MaterialGradeLimit;
        var difference = targetGrade - item.Grade;
        if (limit != byte.MaxValue && (difference < Math.Min(0, limit) || difference > Math.Max(0, limit)))
            return false;

        // Equipment materials contribute half their catalog gain. Synthesis stones contribute their full gain.
        experience = material.ImplId == ItemImplEnum.Misc ? grade.Gain : grade.Gain / 2;
        return experience > 0;
    }

    internal bool TryPickSynthesisAttributes(EquipItem item, SynthesisPlan plan, out List<(int Slot, SynthesisAttribute Attribute)> added)
    {
        added = [];
        if (plan.NewAttributes == 0)
            return true;

        var categoryId = ((EquipItemTemplate)item.Template).ItemRndAttrCategoryId;
        if (!_groupsByCategory.TryGetValue(categoryId, out var groups))
            return false;

        var used = new HashSet<UnitAttribute>();
        var slots = item.EvolvedAttributeGroupIds;
        foreach (var id in slots)
        {
            if (_groups.TryGetValue(id, out var group) && group.Category == categoryId)
                used.Add(group.Attribute);
        }

        for (var index = 0; index < slots.Length && added.Count < plan.NewAttributes; index++)
        {
            if (slots[index] != 0)
                continue;

            var candidates = new List<(SynthesisAttribute Attribute, int Weight)>();
            long total = 0;
            foreach (var group in groups)
            {
                if (group.Weight <= 0 || used.Contains(group.Attribute) ||
                    !TryGetAttribute(group, plan.Grade, plan.Experience, out var attribute, selecting: true))
                    continue;

                candidates.Add((attribute, group.Weight));
                total += group.Weight;
            }
            if (total == 0)
                return false;

            var ticket = Random.Shared.NextInt64(total);
            foreach (var (attribute, weight) in candidates)
            {
                if (ticket < weight)
                {
                    used.Add(attribute.Id);
                    added.Add((index, attribute));
                    break;
                }
                ticket -= weight;
            }
        }

        return added.Count == plan.NewAttributes;
    }

    internal bool TryGetSynthesisAttribute(EquipItem item, uint groupId, out SynthesisAttribute attribute)
    {
        attribute = default;
        return item.Template is EquipItemTemplate template && _synthesisTargets.Contains(template.ItemRndAttrCategoryId) &&
            _groups.TryGetValue(groupId, out var group) &&
            group.Category == template.ItemRndAttrCategoryId && TryGetAttribute(group, item.Grade, item.RemainingExperience, out attribute);
    }

    private bool TryGetAttribute(AttributeGroup group, byte grade, uint experience, out SynthesisAttribute attribute,
        bool selecting = false)
    {
        attribute = default;
        if (!_attributeRanges.TryGetValue((group.Id, grade), out var range))
            return false;

        if (selecting && group.Category == CloakCategoryId &&
            (range == (0, 0) || Math.Abs((long)range.Minimum) > Math.Abs((long)range.Maximum)))
            return false;

        var value = range.Minimum;
        if (range.Minimum != range.Maximum && _grades.TryGetValue((group.Category, grade), out var current))
        {
            var floor = GetExperienceFloor(group.Category, Array.IndexOf(s_gradeOrder, grade));
            var width = current.ExperienceThreshold - floor;
            if (width > 0)
            {
                var progress = (float)((long)experience - floor) / width;
                value = (int)(range.Minimum + (range.Maximum - range.Minimum) * progress);
            }
        }
        attribute = new SynthesisAttribute(group.Id, group.Attribute, group.Type, value);
        return true;
    }

    private int GetExperienceFloor(int categoryId, int gradeIndex)
        => gradeIndex > 0 ? _grades.GetValueOrDefault((categoryId, s_gradeOrder[gradeIndex - 1])).ExperienceThreshold : 0;
}
