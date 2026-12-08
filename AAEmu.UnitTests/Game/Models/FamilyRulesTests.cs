using AAEmu.Game.Models.Game;

namespace AAEmu.UnitTests.Game.Models;

public class FamilyRulesTests
{
    [Test]
    public async Task HasRoom_UpToSevenMembers_IsTrue()
    {
        await Assert.That(FamilyRules.HasRoom(0)).IsTrue();
        await Assert.That(FamilyRules.HasRoom(Family.MaxMembers - 1)).IsTrue();
    }

    [Test]
    public async Task HasRoom_EightMembers_IsFalse()
    {
        await Assert.That(Family.MaxMembers).IsEqualTo(8);
        await Assert.That(FamilyRules.HasRoom(Family.MaxMembers)).IsFalse();
        await Assert.That(FamilyRules.HasRoom(Family.MaxMembers + 1)).IsFalse();
    }
}
