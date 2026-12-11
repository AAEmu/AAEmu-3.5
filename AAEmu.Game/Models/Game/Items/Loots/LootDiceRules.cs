#nullable enable

namespace AAEmu.Game.Models.Game.Items.Loots;

/// <summary>
/// Кубик добычи: бросок 1–100, побеждает наибольшее значение; pass (-1) и отсутствие
/// ответа (0) никогда не выигрывают.
/// </summary>
public static class LootDiceRules
{
    public const sbyte LowestRoll = 1;
    public const sbyte HighestRoll = 100;

    /// <summary>Один бросок, обе границы включены; <paramref name="next"/> — <c>Random.Next(min, max)</c>.</summary>
    public static sbyte Roll(Func<int, int, int> next) => (sbyte)next(LowestRoll, HighestRoll + 1);

    /// <summary>
    /// Победитель с наибольшим броском или default, если никто не бросил. Ничья решается
    /// <paramref name="pickTied"/> — индексом в списке претендентов.
    /// </summary>
    public static TMember? PickWinner<TMember>(IEnumerable<KeyValuePair<TMember, sbyte>> rolls, Func<int, int> pickTied)
    {
        var tied = HighestRollers(rolls);
        return tied.Count switch
        {
            0 => default,
            1 => tied[0],
            _ => tied[Math.Clamp(pickTied(tied.Count), 0, tied.Count - 1)],
        };
    }

    /// <summary>Бросившие максимальное значение, в порядке исходного списка.</summary>
    public static List<TMember> HighestRollers<TMember>(IEnumerable<KeyValuePair<TMember, sbyte>> rolls)
    {
        var rolled = rolls.Where(r => r.Value > 0).ToList();
        if (rolled.Count == 0)
            return [];

        var highest = rolled.Max(r => r.Value);
        return rolled.Where(r => r.Value == highest).Select(r => r.Key).ToList();
    }
}
