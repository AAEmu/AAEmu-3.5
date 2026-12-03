using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Reflection;

using AAEmu.Commons.Cryptography;
using AAEmu.Commons.Network;
using AAEmu.Commons.Network.Core;
using AAEmu.Commons.Utils;
using AAEmu.Game.Core.Managers;
using AAEmu.Game.Core.Network.Connections;
using AAEmu.Game.Core.Network.Game;
using AAEmu.Game.GameData;
using AAEmu.Game.Models.Game;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.DoodadObj;
using AAEmu.Game.Models.Game.Duels;
using AAEmu.Game.Models.Game.Skills;
using AAEmu.Game.Models.Game.Skills.Buffs;
using AAEmu.Game.Models.Game.Skills.Templates;
using AAEmu.Game.Models.Tasks.Duels;

namespace AAEmu.UnitTests.Game.Core.Managers;

[NotInParallel]
public class DuelManagerTests
{
    [Test]
    public async Task DuelManager_IsSingleton()
    {
        var instance1 = DuelManager.Instance;
        var instance2 = DuelManager.Instance;
        await Assert.That(instance1).IsSameReferenceAs(instance2);
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task DuelAccepted_SpawnsTheFlagAfterOneCountdownAndKeepsTheScheduledStart(bool declineAfterAccepting)
    {
        var encryption = EncryptionManager.Instance;
        encryption.Load();
        var challengerPackets = new List<ushort>();
        var challengedPackets = new List<ushort>();
        var challenger = CreateCharacter(103383, challengerPackets);
        var challenged = CreateCharacter(90395, challengedPackets);
        var duel = new Duel(challenger, challenged);
        var flag = new Doodad { ObjId = 679135 };
        var countdownsBeforeSpawn = 0;
        var manager = new DuelManager(_ =>
        {
            countdownsBeforeSpawn = challengerPackets.Count + challengedPackets.Count;
            return flag;
        });
        var duels = (ConcurrentDictionary<uint, Duel>)typeof(DuelManager)
            .GetField("_duels", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(manager)!;
        duels[challenger.Id] = duel;
        duels[challenged.Id] = duel;
        var tasks = new TaskManager(Mock.Of<ITickManager>().Object);
        var taskManagerInstance = typeof(Singleton<TaskManager>).GetField("s_instance", BindingFlags.Static | BindingFlags.NonPublic)!;
        var previousTaskManager = taskManagerInstance.GetValue(null);

        var before = DateTime.UtcNow;
        try
        {
            taskManagerInstance.SetValue(null, tasks);
            manager.DuelAccepted(challenged, challenger.Id);
            manager.DuelAccepted(challenged, challenger.Id);
            if (declineAfterAccepting)
                manager.DuelCancel(challenged, challenger.Id, (ErrorMessageType)507);
        }
        finally
        {
            taskManagerInstance.SetValue(null, previousTaskManager);
        }
        var after = DateTime.UtcNow;

        await Assert.That(challengerPackets).IsEquivalentTo(new ushort[] { 0x184 });
        await Assert.That(challengedPackets).IsEquivalentTo(new ushort[] { 0x184 });
        await Assert.That(countdownsBeforeSpawn).IsEqualTo(2);
        await Assert.That(duel.DuelFlag).IsSameReferenceAs(flag);
        await Assert.That(tasks.GetQueueCount()).IsEqualTo(1);
        await Assert.That(duel.DuelStartTask.TriggerTime >= before.AddSeconds(3)).IsTrue();
        await Assert.That(duel.DuelStartTask.TriggerTime <= after.AddSeconds(3)).IsTrue();
        await Assert.That(challenger.IsInDuel).IsFalse();
        await Assert.That(challenged.IsInDuel).IsFalse();

        Character CreateCharacter(uint id, List<ushort> packets)
        {
            var session = Mock.Of<ISession>();
            session.SessionId.Returns(id);
            session.SendPacket(Any<byte[]>()).Callback(frame =>
            {
                var payload = encryption.StoCEncrypt(frame[4..]);
                packets.Add(BinaryPrimitives.ReadUInt16LittleEndian(payload.AsSpan(2)));
            });
            var character = new Character(null) { Id = id };
            character.Connection = new GameConnection(session.Object) { AccountId = id, ActiveChar = character };
            return character;
        }
    }

    [Test]
    [Arguments(false, true, false)]
    [Arguments(true, true, false)]
    [Arguments(false, false, false)]
    [Arguments(false, true, true)]
    [Arguments(true, true, true)]
    [Arguments(false, false, true)]
    public async Task DuelResult_KeepsTheDefeatWhenHealthRecoversBeforeTheCheck(bool challengerLoses, bool defeated, bool recoverBeforeCheck)
    {
        EncryptionManager.Instance.Load();
        var challenger = CreateParticipant(1, 21);
        var challenged = CreateParticipant(2, 22);
        challenger.Opponent = challenged;
        challenged.Opponent = challenger;
        var winner = challengerLoses ? challenged : challenger;
        var loser = challengerLoses ? challenger : challenged;
        loser.Hp = defeated ? 1 : 50;
        var duel = new Duel(challenger, challenged) { DuelStarted = true };
        var manager = new DuelManager();
        var duels = (ConcurrentDictionary<uint, Duel>)typeof(DuelManager)
            .GetField("_duels", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(manager)!;
        duels[challenger.Id] = duel;
        duels[challenged.Id] = duel;

        var skills = new SkillManager(null, null);
        SetCatalog("_buffs", new Dictionary<uint, BuffTemplate>
        {
            [3879] = new() { Id = 3879, Duration = 3000 },
            [3880] = new() { Id = 3880, Duration = 3000 }
        });
        SetCatalog("_buffTags", new Dictionary<uint, List<uint>>());
        SetCatalog("_buffTriggers", new Dictionary<uint, List<BuffTriggerTemplate>>());
        SetCatalog("_skillModifiers", new Dictionary<uint, List<SkillModifier>>());
        SetCatalog("_combatBuffs", new Dictionary<uint, List<CombatBuffTemplate>>());
        var buffData = new BuffGameData();
        typeof(BuffGameData).GetField("_buffModifiers", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(buffData, new Dictionary<uint, List<BuffModifier>>());
        var tasks = new TaskManager(Mock.Of<ITickManager>().Object);
        var previous = new List<(FieldInfo Field, object Value)>();
        try
        {
            Install(skills);
            Install(buffData);
            Install(new EffectTaskManager(tasks));
            if (recoverBeforeCheck)
            {
                Install(manager);
                Install(tasks);
                var check = new DuelResultСheckTask(duel);
                duel.DuelResultСheckTask = check;
                loser.Hp = 100;
                loser.ReduceCurrentHp(winner, defeated ? 150 : 30);
                await Assert.That(loser.Hp).IsEqualTo(defeated ? 1 : 70);
                loser.Hp += 25;
                check.Execute();
                if (!defeated)
                {
                    await Assert.That(winner.Events.Count).IsZero();
                    await Assert.That(loser.Events.Count).IsZero();
                    await Assert.That(winner.IsInDuel).IsTrue();
                    await Assert.That(loser.IsInDuel).IsTrue();
                    return;
                }
            }
            else
            {
                manager.DuelStop(winner.Id, DuelDetType.Win, loser.Id);
                manager.DuelStop(loser.Id, DuelDetType.Win, loser.Id);
            }

            var result = $"result:{winner.Id}:{loser.Id}:1";
            if (defeated)
            {
                var won = $"buff:3879:{winner.Id}:{winner.ObjId},state:{winner.ObjId}";
                var lost = $"buff:3880:{loser.Id}:{loser.ObjId},state:{loser.ObjId}";
                await Assert.That(string.Join(',', winner.Events)).IsEqualTo($"{won},{result},{lost}");
                await Assert.That(string.Join(',', loser.Events)).IsEqualTo($"{won},{lost},{result}");
                await Assert.That(winner.Buffs.CheckBuff(3879)).IsTrue();
                await Assert.That(loser.Buffs.CheckBuff(3880)).IsTrue();
                await Assert.That(tasks.GetQueueCount()).IsEqualTo(2);
            }
            else
            {
                var ordinary = $"state:{challenger.ObjId},state:{challenged.ObjId},{result}";
                await Assert.That(string.Join(',', winner.Events)).IsEqualTo(ordinary);
                await Assert.That(string.Join(',', loser.Events)).IsEqualTo(ordinary);
                await Assert.That(tasks.GetQueueCount()).IsZero();
            }
            await Assert.That(duels.IsEmpty).IsTrue();
            await Assert.That(winner.IsInDuel).IsFalse();
            await Assert.That(loser.IsInDuel).IsFalse();
        }
        finally
        {
            foreach (var (field, value) in previous)
                field.SetValue(null, value);
        }

        void SetCatalog(string name, object value) => typeof(SkillManager)
            .GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(skills, value);

        void Install<T>(T instance) where T : Singleton<T>
        {
            var field = typeof(Singleton<T>).GetField("s_instance", BindingFlags.Static | BindingFlags.NonPublic)!;
            previous.Add((field, field.GetValue(null)));
            field.SetValue(null, instance);
        }
    }

    private static DuelParticipant CreateParticipant(uint id, uint objId)
    {
        var participant = new DuelParticipant { Id = id, ObjId = objId, Hp = 100, IsInDuel = true };
        var session = Mock.Of<ISession>();
        session.SessionId.Returns(id);
        session.SendPacket(Any<byte[]>()).Callback(frame => participant.Record(frame));
        participant.Connection = new GameConnection(session.Object) { AccountId = id, ActiveChar = participant };
        return participant;
    }

    private sealed class DuelParticipant() : Character(null)
    {
        internal DuelParticipant Opponent { get; set; }
        internal List<string> Events { get; } = [];

        public override void BroadcastPacket(GamePacket packet, bool self)
        {
            Opponent.SendPacket(packet);
            if (self)
                SendPacket(packet);
        }

        internal void Record(byte[] frame)
        {
            var payload = EncryptionManager.Instance.StoCEncrypt(frame[4..]);
            var stream = new PacketStream(payload) { Pos = 4 };
            switch (BinaryPrimitives.ReadUInt16LittleEndian(payload.AsSpan(2)))
            {
                case 0x193:
                    Events.Add($"state:{stream.ReadBc()}");
                    break;
                case 0x22A:
                    Events.Add($"result:{stream.ReadUInt32()}:{stream.ReadUInt32()}:{payload[^1]}");
                    break;
                case 0x1EE:
                    stream.Pos = 19;
                    var buff = stream.ReadUInt32();
                    stream.Pos = 8;
                    Events.Add($"buff:{buff}:{stream.ReadUInt32()}:{stream.ReadBc()}");
                    break;
            }
        }
    }
}
