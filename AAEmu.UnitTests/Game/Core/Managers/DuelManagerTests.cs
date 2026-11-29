using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Reflection;

using AAEmu.Commons.Cryptography;
using AAEmu.Commons.Network.Core;
using AAEmu.Commons.Utils;
using AAEmu.Game.Core.Managers;
using AAEmu.Game.Core.Network.Connections;
using AAEmu.Game.Models.Game;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.DoodadObj;
using AAEmu.Game.Models.Game.Duels;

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
}
