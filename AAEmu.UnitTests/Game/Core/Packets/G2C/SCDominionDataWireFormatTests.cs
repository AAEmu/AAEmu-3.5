using AAEmu.Commons.Network;
using AAEmu.Game.Models.Game;

namespace AAEmu.UnitTests.Game.Core.Packets.G2C;

public class SCDominionDataWireFormatTests
{
    [Test]
    public async Task ObjIdIsAThreeByteBcBeforeTheTerritoryBlock()
    {
        var data = new DominionData
        {
            ZoneId = 33,
            ExpeditionId = 1683,
            House = 1,
            TaxRate = 50,
            NationalMonumentDbId = 0,
            NationalMonumentX = 0,
            NationalMonumentY = 0,
            NationalMonumentZ = 0,
            ObjId = 0x18F,
            TerritoryData = new DominionTerritoryData
            {
                Id = 1,
                Id2 = 4771,
                MaxDominionBuildings = 35,
                MaxGates = 1,
                MaxKeeps = 1,
                MaxWalls = 50,
                RadiusDeclare = 250,
                RadiusDominion = 110,
                RadiusOffenseHq = 100,
                RadiusSiege = 250
            },
            SiegeTimers = new DominionSiegeTimers
            {
                Durations = [0, 0, 0, 0, 604800],
                Bdm = 2400,
                SiegePeriod = 5,
                UnkData = new DominionUnkData { UnkIds = [] },
                Unk2Data = new DominionUnkData { UnkIds = [] }
            }
        };

        var bytes = data.Write(new PacketStream()).GetBytes();

        // zone 2, expedition 4, house 4, tax 4, x 8, y 8, z 4, 5 ints 20, 5 dates 40,
        // national tax 2, monument db id 8, monument x/y/z 20 = 124.
        await Assert.That(Convert.ToHexString(bytes, 124, 3)).IsEqualTo("8F0100");
        await Assert.That(BitConverter.ToUInt32(bytes, 127)).IsEqualTo(1u);
        await Assert.That(BitConverter.ToUInt32(bytes, 131)).IsEqualTo(4771u);
        await Assert.That(bytes[135]).IsEqualTo((byte)35);
    }
}
