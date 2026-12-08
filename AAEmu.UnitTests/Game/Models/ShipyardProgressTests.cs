using AAEmu.Game.Models.Game.Shipyard;

namespace AAEmu.UnitTests.Game.Models;

public class ShipyardProgressTests
{
    private static Shipyard MakeShipyard()
    {
        var template = new ShipyardsTemplate { Id = 1, MainModelId = 900 };
        template.ShipyardSteps[0] = new ShipyardSteps { Step = 0, ModelId = 901, NumActions = 3 };
        template.ShipyardSteps[1] = new ShipyardSteps { Step = 1, ModelId = 902, NumActions = 2 };

        return new Shipyard
        {
            Template = template,
            ShipyardData = new ShipyardData { TemplateId = template.Id }
        };
    }

    [Test]
    public async Task RestoreProgress_SetsStepActionAndModel()
    {
        var shipyard = MakeShipyard();
        shipyard.RestoreProgress(1, 2);

        await Assert.That(shipyard.CurrentStep).IsEqualTo(1);
        await Assert.That(shipyard.NumAction).IsEqualTo(2);
        await Assert.That(shipyard.ModelId).IsEqualTo(902u);
        await Assert.That(shipyard.ShipyardData.Step).IsEqualTo(1);
    }

    [Test]
    public async Task RestoreProgress_InvalidStepFallsBackAndBaldUsesMainModel()
    {
        var shipyard = MakeShipyard();
        shipyard.RestoreProgress(99, -3);
        await Assert.That(shipyard.CurrentStep).IsEqualTo(0);
        await Assert.That(shipyard.NumAction).IsEqualTo(0);

        var launched = MakeShipyard();
        launched.RestoreProgress(-1, 0);
        await Assert.That(launched.CurrentStep).IsEqualTo(-1);
        await Assert.That(launched.ModelId).IsEqualTo(900u);
    }
}
