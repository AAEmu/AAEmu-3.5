using AAEmu.Commons.Network;
using AAEmu.Game.Core.Packets.G2C;
using AAEmu.Game.Models.Game;

namespace AAEmu.UnitTests.Game.Core.Packets.G2C;

public class SiegePacketWireFormatTests
{
    [Test]
    public async Task ReinforceIsOnlyTheZoneGroup()
    {
        var bytes = new SCSiegeReinforcePacket(33).Write(new PacketStream()).GetBytes();
        await Assert.That(Convert.ToHexString(bytes)).IsEqualTo("2100");
    }

    [Test]
    public async Task SiegeMemberLayoutMatchesTheReader()
    {
        var bytes = new SCSiegeMemberPacket(33, 0x11223344, 5, true)
            .Write(new PacketStream()).GetBytes();
        await Assert.That(Convert.ToHexString(bytes)).IsEqualTo("2100443322110500000001");
    }

    [Test]
    public async Task AlertStartsWithZoneAlertAndId()
    {
        var bytes = new SCSiegeAlertPacket(33, 2, 0x0A0B0C0D, "Al")
            .Write(new PacketStream()).GetBytes();
        await Assert.That(Convert.ToHexString(bytes)).StartsWith("2100020D0C0B0A");
        await Assert.That(Convert.ToHexString(bytes)).Contains("416C");
    }

    [Test]
    public async Task TaxChangedCarriesTheBalancedFlag()
    {
        var bytes = new SCDominionTaxChangedPacket(33, 100, 200, true)
            .Write(new PacketStream()).GetBytes();
        await Assert.That(Convert.ToHexString(bytes)).IsEqualTo("210064000000C800000001");
    }

    private static SCSiegeStatePacket State(uint newOwner, DateTime reignStart) =>
        new(33, new DominionTerritoryData(), new DominionSiegeTimers
        {
            UnkData = new DominionUnkData { UnkIds = [] },
            Unk2Data = new DominionUnkData { UnkIds = [] }
        }, newOwner, reignStart);

    [Test]
    public async Task SiegeStateOmitsTheReignStartWithoutAnOwner()
    {
        var bytes = State(0, DateTime.MinValue).Write(new PacketStream()).GetBytes();

        await Assert.That(Convert.ToHexString(bytes)).EndsWith("00000000");
    }

    [Test]
    public async Task SiegeStateAppendsTheReignStartForAnOwner()
    {
        var unowned = State(0, DateTime.MinValue).Write(new PacketStream()).GetBytes();
        var owned = State(77, new DateTime(2026, 12, 9, 12, 0, 0, DateTimeKind.Utc))
            .Write(new PacketStream()).GetBytes();

        await Assert.That(owned.Length - unowned.Length).IsEqualTo(8);
    }
}
