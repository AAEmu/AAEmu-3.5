using AAEmu.Game.Models.Game.Items;
using AAEmu.Game.Models.Game.Items.Templates;

namespace AAEmu.Game.Models.Game.Char;

/// <summary>Validation rules of the beauty salon hair request.</summary>
public static class BeautySalonRules
{
    /// <summary>
    /// Whether <paramref name="hairModel"/> may be worn as hair by a character whose race/gender
    /// model is <paramref name="characterModelId"/>.
    /// </summary>
    /// <remarks>
    /// Zero is the bald / empty hair slot and never grants an item. Otherwise the real data
    /// decides: an <c>item_body_parts</c> row in the hair slot, not <c>npc_only</c>, whose
    /// <c>model_id</c> matches the character model (a zero model on either side does not
    /// restrict).
    /// </remarks>
    public static bool IsValidHair(uint hairModel, BodyPartTemplate part, uint characterModelId)
    {
        if (hairModel == 0)
            return true;
        if (part == null)
            return false;
        if (part.SlotTypeId != (uint)EquipmentItemSlotType.Hair || part.NpcOnly)
            return false;

        return characterModelId == 0 || part.ModelId == 0 || part.ModelId == characterModelId;
    }
}
