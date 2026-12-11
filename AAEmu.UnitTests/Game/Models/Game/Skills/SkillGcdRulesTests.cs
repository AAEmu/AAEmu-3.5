using AAEmu.Game.Models.Game.Skills;

namespace AAEmu.UnitTests.Game.Models.Game.Skills;

/// <summary>
/// The shared GCD authored by 3.5 skills: 13282 (custom 200), 18131 (700), 10501 (500) and 10135
/// (default only). <c>default_gcd</c> no longer discards a custom length.
/// </summary>
public class SkillGcdRulesTests
{
    [Test]
    public async Task CustomGcd_WinsOverTheDefaultGcd()
    {
        // Old Cast() overwrote 200 with 1000; the authored recovery must win.
        await Assert.That(SkillGcdRules.ResolveSharedGcd(200, true, 0, false)).IsEqualTo(200);
        await Assert.That(SkillGcdRules.ResolveSharedGcd(700, true, 0, false)).IsEqualTo(700);
    }

    [Test]
    public async Task WeaponSpeed_ScalesAnAuthoredCustomGcd()
    {
        // The pure rule keeps the weapon-speed slot; the live 3.5 caller passes 0 (stage 1).
        await Assert.That(SkillGcdRules.ResolveSharedGcd(700, true, 1200, false)).IsEqualTo(840);
    }

    [Test]
    public async Task DefaultGcd_UsesTheCastersServerDefault()
    {
        await Assert.That(SkillGcdRules.ResolveSharedGcd(0, true, 0, true)).IsEqualTo(1500);
        await Assert.That(SkillGcdRules.ResolveSharedGcd(0, true, 0, false)).IsEqualTo(1000);
        await Assert.That(SkillGcdRules.ResolveSharedGcd(0, false, 0, true)).IsEqualTo(1500);
    }

    [Test]
    public async Task WeaponSpeed_AloneSuppliesTheLength()
    {
        await Assert.That(SkillGcdRules.ResolveSharedGcd(0, false, 1100, false)).IsEqualTo(1100);
        await Assert.That(SkillGcdRules.ResolveSharedGcd(0, true, 1100, false)).IsEqualTo(1100);
    }
}
