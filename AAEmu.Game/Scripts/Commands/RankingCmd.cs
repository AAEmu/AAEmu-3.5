using AAEmu.Game.Core.Managers;
using AAEmu.Game.GameData;
using AAEmu.Game.Models.Game;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.Ranking;
using AAEmu.Game.Utils.Scripts;

namespace AAEmu.Game.Scripts.Commands;

/// <summary>Ranking board inspection and score administration.</summary>
public class RankingCmd : ICommand
{
    public string[] CommandNames { get; set; } = ["ranking", "rank"];

    public void OnLoad()
    {
        CommandManager.Instance.Register(CommandNames, this);
    }

    public string GetCommandLineHelp()
    {
        return "list|top <rankId> [count]|score <rankId>|add <rankId> <v1> [v2]";
    }

    public string GetCommandHelpText()
    {
        return "Ranking boards. 'list' shows the authored boards and their current period, " +
               "'top' shows the current standings, 'score' the caller's row and 'add' records a " +
               "test score.";
    }

    public void Execute(Character character, string[] args, IMessageOutput messageOutput)
    {
        if (character == null)
            return;

        var action = args.Length > 0 ? args[0].ToLowerInvariant() : "list";
        switch (action)
        {
            case "list":
                var now = DateTime.UtcNow;
                var boards = RankingGameData.Instance.SupportedRanks;
                CommandManager.SendNormalText(this, messageOutput, $"[Ranking] {boards.Count} supported board(s)");
                foreach (var board in boards)
                {
                    var period = board.PeriodAt(now);
                    var state = board.IsOpenAt(now) ? "open" : "closed";
                    var periodText = period is { } p
                        ? $"{p.Start:yyyy-MM-dd HH:mm}..{p.End:yyyy-MM-dd HH:mm} UTC"
                        : "no period";
                    CommandManager.SendNormalText(this, messageOutput,
                        $"  id={board.Id} kind={board.Kind} zoneGroup={board.ZoneGroupId} {state} {periodText} '{board.Name}'");
                }

                break;

            case "top":
                if (args.Length < 2 || !uint.TryParse(args[1], out var topRankId))
                {
                    CommandManager.SendErrorText(this, messageOutput, "top <rankId> [count]");
                    return;
                }

                var count = 10;
                if (args.Length > 2 && (!int.TryParse(args[2], out count) || count <= 0))
                {
                    CommandManager.SendErrorText(this, messageOutput, "count must be a positive number");
                    return;
                }

                var top = RankingManager.Instance.GetTop(topRankId, count, DateTime.UtcNow);
                CommandManager.SendNormalText(this, messageOutput,
                    $"[Ranking] board {topRankId}, {top.Count} row(s)");
                foreach (var row in top)
                {
                    CommandManager.SendNormalText(this, messageOutput,
                        $"  {row.Account} ({row.CharacterId}) v1={row.V1} v2={row.V2} world={row.WorldId} " +
                        $"updated={DateTimeOffset.FromUnixTimeSeconds(row.Updated):yyyy-MM-dd HH:mm} UTC");
                }

                break;

            case "score":
                if (args.Length < 2 || !uint.TryParse(args[1], out var scoreRankId))
                {
                    CommandManager.SendErrorText(this, messageOutput, "score <rankId>");
                    return;
                }

                var own = RankingManager.Instance.GetScore(scoreRankId, character.Id);
                CommandManager.SendNormalText(this, messageOutput,
                    own == null
                        ? $"No score on board {scoreRankId} for {character.Name}."
                        : $"Board {scoreRankId}: v1={own.V1} v2={own.V2} updated={DateTimeOffset.FromUnixTimeSeconds(own.Updated):yyyy-MM-dd HH:mm} UTC");
                break;

            case "add":
                if (args.Length < 3 || !uint.TryParse(args[1], out var addRankId) ||
                    !int.TryParse(args[2], out var v1))
                {
                    CommandManager.SendErrorText(this, messageOutput, "add <rankId> <v1> [v2]");
                    return;
                }

                var v2 = 0;
                if (args.Length > 3 && !int.TryParse(args[3], out v2))
                {
                    CommandManager.SendErrorText(this, messageOutput, "v2 must be a whole number");
                    return;
                }

                CommandManager.SendNormalText(this, messageOutput,
                    RankingManager.Instance.AddScore(character, addRankId, v1, v2)
                        ? $"Recorded v1={v1} v2={v2} on board {addRankId}."
                        : $"Board {addRankId} is unknown, unsupported or outside its scoring period.");
                break;

            default:
                CommandManager.SendErrorText(this, messageOutput, $"Unknown action '{action}'. {GetCommandLineHelp()}");
                break;
        }
    }
}
