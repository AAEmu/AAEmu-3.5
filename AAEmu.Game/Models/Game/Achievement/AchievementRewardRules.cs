namespace AAEmu.Game.Models.Game.Achievement;

/// <summary>
/// What an achievement pays when it is earned. The 3.5 content carries an item
/// (<c>item_id</c>/<c>item_num</c>); titles are not part of the 3.5 achievement rows.
/// </summary>
/// <param name="ItemId">The reward item, or 0.</param>
/// <param name="ItemCount">How many of it.</param>
public readonly record struct AchievementReward(uint ItemId, int ItemCount)
{
    public bool HasItem => ItemId != 0 && ItemCount > 0;
}

/// <summary>
/// What an achievement is worth, and where its item goes.
/// </summary>
/// <remarks>
/// The item goes to the bag when the whole stack fits and by mail when it does not, which is what
/// the client's "the reward was sent" packet distinguishes (<c>byMail</c>). The bag path uses
/// <c>SkillEffectGainItem</c> so the container publishes the stack; the neutral task type writes
/// nothing to the client.
/// </remarks>
public static class AchievementRewardRules
{
    /// <summary>The reward the content states for an achievement.</summary>
    public static AchievementReward RewardOf(Achievements achievement) => achievement == null
        ? default
        : new AchievementReward(
            achievement.ItemId,
            (int)Math.Clamp(achievement.ItemNum, 0u, int.MaxValue));

    /// <summary>Whether that many of an item have to be mailed rather than put in the bag.</summary>
    public static bool GoesToMail(int freeSpaceForItem, int itemCount) => freeSpaceForItem < itemCount;

    /// <summary>
    /// The overflow letter's sender. A leading dot is a locale table, not a display name: the client
    /// runs <c>locale.mail&lt;sender&gt;.&lt;text&gt;</c>, and <c>achievementNew</c> localizes title
    /// and body through <c>X2Achievement:GetAchievementName</c>.
    /// </summary>
    public const string OverflowMailSender = ".achievementNew";

    /// <summary>The locale call the client runs for the letter's title.</summary>
    public static string OverflowMailTitle(uint achievementId) => $"title({achievementId})";

    /// <summary>The locale call the client runs for the letter's body.</summary>
    public static string OverflowMailBody(uint achievementId) => $"body({achievementId})";
}
