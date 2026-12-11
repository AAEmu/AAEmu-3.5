namespace AAEmu.Game.Models.Game.Char;

/// <summary>Тип ответа сервера на операцию с пресетами способностей.</summary>
public enum AbilitySetResponseType : sbyte
{
    Failed = 0,
    Saved = 1,
    Changed = 2,
    Deleted = 3
}
