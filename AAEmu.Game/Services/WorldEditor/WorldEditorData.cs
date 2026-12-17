using System.Collections.Concurrent;
using AAEmu.Game.Core.Managers;
using AAEmu.Game.Core.Managers.UnitManagers;
using AAEmu.Game.Core.Managers.World;
using AAEmu.Game.GameData;
using AAEmu.Game.Models.Game.Faction;
using AAEmu.Game.Models.StaticValues;
using NLog;

namespace AAEmu.Game.Services.WorldEditor;

public sealed record EditorWorldInfo(string Name, int CellX, int CellY, int CellSize, int RegionSize, float OceanLevel);

/// <summary>One spawn point. Kind: enemy (hostile to both races), guard (hostile to one race), friendly, doodad.</summary>
public sealed record EditorSpawn(
    string Type, uint Id, uint UnitId, string Name, int Level, string Kind,
    double X, double Y, double Z, double Yaw, int RespawnSeconds, int Count, int Alive, bool Removed,
    int RespawnOverride, string RespawnDefault, bool Added, double Scale, uint Phase);

/// <summary>A template that can be placed. InWorld: how many spawn points use it already.</summary>
public sealed record EditorTemplate(string Type, uint Id, string Name, int Level, string Kind, int InWorld, bool Placeable);

public sealed record EditorPlayer(string Name, int Level, double X, double Y, double Z, double Yaw, bool IsGm);

public sealed record EditorSpawns(List<EditorSpawn> Npcs, List<EditorSpawn> Doodads, int NpcTotal, int DoodadTotal);

/// <summary>
/// Read-only world data for the 3D editor: terrain heights per cell, the zone grid, spawn points
/// (NPC and doodad spawners, which is what makes things respawn) and online players.
/// </summary>
public static class WorldEditorData
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private static readonly Lock TerrainLock = new();
    private const int MaxTerrainCells = 64;
    private static readonly Dictionary<(int X, int Y, int Step), byte[]> TerrainCache = [];
    private static readonly Queue<(int X, int Y, int Step)> TerrainCacheOrder = new();
    private static readonly ConcurrentDictionary<uint, string> NpcKindCache = new();
    private static readonly Lock SpawnLock = new();
    private static (DateTime At, List<EditorSpawn> Npcs, List<EditorSpawn> Doodads) s_spawnSnapshot;
    private static byte[] s_zoneGrid;
    private static Dictionary<uint, string> s_zoneNames;

    private static Models.Game.World.WorldTemplate MainTemplate => WorldManager.Instance.MainWorld?.Template;

    public static EditorWorldInfo GetInfo()
    {
        var t = MainTemplate;
        return t == null
            ? null
            : new EditorWorldInfo(t.Name, t.CellX, t.CellY, WorldManager.CELL_SIZE, WorldManager.REGION_SIZE, t.OceanLevel);
    }

    /// <summary>
    /// Heights of one 1024 m cell sampled every <paramref name="step"/> metres, as little-endian float32,
    /// row by row (y outer, x inner), (1024/step + 1)^2 values. NaN where the map has no data.
    /// </summary>
    public static byte[] GetTerrain(int cellX, int cellY, int step)
    {
        var t = MainTemplate;
        if (t == null || cellX < 0 || cellY < 0 || cellX >= t.CellX || cellY >= t.CellY)
            return null;
        if (step is not (4 or 8 or 16 or 32))
            step = 8;

        var key = (cellX, cellY, step);
        lock (TerrainLock)
        {
            if (TerrainCache.TryGetValue(key, out var cached))
                return cached;

            var n = WorldManager.CELL_SIZE / step + 1;
            var data = new float[n * n];
            var baseX = cellX * WorldManager.CELL_SIZE;
            var baseY = cellY * WorldManager.CELL_SIZE;
            for (var j = 0; j < n; j++)
            {
                for (var i = 0; i < n; i++)
                {
                    // Sample just inside the world edge so the last row/column still finds data
                    var x = Math.Min(baseX + i * step, t.CellX * WorldManager.CELL_SIZE - 1);
                    var y = Math.Min(baseY + j * step, t.CellY * WorldManager.CELL_SIZE - 1);
                    data[j * n + i] = t.TryGetHeight(x, y, out var h) ? h : float.NaN;
                }
            }

            var bytes = new byte[data.Length * sizeof(float)];
            Buffer.BlockCopy(data, 0, bytes, 0, bytes.Length);
            if (TerrainCache.Count == MaxTerrainCells)
                TerrainCache.Remove(TerrainCacheOrder.Dequeue());
            TerrainCache.Add(key, bytes);
            TerrainCacheOrder.Enqueue(key);
            return bytes;
        }
    }

    /// <summary>Zone key of every 64 m region as little-endian uint16, row by row (y outer, x inner).</summary>
    public static byte[] GetZoneGrid()
    {
        if (s_zoneGrid != null)
            return s_zoneGrid;
        var t = MainTemplate;
        var grid = t?.ZoneKeyByRegions;
        if (grid == null)
            return [];
        int w = grid.GetLength(0), h = grid.GetLength(1);
        var bytes = new byte[w * h * 2];
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
            {
                var key = (ushort)Math.Min(grid[x, y], ushort.MaxValue);
                var o = (y * w + x) * 2;
                bytes[o] = (byte)(key & 0xFF);
                bytes[o + 1] = (byte)(key >> 8);
            }
        s_zoneGrid = bytes;
        return bytes;
    }

    /// <summary>Display name of every zone key used in the zone grid.</summary>
    public static Dictionary<uint, string> GetZoneNames()
    {
        if (s_zoneNames != null)
            return s_zoneNames;
        var names = new Dictionary<uint, string>();
        var grid = MainTemplate?.ZoneKeyByRegions;
        if (grid != null)
        {
            foreach (var key in grid.Cast<uint>().Distinct())
            {
                var zone = ZoneManager.Instance.GetZoneByKey(key);
                if (zone == null)
                    continue;
                var display = LocalizationManager.Instance.Get("zone_groups", "display_text", zone.GroupId, zone.Name);
                if (string.IsNullOrWhiteSpace(display) || display.Contains("DO NOT TRANSLATE"))
                    display = zone.Name;
                names[key] = $"{display} ({zone.Name})";
            }
        }
        s_zoneNames = names;
        return names;
    }

    /// <summary>Spawn points within <paramref name="radius"/> metres (2D) of x,y. Snapshot refreshed every few seconds.</summary>
    public static EditorSpawns GetSpawns(double x, double y, double radius)
    {
        radius = Math.Clamp(radius, 10, 1500);
        var (npcs, doodads) = GetSnapshot();
        var r2 = radius * radius;
        bool Near(EditorSpawn s) => (s.X - x) * (s.X - x) + (s.Y - y) * (s.Y - y) <= r2;
        var nearNpcs = npcs.Where(Near).ToList();
        var nearDoodads = doodads.Where(Near).ToList();
        return new EditorSpawns(nearNpcs, nearDoodads, npcs.Count, doodads.Count);
    }

    private static (List<EditorSpawn> Npcs, List<EditorSpawn> Doodads) GetSnapshot()
    {
        lock (SpawnLock)
        {
            if (s_spawnSnapshot.Npcs != null && (DateTime.UtcNow - s_spawnSnapshot.At).TotalSeconds < 3)
                return (s_spawnSnapshot.Npcs, s_spawnSnapshot.Doodads);

            var world = WorldManager.Instance.MainWorld;
            var npcs = new List<EditorSpawn>();
            var doodads = new List<EditorSpawn>();
            if (world?.SpawnManager != null)
            {
                foreach (var spawner in world.SpawnManager.GetAllSpawners().Values.SelectMany(l => l))
                {
                    if (spawner?.Position != null)
                        npcs.Add(DescribeNpc(spawner));
                }

                foreach (var spawner in world.SpawnManager.GetAllDoodadSpawners())
                {
                    if (spawner?.Position != null)
                        doodads.Add(DescribeDoodad(spawner));
                }
            }

            s_spawnSnapshot = (DateTime.UtcNow, npcs, doodads);
            return (npcs, doodads);
        }
    }

    /// <summary>Forget the cached spawn list so the next request sees an edit straight away.</summary>
    public static void InvalidateSpawns()
    {
        lock (SpawnLock)
            s_spawnSnapshot = default;
    }

    public static EditorSpawn DescribeNpc(Models.Game.NPChar.NpcSpawner spawner)
    {
        var p = spawner.Position;
        var template = NpcManager.Instance.GetTemplate(spawner.UnitId);
        var name = NpcName(spawner.UnitId);
        var alive = 0;
        try
        {
            alive = spawner.SpawnedNpcs.Values.Sum(list => list.ToArray().Count(n => n is { IsDead: false }));
        }
        catch (InvalidOperationException)
        {
            // list changed while counting; the count is only informative
        }
        return new EditorSpawn("npc", spawner.Id, spawner.UnitId, name, template?.Level ?? 0, NpcKind(spawner.UnitId),
            Math.Round(p.X, 2), Math.Round(p.Y, 2), Math.Round(p.Z, 2), Math.Round(p.Yaw * 180 / Math.PI, 1),
            spawner.RespawnTime, (int)spawner.Count, alive, spawner.EditorRemoved,
            spawner.EditorRespawnSeconds,
            spawner.Template == null ? "" : $"{spawner.Template.SpawnDelayMin:0}-{spawner.Template.SpawnDelayMax:0} s",
            WorldEditorStore.IsAdded(p), spawner.EditorScale > 0 ? Math.Round(spawner.EditorScale, 2) : 1, 0);
    }

    public static EditorSpawn DescribeDoodad(Models.Game.DoodadObj.DoodadSpawner spawner)
    {
        var p = spawner.Position;
        var name = DoodadName(spawner.UnitId);
        return new EditorSpawn("doodad", spawner.Id, spawner.UnitId, name, 0, "doodad",
            Math.Round(p.X, 2), Math.Round(p.Y, 2), Math.Round(p.Z, 2), Math.Round(p.Yaw * 180 / Math.PI, 1),
            spawner.RespawnTime, (int)spawner.Count, spawner.Last is { ObjId: not 0 } ? 1 : 0, spawner.EditorRemoved,
            0, "set by the object's game data",
            WorldEditorStore.IsAdded(p), Math.Round(spawner.EditorScale > 0 ? spawner.EditorScale : spawner.Scale > 0 ? spawner.Scale : 1, 2),
            spawner.Last is { ObjId: not 0 } live ? live.FuncGroupId : 0);
    }

    public static string NpcName(uint id) =>
        LocalizationManager.Instance.Get("npcs", "name", id, NpcManager.Instance.GetTemplate(id)?.Name ?? $"NPC {id}");

    public static string DoodadName(uint id) =>
        LocalizationManager.Instance.Get("doodad_almighties", "name", id, $"Doodad {id}");

    private static List<(uint Id, string Name, int Level)> s_npcTemplates;
    private static List<(uint Id, string Name, int Level)> s_doodadTemplates;

    /// <summary>
    /// Template search for placing: name contains every word, or the exact id. Exact id first, then names that
    /// start with the search, then the ones most used in the world.
    /// </summary>
    public static List<EditorTemplate> SearchTemplates(string type, string query, int limit = 60)
    {
        var isNpc = type != "doodad";
        var list = isNpc
            ? s_npcTemplates ??= NpcManager.Instance.GetAllTemplates().Values
                .Select(t => (t.Id, NpcName(t.Id), (int)t.Level)).ToList()
            : s_doodadTemplates ??= DoodadManager.Instance.GetAllTemplateIds()
                .Select(id => (id, DoodadName(id), 0)).ToList();

        query = (query ?? "").Trim();
        if (query.Length == 0)
            return [];
        var words = query.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        uint.TryParse(query, out var exactId);

        var (npcs, doodads) = GetSnapshot();
        var used = (isNpc ? npcs : doodads).GroupBy(s => s.UnitId).ToDictionary(g => g.Key, g => g.Count());

        return list
            .Where(t => t.Id == exactId || words.All(w => t.Name.Contains(w, StringComparison.OrdinalIgnoreCase)))
            .Select(t => (t, used: used.GetValueOrDefault(t.Id)))
            .OrderByDescending(x => x.t.Id == exactId)
            .ThenByDescending(x => x.t.Name.StartsWith(query, StringComparison.OrdinalIgnoreCase))
            .ThenByDescending(x => x.used)
            .ThenBy(x => x.t.Name)
            .Take(Math.Clamp(limit, 1, 200))
            .Select(x => new EditorTemplate(isNpc ? "npc" : "doodad", x.t.Id, x.t.Name, x.t.Level,
                isNpc ? NpcKind(x.t.Id) : "doodad", x.used,
                !isNpc || NpcGameData.Instance.GetSpawnerIds(x.t.Id) is { Count: > 0 }))
            .ToList();
    }

    /// <summary>enemy = hostile to both Nuian and Harani, guard = hostile to one, otherwise friendly.</summary>
    private static string NpcKind(uint templateId) => NpcKindCache.GetOrAdd(templateId, id =>
    {
        try
        {
            var template = NpcManager.Instance.GetTemplate(id);
            var faction = template == null ? null : FactionManager.Instance.GetFaction(template.FactionId);
            var nuian = FactionManager.Instance.GetFaction(FactionsEnum.Nuian);
            var harani = FactionManager.Instance.GetFaction(FactionsEnum.Harani);
            if (faction == null || nuian == null || harani == null)
                return "friendly";
            var hostileToNuian = faction.GetRelationState(nuian) == RelationState.Hostile;
            var hostileToHarani = faction.GetRelationState(harani) == RelationState.Hostile;
            return hostileToNuian && hostileToHarani ? "enemy" : hostileToNuian || hostileToHarani ? "guard" : "friendly";
        }
        catch (Exception e)
        {
            Logger.Debug(e, $"World editor: could not work out the faction of NPC {id}");
            return "friendly";
        }
    });

    /// <summary>Everyone online in the main world, GMs included (the editor is only reachable from this PC).</summary>
    public static List<EditorPlayer> GetPlayers()
    {
        var list = new List<EditorPlayer>();
        foreach (var c in WorldManager.Instance.GetAllCharacters())
        {
            if (c is not { IsOnline: true } || c.Transform.InstanceId != WorldManager.DefaultInstanceId)
                continue;
            var p = c.Transform.World.Position;
            var yaw = c.Transform.World.Rotation.Z;
            list.Add(new EditorPlayer(c.Name, c.Level, Math.Round(p.X, 2), Math.Round(p.Y, 2), Math.Round(p.Z, 2),
                Math.Round(yaw * 180 / Math.PI, 1), CharacterManager.Instance.GetEffectiveAccessLevel(c) >= 100));
        }
        return list.OrderBy(p => p.Name).ToList();
    }
}
