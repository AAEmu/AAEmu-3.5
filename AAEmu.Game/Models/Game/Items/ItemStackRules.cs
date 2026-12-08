namespace AAEmu.Game.Models.Game.Items;

/// <summary>
/// Stack-compatibility rules shared by the merge paths.
/// </summary>
/// <remarks>
/// A merge keeps the target item's values, so only stacks that would not change grade, flags,
/// binding or timers may merge. Anything else must swap (or take a new slot) instead.
/// </remarks>
public static class ItemStackRules
{
    /// <summary>
    /// Whether <paramref name="from"/> may be merged into the stack <paramref name="target"/>.
    /// </summary>
    public static bool CanMerge(Item from, Item target, int maxCount)
    {
        return from != null
               && target != null
               && maxCount > 1
               && from.TemplateId == target.TemplateId
               && from.Grade == target.Grade
               && from.ItemFlags == target.ItemFlags
               && from.ExpirationTime == target.ExpirationTime
               && from.UnpackTime == target.UnpackTime
               && from.UnsecureTime == target.UnsecureTime
               && from.UccId == target.UccId;
    }
}
