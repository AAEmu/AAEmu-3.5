#nullable enable

namespace AAEmu.Game.Models.Game.Quests;

/// <summary>
/// Распределение слотов целей квеста. Каждый компонент Progress получает собственный
/// слот (0..4), а объекты других компонентов — оставшиеся слоты, чтобы не перезаписывать
/// счётчики журнала.
/// </summary>
public static class QuestObjectiveSlotRules
{
    public const byte NoSlot = 0xFF;
    public const int MaxSlots = 5;

    public static byte SlotForProgressComponent(int progressComponentIndex, int maxSlots) =>
        progressComponentIndex < 0 || progressComponentIndex >= maxSlots
            ? NoSlot
            : (byte)progressComponentIndex;

    public static byte NextIndex(ref byte actIndex, bool countsAsObjective, int maxSlots)
    {
        if (!countsAsObjective || actIndex >= maxSlots)
            return NoSlot;

        var assigned = actIndex;
        actIndex++;
        return assigned;
    }
}
