using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;

using AAEmu.Commons.Cryptography;
using AAEmu.Commons.Network;
using AAEmu.Commons.Network.Core;
using AAEmu.Game.Core.Network.Connections;
using AAEmu.Game.Core.Packets.C2G;
using AAEmu.Game.Core.Packets.G2C;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.Items;
using AAEmu.Game.Models.Game.Items.Actions;

namespace AAEmu.UnitTests.Game.Core.Packets.G2C;

public class ItemTaskPacketWireFormatTests
{
    private const string EmptyTrailer = "00000000000000000000000000";

    [Test]
    [NotInParallel]
    [Arguments(true, "10270000000000000000000000", 10_000L, 10_000L, "54020100F0D8FFFF02001027000000300000000000000000000000")]
    [Arguments(false, "88130000000000000000000000", 25_000L, 0L, "5502010088130000020078ECFFFF00300000000000000000000000")]
    public async Task BankTransfersUseCapturedReasonsAndWalletBeforeBank(bool deposit, string request,
        long wallet, long bank, string response)
    {
        EncryptionManager.Instance.Load();
        var session = new BankPacketSession();
        var character = new Character(null) { Money = 20_000, Money2 = deposit ? 0 : 5_000 };
        var connection = new GameConnection(session) { AccountId = 1, ActiveChar = character };
        character.Connection = connection;
        var packet = new PacketStream(Convert.FromHexString(request));
        if (deposit)
            new CSDepositMoneyPacket { Connection = connection }.Read(packet);
        else
            new CSWithdrawMoneyPacket { Connection = connection }.Read(packet);

        await Assert.That(character.Money).IsEqualTo(wallet);
        await Assert.That(character.Money2).IsEqualTo(bank);
        await Assert.That(session.Opcode).IsEqualTo((ushort)0x024);
        await Assert.That(Convert.ToHexString(session.Payload)).IsEqualTo(response);
    }

    [Test]
    public async Task LootedCoins_WriteLogTypeBeforeMoneyDelta()
    {
        var packet = new SCItemTaskSuccessPacket(ItemTaskType.DepositMoney, new MoneyChange(3), []);
        var payload = packet.Write(new PacketStream()).GetBytes();

        await Assert.That(Convert.ToHexString(payload)).IsEqualTo("5301010003000000" + EmptyTrailer);
    }

    [Test]
    [Arguments(5, "0A010403020608070605040302010500000013720000")]
    [Arguments(-5, "0A01040202060807060504030201FBFFFFFF13720000")]
    public async Task StackChange_WritesLogTypeBeforeSlot(int delta, string expectedTask)
    {
        var item = new Item(1) { TemplateId = 29203, Id = 0x0102030405060708, SlotType = SlotType.Inventory, Slot = 6 };
        var packet = new SCItemTaskSuccessPacket(ItemTaskType.LootAll, new ItemCountUpdate(item, delta), []);
        var payload = packet.Write(new PacketStream()).GetBytes();

        await Assert.That(Convert.ToHexString(payload)).IsEqualTo(expectedTask + EmptyTrailer);
    }

    [Test]
    public async Task LootedItem_WritesGainLogTypeBeforeSlot()
    {
        var item = new Item(1)
        {
            TemplateId = 29203,
            Id = 0x0102030405060708,
            SlotType = SlotType.Inventory,
            Slot = 6,
            Grade = 2,
            ItemFlags = ItemFlag.SoulBound,
            Count = 4,
            CreateTime = DateTime.UnixEpoch,
            UnsecureTime = DateTime.UnixEpoch,
            UnpackTime = DateTime.UnixEpoch,
            ChargeUseSkillTime = DateTime.UnixEpoch
        };
        var packet = new SCItemTaskSuccessPacket(ItemTaskType.Loot, new ItemAdd(item), []);
        var payload = packet.Write(new PacketStream()).GetBytes();
        const string expectedTask = "09010501020613720000080706050403020102010400000000" +
            "0000000000000000000000000000000001" +
            "000000000000000000000000000000000000000000000000";

        await Assert.That(Convert.ToHexString(payload)).IsEqualTo(expectedTask + EmptyTrailer);
    }

    [Test]
    public async Task TradeMade_WritesLockItemSlotKeyAfterType()
    {
        var packet = new SCTradeMadePacket(ItemTaskType.Trade, [], []);
        var payload = packet.Write(new PacketStream()).GetBytes();

        await Assert.That(Convert.ToHexString(payload)).IsEqualTo("2F00000000000000000000");
    }

    [Test]
    public async Task RefurbishmentWritesBothPreviousAndCurrentScales()
    {
        var packet = new SCRefurbishmentResultPacket(73676460000001, 8000569, 107, 106, 111, 111);
        var payload = packet.Write(new PacketStream()).GetBytes();

        await Assert.That(packet.TypeId).IsEqualTo((ushort)0x1F1);
        await Assert.That(packet.Level).IsEqualTo((byte)5);
        await Assert.That(Convert.ToHexString(payload)).IsEqualTo("0101033A230243000039147A006B006A006F006F00");
    }

    private sealed class BankPacketSession : ISession
    {
        public IPAddress Ip => IPAddress.Loopback;
        public uint SessionId => 1;
        public Socket Socket => throw new NotSupportedException();
        public ushort Opcode { get; private set; }
        public byte[] Payload { get; private set; } = [];

        public void SendPacket(byte[] packet)
        {
            var decoded = EncryptionManager.Instance.StoCEncrypt(packet[4..]);
            Opcode = BinaryPrimitives.ReadUInt16LittleEndian(decoded.AsSpan(2));
            Payload = decoded[4..];
        }

        public void AddAttribute(string name, object attribute) => throw new NotSupportedException();
        public object GetAttribute(string name) => throw new NotSupportedException();
        public void ClearAttribute(string name) => throw new NotSupportedException();
        public void Close() => throw new NotSupportedException();
    }
}
