using AAEmu.Game.Models.Game.InstantGame.Static;

namespace AAEmu.Game.Models.Game.InstantGame;

/// <summary>Rules for the default (unearned) arena win.</summary>
public static class InstantGameForfeitRules
{
    /// <summary>
    /// The corps that wins because the opponent has no participants left, or
    /// <see cref="InstantCorps.Invalid"/> when the match is not running or both sides are present.
    /// </summary>
    public static InstantCorps EmptyOpponent(int corps1, int corps2, bool started, bool resultsSent)
    {
        if (!started || resultsSent)
            return InstantCorps.Invalid;

        if (corps1 > 0 && corps2 == 0)
            return InstantCorps.Corps1;
        if (corps2 > 0 && corps1 == 0)
            return InstantCorps.Corps2;

        return InstantCorps.Invalid;
    }
}
