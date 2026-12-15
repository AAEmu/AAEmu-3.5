using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.CompilerServices;

using AAEmu.Commons.Cryptography;
using AAEmu.Commons.IO;
using AAEmu.Commons.Network.Core;
using AAEmu.Game.Core.Managers;
using AAEmu.Game.Core.Managers.Id;
using AAEmu.Game.Core.Managers.World;
using AAEmu.Game.Core.Network.Connections;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.Items;
using AAEmu.Game.Models.Game.Items.Actions;
using AAEmu.Game.Models.Game.Items.Containers;
using AAEmu.Game.Models.Game.Items.Templates;
using AAEmu.UnitTests.Utils;
using AAEmu.UnitTests.Utils.Mocks;

namespace AAEmu.UnitTests.Game.Models.Game.Items.Containers;

/// <summary>
/// Quest 3485 ("Зельда-зельеварка") gather item 41439 "Лекарственный красноцвет".
/// Each shrub yields one bind-on-pickup flower; five of them must form one stack.
/// </summary>
[NotInParallel]
public class QuestFlowerStackingTests
{
    private const uint FlowerId = 41439;
    private string _testAppPath;
    private string _previousAppPath;

    [Before(Test)]
    public void Setup()
    {
        var appPathField = typeof(FileManager).GetField("_appPath", BindingFlags.NonPublic | BindingFlags.Static)!;
        _previousAppPath = (string)appPathField.GetValue(null);
        var sourceDataDir = Path.Combine(AppContext.BaseDirectory, "Data");
        _testAppPath = Path.Combine(Path.GetTempPath(), $"AAEmu.FlowerStacking.{Guid.NewGuid():N}");
        var testDataDir = Path.Combine(_testAppPath, "Data");
        Directory.CreateDirectory(testDataDir);
        File.Copy(Path.Combine(sourceDataDir, "compact.sqlite3"), Path.Combine(testDataDir, "compact.sqlite3"));
        File.Copy(Path.Combine(sourceDataDir, "compact.server.table.sqlite3"), Path.Combine(testDataDir, "compact.server.table.sqlite3"));
        appPathField.SetValue(null, _testAppPath);

        var itemManager = new ItemManager(
            Mock.Of<ISkillManager>().Object,
            new TestItemIdManager(),
            Mock.Of<IContainerIdManager>().Object,
            Mock.Of<ILocalizationManager>().Object,
            Mock.Of<ITaskManager>().Object,
            Mock.Of<IWorldManager>().Object);
        SetSingleton(itemManager);

        typeof(ItemManager)
            .GetField("_allItems", BindingFlags.Instance | BindingFlags.NonPublic)
            ?.SetValue(itemManager, new Dictionary<ulong, Item>());
        typeof(ItemManager)
            .GetField("_removedItems", BindingFlags.Instance | BindingFlags.NonPublic)
            ?.SetValue(itemManager, new List<ulong>());
        typeof(ItemManager)
            .GetField("_allPersistentContainers", BindingFlags.Instance | BindingFlags.NonPublic)
            ?.SetValue(itemManager, new Dictionary<ulong, ItemContainer>());
        typeof(ItemManager)
            .GetField("_loadedUserItems", BindingFlags.Instance | BindingFlags.NonPublic)
            ?.SetValue(itemManager, true);

        itemManager.Load();
        SetSingleton(new QuestManager(null, null));
    }

    [After(Test)]
    public void Cleanup()
    {
        SetSingleton<ItemManager>(null);
        SetSingleton<QuestManager>(null);
        var appPathField = typeof(FileManager).GetField("_appPath", BindingFlags.NonPublic | BindingFlags.Static)!;
        appPathField.SetValue(null, _previousAppPath);
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        if (_testAppPath != null && Directory.Exists(_testAppPath))
            Directory.Delete(_testAppPath, true);
    }

    [Test]
    public async Task FiveSingleFlowerPickupsFormOneStack()
    {
        var template = ItemManager.Instance.GetTemplate(FlowerId);
        await Assert.That(template).IsNotNull();
        await Assert.That(template.MaxCount).IsEqualTo(100);
        await Assert.That(template.BindType).IsEqualTo(ItemBindType.BindOnPickup);

        var (character, bag, session) = CreateCharacterWithBag();

        var actions = new List<byte>();
        for (var i = 0; i < 5; i++)
        {
            var ok = bag.AcquireDefaultItem(ItemTaskType.RecoverDoodadItem, FlowerId, 1);
            await Assert.That(ok).IsTrue();
            var payload = EncryptionManager.Instance.StoCEncrypt(session.Response[4..]);
            actions.Add(payload[6]); // ItemAction byte of the first task
        }

        // First pickup creates the stack, the rest merge into it client-visible.
        await Assert.That(actions[0]).IsEqualTo((byte)ItemAction.Create);
        foreach (var action in actions.Skip(1))
            await Assert.That(action).IsEqualTo((byte)ItemAction.AddStack);

        await Assert.That(bag.Items.Count).IsEqualTo(1);
        await Assert.That(bag.Items[0].TemplateId).IsEqualTo(FlowerId);
        await Assert.That(bag.Items[0].Count).IsEqualTo(5);
    }

    [Test]
    public async Task NewItemWithoutPreferredSlotMergesIntoCompatibleStack()
    {
        var (character, bag, _) = CreateCharacterWithBag();
        var stack = ItemManager.Instance.Create(FlowerId, 1, 0);
        stack.Slot = 7;
        stack.SlotType = SlotType.Inventory;
        stack.HoldingContainer = bag;
        stack.OwnerId = character.Id;
        bag.Items.Add(stack);
        bag.UpdateFreeSlotCount();

        var flower = ItemManager.Instance.Create(FlowerId, 1, 0);

        var moved = bag.AddOrMoveExistingItem(ItemTaskType.RecoverDoodadItem, flower);

        await Assert.That(moved).IsTrue();
        await Assert.That(bag.Items.Count).IsEqualTo(1);
        await Assert.That(stack.Count).IsEqualTo(2);
        await Assert.That(flower.Count).IsEqualTo(0);
    }

    private static (Character Character, ItemContainer Bag, CapturingSession Session) CreateCharacterWithBag()
    {
        var character = new Character(null) { Id = 111, NumInventorySlots = 50 };
        var bag = new ItemContainer(character.Id, SlotType.Inventory, false, character)
        {
            Owner = character,
            ContainerSize = 50
        };
        var inventory = (Inventory)RuntimeHelpers.GetUninitializedObject(typeof(Inventory));
        typeof(Inventory)
            .GetField("<Bag>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)
            ?.SetValue(inventory, bag);
        typeof(Character)
            .GetField("<Inventory>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic)
            ?.SetValue(character, inventory);

        EncryptionManager.Instance.Load();
        var session = new CapturingSession();
        character.Connection = new GameConnection(session) { ActiveChar = character, AccountId = 1 };
        return (character, bag, session);
    }

    private static void SetSingleton<T>(T instance) where T : class
    {
        typeof(AAEmu.Commons.Utils.Singleton<T>)
            .GetField("s_instance", BindingFlags.Static | BindingFlags.NonPublic)
            ?.SetValue(null, instance);
    }

    private sealed class CapturingSession : ISession
    {
        public byte[] Response { get; private set; }
        public int SendCount { get; private set; }
        public uint SessionId => 1;
        public IPAddress Ip => IPAddress.Loopback;
        public Socket Socket => throw new NotSupportedException();

        public void SendPacket(byte[] packet)
        {
            Response = packet;
            SendCount++;
        }
        public void AddAttribute(string name, object attribute) => throw new NotSupportedException();
        public object GetAttribute(string name) => throw new NotSupportedException();
        public void ClearAttribute(string name) => throw new NotSupportedException();
        public void Close() => throw new NotSupportedException();
    }

    private sealed class TestItemIdManager : IItemIdManager
    {
        private uint _nextId = 0x01000000u;
        public void Load() { }
        public bool Initialize(bool forceReset = false) { _nextId = 0x01000000u; return true; }
        public uint GetNextId() => _nextId++;
        public uint[] GetNextId(int count) => Enumerable.Range(0, count).Select(_ => GetNextId()).ToArray();
        public void ReleaseId(uint usedObjectId) { }
        public void ReleaseId(IEnumerable<uint> usedObjectIds) { }
    }
}
