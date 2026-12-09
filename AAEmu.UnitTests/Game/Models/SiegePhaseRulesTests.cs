using AAEmu.Game.Models.Game.World.Zones;

namespace AAEmu.UnitTests.Game.Models;

public class SiegePhaseRulesTests
{
    private static SiegeSchedule Sample() => new()
    {
        ZoneGroupId = 33,
        StartAuctionWeekday = 2, StartAuctionHour = 18, StartAuctionMin = 30,
        StartDeclareWeekday = 4, StartDeclareHour = 18, StartDeclareMin = 30,
        StartWarmupWeekday = 6, StartWarmupHour = 16, StartWarmupMin = 30,
        StartSiegeWeekday = 6, StartSiegeHour = 17, StartSiegeMin = 0,
        SiegeHours = 1, SiegeMins = 30
    };

    private static DateTime Utc(int day, int hour, int minute = 0) =>
        new(2026, 12, day, hour, minute, 0, DateTimeKind.Utc);

    [Test]
    public async Task Monday_IsPeaceUntilTheAuction()
    {
        var (phase, until) = SiegePhaseRules.GetPhase(Sample(), Utc(7, 12));
        await Assert.That(phase).IsEqualTo(SiegePhase.Peace);
        await Assert.That(until).IsEqualTo(Utc(8, 18, 30));
    }

    [Test]
    public async Task Tuesday_AuctionStartsAt1830()
    {
        var before = SiegePhaseRules.GetPhase(Sample(), Utc(8, 18, 29));
        await Assert.That(before.Phase).IsEqualTo(SiegePhase.Peace);

        var (phase, until) = SiegePhaseRules.GetPhase(Sample(), Utc(8, 18, 30));
        await Assert.That(phase).IsEqualTo(SiegePhase.Auction);
        await Assert.That(until).IsEqualTo(Utc(10, 18, 30));
    }

    [Test]
    public async Task Thursday_DeclareThenSaturdayWarmupAndSiege()
    {
        await Assert.That(SiegePhaseRules.GetPhase(Sample(), Utc(10, 18, 30)).Phase)
            .IsEqualTo(SiegePhase.Declare);
        await Assert.That(SiegePhaseRules.GetPhase(Sample(), Utc(12, 16, 30)).Phase)
            .IsEqualTo(SiegePhase.Warmup);

        var (phase, until) = SiegePhaseRules.GetPhase(Sample(), Utc(12, 17));
        await Assert.That(phase).IsEqualTo(SiegePhase.Siege);
        await Assert.That(until).IsEqualTo(Utc(12, 18, 30));
    }

    [Test]
    public async Task AfterTheSiege_PeaceReturnsUntilTheNextAuction()
    {
        var (phase, until) = SiegePhaseRules.GetPhase(Sample(), Utc(12, 18, 30));
        await Assert.That(phase).IsEqualTo(SiegePhase.Peace);
        await Assert.That(until).IsEqualTo(Utc(15, 18, 30));

        var (sundayPhase, sundayUntil) = SiegePhaseRules.GetPhase(Sample(), Utc(13, 12));
        await Assert.That(sundayPhase).IsEqualTo(SiegePhase.Peace);
        await Assert.That(sundayUntil).IsEqualTo(Utc(15, 18, 30));
    }

    [Test]
    public async Task NullSchedule_IsTimelessPeace()
    {
        var (phase, until) = SiegePhaseRules.GetPhase(null, Utc(8, 12));
        await Assert.That(phase).IsEqualTo(SiegePhase.Peace);
        await Assert.That(until).IsEqualTo(DateTime.MaxValue);
    }

    [Test]
    public async Task PhaseStartIsTheTransitionThatOpenedIt()
    {
        await Assert.That(SiegePhaseRules.GetPhaseStart(Sample(), Utc(8, 18, 30)))
            .IsEqualTo(Utc(8, 18, 30));
        await Assert.That(SiegePhaseRules.GetPhaseStart(Sample(), Utc(12, 17, 30)))
            .IsEqualTo(Utc(12, 17));
    }

    [Test]
    public async Task CycleDurationsCoverTheWholeWeek()
    {
        var cycle = SiegePhaseRules.GetCycle(Sample(), Utc(12, 17, 30));

        await Assert.That(cycle.AuctionStart).IsEqualTo(Utc(8, 18, 30));
        await Assert.That(cycle.SiegeStart).IsEqualTo(Utc(12, 17));
        await Assert.That(cycle.SiegeEnd).IsEqualTo(Utc(12, 18, 30));
        await Assert.That(cycle.Durations).IsEquivalentTo(new[]
        {
            2 * 24 * 3600,
            2 * 24 * 3600 - 2 * 3600,
            30 * 60,
            90 * 60,
            3 * 24 * 3600
        });
        await Assert.That(cycle.Durations.Sum()).IsEqualTo(7 * 24 * 3600);
    }

    [Test]
    public async Task PeaceAfterTheSiegeKeepsTheSameCycle()
    {
        var cycle = SiegePhaseRules.GetCycle(Sample(), Utc(12, 19));

        await Assert.That(cycle.AuctionStart).IsEqualTo(Utc(8, 18, 30));
        await Assert.That(cycle.PeaceEnd).IsEqualTo(Utc(15, 18, 30));
    }
}
