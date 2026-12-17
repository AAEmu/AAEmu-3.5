using System.Collections.Concurrent;
using System.Diagnostics;
using System.Numerics;
using System.Xml;

using AAEmu.Commons.Exceptions;
using AAEmu.Commons.IO;
using AAEmu.Commons.Utils;
using AAEmu.Game.Core.Managers.Bots.Navigation;
using AAEmu.Game.Core.Managers.Id;
using AAEmu.Game.Core.Managers;
using AAEmu.Game.Core.Managers.World.Debug;
using AAEmu.Game.Core.Network.Game;
using AAEmu.Game.Core.Packets.G2C;
using AAEmu.Game.IO;
using AAEmu.Game.Models;
using AAEmu.Game.Models.Game.AI;
using AAEmu.Game.Models.Game.AI.v2.Behaviors.Common;
using AAEmu.Game.Models.Game.AI.v2.Framework;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.DoodadObj;
using AAEmu.Game.Models.Game.Indun;
using AAEmu.Game.Models.Game.NPChar;
using AAEmu.Game.Models.Game.Units;
using AAEmu.Game.Models.Game.World;
using AAEmu.Game.Models.Game.World.Transform;
using AAEmu.Game.Services;
using AAEmu.Game.Utils.DB;

using NLog;

namespace AAEmu.Game.Core.Managers.World;

// ReSharper disable once ClassNeverInstantiated.Global
public class WorldManager(
    ITickManager tickManager,
    IWorldIdManager worldIdManager,
    Lazy<IZoneManager> zoneManager,
    Lazy<IIndunManager> indunManager,
    Lazy<IFamilyManager> familyManager,
    Physics.Static.NpcGroundResolver groundResolver = null,
    Physics.Static.StaticGeometryManager staticGeometry = null) : Singleton<WorldManager>, IWorldManager
{
    /// <summary>
    /// Слой высоты НПС (пол кисти → подземный зал → рельеф → навмеш). Внедряется сервисом, чтобы был один
    /// общий менеджер статической геометрии на процесс.
    /// </summary>
    public Physics.Static.NpcGroundResolver NpcGroundResolver { get; set; } =
        groundResolver ?? new Physics.Static.NpcGroundResolver(new Physics.Static.StaticGeometryManager());

    /// <summary>
    /// Менеджер статической геометрии (индексы кистей по зонам). Его зоны становятся телами физики, а его полы —
    /// опорой НПЦ. Null, когда слой не зарегистрирован.
    /// </summary>
    public Physics.Static.StaticGeometryManager StaticGeometry { get; } = staticGeometry;
    public Physics.Static.NpcSpawnGrounding NpcSpawnGrounding { get; } = staticGeometry == null ? null :
        new Physics.Static.NpcSpawnGrounding(staticGeometry, groundResolver ?? new Physics.Static.NpcGroundResolver(staticGeometry));
    /// <summary>
    /// Default World and Instance ID that will be assigned to all Transforms as a Default value
    /// This is the TemplateId of "main_world"
    /// </summary> 
    public static uint DefaultWorldTemplateId { get; private set; } // This will get reset to its proper value when loading world data (which is usually 0)

    /// <summary>
    /// InstanceId of "main_world"
    /// </summary>
    public static uint DefaultInstanceId { get; set; } = 0;
    private static Logger Logger { get; } = LogManager.GetCurrentClassLogger();

    /// <summary>
    /// Flags if WorldManager has finished loading
    /// </summary>
    private bool _loaded;

    /// <summary>
    /// List of Templates by world names 
    /// </summary>
    public Dictionary<string, WorldTemplate> WorldTemplates { get; set; } = [];

    private Dictionary<uint, WorldTemplate> WorldTemplatesById { get; set; } = [];
    private List<string> WorldNames { get; set; } = [];

    /// <summary>
    /// List of world spawn locations
    /// </summary>
    private List<WorldSpawnLocation> WorldSpawnLookups { get; set; } = [];

    /// <summary>
    /// List of loaded world instances (instanceId, WorldInstance)
    /// </summary>
    private ConcurrentDictionary<uint, WorldInstance> _worlds = new();

    /// <summary>
    /// WorldTemplateId by ZoneId list (zoneId, worldTemplateId)
    /// </summary>
    private Dictionary<uint, uint> _worldIdByZoneKey = [];

    /// <summary>
    /// ZoneId list by WorldTemplateId
    /// </summary>
    private Dictionary<uint, List<uint>> _zoneKeysByWorldId = [];

    /// <summary>
    /// WorldInteractionGroup by Id
    /// </summary>
    private Dictionary<uint, WorldInteractionGroup> _worldInteractionGroups = [];

    /// <summary>
    /// List of all Characters in the server
    /// </summary>
    private readonly ConcurrentDictionary<uint, Character> _characters = [];

    /// <summary>
    /// List of all AreaShapes
    /// </summary>
    private readonly ConcurrentDictionary<uint, AreaShape> _areaShapes = [];

    /// <summary>
    /// List of all IndunZones in this instance (only used for dungeons)
    /// </summary>
    private readonly ConcurrentDictionary<uint, IndunZone> _indunZones = [];

    /// <summary>
    /// Reference to main_world instance
    /// </summary>
    public WorldInstance MainWorld { get; set; }

    /// <summary>
    /// Flag to keep track is the global snowing effect is enabled
    /// </summary>
    public bool IsSnowing { get; set; }

    // ReSharper disable InconsistentNaming
    /// <summary>
    /// Cell size in meters
    /// </summary>
    public const int CELL_SIZE = 1024;

    /// <summary>
    /// Sector size in meters
    /// </summary>
    public const int REGION_SIZE = 64;

    /// <summary>
    /// Number of sectors in a cell
    /// </summary>
    public const int SECTORS_PER_CELL = CELL_SIZE / REGION_SIZE;

    /// <summary>
    /// Used heightmap resolution for a sector/region
    /// </summary>
    public const int SECTOR_HMAP_RESOLUTION = REGION_SIZE / 2;

    /// <summary>
    /// Used heightmap resolution for a cell
    /// </summary>
    public const int CELL_HMAP_RESOLUTION = CELL_SIZE / 2;

    /// <summary>
    /// Default visibility radius measured in regions.
    /// </summary>
    internal const int DefaultRegionNeighborhoodSize = 2;
    // ReSharper enable InconsistentNaming

    /// <summary>
    /// Time in seconds before you are considered not in combat when doing no combat related actions
    /// </summary>
    public const float DefaultCombatTimeout = 15f;

    /// <summary>
    /// Called every second and forwards the tick to all live player related objects
    /// </summary>
    /// <param name="delta"></param>
    private void ActiveRegionTick(TimeSpan delta)
    {
        var sw = new Stopwatch();
        sw.Start();

        // Players
        foreach (var character in GetAllCharacters())
            character.OnActiveRegionTick(delta);

        foreach (var world in _worlds.Values)
        {
            // Pets
            foreach (var mate in world.GetAllMates())
                mate.OnActiveRegionTick(delta);

            // Vehicles
            foreach (var slave in world.GetAllSlaves())
                slave.OnActiveRegionTick(delta);

            var npcSpawners = world.SpawnManager.GetAllSpawners();

            // Spawner filtering
            if (sw.ElapsedMilliseconds > 50)
            {
                Logger.Debug($"Processed in world {world.Template.Name} {npcSpawners.Count} spawners...");
            }

            var activeSpawners = npcSpawners.Values.SelectMany(x => x)
                .Where(spawner => spawner.Template != null && IsSpawnerActive(spawner))
                .ToList();

            // Consistent processing of spawners
            if (sw.ElapsedMilliseconds > 50)
            {
                Logger.Debug($"Processed {activeSpawners.Count} active spawners...");
            }

            foreach (var npcSpawner in activeSpawners)
            {
                npcSpawner.Update();
            }
        }

        sw.Stop();
        if (sw.ElapsedMilliseconds > 100)
        {
            Logger.Warn($"ActiveRegionTick took {sw.ElapsedMilliseconds} ms");
        }
    }

    private bool IsSpawnerActive(NpcSpawner spawner)
    {
        return spawner.IsPlayerInSpawnRadius();
    }

    /// <summary>
    /// Gets a world interaction group
    /// </summary>
    /// <param name="worldInteractionType"></param>
    /// <returns></returns>
    public WorldInteractionGroup? GetWorldInteractionGroup(uint worldInteractionType)
    {
        return _worldInteractionGroups.TryGetValue(worldInteractionType, out var group) ? group : null;
    }

    /// <summary>
    /// Gets WorldTemplate by name 
    /// </summary>
    /// <param name="worldName"></param>
    /// <returns></returns>
    public WorldTemplate GetWorldTemplateByName(string worldName)
    {
        return WorldTemplates.GetValueOrDefault(worldName);
    }

    /// <summary>
    /// Gets world name by WorldTemplateId
    /// </summary>
    /// <param name="worldTemplateId"></param>
    /// <returns></returns>
    private string GetWorldName(uint worldTemplateId)
    {
        return WorldNames[(int)worldTemplateId];
    }

    /// <summary>
    /// Find a world template that has specified zone group in it
    /// </summary>
    /// <param name="zoneGroupId"></param>
    /// <returns></returns>
    public WorldTemplate GetWorldTemplateForZoneGroup(uint zoneGroupId)
    {
        foreach (var (_, worldTemplate) in WorldTemplates)
        {
            foreach (var zoneKey in worldTemplate.ZoneKeys)
            {
                var zone = zoneManager.Value.GetZoneByKey(zoneKey);
                if (zone.GroupId == zoneGroupId)
                    return worldTemplate;
            }
        }

        return null;
    }

    /// <summary>
    /// Loads all world templates from the game client
    /// </summary>
    /// <exception cref="OperationCanceledException"></exception>
    public void Load()
    {
        if (_loaded)
            return;

        _worlds = new();
        _worldIdByZoneKey = [];
        _worldInteractionGroups = [];
        _zoneKeysByWorldId = [];

        Logger.Info("Loading world data...");

        #region LoadClientData
        var worldXmlPaths = ClientFileManager.GetFilesInDirectory(Path.Combine("game", "worlds"), "world.xml", true);

        if (worldXmlPaths.Count <= 0)
        {
            throw new OperationCanceledException("No client worlds data has been found, please check the readme.txt file inside the ClientData folder for more info.");
        }

        WorldTemplates.Clear();
        WorldNames.Clear();
        WorldNames.Add("main_world");

        // Grab world_spawns.json info
        var spawnPositionFile = Path.Combine(FileManager.AppPath, "Data", "Worlds", "world_spawns.json");
        var contents = File.Exists(spawnPositionFile) ? File.ReadAllText(spawnPositionFile) : "";
        WorldSpawnLookups.Clear();
        if (string.IsNullOrWhiteSpace(contents))
            Logger.Error($"File {spawnPositionFile} doesn't exists or is empty.");
        else
            if (!JsonHelper.TryDeserializeObject(contents, out List<WorldSpawnLocation> worldSpawnLookupFromJson, out _))
            Logger.Error($"Error in {spawnPositionFile}.");
        else
            WorldSpawnLookups = worldSpawnLookupFromJson;

        // Add all instance names to the worldNames list to generate world template Ids
        foreach (var worldXmlPath in worldXmlPaths)
        {
            var worldName = Path.GetFileName(Path.GetDirectoryName(worldXmlPath)); // the base name of the current directory
            if (!WorldNames.Contains(worldName))
                WorldNames.Add(worldName);
        }

        // Load data for every instance name
        for (uint worldTemplateId = 0; worldTemplateId < WorldNames.Count; worldTemplateId++)
        {
            var worldName = GetWorldName(worldTemplateId);
            _ = CreateWorldTemplate(worldName);
        }
        #endregion

        #region LoadServerDB
        using (var connection2 = SQLite.CreateConnection("Data", "compact.server.table.sqlite3"))
        using (var connection = SQLite.CreateConnection())
        {
            using (var command = connection2.CreateCommand())
            {
                command.CommandText = "SELECT * FROM wi_group_wis";
                command.Prepare();
                using (var reader = new SQLiteWrapperReader(command.ExecuteReader()))
                {
                    while (reader.Read())
                    {
                        var id = reader.GetUInt32("wi_id");
                        var group = (WorldInteractionGroup)reader.GetUInt32("wi_group_id");
                        _worldInteractionGroups.Add(id, group);
                    }
                }
            }

            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT * FROM aoe_shapes";
                command.Prepare();
                using (var reader = new SQLiteWrapperReader(command.ExecuteReader()))
                {
                    while (reader.Read())
                    {
                        var shape = new AreaShape
                        {
                            Id = reader.GetUInt32("id"),
                            Type = (AreaShapeType)reader.GetUInt32("kind_id"),
                            Value1 = reader.GetFloat("value1"),
                            Value2 = reader.GetFloat("value2"),
                            Value3 = reader.GetFloat("value3"),
                            AdjustAngle = reader.GetBoolean("adjust_angle", true),
                            AreaTargetKindId = reader.GetUInt32("area_target_kind_id"),
                            CalcDistance = reader.GetBoolean("calc_distance", true)
                        };
                        _areaShapes.TryAdd(shape.Id, shape);
                    }
                }
            }
        }
        #endregion

        _loaded = true;

        LoadHeightmaps();
    }

    public void Initialize()
    {
        tickManager.OnTick.Subscribe(ActiveRegionTick, TimeSpan.FromSeconds(1));
        tickManager.OnTick.Subscribe(AutoWaterProbeTick, TimeSpan.FromSeconds(10));
        if (NpcSpawnGrounding != null) tickManager.OnTick.Subscribe(ProcessNpcSpawnGrounding, TimeSpan.FromMilliseconds(100));
        if (ZoneNpcSpawnRules.AuthoritativeFromClientG)
            tickManager.OnTick.Subscribe(ZoneNpcSpawnTick, TimeSpan.FromMilliseconds(ZoneNpcSpawnRules.TickMs));
    }

    private void ProcessNpcSpawnGrounding(TimeSpan delta) => NpcSpawnGrounding?.Tick();

    private void ZoneNpcSpawnTick(TimeSpan _)
    {
        foreach (var world in _worlds.Values)
        {
            var orchestrator = world.ZoneNpcSpawn;
            if (orchestrator == null)
                continue;

            // ArcheageZones loads a zone's spawners when the zone becomes active (a player is in it), not for the
            // whole world at boot. Each zone is announced once by the orchestrator.
            foreach (var character in world.GetAllCharacters())
            {
                if (character?.Transform == null)
                    continue;
                orchestrator.PopulateZone(character.Transform.ZoneId);
            }

            orchestrator.Tick();
        }
    }

    private static readonly Lock AutoWaterProbeLock = new();
    private static bool _autoWaterProbeEnabled;
    private static Vector3 _autoWaterProbePos;
    private static float _autoWaterProbeLastLen;
    private static DateTime _autoWaterProbeLastLogUtc;

    public static void AutoWaterProbeEnable(Vector3 pos)
    {
        lock (AutoWaterProbeLock)
        {
            _autoWaterProbeEnabled = true;
            _autoWaterProbePos = pos;
            _autoWaterProbeLastLen = float.NaN;
            _autoWaterProbeLastLogUtc = DateTime.MinValue;
        }
    }

    public static void AutoWaterProbeDisable()
    {
        lock (AutoWaterProbeLock)
        {
            _autoWaterProbeEnabled = false;
        }
    }

    private void AutoWaterProbeTick(TimeSpan delta)
    {
        Vector3 pos;
        bool enabled;
        lock (AutoWaterProbeLock)
        {
            enabled = _autoWaterProbeEnabled;
            pos = _autoWaterProbePos;
        }
        if (!enabled)
            return;

        var world = MainWorld;
        if (world == null)
            return;

        var isW = world.IsWater(pos, out var flow);
        var len = flow.Length();
        var line = WaterDebugSnapshot.FormatOneLine(pos, isW, flow);
        var now = DateTime.UtcNow;

        lock (AutoWaterProbeLock)
        {
            var changed = !float.IsFinite(_autoWaterProbeLastLen) || MathF.Abs(_autoWaterProbeLastLen - len) > 0.05f;
            var heartbeat = (now - _autoWaterProbeLastLogUtc) >= TimeSpan.FromMinutes(1);
            if (!changed && !heartbeat)
                return;
            _autoWaterProbeLastLen = len;
            _autoWaterProbeLastLogUtc = now;
        }

        Logger.Info(line);
    }

    /// <summary>
    /// Create all the instances that should always exist in the server
    /// </summary>
    public void CreateStaticInstances()
    {
        var createInstanceStartTime = DateTime.UtcNow;
        Logger.Debug($"Creating static instances...");
        // Erenor (main_world)
        MainWorld = CreateWorldInstance(GetWorldTemplateByName("main_world"), 0, true, 0); // fixedInstanceId = 0

        // Then spawn the rest
        MainWorld.SpawnManager.SpawnAll();

        // Mirage Island
        // _ = IndunManager.Instance.CreateSystemInstance(null, GetWorldTemplateByName("arche_mall_world").ZoneKeys.First(), 0, true, 1);

        // Load initial instances according to config
        foreach (var dungeonLoadConfig in AppConfiguration.Instance.Dungeons.AutoCreate)
        {
            _ = indunManager.Value.CreateSystemInstance(null, GetWorldTemplateByName(dungeonLoadConfig.Name).ZoneKeys.First(), dungeonLoadConfig.Channel, true, dungeonLoadConfig.Id);
        }
        Logger.Info($"Created static instances in {DateTime.UtcNow.Subtract(createInstanceStartTime)} ({GameService.TimeSinceStart} since server start)");
    }

    /// <summary>
    /// Create a new World Instance
    /// </summary>
    /// <param name="worldTemplate">World template for this instance</param>
    /// <param name="channelId"></param>
    /// <param name="overrideInstanceId">Set true for static instances</param>
    /// <param name="fixedInstanceId">InstanceId to use if overrideInstanceId is set, must be lower than 100 (0x64)</param>
    /// <param name="notifyPlayer"></param>
    /// <param name="regionNeighborhoodSize">Visibility radius measured in regions.</param>
    /// <returns>Newly created instance, or the previously instance created instance if a static instance with the same name already exists</returns>
    public WorldInstance CreateWorldInstance(WorldTemplate worldTemplate, uint channelId, bool overrideInstanceId = false,
        uint fixedInstanceId = 0, Character notifyPlayer = null, int regionNeighborhoodSize = DefaultRegionNeighborhoodSize)
    {
        // Check if it's a Persistent single Instance like main_world
        // If it's marked as an instance or if it only has 1 zone defined, then it's a "dungeon"
        var canBeInstanced = worldTemplate.XmlWorld.IsInstance > 0 || worldTemplate.XmlWorld.Zones.Count <= 1;
        // TODO: Add code that if indun_zones.select_channel is set, that it is also a static instance 

        // If only one instance is allowed, check if it already exists, if it does, return that instead
        if (!canBeInstanced)
        {
            var previousWorld = _worlds.FirstOrDefault(w => w.Value.Template.Id == worldTemplate.Id).Value;
            if (previousWorld != null)
            {
                Logger.Warn($"Tried to create a new instance of {worldTemplate.Name} which does not allow multiple instances. Using InstanceId {previousWorld.Id} instead!");
                return previousWorld;
            }
        }

        if (fixedInstanceId > 100)
        {
            throw new GameException("Fixed Instance ID is too large");
        }

        // Create a new instance
        var world = new WorldInstance(worldTemplate, channelId, overrideInstanceId, overrideInstanceId ? fixedInstanceId : worldIdManager.GetNextId())
        {
            RegionNeighborhoodSize = regionNeighborhoodSize
        };
        if (!_worlds.TryAdd(world.Id, world))
            throw new InvalidOperationException($"World instance with id {world.Id} already exists");

        notifyPlayer?.SendPacket(new SCProcessingInstancePacket((int)world.Template.ZoneKeys[0]));

        // Create the Instance regions
        var dx = world.Template.CellX * SECTORS_PER_CELL;
        var dy = world.Template.CellY * SECTORS_PER_CELL;
        world.Regions = new Region[dx, dy];
        for (var y = 0; y < dy; y++)
        {
            for (var x = 0; x < dx; x++)
            {
                world.Regions[x, y] = new Region(world, x, y, world.Template.ZoneKeys[0]);
            }
        }

        world.InitWaterFromTemplate();
        world.InitShipStaticBarriers();

        // Create and start the actual physics engine
        world.StartPhysics();

        // The world's physics listens to the static geometry layer: a zone whose brushes get built hands them over
        // as collision bodies (plan S1).
        if (StaticGeometry != null)
            world.Physics?.AttachStaticGeometry(StaticGeometry);

        // Quest sphere handling instance
        world.SphereQuestManager = new SphereQuestManager(world);
        world.SphereQuestManager.Initialize();
        world.SphereQuestManager.Load();

        world.SpawnManager = new SpawnManager(world);
        world.SpawnManager.Load();

        world.GimmickManager = new GimmickManager(world);
        world.GimmickManager.Initialize();

        world.SlaveManager = new SlaveManager(world);
        world.SlaveManager.Initialize();

        world.MateManager = new MateManager(world);
        world.MateManager.Load();

        world.TransferManager = new TransferManager();
        world.TransferManager.Load();
        world.TransferManager.Initialize(); // starts tick

        // world.SpawnManager.SpawnAll();

        return world;
    }

    /// <summary>
    /// Loads WorldTemplate data from the client
    /// </summary>
    /// <param name="worldName"></param>
    /// <returns></returns>
    public WorldTemplate CreateWorldTemplate(string worldName)
    {
        var worldTemplateId = WorldNames.IndexOf(worldName);
        if (worldTemplateId == -1)
            return null; // instance name not defined

        var worldTemplate = GetWorldTemplateByName(worldName);
        if (worldTemplate != null)
            return worldTemplate;

        // Open XML file
        using var worldXmlData = ClientFileManager.GetFileStream(Path.Combine("game", "worlds", worldName, "world.xml"));
        var xml = new XmlDocument();
        xml.Load(worldXmlData);
        var worldNode = xml.SelectSingleNode("/World");
        if (worldNode == null)
        {
            // Couldn't find world XML?
            return null;
        }

        worldTemplate = new WorldTemplate { Id = (uint)worldTemplateId };
        worldTemplate.XmlWorld.ReadNode(worldNode, worldTemplate);

        worldTemplate.SpawnPosition = WorldSpawnLookups.FirstOrDefault(w => w.Name == worldTemplate.Name)?.SpawnPosition ?? new WorldSpawnPosition();
        worldTemplate.SpawnPosition.WorldId = worldTemplate.Id;

        // Add coordinates for zones
        foreach (var worldZones in worldTemplate.XmlWorldZones.Values)
        {
            foreach (var wsl in WorldSpawnLookups)
            {
                if (wsl.Name == worldZones.Name)
                {
                    worldZones.SpawnPosition = wsl.SpawnPosition;
                    worldZones.SpawnPosition.WorldId = worldTemplate.Id;
                    break;
                }
            }
        }

        WorldTemplates.Add(worldTemplate.Name, worldTemplate);
        WorldTemplatesById.Add(worldTemplate.Id, worldTemplate);

        // Cache zone keys to world reference
        foreach (var zoneKey in worldTemplate.ZoneKeys)
        {
            _worldIdByZoneKey.Add(zoneKey, worldTemplate.Id);

            if (!_zoneKeysByWorldId.ContainsKey(worldTemplate.Id))
                _zoneKeysByWorldId.Add(worldTemplate.Id, []);
            _zoneKeysByWorldId[worldTemplate.Id].Add(zoneKey);
        }

        // Navmesh data
        worldTemplate.GeoData = new AiGeoDataManager(worldTemplate);
        if (AppConfiguration.Instance.World.GeoDataMode)
        {
            worldTemplate.GeoData.Load();
        }

        // Mark "main_world" as the DefaultWorldId
        if (worldName == "main_world")
            DefaultWorldTemplateId = worldTemplate.Id; // prefer to do it like this, in case we change order or IDs later on

        return worldTemplate;
    }

    /// <summary>
    /// Load heightmap data from the game client data
    /// </summary>
    /// <param name="worldTemplate"></param>
    /// <returns></returns>
    /// <exception cref="NotSupportedException"></exception>
    private static bool LoadHeightMapFromClientData(WorldTemplate worldTemplate)
    {
        // Use world.xml to check if we have client data enabled
        var worldXmlTest = Path.Combine("game", "worlds", worldTemplate.Name, "world.xml");
        if (!ClientFileManager.FileExists(worldXmlTest))
            return false;

        if (!AppConfiguration.Instance.World.PreLoadTerrain)
        {
            Logger.Debug($"PreLoadTerrain disabled, heightmaps for {worldTemplate.Name} will get loaded on demand.");
            return true;
        }

        for (var cellY = 0; cellY < worldTemplate.CellY; cellY++)
            for (var cellX = 0; cellX < worldTemplate.CellX; cellX++)
            {
                worldTemplate.Cells[cellX, cellY].VerifyCellLoaded();
                //LoadCellHeightMapFromClientData(worldTemplate, cellX, cellY, version);
            }

        Logger.Info($"{worldTemplate.Name} heightmap loaded");
        return true;
    }

    /// <summary>
    /// Load heightmaps for all world templates
    /// </summary>
    public void LoadHeightmaps()
    {
        if (AppConfiguration.Instance.HeightMapsEnable) // TODO fastboot if HeightMapsEnable = false!
        {
            Logger.Info("Loading heightmaps...");

            var loaded = 0;
            foreach (var worldTemplate in WorldTemplates.Values)
            {
                Logger.Info($"Loading heightmap of {worldTemplate.Name}");
                worldTemplate.LoadZoneBaiFiles();
                if (LoadHeightMapFromClientData(worldTemplate))
                    loaded++;
            }

            Logger.Info($"Loaded {loaded}/{WorldTemplates.Count} heightmaps");
        }
    }

    /// <summary>
    /// Gets a world by it's instanceId
    /// </summary>
    /// <param name="worldInstanceId"></param>
    /// <returns></returns>
    public WorldInstance GetWorld(uint worldInstanceId)
    {
        if (_worlds.TryGetValue(worldInstanceId, out var res))
            return res;
        Logger.Fatal($"GetWorld: No such World Instance {worldInstanceId}");
        return null;
    }

    /// <summary>
    /// Get a list of all world instances
    /// </summary>
    /// <returns></returns>
    public WorldInstance[] GetWorlds()
    {
        return _worlds.Values.ToArray();
    }

    /// <summary>
    /// Get world template Id for a given zoneId
    /// </summary>
    /// <param name="zoneKey"></param>
    /// <returns></returns>
    public uint GetWorldIdByZoneKey(uint zoneKey)
    {
        if (_worldIdByZoneKey.TryGetValue(zoneKey, out var worldId))
            return worldId;
        Logger.Fatal($"GetWorldByZone: No world defined for ZoneId {zoneKey}");
        return uint.MaxValue; // -1
    }

    /// <summary>
    /// Get a world template for a given zoneId
    /// </summary>
    /// <param name="zoneKey"></param>
    /// <returns></returns>
    public WorldTemplate GetWorldTemplateByZoneKey(uint zoneKey)
    {
        if (_worldIdByZoneKey.TryGetValue(zoneKey, out var worldId))
            return GetWorldTemplateByName(GetWorldName(worldId));
        Logger.Fatal($"GetWorldByZone(): No world template defined for ZoneId {zoneKey}");
        return null;
    }

    /// <summary>
    /// Get zones for a given world template id
    /// </summary>
    /// <param name="worldId"></param>
    /// <returns></returns>
    public List<uint> GetZoneKeysByWorldId(uint worldId)
    {
        if (_zoneKeysByWorldId.TryGetValue(worldId, out var value))
            return value;
        return [];
    }

    /// <summary>
    /// Gets a zone Id for a given world template at target position
    /// </summary>
    /// <param name="worldTemplate"></param>
    /// <param name="x"></param>
    /// <param name="y"></param>
    /// <returns></returns>
    public uint GetZoneId(WorldTemplate worldTemplate, float x, float y)
    {
        if (worldTemplate == null)
            return 0;

        var sx = (int)(x / REGION_SIZE);
        var sy = (int)(y / REGION_SIZE);

        if (!worldTemplate.ValidRegion(sx, sy))
        {
            Logger.Fatal($"GetZoneId: Coordinates out of bounds for WorldId {worldTemplate.Id} - x:{x:#,0.#} - y: {y:#,0.#}");
            return 0;
        }

        return worldTemplate.ZoneKeyByRegions[sx, sy];
    }

    /// <summary>
    /// Get "floor" height at a given position for a zone
    /// </summary>
    /// <param name="zoneKey">ZoneId used to find which world it needs to look in</param>
    /// <param name="x"></param>
    /// <param name="y"></param>
    /// <param name="z">reference starting height to be used to calculate floor height</param>
    /// <returns></returns>
    public float GetHeight(uint zoneKey, float x, float y, float z)
    {
        return TryGetHeight(zoneKey, x, y, z, out var height) ? height : 0f;
    }

    /// <summary>
    /// Get "floor" height at a position, reporting whether a height was actually found. 0 is a legitimate terrain
    /// height (the sea-level areas of main_world), so callers that must not treat "no data" as 0 use this.
    /// </summary>
    public bool TryGetHeight(uint zoneKey, float x, float y, float z, out float height)
    {
        // try to find Z first in GeoData, and then in HeightMaps, if not found, leave Z as it is
        height = 0f;
        var world = GetWorldTemplateByZoneKey(zoneKey);

        if (AppConfiguration.Instance.World.GeoDataMode)
        {
            var position = new Vector3(x, y, z);
            height = world?.GeoData.GetHeight(position) ?? 0f;
        }

        if (height != 0f || !AppConfiguration.Instance.HeightMapsEnable)
            return height != 0f;

        if (world == null)
            return false;

        try
        {
            return world.TryGetHeight(x, y, out height);
        }
        catch
        {
            height = 0f;
            return false;
        }
    }

    /// <summary>
    /// Returns target height of World position of transform according to loaded heightmaps
    /// </summary>
    /// <param name="transform"></param>
    /// <returns>Height at target world transform, or transform.World.Position.Z if no heightmap could be found</returns>
    public float GetHeight(Transform transform)
    {
        // try to find Z first in GeoData, and then in HeightMaps, if not found, leave Z as it is
        var height = 0f;
        var world = GetWorld(transform.InstanceId);
        if (world == null)
        {
            return height;
        }
        if (AppConfiguration.Instance.World.GeoDataMode)
        {
            height = world.Template.GeoData?.GetHeight(transform.World.Position) ?? 0f;
        }

        // check, as there is no geodata for main_world yet
        if (height == 0f)
        {
            if (AppConfiguration.Instance.HeightMapsEnable)
            {
                try
                {
                    height = world.GetHeight(transform.World.Position.X, transform.World.Position.Y);
                }
                catch
                {
                    height = transform.World.Position.Z;
                }
            }
            else
            {
                height = transform.World.Position.Z;
            }
        }

        return height;
    }

    /// <summary>
    /// Navmesh height for the layered resolver, if geodata is on. Returned as a provider: the search is a linear scan
    /// over the cell's navmesh nodes, and the resolver only needs it where the terrain has no data.
    /// </summary>
    private Func<float?> NavHeight(NpcAi ai, float x, float y, float z)
    {
        var template = ai.Owner.ParentWorld?.Template;
        if (template != null && NavMeshGround.IsEnabled)
        {
            var nav = new NavMeshGround(template);
            var reference = z;
            return () => nav.TryGroundNear(x, y, reference, out var near) ? near : null;
        }

        if (!AppConfiguration.Instance.World.GeoDataMode)
            return () => null;
        return () =>
        {
            try
            {
                var geo = template?.GeoData;
                if (geo != null && geo.TryGroundNear(x, y, z, out var near))
                    return near;
                var height = geo?.GetHeight(new Vector3(x, y, z)) ?? 0f;
                return height > 0f ? height : null;
            }
            catch
            {
                return null;
            }
        };
    }

    /// <summary>Nav height for spawn settling when <see cref="NavMeshGround"/> or geodata is on.</summary>
    internal static Func<float?>? NavHeightForSpawn(WorldTemplate template, float x, float y, float referenceZ)
    {
        if (NavMeshGround.IsEnabled)
        {
            var nav = new NavMeshGround(template);
            return () => nav.TryGroundNear(x, y, referenceZ, out var near) ? near : null;
        }

        if (!AppConfiguration.Instance.World.GeoDataMode || template.GeoData is not { } geo)
            return null;
        return () =>
        {
            if (geo.TryGroundNear(x, y, referenceZ, out var near))
                return near;
            var height = geo.GetHeight(new Vector3(x, y, referenceZ));
            return height > 0f ? height : null;
        };
    }

    private static float ApplyNpcFooting(NpcAi ai, float referenceZ, float groundZ) =>
        NpcFootingRules.KeepUnseenFloor(ai.Owner.UnseenFloorZ, referenceZ, groundZ) ?? groundZ;

    private bool TryResolveNpcGround(NpcAi ai, float x, float y, float z, uint zoneId, out float ground)
    {
        // Layered height (plan P4, default since 2026-11-16): brush floors, underground halls, then terrain, and the
        // navmesh only where the terrain has no data. With the static geometry switched off the old path is kept.
        if (AppConfiguration.Instance.World.StaticGeometryEnabled)
        {
            var template = ai.Owner.ParentWorld?.Template ?? GetWorldTemplateByZoneKey(zoneId);
            if (template != null)
            {
                var zoneKey = template == ai.Owner.ParentWorld?.Template
                    ? GetZoneId(template, x, y)
                    : zoneId;
                var layered = NpcGroundResolver.Ground(template, zoneKey, x, y, z, NavHeight(ai, x, y, z));
                if (Physics.Static.NpcGroundResolver.IsUsableHeight(layered))
                {
                    ground = layered;
                    return true;
                }
                // Слой не дал годной высоты: падать на Z = 0 нельзя, берём прежний путь.
            }
        }

        var lookupZone = zoneId;
        if (ai.Owner.ParentWorld?.Template is { } parentTemplate)
            lookupZone = GetZoneId(parentTemplate, x, y);

        // Terrain height retrieval. A height of 0 under the position is real terrain (sea level), not "not found".
        if (TryGetHeight(lookupZone, x, y, z, out var terrain) && Physics.Static.NpcGroundResolver.IsUsableHeight(terrain))
        {
            ground = terrain;
            return true;
        }

        ground = 0f;
        return false;
    }

    private bool TryResolveFlyingGround(NpcAi ai, float x, float y, float z, uint zoneId, out float ground)
    {
        ground = 0f;
        var found = false;

        // Heightmap/terrain is queried directly, without the "underground hall" band of Ground(): a flyer below a
        // hillside must be lifted onto the terrain instead of the terrain above it being ignored.
        var template = ai.Owner.ParentWorld?.Template ?? GetWorldTemplateByZoneKey(zoneId);
        if (template != null && NpcGroundResolver.TerrainHeight(template, x, y, out var terrain)
            && Physics.Static.NpcGroundResolver.IsUsableHeight(terrain))
        {
            ground = terrain;
            found = true;
        }

        if (TryResolveNpcGround(ai, x, y, z, zoneId, out var layered)
            && Physics.Static.NpcGroundResolver.IsUsableHeight(layered)
            && (!found || layered > ground))
        {
            ground = layered;
            found = true;
        }

        return found;
    }

    /// <summary>Высота земли/пола под летающим НПС (без учёта его собственной высоты); 0 — если данных нет.</summary>
    public float GetFlyingFloorHeight(NpcAi ai, float x, float y, float referenceZ, uint zoneId) =>
        TryResolveFlyingGround(ai, x, y, referenceZ, zoneId, out var ground) ? ground : 0f;

    public float GetReferenceHeight(NpcAi ai, float x, float y, float z, uint zoneId)
    {
        // 0. Just in case.
        if (ai == null)
            return GetHeight(zoneId, x, y, z);

        // 1. Flying/swimming NPCs keep their requested altitude (spawn altitude or path waypoint), but are lifted
        //    above terrain/floor when it is higher: the old spawner-Z plane buried them in hillsides.
        if (ai.Owner.CanFly)
        {
            var hasFlyingGround = TryResolveFlyingGround(ai, x, y, z, zoneId, out var flyingGround);
            return FlyingHeightRules.Resolve(
                z,
                ai.Owner.Spawner?.Position.Z ?? 0f,
                hasFlyingGround ? flyingGround : null,
                ai.Owner.Transform.World.Position.Z);
        }

        // 2. Hold position never leaves spawn Z (x2ai). Idle/roam use layered P4 like combat.
        if (ai.GetCurrentBehavior() is HoldPositionBehavior)
            return ai.Owner.Spawner?.Position.Z ?? z;

        if (TryResolveNpcGround(ai, x, y, z, zoneId, out var ground))
            return ApplyNpcFooting(ai, z, ground);

        // 5. Take the default height: the spawner's, then the unit's own — и ни в коем случае не ноль.
        var spawnerZ = ai.Owner.Spawner?.Position.Z ?? 0f;
        if (Physics.Static.NpcGroundResolver.IsUsableHeight(spawnerZ))
            return spawnerZ;
        var ownZ = ai.Owner.Transform.World.Position.Z;
        if (Physics.Static.NpcGroundResolver.IsUsableHeight(ownZ))
            return ownZ;
        Logger.Warn("NPC {0} (template {1}): no usable ground height at {2:F1},{3:F1} in zone {4} — keeping {5:F2}",
            ai.Owner.ObjId, ai.Owner.TemplateId, x, y, zoneId, z);
        return z;
    }

    /// <summary>
    /// Gets the root GameObject all the way up from the parent/child object tree
    /// </summary>
    /// <param name="obj"></param>
    /// <returns></returns>
    private static GameObject GetRootObj(GameObject obj)
    {
        if (obj.ParentObj == null)
        {
            return obj;
        }
        else
        {
            return GetRootObj(obj.ParentObj);
        }
    }

    /// <summary>
    /// Gets the region a GameObject is in
    /// </summary>
    /// <param name="obj"></param>
    /// <returns></returns>
    public Region GetRegion(GameObject obj)
    {
        obj = GetRootObj(obj);
        var world = obj.ParentWorld ?? GetWorld(obj.Transform.InstanceId);
        return world.GetRegionByPos(obj.Transform.World.Position);
    }

    /// <summary>
    /// Gets the neighbouring regions within the world's visibility radius.
    /// </summary>
    /// <param name="world"></param>
    /// <param name="x"></param>
    /// <param name="y"></param>
    /// <returns></returns>
    public Region[] GetNeighbors(WorldInstance world, int x, int y)
    {
        var result = new List<Region>();
        var radius = world.RegionNeighborhoodSize;
        for (var a = -radius; a <= radius; a++)
            for (var b = -radius; b <= radius; b++)
                if (world.Template.ValidRegion(x + a, y + b) && world.Regions[x + a, y + b] != null)
                    result.Add(world.Regions[x + a, y + b]);

        return result.ToArray();
    }

    /// <summary>
    /// Gets an active Character by their names
    /// </summary>
    /// <param name="name"></param>
    /// <returns></returns>
    public Character GetCharacter(string name)
    {
        foreach (var player in _characters.Values)
            if (name.ToLower().Equals(player.Name.ToLower()))
                return player;
        return null;
    }

    /// <summary>
    /// Returns a player Character object based on the parameters.
    /// Priority is TargetName > CurrentTarget > character
    /// </summary>
    /// <param name="character">Source character</param>
    /// <param name="TargetName">Possible target name</param>
    /// <param name="FirstNonNameArgument">Returns 1 if TargetName was a valid online character, 0 otherwise</param>
    /// <returns></returns>
    public Character GetTargetOrSelf(Character character, string targetName, out int firstNonNameArgument)
    {
        firstNonNameArgument = 0;
        if (!string.IsNullOrWhiteSpace(targetName))
        {
            var player = GetCharacter(targetName);
            if (player != null)
            {
                firstNonNameArgument = 1;
                return player;
            }
        }
        if (character.CurrentTarget is Character targetCharacter)
            return targetCharacter;
        return character;
    }

    /// <summary>
    /// Get an active Character by their ObjId
    /// </summary>
    /// <param name="id"></param>
    /// <returns></returns>
    public Character GetCharacterByObjId(uint id)
    {
        return _characters.GetValueOrDefault(id);
    }

    /// <summary>
    /// Get an active Character by their database Id
    /// </summary>
    /// <param name="id"></param>
    /// <returns></returns>
    public Character GetCharacterById(uint id)
    {
        return _characters.Values.FirstOrDefault(player => player.Id.Equals(id));
    }

    /// <summary>
    /// Adds a <see cref="GameObject"/> to its region or updates its region if it has moved.
    /// </summary>
    /// <param name="obj">The game object to add or update.</param>
    public void AddVisibleObject(GameObject obj)
    {
        if (obj == null)
            return;

        var region = GetRegion(obj); // Target region of the object or its root
        var currentRegion = obj.Region; // Current region of the object

        // Ignore if region did not change
        if (region == null || currentRegion != null && currentRegion.Equals(region))
            return;

        if (currentRegion == null)
        {
            // First-time placement (e.g. new spawn)
            region.AddObject(obj);
            obj.Region = region;

            // Make object visible in its region and all neighboring regions. GetNeighbors()
            // includes the region itself, so skip it here or the own cell receives the object
            // twice.
            region.AddToCharacters(obj);
            foreach (var neighbor in region.GetNeighbors())
            {
                if (neighbor != null && !ReferenceEquals(neighbor, region))
                    neighbor.AddToCharacters(obj);
            }
        }
        else
        {
            // Region changed: update visibility and membership

            // Remove from characters in regions no longer visible
            var diffs = currentRegion.FindDifferenceBetweenRegions(region);
            if (diffs != null)
                foreach (var diff in diffs)
                    diff?.RemoveFromCharacters(obj);

            // Add to characters in newly visible regions
            diffs = region.FindDifferenceBetweenRegions(currentRegion);
            if (diffs != null)
                foreach (var diff in diffs)
                    if (obj.IsVisible)
                        diff?.AddToCharacters(obj);

            // Move the object to the new region
            region.AddObject(obj);
            obj.Region = region;
            currentRegion.RemoveObject(obj);

            // --- IMPORTANT ---
            // Recursively update regions of all children,
            // since their world position changed with the parent.
            if (obj.Transform?.Children?.Count > 0)
            {
                foreach (var child in obj.Transform.Children)
                {
                    if (child?.GameObject != null)
                        AddVisibleObject(child.GameObject);
                }
            }
            // --- END ---
        }

        // Ensure children are added on initial spawn
        if (obj.Transform?.Children?.Count > 0)
        {
            foreach (var child in obj.Transform.Children)
            {
                if (child != null)
                    AddVisibleObject(child.GameObject);
            }
        }
    }

    /// <summary>
    /// Removes a GameObject from its region object list
    /// </summary>
    /// <param name="obj"></param>
    public static void RemoveVisibleObject(GameObject obj)
    {
        if (obj?.Region == null)
            return;

        var region = obj.Region;
        var neighbors = region.GetNeighbors();
        region.RemoveObject(obj);

        // Must match AddToCharacters: visibility is updated for this region and all neighbors.
        // GetNeighbors() includes the region itself, so the own cell is notified once here.
        region.RemoveFromCharacters(obj);
        if (neighbors != null && neighbors.Length > 0)
            foreach (var neighbor in neighbors)
            {
                if (neighbor != null && !ReferenceEquals(neighbor, region))
                    neighbor.RemoveFromCharacters(obj);
            }

        obj.Region = null;

        // Also remove children
        if (obj.Transform is null)
            return;

        if (obj.Transform.Children?.Count > 0)
            foreach (var child in obj.Transform.Children)
                if (child != null)
                    RemoveVisibleObject(child.GameObject);
    }

    /// <summary>
    /// Gets a list of all T GameObjects around a given GameObject depending on neighbourhood size
    /// </summary>
    /// <param name="obj"></param>
    /// <typeparam name="T"></typeparam>
    /// <returns></returns>
    public static List<T> GetAround<T>(GameObject obj) where T : class
    {
        var result = new List<T>();
        if (obj?.Region == null)
            return result;

        foreach (var neighbor in obj.Region.GetNeighbors())
            neighbor?.GetList(result, obj.ObjId);

        return result;
    }

    /// <summary>
    /// Gets a list of all T GameObjects around a given radius around GameObject
    /// </summary>
    /// <param name="obj"></param>
    /// <param name="radius">Checked radius only include objects is the neighbourhood size</param>
    /// <param name="useModelSize">Set true if model sizes are excluded from the distance check</param>
    /// <typeparam name="T"></typeparam>
    /// <returns>A list of GameObjects that meet the criteria</returns>
    public static List<T> GetAround<T>(GameObject obj, float radius, bool useModelSize = false) where T : class
    {
        var result = new List<T>();
        GetAround(obj, radius, result, useModelSize);
        return result;
    }

    /// <summary>
    /// Fills <paramref name="result"/> (cleared first) with objects within radius. Use from hot paths to avoid per-query <see cref="List{T}"/> allocations.
    /// </summary>
    public static void GetAround<T>(GameObject obj, float radius, List<T> result, bool useModelSize = false) where T : class
    {
        result.Clear();
        if (radius <= 0f)
            return;
        if (obj?.Region == null)
            return;

        if (useModelSize)
            radius += obj.ModelSize;

        if (radius > 0.0f && RadiusFitsCurrentRegion(obj, radius))
        {
            obj.Region.GetList(result, obj.ObjId, obj.Transform.World.Position.X, obj.Transform.World.Position.Y, radius * radius, useModelSize);
        }
        else
        {
            foreach (var neighbor in obj.Region.GetNeighbors())
                neighbor?.GetList(result, obj.ObjId, obj.Transform.World.Position.X, obj.Transform.World.Position.Y, radius * radius, useModelSize);
        }
    }

    /// <summary>
    /// Gets a list of all T GameObjects within the target GameObject's neighbourhood
    /// </summary>
    /// <param name="obj"></param>
    /// <typeparam name="T"></typeparam>
    /// <returns></returns>
    private static List<T> GetNeighborRegionsObjs<T>(GameObject obj) where T : class
    {
        var result = new List<T>();

        if (obj?.Region == null) return result;

        foreach (var neighbor in obj.Region.GetNeighbors())
            neighbor?.GetList(result, obj.ObjId);

        return result;
    }

    /// <summary>
    /// Checks if a radius around a GameObject is still always within the same Region/Sector
    /// </summary>
    /// <param name="obj"></param>
    /// <param name="radius"></param>
    /// <returns></returns>
    private static bool RadiusFitsCurrentRegion(GameObject obj, float radius)
    {
        var xMod = obj?.Transform?.World?.Position.X % REGION_SIZE;
        if (xMod - radius < 0 || xMod + radius > REGION_SIZE)
            return false;

        var yMod = obj?.Transform?.World?.Position.Y % REGION_SIZE;
        if (yMod - radius < 0 || yMod + radius > REGION_SIZE)
            return false;
        return true;
    }

    /// <summary>
    /// Gets all T GameObjects around a GameObject using a given shape
    /// </summary>
    /// <param name="obj"></param>
    /// <param name="shape"></param>
    /// <typeparam name="T"></typeparam>
    /// <returns></returns>
    public static List<T> GetAroundByShape<T>(GameObject obj, AreaShape shape) where T : GameObject
    {
        switch (shape.Type)
        {
            case AreaShapeType.Sphere:
                {
                    var radius = shape.Value1 > 0 ? shape.Value1 : 40f;
                    return GetAround<T>(obj, radius, true);
                }
            case AreaShapeType.Cuboid:
                {
                    var diagonal = Math.Sqrt(shape.Value1 * shape.Value1 + shape.Value2 * shape.Value2);
                    var res = GetAround<T>(obj, (float)diagonal, true);
                    res = shape.ComputeCuboid(obj, res);
                    return res;
                }
            default:
                {
                    Logger.Error("AreaShape had impossible type");
                    //throw new ArgumentNullException(nameof(shape), "AreaShape type does not exist!");
                    break;
                }
        }

        return null;
    }

    /// <summary>
    /// Sends a packet to all players on the server
    /// </summary>
    /// <param name="packet"></param>
    public void BroadcastPacketToServer(GamePacket packet)
    {
        foreach (var character in _characters.Values)
        {
            character.SendPacket(packet);
        }
    }

    public void OnPlayerJoin(Character character)
    {
        // Turn snow on off
        // DIAG-3503: disabled for world-enter diagnostics — SCSnowingEverywherePacket was the last
        // packet received by the client right before its disconnect (possible 3.5 structure mismatch)
        // character.SendPacket(new SCSnowingEverywherePacket(IsSnowing));

        // Family stuff
        if (character.Family > 0)
        {
            familyManager.Value.OnCharacterLogin(character);
        }
    }

    public static void ResendVisibleObjectsToCharacter(Character character)
    {
        // Re-send visible flags to character getting out of cinema
        var stuffs = GetNeighborRegionsObjs<GameObject>(character);
        var doodads = new List<Doodad>();
        foreach (var stuff in stuffs)
        {
            if (stuff is Doodad d)
                doodads.Add(d);
            else
                stuff.AddVisibleObject(character);
        }

        for (var i = 0; i < doodads.Count; i += SCDoodadsCreatedPacket.MaxCountPerPacket)
        {
            var count = Math.Min(doodads.Count - i, SCDoodadsCreatedPacket.MaxCountPerPacket);
            var temp = doodads.GetRange(i, count).ToArray();
            character.SendPacket(new SCDoodadsCreatedPacket(temp));
        }
    }

    /// <summary>
    /// Gets a list of all characters on the server
    /// </summary>
    /// <returns></returns>
    public List<Character> GetAllCharacters()
    {
        return _characters.Values.ToList();
    }

    /// <summary>
    /// Gets a list of all Npcs on a given world instance
    /// </summary>
    /// <param name="worldInstanceId"></param>
    /// <returns></returns>
    public List<Npc> GetAllNpcsFromWorld(uint worldInstanceId)
    {
        return _worlds.TryGetValue(worldInstanceId, out var world) ? world.GetAllNpcs() : [];
    }

    /// <summary>
    /// Gets a list of all Doodads in a given world instance
    /// </summary>
    /// <param name="worldId"></param>
    /// <returns></returns>
    public List<Doodad> GetAllDoodadsFromWorld(uint worldId)
    {
        return _worlds.TryGetValue(worldId, out var world) ? world.GetAllDoodads() : [];
    }
    public List<Slave> GetAllSlavesFromWorld(uint worldId)
    {
        return _worlds.TryGetValue(worldId, out var world) ? world.GetAllSlaves() : [];
    }

    public AreaShape GetAreaShapeById(uint id)
    {
        return _areaShapes.GetValueOrDefault(id);
    }

    /// <summary>
    /// Stops all worlds from running
    /// </summary>
    public void Stop()
    {
        tickManager.OnTick.UnSubscribe(ProcessNpcSpawnGrounding);
        if (_worlds is not null)
        {
            foreach (var world in _worlds.Values)
            {
                Logger.Info($"Shutting down {world}");
                world.Physics?.Dispose();
                world.SpawnManager?.Stop();
                world.SpawnManager?.DeSpawnAll();
                world.SpawnManager?.DeleteAllSpawners();
            }
            _worlds.Clear();
        }
    }

    /// <summary>
    /// Removes a world instance
    /// </summary>
    /// <param name="worldInstanceId"></param>
    public void RemoveWorld(uint worldInstanceId)
    {
        if (!_worlds.TryRemove(worldInstanceId, out var world))
        {
            Logger.Info($"[Dungeon] couldn't remove the dungeon id={worldInstanceId}!");
            return;
        }
        world.Physics?.Dispose();
    }

    /// <summary>
    /// Adds a Character to the server list if it isn't already
    /// </summary>
    /// <param name="character"></param>
    /// <returns></returns>
    public bool TryAddCharacter(Character character)
    {
        return _characters.TryAdd(character.ObjId, character);
    }

    /// <summary>
    /// Tries to remove the Character from the server list
    /// </summary>
    /// <param name="playerObjId"></param>
    /// <returns></returns>
    public bool TryRemoveCharacter(uint playerObjId)
    {
        return _characters.TryRemove(playerObjId, out _);
    }

    /// <summary>
    /// Gets all active worlds for a given template
    /// </summary>
    /// <param name="templateId"></param>
    /// <returns></returns>
    public List<WorldInstance> GetWorldsByTemplate(uint templateId)
    {
        return _worlds.Values.Where(w => w.Template.Id == templateId).ToList();
    }
}
