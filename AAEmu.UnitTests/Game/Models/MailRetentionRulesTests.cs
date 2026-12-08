using AAEmu.Game.Models.Game;
using AAEmu.Game.Models.Game.Mails;

namespace AAEmu.UnitTests.Game.Models;

public class MailRetentionRulesTests
{
    private static readonly DateTime Now = new(2026, 12, 9, 12, 0, 0, DateTimeKind.Utc);
    private static readonly MailConfig Config = new();

    private static bool Expired(MailType type, MailStatus status, bool unclaimed, int recvDaysAgo,
        int openDaysAgo = 0, MailConfig config = null)
    {
        var recv = Now.AddDays(-recvDaysAgo);
        var open = openDaysAgo > 0 ? Now.AddDays(-openDaysAgo) : DateTime.MinValue;
        return MailRetentionRules.IsExpired(type, status, unclaimed, recv, open, Now, config ?? Config);
    }

    [Test]
    public async Task UnreadPlayerMail_ExpiresAfterThirtyDays()
    {
        await Assert.That(Expired(MailType.Normal, MailStatus.Unread, false, 29)).IsFalse();
        await Assert.That(Expired(MailType.Normal, MailStatus.Unread, false, 31)).IsTrue();
        await Assert.That(Expired(MailType.Express, MailStatus.Unread, false, 31)).IsTrue();
    }

    [Test]
    public async Task ReadPlayerMail_UsesTheReadWindowFromOpenDate()
    {
        await Assert.That(Expired(MailType.Normal, MailStatus.Read, false, 100, openDaysAgo: 4)).IsFalse();
        await Assert.That(Expired(MailType.Normal, MailStatus.Read, false, 100, openDaysAgo: 6)).IsTrue();
    }

    [Test]
    public async Task UnclaimedAttachments_KeepTheUnreadWindow()
    {
        await Assert.That(Expired(MailType.Normal, MailStatus.Read, true, 29, openDaysAgo: 100)).IsFalse();
        await Assert.That(Expired(MailType.Normal, MailStatus.Read, true, 31, openDaysAgo: 100)).IsTrue();
    }

    [Test]
    public async Task SystemMailWithUnclaimedAttachments_IsKeptByDefault()
    {
        await Assert.That(Expired(MailType.BattlefieldReward, MailStatus.Unread, true, 365)).IsFalse();

        var strict = new MailConfig { DeleteSystemMailWithAttachments = true };
        await Assert.That(Expired(MailType.BattlefieldReward, MailStatus.Unread, true, 91, config: strict)).IsTrue();
    }

    [Test]
    public async Task ReadSystemMail_UsesTheSystemReadWindow()
    {
        await Assert.That(Expired(MailType.BattlefieldReward, MailStatus.Read, false, 100, openDaysAgo: 4)).IsFalse();
        await Assert.That(Expired(MailType.BattlefieldReward, MailStatus.Read, false, 100, openDaysAgo: 6)).IsTrue();
    }

    [Test]
    public async Task ZeroWindow_DisablesExpiry()
    {
        var disabled = new MailConfig { UnreadRetentionDays = 0 };
        await Assert.That(Expired(MailType.Normal, MailStatus.Unread, false, 365, config: disabled)).IsFalse();
    }
}
