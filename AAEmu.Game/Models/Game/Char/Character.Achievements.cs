namespace AAEmu.Game.Models.Game.Char;

public partial class Character
{
    /// <summary>
    /// The record values achievement objectives are evaluated against.
    /// </summary>
    public CharacterRecords Records { get; private set; }

    /// <summary>
    /// The progress and completion state of the character's achievements.
    /// </summary>
    public CharacterAchievements Achievements { get; private set; }

    private void InitializeAchievementState()
    {
        Records = new CharacterRecords(this);
        Achievements = new CharacterAchievements(this);
    }
}
