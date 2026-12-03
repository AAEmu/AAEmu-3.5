using System.Collections.Concurrent;
using System.Reflection;

using AAEmu.Commons.Network;
using AAEmu.Commons.Utils;
using AAEmu.Game.Core.Managers;
using AAEmu.Game.Core.Managers.Id;
using AAEmu.Game.Core.Managers.World;
using AAEmu.Game.Core.Network.Connections;
using AAEmu.Game.Core.Network.Game;
using AAEmu.Game.Core.Packets;
using AAEmu.Game.Core.Packets.C2G;
using AAEmu.Game.Core.Packets.G2C;
using AAEmu.Game.Models;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.DoodadObj.Static;
using AAEmu.Game.Models.Game.Models;
using AAEmu.Game.Models.Game.NPChar;
using AAEmu.Game.Models.Game.Skills;
using AAEmu.Game.Models.Game.Skills.Effects;
using AAEmu.Game.Models.Game.Skills.Effects.Enums;
using AAEmu.Game.Models.Game.Skills.Effects.SpecialEffects;
using AAEmu.Game.Models.Game.Skills.Static;
using AAEmu.Game.Models.Game.Skills.Templates;
using AAEmu.Game.Models.Game.Units;
using AAEmu.Game.Models.Game.World;
using AAEmu.Game.Models.StaticValues;
using AAEmu.Game.Models.Tasks.Skills;

using MateUnit = AAEmu.Game.Models.Game.Units.Mate;

namespace AAEmu.UnitTests.Game.Models.Game.Skills;

[NotInParallel]
public sealed class StandaloneCastReleaseTests
{
    private readonly List<(FieldInfo Field, object Previous)> _previous = [];
    private readonly TestCharacter _caster = new() { ObjId = 201, Level = 55 };
    private bool _previousDebugInfo;

    [Before(Test)]
    public void Setup()
    {
        _previousDebugInfo = AppConfiguration.Instance.DebugInfo;
        AppConfiguration.Instance.DebugInfo = false;
        var skills = new SkillManager(null, null);
        SetField(skills, "_skillReagents", new Dictionary<uint, SkillReagent>());
        SetField(skills, "_skillProducts", new Dictionary<uint, SkillProduct>());
        Install(skills);
        Install(new TaskManager(null));
        var models = new ModelManager();
        SetField(models, "_modelTypes", new Dictionary<uint, ModelType>());
        Install(models);
        _caster.Hp = 100;
        _caster.Actability = new CharacterActability(_caster);
        var world = new WorldInstance(new WorldTemplate(), 0, true, 0);
        var worlds = new WorldManager(null, null, null, null, null);
        SetField(worlds, "_worlds", new ConcurrentDictionary<uint, WorldInstance> { [world.Id] = world });
        Install(worlds);
        _caster.ParentWorld = world;
        world.AddObject(_caster);
    }

    [After(Test)]
    public void Cleanup()
    {
        _caster.InterruptSkills();
        foreach (var (field, previous) in _previous)
            field.SetValue(null, previous);
        AppConfiguration.Instance.DebugInfo = _previousDebugInfo;
    }

    [Test]
    public async Task UseQueuesTheStandaloneCastAndTheNativePacketFiresItsOwnTimeline()
    {
        var effect = new RecordedEffect();
        var template = CreateTemplate(5_000);
        template.Effects.Add(Band(effect, 1, 100));
        var skill = new Skill(template);
        var starts = skill.Use(_caster, new SkillCasterUnit(_caster.ObjId), new SkillCastUnitTarget(_caster.ObjId), null, true, out _);
        await Assert.That(starts).IsEqualTo(SkillResult.Success);
        var task = (CastTask)_caster.SkillTask;
        SendRelease((ushort)(skill.TlId + 1));
        await Assert.That(_caster.SkillTask).IsSameReferenceAs(task);

        // The cast is scheduled by the real Use path. Read the packet after the first percent.
        await Task.Delay(75);
        SendRelease(skill.TlId);
        task.Execute();

        await Assert.That(effect.Applications).IsEqualTo(1);
        await Assert.That(effect.Progress).IsBetween(1, 99);
        await Assert.That(_caster.SkillTask).IsNull();
    }

    [Test]
    [Arguments(true, true, 4)]
    [Arguments(false, true, 0)]
    [Arguments(true, false, 0)]
    public async Task UseSendsTheForwardDetachOnlyForAMountSkillWithAForwardBlink(bool mountSkill, bool blink, int reason)
    {
        _caster.Id = 12;
        WorldManager.Instance.TryAddCharacter(_caster);
        var world = _caster.ParentWorld;
        var manager = world.MateManager = new MateManager(world);
        var mate = new MateUnit
        {
            ObjId = 303, TlId = 7, OwnerId = _caster.Id, OwnerObjId = _caster.ObjId,
            ParentWorld = world, Template = new NpcTemplate { Scale = 1f }
        };
        SetField(manager, "_activeMates", new ConcurrentDictionary<uint, List<MateUnit>> { [_caster.Id] = [mate] });
        manager.MountMate(new GameConnection(null) { ActiveChar = _caster }, mate.TlId,
            AttachPointKind.Driver, AttachUnitReason.MountMateBack);

        var template = CreateTemplate(5_000);
        template.SourceMount = mountSkill;
        template.Unmount = true;
        if (blink)
            template.Effects.Add(Band(new SpecialEffect { SpecialEffectTypeId = SpecialType.Blink, Value1 = 18 }, 1, 100));
        var skill = new Skill(template);

        var result = skill.Use(_caster, new SkillCasterUnit(_caster.ObjId), new SkillCastUnitTarget(_caster.ObjId), null, true, out _);

        await Assert.That(result).IsEqualTo(SkillResult.Success);
        await Assert.That(_caster.IsRiding).IsFalse();
        var detach = _caster.DetachedPacket!.Write(new PacketStream());
        detach.Rollback();
        await Assert.That(detach.ReadBc()).IsEqualTo(_caster.ObjId);
        await Assert.That(detach.ReadByte()).IsEqualTo((byte)reason);
    }

    [Test]
    public async Task DelayedEffectsKeepTheSkillRankFromTheStartOfTheCast()
    {
        var effect = new RecordedEffect();
        var template = CreateTemplate(5_000);
        template.Effects.Add(Band(effect, 1, 100));
        var modifier = new SkillModifier
        {
            SkillId = template.Id, SkillAttribute = SkillAttribute.SkillLevel, UnitModifierType = UnitModifierType.Value, Value = 1
        };
        _caster.SkillModifiersCache.AddModifier(modifier);
        var skill = new Skill(template);
        var result = skill.Use(_caster, new SkillCasterUnit(_caster.ObjId), new SkillCastUnitTarget(_caster.ObjId), null, true, out _);
        await Assert.That(result).IsEqualTo(SkillResult.Success);
        var task = (CastTask)_caster.SkillTask;
        _caster.SkillModifiersCache.RemoveModifier(modifier);

        task.Execute();

        await Assert.That(effect.EffectLevel).IsEqualTo(2);
        await Assert.That(skill.Level).IsEqualTo((byte)1);
    }

    [Test]
    [Arguments(0.05f, 0, 0)]
    [Arguments(12f, 25, 102)]
    [Arguments(0f, 90_000, 9_000)]
    public async Task FiredPacketReportsTheActualEffectDelay(float speed, int effectDelay, int expectedWireDelay)
    {
        var effect = new RecordedEffect();
        var template = CreateTemplate(0);
        template.EffectSpeed = speed;
        template.EffectDelay = effectDelay;
        template.Effects.Add(Band(effect, 1, 100));
        var skill = new Skill(template);
        var target = new TestCharacter { ObjId = 202, Level = 55, ParentWorld = _caster.ParentWorld };
        target.Transform.Local.SetPosition(12, 0, 0);
        var casterObject = new SkillCasterUnit(_caster.ObjId);
        var targetObject = new SkillCastUnitTarget(target.ObjId);
        var skillObject = new SkillObject();

        skill.ScheduleEffects(_caster, casterObject, target, targetObject, skillObject);

        var serialized = _caster.FiredPacket!.Write(new PacketStream()).GetBytes();
        var prefix = new PacketStream().Write((ushort)0).Write(casterObject).Write(targetObject).Write(skillObject).GetBytes();
        await Assert.That((int)BitConverter.ToUInt16(serialized, prefix.Length)).IsEqualTo(expectedWireDelay);
        await Assert.That(effect.Applications).IsEqualTo(expectedWireDelay == 0 ? 1 : 0);
    }

    [Test]
    public async Task FixedResourceCostAllowsCastingWithMoreResourceThanItsCost()
    {
        _caster.HighAbilityRsc = 300;
        var template = CreateTemplate(5_000);
        template.MinHighAbilityResource = 2;
        template.MaxHighAbilityResource = 2;
        var skill = new Skill(template);

        var result = skill.Use(_caster, new SkillCasterUnit(_caster.ObjId), new SkillCastUnitTarget(_caster.ObjId),
            null, true, out _);

        await Assert.That(result).IsEqualTo(SkillResult.Success);
    }

    [Test]
    public async Task ReleaseBeforeOnePercentOrBetweenBandsLeavesTheTimerAndOnlyMatchingEffectsApply()
    {
        var early = new RecordedEffect();
        var late = new RecordedEffect();
        var (skill, cast) = MakeCast(1_000, createEffects: [Band(early, 1, 39), Band(late, 70, 100)]);

        await Assert.That(cast.TryFireEarly(_caster, skill.TlId, 1_049)).IsFalse();
        await Assert.That(cast.TryFireEarly(_caster, skill.TlId, 3_500)).IsFalse();
        await Assert.That(cast.TryFireEarly(_caster, skill.TlId, 4_500)).IsTrue();
        cast.Execute();

        await Assert.That(early.Applications).IsEqualTo(0);
        await Assert.That(late.Applications).IsEqualTo(1);
        await Assert.That(late.Progress).IsEqualTo(70);
    }

    [Test]
    public async Task TimerAndReleaseCanOnlyFireOnce()
    {
        var effect = new RecordedEffect();
        var (skill, cast) = MakeCast(1_000, createEffects: [Band(effect, 1, 100)]);
        var tlId = skill.TlId;

        await Task.WhenAll(Task.Run(cast.Execute), Task.Run(() => cast.TryFireEarly(_caster, tlId, 3_500)));
        cast.Execute();

        await Assert.That(effect.Applications).IsEqualTo(1);
        await Assert.That(skill.TlId).IsEqualTo((ushort)0);
    }

    [Test]
    public async Task StopAndReleaseOnlyEndOnce()
    {
        var effect = new RecordedEffect();
        var (skill, cast) = MakeCast(1_000, createEffects: [Band(effect, 1, 100)]);
        var completions = 0;
        skill.Callback = () => Interlocked.Increment(ref completions);
        var tlId = skill.TlId;

        await Task.WhenAll(Task.Run(() => skill.Stop(_caster)), Task.Run(() => cast.TryFireEarly(_caster, tlId, 3_500)));
        cast.Execute();

        await Assert.That(completions).IsEqualTo(1);
        await Assert.That(effect.Applications).IsEqualTo(skill.Cancelled ? 0 : 1);
        await Assert.That(_caster.SkillTask).IsNull();
    }

    [Test]
    [Arguments(0)]
    [Arguments(100)]
    public async Task DisturbCastingStopsOrdinaryCastAndScheduledFireCannotApplyItsEffect(int chance)
    {
        var effect = new RecordedEffect();
        var (skill, cast) = MakeCast(1_000, [Band(effect, 1, 100)], canReleaseEarly: false);
        var completions = 0;
        skill.Callback = () => Interlocked.Increment(ref completions);

        new DisturbCasting().Execute(_caster, null, _caster, null, null, null, null, DateTime.UtcNow, chance, 0, 0, 0);
        cast.Execute();

        await Assert.That(skill.Cancelled).IsTrue();
        await Assert.That(effect.Applications).IsEqualTo(0);
        await Assert.That(completions).IsEqualTo(1);
        await Assert.That(_caster.SkillTask).IsNull();
    }

    [Test]
    public async Task OrdinaryCastTimerAndInterruptionOnlyCompleteOnce()
    {
        var effect = new RecordedEffect();
        var (skill, cast) = MakeCast(1_000, [Band(effect, 1, 100)], canReleaseEarly: false);
        var completions = 0;
        skill.Callback = () => Interlocked.Increment(ref completions);

        await Task.WhenAll(Task.Run(cast.Execute), Task.Run(() =>
            new DisturbCasting().Execute(_caster, null, _caster, null, null, null, null, DateTime.UtcNow, 100, 0, 0, 0)));
        cast.Execute();

        await Assert.That(completions).IsEqualTo(1);
        await Assert.That(effect.Applications).IsEqualTo(skill.Cancelled ? 0 : 1);
        await Assert.That(_caster.SkillTask).IsNull();
    }

    [Test]
    public async Task ReplacementDiscardsTheOldReleaseAndScheduledFire()
    {
        var oldEffect = new RecordedEffect();
        var (oldSkill, oldTask) = MakeCast(1_000, createEffects: [Band(oldEffect, 1, 100)]);
        var oldTimeline = oldSkill.TlId;
        var newEffect = new RecordedEffect();
        var (newSkill, newTask) = MakeCast(1_200, createEffects: [Band(newEffect, 1, 100)]);

        SendRelease(oldTimeline);
        oldTask.Execute();

        await Assert.That(oldEffect.Applications).IsEqualTo(0);
        await Assert.That(oldSkill.TlId).IsEqualTo((ushort)0);
        await Assert.That(_caster.SkillTask).IsSameReferenceAs(newTask);
        await Assert.That(newTask.TryFireEarly(_caster, newSkill.TlId, 3_700)).IsTrue();
        await Assert.That(newEffect.Applications).IsEqualTo(1);
    }

    private void Install<T>(T instance) where T : Singleton<T>
    {
        var field = typeof(Singleton<T>).GetField("s_instance", BindingFlags.Static | BindingFlags.NonPublic)!;
        _previous.Add((field, field.GetValue(null)));
        field.SetValue(null, instance);
    }

    private static void SetField<T>(T instance, string name, object value) =>
        typeof(T).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(instance, value);

    private void SendRelease(ushort tlId)
    {
        var packet = new CSFireCastingSkillPacket { Connection = new GameConnection(null) { ActiveChar = _caster } };
        var contents = new PacketStream().WriteBc(_caster.ObjId).Write(tlId).Write((ushort)0);
        contents.Rollback();
        packet.Read(contents);
    }

    private (Skill Skill, CastTask Task) MakeCast(long startedAtMs, SkillEffect[] createEffects, bool canReleaseEarly = true)
    {
        var template = CreateTemplate(5_000);
        template.CastingUseable = canReleaseEarly;
        template.Effects.AddRange(createEffects);
        var skill = new Skill(template) { TlId = SkillTlIdManager.GetNextId(_caster) };
        var task = new CastTask(skill, _caster, new SkillCasterUnit(_caster.ObjId), _caster,
            new SkillCastUnitTarget(_caster.ObjId), new SkillObject(), template.CastingTime, startedAtMs);
        _caster.SkillTask = task;
        return (skill, task);
    }

    private static SkillTemplate CreateTemplate(int castTime) =>
        new() { Id = 9001524, AbilityId = AbilityType.General, CastingUseable = true, CastingTime = castTime };

    private static SkillEffect Band(EffectTemplate effect, int low, int high) => new()
    {
        ApplicationMethod = SkillEffectApplicationMethod.Target, StartCastingUseChance = low, EndCastingUseChance = high,
        EndLevel = 99, Chance = 100, Front = true, Back = true, Template = effect
    };

    private sealed class TestCharacter() : Character(null)
    {
        public override int MaxHp => 100;
        public override int MaxMp => 100;
        public SCSkillFiredPacket FiredPacket { get; private set; }
        public SCUnitDetachedPacket DetachedPacket { get; private set; }

        public override void BroadcastPacket(GamePacket packet, bool self)
        {
            if (packet is SCSkillFiredPacket firedPacket)
                FiredPacket = firedPacket;
            if (packet is SCUnitDetachedPacket detachedPacket)
                DetachedPacket = detachedPacket;
        }
    }

    private sealed class RecordedEffect : EffectTemplate
    {
        public int Applications { get; private set; }
        public int Progress { get; private set; }
        public int EffectLevel { get; private set; }
        public override bool OnActionTime => false;

        public override void Apply(BaseUnit caster, SkillCaster casterObj, BaseUnit target, SkillCastTarget targetObj,
            CastAction castObj, EffectSource source, SkillObject skillObject, DateTime time,
            CompressedGamePackets packetBuilder = null)
        {
            Applications++;
            Progress = source.Skill.EarlyCastingProgress ?? 100;
            EffectLevel = source.Skill.GetEffectLevel(caster);
        }
    }
}
