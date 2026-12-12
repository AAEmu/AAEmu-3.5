namespace AAEmu.Game.Models.Game.InstantGame;

/// <summary>
/// Arena rating delta of a decisive 1x1 match. The 3.5 client data stores the curve in
/// <c>formulas.id=43</c> (<c>EloRatingCalculation</c>) and its denominator in <c>constants.id=27</c>.
/// Seven AAC <c>SCInstantGameEnd</c> captures in <c>Docs/Packets/AAC3500_ArenaParticipationReward.md</c>
/// reproduce their signed changes with a game result of 1 (win) or 0 (loss), rounded away from zero.
/// Draws and forfeits are not covered by those captures and deliberately have no rule here.
/// </summary>
public static class ArenaRatingRules
{
    /// <summary>Set to 0 to restore the legacy behaviour of applying no rating change.</summary>
    public const string EnabledEnvVar = "AAEMU_ARENA_RATING_RULES";

    public static bool Enabled { get; } = Environment.GetEnvironmentVariable(EnabledEnvVar) != "0";

    /// <summary>The authored 3.5 <c>constants.id=27</c> value.</summary>
    public const int DefaultRating = 4000;

    private const double Scale = 100d;

    public static int WinnerChange(int myRating, int enemyRating, int defaultRating = DefaultRating) =>
        Change(myRating, enemyRating, 1d, defaultRating);

    public static int LoserChange(int myRating, int enemyRating, int defaultRating = DefaultRating) =>
        Change(myRating, enemyRating, 0d, defaultRating);

    private static int Change(int myRating, int enemyRating, double gameResult, int defaultRating)
    {
        if (!Enabled || defaultRating <= 0)
            return 0;

        var exponent = ((double)enemyRating - myRating) / defaultRating;
        if (!double.IsFinite(exponent))
            return 0;

        var expected = 1d / (1d + Math.Pow(10d, exponent));
        var delta = Scale * (gameResult - expected);
        if (!double.IsFinite(delta))
            return 0;

        return (int)(delta >= 0d ? Math.Ceiling(delta) : Math.Floor(delta));
    }
}
