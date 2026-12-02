using AAEmu.Commons.Network;
using AAEmu.Game.Models.Game.Skills;
using AAEmu.Game.Core.Packets.G2C;
using AAEmu.Game.Models.Game.Items.Actions;

namespace AAEmu.UnitTests.Game.Models.Game.Skills;

public class SocketingSkillObjectTests
{
    [Test]
    public async Task SocketingTaskUsesTheCapturedReason()
    {
        var stream = new SCItemTaskSuccessPacket(ItemTaskType.Socketing, new List<ItemTask>(), []).Write(new PacketStream());

        await Assert.That(stream.GetBytes()[0]).IsEqualTo((byte)101);
    }

    [Test]
    public async Task SocketingObjectReadsAndEchoesTheCapturedSingleInstallation()
    {
        const string captured = "0B000100000000";
        var stream = new PacketStream(Convert.FromHexString(captured));
        var skillObject = SkillObject.ReadFrom(stream, stream.ReadByte());

        await Assert.That(stream.LeftBytes).IsEqualTo(0);
        await Assert.That(Convert.ToHexString(skillObject.Write(new PacketStream()).GetBytes())).IsEqualTo(captured);
    }
}
