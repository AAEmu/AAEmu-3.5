using System.Numerics;

using AAEmu.Game.Core.Managers.World;
using AAEmu.Game.Core.Packets.G2C;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.World.Transform;

namespace AAEmu.Game.Models.Game.Teleport;

/// <summary>
/// GM coordinate teleport. Updates the server-side transform, zone, region and visible objects before
/// asking the client to move, so quests, spheres, spawners and interactions see the new location.
/// </summary>
public static class GmTeleport
{
    private const float LocalMoveRange = 2500f;

    public static void ToPosition(Character character, Transform destination, float x, float y, float z, uint? destinationZoneId = null)
    {
        if (character == null || destination == null)
            return;

        character.ForceDismount();
        character.DisabledSetPosition = true;

        var worldTemplate = character.ParentWorld?.Template;
        var zoneId = destinationZoneId ?? WorldManager.Instance.GetZoneId(worldTemplate, x, y);
        if (zoneId == 0)
            zoneId = destination.ZoneId;

        var current = character.Transform;
        var point = new Vector3(x, y, z);
        if (current.Parent == null && current.InstanceId == destination.InstanceId &&
            Vector3.DistanceSquared(current.World.Position, point) <= LocalMoveRange * LocalMoveRange)
        {
            current.ZoneId = zoneId;
            current.Local.SetPosition(point);
            current.FinalizeTransform();
            WorldManager.Instance.AddVisibleObject(character);
            character.SendPacket(new SCTeleportUnitPacket(TeleportReason.Gm, 0, x, y, z, current.World.Rotation.Z));
            return;
        }

        character.Transform = new Transform(character, null, zoneId, destination.InstanceId, x, y, z, 0f);
        WorldManager.Instance.AddVisibleObject(character);
        character.SendPacket(new SCLoadInstancePacket(destination.WorldId, zoneId, x, y, z, 0f, 0f, 0f));
        character.SendPacket(new SCTeleportUnitPacket(TeleportReason.Portal, 0, x, y, z, 0f));
    }
}
