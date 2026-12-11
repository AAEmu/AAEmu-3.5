using System.Buffers.Binary;

using AAEmu.Commons.Network;
using AAEmu.Game.Core.Managers;
using AAEmu.Game.Core.Packets.G2C;
using AAEmu.Game.Models.Game.Achievement;

namespace AAEmu.UnitTests.Game.Core.Packets.G2C;

/// <summary>Byte-level layouts of the five G2C achievement packets from the 3.5 wire audit.</summary>
public class AchievementPacketsTests
{
    private const uint FirstTierId = 1651;

    [Test]
    public async Task AchievementsPacket_WritesCountAndSixteenByteRows()
    {
        var achievements = new List<AchievementInfo>
        {
            new() { Id = FirstTierId, Amount = 3, Complete = DateTime.UnixEpoch.AddSeconds(0x11223344) },
            new() { Id = 1652, Amount = 10, Complete = default }
        };
        var packet = new SCAchievementsPacket(achievements);
        var payload = packet.Write(new PacketStream()).GetBytes();

        await Assert.That(packet.TypeId).IsEqualTo((ushort)0x08C);
        await Assert.That(Convert.ToHexString(payload)).IsEqualTo(
            "02000000" +
            "73060000030000004433221100000000" +
            "740600000A0000000000000000000000");
    }

    [Test]
    public async Task ChangedPacket_WritesIdThenAmount()
    {
        var packet = new SCAchievementChangedPacket(FirstTierId, 3);
        var payload = packet.Write(new PacketStream()).GetBytes();

        await Assert.That(packet.TypeId).IsEqualTo((ushort)0x23A);
        await Assert.That(Convert.ToHexString(payload)).IsEqualTo("7306000003000000");
    }

    [Test]
    public async Task CompletedPacket_WritesIdThenUnixSeconds()
    {
        var packet = new SCAchievementCompletedPacket(FirstTierId);
        var payload = packet.Write(new PacketStream()).GetBytes();

        await Assert.That(packet.TypeId).IsEqualTo((ushort)0x0B6);
        await Assert.That(payload.Length).IsEqualTo(12);
        await Assert.That(Convert.ToHexString(payload.AsSpan(0, 4))).IsEqualTo("73060000");
        await Assert.That(BinaryPrimitives.ReadInt64LittleEndian(payload.AsSpan(4))).IsGreaterThan(0);
    }

    [Test]
    public async Task ResetedPacket_WritesIdAmountAndUnixSeconds()
    {
        var packet = new SCAchievementResetedPacket(FirstTierId, 0);
        var payload = packet.Write(new PacketStream()).GetBytes();

        await Assert.That(packet.TypeId).IsEqualTo((ushort)0x010);
        await Assert.That(payload.Length).IsEqualTo(16);
        await Assert.That(Convert.ToHexString(payload.AsSpan(0, 8))).IsEqualTo("7306000000000000");
        await Assert.That(BinaryPrimitives.ReadInt64LittleEndian(payload.AsSpan(8))).IsGreaterThan(0);
    }

    [Test]
    [Arguments(true, "7306000001")]
    [Arguments(false, "7306000000")]
    public async Task ItemSentPacket_WritesIdThenMailFlag(bool byMail, string expected)
    {
        var packet = new SCAchievementItemSentPacket(FirstTierId, byMail);
        var payload = packet.Write(new PacketStream()).GetBytes();

        await Assert.That(packet.TypeId).IsEqualTo((ushort)0x282);
        await Assert.That(Convert.ToHexString(payload)).IsEqualTo(expected);
    }

    [Test]
    public async Task AchievementList_IsCappedAtFiftyEntriesPerPacket()
    {
        var maxEntries = AchievementManager.MaxEntriesPerPacket;

        await Assert.That(maxEntries).IsEqualTo(50);
    }
}
