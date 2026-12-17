using AAEmu.Game.Models.Game.AI;

namespace AAEmu.UnitTests.Game.Models.Game.AI;

public class FlyingHeightRulesTests
{
    [Test]
    public async Task KeepsRequestedAltitude_WhenAboveGround()
    {
        var z = FlyingHeightRules.Resolve(requestedZ: 672.7f, spawnerZ: 672.7f, groundZ: 670f, ownZ: 672.7f);
        await Assert.That(z).IsEqualTo(672.7f);
    }

    [Test]
    public async Task LiftsAboveTerrain_WhenHillIsHigherThanFlightPlane()
    {
        var z = FlyingHeightRules.Resolve(requestedZ: 672.7f, spawnerZ: 672.7f, groundZ: 678f, ownZ: 672.7f);
        await Assert.That(z).IsEqualTo(678f);
    }

    [Test]
    public async Task FallsBackToSpawner_WhenRequestedAltitudeMissing()
    {
        var z = FlyingHeightRules.Resolve(requestedZ: 0f, spawnerZ: 672.7f, groundZ: 670f, ownZ: 500f);
        await Assert.That(z).IsEqualTo(672.7f);
    }

    [Test]
    public async Task KeepsDesired_WhenNoGroundData()
    {
        var z = FlyingHeightRules.Resolve(requestedZ: 672.7f, spawnerZ: 0f, groundZ: null, ownZ: 0f);
        await Assert.That(z).IsEqualTo(672.7f);
    }

    [Test]
    public async Task FallsBackToOwnAltitude_WhenSpawnerAndRequestedMissing()
    {
        var z = FlyingHeightRules.Resolve(requestedZ: 0f, spawnerZ: 0f, groundZ: 670f, ownZ: 673f);
        await Assert.That(z).IsEqualTo(673f);
    }
}
