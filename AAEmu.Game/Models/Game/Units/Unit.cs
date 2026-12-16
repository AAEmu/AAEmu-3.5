using System.Collections.Concurrent;
using System.Numerics;

using AAEmu.Commons.Network;
using AAEmu.Game.Core.Managers;
using AAEmu.Game.Core.Managers.World;
using AAEmu.Game.Core.Network.Connections;
using AAEmu.Game.Core.Network.Game;
using AAEmu.Game.Core.Packets.G2C;
using AAEmu.Game.GameData;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.Quests.Static;
using AAEmu.Game.Models.Game.Expeditions;
using AAEmu.Game.Models.Game.Gimmicks;
using AAEmu.Game.Models.Game.Items;
using AAEmu.Game.Models.Game.Items.Containers;
using AAEmu.Game.Models.Game.Items.Templates;
using AAEmu.Game.Models.Game.NPChar;
using AAEmu.Game.Models.Game.Skills;
using AAEmu.Game.Models.Game.Skills.Buffs;
using AAEmu.Game.Models.Game.Skills.Plots.Tree;
using AAEmu.Game.Models.Game.Skills.SkillControllers;
using AAEmu.Game.Models.Game.Skills.Static;
using AAEmu.Game.Models.Game.Skills.Templates;
using AAEmu.Game.Models.Game.Static;
using AAEmu.Game.Models.Game.Units.Route;
using AAEmu.Game.Models.Game.Units.Static;
using AAEmu.Game.Models.Game.World;
using AAEmu.Game.Models.StaticValues;
using AAEmu.Game.Models.Tasks.Skills;
using AAEmu.Game.Utils;
using static AAEmu.Game.Models.Game.Units.Buffs;

namespace AAEmu.Game.Models.Game.Units;

public class Unit : BaseUnit, IUnit
{
    public virtual UnitTypeFlag TypeFlag { get => UnitTypeFlag.None; }
    public virtual BaseUnitType BaseUnitType { get; set; } = BaseUnitType.Invalid;

    [ThreadStatic]
    private static bool s_resolvingReflection;

    public virtual UnitEvents Events { get; }
    public uint ModelId { get; set; }
    public SkillController ActiveSkillController { get; set; }

    // Set after a knockback/impulse so AI movement is suppressed until expiry,
    // giving the displacement animation time to play on clients.
    public DateTime? DisplacedUntil { get; set; }

    public override float ModelSize
    {
        get
        {
            return (ModelManager.Instance.GetActorModel(ModelId)?.Radius ?? 0) * Scale;
        }
    }

    public virtual float BaseMoveSpeed
    {
        get
        {
            return 1f;
        }
    }

    public byte Level { get; set; }

    public byte HeirLevel { get; set; } // hierarchy level for 3.0.3.0 или Уровень Наследника
    public uint HeirExp { get; set; } // heirExp add for 3.5.0.3 : uint in 3.5, 4.5, long in 5.7

    public int Hp { get; set; }

    public int HighAbilityRsc { get; set; }
    private int _maxHighAbilityRsc = 400;
    public virtual int MaxHighAbilityRsc
    {
        get => (int)Math.Clamp(CalculateWithBonuses(_maxHighAbilityRsc, UnitAttribute.MaxHighAbilityResource), 0, int.MaxValue);
        set => _maxHighAbilityRsc = value;
    }
    private readonly Lock _highAbilityResourceLock = new();

    public void ChangeHighAbilityResource(int change)
    {
        if (change == 0)
            return;

        lock (_highAbilityResourceLock)
        {
            var next = (int)Math.Clamp((long)HighAbilityRsc + change, 0, Math.Max(0, MaxHighAbilityRsc));
            if (next == HighAbilityRsc)
                return;

            HighAbilityRsc = next;
            BroadcastPacket(new SCUnitPointsPacket(ObjId, Hp, Mp, next), true);
        }
    }

    internal bool TrySpendHighAbilityResource(int amount, out int remaining)
    {
        lock (_highAbilityResourceLock)
        {
            remaining = HighAbilityRsc;
            if (amount <= 0 || remaining < amount)
                return false;

            remaining -= amount;
            HighAbilityRsc = remaining;
            return true;
        }
    }

    internal void BroadcastHighAbilityResource()
    {
        lock (_highAbilityResourceLock)
            BroadcastPacket(new SCUnitPointsPacket(ObjId, Hp, Mp, HighAbilityRsc), true);
    }

    public int Hpp
    {
        get
        {
            if (MaxHp <= 0)
                return 0;
            return Math.Clamp((int)Math.Ceiling(Hp * 100f / MaxHp), 0, 100);
        }
    }

    public DateTime LastCombatActivity { get; set; }

    protected bool _isUnderWater;

    public virtual bool IsUnderWater
    {
        get => _isUnderWater;
        set => _isUnderWater = value;
    }

    /// <summary>
    /// List of values in the range of 0 -> 100
    /// </summary>
    protected List<int> HpTriggerPointsPercent { get; set; } = [];

    #region Attributes

    [UnitAttribute(UnitAttribute.MoveSpeedMul)]
    public virtual float MoveSpeedMul { get => (float)CalculateWithBonuses(1000f, UnitAttribute.MoveSpeedMul) / 1000f; }
    [UnitAttribute(UnitAttribute.GlobalCooldownMul)]
    public virtual float GlobalCooldownMul { get; set; } = 100f;
    [UnitAttribute(UnitAttribute.MaxHealth)]
    public virtual int MaxHp { get; set; }
    [UnitAttribute(UnitAttribute.HealthRegen)]
    public virtual int HpRegen { get; set; }
    [UnitAttribute(UnitAttribute.PersistentHealthRegen)]
    public virtual int PersistentHpRegen { get; set; } = 30;
    public int Mp { get; set; }
    [UnitAttribute(UnitAttribute.MaxMana)]
    public virtual int MaxMp { get; set; }
    [UnitAttribute(UnitAttribute.ManaRegen)]
    public virtual int MpRegen { get; set; }
    [UnitAttribute(UnitAttribute.PersistentManaRegen)]
    public virtual int PersistentMpRegen { get; set; } = 30;
    [UnitAttribute(UnitAttribute.CastingTimeMul)]
    public virtual float CastTimeMul { get; set; } = 1f;
    public virtual float LevelDps { get; set; }
    [UnitAttribute(UnitAttribute.MainhandDps)]
    public virtual int Dps { get; set; }
    [UnitAttribute(UnitAttribute.MeleeDpsInc)]
    public virtual int DpsInc { get; set; }
    [UnitAttribute(UnitAttribute.OffhandDps)]
    public virtual int OffhandDps { get; set; }
    [UnitAttribute(UnitAttribute.RangedDps)]
    public virtual int RangedDps { get; set; }
    [UnitAttribute(UnitAttribute.RangedDpsInc)]
    public virtual int RangedDpsInc { get; set; }
    [UnitAttribute(UnitAttribute.SpellDps)]
    public virtual int MDps { get; set; }
    [UnitAttribute(UnitAttribute.SpellDpsInc)]
    public virtual int MDpsInc { get; set; }
    [UnitAttribute(UnitAttribute.HealDps)]
    public virtual int HDps { get; set; }
    [UnitAttribute(UnitAttribute.HealDpsInc)]
    public virtual int HDpsInc { get; set; }
    [UnitAttribute(UnitAttribute.MeleeAntiMiss)]
    public virtual float MeleeAccuracy { get; set; } = 100f;
    [UnitAttribute(UnitAttribute.MeleeAntiMissMul)]
    public float MeleeAntiMissMul => CalculateNonNegativeMultiplier(UnitAttribute.MeleeAntiMissMul);
    [UnitAttribute(UnitAttribute.MeleeCritical)]
    public virtual float MeleeCritical { get; set; }
    [UnitAttribute(UnitAttribute.MeleeCriticalBonus)]
    public virtual float MeleeCriticalBonus { get; set; }
    [UnitAttribute(UnitAttribute.MeleeCriticalMul)]
    public virtual float MeleeCriticalMul { get; set; } = 1f;
    [UnitAttribute(UnitAttribute.RangedAntiMiss)]
    public virtual float RangedAccuracy { get; set; } = 100f;
    [UnitAttribute(UnitAttribute.RangedAntiMissMul)]
    public float RangedAntiMissMul => CalculateNonNegativeMultiplier(UnitAttribute.RangedAntiMissMul);
    [UnitAttribute(UnitAttribute.RangedCritical)]
    public virtual float RangedCritical { get; set; }
    [UnitAttribute(UnitAttribute.RangedCriticalBonus)]
    public virtual float RangedCriticalBonus { get; set; }
    [UnitAttribute(UnitAttribute.RangedCriticalMul)]
    public virtual float RangedCriticalMul { get; set; } = 1f;
    [UnitAttribute(UnitAttribute.SpellAntiMiss)]
    public virtual float SpellAccuracy { get; set; } = 100f;
    [UnitAttribute(UnitAttribute.SpellAntiMissMul)]
    public float SpellAntiMissMul => CalculateNonNegativeMultiplier(UnitAttribute.SpellAntiMissMul);
    [UnitAttribute(UnitAttribute.SpellCritical)]
    public virtual float SpellCritical { get; set; }
    [UnitAttribute(UnitAttribute.SpellCriticalBonus)]
    public virtual float SpellCriticalBonus { get; set; }
    [UnitAttribute(UnitAttribute.SpellCriticalMul)]
    public virtual float SpellCriticalMul { get; set; } = 1f;
    [UnitAttribute(UnitAttribute.HealCritical)]
    public virtual float HealCritical { get; set; }
    [UnitAttribute(UnitAttribute.HealCriticalBonus)]
    public virtual float HealCriticalBonus { get; set; }
    [UnitAttribute(UnitAttribute.HealCriticalMul)]
    public virtual float HealCriticalMul { get; set; }
    [UnitAttribute(UnitAttribute.Armor)]
    public virtual int Armor { get; set; }
    [UnitAttribute(UnitAttribute.MagicResist)]
    public virtual int MagicResistance { get; set; }
    [UnitAttribute(UnitAttribute.IgnoreArmor)]
    public virtual int DefensePenetration { get; set; }
    [UnitAttribute(UnitAttribute.MagicPenetration)]
    public virtual int MagicPenetration { get; set; }
    [UnitAttribute(UnitAttribute.Dodge)]
    public virtual float DodgeRate { get; set; }
    [UnitAttribute(UnitAttribute.MeleeParry)]
    public virtual float MeleeParryRate { get; set; }
    [UnitAttribute(UnitAttribute.RangedParry)]
    public virtual float RangedParryRate { get; set; }
    [UnitAttribute(UnitAttribute.Block)]
    public virtual float BlockRate { get; set; }
    [UnitAttribute(UnitAttribute.BattleResist)]
    public virtual int BattleResist { get; set; }
    [UnitAttribute(UnitAttribute.BullsEye)]
    public virtual int BullsEye { get; set; }
    [UnitAttribute(UnitAttribute.Flexibility)]
    public virtual int Flexibility { get; set; }
    [UnitAttribute(UnitAttribute.Facets)]
    public virtual int Facets { get; set; }
    [UnitAttribute(UnitAttribute.MeleeDamageMul)]
    public virtual float MeleeDamageMul { get; set; } = 1.0f;
    [UnitAttribute(UnitAttribute.RangedDamageMul)]
    public virtual float RangedDamageMul { get; set; } = 1.0f;
    [UnitAttribute(UnitAttribute.SpellDamageMul)]
    public virtual float SpellDamageMul { get; set; } = 1.0f;

    [UnitAttribute(UnitAttribute.IncomingHealMul)]
    public virtual float IncomingHealMul { get; set; } = 1.0f;
    [UnitAttribute(UnitAttribute.HealMul)]
    public virtual float HealMul { get; set; } = 1.0f;
    [UnitAttribute(UnitAttribute.IncomingDamageMul)]
    public virtual float IncomingDamageMul { get; set; } = 1f;
    [UnitAttribute(UnitAttribute.IncomingMeleeDamageMul)]
    public virtual float IncomingMeleeDamageMul { get; set; } = 1f;
    [UnitAttribute(UnitAttribute.IncomingRangedDamageMul)]
    public virtual float IncomingRangedDamageMul { get; set; } = 1f;
    [UnitAttribute(UnitAttribute.IncomingSpellDamageMul)]
    public virtual float IncomingSpellDamageMul { get; set; } = 1f;
    [UnitAttribute(UnitAttribute.IncomingSiegeDamageMul)]
    public float IncomingSiegeDamageMul => CalculateNonNegativeMultiplier(UnitAttribute.IncomingSiegeDamageMul);
    [UnitAttribute(UnitAttribute.AggroMul)]
    public float AggroMul
    {
        get => (float)CalculateWithBonuses(100d, UnitAttribute.AggroMul);
    }
    [UnitAttribute(UnitAttribute.IncomingAggroMul)]

    #endregion Attributes

    public float IncomingAggroMul
    {
        get => (float)CalculateWithBonuses(100d, UnitAttribute.IncomingAggroMul);
    }
    public BaseUnit CurrentTarget { get; set; }
    public BaseUnit CurrentInteractionObject { get; set; }
    public virtual byte RaceGender => 0;
    public UnitCustomModelParams ModelParams { get; set; } = new();
    public byte ActiveWeapon { get; set; }
    public bool IdleStatus { get; set; }
    public bool ForceAttack { get; set; }
    public bool Invisible { get; set; }
    public uint OwnerId { get; set; }
    private SkillTask _skillTask;
    public SkillTask SkillTask
    {
        get => Volatile.Read(ref _skillTask);
        set => Volatile.Write(ref _skillTask, value);
    }

    internal bool TrySetSkillTask(SkillTask task) =>
        Interlocked.CompareExchange(ref _skillTask, task, null) == null;

    internal bool TryClearSkillTask(SkillTask expected) =>
        ReferenceEquals(Interlocked.CompareExchange(ref _skillTask, null, expected), expected);

    public SkillTask AutoAttackTask { get; set; }
    public DateTime GlobalCooldown { get; set; }
    public bool IsGlobalCooldownDone => GlobalCooldown > DateTime.UtcNow;
    public object GcdLock { get; set; }
    public DateTime SkillLastUsed { get; set; }
    public PlotState ActivePlotState { get; set; }
    private readonly object _bonusLock = new();
    private readonly Dictionary<uint, List<Bonus>> _bonuses = [];
    private readonly Dictionary<uint, List<DynamicBonus>> _dynamicBonuses = [];
    public UnitCooldowns Cooldowns { get; set; }
    public virtual Expedition Expedition { get; set; }

    public bool IsInBattle
    {
        get;
        set
        {
            if (value == field)
                return;
            field = value;
            if (!field)
                BroadcastPacket(new SCCombatClearedPacket(ObjId), true);
        }
    }

    public bool IsInDuel { get; set; }
    public bool IsInPatrol { get; set; } // so as not to run the route a second time
    public int SummarizeDamage { get; set; }
    public bool IsAutoAttack { get; set; }
    public ushort TlId { get; set; }
    public ItemContainer Equipment { get; set; }
    public GameConnection Connection { get; set; }

    /// <summary>
    /// Unit巡逻
    /// Unit patrol
    /// 指明Unit巡逻路线及速度、是否正在执行巡逻等行为
    /// Indicates the route and speed of the Unit patrol, whether it is performing patrols, etc.
    /// </summary>
    public Patrol Patrol { get; set; }
    public Simulation Simulation { get; set; }

    public UnitProcs Procs { get; protected set; }

    public ConcurrentDictionary<uint, Aggro> AggroTable { get; } = [];

    public Unit()
    {
        Events = new UnitEvents();
        GcdLock = new object();
        IsInBattle = false;
        Equipment = new EquipmentContainer(0, SlotType.Equipment, false, this);
        ChargeLock = new object();
        Cooldowns = new UnitCooldowns();
        CharacterTagging = new Tagging(this); //Adding because Tagging works differently than Aggro
    }

    public void SetPosition(float x, float y, float z, sbyte rotationX, sbyte rotationY, sbyte rotationZ)
    {
        SetPosition(x, y, z, (float)MathUtil.ConvertDirectionToRadian(rotationX), (float)MathUtil.ConvertDirectionToRadian(rotationY), (float)MathUtil.ConvertDirectionToRadian(rotationZ));
    }

    public override void SetPosition(float x, float y, float z, float rotationX, float rotationY, float rotationZ)
    {
        var moved = !Transform.World.Position.X.Equals(x) || !Transform.World.Position.Y.Equals(y) || !Transform.World.Position.Z.Equals(z);
        if (moved)
        {
            Events.OnMovement(this, new OnMovementArgs());
        }
        base.SetPosition(x, y, z, rotationX, rotationY, rotationZ);

        // Characters handle underwater/breath in Character.SetPosition.
        // Avoid double-updating IsUnderWater (and packet spam) for players.
        if (this is Character)
            return;

        var worldDrownThreshold = WorldManager.Instance.GetWorld(Transform.InstanceId)?.Template.OceanLevel - 2f ?? 98f;
        if (!IsUnderWater && Transform.World.Position.Z < worldDrownThreshold)
            IsUnderWater = true;
        else if (IsUnderWater && Transform.World.Position.Z > worldDrownThreshold)
            IsUnderWater = false;
    }

    public bool CheckMovedPosition(Vector3 oldPosition)
    {
        var moved = !Transform.World.Position.X.Equals(oldPosition.X) || !Transform.World.Position.Y.Equals(oldPosition.Y) || !Transform.World.Position.Z.Equals(oldPosition.Z);
        if (moved)
        {
            Events.OnMovement(this, new OnMovementArgs());
        }
        if (DisabledSetPosition)
            return moved;

        WorldManager.Instance.AddVisibleObject(this);
        // base.SetPosition(x, y, z, rotationX, rotationY, rotationZ);
        return moved;
    }

    /// <summary>
    /// Make unit take value amount of damage, calls PostReduceCurrentHp() at the end
    /// </summary>
    /// <param name="attacker"></param>
    /// <param name="value"></param>
    /// <param name="killReason"></param>
    /// <param name="damageType">Combat school, if the hit has one.</param>
    public virtual void ReduceCurrentHp(BaseUnit attacker, int value, KillReason killReason = KillReason.Damage,
        DamageType? damageType = null)
    {
        if (Hp <= 0)
            return;

        foreach (var absorptionEffect in Buffs.GetAbsorptionEffects())
            value = absorptionEffect.ConsumeCharge(value);

        var buffCollection = Buffs as Buffs;
        Buff protection = null;
        EventHandler<OnImmortalityArgs> survived = null;
        int oldHp;
        int newHp;
        var reflector = attacker as Unit;
        var reflectable = !s_resolvingReflection && reflector != null && !ReferenceEquals(reflector, this) ? damageType : null;
        var reflected = 0;
        lock (buffCollection?.SyncRoot ?? Buffs)
        {
            oldHp = Hp;
            if (oldHp <= 0)
                return;

            if (buffCollection != null)
            {
                var resolved = buffCollection.ResolveDamageProtection(value, Mp, reflectable);
                value = resolved.Damage;
                reflected = resolved.Reflected;
                Mp -= resolved.ManaCost;
            }

            newHp = (int)Math.Clamp((long)oldHp - value, 0, int.MaxValue);
            if (newHp == 0 && (damageType != null || killReason == KillReason.Fall))
            {
                protection = buffCollection?.GetImmortalityForDamage(damageType, killReason);
                if (protection != null)
                {
                    survived = protection.Events.OnImmortality;
                    if (protection.Template.OneTimeImmortality)
                        protection.TryBeginDispel();
                    newHp = 1;
                }
            }
            Hp = newHp;
        }

        try
        {
            if (newHp > 0 || this is not Character)
                BroadcastPacket(new SCUnitPointsPacket(ObjId, newHp, newHp > 0 ? Mp : 0, HighAbilityRsc), true);
            PostUpdateCurrentHp(attacker, oldHp, newHp, killReason);
        }
        finally
        {
            if (protection?.Template.OneTimeImmortality == true)
                protection.CompleteDispel();
        }

        survived?.Invoke(protection, new OnImmortalityArgs { Attacker = attacker, Amount = value });
        if (reflected == 0)
            return;

        s_resolvingReflection = true;
        try
        {
            reflector.ReduceCurrentHp(this, reflected, damageType: damageType);
        }
        finally
        {
            s_resolvingReflection = false;
        }
    }

    /// <summary>
    /// Called at the end of ReduceCurrentHp() and can be overriden and handles things like death
    /// </summary>
    /// <param name="attackerBase"></param>
    /// <param name="oldHpValue"></param>
    /// <param name="newHpValue"></param>
    /// <param name="killReason"></param>
    public virtual void PostUpdateCurrentHp(BaseUnit attackerBase, int oldHpValue, int newHpValue, KillReason killReason = KillReason.Damage)
    {
        // If Hp triggers are set up, do the calculations for them
        if (HpTriggerPointsPercent.Count > 0)
        {
            var oldHpP = (int)Math.Round(oldHpValue * 100f / MaxHp);
            var newHpP = (int)Math.Round(newHpValue * 100f / MaxHp);

            if (oldHpP > newHpP)
            {
                // Took damage, check downwards
                foreach (var triggerValue in HpTriggerPointsPercent)
                {
                    if (oldHpP > triggerValue && newHpP <= triggerValue)
                    {
                        DoHpChangeTrigger(triggerValue, true, oldHpValue, newHpValue);
                        break;
                    }
                }
            }

            if (oldHpP < newHpP)
            {
                // Healed, check upwards
                foreach (var triggerValue in HpTriggerPointsPercent)
                {
                    if (oldHpP < triggerValue && newHpP >= triggerValue)
                    {
                        DoHpChangeTrigger(triggerValue, false, oldHpValue, newHpValue);
                        break;
                    }
                }
            }
        }

        if (newHpValue > 0 || Hp > 0)
            return;

        if (attackerBase is Unit attackerUnit)
        {
            var world = WorldManager.Instance.GetWorld(Transform.InstanceId);
            if (Transform.WorldId > 0)
            {
                if (world.DungeonInstance is not null)
                {
                    world.Events.OnUnitKilled(world, new OnUnitKilledArgs { Killer = attackerUnit, Victim = this });
                    world.Events.OnUnitCombatEnd(world, new OnUnitCombatEndArgs { Npc = this });
                    Events.RaiseDeath(this, new OnDeathArgs { Killer = attackerUnit, Victim = this });
                }
            }
        }

        DoDie(attackerBase, killReason);
    }

    protected virtual void DoHpChangeTrigger(int triggerValue, bool tookDamage, int oldHpValue, int newHpValue)
    {
        // Do nothing by default
    }

    public virtual void ReduceCurrentMp(BaseUnit unit, int value)
    {
        if (Hp == 0)
        {
            return;
        }

        Mp = Math.Max(Mp - value, 0);
        //if (Mp == 0)
        //{
        //    StopRegen();
        //}

        //else
        //StartRegen();
        BroadcastPacket(new SCUnitPointsPacket(ObjId, Hp, Mp, HighAbilityRsc), true);
    }

    public virtual void DoDie(BaseUnit killer, KillReason killReason) =>
        DoDie(killer, new SCUnitDeathPacket(ObjId, killReason, (Unit)killer));

    protected void DoDie(BaseUnit killer, SCUnitDeathPacket deathPacket, bool broadcastFromVictim = false)
    {
        InterruptSkills();

        IsInBattle = false;

        Events.RaiseDeath(this, new OnDeathArgs { Killer = (Unit)killer, Victim = this });
        ParentWorld.Events.OnUnitKilled(ParentWorld, new OnUnitKilledArgs { Killer = (Unit)killer, Victim = this });
        ((Unit)killer).Events.OnKill(this, new OnKillArgs { Killer = (Unit)killer, Victim = this });

        Buffs.RemoveEffectsOnDeath();
        (broadcastFromVictim ? this : killer).BroadcastPacket(deathPacket, true);
        if (killer == this)
        {
            switch (this)
            {
                case Mate mate:
                    DespawnMate(WorldManager.Instance.GetCharacterByObjId(mate.OwnerObjId));
                    break;
                case Character character:
                    DespawnMate(character);
                    break;
            }
            return;
        }

        // Generate the loot for this Npc
        LootingContainer.GenerateLoot(killer);

        // Cleanup targeting and aggro packets
        if (CurrentTarget != null)
        {
            killer.SendPacketToPlayers([this, killer], new SCAiAggroPacket(killer.ObjId, 0));

            if (killer is Unit killerUnit)
            {
                killerUnit.SummarizeDamage = 0;
                if (killerUnit.CurrentTarget is Unit unitTarget)
                {
                    unitTarget.IsInBattle = false;
                }

                killerUnit.IsInBattle = false;
            }
            //killer.StartRegen();
            killer.BroadcastPacket(new SCTargetChangedPacket(killer.ObjId, 0), true);

            if (killer is Character character)
            {
                StopAutoSkill(character);
                character.IsInBattle = false; // we need the character to be "not in battle"
                DespawnMate(character);
            }
            else if (((Unit)killer).CurrentTarget is Character character2)
            {
                StopAutoSkill(character2);
                character2.IsInBattle = false; // we need the character to be "not in battle"
                DespawnMate(character2);
            }

            ((Unit)killer).CurrentTarget = null;
        }
    }

    private static void DespawnMate(Character character)
    {
        // if we died sitting on a horse
        if (character.Hp > 0) { return; }

        var mateList = character.ParentWorld.MateManager.GetActiveMates(character.Id).ToList();
        foreach (var mate in mateList)
        {
            character.Mates.DespawnMate(mate.TlId);
        }
    }

    public void StopAutoSkill(Unit unit)
    {
        if (unit.AutoAttackTask is null || unit is not Character character)
        {
            return;
        }

        character.AutoAttackTask.Cancelled = true;
        // await character.AutoAttackTask.Cancel();
        /*
        character.AutoAttackTask = null;
        character.IsAutoAttack = false; // turned off auto attack
        character.BroadcastPacket(new SCSkillEndedPacket(character.TlId), true);
        character.BroadcastPacket(new SCSkillStoppedPacket(character.ObjId, character.SkillId), true);
        TlIdManager.Instance.ReleaseId(character.TlId);
        */
    }

    public void StartAutoSkill(Skill skill)
    {
        if (this is not Character character || AutoAttackTask is not null)
        {
            return;
        }

        var newTask = new UseAutoAttackSkillTask(skill, character);
        character.AutoAttackTask = newTask;
        var attackDelayTimes = SkillManager.GetAttackDelay(skill.Template, character);

        TaskManager.Instance.Schedule(character.AutoAttackTask, TimeSpan.FromMilliseconds(attackDelayTimes),
            TimeSpan.FromMilliseconds(attackDelayTimes), -1);
        /*
        await character.AutoAttackTask.Cancel();
        character.AutoAttackTask = null;
        character.IsAutoAttack = false; // turned off auto attack
        character.BroadcastPacket(new SCSkillEndedPacket(character.TlId), true);
        character.BroadcastPacket(new SCSkillStoppedPacket(character.ObjId, character.SkillId), true);
        TlIdManager.Instance.ReleaseId(character.TlId);
        */
    }

    public void SetInvisible(bool value)
    {
        Invisible = value;
        BroadcastPacket(new SCUnitInvisiblePacket(ObjId, Invisible), true);
    }

    public void SetGeoDataMode(bool value)
    {
        AppConfiguration.Instance.World.GeoDataMode = value;
    }
    public void SetGodMode(bool value)
    {
        AppConfiguration.Instance.World.GodMode = value;
    }
    public void SetGrowthRate(float value)
    {
        AppConfiguration.Instance.World.GrowthRate = value;
    }
    public void SetLootRate(float value)
    {
        AppConfiguration.Instance.World.LootRate = value;
    }
    public void SetVocationRate(float value)
    {
        AppConfiguration.Instance.World.VocationRate = value;
    }
    public void SetHonorRate(float value)
    {
        AppConfiguration.Instance.World.HonorRate = value;
    }
    public void SetExpRate(float value)
    {
        AppConfiguration.Instance.World.ExpRate = value;
    }
    public void SetAutoSaveInterval(float value)
    {
        AppConfiguration.Instance.World.AutoSaveInterval = value;
    }
    public void SetLogoutMessage(string value)
    {
        AppConfiguration.Instance.World.LogoutMessage = value;
    }
    public void SetMotdMessage(string value)
    {
        AppConfiguration.Instance.World.MOTD = value;
    }
    public void SetCriminalState(bool criminalState, BaseUnit attackedTarget)
    {
        if (criminalState)
        {
            // Don't trigger Retribution (purple) when target is a Npc (except for player portals)
            if (attackedTarget is Npc && attackedTarget is not Portal)
                return;

            var buff = SkillManager.Instance.GetBuffTemplate((uint)BuffConstants.Retribution);
            var casterObj = new SkillCasterUnit(ObjId);
            Buffs.AddBuff(new Buff(this, this, casterObj, buff, null, DateTime.UtcNow));
        }
        else
        {
            Buffs.RemoveBuff((uint)BuffConstants.Retribution);
        }
    }

    public void SetForceAttack(bool value)
    {
        ForceAttack = value;
        if (ForceAttack)
        {
            var buff = SkillManager.Instance.GetBuffTemplate((uint)BuffConstants.Bloodlust);
            var casterObj = new SkillCasterUnit(ObjId);
            Buffs.AddBuff(new Buff(this, this, casterObj, buff, null, DateTime.UtcNow));
        }
        else
        {
            Buffs.RemoveBuff((uint)BuffConstants.Bloodlust);
        }
        BroadcastPacket(new SCForceAttackSetPacket(ObjId, ForceAttack), true);
    }

    public override void AddBonus(uint bonusIndex, Bonus bonus)
    {
        lock (_bonusLock)
        {
            if (!_bonuses.TryGetValue(bonusIndex, out var bonuses))
                _bonuses.Add(bonusIndex, bonuses = []);
            bonuses.Add(bonus);
        }
    }

    public override void RemoveBonus(uint bonusIndex, UnitAttribute attribute)
    {
        lock (_bonusLock)
        {
            if (!_bonuses.TryGetValue(bonusIndex, out var bonuses))
                return;
            for (var i = bonuses.Count - 1; i >= 0; i--)
                if (bonuses[i].Template?.Attribute == attribute)
                    bonuses.RemoveAt(i);
        }
    }

    internal void ClearBonuses(uint bonusIndex)
    {
        lock (_bonusLock)
            _bonuses[bonusIndex] = [];
    }

    private ReadOnlySpan<Bonus> ConditionalUnitBonuses => (Buffs as Buffs)?.ConditionalUnitBonuses;

    public List<Bonus> GetBonuses(UnitAttribute attribute)
    {
        var result = new List<Bonus>();
        lock (_bonusLock)
        {
            foreach (var bonuses in _bonuses.Values)
                foreach (var bonus in bonuses)
                    if (bonus.Template?.Attribute == attribute)
                        result.Add(bonus);
            foreach (var bonus in ConditionalUnitBonuses)
                if (bonus.Template.Attribute == attribute)
                    result.Add(bonus);
        }
        return result;
    }

    public override void AddDynamicBonus(uint bonusIndex, DynamicBonus bonus)
    {
        lock (_bonusLock)
        {
            if (!_dynamicBonuses.TryGetValue(bonusIndex, out var bonuses))
                _dynamicBonuses.Add(bonusIndex, bonuses = []);
            bonuses.Add(bonus);
        }
    }

    public override void RemoveDynamicBonus(uint bonusIndex, UnitAttribute attribute)
    {
        lock (_bonusLock)
        {
            if (!_dynamicBonuses.TryGetValue(bonusIndex, out var bonuses))
                return;
            for (var i = bonuses.Count - 1; i >= 0; i--)
                if (bonuses[i].Template?.Attribute == attribute)
                    bonuses.RemoveAt(i);

            if (bonuses.Count == 0)
                _dynamicBonuses.Remove(bonusIndex);
        }
    }

    public List<DynamicBonus> GetDynamicBonuses(UnitAttribute attribute)
    {
        var result = new List<DynamicBonus>();
        lock (_bonusLock)
        {
            foreach (var bonuses in _dynamicBonuses.Values)
                foreach (var bonus in bonuses)
                    if (bonus.Template?.Attribute == attribute)
                        result.Add(bonus);
        }
        return result;
    }

    public double CalculateWithBonuses(double value, UnitAttribute attr)
    {
        // Keep the static and dynamic modifiers from one snapshot, with flat modifiers applied first.
        lock (_bonusLock)
        {
            var conditional = ConditionalUnitBonuses;
            value = ApplyBonuses(value, attr, UnitModifierType.Value, conditional);
            return ApplyBonuses(value, attr, UnitModifierType.Percent, conditional);
        }
    }

    private float CalculateNonNegativeMultiplier(UnitAttribute attribute) =>
        (float)Math.Max(0d, 1d + CalculateWithBonuses(0d, attribute) / 1000d);

    // The ship controller scales the flat subtotal by the sum of its percentage modifiers.
    internal double CalculateWithAdditiveBonuses(double value, UnitAttribute attr)
    {
        lock (_bonusLock)
        {
            var conditional = ConditionalUnitBonuses;
            return ApplyBonuses(value, attr, UnitModifierType.Value, conditional) *
                   ApplyBonuses(100d, attr, UnitModifierType.Percent, conditional, sum: true) * 0.01d;
        }
    }

    private double ApplyBonuses(double value, UnitAttribute attr, UnitModifierType type, ReadOnlySpan<Bonus> conditional, bool sum = false)
    {
        var additive = type == UnitModifierType.Value || sum;
        foreach (var bonuses in _bonuses.Values)
            foreach (var bonus in bonuses)
                if (bonus.Template is { } template && template.Attribute == attr && template.ModifierType == type)
                    value += additive ? bonus.Value : value * bonus.Value / 100f;

        foreach (var bonuses in _dynamicBonuses.Values)
            foreach (var bonus in bonuses)
                if (bonus.Template is { } template && template.Attribute == attr && template.ModifierType == type && bonus.Evaluate(out var amount))
                    value += additive ? amount : value * amount / 100f;
        foreach (var bonus in conditional)
            if (bonus.Template.Attribute == attr && bonus.Template.ModifierType == type)
                value += additive ? bonus.Value : value * bonus.Value / 100f;
        return value;
    }

    public void SendPacket(GamePacket packet)
    {
        Connection?.SendPacket(packet);
    }

    public void SendErrorMessage(ErrorMessageType type)
    {
        SendPacket(new SCErrorMsgPacket(type, 0, true));
    }

    public virtual int GetAbLevel(AbilityType type)
    {
        return Level;
    }

    public string GetAttribute(UnitAttribute attr)
    {
        var props = GetType().GetProperties()
            .Where(o => (o.GetCustomAttributes(typeof(UnitAttributeAttribute), true) as IEnumerable<UnitAttributeAttribute>)
                .Any(a => a.Attributes.Contains(attr)));

        if (props.Any())
            return props.ElementAt(0).GetValue(this).ToString();
        else
            return "NotFound";
    }

    public T GetAttribute<T>(UnitAttribute attr, T defaultVal)
    {
        var props = GetType().GetProperties()
            .Where(o => (o.GetCustomAttributes(typeof(UnitAttributeAttribute), true) as IEnumerable<UnitAttributeAttribute>)
                .Any(a => a.Attributes.Contains(attr)));

        if (props.Any())
        {
            var ElementValue = props.ElementAt(0).GetValue(this);
            if (ElementValue is T ret)
                return ret;
        }
        return defaultVal;
    }

    public string GetAttribute(uint attr) => GetAttribute((UnitAttribute)attr);

    //Uncomment if you need this
    /*
    public string GetAttribute(string attr)
    {
        if (Enum.TryParse(typeof(UnitAttribute), attr, true, out var result))
        {
            return GetAttribute((UnitAttribute)result);
        }
        return "FailedParse";
    }
    */

    public override void InterruptSkills()
    {
        ActivePlotState?.RequestCancellation();
        if (SkillTask is { } task)
            task.Skill.Stop(this, task);
    }

    public bool IsDead
    {
        get
        {
            return Hp <= 0;
        }
    }

    public bool NeedsRegen
    {
        get
        {
            return Hp < MaxHp || Mp < MaxMp;
        }
    }

    // TODO: Implement this to grab actual loot info
    public virtual bool HasLootLeft { get; set; } = false;
    public virtual ModelPostureType ModelPostureType { get => ModelPostureType.None; }
    public Gimmick Gimmick { get; set; }

    /// <summary>
    /// Tagging works differently to Aggro and has its own system 
    /// </summary>
    public Tagging CharacterTagging { get; set; }
    public virtual void OnSkillEnd(Skill skill)
    {

    }

    /// <summary>
    /// Does fall damage based on velocity 
    /// </summary>
    /// <param name="fallVel">Velocity value from MoveType</param>
    /// <returns>The damage that was dealt</returns>
    public virtual int DoFallDamage(ushort fallVel)
    {
        if (fallVel <= 8600 || Hp <= 0 || MaxHp <= 0 ||
            Buffs.HasEffectsMatchingCondition(static buff => buff.InUse && !buff.IsEnded() && buff.Template.FallDamageImmune))
            return 0;

        var maximumHp = MaxHp;
        var hpBefore = Hp;
        if (fallVel >= 32000)
        {
            ReduceCurrentHp(this, hpBefore, KillReason.Fall);
        }
        else
        {
            var multiplier = 1d + CalculateWithBonuses(0d, UnitAttribute.FallDamageMul) / 100d;
            var damage = (int)Math.Clamp(maximumHp * ((fallVel - 8600) / 15000d) * multiplier, 0, maximumHp);
            var minimumHp = Math.Max(1, maximumHp / 20);
            var damageLimit = Math.Max(0, hpBefore - minimumHp);
            if (damage >= damageLimit && damage > 0 &&
                SkillManager.Instance.GetBuffTemplate((uint)BuffConstants.FallStun) is { } stun)
            {
                var duration = 500 * Math.Max(1, damage / minimumHp);
                Buffs.AddBuff(new Buff(this, this, new SkillCasterUnit(ObjId), stun, null, DateTime.UtcNow), 0, duration);
            }

            var applied = Math.Min(damage, damageLimit);
            if (applied > 0)
                ReduceCurrentHp(this, applied, KillReason.Fall);
        }

        var actual = Math.Max(0, hpBefore - Hp);
        if (actual > 0)
            BroadcastPacket(new SCEnvDamagePacket(EnvSource.Falling, ObjId, (uint)actual), true);
        return actual;
    }

    /// <summary>
    /// Set the faction of the owner
    /// </summary>
    /// <param name="factionId"></param>
    public void SetFaction(FactionsEnum factionId)
    {
        // Keep origin faction data temporarily for arena players
        OriginFaction = Faction;
        var player = this as Character;

        // change the faction for the character
        player?.OriginFactionName = player.FactionName;

        Logger.Info($"SetFaction: npc={TemplateId}:{ObjId}, factionId={factionId}");

        if (Faction.Id == factionId)
        {
            Logger.Info($"SetFaction: faction has already been established factionId={factionId}");
        }
        else
        {
            var oldFactionId = Faction?.Id ?? 0;
            // BroadcastPacket(new SCUnitFactionChangedPacket(ObjId, Name, Faction?.Id ?? 0, factionId, false), true);
            Faction = FactionManager.Instance.GetFaction(factionId);
            BroadcastPacket(new SCUnitFactionChangedPacket(ObjId, Name, oldFactionId, Faction.Id, false), true);
        }

        // TODO added for quest Id=2486
        if (this is not Npc npc) { return; }

        // Npc attacks the character
        var characters = WorldManager.GetAround<Character>(npc, 5.0f);
        foreach (var character in characters.Where(CanAttack))
        {
            Logger.Info($"SetFaction: npc={TemplateId}:{ObjId} attack the character={character.Name}:{character.TemplateId}:{character.ObjId}");
            npc.Ai.Owner.AddUnitAggro(AggroKind.Damage, character, 1);
            npc.Ai.OnAggroTargetChanged();
            //npc.Ai.GoToCombat();
        }
    }

    public virtual SkillResult UseSkill(uint skillId, IUnit target)
    {
        var skill = new Skill(SkillManager.Instance.GetSkillTemplate(skillId));

        var caster = SkillCaster.GetByType(SkillCasterType.Unit);
        caster.ObjId = ObjId;

        var sct = SkillCastTarget.GetByType(SkillCastTargetType.Unit);
        sct.ObjId = target.ObjId;

        return skill.Use(this, caster, sct, null, true, out _);
    }

    public static void ModelPosture(PacketStream stream, Unit unit, uint animActionId, bool activateAnimation)
    {
        var npc = unit as Npc;

        stream.Write((byte)unit.ModelPostureType);
        stream.Write(unit.HasLootLeft); // isLooted

        switch (unit.ModelPostureType)
        {
            case ModelPostureType.HouseState: // build
                for (var i = 0; i < 2; i++)
                {
                    stream.Write(true); // door
                }

                for (var i = 0; i < 6; i++)
                {
                    stream.Write(true); // window
                }

                break;
            case ModelPostureType.ActorModelState: // npc
                // Logger.Debug($"Using AnimActionId={animActionId} for NPC TemplateId: {npc?.TemplateId}, ObjId:{npc?.ObjId}");
                stream.Write(animActionId); // Animation override
                stream.Write(activateAnimation); // activate
                break;
            case ModelPostureType.FarmfieldState:
                stream.Write(0u); // type(id)
                stream.Write(0f); // growRate
                stream.Write(0); // randomSeed
                stream.Write(false); // isWithered
                stream.Write(false); // isHarvested
                break;
            case ModelPostureType.TurretState: // slave
                stream.Write(0f); // pitch
                stream.Write(0f); // yaw
                break;
        }
    }

    public WeaponWieldKind GetWeaponWieldKind()
    {
        var item = Equipment.GetItemBySlot((int)EquipmentItemSlot.Mainhand);
        if (item != null && item.Template is WeaponTemplate weapon)
        {
            var slotId = (EquipmentItemSlotType)weapon.HoldableTemplate.SlotTypeId;
            if (slotId == EquipmentItemSlotType.TwoHanded)
                return WeaponWieldKind.TwoHanded;
            else if (slotId == EquipmentItemSlotType.OneHanded || slotId == EquipmentItemSlotType.Mainhand)
            {
                var item2 = Equipment.GetItemBySlot((int)EquipmentItemSlot.Offhand);
                if (item2 != null && item2.Template is WeaponTemplate weapon2)
                {
                    var slotId2 = (EquipmentItemSlotType)weapon2.HoldableTemplate.SlotTypeId;
                    if (slotId2 == EquipmentItemSlotType.OneHanded || slotId2 == EquipmentItemSlotType.Offhand)
                        return WeaponWieldKind.DuelWielded;
                    else
                        return WeaponWieldKind.OneHanded;
                }
                else
                    return WeaponWieldKind.OneHanded;
            }
        }

        return WeaponWieldKind.None;
    }

    public void UpdateGearBonuses(Item itemAdded, Item itemRemoved)
    {
        RebuildGearBonuses(itemRemoved);

        ApplyEquipEffects(itemAdded, itemRemoved);
        ApplyWeaponWieldBuff();
        ApplyArmorGradeBuff(itemAdded, itemRemoved);
        ApplyEquipItemSetBonuses();
    }

    internal void RebuildGearBonuses(Item itemRemoved = null)
    {
        var bonuses = new List<Bonus>();
        var skillModifiers = new List<SkillModifier>();
        var buffModifiers = new List<BuffModifier>();
        SkillManager.TryGetInstance(out var skills);
        BuffGameData.TryGetInstance(out var buffs);
        ItemGameData.TryGetInstance(out var itemData);
        var now = DateTime.UtcNow;

        foreach (var item in Equipment.Items)
        {
            // A transfer can notify the source container before it removes the item from its list.
            if (item is not EquipItem ei || ReferenceEquals(item, itemRemoved))
                continue;

            // Mods on the gear Itself
            foreach (var template in ItemManager.Instance.GetUnitModifiers(item.TemplateId))
                bonuses.Add(new Bonus { Template = template, Value = template.Value });
            AddItemModifiers(item.TemplateId);

            var attributesEnd = EquipItem.FirstEvolvedAttributeSlot + ei.EvolvedAttributeGroupIds.Length;
            for (var index = 0; index < ei.GemIds.Length; index++)
            {
                var gem = ei.GemIds[index];
                if (index >= EquipItem.FirstEvolvedAttributeSlot && index < attributesEnd &&
                    itemData != null && itemData.TryGetSynthesisAttribute(ei, gem, out var attribute))
                {
                    if (ei.HasActiveRandomAttributes(now))
                    {
                        var template = new BonusTemplate { Attribute = attribute.Id, ModifierType = attribute.Type, Value = attribute.Value };
                        bonuses.Add(new Bonus { Template = template, Value = template.Value });
                    }
                    continue;
                }
                foreach (var template in ItemManager.Instance.GetUnitModifiers(gem))
                    bonuses.Add(new Bonus { Template = template, Value = template.Value });
            }
            foreach (var gem in ei.SocketGemIds)
                if (gem != 0)
                    AddItemModifiers(gem);
        }

        lock (_bonusLock)
            _bonuses[GearBonusesIndex] = bonuses;
        SkillModifiersCache.ReplaceEquipmentModifiers(skillModifiers);
        BuffModifiersCache.ReplaceEquipmentModifiers(buffModifiers);

        void AddItemModifiers(uint templateId)
        {
            if (skills != null)
                skillModifiers.AddRange(skills.GetItemSkillModifiers(templateId));
            if (buffs != null)
                buffModifiers.AddRange(buffs.GetItemBuffModifiers(templateId));
        }
    }

    private void ApplyWeaponWieldBuff()
    {
        Buffs.RemoveBuff((uint)BuffConstants.EquipDualwield);
        Buffs.RemoveBuff((uint)BuffConstants.EquipShield);
        Buffs.RemoveBuff((uint)BuffConstants.EquipTwoHanded);

        BuffTemplate buffTemplate = null;
        switch (GetWeaponWieldKind())
        {
            case WeaponWieldKind.None:
            case WeaponWieldKind.OneHanded:
                var item = Equipment.GetItemBySlot((int)EquipmentItemSlot.Offhand);
                if (item != null && item.Template is WeaponTemplate weapon)
                {
                    var slotId = (EquipmentItemSlotType)weapon.HoldableTemplate.SlotTypeId;
                    if (slotId == EquipmentItemSlotType.Shield)
                        buffTemplate = SkillManager.Instance.GetBuffTemplate((uint)BuffConstants.EquipShield);
                }
                break;
            case WeaponWieldKind.TwoHanded:
                buffTemplate = SkillManager.Instance.GetBuffTemplate((uint)BuffConstants.EquipTwoHanded);
                break;
            case WeaponWieldKind.DuelWielded:
                buffTemplate = SkillManager.Instance.GetBuffTemplate((uint)BuffConstants.EquipDualwield);
                break;
        }

        if (buffTemplate != null)
        {
            var effect = new Buff(this, this, new SkillCasterUnit(ObjId), buffTemplate, null, DateTime.UtcNow);
            Buffs.AddBuff(effect);
        }
    }

    private void ApplyEquipItemSetBonuses()
    {
        HashSet<uint> procIds = [];
        var itemManager = ItemManager.Instance;
        var setNumPieces = new Dictionary<uint, int>();
        var itemLevels = new Dictionary<uint, uint>();
        foreach (var item in Equipment.Items)
        {
            foreach (var procId in itemManager.GetBoundItemProcs(item.TemplateId))
                procIds.Add(procId);
            if (item.Template is WeaponTemplate { HoldableTemplate.ItemProcId: > 0 } holdable)
                procIds.Add((uint)holdable.HoldableTemplate.ItemProcId);

            if (item.Template is EquipItemTemplate template)
            {
                var equipItemSetId = template.EquipItemSetId;
                if (template.EquipItemSetId == 0)
                    continue;

                if (!setNumPieces.TryGetValue(equipItemSetId, out var value))
                {
                    setNumPieces.Add(equipItemSetId, 1);
                    itemLevels.Add(equipItemSetId, (uint)item.Template.Level);
                }
                else
                {
                    setNumPieces[equipItemSetId] = ++value;
                    if (item.Template.Level < itemLevels[equipItemSetId])
                        itemLevels[equipItemSetId] = (uint)item.Template.Level;
                }
            }
        }

        var appliedBuffs = new HashSet<uint>();
        foreach (var setCount in setNumPieces)
        {
            var equipItemSet = itemManager.GetEquippedItemSet(setCount.Key);
            foreach (var bonus in equipItemSet.Bonuses)
            {
                if (setCount.Value >= bonus.NumPieces)
                {
                    if (bonus.ItemProcId != 0)
                        procIds.Add(bonus.ItemProcId);
                    if (bonus.BuffId != 0)
                    {
                        if (Buffs.CheckBuff(bonus.BuffId))
                        {
                            appliedBuffs.Add(bonus.BuffId);
                            continue;
                        }
                        var buffTemplate = SkillManager.Instance.GetBuffTemplate(bonus.BuffId);

                        var newEffect =
                            new Buff(this, this, new SkillCasterUnit(ObjId), buffTemplate, null, DateTime.UtcNow)
                            {
                                AbLevel = (ushort)itemLevels[setCount.Key]
                            };
                        Buffs.AddBuff(newEffect);
                        appliedBuffs.Add(bonus.BuffId);
                    }
                }
                else //This needs to be revised? Will we ever remove more than 1 item at a time?
                {
                    if (bonus.BuffId != 0 && Buffs.CheckBuff(bonus.BuffId) && !appliedBuffs.Contains(bonus.BuffId))
                        Buffs.RemoveBuff(bonus.BuffId);
                }
            }
        }
        Procs?.SetActiveProcs(procIds);
    }

    private void ApplyArmorGradeBuff(Item itemAdded, Item itemRemoved)
    {
        if ((itemAdded != null || itemRemoved != null) && itemAdded is not Items.Armor && itemRemoved is not Items.Armor)
            return;

        // Clear any existing armor grade buffs
        Buffs.RemoveBuffs((uint)BuffConstants.ArmorBuffTag, 10);

        // Get armor pieces by kind
        var armorPieces = new Dictionary<ArmorType, List<Armor>>();
        foreach (var item in Equipment.Items)
        {
            if (item is not Armor armor)
                continue;

            if (item.Template is not ArmorTemplate armorTemplate)
                continue;

            if (armorTemplate.SlotTemplate.SlotTypeId == (ulong)EquipmentItemSlotType.Back)
                continue;

            if (!armorPieces.ContainsKey((ArmorType)armorTemplate.KindTemplate.TypeId))
                armorPieces.Add((ArmorType)armorTemplate.KindTemplate.TypeId, []);
            armorPieces[(ArmorType)armorTemplate.KindTemplate.TypeId].Add(armor);
        }

        if (armorPieces.Count == 0)
            return;
        // Get kind with most pieces
        var piecesOfKind = armorPieces.First();
        foreach (var piecesByKind in armorPieces)
        {
            if (piecesByKind.Value.Count > piecesOfKind.Value.Count) piecesOfKind = piecesByKind;
        }

        var piecesToAccountForBuff = piecesOfKind.Value;

        if (piecesToAccountForBuff.Count < 4)
            return;

        var finalArmorTemplate = piecesToAccountForBuff.First().Template as ArmorTemplate;
        if (finalArmorTemplate == null)
            return;

        if (piecesToAccountForBuff.Count == 7)
        {
            BuffTemplate buffTemplate = null;
            switch ((ArmorType)finalArmorTemplate.WearableTemplate.TypeId)
            {
                case ArmorType.Cloth:
                    buffTemplate = SkillManager.Instance.GetBuffTemplate((uint)BuffConstants.Cloth7P);
                    break;
                case ArmorType.Leather:
                    buffTemplate = SkillManager.Instance.GetBuffTemplate((uint)BuffConstants.Leather7P);
                    break;
                case ArmorType.Metal:
                    buffTemplate = SkillManager.Instance.GetBuffTemplate((uint)BuffConstants.Plate7P);
                    break;
            }

            if (buffTemplate != null)
                Buffs.AddBuff(new Buff(this, this, new SkillCasterUnit(), buffTemplate, null, DateTime.UtcNow));
        }
        else
        {
            BuffTemplate buffTemplate = null;
            switch ((ArmorType)finalArmorTemplate.WearableTemplate.TypeId)
            {
                case ArmorType.Cloth:
                    buffTemplate = SkillManager.Instance.GetBuffTemplate((uint)BuffConstants.Cloth4P);
                    break;
                case ArmorType.Leather:
                    buffTemplate = SkillManager.Instance.GetBuffTemplate((uint)BuffConstants.Leather4P);
                    break;
                case ArmorType.Metal:
                    buffTemplate = SkillManager.Instance.GetBuffTemplate((uint)BuffConstants.Plate4P);
                    break;
            }

            if (buffTemplate != null)
                Buffs.AddBuff(new Buff(this, this, new SkillCasterUnit(), buffTemplate, null, DateTime.UtcNow));
        }

        // Get only pieces >= arcane
        var piecesAboveArcane = piecesToAccountForBuff.Where(p => p.Grade >= (int)ItemGrade.Arcane).ToList();
        if (piecesAboveArcane.Count < 4)
            return;

        var totalLevel = piecesAboveArcane.Sum(a => a.Template.Level);

        // This const was calculated by hand, it might make no sense.
        var abLevel = totalLevel * 0.40670554f;
        var gradeBuffAbLevel = abLevel * abLevel / 15 + 30;
        var lowestGrade = piecesAboveArcane.Min(a => a.Grade);

        // Apply buff 
        if (piecesAboveArcane.First().Template is ArmorTemplate armorTemp)
        {
            var type = armorTemp.WearableTemplate.TypeId;
            var armorGradeBuff =
                ItemManager.Instance.GetArmorGradeBuff((ArmorType)type, (ItemGrade)lowestGrade);
            var buffTemplate = SkillManager.Instance.GetBuffTemplate(armorGradeBuff.BuffId);

            var newEffect =
                new Buff(this, this, new SkillCasterUnit(), buffTemplate, null, DateTime.UtcNow)
                {
                    AbLevel = (ushort)gradeBuffAbLevel
                };

            Buffs.AddBuff(newEffect);
        }
    }

    private void ApplyEquipEffects(Item itemAdded, Item itemRemoved)
    {
        if (itemRemoved != null)
        {
            // Static Item Buffs
            var itemRemovedBuff = ItemGameData.Instance.GetItemBuff(itemRemoved.TemplateId, itemRemoved.Grade) ??
                                  SkillManager.Instance.GetBuffTemplate(itemRemoved.Template?.BuffId ?? 0);
            if (itemRemovedBuff != null) // remove previous buff
            {
                if (Buffs.CheckBuff(itemRemovedBuff.Id))
                {
                    Buffs.RemoveBuff(itemRemovedBuff.Id);
                }
            }

            // Charged Item Buffs
            if (itemRemoved.Template is EquipItemTemplate equipItemTemplate &&
                equipItemTemplate.RechargeBuffId > 0 &&
                Buffs.CheckBuff(equipItemTemplate.RechargeBuffId))
                Buffs.RemoveBuff(equipItemTemplate.RechargeBuffId);
        }

        if (itemAdded != null)
        {
            // Static Buffs
            var itemAddedBuff = ItemGameData.Instance.GetItemBuff(itemAdded.TemplateId, itemAdded.Grade) ?? SkillManager.Instance.GetBuffTemplate(itemAdded.Template.BuffId);
            if (itemAddedBuff != null) // add buff from equipped item
            {
                var newEffect =
                    new Buff(this, this, new SkillCasterUnit(), itemAddedBuff, null, DateTime.UtcNow)
                    {
                        AbLevel = (ushort)itemAdded.Template.Level
                    };

                Buffs.AddBuff(newEffect);
            }

            // Charged Item Buffs
            if (itemAdded is EquipItem equipItem && equipItem.Template is EquipItemTemplate equipItemTemplate &&
                equipItemTemplate.RechargeBuffId > 0)
            {
                var addChargeBuff = false;
                var checkExpireTime = equipItemTemplate.BindType == ItemBindType.BindOnUnpack
                    ? equipItem.UnpackTime
                    : equipItem.ChargeStartTime;
                checkExpireTime = checkExpireTime.AddMinutes(equipItemTemplate.ChargeLifetime);

                // Check against timer
                if (equipItemTemplate.ChargeLifetime > 0 && checkExpireTime > DateTime.UtcNow)
                    addChargeBuff = true;

                // Check against charge counter
                if (equipItemTemplate.ChargeCount > 0 && equipItem.ChargeCount > 0)
                    addChargeBuff = true;

                // If this item is Bind on unwrap, don't start the buff if it's not unwrapped
                if (equipItemTemplate.BindType == ItemBindType.BindOnUnpack && equipItem.HasFlag(ItemFlag.Unpacked) == false)
                    addChargeBuff = false;

                if (addChargeBuff)
                {
                    var itemAddedChargedBuff = SkillManager.Instance.GetBuffTemplate(equipItemTemplate.RechargeBuffId);
                    var newEffect =
                        new Buff(this, this, new SkillCasterUnit(), itemAddedChargedBuff, null, DateTime.UtcNow)
                        {
                            AbLevel = (ushort)itemAdded.Template.Level
                        };
                    Buffs.AddBuff(newEffect);
                }
            }

            // Unit_Modifiers from items

        }

        if (itemAdded == null && itemRemoved == null) // This is the first load check to apply buffs for equipped items. 
        {
            Buffs.RemoveBuffs((uint)BuffConstants.EquipmentBuffTag, 20);
            foreach (var item in Equipment.Items)
            {
                // Static Buffs
                if (item.Template.BuffId != 0)
                {
                    var buffTemplate = ItemGameData.Instance.GetItemBuff(item?.TemplateId ?? 0, item?.Grade ?? 0) ??
                                       SkillManager.Instance.GetBuffTemplate(item?.Template.BuffId ?? 0);
                    var newEffect =
                        new Buff(this, this, new SkillCasterUnit(), buffTemplate, null, DateTime.UtcNow)
                        {
                            AbLevel = (ushort)item.Template.Level
                        };

                    Buffs.AddBuff(newEffect);
                }

                // Charged Item Buffs
                if (item is EquipItem equipItem && equipItem.Template is EquipItemTemplate equipItemTemplate &&
                    equipItemTemplate.RechargeBuffId > 0)
                {
                    var addChargeBuff = false;
                    var checkExpireTime = equipItemTemplate.BindType == ItemBindType.BindOnUnpack
                        ? equipItem.UnpackTime
                        : equipItem.ChargeStartTime;
                    checkExpireTime = checkExpireTime.AddMinutes(equipItemTemplate.ChargeLifetime);

                    // Check against timer
                    if (equipItemTemplate.ChargeLifetime > 0 && checkExpireTime > DateTime.UtcNow)
                        addChargeBuff = true;

                    // Check against charge counter
                    if (equipItemTemplate.ChargeCount > 0 && equipItem.ChargeCount > 0)
                        addChargeBuff = true;

                    // If this item is Bind on unwrap, don't start the buff if it's not unwrapped
                    if (equipItemTemplate.BindType == ItemBindType.BindOnUnpack && equipItem.HasFlag(ItemFlag.Unpacked) == false)
                        addChargeBuff = false;

                    if (addChargeBuff)
                    {
                        var itemAddedChargedBuff = SkillManager.Instance.GetBuffTemplate(equipItemTemplate.RechargeBuffId);
                        var newEffect =
                            new Buff(this, this, new SkillCasterUnit(), itemAddedChargedBuff, null, DateTime.UtcNow)
                            {
                                AbLevel = (ushort)item.Template.Level
                            };
                        Buffs.AddBuff(newEffect);
                    }
                }
            }
        }
    }

    public override void OnZoneChange(uint lastZoneKey, uint newZoneKey)
    {
        // We switched zone keys, we need to do some checks
        var lastZone = ZoneManager.Instance.GetZoneByKey(lastZoneKey);
        var newZone = ZoneManager.Instance.GetZoneByKey(newZoneKey);
        var lastZoneGroupId = (short)(lastZone?.GroupId ?? 0);
        var newZoneGroupId = (short)(newZone?.GroupId ?? 0);
        if (lastZoneGroupId == newZoneGroupId)
            return;

        // Handle Zone Buffs
        if (lastZone != null)
        {
            // Remove the old zone buff if needed
            var lastZoneGroup = ZoneManager.Instance.GetZoneGroupById(lastZone.GroupId);
            if (lastZoneGroup != null && lastZoneGroup.BuffId != 0)
            {
                // Remove the applied buff from last zoneGroup
                Buffs.RemoveBuff(lastZoneGroup.BuffId);
            }
        }
        if (newZone != null)
        {
            // Apply the new zone buff if needed
            var newZoneGroup = ZoneManager.Instance.GetZoneGroupById(newZone.GroupId);
            if (newZoneGroup != null && newZoneGroup.BuffId != 0)
            {
                // Add buff from new zoneGroup
                var buffTemplate = SkillManager.Instance.GetBuffTemplate(newZoneGroup.BuffId);
                if (buffTemplate != null)
                {
                    var casterObj = new SkillCasterUnit(ObjId);
                    var newZoneBuff = new Buff(this, this, casterObj, buffTemplate, null, DateTime.UtcNow);
                    Buffs.AddBuff(newZoneBuff);
                }
            }
        }
    }

    private readonly Dictionary<uint, int> _triggerCounts = new();

    public void IncrementTriggerCount(uint buffId)
    {
        if (!_triggerCounts.TryAdd(buffId, 1))
        {
            _triggerCounts[buffId]++;
        }
    }

    public void DecrementTriggerCount(uint buffId)
    {
        if (_triggerCounts.ContainsKey(buffId) && _triggerCounts[buffId] > 0)
        {
            _triggerCounts[buffId]--;
        }
    }

    public int GetTriggerCount(uint buffId)
    {
        return _triggerCounts.GetValueOrDefault(buffId, 0);
    }

    /// <summary>
    /// Handle is still in combat related things
    /// </summary>
    /// <param name="delta"></param>
    protected virtual void CombatTick(TimeSpan delta)
    {
        // TODO: Make it so you can also become out of combat if you are not on any aggro lists
        if (IsInBattle && LastCombatActivity.AddSeconds(WorldManager.DefaultCombatTimeout) < DateTime.UtcNow)
        {
            IsInBattle = false;
        }
    }

    /// <summary>
    /// Call regeneration function of the unit
    /// </summary>
    /// <param name="delta"></param>
    protected virtual void RegenTick(TimeSpan delta)
    {
        // Do nothing
    }

    /// <summary>
    /// Tick called for Units in active player regions about once per second
    /// </summary>
    /// <param name="delta"></param>
    public virtual void OnActiveRegionTick(TimeSpan delta)
    {
        CombatTick(delta);
        RegenTick(delta);
    }

    /// <summary>
    /// Adds aggro
    /// </summary>
    /// <param name="kind"></param>
    /// <param name="unit"></param>
    /// <param name="amount"></param>
    /// <returns>Returns true if it's initial aggro</returns>
    public bool AddUnitAggro(AggroKind kind, Unit unit, int amount)
    {
        //var player = unit as Character; // TODO player.Region становится равным null | player.Region becomes null
        var player = unit as Character;
        var npc = this as Npc;
        var isNewAggro = false;
        // Character player = null;
        // if (unit is not Npc and not Units.Mate and not Slave)
        // {
        //     player = (Character)unit;
        // }
        // player?.SendMessage(ChatType.System, $"AddUnitAggro {player.Name} + {amount} for {this.ObjId}");

        // check self buff tags
        if (Buffs.CheckBuffTag((uint)TagsEnum.NoFight) || Buffs.CheckBuffTag((uint)TagsEnum.Returning))
        {
            ClearAggroOfUnit(unit);
            return false;
        }

        // check target buff tags
        if ((unit.Buffs?.CheckBuffTag((uint)TagsEnum.NoFight) ?? false) || (unit.Buffs?.CheckBuffTag((uint)TagsEnum.Returning) ?? false))
        {
            ClearAggroOfUnit(unit);
            return false;
        }


        //Add Tagging if it was damage aggro
        if (kind == AggroKind.Damage)
            CharacterTagging.AddTagger(unit, amount);

        amount = (int)(amount * (unit.AggroMul / 100.0f));
        amount = (int)(amount * (IncomingAggroMul / 100.0f));

        if (AggroTable.TryGetValue(unit.ObjId, out var aggro))
        {
            aggro.AddAggro(kind, amount);
            isNewAggro = true;
        }
        else
        {
            aggro = new Aggro(unit);
            aggro.AddAggro(kind, amount);
            if (AggroTable.TryAdd(unit.ObjId, aggro))
            {
                unit.Events.OnHealed += OnAbuserHealed;
                unit.Events.OnDeath += OnAbuserDied;
            }

            // Send initial hit packet as well
            unit.SendPacketToPlayers([this, unit], new SCCombatFirstHitPacket(this.ObjId, unit.ObjId, 0));
        }

        // If there is a quest starter attached to this NPC, start it when the player is added/involved in aggro.
        if (kind == AggroKind.Damage && npc != null && player is not null && npc.Template.EngageCombatGiveQuestId > 0)
        {
            Logger.Debug($"AddUnitAggro engage check npc={npc.TemplateId}:{npc.ObjId} quest={npc.Template.EngageCombatGiveQuestId} player={player.Name}:{player.Id} completed={player.Quests.IsQuestComplete(npc.Template.EngageCombatGiveQuestId)} active={player.Quests.HasQuest(npc.Template.EngageCombatGiveQuestId)}");
            if (!player.Quests.IsQuestComplete(npc.Template.EngageCombatGiveQuestId) &&
                !player.Quests.HasQuest(npc.Template.EngageCombatGiveQuestId))
            {
                var added = player.Quests.AddQuest(npc.Template.EngageCombatGiveQuestId, false, QuestAcceptorType.Npc, npc.TemplateId);
                Logger.Debug($"AddUnitAggro engage AddQuest {npc.Template.EngageCombatGiveQuestId} result={added}");
            }
        }

        if (player == null)
            return isNewAggro;

        if (aggro.TotalAggro > 0 && !IsDead && Hp > 0 && !player.IsInAggroListOf.ContainsKey(this.ObjId))
        {
            player.IsInAggroListOf.Add(this.ObjId, this);
        }
        //player?.Quests.OnAggro(this);
        // инициируем событие
        //Task.Run(() => QuestManager.Instance.DoOnAggroEvents(player, this));
        if (npc != null)
        {
            QuestManager.Instance.DoOnAggroEvents(player, npc);
        }
        return isNewAggro;
    }

    public void ClearAggroOfUnit(Unit unit)
    {
        if (unit is null)
            return;

        if (unit is Character targetPlayer)
        {
            targetPlayer.IsInAggroListOf.Remove(ObjId);
            // Also remove from assault lists if both are players
            if (this is Character thisPlayer)
            {
                thisPlayer.AssaultOn.Remove(targetPlayer.Id);
                targetPlayer.AssaultedBy.Remove(thisPlayer.Id);
            }
        }

        // var player = unit as Character;
        // player?.SendMessage($"ClearAggroOfUnit {player.Name} for {this.ObjId}");

        var lastAggroCount = AggroTable.Count;
        if (lastAggroCount <= 0)
        {
            return;
        }
        if (AggroTable.TryRemove(unit.ObjId, out _))
        {
            unit.Events.OnHealed -= OnAbuserHealed;
            unit.Events.OnDeath -= OnAbuserDied;
        }
        else
        {
            Logger.Warn($"Failed to remove unit[{unit.ObjId}] aggro from NPC[{ObjId}]");
        }

        if (AggroTable.Count != lastAggroCount)
            (this as Npc)?.CheckIfEmptyAggroToReturn(unit);
    }

    public void OnAbuserHealed(object sender, OnHealedArgs args)
    {
        if (args.IgnoreHealAggro)
            return;

        AddUnitAggro(AggroKind.Heal, args.Healer, args.HealAmount);
    }

    public void OnAbuserDied(object sender, OnDeathArgs args)
    {
        ClearAggroOfUnit(args.Victim);
    }

    internal void CopyAggroFrom(Unit source)
    {
        if (ReferenceEquals(this, source))
            return;

        var entries = new List<(Unit Owner, int Damage, int Heal, int Other)>();
        foreach (var entry in source.AggroTable)
        {
            var components = entry.Value.GetComponents();
            entries.Add((entry.Value.Owner, components.Damage, components.Heal, components.Other));
        }

        foreach (var entry in AggroTable)
            ClearAggroOfUnit(entry.Value.Owner);

        foreach (var entry in entries)
        {
            if ((long)entry.Damage + entry.Heal + entry.Other <= 0)
                continue;

            var aggro = new Aggro(entry.Owner);
            aggro.SetComponents(entry.Damage, entry.Heal, entry.Other);
            if (!AggroTable.TryAdd(entry.Owner.ObjId, aggro))
                continue;

            entry.Owner.Events.OnHealed += OnAbuserHealed;
            entry.Owner.Events.OnDeath += OnAbuserDied;
            if (entry.Owner is Character player && !IsDead && Hp > 0 &&
                !player.IsInAggroListOf.ContainsKey(ObjId))
                player.IsInAggroListOf.Add(ObjId, this);
        }
    }

    public virtual void ClearAllAggro()
    {
        // Adding for tagging
        CharacterTagging.ClearAllTaggers();

        foreach (var table in AggroTable)
        {
            var unit = table.Value.Owner?.ParentWorld.GetUnit(table.Key);
            if (unit != null)
            {
                unit.Events.OnHealed -= OnAbuserHealed;
                unit.Events.OnDeath -= OnAbuserDied;
            }
        }
    }
}
