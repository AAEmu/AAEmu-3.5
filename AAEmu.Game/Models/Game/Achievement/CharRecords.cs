using AAEmu.Game.Models.Game.Achievement.Enums;

namespace AAEmu.Game.Models.Game.Achievement;

public partial class CharRecords
{
    public uint Id { get; set; }
    public CharRecordKind KindId { get; set; }

    /// <summary>
    /// First parameter of the record (the ability id for <c>AbilityLevel</c>, the quest category,
    /// the item template, ...). The content uses <c>-1</c> as its "no target" sentinel.
    /// </summary>
    public int Value1 { get; set; }

    /// <summary>Second parameter of the record (a level cap, a grade, a sub-context, ...).</summary>
    public int Value2 { get; set; }
}
