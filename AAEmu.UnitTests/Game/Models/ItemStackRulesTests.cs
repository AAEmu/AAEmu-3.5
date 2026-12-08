using AAEmu.Game.Models.Game.Items;
using AAEmu.UnitTests.Utils.Mocks;

namespace AAEmu.UnitTests.Game.Models;

public class ItemStackRulesTests
{
    private static Item MakeItem(uint templateId = 1, byte grade = 0, int count = 1)
    {
        var item = new ItemMock(1, count);
        item.TemplateId = templateId;
        item.Grade = grade;
        return item;
    }

    [Test]
    public async Task CanMerge_SameStackKind_IsTrue()
    {
        var from = MakeItem();
        var target = MakeItem(count: 5);

        await Assert.That(ItemStackRules.CanMerge(from, target, 100)).IsTrue();
    }

    [Test]
    public async Task CanMerge_DifferentGrade_IsFalse()
    {
        var from = MakeItem(grade: 0);
        var target = MakeItem(grade: 1);

        await Assert.That(ItemStackRules.CanMerge(from, target, 100)).IsFalse();
    }

    [Test]
    public async Task CanMerge_DifferentFlags_IsFalse()
    {
        var from = MakeItem();
        var target = MakeItem();
        target.SetFlag(ItemFlag.SoulBound);

        await Assert.That(ItemStackRules.CanMerge(from, target, 100)).IsFalse();
    }

    [Test]
    public async Task CanMerge_DifferentUcc_IsFalse()
    {
        var from = MakeItem();
        var target = MakeItem();
        target.UccId = 42;

        await Assert.That(ItemStackRules.CanMerge(from, target, 100)).IsFalse();
    }

    [Test]
    public async Task CanMerge_DifferentTimers_IsFalse()
    {
        var from = MakeItem();
        var target = MakeItem();
        target.ExpirationTime = DateTime.UtcNow.AddHours(1);

        await Assert.That(ItemStackRules.CanMerge(from, target, 100)).IsFalse();
    }

    [Test]
    public async Task CanMerge_NonStackableOrNull_IsFalse()
    {
        await Assert.That(ItemStackRules.CanMerge(MakeItem(), MakeItem(), 1)).IsFalse();
        await Assert.That(ItemStackRules.CanMerge(null, MakeItem(), 100)).IsFalse();
        await Assert.That(ItemStackRules.CanMerge(MakeItem(), null, 100)).IsFalse();
    }
}
