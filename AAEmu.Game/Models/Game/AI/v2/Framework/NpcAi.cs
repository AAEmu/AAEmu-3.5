using System.Numerics;
using AAEmu.Game.Core.Managers;
using AAEmu.Game.Core.Managers.World;
using AAEmu.Game.Models.Game.AI;
using AAEmu.Game.Models.Game.AI.AStar;
using AAEmu.Game.Models.Game.AI.Utils;
using AAEmu.Game.Models.Game.AI.v2.Behaviors.Common;
using AAEmu.Game.Models.Game.AI.v2.Controls;
using AAEmu.Game.Models.Game.AI.v2.Params;
using AAEmu.Game.Models.Game.NPChar;
using AAEmu.Game.Models.Game.Units;
using AAEmu.Game.Models.StaticValues;

using NLog;

namespace AAEmu.Game.Models.Game.AI.v2.Framework;

/// <summary>
/// This is the basics of a unit's AI: The state machine. It also carries data about which unit owns it
/// </summary>
public abstract class NpcAi
{
    private static Logger Logger { get; } = LogManager.GetCurrentClassLogger();

    // Test
    public bool ShouldTick { get; set; }
    public bool AlreadyTargeted { get; set; }

    public Npc Owner { get; set; }
    public Vector3 IdlePosition { get; set; }
    public Vector3 HomePosition { get; set; }
    public AiParams Param { get; set; }
    public PathNode PathNode { get; set; }

    /// <summary>Идёт ли сейчас сближение в бою (для гистерезиса дистанции и ChaseReplan).</summary>
    public bool CombatApproachMoving { get; set; }

    /// <summary>Время последнего <see cref="NPChar.Npc.FindPath"/> в погоне.</summary>
    public DateTime LastChasePlanUtc { get; set; } = DateTime.MinValue;

    /// <summary>Цель, к которой строился последний боевой маршрут.</summary>
    public Vector3 LastChasePlanTarget { get; set; }

    private readonly Dictionary<BehaviorKind, Behavior> _behaviors;
    private readonly Dictionary<Behavior, List<Transition>> _transitions;
    private Behavior _currentBehavior;
    private Behavior _defaultBehavior;
    public DateTime _nextAlertCheckTime = DateTime.MinValue;
    public DateTime _alertEndTime = DateTime.MinValue;

    #region ai_commands
    /// <summary>
    /// A list of AiCommands that should take priority over any other behavior
    /// </summary>
    public Queue<AiCommands> AiCommandsQueue { get; set; } = new();

    /// <summary>
    /// Currently executing command
    /// </summary>
    public AiCommands AiCurrentCommand { get; set; }

    /// <summary>
    /// Time that AiCurrentCommand started
    /// </summary>
    public DateTime AiCurrentCommandStartTime { get; set; } = DateTime.MinValue;
    public TimeSpan AiCurrentCommandRunTime { get; set; } = TimeSpan.Zero;
    #endregion ai_commands

    public AiPathHandler PathHandler { get; set; }

    public Unit AiFollowUnitObj { get; set; }

    // Persistent arguments for AiCommands queue
    public string AiFileName { get; set; } = string.Empty;
    public string AiFileName2 { get; set; } = string.Empty;
    public uint AiSkillId { get; set; }
    public uint AiTimeOut { get; set; }

    protected NpcAi()
    {
        _behaviors = [];
        _transitions = [];
        PathNode = new PathNode();
        PathHandler = new AiPathHandler(this);
    }

    public void Start()
    {
        Build();
        CheckValid();
        // GoToSpawn();
    }

    protected abstract void Build();

    private void CheckValid()
    {
        foreach (var transition in _transitions.Values.SelectMany(transitions =>
                     transitions.Where(transition => !_behaviors.ContainsKey(transition.Kind))))
        {
            Logger.Error($"Transition is invalid. Type {transition.Kind.GetType().Name} missing, while used in transition on {transition.On}");
        }
    }

    protected Behavior AddBehavior(BehaviorKind kind, Behavior behavior)
    {
        behavior.Ai = this;
        _behaviors.Add(kind, behavior);
        return behavior;
    }

    public Behavior GetCurrentBehavior()
    {
        return _currentBehavior;
    }

    private Behavior GetBehavior(BehaviorKind kind)
    {
        return _behaviors.GetValueOrDefault(kind);
    }

    private void SetCurrentBehavior(Behavior behavior)
    {
        // Skip if behavior is already active
        if (ReferenceEquals(_currentBehavior, behavior))
            return;

        Logger.Trace($"Npc {Owner.TemplateId}:{Owner.ObjId} leaving behavior {_currentBehavior?.GetType().Name ?? "none"}, Entering behavior {behavior?.GetType().Name ?? "none"}");
        _currentBehavior?.Exit();
        _currentBehavior = behavior;
        StopCastingOnMovementBehavior(behavior);
        _currentBehavior?.Enter();
    }

    /// <summary>
    /// Натив прерывает кастование юнита, когда тот переходит в поведение движения (разговор, следование за
    /// юнитом или путём, набор команд, покой): каст идёт в сторону, а не в сторону цели.
    /// </summary>
    /// <remarks>
    /// Порог из правил зонного хоста (<c>AAEMU_ZONE_AI_STOP_CASTING=0</c> отключает). Боевые поведения и
    /// «умирание» кастование не прерывают: там оно и нужно.
    /// </remarks>
    private void StopCastingOnMovementBehavior(Behavior behavior)
    {
        if (!AppConfiguration.Instance.World.AiStopCasting)
            return;
        if (behavior is not (TalkBehavior or FollowUnitBehavior or FollowPathBehavior or RunCommandSetBehavior or IdleBehavior))
            return;
        if (Owner.ActiveSkillController == null && Owner.SkillTask == null)
            return;
        // InterruptSkills() ends the cast and tells the client (SCCastingStopped + SCSkillEnded), so the cast bar
        // of the NPC drops with it.
        Owner.InterruptSkills();
    }

    protected void SetCurrentBehavior(BehaviorKind kind)
    {
        if (!_behaviors.TryGetValue(kind, out var value))
        {
            Logger.Trace(
$"Trying to set Npc {Owner.TemplateId}:{Owner.ObjId} current behavior, but it is not valid. Missing behavior: {kind}");
            return;
        }

        Logger.Trace($"Set Npc {Owner.TemplateId}:{Owner.ObjId} current behavior: {kind}");
        SetCurrentBehavior(value);
    }

    public Behavior AddTransition(Behavior source, Transition target)
    {
        if (!_transitions.ContainsKey(source))
            _transitions.Add(source, []);
        _transitions[source].Add(target);
        return source;
    }

    public void Tick(TimeSpan delta)
    {
        /*if ((!Owner?.Region?.IsEmpty() ?? false)
            || (Owner?.Region?.AreNeighborsEmpty() ?? false))*/
        if (HasPersistentAi() || (Owner?.Region?.HasPlayerActivity() ?? false))
        {
            _currentBehavior?.Tick(delta);

            // If aggro table is populated, check if current aggro targets need to be cleared
            if (Owner?.AggroTable.Count <= 0)
            {
                if (Owner.IsDead || GetCurrentBehavior() is DeadBehavior)
                    return;

                OnNoAggroTarget();
                return;
            }

            if (Owner != null)
            {
                var toRemove = new List<Unit>();
                foreach (var (_, aggro) in Owner.AggroTable)
                    if (aggro.Owner.Buffs.CheckBuffTag((uint)TagsEnum.NoFight) ||
                        aggro.Owner.Buffs.CheckBuffTag((uint)TagsEnum.Returning) ||
                        !Owner.CanAttack(aggro.Owner))
                        toRemove.Add(aggro.Owner);

                if (toRemove.Count <= 0)
                    return;

                foreach (var unitToRemove in toRemove)
                    Owner.ClearAggroOfUnit(unitToRemove);
            }
        }
    }

    private bool HasPersistentAi()
    {
        return PathHandler.AiPathPoints.Count > 0 ||
               PathHandler.AiPathPointsRemaining.Count > 0 ||
               AiFollowUnitObj != null ||
               AiCommandsQueue.Count > 0;
    }

    private void Transition(TransitionEvent on)
    {
        if (_currentBehavior == null) return;
        if (!_transitions.TryGetValue(_currentBehavior, out var transitionList)) return;
        var transition = transitionList.SingleOrDefault(t => t.On == on);
        if (transition == null) return;
        var newBehavior = GetBehavior(transition.Kind);
        SetCurrentBehavior(newBehavior);
    }

    #region Events

    public void OnNoAggroTarget()
    {
        Transition(TransitionEvent.OnNoAggroTarget);
    }

    public void OnAggroTargetChanged()
    {
        Transition(TransitionEvent.OnAggroTargetChanged);
    }

    #endregion

    /// <summary>
    /// These appear to be ways to force a state change, ignoring existing transitions. 
    /// </summary>

    #region Go to X

    public virtual void GoToSpawn()
    {
        SetCurrentBehavior(BehaviorKind.Spawning);
    }

    public virtual void GoToIdle()
    {
        SetCurrentBehavior(BehaviorKind.Idle);
    }

    public virtual void GoToRunCommandSet()
    {
        SetCurrentBehavior(BehaviorKind.RunCommandSet);
    }

    public virtual void GoToTalk()
    {
        SetCurrentBehavior(BehaviorKind.Talk);
    }

    public virtual void GoToAlert()
    {
        SetCurrentBehavior(BehaviorKind.Alert);
    }

    public virtual void GoToCombat()
    {
        SetCurrentBehavior(BehaviorKind.Attack);
    }

    public virtual void GoToFollowPath()
    {
        SetCurrentBehavior(BehaviorKind.FollowPath);
    }

    public virtual void GoToFollowUnit()
    {
        SetCurrentBehavior(BehaviorKind.FollowUnit);
    }

    public virtual void GoToReturn()
    {
        SetCurrentBehavior(BehaviorKind.ReturnState);
    }

    public virtual void GoToDead()
    {
        SetCurrentBehavior(BehaviorKind.Dead);
    }

    public virtual void GoToDespawn()
    {
        SetCurrentBehavior(BehaviorKind.Despawning);
    }

    public virtual void GoToDefaultBehavior()
    {
        if (PathHandler.HasPathMovementData() && PathWalkerRules.ShouldEnterFollowPath(Owner))
        {
            GoToFollowPath();
            return;
        }

        if (_defaultBehavior != null)
            SetCurrentBehavior(_defaultBehavior);
    }

    #endregion

    /// <summary>
    /// Adds a list of AI commands to the execution Queue and goes to the RunCommandSet behavior if there are items in the queue
    /// </summary>
    /// <param name="aiCommandsList">List of commands</param>
    /// <param name="addOnly">If true, will not go to the RunCommandSet behavior</param>
    public void EnqueueAiCommands(IEnumerable<AiCommands> aiCommandsList, bool addOnly = false)
    {
        foreach (var aiCommand in aiCommandsList)
            AiCommandsQueue.Enqueue(aiCommand);
        if (addOnly)
            return;
        if (AiCommandsQueue.Count > 0)
            GoToRunCommandSet();
    }

    public virtual void GoToDummy()
    {
        SetCurrentBehavior(BehaviorKind.Dummy);
    }

    public Dictionary<BehaviorKind, Behavior> GetAiBehaviorList()
    {
        return _behaviors;
    }

    public void SetDefaultBehavior(Behavior behavior)
    {
        _defaultBehavior = behavior;
    }

    /// <summary>Designer <c>npc.xml</c>; optional legacy <c>Data/Path/*.path</c> when <c>AAEMU_LEGACY_DISK_PATH=1</c>.</summary>
    public bool TryLoadFollowPath(NpcSpawner spawner) =>
        TryLoadDesignerPath(spawner.FollowPath, false)
        || (PathFollowRules.AllowsLegacyDiskPath(spawner.FollowPath)
            && LoadLegacyAiPathPoints(spawner.FollowPath, false));

    /// <summary>Re-load spawner follow path when designer or legacy load failed at spawn.</summary>
    public bool EnsureFollowPathLoaded()
    {
        if (PathHandler.HasPathMovementData())
            return true;
        var spawner = Owner?.Spawner;
        if (spawner == null || string.IsNullOrWhiteSpace(spawner.FollowPath))
            return false;
        if (!TryLoadFollowPath(spawner))
            return false;
        if (PathFollowRules.ShouldMirrorPathInSimulation(spawner.FollowPath))
            Owner.Simulation?.SyncFromAiPath(this, spawner.FollowPath);
        return true;
    }

    public bool LoadAiPathPoints(string aiPathFileName, bool addToQueueOnly) =>
        TryLoadDesignerPath(aiPathFileName, addToQueueOnly)
        || (PathFollowRules.AllowsLegacyDiskPath(aiPathFileName)
            && LoadLegacyAiPathPoints(aiPathFileName, addToQueueOnly));

    private bool TryLoadDesignerPath(string pathName, bool addToQueueOnly)
    {
        if (Owner == null || string.IsNullOrWhiteSpace(pathName))
            return false;

        var spawner = Owner.Spawner;
        var world = spawner?.ParentWorld ?? Owner.ParentWorld;
        if (world?.Template == null)
            return false;

        float worldX;
        float worldY;
        float worldZ;
        uint zoneKey;
        var pointNo = 0;
        if (spawner != null)
        {
            worldX = spawner.Position.X;
            worldY = spawner.Position.Y;
            worldZ = spawner.Position.Z;
            zoneKey = spawner.Position.ZoneId;
            if (string.Equals(pathName, spawner.FollowPath, StringComparison.OrdinalIgnoreCase))
                pointNo = spawner.PathPointNo;
        }
        else
        {
            var pos = Owner.Transform.World.Position;
            worldX = pos.X;
            worldY = pos.Y;
            worldZ = pos.Z;
            zoneKey = WorldManager.Instance.GetZoneId(world.Template, worldX, worldY);
        }

        var lookupZone = zoneKey;
        if (PathFollowRules.TryParseZoneKeyFromPathName(pathName, out var pathZone))
            lookupZone = pathZone;

        if (lookupZone == 0)
            return false;

        AiPathsManager.Instance.EnsureDesignerZoneLoaded(world.Template.Name, lookupZone);

        var originX = 0f;
        var originY = 0f;
        if (world.Template.XmlWorldZones?.TryGetValue(lookupZone, out var zone) == true)
        {
            originX = zone.OriginX * 1024f;
            originY = zone.OriginY * 1024f;
        }

        Vector3 spawnLocal;
        if (spawner is { HasDesignerPlacementFrame: true })
        {
            // Z берём фактическую высоту спавна (после settle), а не сырую точку .g: для летающих НПС
            // это стартовая высота полёта, с которой должны совпадать точки маршрута.
            spawnLocal = new Vector3(
                spawner.PlacementAnchorLocal.X,
                spawner.PlacementAnchorLocal.Y,
                spawner.Position.Z);
        }
        else
            spawnLocal = new Vector3(worldX - originX, worldY - originY, worldZ);

        return LoadDesignerPathPoints(world.Template.Name, lookupZone, originX, originY, pathName, spawnLocal, pointNo,
            addToQueueOnly);
    }

    private bool LoadLegacyAiPathPoints(string aiPathFileName, bool addToQueueOnly)
    {
        var points = AiPathsManager.Instance.LoadAiPathPoints(aiPathFileName);
        if (points.Count <= 0)
            return false;

        if (Owner != null)
        {
            for (var i = 0; i < points.Count; i++)
            {
                var point = points[i];
                if (point.Position == Vector3.Zero)
                    continue;
                points[i] = new Controls.AiPathPoint
                {
                    Position = AiUtils.SnapPathPoint(this, point.Position),
                    Action = point.Action,
                    Param = point.Param
                };
            }
        }

        if (!addToQueueOnly)
        {
            PathHandler.AiPathPoints.Clear();
            PathHandler.AiPathLooping = true;
            PathHandler.AiPathSpeed = 1f;
            PathHandler.AiPathActorFlags = 4;
            PathHandler.AiPathPoints.AddRange(points);
            PublishPathToSimulation(aiPathFileName);
        }
        else
        {
            foreach (var point in points)
            {
                PathHandler.AiPathPointsRemaining.Enqueue(point);
            }
        }

        return true;
    }

    /// <summary>Patrol from <c>level_design/zone/{zoneKey}/editor/npc.xml</c> (spawn-local layout + zone origin).</summary>
    public bool LoadDesignerPathPoints(string worldName, uint zoneKey, float zoneOriginWorldX, float zoneOriginWorldY,
        string pathName, Vector3 spawnLocal, int pointNo, bool addToQueueOnly)
    {
        IReadOnlyCollection<uint>? searchZones = Owner?.ParentWorld?.Template?.XmlWorldZones is { } zones
            ? [.. zones.Keys]
            : null;
        if (!AiPathsManager.Instance.TryLoadDesignerPathPoints(worldName, zoneKey, pathName, spawnLocal, pointNo,
                out var points, out var speed, out var loops, out var resolvedZoneKey, searchZones))
            return false;

        if (Owner?.ParentWorld?.Template?.XmlWorldZones?.TryGetValue(resolvedZoneKey, out var pathZone) == true)
        {
            zoneOriginWorldX = pathZone.OriginX * 1024f;
            zoneOriginWorldY = pathZone.OriginY * 1024f;
        }

        PathHandler.AiPathSpeed = speed > 0f ? speed : 1f;
        if (Owner != null && PathWalkerRules.WalksGroupPlacementPath(Owner))
            PathHandler.AiPathSpeed *= PathWalkerRules.CruiseFactor;
        PathHandler.AiPathActorFlags = speed < 1f ? (byte)5 : (byte)4;
        for (var i = 0; i < points.Count; i++)
        {
            var point = points[i];
            points[i] = new Controls.AiPathPoint
            {
                Position = new System.Numerics.Vector3(
                    point.Position.X + zoneOriginWorldX,
                    point.Position.Y + zoneOriginWorldY,
                    point.Position.Z),
                Action = point.Action,
                Param = point.Param
            };
        }

        if (Owner != null)
        {
            for (var i = 0; i < points.Count; i++)
            {
                var point = points[i];
                if (point.Position == System.Numerics.Vector3.Zero)
                    continue;
                points[i] = new Controls.AiPathPoint
                {
                    Position = AiUtils.SnapPathPoint(this, point.Position),
                    Action = point.Action,
                    Param = point.Param
                };
            }

            if (!addToQueueOnly)
                points = PathFollowRules.TrimLookAhead(points, Owner.Transform.World.Position);
        }

        if (!addToQueueOnly)
        {
            PathHandler.AiPathPoints.Clear();
            PathHandler.AiPathLooping = loops;
            PathHandler.AiPathPoints.AddRange(points);
            PublishPathToSimulation(pathName);
        }
        else
        {
            foreach (var point in points)
                PathHandler.AiPathPointsRemaining.Enqueue(point);
        }

        return true;
    }

    private void PublishPathToSimulation(string pathKey)
    {
        if (!PathFollowRules.ShouldMirrorPathInSimulation(pathKey))
            return;
        if (Owner?.Simulation is { } sim)
            sim.SyncFromAiPath(this, pathKey);
    }

    public bool DoFollowDefaultNearestNpc()
    {
        if (Owner.Spawner?.FollowNpc > 0)
        {
            return DoFollowNearestNpc(Owner.Spawner.FollowNpc, 100f);
        }
        return false;
    }

    public bool DoFollowNearestNpc(uint followNpc, float maxRange)
    {
        var nearbyNpcs = WorldManager.GetAround<Npc>(Owner, maxRange, true).ToList();
        Npc nearestNpc = null;
        var closestDistance = maxRange;
        foreach (var n in nearbyNpcs)
        {
            if (n.TemplateId != followNpc)
                continue;
            var dist = n.GetDistanceTo(Owner);
            if (dist < closestDistance)
            {
                closestDistance = dist;
                nearestNpc = n;
            }
        }

        if (nearestNpc != null)
        {
            AiFollowUnitObj = nearestNpc;
            GoToFollowUnit();
            return true;
        }

        return false;
    }

    public double GetRealMovementSpeed(double baseMoveSpeed)
    {
        var speedMul = Owner.CalculateWithBonuses(0, UnitAttribute.MoveSpeedMul) / 1000.0 + 1.0;
        if (Math.Abs(speedMul - 1.0) > double.Epsilon)
            baseMoveSpeed *= speedMul;

        return baseMoveSpeed;
    }

    public byte GetRealMovementFlags(double moveSpeed)
    {
        // 3 = Stand still
        // 4 = Run
        // 5 = Walk
        return (byte)(moveSpeed < 0.1 ? 3 : moveSpeed < 2.0 ? 5 : 4);
    }
}
