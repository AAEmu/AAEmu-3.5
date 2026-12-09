namespace AAEmu.Game.Models.Game.InstantGame;

public class GameRuleSet
{
    public uint Id { get; set; }
    public uint CorpsSize { get; set; }
    public uint Corps1FactionId { get; set; }
    public uint Corps2FactionId { get; set; }
    public int TimeOpening { get; set; }
    public int TimeUnearnedWin { get; set; }
    public int TimeEnding { get; set; }
    public int TimePlaying { get; set; }
    public int VictoryScore { get; set; }
    public uint BattlefieldId { get; set; }
    public int Mode { get; set; }
    public int PlayRoundCount { get; set; }
    public bool RoundWinAllKillCorps { get; set; }
    public int VictoryRoundWinCount { get; set; }
    public int ResurrectionDelay { get; set; }
    internal uint BonusWinner { get; init; }
    internal uint BonusLoser { get; init; }
    internal uint BonusNoDeath { get; init; }
    /// <summary>Arena ranking points credited to the winning / losing / drawing corps.</summary>
    public int RankWinPoint { get; init; }
    public int RankLosePoint { get; init; }
    public int RankDrawPoint { get; init; }
    public int RankInvalidPoint { get; init; }
    internal uint OpeningKillstreakSkillId { get; init; }
    internal Dictionary<uint, int> OpeningDoodadPhases { get; } = [];
    internal bool ResetKillstreakAfterRound { get; init; }

    internal bool UsesSoloRounds => Mode == 1 && CorpsSize == 1 && RoundWinAllKillCorps &&
        PlayRoundCount > 0 && VictoryRoundWinCount > 0;

    internal bool EndsSoloMatch(int round, int winningTeamRounds) =>
        round >= PlayRoundCount || winningTeamRounds >= VictoryRoundWinCount;

    internal uint SoloDeathWaitMilliseconds(long elapsedSincePreviousRound) =>
        (uint)Math.Clamp((long)TimePlaying * 60_000 + (long)ResurrectionDelay * 1000 -
            Math.Max(0, elapsedSincePreviousRound), 0, uint.MaxValue);
}
