using System.Reflection;
using AAEmu.Commons.Utils;
using AAEmu.Game.Core.Managers;
using AAEmu.Game.GameData;
using AAEmu.Commons.Network;
using AAEmu.Game.Core.Network.Game;
using AAEmu.Game.Core.Packets.G2C;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.Items;
using AAEmu.Game.Models.Game.Items.Containers;
using AAEmu.Game.Models.Game.Items.Templates;
using AAEmu.Game.Models.Game.Units;
using AAEmu.Game.Models.Game.Units.Static;
using AAEmu.Game.Models.Game.Skills.Templates;
using Microsoft.Data.Sqlite;

namespace AAEmu.UnitTests.Game.Core.Packets.G2C;

[NotInParallel]
public class MatePacketWireFormatTests
{
    [Test]
    [Arguments(MateType.Ride, "01")]
    [Arguments(MateType.Battle, "02")]
    public async Task MateSpawned_WritesMateTypeBeforeId(MateType mateType, string typeHex)
    {
        var mate = new Mate
        {
            TlId = 0x1234,
            MateType = mateType,
            Id = 0x11223344,
            ItemId = 0x0102030405060708,
            UserState = 1,
            Experience = 2,
            Mileage = 3,
            SpawnDelayTime = 4,
            Skills = [0x10203040]
        };

        var payload = new SCMateSpawnedPacket(mate).Write(new PacketStream()).GetBytes();

        var expected = "3412" + typeHex + "4433221108070605040302010102000000030000000400000040302010" +
            "000000000000000000000000000000000000000000000000000000000000000000000000";
        await Assert.That(Convert.ToHexString(payload)).IsEqualTo(expected);
    }

    [Test]
    public async Task MateSpawned_WritesOnlyTenSkillSlots()
    {
        var mate = new Mate { Skills = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11] };

        var payload = new SCMateSpawnedPacket(mate).Write(new PacketStream()).GetBytes();

        await Assert.That(payload.Length).IsEqualTo(68);
        await Assert.That(Convert.ToHexString(payload.AsSpan(28))).IsEqualTo(
            "0100000002000000030000000400000005000000060000000700000008000000090000000A000000");
    }

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task MateEquipmentContainer_SendsPersistentMateIdAndBothSlots(bool equip)
    {
        var owner = Mock.Of<ICharacter>();
        owner.Id.Returns(63126u);
        GamePacket sent = null;
        owner.SendPacket(Any<GamePacket>()).Callback(packet => sent = packet);
        var mate = new Mate { Id = 388988, TlId = 8506, OwnerId = 63126 };
        var equipment = new MateEquipmentContainer(63126, SlotType.EquipmentMate, false, mate) { Owner = owner.Object };
        mate.Equipment = equipment;
        var bag = new ItemContainer(63126, SlotType.Inventory, false, null);
        var item = new Item(1)
        {
            TemplateId = 55907,
            Template = new ItemTemplate { Id = 55907 },
            Id = 42,
            Slot = equip ? 3 : 69,
            SlotType = equip ? SlotType.EquipmentMate : SlotType.Inventory
        };

        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = "CREATE TABLE item_grade_buffs (item_id INTEGER, item_grade_id INTEGER, buff_id INTEGER)";
        command.ExecuteNonQuery();
        var itemData = new ItemGameData();
        itemData.Load(db, db);
        var skills = new SkillManager(Mock.Of<IAnimationManager>().Object, Mock.Of<IPlotManager>().Object);
        typeof(SkillManager).GetField("_buffs", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(skills, new Dictionary<uint, BuffTemplate>());
        var itemDataInstance = typeof(Singleton<ItemGameData>).GetField("s_instance", BindingFlags.Static | BindingFlags.NonPublic)!;
        var skillManagerInstance = typeof(Singleton<SkillManager>).GetField("s_instance", BindingFlags.Static | BindingFlags.NonPublic)!;
        var itemManagerInstance = typeof(Singleton<ItemManager>).GetField("s_instance", BindingFlags.Static | BindingFlags.NonPublic)!;
        var previousItemManager = itemManagerInstance.GetValue(null);
        var previousItemData = itemDataInstance.GetValue(null);
        var previousSkillManager = skillManagerInstance.GetValue(null);
        try
        {
            itemManagerInstance.SetValue(null, new ItemManager(skills, null, null, null, null, null));
            itemDataInstance.SetValue(null, itemData);
            skillManagerInstance.SetValue(null, skills);
            if (equip)
                equipment.OnEnterContainer(item, bag, 69);
            else
                equipment.OnLeaveContainer(item, bag, 3);
        }
        finally
        {
            itemManagerInstance.SetValue(null, previousItemManager);
            itemDataInstance.SetValue(null, previousItemData);
            skillManagerInstance.SetValue(null, previousSkillManager);
        }

        await Assert.That(sent).IsNotNull();
        var payload = sent.Write(new PacketStream()).GetBytes();
        await Assert.That(sent.TypeId).IsEqualTo((ushort)0x128);
        await Assert.That(Convert.ToHexString(payload.AsSpan(0, 12))).IsEqualTo("96F600003A217CEF05000001");
        await Assert.That(Convert.ToHexString(payload.AsSpan(payload.Length - 5))).IsEqualTo("0245FC0301");
    }

    [Test]
    public async Task MateEquipmentChanged_WritesFalseWhenTheMoveFails()
    {
        var inventory = new ItemAndLocation { SlotType = SlotType.Inventory, SlotNumber = 69 };
        var equipment = new ItemAndLocation { SlotType = SlotType.EquipmentMate, SlotNumber = 3 };
        var packet = new SCMateEquipmentChangedPacket(inventory, equipment, 8506, 63126, 388988, false, false);

        var payload = packet.Write(new PacketStream()).GetBytes();

        await Assert.That(Convert.ToHexString(payload)).IsEqualTo("96F600003A217CEF0500000100000000000000000245FC0300");
    }

    [Test]
    public async Task UnitEquipmentsChanged_WritesFlagsAfterRemovedEquipment()
    {
        var packet = new SCUnitEquipmentsChangedPacket(39388, 3, null);
        var payload = packet.Write(new PacketStream()).GetBytes();

        await Assert.That(Convert.ToHexString(payload)).IsEqualTo("DC990001030000000000000000");
    }

    [Test]
    public async Task UnitEquipmentsChanged_SetsFlagByEntryForPermanentRandomAttributes()
    {
        var plainItem = new EquipItem { TemplateId = 55907, Template = new EquipItemTemplate { Id = 55907 } };
        var permanent = new EquipItem
        {
            TemplateId = 26938,
            Template = new EquipItemTemplate { Id = 26938, ItemRndAttrCategoryId = 404 }
        };
        var timed = new EquipItem
        {
            TemplateId = 8001096,
            Template = new EquipItemTemplate { Id = 8001096, ItemRndAttrCategoryId = 8000003, RndAttrUnitModifierLifetime = 43200 }
        };
        var packet = new SCUnitEquipmentsChangedPacket(39388, [(3, plainItem), (15, permanent), (1, timed)]);

        var payload = packet.Write(new PacketStream()).GetBytes();

        await Assert.That(Convert.ToHexString(payload.AsSpan(payload.Length - 4))).IsEqualTo("02000000");
    }

    [Test]
    [Arguments(-2, 1)]
    [Arguments(-35, 0)]
    [Arguments(0, 0)]
    public async Task UnitEquipmentsChanged_UsesTheInstanceChargeForTimedRandomAttributes(int chargeDayOffset, int expectedFlags)
    {
        var item = new EquipItem
        {
            TemplateId = 8001096,
            Template = new EquipItemTemplate { Id = 8001096, ItemRndAttrCategoryId = 8000003, RndAttrUnitModifierLifetime = 43200 },
            ChargeTime = chargeDayOffset == 0 ? DateTime.MinValue : DateTime.UtcNow.AddDays(chargeDayOffset)
        };
        var packet = new SCUnitEquipmentsChangedPacket(39388, 3, item);
        var payload = packet.Write(new PacketStream());
        payload.Pos = payload.Count - sizeof(uint);

        await Assert.That(payload.ReadUInt32()).IsEqualTo((uint)expectedFlags);
    }
}
