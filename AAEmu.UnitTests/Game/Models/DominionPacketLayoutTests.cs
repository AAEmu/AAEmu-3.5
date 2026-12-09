using AAEmu.Commons.Network;
using AAEmu.Game.Models.Game;

namespace AAEmu.UnitTests.Game.Models;

public class DominionPacketLayoutTests
{
    [Test]
    public async Task TerritoryData_MatchesThe3503Rule()
    {
        var territory = new DominionTerritoryData
        {
            Id = 1,
            Id2 = 4771,
            MaxDominionBuildings = 35,
            MaxGates = 2,
            MaxKeeps = 3,
            MaxWalls = 4,
            RadiusDeclare = 250,
            RadiusDominion = 110,
            RadiusOffenseHq = 100,
            RadiusSiege = 251
        };

        var bytes = territory.Write(new PacketStream()).GetBytes();

        // d id, d id2, d maxDominionBuildings, b maxGates, b maxKeeps, b maxWalls,
        // h x4 radii.
        await Assert.That(Convert.ToHexString(bytes))
            .IsEqualTo("01000000A312000023000000020304FA006E006400FB00");
    }

    [Test]
    public async Task UnkData_AppendsTheOccupantPositionArray()
    {
        var empty = new DominionUnkData
        {
            Id = 1, ObjId = 2, X = 3.5f, Y = 4.5f, Z = 5.5f,
            Ni = 6, Nr = 7, Limit = 8, UnkIds = [9]
        };
        var withUnit = new DominionUnkData
        {
            Id = 1, ObjId = 2, X = 3.5f, Y = 4.5f, Z = 5.5f,
            Ni = 6, Nr = 7, Limit = 8, UnkIds = [9],
            Units = [(10, 11.5f, 12.5f, 13.5f)]
        };

        var emptyBytes = empty.Write(new PacketStream()).GetBytes();
        var unitBytes = withUnit.Write(new PacketStream()).GetBytes();

        // The count byte exists in both encodings; each unit adds bc objId + qx + qy + f z.
        await Assert.That(unitBytes.Length - emptyBytes.Length).IsEqualTo(23);
        await Assert.That(Convert.ToHexString(unitBytes[^23..^20])).IsEqualTo("0A0000");
        await Assert.That(Convert.ToHexString(unitBytes[^4..])).IsEqualTo("00005841");
    }
}
