using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.Chat;

namespace AAEmu.UnitTests.Game.Models.Game.Chat;

public class ChatChannelTests
{
    [Test]
    public async Task ConcurrentMembershipChangesKeepEveryAcknowledgedJoinAndLeave()
    {
        var channel = new ChatChannel();
        var characters = new Character[96];
        for (var index = 0; index < characters.Length; index++)
            characters[index] = new Character(null) { Name = $"Member{index}" };

        var joins = 0;
        var leaves = 0;
        for (var iteration = 0; iteration < 16; iteration++)
        {
            Parallel.ForEach(characters, character =>
            {
                if (channel.JoinChannel(character))
                    Interlocked.Increment(ref joins);
            });
            await Assert.That(channel.SendMessage(null, "all members joined")).IsEqualTo(characters.Length);
            var joinedMembers = channel.Members;

            Parallel.ForEach(characters, character =>
            {
                if (channel.LeaveChannel(character))
                    Interlocked.Increment(ref leaves);
            });
            await Assert.That(channel.SendMessage(null, "all members left")).IsEqualTo(0);
            await Assert.That(joinedMembers.Count).IsEqualTo(characters.Length);
        }

        await Assert.That(joins).IsEqualTo(characters.Length * 16);
        await Assert.That(leaves).IsEqualTo(joins);
    }
}
