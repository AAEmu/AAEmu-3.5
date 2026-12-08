namespace AAEmu.Game.Models.Game.Duels;

/// <summary>Validation rules for duel requests and acceptance.</summary>
public static class DuelRules
{
    /// <summary>Distance from the duel flag at which a duelist surrenders (75 m, native).</summary>
    public const float SurrenderDistance = 75f;

    /// <summary>Maximum challenger/challenged distance at request and accept (150 m).</summary>
    public const float RequestRange = 2f * SurrenderDistance;

    /// <summary>Whether a challenge between two characters is allowed.</summary>
    public static bool CanRequest(bool sameCharacter, bool challengerInDuel, bool challengedInDuel,
        bool sameWorld, float distance)
    {
        return !sameCharacter
               && !challengerInDuel
               && !challengedInDuel
               && sameWorld
               && distance <= RequestRange;
    }
}
