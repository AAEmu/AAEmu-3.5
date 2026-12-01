using AAEmu.Commons.Network;
using AAEmu.Game.Models.Game.Skills;

namespace AAEmu.UnitTests.Game.Models.Game.Skills;

public class SynthesisSkillObjectTests
{
    [Test]
    public async Task ReadAndWritePreservesBothSelectedMaterials()
    {
        var captured = Convert.FromHexString("0981A946C8E3AB000001BE35CCE3AB0000FFFFFFFF00");
        var request = new PacketStream(captured);

        var support = SkillObject.ReadFrom(request, request.ReadByte());
        var response = support.Write(new PacketStream()).GetBytes();

        await Assert.That(request.LeftBytes).IsEqualTo(0);
        await Assert.That(support is SkillObjectItemEvolvingSupport
        {
            FirstMaterialId: 188994806000001,
            SecondMaterialId: 188994872000001,
            ChangeIndex: -1,
            AutoUseAaPoint: false
        }).IsTrue();
        await Assert.That(Convert.ToHexString(response)).IsEqualTo(Convert.ToHexString(captured));
    }
}
