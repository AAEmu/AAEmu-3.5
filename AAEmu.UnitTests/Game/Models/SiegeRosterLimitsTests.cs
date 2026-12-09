using AAEmu.Game.Models.Game.World.Zones;

namespace AAEmu.UnitTests.Game.Models;

public class SiegeRosterLimitsTests
{
    private static SiegeSetting Setting(uint defenders, uint reinforcements) => new()
    {
        NumDefenders = defenders,
        NumReinforcements = reinforcements
    };

    [Test]
    public async Task DefenderWithoutReinforcementsUsesTheSameCap()
    {
        var limits = SiegeRosterLimits.FromSetting(Setting(50, 0));

        await Assert.That(limits.Ni).IsEqualTo((byte)50);
        await Assert.That(limits.Nr).IsEqualTo((byte)50);
        await Assert.That(limits.HasReinforcements).IsFalse();
        await Assert.That(limits.DefenderCap(false)).IsEqualTo(50);
        await Assert.That(limits.DefenderCap(true)).IsEqualTo(50);
        await Assert.That(limits.AttackerCap).IsEqualTo(50);
    }

    [Test]
    public async Task DefenderWaveRaisesTheCap()
    {
        var limits = SiegeRosterLimits.FromSetting(Setting(40, 10));

        await Assert.That(limits.Ni).IsEqualTo((byte)40);
        await Assert.That(limits.Nr).IsEqualTo((byte)50);
        await Assert.That(limits.HasReinforcements).IsTrue();
        await Assert.That(limits.DefenderCap(false)).IsEqualTo(40);
        await Assert.That(limits.DefenderCap(true)).IsEqualTo(50);
        await Assert.That(limits.AttackerCap).IsEqualTo(50);
    }

    [Test]
    public async Task CapsAreClampedToTheNativeCapacity()
    {
        var limits = SiegeRosterLimits.FromSetting(Setting(uint.MaxValue, uint.MaxValue));

        await Assert.That(limits.Ni).IsEqualTo((byte)SiegeRosterLimits.NativeCapacity);
        await Assert.That(limits.Nr).IsEqualTo((byte)SiegeRosterLimits.NativeCapacity);
    }

    [Test]
    public async Task NrIsNeverBelowNi()
    {
        var limits = SiegeRosterLimits.FromSetting(Setting(70, 0));

        await Assert.That(limits.Ni).IsEqualTo((byte)70);
        await Assert.That(limits.Nr).IsEqualTo((byte)70);
    }

    [Test]
    public async Task NativeFallbackIsOneHundredPerSide()
    {
        await Assert.That(SiegeRosterLimits.Native.Ni).IsEqualTo((byte)100);
        await Assert.That(SiegeRosterLimits.Native.Nr).IsEqualTo((byte)100);
        await Assert.That(SiegeRosterLimits.Native.HasReinforcements).IsFalse();
    }
}
