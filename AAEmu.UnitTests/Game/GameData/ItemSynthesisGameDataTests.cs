using AAEmu.Commons.IO;
using AAEmu.Commons.Network;
using AAEmu.Game.Core.Packets.G2C;
using AAEmu.Game.GameData;
using AAEmu.Game.Models.Game.Items;
using AAEmu.Game.Models.Game.Items.Templates;
using AAEmu.Game.Models.Game.Units;
using AAEmu.Game.Models.StaticValues;

using Microsoft.Data.Sqlite;

namespace AAEmu.UnitTests.Game.GameData;

public class ItemSynthesisGameDataTests
{
    [Test]
    [Arguments(0, 0, 200, 0, 0)]
    [Arguments(0, 200, 400, 2, 1)]
    [Arguments(2, 1000, 1200, 3, 0)]
    public async Task StoneSynthesisMatchesCapturedExperiencePriceAndGrades(
        int grade, int before, int expectedExperience, int expectedGrade, int unlocked)
    {
        var catalog = LoadCatalog();
        var target = Target(8000012, (byte)grade, (uint)before);
        var first = Material(1, 8000007, 0);
        var second = Material(2, 8000007, 0);

        var valid = catalog.TryPlanSynthesis(target, first, second, out var plan);

        await Assert.That(valid).IsTrue();
        await Assert.That(plan.Experience).IsEqualTo((uint)expectedExperience);
        await Assert.That(plan.Grade).IsEqualTo((byte)expectedGrade);
        await Assert.That(plan.Copper).IsEqualTo(200);
        await Assert.That(plan.NewAttributes).IsEqualTo(unlocked);
    }

    [Test]
    [Arguments(16000, 35522u, 9000002, 3, 17600, 73600)]
    [Arguments(17600, 26060u, 9000002, 3, 19200, 73600)]
    [Arguments(19200, 27334u, 9000003, 4, 21800, 119600)]
    public async Task HaslaSynthesisCombinesTheHalfExperienceOfBothWeapons(
        int before, uint secondTemplateId, int secondCategory, int secondGrade, int expectedExperience, int expectedCost)
    {
        var catalog = LoadCatalog();
        var target = new EquipItem(100, new WeaponTemplate
        {
            Id = 9000463, ItemRndAttrCategoryId = 9000001, ImplId = ItemImplEnum.Weapon
        }, 1)
        {
            Grade = 7, RemainingExperience = (uint)before
        };
        var first = new EquipItem(1, new WeaponTemplate
        {
            Id = 26060, ItemRndAttrCategoryId = 9000002, ImplId = ItemImplEnum.Weapon
        }, 1) { Grade = 3 };
        var second = new EquipItem(2, new WeaponTemplate
        {
            Id = secondTemplateId, ItemRndAttrCategoryId = secondCategory, ImplId = ItemImplEnum.Weapon
        }, 1) { Grade = (byte)secondGrade };

        await Assert.That(catalog.TryPlanSynthesis(target, first, Material(3, 8000007, 0), out _)).IsFalse();

        await Assert.That(catalog.TryPlanSynthesis(target, first, second, out var plan)).IsTrue();
        await Assert.That(plan.Experience).IsEqualTo((uint)expectedExperience);
        await Assert.That(plan.Grade).IsEqualTo((byte)7);
        await Assert.That(plan.Copper).IsEqualTo(expectedCost);
        await Assert.That(plan.NewAttributes).IsEqualTo(0);
    }

    [Test]
    [Arguments(3, 393, 4, 39078u, 3, 4, 813, 9240, 0)]
    [Arguments(4, 813, 6, 39079u, 4, 5, 1632, 22932, 1)]
    public async Task CloakSynthesisAcceptsCapturedArmorMaterials(int grade, int before, int firstGrade,
        uint secondTemplateId, int secondGrade, int expectedGrade, int expectedExperience, int expectedCost, int unlocked)
    {
        var catalog = LoadCatalog();
        var target = Target(13, (byte)grade, (uint)before, 38679);
        var first = Target(19, (byte)firstGrade, 0, 39079, 1);
        var second = Target(19, (byte)secondGrade, 0, secondTemplateId, 2);

        await Assert.That(catalog.TryPlanSynthesis(target, first, second, out var plan)).IsTrue();
        await Assert.That(plan.Grade).IsEqualTo((byte)expectedGrade);
        await Assert.That(plan.Experience).IsEqualTo((uint)expectedExperience);
        await Assert.That(plan.Copper).IsEqualTo(expectedCost);
        await Assert.That(plan.NewAttributes).IsEqualTo(unlocked);
    }

    [Test]
    public async Task CloakAttributeIsReconstructedFromSavedGradeExperienceAndGroup()
    {
        var catalog = LoadCatalog();
        var target = Target(13, 5, 1632, 38679);
        target.EvolvedAttributeGroupIds[0] = 14;
        target.EvolvedAttributeGroupIds[1] = 35;
        var body = new PacketStream();
        target.WriteDetails(body);
        var restored = Target(13, target.Grade, 0, 38679);
        restored.ReadDetails(new PacketStream(body.GetBytes()));

        await Assert.That(catalog.TryGetSynthesisAttribute(restored, restored.EvolvedAttributeGroupIds[0], out var original)).IsTrue();
        await Assert.That(original.Value).IsEqualTo(26);
        await Assert.That(catalog.TryGetSynthesisAttribute(restored, restored.EvolvedAttributeGroupIds[1], out var added)).IsTrue();
        await Assert.That(added.Value).IsEqualTo(14);
    }

    [Test]
    public async Task EarlyCloakSynthesisOnlyOffersTheActiveAttributeGroup()
    {
        var catalog = LoadCatalog();
        var target = Target(13, 1, 0, 38679);
        var first = Target(19, 0, 0, 39079, 1);
        var second = Target(19, 0, 0, 39078, 2);
        await Assert.That(catalog.TryPlanSynthesis(target, first, second, out var plan)).IsTrue();
        await Assert.That(plan.Grade).IsEqualTo((byte)2);
        await Assert.That(plan.Experience).IsEqualTo(150u);

        target.EvolvedAttributeGroupIds[0] = 14;
        await Assert.That(catalog.TryPickSynthesisAttributes(target, plan, out _)).IsFalse();

        target.EvolvedAttributeGroupIds[0] = 0;
        await Assert.That(catalog.TryPickSynthesisAttributes(target, plan, out var added)).IsTrue();
        await Assert.That(added.Count).IsEqualTo(1);
        await Assert.That(added[0].Attribute.GroupId).IsEqualTo(14u);
        await Assert.That(added[0].Attribute.Value).IsEqualTo(7);
    }

    [Test]
    public async Task ExistingStoneAttributeGrowsWithinTheSameGrade()
    {
        var catalog = LoadCatalog();
        var target = Target(8000012, 2, 600);

        await Assert.That(catalog.TryGetSynthesisAttribute(target, 8000170, out var attribute)).IsTrue();
        await Assert.That(attribute.Value).IsEqualTo(77);
    }

    [Test]
    [Arguments(8000012, 8001856u)]
    [Arguments(8000002, 8001095u)]
    public async Task StoneSynthesisUnlocksAnAttributeAvailableAtTheNewGrade(int categoryId, uint templateId)
    {
        var catalog = LoadCatalog();
        var target = Target(categoryId, 0, 200, templateId);
        var first = Material(1, 8000007, 0);
        var second = Material(2, 8000007, 0);
        await Assert.That(catalog.TryPlanSynthesis(target, first, second, out var plan)).IsTrue();
        await Assert.That(catalog.TryPickSynthesisAttributes(target, plan, out var added)).IsTrue();

        await Assert.That(added.Count).IsEqualTo(1);
        await Assert.That(added[0].Attribute.Value).IsNotEqualTo(0);
    }

    [Test]
    public async Task SavedAttributeGroupIsReadEvenWhenItsCurrentGradeIsInactive()
    {
        var catalog = LoadCatalog();
        var target = Target(8000012, 2, 400);
        target.EvolvedAttributeGroupIds[0] = 8000190;

        await Assert.That(catalog.TryGetSynthesisAttribute(target, target.EvolvedAttributeGroupIds[0], out var attribute)).IsTrue();
        await Assert.That(attribute.Value).IsEqualTo(0);

        target.Grade = 10;
        target.RemainingExperience = 18000;
        await Assert.That(catalog.TryGetSynthesisAttribute(target, target.EvolvedAttributeGroupIds[0], out attribute)).IsTrue();
        await Assert.That(attribute.Value).IsEqualTo(26);
    }

    [Test]
    public async Task MaterialMustMatchTheCategoryAndGradeLimit()
    {
        var catalog = LoadCatalog();
        var target = Target(8000012, 3, 1200);
        var outdatedStone = Material(1, 8000007, 0);
        var suitableStone = Material(2, 8000008, 3);
        var otherCategory = Material(3, 19, 3);

        await Assert.That(catalog.TryPlanSynthesis(target, outdatedStone, suitableStone, out _)).IsFalse();
        await Assert.That(catalog.TryPlanSynthesis(target, otherCategory, suitableStone, out _)).IsFalse();
        await Assert.That(catalog.TryPlanSynthesis(target, suitableStone, Material(4, 8000008, 3), out _)).IsTrue();
    }

    [Test]
    public async Task AddedAttributeMatchesCapturedResult()
    {
        var catalog = LoadCatalog();
        var target = Target(8000012, 2, 400);
        const uint groupId = 8000170;

        await Assert.That(catalog.TryGetSynthesisAttribute(target, groupId, out var attribute)).IsTrue();
        await Assert.That(attribute.Id).IsEqualTo(UnitAttribute.MagicResist);
        await Assert.That(attribute.Value).IsEqualTo(65);
        var result = new SCItemEvolvingPacket(73789630000001, 0, 2, [(0, attribute)]);
        var bytes = result.Write(new PacketStream()).GetBytes();
        await Assert.That(Convert.ToHexString(bytes)).IsEqualTo("01812BAF7C1C43000002DB000000000000DB00000000000000000140000041000000");
    }

    [Test]
    public async Task SelectedAttributeAndExperienceSurviveSavingEquipment()
    {
        var catalog = LoadCatalog();
        var target = Target(8000012, 0, 200);
        var first = Material(1, 8000007, 0);
        var second = Material(2, 8000007, 0);

        await Assert.That(catalog.TryPlanSynthesis(target, first, second, out var plan)).IsTrue();
        await Assert.That(catalog.TryPickSynthesisAttributes(target, plan, out var added)).IsTrue();
        await Assert.That(added.Count).IsEqualTo(1);
        var (slot, attribute) = added[0];
        target.Grade = plan.Grade;
        target.RemainingExperience = plan.Experience;
        target.EvolvedAttributeGroupIds[slot] = attribute.GroupId;

        var body = new PacketStream();
        target.WriteDetails(body);
        var restored = Target(8000012, plan.Grade, 0);
        restored.ReadDetails(new PacketStream(body.GetBytes()));

        await Assert.That(restored.RemainingExperience).IsEqualTo(400u);
        var restoredGroupId = restored.EvolvedAttributeGroupIds[slot];
        await Assert.That(catalog.TryGetSynthesisAttribute(restored, restoredGroupId, out var restoredAttribute)).IsTrue();
        await Assert.That(restoredAttribute).IsEqualTo(attribute);
    }

    private static ItemGameData LoadCatalog()
    {
        var settings = new SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(FileManager.AppPath, "Data", "compact.sqlite3"),
            Mode = SqliteOpenMode.ReadOnly
        };
        using var compact = new SqliteConnection(settings.ConnectionString);
        compact.Open();
        var catalog = new ItemGameData();
        catalog.LoadSynthesis(compact);
        return catalog;
    }

    private static EquipItem Target(int categoryId, byte grade, uint exp, uint templateId = 8001856, ulong itemId = 100)
        => new(itemId, new EquipItemTemplate { Id = templateId, ItemRndAttrCategoryId = categoryId, ImplId = ItemImplEnum.Armor }, 1)
        { Grade = grade, RemainingExperience = exp };

    private static Item Material(ulong id, int categoryId, byte grade)
        => new(id, new EquipItemTemplate { Id = 8000929, ItemRndAttrCategoryId = categoryId, ImplId = ItemImplEnum.Misc }, 1)
        { Grade = grade };
}
