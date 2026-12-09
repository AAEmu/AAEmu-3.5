using AAEmu.Game.Models.Game.DoodadObj;

namespace AAEmu.UnitTests.Game.Models;

public class DoodadOccupancyRulesTests
{
    [Test]
    public async Task OnceOneMan_ClampsToASingleSeat()
    {
        await Assert.That(DoodadOccupancyRules.EffectiveSpace(true, 4)).IsEqualTo(1);
    }

    [Test]
    public async Task NormalAttachment_KeepsTheAuthoredSpace()
    {
        await Assert.That(DoodadOccupancyRules.EffectiveSpace(false, 4)).IsEqualTo(4);
        await Assert.That(DoodadOccupancyRules.EffectiveSpace(false, 0)).IsEqualTo(1);
    }
}
