using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;

using AAEmu.Commons.Cryptography;
using AAEmu.Commons.Network;
using AAEmu.Commons.Network.Core;
using AAEmu.Commons.Utils;
using AAEmu.Game.Core.Managers;
using AAEmu.Game.Core.Managers.World;
using AAEmu.Game.Core.Network.Connections;
using AAEmu.Game.Core.Network.Game;
using AAEmu.Game.Core.Packets.C2G;
using AAEmu.Game.Core.Packets.G2C;
using AAEmu.Game.GameData;
using AAEmu.Game.Models.Game;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.Faction;
using AAEmu.Game.Models.Game.Formulas;
using AAEmu.Game.Models.Game.InstantGame;
using AAEmu.Game.Models.Game.InstantGame.Static;
using AAEmu.Game.Models.Game.Items;
using AAEmu.Game.Models.Game.Items.Templates;
using AAEmu.Game.Models.Game.NPChar;
using AAEmu.Game.Models.Game.Skills;
using AAEmu.Game.Models.Game.Skills.Buffs;
using AAEmu.Game.Models.Game.Skills.Effects;
using AAEmu.Game.Models.Game.Skills.Templates;
using AAEmu.Game.Models.Game.Teleport;
using AAEmu.Game.Models.Game.Units;
using AAEmu.Game.Models.Game.Units.Static;
using AAEmu.Game.Models.Game.World;
using AAEmu.Game.Models.Game.World.Zones;
using AAEmu.Game.Models.StaticValues;
using ArenaMatch = AAEmu.Game.Models.Game.InstantGame.InstantGame;
using RespawnPortal = AAEmu.Game.Models.Game.Portal;

namespace AAEmu.UnitTests.Game.Models.Game.Skills.Effects.SpecialEffects;

[NotInParallel]
public class ResurrectionOfferTests
{
    private readonly List<(FieldInfo Field, object Previous)> _singletons = [];
    private WorldInstance _world;

    [Before(Test)]
    public void Setup()
    {
        var worlds = new WorldManager(null, null, null, null, null);
        var instanceId = WorldManager.DefaultInstanceId + 19;
        _world = new WorldInstance(new WorldTemplate(), 0, true, instanceId);
        _world.MateManager = new MateManager(_world);
        _world.SlaveManager = new SlaveManager(_world);
        SetField(worlds, "_worlds", new ConcurrentDictionary<uint, WorldInstance> { [instanceId] = _world });
        Install(worlds);
        Install(new SusManager(worlds));
        var zones = new ZoneManager(worlds);
        SetField(zones, "_zones", new Dictionary<uint, Zone>());
        Install(zones);
        var skills = new SkillManager(null, null);
        SetField(skills, "_buffs", new Dictionary<uint, BuffTemplate>());
        SetField(skills, "_buffTags", new Dictionary<uint, List<uint>>());
        SetField(skills, "_buffTriggers", new Dictionary<uint, List<BuffTriggerTemplate>>());
        SetField(skills, "_skillModifiers", new Dictionary<uint, List<SkillModifier>>());
        SetField(skills, "_combatBuffs", new Dictionary<uint, List<CombatBuffTemplate>>());
        Install(skills);
        var buffData = new BuffGameData();
        SetField(buffData, "_buffModifiers", new Dictionary<uint, List<BuffModifier>>());
        Install(buffData);
        var tasks = new TaskManager(null);
        Install(tasks);
        Install(new EffectTaskManager(tasks));
    }

    [After(Test)]
    public void TearDown()
    {
        foreach (var (field, previous) in _singletons)
            field.SetValue(null, previous);
    }

    [Test]
    public async Task TheOfferPacketEndsWithTheClientInPlaceCounter()
    {
        var packet = new SCNotifyResurrectionPacket(new SkillCasterUnit(0x123456));
        var wire = ReadPayload(packet);

        await Assert.That(wire.ReadByte()).IsEqualTo((byte)SkillCasterType.Unit);
        await Assert.That(wire.ReadBc()).IsEqualTo(0x123456u);
        await Assert.That(wire.LeftBytes).IsEqualTo(4);
        await Assert.That(wire.ReadInt32()).IsEqualTo(0);
    }

    [Test]
    public async Task PortalAndNpcDeathsUseTheDefaultWaitAndAutoResurrectionTimes()
    {
        var npc = new PacketNpc { ObjId = 500, ParentWorld = _world };
        npc.DoDie(npc, KillReason.Unknown);

        var npcDeath = ReadPayload(npc.Packets.OfType<SCUnitDeathPacket>().Single());
        await Assert.That(npcDeath.ReadBc()).IsEqualTo(npc.ObjId);
        await Assert.That(npcDeath.ReadByte()).IsEqualTo((byte)KillReason.Unknown);
        await Assert.That(npcDeath.ReadUInt32()).IsEqualTo(15000u);
        await Assert.That(npcDeath.ReadUInt32()).IsEqualTo(75000u);
        await Assert.That(npcDeath.ReadInt32()).IsEqualTo(0);
        await Assert.That(npcDeath.ReadByte()).IsEqualTo((byte)0);
        await Assert.That(npcDeath.ReadBc()).IsEqualTo(npc.ObjId);

        var portalDeath = ReadPayload(new SCUnitDeathPacket(19, KillReason.PortalTimeout));
        portalDeath.ReadBc();
        portalDeath.ReadByte();
        await Assert.That(portalDeath.ReadUInt32()).IsEqualTo(15000u);
        await Assert.That(portalDeath.ReadUInt32()).IsEqualTo(75000u);
        await Assert.That(portalDeath.ReadInt32()).IsEqualTo(0);
        await Assert.That(portalDeath.ReadByte()).IsEqualTo((byte)0);
        await Assert.That(portalDeath.ReadBc()).IsEqualTo(0u);
        await Assert.That(portalDeath.LeftBytes).IsEqualTo(0);
    }

    [Test]
    public async Task FiveConsecutiveDeathsSendTheCapturedWaitTimes()
    {
        var character = MakeCharacter();
        var killer = new PacketNpc { ObjId = 500, ParentWorld = _world };

        foreach (var wait in new[] { 0, 10_000, 20_000, 30_000, 45_000 })
        {
            character.Hp = 0;
            character.DoDie(killer, KillReason.Unknown);

            await Assert.That(character.RezWaitDuration).IsEqualTo(wait);
            var death = ReadPayload(killer.Packets.OfType<SCUnitDeathPacket>().Last());
            await Assert.That(death.ReadBc()).IsEqualTo(character.ObjId);
            death.ReadByte();
            await Assert.That(death.ReadUInt32()).IsEqualTo((uint)wait);
            await Assert.That(death.ReadUInt32()).IsEqualTo(300_000u);
        }
    }

    [Test]
    public async Task ADeathAfterFiveMinutesResetsThePersistedDeathSeries()
    {
        var character = MakeCharacter();
        character.DeadCount = 4;
        character.DeadTime = DateTime.UtcNow - TimeSpan.FromMinutes(6);
        var killer = new PacketNpc { ObjId = 500, ParentWorld = _world };

        character.DoDie(killer, KillReason.Unknown);

        await Assert.That(character.RezWaitDuration).IsEqualTo(0);
        await Assert.That(character.DeadCount).IsEqualTo((short)1);
    }

    [Test]
    public async Task TheTempleRequestWaitsUntilTheDeathTimerExpires()
    {
        var character = MakeCharacter();
        character.DeadTime = DateTime.UtcNow;
        character.RezWaitDuration = 10_000;

        Reply(character, inPlace: false);

        await Assert.That(character.IsDead).IsTrue();
        await Assert.That(character.Packets.Count).IsEqualTo(0);

        character.DeadTime -= TimeSpan.FromSeconds(11);
        Reply(character, inPlace: false);

        await Assert.That(character.IsDead).IsFalse();
    }

    [Test]
    public async Task NpcDeathReportsExperienceLossAndWearAndUpdatesEquippedItems()
    {
        var experience = new ExperienceManager();
        var levels = Mock.Of<IExperienceLevelTemplateLoader>();
        levels.Load().Returns(new[]
        {
            new ExperienceLevelTemplate { Level = 1, TotalExp = 0 },
            new ExperienceLevelTemplate { Level = 2, TotalExp = 100 },
            new ExperienceLevelTemplate { Level = 3, TotalExp = 100_000 }
        });
        experience.Load(levels.Object, 3, 3);
        Install(experience);

        var formulas = new FormulaManager();
        typeof(FormulaManager).GetProperty(nameof(FormulaManager.CalculationEngine))!.SetValue(formulas,
            new Jace.CalculationEngine(new Jace.JaceOptions { CultureInfo = CultureInfo.InvariantCulture }));
        Install(formulas);
        SetField(formulas, "_formulas", new Dictionary<uint, Formula>
        {
            [(uint)FormulaKind.PenaltyExp] = new("experience / 20"),
            [(uint)FormulaKind.RecoverableExp] = new("experience * 4 / 100")
        });

        var items = new ItemManager(null, null, null, null, null, null);
        SetField(items, "_config", new ItemConfig { DeathDurabilityLossRatio = 2 });
        Install(items);

        var character = MakeCharacter(105850);
        character.Level = 2;
        character.Hp = 100;
        character.Mp = 100;
        typeof(Character).GetProperty(nameof(Character.Experience))!.SetValue(character, 13_100);
        var weapon = new TestEquipment(15) { Slot = 15, SlotType = SlotType.Equipment, Durability = 130 };
        var almostBroken = new TestEquipment(16) { Slot = 16, SlotType = SlotType.Equipment, Durability = 1 };
        character.Equipment.Items.Add(weapon);
        character.Equipment.Items.Add(almostBroken);
        var session = Connect(character);
        var killer = new PacketNpc { ObjId = 500, ParentWorld = _world, Observer = character };

        character.ReduceCurrentHp(killer, 100, KillReason.Damage);

        await Assert.That(character.Experience).IsEqualTo(12_450);
        await Assert.That(character.RecoverableExp).IsEqualTo(520);
        var death = session.Payload(SCOffsets.SCUnitDeathPacket);
        var expectedDeathPayload = Convert.FromHexString("7A9D010100000000E09304008A02000002000000");
        await Assert.That(death.GetBytes().AsSpan().SequenceEqual(expectedDeathPayload)).IsTrue();
        await Assert.That(weapon.Durability).IsEqualTo((byte)127);
        await Assert.That(almostBroken.Durability).IsEqualTo((byte)0);
        var itemTask = session.Payload(SCOffsets.SCItemTaskSuccessPacket);
        await Assert.That(itemTask.ReadByte()).IsEqualTo((byte)4);
        await Assert.That(itemTask.ReadByte()).IsEqualTo((byte)2);
        await Assert.That(session.IndexOf(SCOffsets.SCUnitDeathPacket)).IsLessThan(session.IndexOf(SCOffsets.SCUnitPointsPacket));
        await Assert.That(session.IndexOf(SCOffsets.SCUnitPointsPacket)).IsLessThan(session.IndexOf(SCOffsets.SCItemTaskSuccessPacket));
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task TheTempleTeleportsBeforeRevivalAndReportsVitalsAfterThePveBuffs(bool mainWorld)
    {
        var character = MakeCharacter();
        character.BaseMaxHp = 2344;
        character.BaseMaxMp = 1844;
        if (mainWorld)
        {
            var world = new WorldInstance(new WorldTemplate(), 0, true, WorldManager.DefaultInstanceId);
            world.MateManager = new MateManager(world);
            world.SlaveManager = new SlaveManager(world);
            SetField(WorldManager.Instance, "_worlds", new ConcurrentDictionary<uint, WorldInstance>
            {
                [_world.Id] = _world,
                [world.Id] = world
            });
            character.ParentWorld = world;
            character.AccessLevel = 100;
            var portals = new PortalManager(null, WorldManager.Instance, ZoneManager.Instance, null, null, null);
            SetField(portals, "_respawns", new Dictionary<uint, RespawnPortal>
            {
                [121] = new() { Id = 121, X = 701, Y = 801, Z = 900, ZRot = -90 }
            });
            SetField(portals, "_districtReturnPoints", new Dictionary<uint, DistrictReturnPoints>());
            Install(portals);
        }
        else
        {
            var priestess = new Npc { ObjId = 502, TemplateId = 502, ParentWorld = _world };
            priestess.Transform.Local.SetPosition(700, 800, 900, 0, 0, -MathF.PI / 2);
            _world.AddObject(priestess);
        }

        var buffs = new Dictionary<uint, BuffTemplate>
        {
            [1910] = new()
            {
                Id = 1910,
                Duration = 30_000,
                Bonuses =
                {
                    new() { Attribute = UnitAttribute.MaxHealth, ModifierType = UnitModifierType.Percent, Value = -70 },
                    new() { Attribute = UnitAttribute.MaxMana, ModifierType = UnitModifierType.Percent, Value = -70 }
                }
            },
            [2385] = new() { Id = 2385 },
            [4620] = new() { Id = 4620, RemoveOnMove = true },
            [6237] = new() { Id = 6237, Duration = 1_500 }
        };
        SetField(SkillManager.Instance, "_buffs", buffs);
        var session = Connect(character);

        Reply(character, inPlace: false);

        await Assert.That(session.IndexOf(SCOffsets.SCUnitTeleportPacket)).IsGreaterThanOrEqualTo(0);
        await Assert.That(session.IndexOf(SCOffsets.SCUnitTeleportPacket)).IsLessThan(session.IndexOf(SCOffsets.SCCharacterResurrectedPacket));
        await Assert.That(session.IndexOf(SCOffsets.SCCharacterResurrectedPacket)).IsLessThan(session.IndexOf(SCOffsets.SCBuffCreatedPacket));
        await Assert.That(session.IndexOf(SCOffsets.SCBuffCreatedPacket)).IsLessThan(session.IndexOf(SCOffsets.SCUnitPointsPacket));
        await Assert.That(session.IndexOf(SCOffsets.SCLoadInstancePacket)).IsEqualTo(-1);

        var teleport = session.Payload(SCOffsets.SCUnitTeleportPacket);
        await Assert.That(teleport.ReadByte()).IsEqualTo((byte)TeleportReason.Resurrect);
        await Assert.That(teleport.ReadInt16()).IsEqualTo((short)0);
        var (x, y, z) = teleport.ReadPosition();
        await Assert.That(Vector3.Distance(character.Transform.World.Position, new Vector3(x, y, z))).IsLessThan(0.01f);
        await Assert.That(x).IsGreaterThan(700f);
        await Assert.That(teleport.ReadSingle()).IsEqualTo(-MathF.PI / 2);
        var revival = session.Payload(SCOffsets.SCCharacterResurrectedPacket);
        await Assert.That(revival.ReadBc()).IsEqualTo(character.ObjId);
        await Assert.That(revival.ReadPosition()).IsEqualTo((x, y, z));
        await Assert.That(revival.ReadSingle()).IsEqualTo(-MathF.PI / 2);

        foreach (var buffId in new uint[] { 1910, 2385, 4620, 6237 })
            await Assert.That(character.Buffs.CheckBuff(buffId)).IsTrue();
        await Assert.That(character.Hp).IsEqualTo(703);
        await Assert.That(character.Mp).IsEqualTo(553);
        var points = session.Payload(SCOffsets.SCUnitPointsPacket);
        await Assert.That(points.ReadBc()).IsEqualTo(character.ObjId);
        await Assert.That(points.ReadInt32()).IsEqualTo(70_300);
        await Assert.That(points.ReadInt32()).IsEqualTo(55_300);
        await Assert.That(character.DisabledSetPosition).IsTrue();
        new CSSpawnCharacter2Packet { Connection = character.Connection }.Read(new PacketStream(new byte[45]));
        await Assert.That(character.DisabledSetPosition).IsFalse();
    }

    [Test]
    [Arguments(true, true, false, 10)]
    [Arguments(true, false, false, 10)]
    [Arguments(true, true, true, -1)]
    [Arguments(true, false, true, -1)]
    [Arguments(false, true, false, -1)]
    [Arguments(false, false, false, 0)]
    public async Task ArenaRestorationFollowsTheRoundOutcome(bool solo, bool resurrect, bool final, int teleportReason)
    {
        const uint protection = (uint)BuffConstants.TeleportProtection;
        var character = MakeCharacter();
        character.Transform.Local.SetPosition(11, 12, 13);
        character.Hp = resurrect ? 0 : 1;
        var member = new InstantGameTeamMember { Character = character };
        var match = (ArenaMatch)RuntimeHelpers.GetUninitializedObject(typeof(ArenaMatch));
        SetField(match, "_round", 2);
        SetField(match, "_resultsSent", final);
        SetField(match, "_players", new List<Character> { character });
        SetField(match, "_characterCorps", new Dictionary<Character, InstantCorps> { [character] = InstantCorps.Corps1 });
        SetField(match, "_members", new Dictionary<Character, InstantGameTeamMember> { [character] = member });
        SetField(match, "_battlefield", new Battlefield
        {
            RuleSet = new GameRuleSet
            {
                Mode = 1, CorpsSize = solo ? 1u : 2u, RoundWinAllKillCorps = true,
                PlayRoundCount = 3, VictoryRoundWinCount = 2
            },
            Spawns = new BattlefieldSpawns { Corps1Spawn = new Point(40, 50, 60) }
        });
        character.CurrentInstantGame = match;
        SetField(SkillManager.Instance, "_taggedSkills", new Dictionary<uint, List<uint>>());
        SetField(SkillManager.Instance, "_buffs", new Dictionary<uint, BuffTemplate>
        {
            [protection] = new() { Id = protection, Duration = 1500, Kind = BuffKind.Good, SaveRuleId = 1 }
        });
        var session = Connect(character);

        typeof(ArenaMatch).GetMethod("RestoreAtSpawn", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(match, [character, InstantCorps.Corps1, resurrect]);

        await Assert.That(character.Hp).IsEqualTo(character.MaxHp);
        await Assert.That(character.Transform.Local.Position).IsEqualTo(solo && final && !resurrect
            ? new Vector3(11, 12, 13) : new Vector3(40, 50, 60));
        await Assert.That(character.DisabledSetPosition).IsEqualTo(teleportReason >= 0);
        var teleportIndex = session.IndexOf(SCOffsets.SCUnitTeleportPacket);
        if (teleportReason >= 0)
        {
            await Assert.That(teleportIndex).IsGreaterThanOrEqualTo(0);
            await Assert.That(session.Payload(SCOffsets.SCUnitTeleportPacket).ReadByte()).IsEqualTo((byte)teleportReason);
            if (resurrect)
                await Assert.That(teleportIndex).IsLessThan(session.IndexOf(SCOffsets.SCCharacterResurrectedPacket));
        }
        else
            await Assert.That(teleportIndex).IsEqualTo(-1);

        var protectedRevival = solo && resurrect;
        await Assert.That(character.Buffs.CheckBuff(protection)).IsEqualTo(protectedRevival);
        if (!protectedRevival)
        {
            await Assert.That(session.IndexOf(SCOffsets.SCBuffCreatedPacket)).IsEqualTo(-1);
            return;
        }

        await Assert.That(session.IndexOf(SCOffsets.SCCharacterResurrectedPacket)).IsLessThan(session.IndexOf(SCOffsets.SCBuffCreatedPacket));
        await Assert.That(session.IndexOf(SCOffsets.SCBuffCreatedPacket)).IsLessThan(session.IndexOf(SCOffsets.SCUnitPointsPacket));
        var buffs = new List<Buff>();
        character.Buffs.GetAllBuffs(buffs, [], [], true);
        await Assert.That(buffs.Count).IsEqualTo(1);
        await Assert.That(buffs[0].Duration).IsEqualTo(1500);
        await Assert.That(buffs[0].LifetimeScope).IsSameReferenceAs(member);

        match.RemovePlayer(character);
        await Assert.That(character.Buffs.CheckBuff(protection)).IsFalse();
    }

    [Test]
    public async Task AnAliveCharactersReplyDoesNotChangeVitalsOrEmitARevival()
    {
        var character = MakeCharacter();
        character.Hp = 70;
        character.Mp = 80;

        Reply(character, inPlace: true);

        await Assert.That(character.Hp).IsEqualTo(70);
        await Assert.That(character.Mp).IsEqualTo(80);
        await Assert.That(character.Packets.Count).IsEqualTo(0);
    }

    [Test]
    public async Task TheSelfRevivalScrollOfferRestoresEightyPercentWhereTheCharacterFell()
    {
        var character = MakeCharacter();
        var priestess = new Npc { ObjId = 502, TemplateId = 502, ParentWorld = _world };
        priestess.Transform.Local.SetPosition(700, 800, 900);
        _world.AddObject(priestess);
        character.DeadTime = DateTime.UtcNow;
        character.RezWaitDuration = 45_000;
        CastOffer(character, character, new SkillItem(character.ObjId, 0, 34018), 26647, 80);

        Reply(character, inPlace: true);

        await Assert.That(character.Hp).IsEqualTo(80);
        await Assert.That(character.Mp).IsEqualTo(160);
        await Assert.That(character.DisabledSetPosition).IsFalse();
        var revival = ReadPayload(character.Packets.OfType<SCCharacterResurrectedPacket>().Single());
        await Assert.That(revival.ReadBc()).IsEqualTo(character.ObjId);
        var (x, y, z) = revival.ReadPosition();
        await Assert.That(x).IsEqualTo(40.0f);
        await Assert.That(y).IsEqualTo(50.0f);
        // The nine-byte position encodes Z in steps of approximately one millimeter.
        await Assert.That(Math.Abs(z - 60.0f)).IsLessThan(0.001f);
    }

    [Test]
    public async Task ChoosingTheTempleDiscardsTheOfferBeforeTheNextDeath()
    {
        var character = MakeCharacter();
        var healer = MakeCharacter(72);
        CastOffer(healer, character, new SkillCasterUnit(healer.ObjId), 10546, 40);

        Reply(character, inPlace: false);
        await Assert.That(character.Hp).IsEqualTo(10);
        character.Hp = 0;
        Reply(character, inPlace: true);

        await Assert.That(character.Hp).IsEqualTo(1);
        await Assert.That(character.Mp).IsEqualTo(2);
    }

    [Test]
    public async Task ANewDeathDiscardsAnOfferThatWasNeverAccepted()
    {
        var character = MakeCharacter();
        var healer = MakeCharacter(72);
        CastOffer(healer, character, new SkillCasterUnit(healer.ObjId), 10546, 40);
        character.Hp = 100;
        character.Hp = 0;
        character.DoDie(new PacketNpc { ObjId = 500, ParentWorld = _world }, KillReason.Unknown);

        Reply(character, inPlace: true);

        await Assert.That(character.Hp).IsEqualTo(1);
        await Assert.That(character.Mp).IsEqualTo(2);
    }

    private static void Reply(PacketCharacter character, bool inPlace) =>
        new CSResurrectCharacterPacket { Connection = character.Connection ?? new GameConnection(null) { ActiveChar = character } }
            .Read(new PacketStream([inPlace ? (byte)1 : (byte)0]));

    private static void CastOffer(Character caster, Character target, SkillCaster source, uint skillId, int percent)
    {
        var skill = new Skill(new SkillTemplate { Id = skillId });
        var effect = new SpecialEffect { SpecialEffectTypeId = SpecialType.Resurrection, Value1 = 1, Value2 = percent, Value3 = percent };
        effect.Apply(caster, source, target, new SkillCastUnitTarget(target.ObjId), new CastSkill(skillId, 11),
            new EffectSource(skill), null, DateTime.UtcNow);
    }

    private PacketCharacter MakeCharacter(uint objId = 71)
    {
        var character = new PacketCharacter
        {
            Id = objId, ObjId = objId, ParentWorld = _world, Faction = new SystemFaction { Id = FactionsEnum.Friendly }
        };
        character.Transform.Local.SetPosition(40, 50, 60);
        character.Inventory = (Inventory)RuntimeHelpers.GetUninitializedObject(typeof(Inventory));
        SetField(character.Inventory, "<Equipment>k__BackingField", character.Equipment);
        return character;
    }

    private static PacketSession Connect(PacketCharacter character)
    {
        EncryptionManager.Instance.Load();
        var session = new PacketSession();
        character.Connection = new GameConnection(session) { AccountId = 1, ActiveChar = character };
        return session;
    }

    private static PacketStream ReadPayload(GamePacket packet) => new(packet.Write(new PacketStream()).GetBytes());

    private void Install<T>(T instance) where T : class
    {
        var field = typeof(Singleton<T>).GetField("s_instance", BindingFlags.Static | BindingFlags.NonPublic)!;
        _singletons.Add((field, field.GetValue(null)));
        field.SetValue(null, instance);
    }

    private static void SetField<T>(T instance, string field, object value) =>
        typeof(T).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(instance, value);

    private sealed class PacketCharacter() : Character(new UnitCustomModelParams())
    {
        public int BaseMaxHp { get; set; } = 100;
        public int BaseMaxMp { get; set; } = 200;
        public override int MaxHp => (int)CalculateWithBonuses(BaseMaxHp, UnitAttribute.MaxHealth);
        public override int MaxMp => (int)CalculateWithBonuses(BaseMaxMp, UnitAttribute.MaxMana);
        public List<GamePacket> Packets { get; } = [];

        public override void BroadcastPacket(GamePacket packet, bool self)
        {
            Packets.Add(packet);
            if (self)
                SendPacket(packet);
        }
    }

    private sealed class PacketNpc : Npc
    {
        public List<GamePacket> Packets { get; } = [];
        public Character Observer { get; init; }

        public override void BroadcastPacket(GamePacket packet, bool self)
        {
            Packets.Add(packet);
            Observer?.SendPacket(packet);
        }
    }

    private sealed class TestEquipment(ulong id) : EquipItem(id, new EquipItemTemplate(), 1)
    {
        public override byte MaxDurability => 130;
    }

    private sealed class PacketSession : ISession
    {
        private readonly List<(ushort Opcode, byte[] Payload)> _packets = [];
        public IPAddress Ip => IPAddress.Loopback;
        public uint SessionId => 1;
        public Socket Socket => throw new NotSupportedException();

        public void SendPacket(byte[] packet)
        {
            if (packet[3] == 4)
                return;

            var decoded = EncryptionManager.Instance.StoCEncrypt(packet[4..]);
            var opcode = BinaryPrimitives.ReadUInt16LittleEndian(decoded.AsSpan(2));
            _packets.Add((opcode, decoded[4..]));
        }

        internal int IndexOf(ushort opcode) => _packets.FindIndex(packet => packet.Opcode == opcode);
        internal PacketStream Payload(ushort opcode) => new(_packets[IndexOf(opcode)].Payload);
        public void AddAttribute(string name, object attribute) => throw new NotSupportedException();
        public object GetAttribute(string name) => throw new NotSupportedException();
        public void ClearAttribute(string name) => throw new NotSupportedException();
        public void Close() => throw new NotSupportedException();
    }
}
