using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.Units;

namespace AAEmu.UnitTests.Game.Models.Game.Char;

public class CharacterCooldownPersistenceTests
{
    private static DateTime Now => new(2026, 12, 9, 12, 0, 0, DateTimeKind.Utc);

    [Test]
    public async Task RestoreSkillKeepsTheLongerExpiry()
    {
        var cooldowns = new UnitCooldowns();

        CharacterSkillCooldownPersistence.RestoreSkill(cooldowns, 21001, Now.AddMinutes(5), Now);
        CharacterSkillCooldownPersistence.RestoreSkill(cooldowns, 21001, Now.AddMinutes(10), Now);
        CharacterSkillCooldownPersistence.RestoreSkill(cooldowns, 21001, Now.AddMinutes(-1), Now);

        await Assert.That(cooldowns.Cooldowns[21001]).IsEqualTo(Now.AddMinutes(10));
    }

    [Test]
    public async Task RestoreTagKeepsTheLongerExpiry()
    {
        var cooldowns = new UnitCooldowns();

        CharacterSkillCooldownPersistence.RestoreTag(cooldowns, 144, Now.AddMinutes(5), Now);
        CharacterSkillCooldownPersistence.RestoreTag(cooldowns, 144, Now.AddMinutes(10), Now);

        await Assert.That(cooldowns.GetTagCooldowns()[144]).IsEqualTo(Now.AddMinutes(10));
    }

    [Test]
    public async Task ExpiredRowsAreIgnored()
    {
        var cooldowns = new UnitCooldowns();

        CharacterSkillCooldownPersistence.RestoreSkill(cooldowns, 21001, Now.AddSeconds(-1), Now);
        CharacterSkillCooldownPersistence.RestoreTag(cooldowns, 144, Now.AddSeconds(-1), Now);

        await Assert.That(cooldowns.Cooldowns.ContainsKey(21001)).IsFalse();
        await Assert.That(cooldowns.GetTagCooldowns().ContainsKey(144)).IsFalse();
    }

    [Test]
    public async Task RestoredEndsAreUtc()
    {
        var cooldowns = new UnitCooldowns();

        CharacterSkillCooldownPersistence.RestoreSkill(cooldowns, 21001,
            DateTime.SpecifyKind(Now.AddMinutes(5), DateTimeKind.Unspecified), Now);
        CharacterSkillCooldownPersistence.RestoreTag(cooldowns, 144,
            DateTime.SpecifyKind(Now.AddMinutes(5), DateTimeKind.Unspecified), Now);

        await Assert.That(cooldowns.Cooldowns[21001].Kind).IsEqualTo(DateTimeKind.Utc);
        await Assert.That(cooldowns.GetTagCooldowns()[144].Kind).IsEqualTo(DateTimeKind.Utc);
    }
}
