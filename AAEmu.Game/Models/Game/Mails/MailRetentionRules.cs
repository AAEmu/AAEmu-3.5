using AAEmu.Game.Models.Game;

namespace AAEmu.Game.Models.Game.Mails;

/// <summary>Mail retention rules (native windows: 5/30 days for player mail, 5/90 for system).</summary>
public static class MailRetentionRules
{
    /// <summary>Normal and express mail are player mail; every other type is system mail.</summary>
    public static bool IsPlayerMail(MailType type) => type is MailType.Normal or MailType.Express;

    /// <summary>Whether a mail is past its retention window at <paramref name="now"/>.</summary>
    public static bool IsExpired(MailType type, MailStatus status, bool hasUnclaimedAttachments,
        DateTime recvDate, DateTime openDate, DateTime now, MailConfig config)
    {
        if (config == null || recvDate == DateTime.MinValue || recvDate > now)
            return false;

        var playerMail = IsPlayerMail(type);
        // System mail has no player sender to return the escrow to; keep it until claimed unless
        // the operator opts into deleting it.
        if (hasUnclaimedAttachments && !playerMail && !config.DeleteSystemMailWithAttachments)
            return false;

        var read = status == MailStatus.Read && !hasUnclaimedAttachments;
        var days = playerMail
            ? read ? config.ReadRetentionDays : config.UnreadRetentionDays
            : read ? config.SystemReadRetentionDays : config.SystemUnreadRetentionDays;
        if (days <= 0)
            return false;

        // Read mail counts from the moment it was opened; unread mail (and mail with unclaimed
        // attachments) counts from receipt.
        var baseline = read && openDate != DateTime.MinValue ? openDate : recvDate;
        return now >= baseline.AddDays(days);
    }
}
