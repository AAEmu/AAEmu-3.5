using System.Reflection;
using System.Runtime.CompilerServices;

using AAEmu.Commons.Utils;
using AAEmu.Game.Core.Managers;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.Items;
using AAEmu.Game.Models.Game.Items.Containers;
using AAEmu.Game.Models.Game.Items.Templates;
using AAEmu.Game.Models.Game.Skills;
using AAEmu.Game.Models.Game.Skills.Effects;
using AAEmu.Game.Models.Game.Skills.Static;
using AAEmu.Game.Models.Game.Skills.Templates;

namespace AAEmu.UnitTests.Game.Models.Game.Skills.Effects;

[NotInParallel]
public class ItemRefurbishmentTests
{
    [Test]
    [Arguments(false, false)]
    [Arguments(true, false)]
    [Arguments(false, true)]
    public async Task RefurbishmentUsesTheProfileOnlyForEligibleEquipment(bool forbidden, bool armor)
    {
        const uint skillId = 31837;
        var owner = new Character(null) { Id = 1 };
        var item = armor ? (EquipItem)new Armor() : new Weapon();
        item.Id = 10;
        item.TemplateId = forbidden ? 36502u : 9000048u;
        item.SlotType = SlotType.Inventory;
        var prism = new Item(20, new ItemTemplate { Id = 39320, UseSkillId = skillId }, 1);
        owner.Inventory = (Inventory)RuntimeHelpers.GetUninitializedObject(typeof(Inventory));
        var bag = new ItemContainer(owner.Id, SlotType.Inventory, false, owner);
        bag.Items.Add(item);
        bag.Items.Add(prism);
        typeof(Inventory).GetProperty(nameof(Inventory._itemContainers))!.SetValue(owner.Inventory,
            new Dictionary<SlotType, ItemContainer> { [SlotType.Inventory] = bag });

        var manager = new ItemManager(null, null, null, null, null, null);
        const BindingFlags privateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
        typeof(ItemManager).GetField("_allItems", privateInstance)!.SetValue(manager,
            new Dictionary<ulong, Item> { [prism.Id] = prism });
        typeof(ItemManager).GetField("_itemCapScales", privateInstance)!.SetValue(manager,
            new Dictionary<uint, ItemCapScale> { [skillId] = new() { SkillId = skillId, ScaleMin = 107, ScaleMax = 107 } });
        typeof(ItemManager).GetField("_itemCapScaleForbids", privateInstance)!.SetValue(manager, new HashSet<uint> { 36502 });
        var singleton = typeof(Singleton<ItemManager>).GetField("s_instance", BindingFlags.Static | BindingFlags.NonPublic)!;
        var previous = singleton.GetValue(null);
        var eligible = !forbidden && !armor;
        try
        {
            singleton.SetValue(null, manager);
            var effect = new SpecialEffect { SpecialEffectTypeId = SpecialType.ItemRefurbishment, Value1 = 1 };
            var skill = new Skill(new SkillTemplate
            {
                Id = skillId, TargetType = SkillTargetType.Item, Effects = [new SkillEffect { Template = effect }]
            });
            var caster = new SkillItem(owner.ObjId, prism.Id, prism.TemplateId);
            var target = new SkillCastItemTarget { Id = item.Id };
            if (!eligible)
            {
                var result = skill.Use(owner, caster, target, null, false, out _);
                await Assert.That(result).IsEqualTo(SkillResult.InvalidTarget);
            }

            effect.Apply(owner, caster, owner, target, null, new EffectSource(skill), null, DateTime.UnixEpoch);
        }
        finally
        {
            singleton.SetValue(null, previous);
        }

        var expected = eligible ? (ushort)107 : (ushort)0;
        await Assert.That(item.TemperPhysical).IsEqualTo(expected);
        await Assert.That(item.TemperMagical).IsEqualTo(expected);
    }
}
