using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.Items;
using AAEmu.Game.Models.Game.Items.Templates;

namespace AAEmu.UnitTests.Game.Models;

public class BeautySalonRulesTests
{
    private static BodyPartTemplate Hair(uint modelId = 5, bool npcOnly = false,
        uint slot = (uint)EquipmentItemSlotType.Hair) => new()
    {
        SlotTypeId = slot,
        NpcOnly = npcOnly,
        ModelId = modelId
    };

    [Test]
    public async Task IsValidHair_ZeroIsBald_IsTrue()
    {
        await Assert.That(BeautySalonRules.IsValidHair(0, null, 5)).IsTrue();
    }

    [Test]
    public async Task IsValidHair_MissingTemplate_IsFalse()
    {
        await Assert.That(BeautySalonRules.IsValidHair(1, null, 5)).IsFalse();
    }

    [Test]
    public async Task IsValidHair_NotHairSlot_IsFalse()
    {
        await Assert.That(BeautySalonRules.IsValidHair(1, Hair(slot: (uint)EquipmentItemSlotType.Face), 5)).IsFalse();
    }

    [Test]
    public async Task IsValidHair_NpcOnly_IsFalse()
    {
        await Assert.That(BeautySalonRules.IsValidHair(1, Hair(npcOnly: true), 5)).IsFalse();
    }

    [Test]
    public async Task IsValidHair_ModelMismatch_IsFalse()
    {
        await Assert.That(BeautySalonRules.IsValidHair(1, Hair(modelId: 6), 5)).IsFalse();
    }

    [Test]
    public async Task IsValidHair_ModelMatchOrUnrestricted_IsTrue()
    {
        await Assert.That(BeautySalonRules.IsValidHair(1, Hair(modelId: 5), 5)).IsTrue();
        await Assert.That(BeautySalonRules.IsValidHair(1, Hair(modelId: 6), 0)).IsTrue();
        await Assert.That(BeautySalonRules.IsValidHair(1, Hair(modelId: 0), 5)).IsTrue();
    }
}
