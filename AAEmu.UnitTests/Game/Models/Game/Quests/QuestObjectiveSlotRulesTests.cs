#nullable enable

using AAEmu.Game.Models.Game.Quests;

namespace AAEmu.UnitTests.Game.Models.Game.Quests;

public class QuestObjectiveSlotRulesTests
{
    [Test]
    public async Task FiveProgressComponents_GetFiveDistinctSlots()
    {
        // Quest 9000114 in the shipped 3.5 database has components 9000381..9000385.
        var slots = Enumerable.Range(0, 5)
            .Select(i => QuestObjectiveSlotRules.SlotForProgressComponent(i, QuestObjectiveSlotRules.MaxSlots))
            .ToArray();

        await Assert.That(slots).IsEquivalentTo([(byte)0, (byte)1, (byte)2, (byte)3, (byte)4]);
    }

    [Test]
    public async Task ProgressComponentBeyondTheJournalGetsNoSlot()
    {
        await Assert.That(QuestObjectiveSlotRules.SlotForProgressComponent(5, 5)).IsEqualTo(QuestObjectiveSlotRules.NoSlot);
        await Assert.That(QuestObjectiveSlotRules.SlotForProgressComponent(-1, 5)).IsEqualTo(QuestObjectiveSlotRules.NoSlot);
    }

    [Test]
    public async Task OtherObjectiveActs_UseOnlyTheRemainingSlots()
    {
        byte index = 3;

        await Assert.That(QuestObjectiveSlotRules.NextIndex(ref index, true, 5)).IsEqualTo((byte)3);
        await Assert.That(QuestObjectiveSlotRules.NextIndex(ref index, true, 5)).IsEqualTo((byte)4);
        await Assert.That(QuestObjectiveSlotRules.NextIndex(ref index, true, 5)).IsEqualTo(QuestObjectiveSlotRules.NoSlot);
        await Assert.That(index).IsEqualTo((byte)5);
    }

    [Test]
    public async Task NonObjectiveActs_DoNotConsumeSlots()
    {
        byte index = 1;

        await Assert.That(QuestObjectiveSlotRules.NextIndex(ref index, false, 5)).IsEqualTo(QuestObjectiveSlotRules.NoSlot);
        await Assert.That(index).IsEqualTo((byte)1);
    }
}
