using AAEmu.Game.Models.Game.Units;

namespace AAEmu.UnitTests.Game.Models;

public class PortalRulesTests
{
    [Test]
    public async Task CanUse_AfterCooldown_IsTrue()
    {
        var now = new DateTime(2026, 12, 9, 12, 0, 0, DateTimeKind.Utc);
        await Assert.That(PortalRules.CanUse(false, now, now)).IsTrue();
        await Assert.That(PortalRules.CanUse(false, now, now - TimeSpan.FromSeconds(1))).IsTrue();
    }

    [Test]
    public async Task CanUse_DuringCooldown_IsFalse()
    {
        var now = new DateTime(2026, 12, 9, 12, 0, 0, DateTimeKind.Utc);
        await Assert.That(PortalRules.CanUse(false, now, now + TimeSpan.FromSeconds(9))).IsFalse();
    }

    [Test]
    public async Task CanUse_PendingTeleport_IsFalse()
    {
        var now = new DateTime(2026, 12, 9, 12, 0, 0, DateTimeKind.Utc);
        await Assert.That(PortalRules.CanUse(true, now, now)).IsFalse();
    }
}
