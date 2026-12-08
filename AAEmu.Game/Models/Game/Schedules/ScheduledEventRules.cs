namespace AAEmu.Game.Models.Game.Schedules;

/// <summary>Edge and text rules of the scheduled-event banners.</summary>
public static class ScheduledEventRules
{
    /// <summary>The client reads messages into a 0x80-byte buffer (0x7f characters + NUL).</summary>
    public const int MaxMessageLength = 0x7f;

    /// <summary>Events that became active between the two snapshots.</summary>
    public static IEnumerable<int> Started(IReadOnlySet<int> previous, IReadOnlySet<int> current) =>
        current.Except(previous);

    /// <summary>Events that stopped being active between the two snapshots.</summary>
    public static IEnumerable<int> Ended(IReadOnlySet<int> previous, IReadOnlySet<int> current) =>
        previous.Except(current);

    /// <summary>Trims a banner text to the client's fixed buffer.</summary>
    public static string ClampMessage(string message)
    {
        if (string.IsNullOrEmpty(message))
            return string.Empty;
        return message.Length <= MaxMessageLength ? message : message[..MaxMessageLength];
    }
}
