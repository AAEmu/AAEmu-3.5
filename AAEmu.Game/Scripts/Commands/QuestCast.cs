using AAEmu.Game.Core.Managers;
using AAEmu.Game.Models.Game;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.Skills;
using AAEmu.Game.Utils.Scripts;
using NLog;

namespace AAEmu.Game.Scripts.Commands;

/// <summary>
/// GM helper used by the headless quest test stand to cast an auto-learned/common quest skill
/// without going through the normal SkillAuthority learned-skill check.
/// Usage: /questcast <skillId> [targetObjId] [unit|doodad|self].
/// </summary>
public class QuestCast : ICommand
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    public string[] CommandNames { get; set; } = ["questcast", "qcast"];

    public void OnLoad()
    {
        CommandManager.Instance.Register(CommandNames, this);
    }

    public string GetCommandLineHelp()
    {
        return "<skillId> [targetObjId] [unit|doodad|self]";
    }

    public string GetCommandHelpText()
    {
        return "Test helper: directly casts a skill for the character at the given target (bypasses learned-skill validation).";
    }

    public void Execute(Character character, string[] args, IMessageOutput messageOutput)
    {
        if (args.Length == 0 || !uint.TryParse(args[0], out var skillId))
        {
            CommandManager.SendErrorText(this, messageOutput, "Usage: /questcast <skillId> [targetObjId] [unit|doodad|self]");
            return;
        }

        var template = SkillManager.Instance.GetSkillTemplate(skillId);
        if (template == null)
        {
            CommandManager.SendErrorText(this, messageOutput, $"Skill {skillId} not found");
            return;
        }

        uint targetObjId = character.ObjId;
        if (args.Length > 1 && uint.TryParse(args[1], out var parsedTarget) && parsedTarget > 0)
            targetObjId = parsedTarget;

        var targetKind = args.Length > 2 ? args[2].ToLowerInvariant() : "self";
        if (targetKind == "doodad")
        {
            var doodad = character.ParentWorld?.GetDoodad(targetObjId);
            if (doodad == null)
            {
                CommandManager.SendErrorText(this, messageOutput, $"Doodad {targetObjId} not found");
                return;
            }
            // World-interaction skills whose template target type is Self cannot select a
            // doodad through the normal area-target resolution when other doodads share the
            // position. Invoke the doodad interaction path directly for GM testing.
            doodad.Use(character, skillId);
            QuestManager.Instance.DoDoodadInteractionEvents(character, character, doodad.TemplateId);
            Logger.Debug($"QuestCast GM: character={character.Name} skill={skillId} doodad={targetObjId} used directly");
            CommandManager.SendNormalText(this, messageOutput, $"[questcast] skill {skillId} doodad {targetObjId} result=Success error=0");
            return;
        }

        SkillCastTarget castTarget;
        if (targetKind == "doodad")
        {
            castTarget = new SkillCastDoodadTarget { ObjId = targetObjId };
        }
        else
        {
            if (targetKind == "self")
                targetObjId = character.ObjId;
            castTarget = new SkillCastUnitTarget { ObjId = targetObjId };
        }

        var skill = new Skill(template, character);
        var caster = new SkillCasterUnit(character.ObjId);
        var result = skill.Use(character, caster, castTarget, new SkillObject(), false, out var errorValue);
        Logger.Debug($"QuestCast GM: character={character.Name} skill={skillId} target={targetObjId} kind={targetKind} result={result} error={errorValue}");
        CommandManager.SendNormalText(this, messageOutput, $"[questcast] skill {skillId} target {targetObjId} {targetKind} result={result} error={errorValue}");
    }
}
