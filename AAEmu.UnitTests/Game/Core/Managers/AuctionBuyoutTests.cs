using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Reflection;

using AAEmu.Commons.Cryptography;
using AAEmu.Commons.Network;
using AAEmu.Commons.Network.Core;
using AAEmu.Commons.Utils;
using AAEmu.Game.Core.Managers;
using AAEmu.Game.Core.Managers.Id;
using AAEmu.Game.Core.Managers.World;
using AAEmu.Game.Core.Network.Connections;
using AAEmu.Game.Models.Game.Auction;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.Items;

namespace AAEmu.UnitTests.Game.Core.Managers;

[NotInParallel]
public class AuctionBuyoutTests
{
    [Test]
    [Arguments(20_000L, true)]
    [Arguments(500L, false)]
    public async Task BuyoutConfirmsThePaidSaleAndKeepsAnUnfundedLot(long money, bool succeeds)
    {
        var buyer = new Character(null) { Money = money, Id = 1, Name = "Ash" };
        EncryptionManager.Instance.Load();
        var session = new AuctionPacketSession();
        buyer.Connection = new GameConnection(session) { AccountId = 1, ActiveChar = buyer };
        var item = new Item(1) { Id = 101, TemplateId = 8008, Count = 1 };
        var itemManager = Mock.Of<IItemManager>();
        itemManager.GetItemByItemId(item.Id).Returns(item);
        var names = new NameManager();
        names.AddCharacter(buyer.Id, buyer.Name, 1);
        var locale = new LocalizationManager();
        var mailIds = Mock.Of<IMailIdManager>();
        mailIds.GetNextId().Returns(10000u);
        var mail = new MailManager(mailIds.Object, names, itemManager.Object, null, Mock.Of<IWorldManager>().Object, null, locale);
        var manager = new AuctionManager(itemManager.Object, names, Mock.Of<IAuctionIdManager>().Object, locale, null, null);
        var lot = new AuctionLot
        {
            Id = 42, Item = item, DirectMoney = 11220, ClientName = "", EndTime = DateTime.UtcNow.AddMinutes(1)
        };
        manager.AddAuctionLot(lot);
        var previous = new List<(FieldInfo Field, object Value)>();
        try
        {
            Install(names);
            Install(locale);
            Install(mail);
            Parallel.Invoke(Bid, Bid);

            await Assert.That(buyer.Money).IsEqualTo(succeeds ? 8780L : money);
            await Assert.That(manager.AuctionLots.ContainsKey(lot.Id)).IsEqualTo(!succeeds);
            await Assert.That(mail.GetMailById(10000)?.Body.Attachments.Contains(item) ?? false).IsEqualTo(succeeds);
            await Assert.That(session.Packets.Count).IsEqualTo(2);
            if (succeeds)
            {
                await Assert.That(session.Packets[0].Opcode).IsEqualTo((ushort)0x024);
                await Assert.That(session.Packets[0].Payload[0]).IsEqualTo((byte)0x2D);
                await Assert.That(session.Packets[1].Opcode).IsEqualTo((ushort)0x264);
                var ack = new PacketStream(session.Packets[1].Payload);
                var bid = new AuctionBid();
                bid.Read(ack);
                await Assert.That(bid.LotId).IsEqualTo(lot.Id);
                await Assert.That(bid.BidderId).IsEqualTo(buyer.Id);
                await Assert.That(bid.BidderName).IsEqualTo(buyer.Name);
                await Assert.That(bid.Money).IsEqualTo(11220);
                await Assert.That(ack.ReadBoolean()).IsTrue();
                await Assert.That(ack.ReadUInt32()).IsEqualTo(8008u);
            }
            else
            {
                foreach (var packet in session.Packets)
                    await Assert.That(packet.Opcode).IsEqualTo((ushort)0x0FE);
            }

            void Bid() => manager.BidOnAuctionLot(buyer, 0, 0, lot, new AuctionBid { LotId = lot.Id, Money = 11220 });
        }
        finally
        {
            foreach (var (field, value) in previous)
                field.SetValue(null, value);
        }

        void Install<T>(T instance) where T : Singleton<T>
        {
            var field = typeof(Singleton<T>).GetField("s_instance", BindingFlags.Static | BindingFlags.NonPublic)!;
            previous.Add((field, field.GetValue(null)));
            field.SetValue(null, instance);
        }
    }

    private sealed class AuctionPacketSession : ISession
    {
        public IPAddress Ip => IPAddress.Loopback;
        public uint SessionId => 1;
        public Socket Socket => throw new NotSupportedException();
        public List<(ushort Opcode, byte[] Payload)> Packets { get; } = [];

        public void SendPacket(byte[] packet)
        {
            var decoded = EncryptionManager.Instance.StoCEncrypt(packet[4..]);
            Packets.Add((BinaryPrimitives.ReadUInt16LittleEndian(decoded.AsSpan(2)), decoded[4..]));
        }

        public void AddAttribute(string name, object attribute) => throw new NotSupportedException();
        public object GetAttribute(string name) => throw new NotSupportedException();
        public void ClearAttribute(string name) => throw new NotSupportedException();
        public void Close() => throw new NotSupportedException();
    }
}
