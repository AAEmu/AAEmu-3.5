using System.Drawing;

using AAEmu.Game.Core.Managers;
using AAEmu.Game.Core.Managers.World;
using AAEmu.Game.Models.Game.AI;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Utils.Scripts;
using AAEmu.Game.Utils.Scripts.SubCommands;

namespace AAEmu.Game.Scripts.SubCommands.Doodads;

/// <summary>
/// Settles an existing doodad onto the terrain with the same resolver used for NPC spawns.
/// Useful for doodads saved before player placements started snapping their Z.
/// </summary>
public class DoodadGroundSubCommand : SubCommandBase
{
    public DoodadGroundSubCommand()
    {
        Title = "[Doodad Ground]";
        Description = "Snap a doodad to the ground below its current X/Y";
        CallPrefix = $"{CommandManager.CommandPrefix}doodad ground";
        AddParameter(new NumericSubCommandParameter<uint>("ObjId", "Object Id", true));
    }

    public override void Execute(ICharacter character, string triggerArgument,
        IDictionary<string, ParameterValue> parameters, IMessageOutput messageOutput)
    {
        var player = (Character)character;
        if (player.ParentWorld == null)
            return;

        var doodadObjId = parameters["ObjId"];
        var doodad = player.ParentWorld.GetDoodad(doodadObjId);
        if (doodad is null)
        {
            SendColorMessage(messageOutput, Color.Red, $"Doodad with objId {doodadObjId} does not exist");
            return;
        }

        var position = doodad.Transform.Local.Position;
        var zoneKey = WorldManager.Instance.GetZoneId(player.ParentWorld.Template, position.X, position.Y);
        var groundedZ = NpcSpawnHeightRules.Refine(player.ParentWorld, zoneKey, position.X, position.Y, position.Z);

        SendMessage(messageOutput,
            $"Doodad {doodad.ObjId} template {doodad.TemplateId}: z {position.Z:0.##} -> {groundedZ:0.##}");

        doodad.Transform.Local.SetPosition(position.X, position.Y, groundedZ,
            doodad.Transform.Local.Rotation.X, doodad.Transform.Local.Rotation.Y,
            doodad.Transform.Local.Rotation.Z);
        doodad.Transform.ZoneId = zoneKey;

        if (doodad.IsPersistent)
            doodad.Save();

        doodad.Hide();
        doodad.Show();
    }
}
