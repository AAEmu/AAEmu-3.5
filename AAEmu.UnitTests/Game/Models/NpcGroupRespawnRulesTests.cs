using AAEmu.Game.Models.Game.AI;

namespace AAEmu.UnitTests.Game.Models;

public class NpcGroupRespawnRulesTests
{
    [Test]
    public async Task EnabledGroupWithALivingMember_RespawnsPartially()
    {
        await Assert.That(NpcGroupRespawnRules.ShouldRespawnMember(true, true, true)).IsTrue();
    }

    [Test]
    public async Task DisabledOrEmptyPack_UsesTheSlotRespawn()
    {
        await Assert.That(NpcGroupRespawnRules.ShouldRespawnMember(false, true, true)).IsFalse();
        await Assert.That(NpcGroupRespawnRules.ShouldRespawnMember(true, true, false)).IsFalse();
        await Assert.That(NpcGroupRespawnRules.ShouldRespawnMember(true, false, true)).IsFalse();
    }
}
