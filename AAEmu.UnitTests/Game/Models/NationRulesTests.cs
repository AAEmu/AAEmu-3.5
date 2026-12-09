using System.Text.RegularExpressions;

using AAEmu.Game.Models.Game.Nation;

namespace AAEmu.UnitTests.Game.Models;

public class NationRulesTests
{
    private static readonly Regex NameRegex = new("^[a-zA-Z ]{3,32}$", RegexOptions.Compiled);

    private static List<NationMemberLimit> Limits() =>
    [
        new() { Id = 1, DominionCount = 0, MemberCount = 100 },
        new() { Id = 2, DominionCount = 1, MemberCount = 100 },
        new() { Id = 3, DominionCount = 2, MemberCount = 150 },
        new() { Id = 4, DominionCount = 3, MemberCount = 200 },
        new() { Id = 12, DominionCount = 4, MemberCount = 200 },
        new() { Id = 13, DominionCount = 5, MemberCount = 200 },
        new() { Id = 14, DominionCount = 6, MemberCount = 200 }
    ];

    [Test]
    public async Task MemberLimitUsesTheExactOrHighestLowerRow()
    {
        var limits = Limits();

        await Assert.That(NationRules.MaxMembersForDominions(limits, 0)).IsEqualTo(100);
        await Assert.That(NationRules.MaxMembersForDominions(limits, 2)).IsEqualTo(150);
        await Assert.That(NationRules.MaxMembersForDominions(limits, 5)).IsEqualTo(200);
        await Assert.That(NationRules.MaxMembersForDominions(limits, 7)).IsEqualTo(200);
        await Assert.That(NationRules.MaxMembersForDominions([], 3)).IsEqualTo(0);
    }

    [Test]
    public async Task NameNeedsTheAuthoredShape()
    {
        await Assert.That(NationRules.IsValidName("Iron Nation", NameRegex)).IsTrue();
        await Assert.That(NationRules.IsValidName("ab", NameRegex)).IsFalse();
        await Assert.That(NationRules.IsValidName("Nation123", NameRegex)).IsFalse();
        await Assert.That(NationRules.IsValidName(new string('a', 33), NameRegex)).IsFalse();
        await Assert.That(NationRules.IsValidName("", NameRegex)).IsFalse();
    }
}
