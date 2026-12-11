using AAEmu.Game.Models.Game.Achievement;

namespace AAEmu.UnitTests.Game.Models.Achievement;

/// <summary>The 3.5 achievement reward is an item; titles and season cases do not exist there.</summary>
public class AchievementRewardRulesTests
{
    [Test]
    [Arguments(0u, 0u, false)]
    [Arguments(36007u, 0u, false)]
    [Arguments(36007u, 1u, true)]
    public async Task RewardOf_OnlyCountsARealItemStack(uint itemId, uint itemNum, bool hasItem)
    {
        var achievement = new Achievements { Id = 1651, ItemId = itemId, ItemNum = itemNum };

        var reward = AchievementRewardRules.RewardOf(achievement);

        await Assert.That(reward.ItemId).IsEqualTo(itemId);
        await Assert.That(reward.ItemCount).IsEqualTo((int)itemNum);
        await Assert.That(reward.HasItem).IsEqualTo(hasItem);
    }

    [Test]
    public async Task RewardOf_ClampsALargeStackToIntRange()
    {
        var achievement = new Achievements { ItemId = 36007, ItemNum = uint.MaxValue };

        var reward = AchievementRewardRules.RewardOf(achievement);

        await Assert.That(reward.ItemCount).IsEqualTo(int.MaxValue);
        await Assert.That(reward.HasItem).IsTrue();
    }

    [Test]
    public async Task RewardOf_NullHasNoItem()
    {
        await Assert.That(AchievementRewardRules.RewardOf(null).HasItem).IsFalse();
    }

    [Test]
    [Arguments(0, 1, true)]
    [Arguments(1, 1, false)]
    [Arguments(5, 5, false)]
    [Arguments(6, 5, false)]
    public async Task GoesToMail_OnlyWhenTheStackDoesNotFit(int freeSpace, int itemCount, bool byMail)
    {
        await Assert.That(AchievementRewardRules.GoesToMail(freeSpace, itemCount)).IsEqualTo(byMail);
    }

    [Test]
    public async Task OverflowLetter_UsesTheClientLocaleCalls()
    {
        await Assert.That(AchievementRewardRules.OverflowMailSender).IsEqualTo(".achievementNew");
        await Assert.That(AchievementRewardRules.OverflowMailTitle(1651)).IsEqualTo("title(1651)");
        await Assert.That(AchievementRewardRules.OverflowMailBody(1651)).IsEqualTo("body(1651)");
    }
}
