using System.Reflection;

using AAEmu.Commons.Cryptography;
using AAEmu.Commons.Network;
using AAEmu.Commons.Network.Core;
using AAEmu.Commons.Utils;
using AAEmu.Game.Core.Managers.UnitManagers;
using AAEmu.Game.Core.Managers.World;
using AAEmu.Game.Core.Network.Connections;
using AAEmu.Game.Core.Packets.C2G;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.Items;
using AAEmu.Game.Models.Game.Items.Templates;
using AAEmu.Game.Models.Game.NPChar;
using AAEmu.Game.Models.Game.Trading;
using AAEmu.Game.Models.Game.World.Zones;

namespace AAEmu.UnitTests.Game.Core.Packets.C2G;

[NotInParallel]
public class SpecialtyRatioPacketTests
{
    [Test]
    [Arguments(0)]
    [Arguments(20)]
    [Arguments(93)]
    public async Task Request_SendsCatalogInPagesUsingTheTradersBundle(int offerCount)
    {
        const uint npcId = 17976;
        const uint traderBundle = 5;
        var offers = new Dictionary<uint, SpecialtyBundleItem>();
        if (offerCount > 0)
        {
            offers.Add(31844, CreateBundleItem(31844, 34210, 2489));
            offers.Add(31869, CreateBundleItem(31869, 37066, 2860));
            for (var i = 2; i < offerCount; i++)
            {
                var itemId = (uint)(33000 + i);
                offers.Add(itemId, CreateBundleItem(itemId, 34210, 2489));
            }
        }

        var specialty = new SpecialtyManager();
        SetField(specialty, "_specialtyNpc", new Dictionary<uint, SpecialtyNpc>
        {
            [npcId] = new() { NpcId = npcId, SpecialtyBundleId = traderBundle }
        });
        SetField(specialty, "_specialtyBundleItemsByBundle",
            new Dictionary<uint, Dictionary<uint, SpecialtyBundleItem>> { [traderBundle] = offers });
        SetField(specialty, "_priceRatios", new Dictionary<uint, Dictionary<uint, double>>());
        var npcs = new NpcManager(null, null, null, null, null);
        npcs.GetAllTemplates().Add(npcId, new NpcTemplate { Specialty = true });
        var zones = new ZoneManager(null);
        SetField(zones, "_zones", new Dictionary<uint, Zone>());

        var encryption = EncryptionManager.Instance;
        encryption.Load();
        var packets = new List<byte[]>();
        var session = Mock.Of<ISession>();
        session.SessionId.Returns(51u);
        session.SendPacket(Any<byte[]>()).Callback(packets.Add);
        var character = new Character(null);
        if (offers.TryGetValue(31869, out var wornPack))
        {
            character.Equipment.Items.Add(new Item(1, wornPack.Item, 1) { Slot = (int)EquipmentItemSlot.Backpack });
        }
        var connection = new GameConnection(session.Object) { AccountId = 51, ActiveChar = character };
        character.Connection = connection;
        var previousSingletons = new Stack<(FieldInfo Field, object Value)>();
        try
        {
            Install(specialty);
            Install(npcs);
            Install(zones);
            var request = new CSSpecialtyRatioPacket { Connection = connection };
            request.Read(new PacketStream(Convert.FromHexString("040038460000")));
        }
        finally
        {
            while (previousSingletons.TryPop(out var previous))
                previous.Field.SetValue(null, previous.Value);
        }

        var pageCount = Math.Max(1, (offerCount + 19) / 20);
        await Assert.That(packets.Count).IsEqualTo(pageCount);
        var nextOffer = 0;
        for (var page = 0; page < pageCount; page++)
        {
            var body = new PacketStream(encryption.StoCEncrypt(packets[page][4..]));
            _ = body.ReadUInt16();
            await Assert.That(body.ReadUInt16()).IsEqualTo((ushort)0x06E);
            var count = Math.Min(20, offerCount - nextOffer);
            await Assert.That(body.LeftBytes).IsEqualTo(12 + count * 23);
            await Assert.That(body.ReadUInt16()).IsEqualTo((ushort)4);
            await Assert.That(body.ReadUInt32()).IsEqualTo(npcId);
            await Assert.That(body.ReadInt32()).IsEqualTo(count);
            await Assert.That(body.ReadBoolean()).IsEqualTo(page == 0);
            await Assert.That(body.ReadBoolean()).IsEqualTo(page == pageCount - 1);
            for (var i = 0; i < count; i++, nextOffer++)
            {
                var expectedId = nextOffer switch { 0 => 31869u, 1 => 31844u, _ => (uint)(33000 + nextOffer) };
                await Assert.That(body.ReadUInt32()).IsEqualTo(expectedId);
                await Assert.That(body.ReadInt32()).IsEqualTo(nextOffer == 0 ? 150811 : 123693);
                await Assert.That(Convert.ToHexString(body.ReadBytes(15))).IsEqualTo("000000008200000000000000010000");
            }
        }

        void Install<T>(T instance) where T : class
        {
            var field = typeof(Singleton<T>).GetField("s_instance", BindingFlags.Static | BindingFlags.NonPublic)!;
            previousSingletons.Push((field, field.GetValue(null)));
            field.SetValue(null, instance);
        }
    }

    private static SpecialtyBundleItem CreateBundleItem(uint itemId, uint profit, uint ratio) => new()
    {
        ItemId = itemId,
        SpecialtyBundleId = 5,
        Profit = profit,
        Ratio = ratio,
        Item = new ItemTemplate { Id = itemId, Refund = 10000, SpecialtyZoneId = 9 }
    };

    private static void SetField<T>(T target, string name, object value) =>
        typeof(T).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(target, value);
}
