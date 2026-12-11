#nullable enable

using AAEmu.Game.Models.Game.Skills.DynamicEffects;
using AAEmu.Game.Models.Game.Units;

namespace AAEmu.Game.Models.Game.Char;

/// <summary>
/// Чистые правила 3.5 для Утстина. Точные сетевые форматы не подтверждены записью
/// клиента, поэтому здесь нет никаких opcode и полей пакетов.
/// </summary>
public static class BlessUthstinRules
{
    public const int StatCount = 5;
    public const int ExtendStep = 20;
    public const int MaxExtend = 100;
    /// <summary>Базовый лимит: точное значение 3.5 требует записи клиента.</summary>
    public const int BaseMaxStats = 100;
    public const int ExtendNeedCount = 1;
    public const int ApplyItemId = 8001318;
    public const int ExtendItemId = 8001352;
    public const int InitItemId = 8001353;

    private static readonly UnitAttribute[] Stats =
    [
        UnitAttribute.Str, UnitAttribute.Dex, UnitAttribute.Sta, UnitAttribute.Int, UnitAttribute.Spi
    ];

    public static UnitAttribute StatAt(int index) => Stats[index];

    public static int IndexOf(UnitAttribute attribute) => Array.IndexOf(Stats, attribute);

    /// <summary>Формула 44: стоимость следующего применения = count^2 + 1.</summary>
    public static int ApplyCost(int applyCount) => applyCount * applyCount + 1;

    /// <summary>Формула 45: одно расширение за раз.</summary>
    public static int ExtendCost(int extendCount) => extendCount > 0 ? ExtendNeedCount : 0;

    /// <summary>Взвешенный выбор характеристики с ненулевым весом.</summary>
    public static UnitAttribute Pick(AttributeWeight weight, Func<int, int> next)
    {
        var entries = new[]
        {
            (UnitAttribute.Str, weight.Str), (UnitAttribute.Dex, weight.Dex),
            (UnitAttribute.Sta, weight.Sta), (UnitAttribute.Int, weight.Int),
            (UnitAttribute.Spi, weight.Spi)
        }.Where(e => e.Item2 > 0).ToArray();
        if (entries.Length == 0)
            return UnitAttribute.Fai;

        var total = entries.Sum(e => e.Item2);
        var roll = next(total);
        var acc = 0;
        foreach (var (attribute, weightValue) in entries)
        {
            acc += weightValue;
            if (roll < acc)
                return attribute;
        }
        return entries[^1].Item1;
    }

    /// <summary>Подъём и снижение не могут быть одной и той же характеристикой.</summary>
    public static bool DistinctStats(UnitAttribute rise, UnitAttribute drop) => rise != drop && rise != UnitAttribute.Fai && drop != UnitAttribute.Fai;

    /// <summary>Клиент проверяет, что после снижения характеристика не уходит ниже нуля.</summary>
    public static bool FloorAllows(int baseValue, int appliedDelta, int drop) => baseValue + appliedDelta - drop >= 0;

    /// <summary>Сумма положительных применений не может превышать лимит.</summary>
    public static bool CapAllows(int totalPositiveApplied, int rise, int maxStats) => totalPositiveApplied + rise <= maxStats;

    public static int ExtendMaxStats(int current, int extensions) =>
        Math.Min(MaxExtend, current + extensions * ExtendStep);
}
