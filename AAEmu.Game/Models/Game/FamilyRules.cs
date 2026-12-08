namespace AAEmu.Game.Models.Game;

/// <summary>Membership rules of a family.</summary>
public static class FamilyRules
{
    /// <summary>Whether another character fits in a family of <paramref name="memberCount"/>.</summary>
    public static bool HasRoom(int memberCount) => memberCount < Family.MaxMembers;
}
