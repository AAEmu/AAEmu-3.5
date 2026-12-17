using System.Collections.Concurrent;
using System.Numerics;
using AAEmu.Game.Core.Managers.World;
using AAEmu.Game.Core.Packets.G2C;
using AAEmu.Game.Models.Game.DoodadObj;
using AAEmu.Game.Models.Game.Models;
using AAEmu.Game.Models.Game.NPChar;
using AAEmu.Game.Models.Game.Units.Movements;
using AAEmu.Game.Models.Game.World.Transform;
using AAEmu.Game.Models.StaticValues;
using NLog;

namespace AAEmu.Game.Services.WorldEditor;

public sealed record EditorMoveRequest(string Type, uint Id, uint UnitId, double X, double Y, double Z, double Yaw);

public sealed record EditorIdRequest(string Type, uint Id, uint UnitId);

public sealed record EditorPlaceRequest(string Type, uint UnitId, double X, double Y, double Z, double Yaw);

public sealed record EditorRespawnRequest(string Type, uint Id, uint UnitId, int Seconds);

public sealed record EditorScaleRequest(string Type, uint Id, uint UnitId, double Scale);

public sealed record EditorEditResult(bool Ok, string Message, EditorSpawn Spawn);

/// <summary>
/// Live edits from the world editor. Changes happen in the running world straight away (players see them), but
/// only in memory until Save writes them to the editor's own file (WorldEditorStore); the spawn files are never
/// rewritten. Removing a spawn point only flags it (EditorRemoved), so it can be restored.
/// </summary>
public static class WorldEditorEdits
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    /// <summary>Spawn points changed since the last save ("npc:id" / "doodad:id").</summary>
    public static ConcurrentDictionary<string, DateTime> Changed { get; } = new();

    public static EditorEditResult Move(EditorMoveRequest r)
    {
        if (r == null)
            return Fail("Invalid position");
        var bad = CheckPosition(r.X, r.Y, r.Z, r.Yaw);
        if (bad != null)
            return Fail(bad);

        var yawRad = (float)(r.Yaw * Math.PI / 180);
        if (r.Type == "npc")
        {
            var spawners = FindNpcSpawners(r.Id, r.UnitId);
            if (spawners.Count == 0)
                return Fail("Spawn point not found (it may have been reloaded)");

            // Several spawn points can share one id (a group) or one position object (twins on the same spot): move
            // them together, keeping their layout. Each position object must change only once.
            TrackNpcs(r.UnitId, spawners);
            var anchor = spawners[0].Position;
            var delta = new Vector3((float)r.X - anchor.X, (float)r.Y - anchor.Y, (float)r.Z - anchor.Z);
            foreach (var p in spawners.Select(s => s.Position).Distinct(ReferenceEqualityComparer.Instance).Cast<WorldSpawnPosition>())
            {
                p.X += delta.X;
                p.Y += delta.Y;
                p.Z += delta.Z;
                p.Yaw = yawRad;
                p.ZoneId = WorldManager.Instance.GetZoneId(WorldManager.Instance.MainWorld.Template, p.X, p.Y);
            }
            foreach (var spawner in spawners)
                MoveLiveNpcs(spawner, delta, yawRad);

            foreach (var spawner in spawners)
                Changed[$"npc:{spawner.Id}"] = DateTime.UtcNow;
            var twins = spawners.Count > 1 ? $" (with {spawners.Count - 1} more on the same spot)" : "";
            Logger.Info($"World editor: moved NPC spawn #{r.Id}{twins} (template {r.UnitId}) to {r.X:0.##}, {r.Y:0.##}, {r.Z:0.##}, yaw {r.Yaw:0.#}");
            WorldEditorData.InvalidateSpawns();
            return new EditorEditResult(true, "Moved", WorldEditorData.DescribeNpc(spawners[0]));
        }

        if (r.Type == "doodad")
        {
            var spawner = FindDoodadSpawner(r.Id, r.UnitId);
            if (spawner == null)
                return Fail("Spawn point not found (it may have been reloaded)");

            TrackDoodad(spawner);
            var p = spawner.Position;
            p.X = (float)r.X;
            p.Y = (float)r.Y;
            p.Z = (float)r.Z;
            p.Yaw = yawRad;
            p.ZoneId = WorldManager.Instance.GetZoneId(WorldManager.Instance.MainWorld.Template, p.X, p.Y);

            var doodad = spawner.Last;
            if (doodad is { Transform: not null } && doodad.ObjId != 0 && !spawner.EditorRemoved)
            {
                var rot = doodad.Transform.Local.Rotation;
                doodad.Transform.Local.SetPosition(p.X, p.Y, p.Z, rot.X, rot.Y, yawRad);
                // Re-send it to everyone nearby so they see it in the new place
                doodad.Hide();
                doodad.Show();
            }

            Changed[$"doodad:{r.Id}"] = DateTime.UtcNow;
            Logger.Info($"World editor: moved doodad spawn #{r.Id} (template {r.UnitId}) to {r.X:0.##}, {r.Y:0.##}, {r.Z:0.##}, yaw {r.Yaw:0.#}");
            WorldEditorData.InvalidateSpawns();
            return new EditorEditResult(true, "Moved", WorldEditorData.DescribeDoodad(spawner));
        }

        return Fail("Unknown type");
    }

    /// <summary>Takes a spawn point out of the world (and stops it respawning) or puts it back.</summary>
    public static EditorEditResult SetRemoved(EditorIdRequest r, bool removed)
    {
        if (r == null)
            return Fail("Invalid request");

        if (r.Type == "npc")
        {
            var spawners = FindNpcSpawners(r.Id, r.UnitId);
            if (spawners.Count == 0)
                return Fail("Spawn point not found");
            TrackNpcs(r.UnitId, spawners);
            foreach (var spawner in spawners)
            {
                spawner.EditorRemoved = removed;
                if (removed)
                {
                    var npcs = LiveNpcs(spawner);
                    if (npcs.Count > 0)
                        spawner.DoDespawnsNow(npcs);
                }
                // When restored, the spawner's own update loop brings the NPC back once a player is near
            }
            foreach (var spawner in spawners)
                Changed[$"npc:{spawner.Id}"] = DateTime.UtcNow;
            var twins = spawners.Count > 1 ? $" (with {spawners.Count - 1} more on the same spot)" : "";
            Logger.Info($"World editor: {(removed ? "removed" : "restored")} NPC spawn #{r.Id}{twins} (template {r.UnitId})");
            WorldEditorData.InvalidateSpawns();
            return new EditorEditResult(true, removed ? "Removed" : "Restored", WorldEditorData.DescribeNpc(spawners[0]));
        }

        if (r.Type == "doodad")
        {
            var spawner = FindDoodadSpawner(r.Id, r.UnitId);
            if (spawner == null)
                return Fail("Spawn point not found");
            TrackDoodad(spawner);
            spawner.EditorRemoved = removed;
            if (removed)
            {
                if (spawner.Last is { ObjId: not 0 } live)
                    spawner.Despawn(live);
            }
            else if (spawner.Last == null || spawner.Last.ObjId == 0)
            {
                // Same call the server uses at startup: creates the doodad and puts it into the world
                spawner.Spawn(0);
            }
            Changed[$"doodad:{r.Id}"] = DateTime.UtcNow;
            Logger.Info($"World editor: {(removed ? "removed" : "restored")} doodad spawn #{r.Id} (template {r.UnitId})");
            WorldEditorData.InvalidateSpawns();
            return new EditorEditResult(true, removed ? "Removed" : "Restored", WorldEditorData.DescribeDoodad(spawner));
        }

        return Fail("Unknown type");
    }

    /// <summary>
    /// Creates a new spawn point. NPCs get registered the same way the spawn files do, so they spawn when a player
    /// is near and respawn like any other; objects appear straight away. Undo = remove.
    /// </summary>
    public static EditorEditResult Place(EditorPlaceRequest r)
    {
        if (r == null)
            return Fail("Invalid request");
        var bad = CheckPosition(r.X, r.Y, r.Z, r.Yaw);
        if (bad != null)
            return Fail(bad);
        var world = WorldManager.Instance.MainWorld;
        if (world?.SpawnManager == null)
            return Fail("The world isn't loaded");

        var position = new WorldSpawnPosition
        {
            X = (float)r.X, Y = (float)r.Y, Z = (float)r.Z, Yaw = (float)(r.Yaw * Math.PI / 180), WorldId = world.Id
        };
        position.ZoneId = WorldManager.Instance.GetZoneId(world.Template, position.X, position.Y);

        if (r.Type == "npc")
        {
            var name = WorldEditorData.NpcName(r.UnitId);
            var spawners = WorldEditorStore.AddNpcSpawnPoint(world.SpawnManager, r.UnitId, position, out var reason);
            if (spawners == null)
                return Fail(reason);
            WorldEditorStore.TrackAdded("npc", r.UnitId, name, position, spawners, null);
            foreach (var spawner in spawners)
                Changed[$"npc:{spawner.Id}"] = DateTime.UtcNow;
            Logger.Info($"World editor: placed new NPC spawn #{spawners[0].Id} {name} (template {r.UnitId}) at {r.X:0.##}, {r.Y:0.##}, {r.Z:0.##}, yaw {r.Yaw:0.#}");
            WorldEditorData.InvalidateSpawns();
            return new EditorEditResult(true, "Placed", WorldEditorData.DescribeNpc(spawners[0]));
        }

        if (r.Type == "doodad")
        {
            var name = WorldEditorData.DoodadName(r.UnitId);
            var spawner = WorldEditorStore.AddDoodadSpawnPoint(world.SpawnManager, r.UnitId, position, out var reason);
            if (spawner == null)
                return Fail(reason);
            WorldEditorStore.TrackAdded("doodad", r.UnitId, name, position, null, spawner);
            spawner.Spawn(0); // same call the server uses at startup
            Changed[$"doodad:{spawner.Id}"] = DateTime.UtcNow;
            Logger.Info($"World editor: placed new doodad spawn #{spawner.Id} {name} (template {r.UnitId}) at {r.X:0.##}, {r.Y:0.##}, {r.Z:0.##}, yaw {r.Yaw:0.#}");
            WorldEditorData.InvalidateSpawns();
            return new EditorEditResult(true, "Placed", WorldEditorData.DescribeDoodad(spawner));
        }

        return Fail("Unknown type");
    }

    /// <summary>Sets how long the spawn point waits before respawning (0 = the game's own time).</summary>
    public static EditorEditResult SetRespawn(EditorRespawnRequest r)
    {
        if (r == null || r.Seconds < 0 || r.Seconds > 7 * 24 * 3600)
            return Fail("Respawn time must be between 0 and 604800 seconds (a week)");

        if (r.Type == "npc")
        {
            var spawners = FindNpcSpawners(r.Id, r.UnitId);
            if (spawners.Count == 0)
                return Fail("Spawn point not found");
            TrackNpcs(r.UnitId, spawners);
            foreach (var spawner in spawners)
            {
                spawner.EditorRespawnSeconds = r.Seconds;
                // NPCs alive now got their time when they spawned; this makes their next death use the new one
                if (r.Seconds > 0)
                    spawner.RespawnTime = r.Seconds;
                Changed[$"npc:{spawner.Id}"] = DateTime.UtcNow;
            }
            Logger.Info($"World editor: NPC spawn #{r.Id} (template {r.UnitId}) respawn time set to {(r.Seconds > 0 ? $"{r.Seconds} s" : "the game default")}");
            WorldEditorData.InvalidateSpawns();
            return new EditorEditResult(true, "Respawn time set", WorldEditorData.DescribeNpc(spawners[0]));
        }

        if (r.Type == "doodad")
        {
            // Objects come back on their own timer from the game data (DoodadFuncFinalTask), not the spawn point's
            return Fail("Objects respawn on their own timer from the game data, so it can't be set here");
        }

        return Fail("Unknown type");
    }

    /// <summary>Sets the size of a spawn point (1 = normal; NPCs: times the template's own size). Live and saved with Save.</summary>
    public static EditorEditResult SetScale(EditorScaleRequest r)
    {
        if (r == null || !double.IsFinite(r.Scale) || r.Scale < 0.1 || r.Scale > 10)
            return Fail("Size must be between 0.1 and 10 (1 = normal)");
        var scale = WorldEditorStore.CleanScale(r.Scale); // 1 -> 0 (normal)

        if (r.Type == "npc")
        {
            var spawners = FindNpcSpawners(r.Id, r.UnitId);
            if (spawners.Count == 0)
                return Fail("Spawn point not found");
            TrackNpcs(r.UnitId, spawners);
            foreach (var spawner in spawners)
            {
                spawner.EditorScale = scale;
                Changed[$"npc:{spawner.Id}"] = DateTime.UtcNow;
                // Npc.Scale reads the spawner's size; re-send so players nearby see it
                foreach (var npc in LiveNpcs(spawner))
                {
                    npc.Hide();
                    npc.Show();
                }
            }
            Logger.Info($"World editor: NPC spawn #{r.Id} (template {r.UnitId}) size set to {r.Scale:0.##}");
            WorldEditorData.InvalidateSpawns();
            return new EditorEditResult(true, "Size set", WorldEditorData.DescribeNpc(spawners[0]));
        }

        if (r.Type == "doodad")
        {
            var spawner = FindDoodadSpawner(r.Id, r.UnitId);
            if (spawner == null)
                return Fail("Spawn point not found");
            TrackDoodad(spawner);
            spawner.EditorScale = scale;
            if (spawner.Last is { ObjId: not 0 } doodad && !spawner.EditorRemoved)
            {
                doodad.SetScale(scale > 0 ? scale : spawner.Scale > 0 ? spawner.Scale : 1f);
                doodad.Hide();
                doodad.Show();
            }
            Changed[$"doodad:{r.Id}"] = DateTime.UtcNow;
            Logger.Info($"World editor: doodad spawn #{r.Id} (template {r.UnitId}) size set to {r.Scale:0.##}");
            WorldEditorData.InvalidateSpawns();
            return new EditorEditResult(true, "Size set", WorldEditorData.DescribeDoodad(spawner));
        }

        return Fail("Unknown type");
    }

    private static string CheckPosition(double x, double y, double z, double yaw)
    {
        if (!double.IsFinite(x) || !double.IsFinite(y) || !double.IsFinite(z) || !double.IsFinite(yaw))
            return "Invalid position";
        var info = WorldEditorData.GetInfo();
        if (info == null)
            return "The world isn't loaded";
        if (x < 0 || y < 0 || x >= info.CellX * info.CellSize || y >= info.CellY * info.CellSize || z < -500 || z > 5000)
            return "That position is outside the world";
        return null;
    }

    /// <summary>Lets the save file know where these spawn points were before the editor first touched them.</summary>
    private static void TrackNpcs(uint unitId, List<NpcSpawner> spawners)
    {
        var name = WorldEditorData.NpcName(unitId);
        foreach (var group in spawners.GroupBy(s => s.Position, ReferenceEqualityComparer.Instance))
            WorldEditorStore.Track("npc", unitId, name, (WorldSpawnPosition)group.Key, group.ToList(), null);
    }

    private static void TrackDoodad(DoodadSpawner spawner) =>
        WorldEditorStore.Track("doodad", spawner.UnitId, WorldEditorData.DoodadName(spawner.UnitId), spawner.Position, null, spawner);

    /// <summary>Terrain height at x,y (or null where the map has no data).</summary>
    public static float? Ground(double x, double y)
    {
        var t = WorldManager.Instance.MainWorld?.Template;
        if (t == null)
            return null;
        return t.TryGetHeight((float)x, (float)y, out var h) ? h : null;
    }

    private static void MoveLiveNpcs(NpcSpawner spawner, Vector3 delta, float yaw)
    {
        foreach (var npc in LiveNpcs(spawner))
        {
            try
            {
                var local = npc.Transform.Local;
                var pos = local.Position + delta;
                var rot = local.Rotation;
                local.SetPosition(pos.X, pos.Y, pos.Z, rot.X, rot.Y, yaw);
                if (npc.Ai != null)
                {
                    // Otherwise the AI walks it back to where it used to stand
                    npc.Ai.HomePosition = pos;
                    npc.Ai.IdlePosition = pos;
                }

                var move = (UnitMoveType)MoveType.GetType(MoveTypeEnum.Unit);
                move.X = pos.X;
                move.Y = pos.Y;
                move.Z = pos.Z;
                var r = local.ToRollPitchYawSBytes();
                move.RotationX = r.Item1;
                move.RotationY = r.Item2;
                move.RotationZ = r.Item3;
                move.Flags = MoveTypeFlags.Moving;
                move.DeltaMovement = new sbyte[3];
                move.Stance = GameStanceType.Relaxed;
                move.Alertness = MoveTypeAlertness.Idle;
                move.Time += 50;
                npc.BroadcastPacket(new SCOneUnitMovementPacket(npc.ObjId, move), false);
            }
            catch (Exception e)
            {
                Logger.Warn(e, $"World editor: could not move live NPC {npc?.ObjId}");
            }
        }
    }

    private static List<Npc> LiveNpcs(NpcSpawner spawner)
    {
        try
        {
            return spawner.SpawnedNpcs.Values.SelectMany(list => list.ToArray()).Where(n => n is { IsDead: false }).ToList();
        }
        catch (InvalidOperationException)
        {
            return [];
        }
    }

    /// <summary>
    /// The spawn point(s) with this id, plus any "twins": other spawn points of the same NPC that share the very same
    /// position object (the server has many of these, e.g. Bloodhand Charger #11262/#11263). Twins act as one.
    /// </summary>
    private static List<NpcSpawner> FindNpcSpawners(uint id, uint unitId)
    {
        var world = WorldManager.Instance.MainWorld;
        if (world?.SpawnManager == null)
            return [];
        var all = world.SpawnManager.GetAllSpawners().Values.SelectMany(l => l)
            .Where(s => s != null && s.UnitId == unitId && s.Position != null)
            .ToList();
        var main = all.Where(s => s.Id == id).ToList();
        if (main.Count == 0)
            return main;
        var positions = new HashSet<object>(main.Select(s => s.Position), ReferenceEqualityComparer.Instance);
        return main.Concat(all.Where(s => s.Id != id && positions.Contains(s.Position))).ToList();
    }

    private static DoodadSpawner FindDoodadSpawner(uint id, uint unitId)
    {
        var world = WorldManager.Instance.MainWorld;
        return world?.SpawnManager?.GetAllDoodadSpawners()
            .FirstOrDefault(s => s != null && s.Id == id && s.UnitId == unitId && s.Position != null);
    }

    private static EditorEditResult Fail(string message) => new(false, message, null);
}
