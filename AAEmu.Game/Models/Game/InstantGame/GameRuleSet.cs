namespace AAEmu.Game.Models.Game.InstantGame;

public class GameRuleSet
{
    public uint Id { get; set; }
    public uint CorpsSize { get; set; }
    public uint Corps1FactionId { get; set; }
    public uint Corps2FactionId { get; set; }
    public int TimeOpening { get; set; }
    public int TimeEnding { get; set; }
    public int TimePlaying { get; set; }
    public int VictoryScore { get; set; }
    public uint BattlefieldId { get; set; }
    public int Mode { get; set; }
    public int PlayRoundCount { get; set; }
    public bool RoundWinAllKillCorps { get; set; }
    public int VictoryRoundWinCount { get; set; }
    public int ResurrectionDelay { get; set; }

    internal bool UsesSoloRounds => Mode == 1 && CorpsSize == 1 && RoundWinAllKillCorps &&
        PlayRoundCount > 0 && VictoryRoundWinCount > 0;

    internal bool EndsSoloMatch(int round, int winningTeamRounds) =>
        round >= PlayRoundCount || winningTeamRounds >= VictoryRoundWinCount;
}
