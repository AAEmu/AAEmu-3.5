using AAEmu.Commons.IO;
using AAEmu.Game.Core.Managers;
using AAEmu.Game.GameData;
using AAEmu.Game.Models.Game;
using AAEmu.Game.Models.Game.Items;
using AAEmu.Game.Models.Game.Items.Templates;

using Microsoft.Data.Sqlite;

namespace AAEmu.UnitTests.Game.GameData;

[NotInParallel]
public class ItemSocketingGameDataTests
{
    [Test]
    public async Task OnlyTheVerifiedLunascaleClassUsesDeterministicSocketing()
    {
        var catalog = LoadCatalog();

        await Assert.That(catalog.IsDeterministicSocketingMaterial(39070)).IsTrue();
        await Assert.That(catalog.IsDeterministicSocketingMaterial(30930)).IsFalse();
    }

    [Test]
    [Arguments(2, 26077)]
    [Arguments(3, 38216)]
    [Arguments(4, 50354)]
    [Arguments(5, 62493)]
    [Arguments(6, 74632)]
    public async Task BowSocketingUsesTheCapturedCosts(int filled, int expectedCopper)
    {
        FormulaManager.Instance.Load();
        var catalog = LoadCatalog();
        var bow = Bow(filled);

        var result = catalog.GetDeterministicSocketingPlan(bow, Material(), out var slot, out var copper);

        await Assert.That(result).IsEqualTo(ErrorMessageType.NoErrorMessage);
        await Assert.That(slot).IsEqualTo(filled);
        await Assert.That(copper).IsEqualTo(expectedCopper);
    }

    [Test]
    public async Task PlanRejectsIncompatibleAndFullTargets()
    {
        var catalog = LoadCatalog();
        var material = Material();

        await Assert.That(catalog.GetDeterministicSocketingPlan(Bow(7), material, out _, out _))
            .IsEqualTo(ErrorMessageType.ItemSocketsFull);
        await Assert.That(catalog.GetDeterministicSocketingPlan(Bow(0, 14), material, out _, out _))
            .IsEqualTo(ErrorMessageType.BagInvalidItem);
        await Assert.That(catalog.GetDeterministicSocketingPlan(Bow(0, level: 19, requiredLevel: 59), material, out _, out _))
            .IsEqualTo(ErrorMessageType.BagInvalidItem);
        await Assert.That(catalog.GetDeterministicSocketingPlan(Bow(0, level: 39), material, out _, out _))
            .IsEqualTo(ErrorMessageType.BagInvalidItem);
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
        catalog.LoadSocketing(compact);
        return catalog;
    }

    private static EquipItem Bow(int filled, uint slotType = 18, int level = 59, int requiredLevel = 0)
    {
        var bow = new EquipItem(1, new WeaponTemplate
        {
            Id = 9000463,
            Level = level,
            LevelRequirement = requiredLevel,
            HoldableTemplate = new Holdable { SlotTypeId = slotType }
        }, 1) { Grade = 8 };
        for (var index = 0; index < filled; index++)
            bow.SocketGemIds[index] = 30930;
        return bow;
    }

    private static Item Material() => new(2, new ItemTemplate { Id = 39070, Level = 15 }, 1);
}
