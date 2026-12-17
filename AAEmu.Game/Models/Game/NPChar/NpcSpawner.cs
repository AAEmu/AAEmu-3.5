using System.Collections.Concurrent;
using System.ComponentModel;
using System.Numerics;
using AAEmu.Commons.Utils;
using AAEmu.Game.Core.Managers;
using AAEmu.Game.Core.Managers.UnitManagers;
using AAEmu.Game.Core.Managers.World;
using AAEmu.Game.GameData;
using AAEmu.Game.Models.Game.AI;
using AAEmu.Game.Models.Game.NpcGroup;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.Items.Containers;
using AAEmu.Game.Models.Game.Skills.Effects;
using AAEmu.Game.Models.Game.Units;
using AAEmu.Game.Models.Game.World;
using AAEmu.Game.Models.Game.World.Transform;
using AAEmu.Game.Models.Tasks.World;
using AAEmu.Game.Services;

using Newtonsoft.Json;

using NLog;

namespace AAEmu.Game.Models.Game.NPChar;

public class NpcSpawner : Spawner<Npc>
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
    public WorldInstance ParentWorld { get; set; }

    private int _scheduledCount;
    // Вычисляемое свойство, возвращающее текущее количество NPC из SpawnedNpcs для данного SpawnerId.
    private int CurrentSpawnCount => SpawnedNpcs.TryGetValue(SpawnerId, out var list) ? list.Count : 0;

    /// <summary>
    /// Живые NPC размещения. Zones <c>SpawnPopulation</c> освобождает слот в момент смерти юнита: труп ещё
    /// лежит на земле, но население не занимает (и не блокирует respawn до своего удаления).
    /// </summary>
    private int LiveSpawnCount
    {
        get
        {
            if (!SpawnedNpcs.TryGetValue(SpawnerId, out var list) || list.Count == 0)
                return 0;

            var live = 0;
            lock (list)
            {
                foreach (var npc in list)
                {
                    if (npc is { IsDead: false })
                        live++;
                }
            }

            return live;
        }
    }
    /// <summary>Whether this placement produces NPC groups (<c>member_type = NpcGroup</c>).</summary>
    public bool IsGroupSpawner =>
        SpawnableNpcs.Count > 0 &&
        SpawnableNpcs.Any(line => string.Equals(line.MemberType, "NpcGroup", StringComparison.OrdinalIgnoreCase));

    /// <summary>The authored group member row of an NPC template in this placement.</summary>
    public NpcGroupMember GetGroupMember(uint npcTemplateId)
    {
        var line = SpawnableNpcs.FirstOrDefault(line =>
            string.Equals(line.MemberType, "NpcGroup", StringComparison.OrdinalIgnoreCase));
        if (line == null)
            return null;

        return NpcGroupGameData.Instance.GetNpcGroupMembers((int)line.MemberId)
            .FirstOrDefault(member => member.NpcId == npcTemplateId);
    }

    /// <summary>The live move leader of one spawned group instance, when it is still alive.</summary>
    public Npc GetGroupMoveLeader(long groupSpawnToken)
    {
        if (groupSpawnToken <= 0 || !SpawnedNpcs.TryGetValue(SpawnerId, out var list))
            return null;

        var line = SpawnableNpcs.FirstOrDefault(line =>
            string.Equals(line.MemberType, "NpcGroup", StringComparison.OrdinalIgnoreCase));
        if (line == null)
            return null;

        var leader = NpcGroupGameData.Instance.GetNpcGroupMembers((int)line.MemberId)
            .FirstOrDefault(member => member.IsMoveLeader);
        if (leader == null)
            return null;

        lock (list)
        {
            return list.FirstOrDefault(npc =>
                npc.GroupSpawnToken == groupSpawnToken &&
                npc.TemplateId == leader.NpcId &&
                !npc.IsDead);
        }
    }

    /// <summary>
    /// Live population in slots: one unit per single NPC, one unit per group instance with any
    /// member still alive (ArcheageZones counts a group as a single slot).
    /// </summary>
    public int LivePopulationCount
    {
        get
        {
            if (!SpawnedNpcs.TryGetValue(SpawnerId, out var list) || list.Count == 0)
                return 0;

            if (!IsGroupSpawner)
                return LiveSpawnCount;

            lock (list)
            {
                var tokens = new HashSet<long>();
                foreach (var npc in list)
                {
                    if (npc is { IsDead: false } && npc.GroupSpawnToken > 0)
                        tokens.Add(npc.GroupSpawnToken);
                }

                return tokens.Count;
            }
        }
    }

    private bool IsSpawnScheduled { get; set; } = false;
    private bool IsDespawnScheduled { get; set; } = false;
    private bool RespawnDenied { get; set; }
    // ReSharper disable once InconsistentNaming
    // ReSharper disable once ChangeFieldTypeToSystemThreadingLock
    private static readonly object _spawnLock = new(); // Lock for thread safety

    [JsonProperty(DefaultValueHandling = DefaultValueHandling.IgnoreAndPopulate)]
    [DefaultValue(1f)]
    public uint Count { get; set; } = 1;

    public List<uint> NpcSpawnerIds { get; set; } = [];

    /// <summary>ArcheageZones population: no player-radius spawn/despawn in <see cref="Update"/>.</summary>
    public bool ZonePopulationManaged { get; set; }

    /// <summary>Authored placement this spawner was created from, when it came from the client <c>.g</c>.</summary>
    public NpcSpawnerPlacement Placement { get; set; }

    /// <summary>World offset of the placement's zone-local coordinates (origin cell * cell size).</summary>
    public float PlacementOriginX { get; set; }
    public float PlacementOriginY { get; set; }

    public NpcSpawnerTemplate Template { get; set; }
    public List<NpcSpawnerNpc> SpawnableNpcs { get; set; } = []; // List of NPCs that can be spawned
    public ConcurrentDictionary<uint, List<Npc>> SpawnedNpcs { get; set; } = new(); // <SpawnerId, List of spawned NPCs>
    private readonly DateTime _lastSpawnTime = DateTime.MinValue;
    private readonly Dictionary<int, SpawnerPlayerCountCache> _playerCountCache = new();
    private readonly Dictionary<int, SpawnerPlayerInRadiusCache> _playerInRadiusCache = new();

    /// <summary>
    /// Chooses the spawn point of one announcement. Area placements with a positive
    /// <c>test_radius_npc</c> re-draw the point while one of the placement's own NPCs stands
    /// inside that radius (ArcheageZones <c>SpacedSpawnPoint</c>); everything else keeps the
    /// authored placement point.
    /// </summary>
    public WorldSpawnPosition PickSpawnPosition()
    {
        if (Placement == null || Template is not { TestRadiusNpc: > 0f })
            return Position;

        var isArea = Placement.AreaType == NpcSpawnAreaType.Area && Placement.Triangles.Count > 0;
        var isMultiPoint = Placement.AreaType == NpcSpawnAreaType.Point && Placement.Points.Count > 1;
        if (!isArea && !isMultiPoint)
            return Position;

        var radiusSquared = Template.TestRadiusNpc * Template.TestRadiusNpc;
        for (var attempt = 0; attempt < 30; attempt++)
        {
            Vector3 local;
            float yaw;
            if (isArea)
            {
                local = PickTriangle(Placement.Triangles).RandomPoint();
                yaw = Position.Yaw;
            }
            else
            {
                var point = Placement.Points[Random.Shared.Next(Placement.Points.Count)];
                local = point.Position;
                yaw = point.ZRot;
            }

            var x = local.X + PlacementOriginX;
            var y = local.Y + PlacementOriginY;
            if (HasLiveNpcWithin(x, y, radiusSquared))
                continue;

            return new WorldSpawnPosition
            {
                X = x,
                Y = y,
                Z = local.Z,
                Yaw = yaw,
                WorldId = Position.WorldId,
                ZoneId = Position.ZoneId
            };
        }

        return Position;
    }

    private bool HasLiveNpcWithin(float x, float y, float radiusSquared)
    {
        if (!SpawnedNpcs.TryGetValue(SpawnerId, out var list) || list.Count == 0)
            return false;

        lock (list)
        {
            foreach (var npc in list)
            {
                if (npc is not { IsDead: false })
                    continue;

                var dx = npc.Transform.World.Position.X - x;
                var dy = npc.Transform.World.Position.Y - y;
                if (dx * dx + dy * dy < radiusSquared)
                    return true;
            }
        }

        return false;
    }

    private static SpawnAreaTriangle PickTriangle(IReadOnlyList<SpawnAreaTriangle> triangles)
    {
        var total = triangles.Sum(triangle => triangle.Rate > 0f ? triangle.Rate : 1f);
        var roll = (float)Random.Shared.NextDouble() * total;
        foreach (var triangle in triangles)
        {
            roll -= triangle.Rate > 0f ? triangle.Rate : 1f;
            if (roll <= 0f)
                return triangle;
        }

        return triangles[0];
    }

    /// <summary>
    /// Initializes the list of SpawnableNpcs based on Template.Npcs.
    /// </summary>
    internal void InitializeSpawnableNpcs(NpcSpawnerTemplate template)
    {
        if (template?.Npcs == null)
        {
            Logger.Warn("Template or template.Npcs is null. SpawnableNpcs will not be initialized.");
            return;
        }

        SpawnableNpcs = [.. template.Npcs];
    }

    /// <summary>
    /// Manages NPC spawning and despawning with thread-safe operations.
    /// Priority rules:
    /// 1. Despawning is checked first and has higher priority.
    /// 2. If despawning isn't triggered, it attempts to spawn NPCs (if conditions are met and the cooldown has passed).
    /// 3. Logs all actions, including cases where no operation is performed.
    /// Thread safety is enforced via locks.
    /// </summary>
    public void Update()
    {
        try
        {
            lock (_spawnLock)
            {
                // Removed in the world editor: keep it empty until the editor restores it
                if (EditorRemoved)
                {
                    if (CurrentSpawnCount > 0)
                        DespawnNpcsNow();
                    return;
                }

                var didAction = false;

                if (CanDespawnNpcs())
                {
                    //Logger.Debug($"[SpawnerId={SpawnerId}, UnitId={UnitId}] Despawning NPCs...");
                    DespawnNpcs();
                    didAction = true;
                }
                else if (!ZonePopulationManaged && !IsPlayerInSpawnRadius() && CurrentSpawnCount > 0)
                {
                    //Logger.Debug($"[SpawnerId={SpawnerId}, UnitId={UnitId}] Despawning NPCs...");
                    DespawnNpcsNow();
                    didAction = true;
                }

                if (!didAction && CanSpawnNpcs())
                {
                    //Logger.Debug($"[SpawnerId={SpawnerId}, UnitId={UnitId}] Spawning NPCs...");
                    DoSpawn();
                    didAction = true;
                }
            }
        }
        catch (Exception ex)
        {
            Logger.Error(ex, $"Error occurred during NpcSpawner update. [SpawnerId={SpawnerId}, UnitId={UnitId}]");
        }
    }

    /// <summary>
    /// Determines whether the NPCs can be despawned based on schedule and current presence.
    /// </summary>
    /// <summary>Game-hour windows only (no player-radius despawn).</summary>
    public void TickZonePopulationSchedule()
    {
        try
        {
            lock (_spawnLock)
            {
                if (CanDespawnNpcs())
                    DespawnNpcs();
            }
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Zone schedule tick failed SpawnerId={0}", SpawnerId);
        }
    }

    public bool CanDespawnNpcs()
    {
        if (!IsDespawningScheduleEnabled(SpawnerId))
        {
            //Logger.Debug($"[Despawn] Schedule does not allow despawning for SpawnerId={SpawnerId}.");
            return false;
        }

        return true;
    }

    private void DespawnNpcs()
    {
        if (IsDespawnScheduled)
        {
            Logger.Debug($"[Despawn] is already at the stage of removal for SpawnerId={SpawnerId}.");
            return; // Group is already at the stage of removal
        }

        if (SpawnedNpcs.TryGetValue(SpawnerId, out var npcs))
            DoDespawns(npcs);
    }

    public void DespawnNpcsNow()
    {
        if (IsDespawnScheduled)
        {
            Logger.Debug($"[Despawn] is already at the stage of removal for SpawnerId={SpawnerId}.");
            return; // Group is already at the stage of removal
        }

        if (SpawnedNpcs.TryGetValue(SpawnerId, out var npcs))
            DoDespawnsNow(npcs);
    }

    internal void QueueEffectDespawns(SpawnManager spawnManager)
    {
        if (!SpawnedNpcs.TryGetValue(SpawnerId, out var npcs))
            return;

        Npc[] snapshot;
        lock (npcs)
            snapshot = npcs.ToArray();

        foreach (var npc in snapshot)
        {
            if (ReferenceEquals(npc?.Spawner, this))
                spawnManager.TryQueueEffectDespawn(npc, scheduleRespawn: false);
        }
    }

    /// <summary>
    /// Determines whether the NPCs can be spawned based on schedule and current presence.
    /// </summary>
    /// <returns></returns>
    private bool CanSpawnNpcs()
    {
        if (!CanSpawn())
            return false;

        if (IsSpawnDelayNotElapsed())
        {
            //Logger.Debug($"[SpawnerId={SpawnerId}, UnitId={UnitId}] Spawn delayed — waiting for cooldown.");
            return false;
        }

        return true;
    }

    private bool IsSpawnDelayNotElapsed()
    {
        if (_lastSpawnTime == DateTime.MinValue)
            return false;

        var elapsedSeconds = (DateTime.UtcNow - _lastSpawnTime).TotalSeconds;
        return elapsedSeconds < Template.SpawnDelayMin;
    }

    /// <summary>
    /// Checks if the NPC can be spawned based on various world, player, and schedule conditions.
    /// </summary>
    private bool CanSpawn()
    {
        if (Template == null)
        {
            Logger.Warn($"[Spawn [SpawnerId={SpawnerId}, UnitId={UnitId}] Template is null. Cannot determine if NPC can be spawned.");
            return false;
        }

        if (HasCorpse())
        {
            //Logger.Debug($"[Spawn SpawnerId={SpawnerId}, UnitId={UnitId}] Cannot spawn NPC — corpse still present.");
            return false;
        }

        if (IsDespawnScheduled)
        {
            //Logger.Debug($"[Spawn SpawnerId={SpawnerId}, UnitId={UnitId}] Despawn is scheduled. Spawning is blocked.");
            return false;
        }

        if (IsSpawnScheduled)
        {
            //Logger.Debug($"[Spawn SpawnerId={SpawnerId}, UnitId={UnitId}] Spawn is scheduled. Spawning is blocked.");
            return false;
        }

        if (!IsOptimalSpawner())
        {
            //Logger.Debug($"[Spawn SpawnerId={SpawnerId}, UnitId={UnitId}] This is not the optimal spawner.");
            return false;
        }

        if (!IsSpawningScheduleEnabled())
        {
            //Logger.Debug($"[Spawn SpawnerId={SpawnerId}, UnitId={UnitId}] Spawning schedule is not enabled.");
            return false;
        }

        if (!CheckSpawnCountCanSpawn())
        {
            //Logger.Debug($"[Spawn SpawnerId={SpawnerId}, UnitId={UnitId}] Spawn count conditions not met.");
            return false;
        }

        //Logger.Debug($"[Spawn SpawnerId={SpawnerId}, UnitId={UnitId}] All spawn conditions met. NPC can be spawned.");
        return true;
    }

    /// <summary>
    /// Returns true if this is the optimal spawner
    /// </summary>
    public bool IsOptimalSpawner()
    {
        var optimalId = SelectSpawnerId();
        var result = SpawnerId == optimalId;
        if (!result)
        {
            //Logger.Debug($"[Spawn SpawnerId={SpawnerId}] Not optimal (best is {optimalId})");
        }
        return result;
    }

    /// <summary>
    /// Selects the appropriate SpawnerId for an NPC based on the following conditions:
    /// 1. If the NPC has a schedule, selects a spawner with a suitable time window.
    /// 2. If the NPC has no schedule, selects an AutoCreated spawner with a single NPC.
    /// 3. If there is only one spawner for the NPC, selects that spawner.
    /// </summary>
    /// <returns>The selected SpawnerId, or null if no suitable spawner is found.</returns>
    private uint? SelectSpawnerId()
    {
        // Condition 3: If there is only one spawner, select it
        // Condition 2: Check for an AutoCreated spawner without a scheduled NPC
        // Condition 1: Check for a spawner with a suitable schedule

        // Condition 3: If there is only one spawner, select it
        if (NpcSpawnerIds.Count == 1)
        {
            //Logger.Info($"Selected the only available SpawnerId={SpawnerId}.");
            return SpawnerId;
        }

        // Condition 2: Check for an AutoCreated spawner without a scheduled NPC
        if (Template.NpcSpawnerCategoryId == NpcSpawnerCategory.Autocreated && !HasScheduledSpawner())
        {
            //Logger.Info($"Selected AutoCreated SpawnerId={spawnerId} without a scheduled NPC.");
            return SpawnerId;
        }

        if (IsThereSpawningSchedule())
        {
            //Logger.Info($"Selected SpawnerId={spawnerId} based on schedule.");
            return SpawnerId;
        }

        //Logger.Warn("No suitable SpawnerId found for this NPC.");
        return null;
    }

    public bool IsThereSpawningSchedule()
    {
        var scheduleStatus = GameScheduleManager.Instance.GetPeriodStatusNpc((int)SpawnerId);
        switch (scheduleStatus)
        {
            case GameScheduleManager.PeriodStatus.NotFound:
                //Logger.Debug($"[Spawn] No schedule found for NPC {npcId}. Falling back to time window.");
                break; // Переход к проверке времени

            case GameScheduleManager.PeriodStatus.InProgress:
            case GameScheduleManager.PeriodStatus.NotStarted:
            case GameScheduleManager.PeriodStatus.Ended:
                //Logger.Debug($"[Spawn] Расписание у NPC {npcId} имеется.");
                return true;

            default:
                Logger.Warn($"[Spawn] Unknown schedule status '{scheduleStatus}' for NPC {SpawnerId}.");
                return false;
        }

        // If there is no schedule, we check if the time of appearance is set
        if (HasSpawningTime())
        {
            //Logger.Debug($"[Spawn] NPC {npcId} is within spawn time window — spawning enabled.");
            return true;
        }

        //Logger.Debug($"[Spawn] NPC {npcId} not in spawn time window.");
        return false;
    }

    private bool HasSpawningTime()
    {
        if (Template.StartTime > 0.0f || Template.EndTime > 0.0f)
        {
            //Logger.Debug($"[TimeCheck] NPC {Template.Id} checking time window: now={currentTime}, start={startTime}, end={endTime}, inside={result}");
            return true;
        }

        //Logger.Debug($"[TimeCheck] NPC {Template.Id} has no time window defined.");
        return false;
    }

    /// <summary>
    /// Determines whether this spawner is part of a valid scheduled group with defined start and end times.
    /// </summary>
    private bool HasScheduledSpawner()
    {
        if (NpcSpawnerIds == null || NpcSpawnerIds.Count == 0)
        {
            //Logger.Debug($"[Spawn SpawnerId={SpawnerId}] No NpcSpawnerIds defined.");
            return true;
        }

        var result = false; // Default to false
        foreach (var spawnerId in NpcSpawnerIds)
        {
            if (spawnerId == 0)
                continue;

            var spawnerTemplate = NpcGameData.Instance.GetNpcSpawnerTemplate(spawnerId);
            if (spawnerTemplate == null)
                continue;

            var hasDefinedTimeWindow = spawnerTemplate.StartTime > 0.0f && spawnerTemplate.EndTime > 0.0f;
            if (SpawnerId != spawnerId)
            {
                if (hasDefinedTimeWindow || CheckGameScheduleStatus())
                {
                    //Logger.Debug($"[Spawn SpawnerId={SpawnerId}] имеет другой спавнер SpawnerId={spawnerId} с расписанием спавна.");
                    result = true;
                }
            }
            else // SpawnerId == spawnerId
            {
                if (hasDefinedTimeWindow || CheckGameScheduleStatus())
                {
                    //Logger.Debug($"[Spawn SpawnerId={SpawnerId}] имеет расписание спавна.");
                    return true;
                }
            }
        }

        return result;
    }

    /// <summary>
    /// Checks if this NPC is allowed to spawn according to the current game schedule.
    /// Updates IsSpawnScheduled flag and returns true if spawning is allowed.
    /// </summary>
    private bool CheckGameScheduleStatus()
    {
        var npcId = (int)Template.Id;
        var status = GameScheduleManager.Instance.GetPeriodStatusNpc(npcId);

        switch (status)
        {
            case GameScheduleManager.PeriodStatus.NotStarted:
            case GameScheduleManager.PeriodStatus.Ended:
            case GameScheduleManager.PeriodStatus.InProgress:
                //Logger.Debug($"[Schedule] NPC TemplateId={npcId} имеет расписание спавна.");
                return true;

            case GameScheduleManager.PeriodStatus.NotFound:
            default:
                //Logger.Debug($"[Schedule] Unknown schedule status '{status}' for NPC TemplateId={npcId}. Не имеет расписание спавна.");
                return false;
        }
    }

    private bool CheckSpawnCountCanSpawn()
    {
        if (Template == null)
            return false;

        // Archived population model (ArcheageZones SpawnerTemplate): maxPopulation is a fixed
        // number of slots from the shipped data, not a function of how many players stand nearby.
        // The old code clamped it to the player count, so a spawner next to one player could only
        // keep one NPC alive whatever the content asked for.
        var maxPopulation = Template.MaxPopulation;
        if (maxPopulation == 0)
            maxPopulation = 1;

        var population = LivePopulationCount;
        if (!IsGroupSpawner)
            population += AreOtherNpcsInSpawnZone().Item2;

        if (Template.SuspendSpawnCount > 0 && population >= Template.SuspendSpawnCount)
        {
            //Logger.Debug($"Spawn count ({population}) for SpawnerId: {UnitId}:{SpawnerId} reached suspend limit ({Template.SuspendSpawnCount}).");
            return false;
        }

        if (population >= maxPopulation)
        {
            //Logger.Debug($"Spawn count ({population}) for SpawnerId: {UnitId}:{SpawnerId} reached maximum limit ({maxPopulation}).");
            return false;
        }

        return true;
    }

    private bool HasCorpse()
    {
        if (SpawnedNpcs.TryGetValue(SpawnerId, out var npcs))
        {
            if (IsCorpse(npcs))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Returns true if any of the given NPCs are corpses (dead and persistent).
    /// </summary>
    private bool IsCorpse(List<Npc> npcs)
    {
        if (npcs == null || npcs.Count == 0)
            return false;

        foreach (var npc in npcs)
        {
            if (npc.IsDead) // или другой критерий мертвого NPC
            {
                //Logger.Debug($"[Spawn SpawnerId={SpawnerId}] Found corpse NPC: ObjId={npc.ObjId}");
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Checks if a player is within the spawn radius.
    /// </summary>
    public bool IsPlayerInSpawnRadius()
    {
        var testRadiusPc = Template.TestRadiusPc == 0 ? Template.TestRadiusNpc : Template.TestRadiusPc;
        var testRadius = testRadiusPc * 50f * testRadiusPc * 50f;
        // Проверяем, есть ли кэш для текущего SpawnerId
        if (_playerInRadiusCache.TryGetValue((int)SpawnerId, out var cache))
        {
            // Если с момента последнего обновления прошло меньше 10 секунд, возвращаем кэшированное значение
            if ((DateTime.UtcNow - cache.LastUpdate).TotalSeconds < 10)
            {
                return cache.IsPlayerInRadius;
            }
        }

        // Если кэш устарел или отсутствует, выполняем проверку
        var players = WorldManager.Instance.GetAllCharacters();
        foreach (var player in players)
        {
            var distance = Vector3.DistanceSquared(player.Transform.World.Position, new Vector3(Position.X, Position.Y, Position.Z));
            if (distance <= testRadius)
            {
                // Обновляем кэш
                _playerInRadiusCache[(int)SpawnerId] = new SpawnerPlayerInRadiusCache
                {
                    IsPlayerInRadius = true,
                    LastUpdate = DateTime.UtcNow
                };
                return true;
            }
        }

        // Обновляем кэш (игроков в радиусе нет)
        _playerInRadiusCache[(int)SpawnerId] = new SpawnerPlayerInRadiusCache
        {
            IsPlayerInRadius = false,
            LastUpdate = DateTime.UtcNow
        };
        return false;
    }

    // Структура для хранения кэшированных данных
    private struct SpawnerPlayerInRadiusCache
    {
        public bool IsPlayerInRadius { get; set; }
        public DateTime LastUpdate { get; set; }
    }

    /// <summary>
    /// Returns the number of players within the spawn radius.
    /// </summary>
    /// <param name="template">The spawner template containing the check radius.</param>
    /// <returns>The number of players within the radius.</returns>
    private int GetNumberOfPlayerInSpawnRadius(NpcSpawnerTemplate template)
    {
        // Проверяем, есть ли уже кэш для этого SpawnerId
        if (_playerCountCache.TryGetValue((int)SpawnerId, out var cache))
        {
            // Если прошло меньше 10 секунд с момента последнего обновления, возвращаем кэшированное значение
            if ((DateTime.UtcNow - cache.LastUpdate).TotalSeconds < 10)
            {
                return cache.PlayerCount;
            }
        }

        // Проверяем, что шаблон и радиус валидны
        if (template == null || template.TestRadiusNpc <= 0)
            return 0;

        var playerCount = 0;

        // Получаем позицию спавна (например, позицию первого NPC или центральную точку)
        if (SpawnedNpcs is { Count: > 0 })
        {
            var npcs = SpawnedNpcs.Values.FirstOrDefault();
            if (npcs?.Count > 0)
            {
                // Получаем количество игроков в радиусе
                var tmpPlayerCount = WorldManager.GetAround<Character>(npcs[0], template.TestRadiusNpc * 50).Count;
                if (playerCount < tmpPlayerCount)
                    playerCount = tmpPlayerCount;
            }
        }

        // Обновляем кэш для текущего SpawnerId
        _playerCountCache[(int)SpawnerId] = new SpawnerPlayerCountCache
        {
            PlayerCount = playerCount,
            LastUpdate = DateTime.UtcNow
        };

        return playerCount;
    }

    // Структура для хранения кэшированных данных
    private struct SpawnerPlayerCountCache
    {
        public int PlayerCount { get; set; }
        public DateTime LastUpdate { get; set; }
    }

    // Структура для хранения кэшированных данных
    private struct SpawnerNpcsInZoneCache
    {
        public int Count { get; set; }
        public bool AreNpcsInZone { get; set; }
        public DateTime LastUpdate { get; set; }
    }

    // Словарь для хранения кэша
    private readonly Dictionary<int, SpawnerNpcsInZoneCache> _npcsInZoneCache = new();

    /// <summary>
    /// Checks if there are NPCs in other spawners.
    /// </summary>
    /// <returns>
    /// <c>true</c> if there are NPCs in other spawners; 
    /// <c>false</c> if other spawners are empty.
    /// </returns>
    private (bool, int) AreOtherNpcsInSpawnZone()
    {
        var count = 0;

        // Проверяем, есть ли уже кэш для этого SpawnerId
        if (_npcsInZoneCache.TryGetValue((int)SpawnerId, out var cache))
        {
            // Если прошло меньше 60 секунд с момента последнего обновления, возвращаем кэшированное значение
            if ((DateTime.UtcNow - cache.LastUpdate).TotalSeconds < 10)
            {
                //Logger.Debug($"Using cached value for SpawnerId: {UnitId}:{SpawnerId}. AreOtherNpcsInSpawnZone: {cache.AreNpcsInZone}");
                return (cache.AreNpcsInZone, cache.Count);
            }
        }

        var areOtherNpcsInZone = false;

        // Итерируем по всем спавнерам
        foreach (var spawnerId in SpawnedNpcs.Keys)
        {
            // Исключаем текущий спавнер
            if (spawnerId == SpawnerId)
                continue;

            // Проверяем, есть ли NPC в этом спавнере
            if (SpawnedNpcs.TryGetValue(spawnerId, out var npcs) && npcs?.Count > 0)
            {
                //Logger.Debug($"spawn count={_spawnCount + _scheduledCount} for SpawnerId: {UnitId}:{SpawnerId}");
                count += CurrentSpawnCount + _scheduledCount;
                areOtherNpcsInZone = npcs.Count > 0; // В другом спавнере есть NPC
            }
        }

        // Обновляем кэш для текущего SpawnerId
        _npcsInZoneCache[(int)SpawnerId] = new SpawnerNpcsInZoneCache
        {
            Count = count,
            AreNpcsInZone = areOtherNpcsInZone,
            LastUpdate = DateTime.UtcNow
        };

        //Logger.Debug($"Updated cache for SpawnerId: {UnitId}:{SpawnerId}. AreOtherNpcsInSpawnZone: {areOtherNpcsInZone}");
        return (areOtherNpcsInZone, count);
    }

    /// <summary>
    /// Spawns all NPCs associated with this spawner.
    /// </summary>
    public void SpawnAll(bool beginning = false)
    {
        // IsSpawningScheduleEnabled() returns true when spawning is allowed; the check used to
        // be inverted, so spawners without a schedule (and any /spawn) were skipped.
        if (!IsSpawningScheduleEnabled())
            return;

        DoSpawn();

        if (IsSpawnScheduled)
            IsDespawningScheduleEnabled(SpawnerId);
    }

    /// <summary>
    /// Spawns a single NPC with the specified object ID.
    /// </summary>
    public override Npc Spawn(uint objId)
    {
        DoSpawn();

        return SpawnedNpcs[SpawnerId][0];
    }

    /// <summary>
    /// Force spawns a single NPC with the specified object ID.
    /// </summary>
    public override Npc ForceSpawn(uint objId)
    {
        if (SpawnedNpcs.Count == 0)
        {
            InitializeSpawnableNpcs(Template);
        }

        DoSpawn();

        if (IsSpawnScheduled)
            IsDespawningScheduleEnabled(SpawnerId);

        return SpawnedNpcs[SpawnerId][0];
    }

    /// <summary>
    /// Despawns the specified NPC.
    /// </summary>
    public override void Despawn(Npc npc)
    {
        if (npc == null)
        {
            Logger.Warn("Attempted to despawn a null NPC.");
            return;
        }

        try
        {
            lock (_spawnLock)
            {
                RemoveNpcFromSpawnedList(npc);
                TryZoneRespawnAfterCorpseRemoved(npc);
                UnregisterAndDeleteNpc(npc);
                IsDespawnScheduled = false;
            }
        }
        catch (Exception ex)
        {
            Logger.Error(ex, $"Failed to despawn NPC {npc.TemplateId}.");
        }
    }

    /// <summary>
    /// Respawns one missing member of a still-living group when <c>npc_groups.enable_respawn</c>
    /// is set. Without it the whole pack waits for the normal slot respawn.
    /// </summary>
    private bool TryRespawnGroupMember(Npc dead)
    {
        if (!ZonePopulationManaged || !IsGroupSpawner || dead == null || dead.GroupSpawnToken <= 0)
            return false;

        var groupLine = SpawnableNpcs.FirstOrDefault(line =>
            string.Equals(line.MemberType, "NpcGroup", StringComparison.OrdinalIgnoreCase));
        if (groupLine == null)
            return false;

        var group = NpcGroupGameData.Instance.GetNpcGroup((int)groupLine.MemberId);
        if (group is not { EnableRespawn: true })
            return false;

        if (!SpawnedNpcs.TryGetValue(SpawnerId, out var list))
            return false;

        bool hasLivingMember;
        lock (list)
        {
            hasLivingMember = list.Any(n => n.GroupSpawnToken == dead.GroupSpawnToken && !n.IsDead);
        }

        if (!NpcGroupRespawnRules.ShouldRespawnMember(group.EnableRespawn, IsGroupSpawner, hasLivingMember))
            return false;

        var replacement = groupLine.SpawnGroupMember(this, dead.TemplateId, dead.OwnerId,
            dead.GroupSpawnToken, dead.Transform.CloneAsSpawnPosition());
        if (replacement == null)
            return false;

        lock (_spawnLock)
            AddNpcToSpawned(replacement.Spawner?.SpawnerId ?? SpawnerId, replacement);

        Logger.Debug("Respawned missing member {0} of group {1} for spawner {2} (token {3})",
            dead.TemplateId, group.Id, SpawnerId, dead.GroupSpawnToken);
        return true;
    }

    private void TryZoneRespawnAfterCorpseRemoved(Npc npc)
    {
        if (TryRespawnGroupMember(npc))
            return;

        if (ZoneNpcSpawnRules.RespawnFromDeathEnabled || !ZonePopulationManaged)
            return;
        if (RespawnTime <= 0 || AreOtherNpcsInSpawnZone().Item2 + _scheduledCount >= Template.MaxPopulation)
            return;        var world = npc.ParentWorld;
        if (world?.ZoneNpcSpawn?.OwnsPlacement(SpawnerId) != true)
            return;

        IncrementCount(true);
        var delay = TimeSpan.FromSeconds(RespawnTime);
        if (ZoneNpcSpawnRules.MinPopulationEnabled)
            world.ZoneNpcSpawn.EnqueueMinPopulationRespawn(this);
        else
            world.ZoneNpcSpawn.EnqueueRespawn(this, delay);
    }

    private static void UnregisterAndDeleteNpc(Npc npc)
    {
        npc.UnregisterNpcEvents();
        npc.Delete();
    }

    private void RemoveNpcFromSpawnedList(Npc npc)
    {
        if (npc.Spawner == null)
        {
            Logger.Warn($"NPC {npc.TemplateId} has no associated Spawner.");
            return;
        }

        var id = npc.Spawner.SpawnerId;
        lock (_spawnLock)
        {
            if (SpawnedNpcs.TryGetValue(id, out var npcList))
            {
                lock (npcList)
                {
                    var removed = npcList.Remove(npc);
                    if (!removed)
                    {
                        Logger.Warn($"NPC {npc.TemplateId} not found in SpawnedNpcs for SpawnerId={id}.");
                    }

                    if (npcList.Count == 0)
                    {
                        var removedEntry = SpawnedNpcs.TryRemove(id, out _);
                        if (!removedEntry)
                        {
                            Logger.Warn($"Failed to remove empty SpawnerId={id} from SpawnedNpcs.");
                        }
                    }
                }
            }
            else
            {
                Logger.Warn($"SpawnerId={id} not found in SpawnedNpcs.");
            }
        }
    }

    /// <summary>
    /// Decreases the spawn count and handles respawn logic for the specified NPC.
    /// </summary>
    internal void DoDespawn(Npc npc, DateTime? effectDespawnAt = null)
    {
        try
        {
            lock (_spawnLock)
            {
                var world = npc?.ParentWorld;
                if (world == null || !ReferenceEquals(world.GetNpc(npc.ObjId), npc))
                    return;

                var zoneManaged = ZonePopulationManaged
                    && world.ZoneNpcSpawn?.OwnsPlacement(SpawnerId) == true;
                var scheduleFromDeath = !zoneManaged || ZoneNpcSpawnRules.RespawnFromDeathEnabled;

                // Если условия позволяют, планируем респаун
                if (scheduleFromDeath && RespawnTime > 0 && AreOtherNpcsInSpawnZone().Item2 + _scheduledCount < Template.MaxPopulation)
                {
                    // Планируем респаун и обновляем _scheduledCount
                    IncrementCount(true);
                    //Logger.Info($"Scheduled respawn for NPC {UnitId}:{SpawnerId}:{npc.ObjId} in {RespawnTime} seconds.");
                    npc.Respawn = DateTime.UtcNow.AddSeconds(RespawnTime);
                    world.SpawnManager.AddRespawn(npc);
                }
                else
                {
                    IncrementCount(false);
                    //Logger.Info($"Despawning NPC {UnitId}:{SpawnerId}:{npc.ObjId} without scheduling respawn.");
                }

                // Sets the despawn time
                npc.Despawn = effectDespawnAt ?? DateTime.UtcNow.AddSeconds(DespawnTime);
                //Logger.Info($"Scheduled despawn for NPC {UnitId}:{SpawnerId}:{npc.ObjId} in {DespawnTime} seconds.");

                // Extends the despawn time if there are items in the container
                if (effectDespawnAt == null && npc.LootingContainer != null && npc.LootingContainer.Items.Count > 0)
                {
                    npc.Despawn += TimeSpan.FromSeconds(LootingContainer.LootDespawnExtensionTime);
                    //Logger.Info($"Extended despawn time in {LootingContainer.LootDespawnExtensionTime} seconds for NPC {UnitId}:{SpawnerId}:{npc.ObjId} due to items in looting container.");
                }

                // Adds the NPC to the despawn list
                world.SpawnManager.AddDespawn(npc);
                //Logger.Info($"Added NPC {UnitId}:{SpawnerId}:{npc.ObjId} to despawn list, scheduledCount={_scheduledCount}");
                TryZoneMinPopulationTopUp(npc);
            }
        }
        catch (Exception ex)
        {
            Logger.Error(ex, $"Failed to process despawn for NPC {UnitId}:{SpawnerId}:{npc.ObjId}.");
        }
    }

    private void TryZoneMinPopulationTopUp(Npc npc)
    {
        if (!ZonePopulationManaged || !ZoneNpcSpawnRules.RespawnFromDeathEnabled)
            return;
        var world = npc.ParentWorld;
        if (world?.ZoneNpcSpawn?.OwnsPlacement(SpawnerId) != true)
            return;

        world.ZoneNpcSpawn.EnqueueMinPopulationRespawn(this);
    }

    private void DoDespawnNow(Npc npc)
    {
        try
        {
            lock (_spawnLock)
            {
                // Если планируется немедленный деспаун
                if (AreOtherNpcsInSpawnZone().Item2 + _scheduledCount < Template.MaxPopulation)
                {
                    IncrementCount(true);
                    Logger.Info($"Immediate despawn scheduled for NPC {UnitId}:{SpawnerId}:{npc.ObjId}.");
                }
                npc.ParentWorld.SpawnManager.AddDespawn(npc);
            }
        }
        catch (Exception ex)
        {
            Logger.Error(ex, $"Failed to immediately despawn NPC {UnitId}:{SpawnerId}:{npc.ObjId}.");
        }
    }

    /// <summary>
    /// Despawns the specified NPC and schedules respawn if necessary.
    /// </summary>
    public void DespawnWithRespawn(Npc npc)
    {
        if (npc == null)
            return;

        npc.Delete();

        // Schedules respawn if necessary
        if (RespawnTime > 0 && AreOtherNpcsInSpawnZone().Item2 < Template.MaxPopulation)
        {
            npc.Respawn = DateTime.UtcNow.AddSeconds(RespawnTime);
            npc.ParentWorld.SpawnManager.AddRespawn(npc);
            // Логика изменения _scheduledCount (если требуется) остаётся неизменной
            var newScheduledCount = Interlocked.Increment(ref _scheduledCount);
            if (_scheduledCount < 0)
            {
                Interlocked.Exchange(ref _scheduledCount, 0);
            }
            //Logger.Info($"Scheduled respawn for NPC {UnitId}:{SpawnerId}:{npc.ObjId} in {RespawnTime} seconds. New scheduled count: {newScheduledCount}.");
        }
    }

    /// <summary>
    /// Despawns all NPCs, excluding those in combat.
    /// </summary>
    /// <param name="npcs">The list of NPCs to despawn.</param>
    public void DoDespawns(List<Npc> npcs)
    {
        if (npcs == null)
        {
            Logger.Warn("Attempted to despawn a null list of NPCs.");
            return;
        }

        lock (_spawnLock)
        {
            // Установка флага деспауна
            IsDespawnScheduled = true;

            // Creates a copy of the list for safe iteration
            var npcsToDespawn = npcs.ToList();

            foreach (var npc in npcsToDespawn)
            {
                try
                {
                    if (npc == null)
                    {
                        Logger.Warn("Attempted to despawn a null NPC.");
                        continue;
                    }
                    // будем деспавнить Npc в любом случае
                    // we'll despawn the Npc anyway
                    // Despawns the NPC if it is not in combat
                    //if (!npc.IsInBattle)
                    //{
                    DoDespawn(npc);
                    //Logger.Debug($"Despawned NPC {npc.ObjId}.");
                    //}
                    //else
                    //{
                    //    Logger.Debug($"Skipped despawn for NPC {npc.ObjId} because it is in battle.");
                    //}
                }
                catch (Exception ex)
                {
                    Logger.Error(ex, $"Failed to despawn NPC {UnitId}:{SpawnerId}:{npc?.ObjId}.");
                }
            }
            // Сброс флага после завершения деспауна
            IsDespawnScheduled = false;
        }
    }

    public void DoDespawnsNow(List<Npc> npcs)
    {
        if (npcs == null)
        {
            Logger.Warn("Attempted to despawn a null list of NPCs.");
            return;
        }

        lock (_spawnLock)
        {
            // Установка флага деспауна
            IsDespawnScheduled = true;

            // Creates a copy of the list for safe iteration
            var npcsToDespawn = npcs.ToList();

            foreach (var npc in npcsToDespawn)
            {
                try
                {
                    if (npc == null)
                    {
                        Logger.Warn("Attempted to despawn a null NPC.");
                        continue;
                    }
                    DoDespawnNow(npc);
                    Logger.Debug($"Despawned NPC {npc.TemplateId}:{npc.ObjId}.");
                }
                catch (Exception ex)
                {
                    Logger.Error(ex, $"Failed to despawn NPC {UnitId}:{SpawnerId}:{npc?.ObjId}.");
                }
            }
            // Сброс флага после завершения деспауна
            IsDespawnScheduled = false;
        }
    }

    public void SetSpawnScheduled(bool value)
    {
        IsSpawnScheduled = value;
    }

    /// <summary>
    /// Spawns NPCs.
    /// </summary>
    public void DoSpawn()
    {
        if (EditorRemoved)
            return; // removed in the world editor

        // Check if template exists
        if (Template == null)
        {
            Logger.Error($"[Spawn] Can't spawn npc {UnitId} from spawnerId {Id} - Template is null");
            return;
        }
        // Population limit. For a zone placement (ArcheageZones <c>SpawnPopulation</c>) a dead unit frees its
        // slot at once, so corpses must not count — otherwise a placement whose units were killed refuses to
        // spawn while every call still looks like "max population reached" and the slot is re-announced forever.
        // Legacy json spawners keep counting tracked entries: there a corpse deliberately blocks the respawn
        // until it is removed (HasCorpse()).
        var populationCount = ZonePopulationManaged ? LivePopulationCount : CurrentSpawnCount;
        if (populationCount >= Template.MaxPopulation)
        {
            //Logger.Debug($"[Spawn] SpawnerId={SpawnerId} reached max population ({populationCount}/{Template.MaxPopulation})");
            return;
        }

        if (Template.SuspendSpawnCount > 0 && populationCount >= Template.SuspendSpawnCount)
        {
            //Logger.Debug($"[Spawn] SpawnerId={SpawnerId} reached suspend limit ({populationCount}/{Template.SuspendSpawnCount})");
            return;
        }

        // Checks if there are NPCs to spawn
        if (SpawnableNpcs == null || SpawnableNpcs.Count == 0)
        {
            Logger.Warn($"[Spawn] No spawnable NPCs available for SpawnerId={SpawnerId}");
            return;
        }

        Logger.Debug($"[Spawn] Starting spawn process for SpawnerId={SpawnerId}, UnitId={UnitId}, Template={Template.Id}");

        // List to store spawned NPCs
        var spawnedNpcs = new List<Npc>();

        // Iterates through all NPC templates
        foreach (var npcTemplate in SpawnableNpcs)
        {
            try
            {
                if (npcTemplate == null)
                {
                    Logger.Warn($"[Spawn] NPC template is null in SpawnerId={SpawnerId}");
                    continue;
                }

                //Logger.Debug($"[Spawn] Attempting to spawn NPC template {npcTemplate.SpawnerId}:{npcTemplate.MemberId} for SpawnerId={SpawnerId}");

                // Спавним NPC по шаблону. Замок спавнера здесь не держим: создание юнита уходит в NpcManager.Create
                // (AI, сеть) и может ждать чужие замки — а его ждёт, например, тик AI, убивая НПС этого же размещения.
                // Список пополняем коротким замком ниже.
                var spawned = npcTemplate.Spawn(this);
                if (spawned == null || spawned.Count == 0)
                {
                    Logger.Warn($"[Spawn] Failed to spawn NPC from template {npcTemplate.SpawnerId}:{npcTemplate.MemberId} for SpawnerId={SpawnerId}");
                    continue;
                }

                //Logger.Debug($"[Spawn] Successfully spawned {spawned.Count} NPCs from template {npcTemplate.SpawnerId}:{npcTemplate.MemberId}");

                // Adds the spawned NPCs to the list
                lock (_spawnLock)
                {
                    spawnedNpcs.AddRange(spawned);
                    foreach (var npc in spawned)
                    {
                        AddNpcToSpawned(npc.Spawner.SpawnerId, npc);
                        //Logger.Debug($"[Spawn] Added NPC {npc.ObjId} to SpawnedNpcs for SpawnerId={npc.Spawner.SpawnerId}");
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.Error(ex, $"[Spawn] Failed to spawn NPC from template {npcTemplate?.SpawnerId}:{npcTemplate?.MemberId} for SpawnerId={SpawnerId}");
            }
        }

        // Checks if any NPCs were spawned
        if (spawnedNpcs.Count == 0)
        {
            Logger.Error($"[Spawn] Failed to spawn any NPCs for {UnitId}:{SpawnerId}");
            return;
        }

        //Logger.Info($"[Spawn] Successfully spawned {spawnedNpcs.Count} NPCs from SpawnerId={UnitId}:{SpawnerId}");

        // Update spawn count
        DecrementCount(spawnedNpcs);
        //Logger.Debug($"[Spawn] Updated spawn count for SpawnerId={SpawnerId}, Current count={CurrentSpawnCount}");
    }

    /// <summary>
    /// Schedules NPC spawning based on schedule status and optional time window.
    /// </summary>
    public bool IsSpawningScheduleEnabled()
    {
        if (Template == null)
        {
            Logger.Warn($"[Spawn] Can't spawn NPC {SpawnerId}:{UnitId} (index={Id}) — template is null.");
            return false;
        }

        IsSpawnScheduled = false;

        // Нет менеджера расписаний (тест без хоста, ранний старт) — расписания пусты: остаётся окно времени спавна.
        if (!GameScheduleManager.TryGetInstance(out var schedules))
        {
            if (!IsWithinSpawnTime())
                return false;
            RespawnDenied = true;
            IsSpawnScheduled = true;
            return true;
        }

        var scheduleStatus = schedules.GetPeriodStatusNpc((int)SpawnerId);
        switch (scheduleStatus)
        {
            case GameScheduleManager.PeriodStatus.InProgress:
                //Logger.Debug($"[Spawn] NPC {npcId} has active schedule — spawning enabled.");
                RespawnDenied = true;
                IsSpawnScheduled = true;
                return true;

            case GameScheduleManager.PeriodStatus.NotFound:
                //Logger.Debug($"[Spawn] No schedule found for NPC {npcId}. Falling back to time window.");
                break; // Переход к проверке времени

            case GameScheduleManager.PeriodStatus.NotStarted:
                //Logger.Debug($"[Spawn] Schedule not started for NPC {npcId}.");
                return false;

            case GameScheduleManager.PeriodStatus.Ended:
                //Logger.Debug($"[Spawn] Schedule ended for NPC {npcId}.");
                return false;

            default:
                Logger.Debug($"[Spawn] Unknown schedule status '{scheduleStatus}' for NPC {SpawnerId}.");
                return false;
        }

        // Если расписания нет — проверим, задано ли время появления
        if (IsWithinSpawnTime())
        {
            //Logger.Debug($"[Spawn] NPC {npcId} is within spawn time window — spawning enabled.");
            RespawnDenied = true;
            IsSpawnScheduled = true;
            return true;
        }

        //Logger.Debug($"[Spawn] NPC {npcId} not in spawn time window.");
        return false;
    }

    /// <summary>
    /// Checks if the current time is between NPC spawn start and end time.
    /// </summary>
    private bool IsWithinSpawnTime()
    {
        if (Template.StartTime > 0.0f || Template.EndTime > 0.0f)
        {
            var curTime = TimeManager.Instance.GetTime;
            var startTime = TimeSpan.FromHours(Template.StartTime);
            var endTime = TimeSpan.FromHours(Template.EndTime);
            var currentTime = TimeSpan.FromHours(curTime);

            var result = IsTimeBetween(currentTime, startTime, endTime);
            //Logger.Debug($"[TimeCheck] NPC {Template.Id} checking time window: now={currentTime}, start={startTime}, end={endTime}, inside={result}");
            return result;
        }

        //Logger.Debug($"[TimeCheck] NPC {Template.Id} has no time window defined.");
        return true; // было false, но не совсем корректно, т.к. надо спавнить, если не в расписании
    }

    /// <summary>
    /// Checks if NPCs under the given spawner should remain spawned based on time or schedule.
    /// </summary>
    private bool IsDespawningScheduleEnabled(uint spawnerId)
    {
        if (!SpawnedNpcs.TryGetValue(spawnerId, out var npcs))
            return false;

        foreach (var npc in npcs)
        {
            if (IsWithinDespawnTime(npc))
            {
                //Logger.Debug($"[Despawn] NPC {npc.ObjId} not in allowed time window — stays.");
                return true;
            }

            if (IsNpcInTimeWindow(npc))
            {
                //Logger.Debug($"[Despawn] NPC {npc.ObjId} is within active schedule — stays.");
                return true;
            }
        }

        //Logger.Debug($"[Despawn] All NPCs under Spawner {spawnerId} are outside of time/schedule — despawn allowed.");
        return false;
    }

    private static bool IsWithinDespawnTime(Npc npc)
    {
        var template = npc.Spawner?.Template;
        if (template == null)
            return false;

        var currentTime = TimeSpan.FromHours(TimeManager.Instance.GetTime);

        // Outside the authored spawn window.
        if (template.StartTime > 0.0f || template.EndTime > 0.0f)
        {
            var startTime = TimeSpan.FromHours(template.StartTime);
            var endTime = TimeSpan.FromHours(template.EndTime);
            if (!IsTimeBetween(currentTime, startTime, endTime))
                return true;
        }

        // Author-level destroy window (ArcheageZones SpawnerTemplate.DestroyedAt): the scheduled
        // population is removed between the destroy hour and the next window opening.
        if (template.DestroyTime > 0.0f && template.StartTime != template.EndTime &&
            IsTimeBetween(currentTime, TimeSpan.FromHours(template.DestroyTime),
                TimeSpan.FromHours(template.StartTime)))
            return true;

        return false;
    }

    private static bool IsNpcInTimeWindow(Npc npc)
    {
        var status = GameScheduleManager.Instance.GetPeriodStatusNpc((int)npc.Spawner.Template.Id);

        switch (status)
        {
            case GameScheduleManager.PeriodStatus.InProgress:
                return true;

            case GameScheduleManager.PeriodStatus.NotFound:
            case GameScheduleManager.PeriodStatus.NotStarted:
            case GameScheduleManager.PeriodStatus.Ended:
                return false;

            default:
                Logger.Warn($"[Schedule] Unknown schedule status '{status}' for NPC {npc.ObjId}. Assuming not in progress.");
                return false;
        }
    }

    /// <summary>
    /// Checks if the current time is between startTime and endTime, including wrapping over midnight.
    /// </summary>
    public static bool IsTimeBetween(TimeSpan currentTime, TimeSpan startTime, TimeSpan endTime)
    {
        if (startTime <= endTime)
        {
            var result = currentTime >= startTime && currentTime <= endTime;
            //Logger.Debug($"[TimeCheck] {currentTime} inside range {startTime}-{endTime}? {result}");
            return result;
        }

        var resultWrapped = currentTime >= startTime || currentTime <= endTime;
        //Logger.Debug($"[TimeCheck] {currentTime} inside wrapped range {startTime}-{endTime}? {resultWrapped}");
        return resultWrapped;
    }

    /// <summary>
    /// Spawns NPCs for an event.
    /// </summary>
    public void DoEventSpawn()
    {
        if (Template == null)
        {
            Logger.Error("Can't spawn npc {0} from spawnerId {1}", UnitId, Id);
            return;
        }

        if (CurrentSpawnCount >= Template.MaxPopulation)
            return;

        if (Template.SuspendSpawnCount > 0 && CurrentSpawnCount > Template.SuspendSpawnCount)
            return;

        var n = new List<Npc>();
        var nsnTask = Template.Npcs.FirstOrDefault(nsn => nsn.MemberId == UnitId);
        if (nsnTask != null)
        {
            n = nsnTask.Spawn(this);
        }

        try
        {
            foreach (var npc in n)
            {
                AddNpcToSpawned(SpawnerId, npc);
            }
        }
        catch (Exception)
        {
            Logger.Error("Can't spawn npc {0} from spawnerId {1}", UnitId, Template.Id);
        }

        if (n.Count == 0)
        {
            Logger.Error("Can't spawn npc {0} from spawnerId {1}", UnitId, Template.Id);
            return;
        }

        DecrementCount(n);
    }

    private void DecrementCount(List<Npc> n)
    {
        lock (_spawnLock)
        {
            if (_scheduledCount > 0)
                Interlocked.Add(ref _scheduledCount, -n.Count);
        }
    }

    private void IncrementCount(bool respawn = false)
    {
        lock (_spawnLock)
        {
            if (respawn)
            {
                _ = Interlocked.Increment(ref _scheduledCount);
                if (_scheduledCount < 0)
                {
                    Interlocked.Exchange(ref _scheduledCount, 0);
                }
            }
        }
    }

    /// <summary>
    /// Spawns a random NPC, with optional ownerId (used with target_my_npc flag)
    /// </summary>
    public Npc DoRandomSpawn(uint spawnerId, uint ownerId = 0)
    {
        // Get the NPC spawner template
        var template = NpcGameData.Instance.GetNpcSpawnerTemplate(spawnerId);
        if (template?.Npcs == null || template.Npcs.Count == 0)
        {
            Logger.Warn($"No NPC templates available for spawner {spawnerId}.");
            return null;
        }
        // Select a random NPC template from the template.Npcs
        var npcTemplate = template.Npcs.RandomElementByWeight(x => x.Weight);
        if (npcTemplate == null)
        {
            Logger.Warn($"Random template returned null on the NPC selection for spawner {spawnerId}.");
            return null;
        }

        try
        {
            // Spawns the NPC. NpcSpawnerNpc.Spawn creates each unit itself, so pre-creating one
            // here only leaked an object id (the second one was the real spawn).
            var spawned = npcTemplate.Spawn(this, ownerId);
            if (spawned == null || spawned.Count == 0)
            {
                Logger.Warn($"No NPCs spawned from template {npcTemplate.SpawnerId}:{npcTemplate.MemberId}");
                return null;
            }
            // SpawnOne already spawned every member of the outcome (a group returns all of them),
            // so track each one and do not call Spawn() a second time on the first.
            var spawnedNpc = spawned[0];
            lock (_spawnLock) // Synchronizes access to the list
            {
                foreach (var member in spawned)
                    AddNpcToSpawned(member.Spawner.SpawnerId, member);
            }

            return spawnedNpc;
        }
        catch (Exception ex)
        {
            Logger.Error(ex, $"Failed to spawn NPC from template {npcTemplate.SpawnerId}:{npcTemplate.MemberId}");
            return null;
        }
    }

    /// <summary>
    /// Spawns NPCs with an effect.
    /// </summary>
    public void DoSpawnEffect(uint spawnerId, SpawnEffect effect, BaseUnit caster, BaseUnit target)
    {
        var template = NpcGameData.Instance.GetNpcSpawnerTemplate(spawnerId);
        if (template?.Npcs == null)
            return;

        var n = new List<Npc>();
        var templateNsnTask2 = template.Npcs.FirstOrDefault(nsn => nsn != null && nsn.MemberId == UnitId);
        if (templateNsnTask2 != null)
        {
            n = templateNsnTask2.Spawn(this);
        }

        try
        {
            if (n == null) return;

            foreach (var npc in n)
            {
                if (npc.Spawner != null)
                {
                    npc.Spawner.RespawnTime = 0;
                }

                if (effect.UseSummonerFaction)
                {
                    npc.Faction = target is Npc ? target.Faction : caster.Faction;
                }

                if (effect.UseSummonerAggroTarget && !effect.UseSummonerFaction)
                {
                    if (target is Npc)
                    {
                        npc.Ai.Owner.AddUnitAggro(AggroKind.Damage, (Unit)target, 1);
                    }
                    else
                    {
                        npc.Ai.Owner.AddUnitAggro(AggroKind.Damage, (Unit)caster, 1);
                    }

                    npc.Ai.OnAggroTargetChanged();
                }

                if (effect.LifeTime > 0)
                {
                    TaskManager.Instance.Schedule(new NpcSpawnerDoDespawnTask(npc), TimeSpan.FromSeconds(effect.LifeTime));
                }
            }
        }
        catch (Exception)
        {
            Logger.Error("Can't spawn npc {0} from spawner {1}", UnitId, template.Id);
            return;
        }

        if (n.Count == 0)
        {
            Logger.Error("Can't spawn npc {0} from spawner {1}", UnitId, template.Id);
            return;
        }

        foreach (var npc in n)
        {
            AddNpcToSpawned(SpawnerId, npc);
        }

        if (_scheduledCount > 0)
        {
            Interlocked.Add(ref _scheduledCount, -n.Count);
        }
    }

    private void AddNpcToSpawned(uint key, Npc newNpc)
    {
        if (newNpc == null)
        {
            Logger.Warn("Attempted to add a null NPC to SpawnedNpcs.");
            return;
        }

        SpawnedNpcs.AddOrUpdate(
            key,
            k =>
            {
                var newNpcList = new List<Npc> { newNpc };
                //Logger.Debug($"Created new NPC list for key {k} and added NPC {newNpc.ObjId}.");
                return newNpcList;
            },
            (k, existingNpcList) =>
            {
                lock (existingNpcList)
                {
                    existingNpcList.Add(newNpc);
                    //Logger.Debug($"Added NPC {newNpc.ObjId} to existing list for key {k}.");
                    return existingNpcList;
                }
            }
        );
    }

    public static T Clone<T>(T obj)
    {
        var inst = obj.GetType().GetMethod("MemberwiseClone", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

        return (T)inst?.Invoke(obj, null);
    }
}
