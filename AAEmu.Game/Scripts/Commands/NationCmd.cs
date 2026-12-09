using AAEmu.Game.Core.Managers;
using AAEmu.Game.Models.Game;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.Faction;
using AAEmu.Game.Utils.Scripts;

namespace AAEmu.Game.Scripts.Commands;

/// <summary>Player-nation inspection and administration.</summary>
public class NationCmd : ICommand
{
    public string[] CommandNames { get; set; } = ["nation"];

    public void OnLoad()
    {
        CommandManager.Instance.Register(CommandNames, this);
    }

    public string GetCommandLineHelp()
    {
        return "list|info|create <name>|rename <name>|relation <nationId> <factionId> <hostile|neutral|friendly> [minutes]|limits";
    }

    public string GetCommandHelpText()
    {
        return "Player nations. 'create' founds a nation from your expedition (owner only), 'rename' " +
               "changes its name, 'relation' edits the relation overlay and 'limits' shows the " +
               "authored member caps.";
    }

    public void Execute(Character character, string[] args, IMessageOutput messageOutput)
    {
        if (character == null)
            return;

        var action = args.Length > 0 ? args[0].ToLowerInvariant() : "list";
        switch (action)
        {
            case "list":
                var nations = NationManager.Instance.All;
                CommandManager.SendNormalText(this, messageOutput, $"[Nation] {nations.Count} nation(s)");
                foreach (var nation in nations.OrderBy(nation => nation.Id))
                {
                    CommandManager.SendNormalText(this, messageOutput,
                        $"  id={nation.Id} '{nation.Name}' expedition={nation.ExpeditionId} " +
                        $"owner={nation.OwnerName} relations={nation.Relations.Count}");
                }

                break;

            case "info":
                var current = NationManager.Instance.GetNationForCharacter(character);
                CommandManager.SendNormalText(this, messageOutput, current == null
                    ? "You do not belong to a player nation."
                    : $"Nation {current.Id} '{current.Name}', expedition {current.ExpeditionId}, owner {current.OwnerName}, " +
                      $"{current.Relations.Count} relation(s)");
                break;

            case "create":
                if (args.Length < 2)
                {
                    CommandManager.SendErrorText(this, messageOutput, "create <name>");
                    return;
                }

                ReportCreate(messageOutput, NationManager.Instance.CreateNation(character, JoinName(args, 1)));
                break;

            case "rename":
                if (args.Length < 2)
                {
                    CommandManager.SendErrorText(this, messageOutput, "rename <name>");
                    return;
                }

                ReportRename(messageOutput, NationManager.Instance.RenameNation(character, JoinName(args, 1)));
                break;

            case "relation":
                if (args.Length < 4 || !uint.TryParse(args[1], out var nationId) ||
                    !uint.TryParse(args[2], out var otherFactionId) ||
                    !TryParseState(args[3], out var state))
                {
                    CommandManager.SendErrorText(this, messageOutput,
                        "relation <nationId> <factionId> <hostile|neutral|friendly> [minutes]");
                    return;
                }

                var minutes = 0;
                if (args.Length > 4 && (!int.TryParse(args[4], out minutes) || minutes < 0))
                {
                    CommandManager.SendErrorText(this, messageOutput, "minutes must be zero or positive");
                    return;
                }

                CommandManager.SendNormalText(this, messageOutput,
                    NationManager.Instance.SetRelation(nationId, otherFactionId, state, minutes)
                        ? $"Nation {nationId} relation to {otherFactionId} set to {state}" +
                          (minutes > 0 ? $" for {minutes} minute(s)" : string.Empty)
                        : $"No nation {nationId}");
                break;

            case "limits":
                for (var dominions = 0; dominions <= 6; dominions++)
                    CommandManager.SendNormalText(this, messageOutput,
                        $"  dominions={dominions} members={NationManager.Instance.MaxMembersForDominions(dominions)}");
                break;

            default:
                CommandManager.SendErrorText(this, messageOutput, $"Unknown action '{action}'. {GetCommandLineHelp()}");
                break;
        }
    }

    private void ReportCreate(IMessageOutput messageOutput, NationCreateResult result)
    {
        switch (result)
        {
            case NationCreateResult.Success:
                CommandManager.SendNormalText(this, messageOutput, "Nation founded.");
                break;
            case NationCreateResult.Disabled:
                CommandManager.SendErrorText(this, messageOutput, "Player nations are disabled by the feature flag.");
                break;
            case NationCreateResult.NoExpedition:
                CommandManager.SendErrorText(this, messageOutput, "You must be in an expedition.");
                break;
            case NationCreateResult.NotExpeditionOwner:
                CommandManager.SendErrorText(this, messageOutput, "Only the expedition owner can found a nation.");
                break;
            case NationCreateResult.AlreadyNation:
                CommandManager.SendErrorText(this, messageOutput, "Your expedition already belongs to a nation.");
                break;
            case NationCreateResult.InvalidName:
                CommandManager.SendErrorText(this, messageOutput, "Invalid nation name.");
                break;
            case NationCreateResult.NameExists:
                CommandManager.SendErrorText(this, messageOutput, "That name is already in use.");
                break;
            case NationCreateResult.MemberLimit:
                CommandManager.SendErrorText(this, messageOutput, "The expedition exceeds the nation member limit.");
                break;
        }
    }

    private void ReportRename(IMessageOutput messageOutput, NationRenameResult result)
    {
        switch (result)
        {
            case NationRenameResult.Success:
                CommandManager.SendNormalText(this, messageOutput, "Nation renamed.");
                break;
            case NationRenameResult.NotFound:
                CommandManager.SendErrorText(this, messageOutput, "You do not belong to a player nation.");
                break;
            case NationRenameResult.NotOwner:
                CommandManager.SendErrorText(this, messageOutput, "Only the nation owner can rename it.");
                break;
            case NationRenameResult.InvalidName:
                CommandManager.SendErrorText(this, messageOutput, "Invalid nation name.");
                break;
            case NationRenameResult.NameExists:
                CommandManager.SendErrorText(this, messageOutput, "That name is already in use.");
                break;
        }
    }

    private static string JoinName(string[] args, int start) => string.Join(' ', args.Skip(start));

    private static bool TryParseState(string value, out RelationState state)
    {
        switch (value.ToLowerInvariant())
        {
            case "hostile" or "1":
                state = RelationState.Hostile;
                return true;
            case "neutral" or "2":
                state = RelationState.Neutral;
                return true;
            case "friendly" or "3":
                state = RelationState.Friendly;
                return true;
            default:
                state = RelationState.Neutral;
                return false;
        }
    }
}
