#nullable enable

using AAEmu.Game.Models.Game.Items.Loots;

namespace AAEmu.UnitTests.Game.Models.Game.Items.Loots;

public class LootDiceRulesTests
{
    [Test]
    public async Task HighestRollWins_RegardlessOfOrder()
    {
        await Assert.That(Pick(("Ayla", 12), ("Belanthas", 87), ("Corin", 40))).IsEqualTo("Belanthas");
        await Assert.That(Pick(("Ayla", 87), ("Belanthas", 12), ("Corin", 40))).IsEqualTo("Ayla");
        await Assert.That(LootDiceRules.PickWinner(
            Rolls(("Corin", 33), ("Ayla", 90), ("Belanthas", 90)), _ => 1)).IsEqualTo("Belanthas");
    }

    [Test]
    public async Task PassAndNoAnswerNeverWin()
    {
        await Assert.That(Pick(("Ayla", -1), ("Belanthas", -1))).IsNull();
        await Assert.That(Pick(("Ayla", 0), ("Belanthas", -1))).IsNull();
        await Assert.That(LootDiceRules.HighestRollers(Rolls(("Ayla", 0), ("Belanthas", -1))).Count).IsEqualTo(0);
    }

    [Test]
    public async Task TieIsSettledOnlyAmongTheHighestRollers()
    {
        var tieCount = -1;
        var winner = LootDiceRules.PickWinner(
            Rolls(("Ayla", 70), ("Belanthas", 20), ("Corin", 70), ("Dalia", -1)),
            count =>
            {
                tieCount = count;
                return 1;
            });

        await Assert.That(tieCount).IsEqualTo(2);
        await Assert.That(winner).IsEqualTo("Corin");
    }

    [Test]
    public async Task SingleHighestRollerNeedsNoTieBreak()
    {
        var asked = false;
        var winner = LootDiceRules.PickWinner(Rolls(("Ayla", 70), ("Belanthas", 71)), _ =>
        {
            asked = true;
            return 0;
        });

        await Assert.That(winner).IsEqualTo("Belanthas");
        await Assert.That(asked).IsFalse();
    }

    [Test]
    public async Task Roll_IncludesBothOneAndHundred()
    {
        (int Min, int Max) asked = default;
        var low = LootDiceRules.Roll((min, max) =>
        {
            asked = (min, max);
            return min;
        });
        var high = LootDiceRules.Roll((_, max) => max - 1);

        await Assert.That(asked).IsEqualTo((1, 101));
        await Assert.That(low).IsEqualTo((sbyte)1);
        await Assert.That(high).IsEqualTo((sbyte)100);
    }

    [Test]
    public async Task RealRandomReachesBothEnds()
    {
        var random = new Random(4021);
        var rolls = Enumerable.Range(0, 20_000).Select(_ => LootDiceRules.Roll(random.Next)).ToList();

        await Assert.That(rolls.Min()).IsEqualTo((sbyte)1);
        await Assert.That(rolls.Max()).IsEqualTo((sbyte)100);
    }

    [Test]
    public async Task HundredBeatsNinetyNine()
    {
        await Assert.That(Pick(("Ayla", 99), ("Belanthas", 100))).IsEqualTo("Belanthas");
    }

    private static string? Pick(params (string Name, sbyte Roll)[] rolls) =>
        LootDiceRules.PickWinner(Rolls(rolls), count => count - 1);

    private static List<KeyValuePair<string, sbyte>> Rolls(params (string Name, sbyte Roll)[] rolls) =>
        rolls.Select(r => new KeyValuePair<string, sbyte>(r.Name, r.Roll)).ToList();
}
