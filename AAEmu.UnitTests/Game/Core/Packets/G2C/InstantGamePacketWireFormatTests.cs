using AAEmu.Commons.Network;
using AAEmu.Game.Core.Network.Connections;
using AAEmu.Game.Core.Packets.C2G;
using AAEmu.Game.Core.Packets.G2C;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.InstantGame;
using AAEmu.Game.Models.Game.InstantGame.Static;
using AAEmu.Game.Models.Game.World;

namespace AAEmu.UnitTests.Game.Core.Packets.G2C;

public class InstantGamePacketWireFormatTests
{
    [Test]
    public async Task Applied_WritesMatchBeforeResult()
    {
        var packet = new SCAppliedToInstantGamePacket(7, InstantCorps.Any);
        var body = packet.Write(new PacketStream()).GetBytes();

        await Assert.That(Convert.ToHexString(body)).IsEqualTo("0700000002000000");
    }

    [Test]
    public async Task JoinRequest_ReadsTheQualifiedIdWithoutAnAcceptByte()
    {
        var character = new Character(null);
        var packet = new CSJoinInstantGamePacket { Connection = new GameConnection(null) { ActiveChar = character } };
        var body = new PacketStream(Convert.FromHexString("3169C8002E0100000000000000"));

        packet.Read(body);

        await Assert.That(body.Pos).IsEqualTo(8);
    }

    [Test]
    public async Task Joined_WritesOnlyInstanceRuleSetAndCorps()
    {
        var packet = new SCInstantGameJoinedPacket(new ZoneInstanceId(302, 304), InstantCorps.Corps2, new GameRuleSet { Id = 30 });
        var body = packet.Write(new PacketStream()).GetBytes();

        await Assert.That(Convert.ToHexString(body)).IsEqualTo("2E010000300100001E00000001");
    }

    [Test]
    public async Task Start_WritesDelayAndFirstRoundAfterTheTwoTimestamps()
    {
        var packet = new SCInstantGameStartPacket(new ZoneInstanceId(302, 302), 13162832, 13142832);
        var body = packet.Write(new PacketStream()).GetBytes();

        await Assert.That(Convert.ToHexString(body)).IsEqualTo("2E0100002E010000308BC80050D9C800D007000001000000");
    }

    [Test]
    public async Task Ready_WritesTheArenaInstance()
    {
        var packet = new SCInstantGameReadyPacket(new ZoneInstanceId(302, 304));
        var body = packet.Write(new PacketStream()).GetBytes();

        await Assert.That(packet.TypeId).IsEqualTo((ushort)0x1F3);
        await Assert.That(Convert.ToHexString(body)).IsEqualTo("2E01000030010000");
    }
}
