using AAEmu.Game.Core.Managers;
using AAEmu.Game.Models.Game;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.Skills;
using AAEmu.Game.Models.Game.Units;
using AAEmu.Game.Utils.Scripts;
using NLog;

namespace AAEmu.Game.Scripts.Commands;

/// <summary>
/// GM helper used by the headless quest test stand to strip spawn-invincibility buffs from an NPC
/// before triggering engage_combat_give_quest_id: /questclearbuffs [objId].
/// </summary>
public class QuestClearBuffs : ICommand
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    public string[] CommandNames { get; set; } = ["questclearbuffs", "qclearbuffs"];

    public void OnLoad()
    {
        CommandManager.Instance.Register(CommandNames, this);
    }

    public string GetCommandLineHelp()
    {
        return "[objId]";
    }

    public string GetCommandHelpText()
    {
        return "Test helper: removes all buffs from the given object id or the currently selected target.";
    }

    public void Execute(Character character, string[] args, IMessageOutput messageOutput)
    {
        Unit target = null;
        if (args.Length > 0 && uint.TryParse(args[0], out var objId))
            target = character.ParentWorld.GetBaseUnit(objId) as Unit;
        target ??= character.CurrentTarget as Unit;
        if (target == null)
        {
            CommandManager.SendErrorText(this, messageOutput, "No target found");
            return;
        }

        var goodBefore = new List<Buff>();
        var badBefore = new List<Buff>();
        var hiddenBefore = new List<Buff>();
        target.Buffs.GetAllBuffs(goodBefore, badBefore, hiddenBefore, true);
        target.Buffs.RemoveAllEffects();
        var goodAfter = new List<Buff>();
        var badAfter = new List<Buff>();
        var hiddenAfter = new List<Buff>();
        target.Buffs.GetAllBuffs(goodAfter, badAfter, hiddenAfter, true);
        Logger.Debug($"QuestClearBuffs GM: character={character.Name} target={target.ObjId} template={target.TemplateId} before={string.Join(',', goodBefore.Concat(badBefore).Concat(hiddenBefore).Select(b => b.Template.Id))} after={string.Join(',', goodAfter.Concat(badAfter).Concat(hiddenAfter).Select(b => b.Template.Id))}");
        CommandManager.SendNormalText(this, messageOutput, $"[questclearbuffs] cleared buffs on {target.ObjId}");
    }
}
