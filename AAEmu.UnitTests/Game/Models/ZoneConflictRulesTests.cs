using AAEmu.Game.Models.Game.World.Zones;

namespace AAEmu.UnitTests.Game.Models;

public class ZoneConflictRulesTests
{
    [Test]
    public async Task StartsInConflict_OpenZoneWithoutKillCounter_IsTrue()
    {
        await Assert.That(ZoneConflictRules.StartsInConflict(false, [0, 0, 0, 0, 0])).IsTrue();
    }

    [Test]
    public async Task StartsInConflict_ZoneWithAnyKillCounter_IsFalse()
    {
        await Assert.That(ZoneConflictRules.StartsInConflict(false, [0, 0, 5, 0, 0])).IsFalse();
    }

    [Test]
    public async Task StartsInConflict_ClosedZone_IsFalse()
    {
        await Assert.That(ZoneConflictRules.StartsInConflict(true, [0, 0, 0, 0, 0])).IsFalse();
    }
}
