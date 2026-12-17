using AAEmu.Commons.IO;
using AAEmu.Game.Core.Managers.UnitManagers;
using AAEmu.Game.Core.Managers.World;
using AAEmu.Game.GameData;
using AAEmu.Game.Models.Game.DoodadObj;
using AAEmu.Game.Models.Game.NPChar;
using AAEmu.Game.Models.Game.World;
using AAEmu.Game.Models.Game.World.Transform;
using Newtonsoft.Json;
using NLog;

namespace AAEmu.Game.Services.WorldEditor;

/// <summary>One spawn point in the editor's save file.</summary>
public sealed class EditorFileEntry
{
    public string Type { get; set; } // "npc" or "doodad"
    public uint UnitId { get; set; }
    public string Name { get; set; } // only to make the file readable

    /// <summary>Where the spawn files put it (how it's found again at startup). Not set for added spawn points.</summary>
    public double? OrigX { get; set; }
    public double? OrigY { get; set; }
    public double? OrigZ { get; set; }

    public double X { get; set; }
    public double Y { get; set; }
    public double Z { get; set; }
    public double Yaw { get; set; } // degrees
    public bool Removed { get; set; }
    public int RespawnSeconds { get; set; } // 0 = the game's own time
    public double Scale { get; set; } // 0 = normal size (NPCs: times the template's scale)
}

public sealed class EditorFile
{
    public int Version { get; set; } = 1;
    public DateTime SavedUtc { get; set; }
    public List<EditorFileEntry> Changed { get; set; } = [];
    public List<EditorFileEntry> Added { get; set; } = [];
}

public sealed record EditorSaveResult(bool Ok, string Message, int Changed, int Added, string Backup);

public sealed record EditorStatus(int Unsaved, int Saved, DateTime? LastSavedUtc, string File, string LoadError, int Unmatched);

/// <summary>
/// The world editor's save file, Data/Worlds/main_world/world_editor.json. It only holds the editor's own changes
/// (moved, removed, re-timed and added spawn points); the game's spawn files are never rewritten. Before each save
/// the previous file is copied to world_editor_backups. At startup the file is applied right after the spawn
/// files load, before anything spawns.
/// </summary>
public static class WorldEditorStore
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private static readonly Lock StoreLock = new();

    public const string FileName = "world_editor.json";
    private const string BackupFolder = "world_editor_backups";
    private const string ManagedBackupPrefix = "world_editor_auto_";
    private const int MaxManagedBackups = 10;

    /// <summary>Every spawn point the editor has touched, by its position object (shared by twins).</summary>
    private static readonly Dictionary<WorldSpawnPosition, Tracked> s_tracked = new(ReferenceEqualityComparer.Instance);

    /// <summary>Entries from the file that matched nothing at startup; kept so a save doesn't lose them.</summary>
    private static readonly List<EditorFileEntry> s_unmatched = [];

    private static string s_worldPath;
    private static string s_loadError;
    private static DateTime? s_lastSavedUtc;
    private static int s_savedCount;

    private sealed class Tracked
    {
        public string Type;
        public uint UnitId;
        public string Name;
        public bool Added;
        public double OrigX, OrigY, OrigZ, OrigYaw;
        public WorldSpawnPosition Position;
        public List<NpcSpawner> Npcs;
        public DoodadSpawner Doodad;

        public bool Removed => Npcs is { Count: > 0 } ? Npcs[0].EditorRemoved : Doodad?.EditorRemoved ?? false;
        public int Respawn => Npcs is { Count: > 0 } ? Npcs[0].EditorRespawnSeconds : Doodad?.EditorRespawnSeconds ?? 0;
        public float Scale => Npcs is { Count: > 0 } ? Npcs[0].EditorScale : Doodad?.EditorScale ?? 0;
    }

    private static string WorldPath => s_worldPath ??= Path.Combine(FileManager.AppPath, "Data", "Worlds", "main_world");
    private static string FilePath => Path.Combine(WorldPath, FileName);

    /// <summary>Remember where an existing spawn point was before its first edit (no-op if already known).</summary>
    public static void Track(string type, uint unitId, string name, WorldSpawnPosition position, List<NpcSpawner> npcs, DoodadSpawner doodad)
    {
        lock (StoreLock)
        {
            if (s_tracked.TryGetValue(position, out var known))
            {
                if (npcs != null)
                    known.Npcs = npcs.Union(known.Npcs ?? []).ToList();
                return;
            }

            s_tracked[position] = new Tracked
            {
                Type = type, UnitId = unitId, Name = name, Position = position, Npcs = npcs, Doodad = doodad,
                OrigX = position.X, OrigY = position.Y, OrigZ = position.Z, OrigYaw = position.Yaw
            };
        }
    }

    /// <summary>A spawn point the editor created.</summary>
    public static void TrackAdded(string type, uint unitId, string name, WorldSpawnPosition position, List<NpcSpawner> npcs, DoodadSpawner doodad)
    {
        lock (StoreLock)
        {
            s_tracked[position] = new Tracked
            {
                Type = type, UnitId = unitId, Name = name, Position = position, Npcs = npcs, Doodad = doodad, Added = true
            };
        }
    }

    public static bool IsAdded(WorldSpawnPosition position)
    {
        if (position == null)
            return false;
        lock (StoreLock)
            return s_tracked.TryGetValue(position, out var t) && t.Added;
    }

    public static EditorStatus Status()
    {
        lock (StoreLock)
        {
            return new EditorStatus(WorldEditorEdits.Changed.Count, s_savedCount, s_lastSavedUtc,
                Path.Combine("Data", "Worlds", "main_world", FileName), s_loadError, s_unmatched.Count);
        }
    }

    /// <summary>Startup: apply the saved file to the spawn points that were just loaded (main world only).</summary>
    public static void ApplySaved(SpawnManager spawnManager, WorldInstance world)
    {
        s_worldPath = Path.Combine(FileManager.AppPath, "Data", "Worlds", world.Template.Name);
        if (!File.Exists(FilePath))
            return;

        EditorFile file;
        try
        {
            file = JsonConvert.DeserializeObject<EditorFile>(File.ReadAllText(FilePath)) ?? new EditorFile();
        }
        catch (Exception e)
        {
            // Don't guess: leave the world as the spawn files have it and refuse to save over the file
            s_loadError = "Saved edits could not be read. Saving is disabled until the file is repaired or moved.";
            Logger.Error(e, $"World editor: {s_loadError}");
            return;
        }

        var changed = 0;
        var added = 0;
        lock (StoreLock)
        {
            s_unmatched.Clear();
            foreach (var entry in file.Changed ?? [])
            {
                if (ApplyChanged(spawnManager, world, entry))
                    changed++;
                else
                {
                    s_unmatched.Add(entry);
                    Logger.Warn($"World editor: saved change for {entry.Type} {entry.UnitId} ({entry.Name}) at {entry.OrigX:0.##}, {entry.OrigY:0.##} matches no spawn point any more (spawn files changed?). It is kept in the file.");
                }
            }

            foreach (var entry in file.Added ?? [])
            {
                if (ApplyAdded(spawnManager, world, entry))
                    added++;
                else
                {
                    s_unmatched.Add(entry);
                    Logger.Warn($"World editor: could not add saved {entry.Type} {entry.UnitId} ({entry.Name}) at {entry.X:0.##}, {entry.Y:0.##}. It is kept in the file.");
                }
            }

            s_savedCount = changed + added;
            s_lastSavedUtc = file.SavedUtc == default ? null : file.SavedUtc;
        }

        Logger.Info($"World editor: applied {FileName}: {changed} changed and {added} added spawn points" +
                    (s_unmatched.Count > 0 ? $", {s_unmatched.Count} could not be applied (see warnings)" : ""));
    }

    private static bool ApplyChanged(SpawnManager spawnManager, WorldInstance world, EditorFileEntry e)
    {
        if (e.OrigX == null || e.OrigY == null || e.OrigZ == null)
            return false;

        bool Near(WorldSpawnPosition p) =>
            Math.Abs(p.X - e.OrigX.Value) < 0.01 && Math.Abs(p.Y - e.OrigY.Value) < 0.01 && Math.Abs(p.Z - e.OrigZ.Value) < 0.05;

        if (e.Type == "npc")
        {
            var groups = spawnManager.GetAllSpawners().Values.SelectMany(l => l)
                .Where(s => s != null && s.UnitId == e.UnitId && s.Position != null && Near(s.Position))
                .GroupBy(s => s.Position, ReferenceEqualityComparer.Instance)
                .ToList();
            foreach (var group in groups)
            {
                var position = (WorldSpawnPosition)group.Key;
                var npcs = group.ToList();
                s_tracked[position] = new Tracked
                {
                    Type = "npc", UnitId = e.UnitId, Name = e.Name, Position = position, Npcs = npcs,
                    OrigX = position.X, OrigY = position.Y, OrigZ = position.Z, OrigYaw = position.Yaw
                };
                SetPose(world, position, e);
                foreach (var npc in npcs)
                {
                    npc.EditorRemoved = e.Removed;
                    npc.EditorRespawnSeconds = Math.Max(0, e.RespawnSeconds);
                    npc.EditorScale = CleanScale(e.Scale);
                }
            }
            return groups.Count > 0;
        }

        if (e.Type == "doodad")
        {
            var doodads = spawnManager.GetAllDoodadSpawners()
                .Where(s => s != null && s.UnitId == e.UnitId && s.Position != null && Near(s.Position))
                .ToList();
            foreach (var doodad in doodads)
            {
                var position = doodad.Position;
                s_tracked[position] = new Tracked
                {
                    Type = "doodad", UnitId = e.UnitId, Name = e.Name, Position = position, Doodad = doodad,
                    OrigX = position.X, OrigY = position.Y, OrigZ = position.Z, OrigYaw = position.Yaw
                };
                SetPose(world, position, e);
                doodad.EditorRemoved = e.Removed;
                doodad.EditorRespawnSeconds = Math.Max(0, e.RespawnSeconds);
                doodad.EditorScale = CleanScale(e.Scale);
            }
            return doodads.Count > 0;
        }

        return false;
    }

    private static bool ApplyAdded(SpawnManager spawnManager, WorldInstance world, EditorFileEntry e)
    {
        var position = new WorldSpawnPosition { WorldId = world.Id };
        SetPose(world, position, e);

        if (e.Type == "npc")
        {
            var npcs = AddNpcSpawnPoint(spawnManager, e.UnitId, position, out _);
            if (npcs == null)
                return false;
            foreach (var npc in npcs)
            {
                npc.EditorRespawnSeconds = Math.Max(0, e.RespawnSeconds);
                npc.EditorScale = CleanScale(e.Scale);
            }
            s_tracked[position] = new Tracked { Type = "npc", UnitId = e.UnitId, Name = e.Name, Position = position, Npcs = npcs, Added = true };
            return true;
        }

        if (e.Type == "doodad")
        {
            var doodad = AddDoodadSpawnPoint(spawnManager, e.UnitId, position, out _);
            if (doodad == null)
                return false;
            doodad.EditorRespawnSeconds = Math.Max(0, e.RespawnSeconds);
            doodad.EditorScale = CleanScale(e.Scale);
            s_tracked[position] = new Tracked { Type = "doodad", UnitId = e.UnitId, Name = e.Name, Position = position, Doodad = doodad, Added = true };
            return true;
        }

        return false;
    }

    /// <summary>Editor sizes are 0 (normal) or 0.1 .. 10; anything else from the file counts as normal.</summary>
    public static float CleanScale(double scale) =>
        double.IsFinite(scale) && scale >= 0.1 && scale <= 10 && Math.Abs(scale - 1) > 0.0001 ? (float)scale : 0f;

    private static void SetPose(WorldInstance world, WorldSpawnPosition p, EditorFileEntry e)
    {
        p.X = (float)e.X;
        p.Y = (float)e.Y;
        p.Z = (float)e.Z;
        p.Yaw = (float)(e.Yaw * Math.PI / 180.0);
        p.ZoneId = WorldManager.Instance.GetZoneId(world.Template, p.X, p.Y);
    }

    /// <summary>
    /// Registers a new NPC spawn point the same way the spawn files do (one spawner per game spawner id, all sharing
    /// the position). Returns null and a reason when that isn't possible.
    /// </summary>
    public static List<NpcSpawner> AddNpcSpawnPoint(SpawnManager spawnManager, uint unitId, WorldSpawnPosition position, out string reason)
    {
        reason = null;
        if (!NpcManager.Instance.Exist(unitId))
        {
            reason = "No NPC with that id";
            return null;
        }
        if (NpcGameData.Instance.GetSpawnerIds(unitId) is not { Count: > 0 })
        {
            // The server's fallback for these doesn't register anything, so don't pretend
            reason = "This NPC has no spawn data in the game files, so it can't be given a spawn point";
            return null;
        }

        spawnManager.AddNpcSpawner(new NpcSpawner { UnitId = unitId, Position = position });
        var npcs = spawnManager.GetAllSpawners().Values.SelectMany(l => l)
            .Where(s => ReferenceEquals(s?.Position, position))
            .ToList();
        if (npcs.Count == 0)
        {
            reason = "The server didn't accept the spawn point";
            return null;
        }
        return npcs;
    }

    public static DoodadSpawner AddDoodadSpawnPoint(SpawnManager spawnManager, uint unitId, WorldSpawnPosition position, out string reason)
    {
        reason = null;
        if (!DoodadManager.Instance.Exist(unitId))
        {
            reason = "No object with that id";
            return null;
        }

        var spawner = new DoodadSpawner { UnitId = unitId, Position = position, Scale = 0 };
        spawnManager.AddDoodadSpawner(spawner);
        return spawner;
    }

    /// <summary>Writes every editor change to the save file, after copying the previous file to the backups folder.</summary>
    public static EditorSaveResult Save()
    {
        lock (StoreLock)
        {
            if (s_loadError != null)
                return new EditorSaveResult(false, s_loadError, 0, 0, null);

            var file = new EditorFile { SavedUtc = DateTime.UtcNow };
            foreach (var t in s_tracked.Values)
            {
                var p = t.Position;
                var entry = new EditorFileEntry
                {
                    Type = t.Type, UnitId = t.UnitId, Name = t.Name,
                    // Exact values (no rounding), so a spawn point that only got removed or re-timed doesn't shift
                    X = p.X, Y = p.Y, Z = p.Z,
                    Yaw = p.Yaw * 180.0 / Math.PI,
                    Removed = t.Removed, RespawnSeconds = t.Respawn, Scale = t.Scale
                };

                if (t.Added)
                {
                    if (!entry.Removed) // added then removed: nothing to keep
                        file.Added.Add(entry);
                    continue;
                }

                var moved = Math.Abs(p.X - t.OrigX) > 0.001 || Math.Abs(p.Y - t.OrigY) > 0.001 || Math.Abs(p.Z - t.OrigZ) > 0.001
                            || Math.Abs(p.Yaw - t.OrigYaw) > 0.0001;
                if (!moved && !entry.Removed && entry.RespawnSeconds == 0 && entry.Scale == 0)
                    continue; // back where it started

                // Exact float values, so startup finds it again
                entry.OrigX = t.OrigX;
                entry.OrigY = t.OrigY;
                entry.OrigZ = t.OrigZ;
                file.Changed.Add(entry);
            }

            foreach (var e in s_unmatched)
            {
                if (e.OrigX != null)
                    file.Changed.Add(e);
                else
                    file.Added.Add(e);
            }

            string backup = null;
            try
            {
                Directory.CreateDirectory(WorldPath);
                if (File.Exists(FilePath))
                {
                    var backupDir = Path.Combine(WorldPath, BackupFolder);
                    Directory.CreateDirectory(backupDir);
                    MakeRoomForBackup(backupDir);
                    var stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss_fffffff", System.Globalization.CultureInfo.InvariantCulture);
                    backup = Path.Combine(backupDir, $"{ManagedBackupPrefix}{stamp}.json");
                    File.Copy(FilePath, backup);
                }

                // Write next to it first, then swap, so a crash mid-write can't leave half a file
                var temp = FilePath + ".tmp";
                File.WriteAllText(temp, JsonConvert.SerializeObject(file, Formatting.Indented,
                    new JsonSerializerSettings { NullValueHandling = NullValueHandling.Ignore }));
                File.Move(temp, FilePath, true);
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "World editor: saving failed");
                return new EditorSaveResult(false, "Saving failed. Check the server log.", 0, 0, null);
            }

            WorldEditorEdits.Changed.Clear();
            s_lastSavedUtc = file.SavedUtc;
            s_savedCount = file.Changed.Count + file.Added.Count;
            var backupName = backup == null ? null : Path.Combine(BackupFolder, Path.GetFileName(backup));
            Logger.Info($"World editor: saved {file.Changed.Count} changed and {file.Added.Count} added spawn points to {FileName}" +
                        (backupName != null ? $" (previous file backed up to {backupName})" : ""));
            return new EditorSaveResult(true, "Saved", file.Changed.Count, file.Added.Count, backupName);
        }
    }

    private static void MakeRoomForBackup(string directory)
    {
        var backups = Directory.GetFiles(directory, $"{ManagedBackupPrefix}*.json");
        Array.Sort(backups, StringComparer.Ordinal);
        for (var i = 0; i <= backups.Length - MaxManagedBackups; i++)
            File.Delete(backups[i]);
    }
}
