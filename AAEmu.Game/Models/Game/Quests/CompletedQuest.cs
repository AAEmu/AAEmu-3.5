using System.Collections;

namespace AAEmu.Game.Models.Game.Quests;

public class CompletedQuest
{
    public uint Id { get; set; }
    public BitArray Body { get; set; }

    public CompletedQuest()
    {
    }

    public CompletedQuest(uint id)
    {
        Id = id;
        Body = new BitArray(64);
    }
}
