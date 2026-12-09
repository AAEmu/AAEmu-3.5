using System.Numerics;
using AAEmu.Game.Models.Game.AI;
using AAEmu.Game.Models.Game.NpcGroup;

namespace AAEmu.UnitTests.Game.Models.Game.AI;

public class NpcGroupFormationTests
{
    private static NpcGroupMember Member(float tension, float x = 0, float y = 0, float z = 0) => new()
    {
        FormationTension = tension,
        FormationOffsetX = x,
        FormationOffsetY = y,
        FormationOffsetZ = z
    };

    [Test]
    public async Task MissingTensionFallsBackToOneMetre()
    {
        await Assert.That(NpcGroupFormation.Tension(Member(0))).IsEqualTo(1f);
        await Assert.That(NpcGroupFormation.Tension(Member(-2))).IsEqualTo(1f);
        await Assert.That(NpcGroupFormation.Tension(Member(2.5f))).IsEqualTo(2.5f);
    }

    [Test]
    public async Task StandingLeaderAddsTheSettleMargin()
    {
        var member = Member(2f);

        await Assert.That(NpcGroupFormation.Tolerance(member, leaderMoving: true)).IsEqualTo(2f);
        await Assert.That(NpcGroupFormation.Tolerance(member, leaderMoving: false)).IsEqualTo(2.5f);
    }

    [Test]
    public async Task FormationPointAddsTheAuthoredOffset()
    {
        var point = NpcGroupFormation.FormationPoint(new Vector3(10, 20, 30), Member(1, 2, -3, 4));

        await Assert.That(point).IsEqualTo(new Vector3(12, 17, 34));
    }
}
