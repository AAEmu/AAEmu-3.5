using AAEmu.Game.Models.Game.InstantGame;

namespace AAEmu.UnitTests.Game.Models.Game.InstantGame;

/// <summary>
/// The 3.5 arena rating change. Seven AAC SCInstantGameEnd captures in
/// Docs/Packets/AAC3500_ArenaParticipationReward.md record the final rating and its signed change;
/// subtracting the change gives the before-ratings in the table below. compact.sqlite3
/// formulas.id=43 (EloRatingCalculation) and constants.id=27 (4000) define the curve.
/// </summary>
public class ArenaRatingRulesTests
{
    [Test]
    [Arguments(3772, 4000, 54)]
    [Arguments(3826, 3946, 52)]
    [Arguments(3878, 3894, 51)]
    [Arguments(3929, 3843, 49)]
    [Arguments(3978, 3794, 48)]
    [Arguments(4010, 3900, 49)]
    [Arguments(4000, 4000, 50)]
    public async Task WinnerChange_ReproducesCapturedArenaResults(int winnerBefore, int loserBefore, int expected)
    {
        await Assert.That(ArenaRatingRules.WinnerChange(winnerBefore, loserBefore)).IsEqualTo(expected);
    }

    [Test]
    [Arguments(3772, 4000, 54)]
    [Arguments(3878, 3894, 51)]
    [Arguments(4000, 4000, 50)]
    public async Task LoserChange_IsTheSameMagnitudeRemoved(int winnerBefore, int loserBefore, int expected)
    {
        // The capture records the same amount being subtracted from the loser.
        await Assert.That(ArenaRatingRules.LoserChange(loserBefore, winnerBefore)).IsEqualTo(-expected);
    }

    [Test]
    public async Task DefaultRating_IsTheAuthoredConstant()
    {
        await Assert.That(ArenaRatingRules.DefaultRating).IsEqualTo(4000);
    }

    [Test]
    public async Task Change_FailsClosedWhenTheAuthoredDenominatorIsMissing()
    {
        await Assert.That(ArenaRatingRules.WinnerChange(4000, 4000, 0)).IsEqualTo(0);
        await Assert.That(ArenaRatingRules.LoserChange(4000, 4000, -1)).IsEqualTo(0);
    }
}
