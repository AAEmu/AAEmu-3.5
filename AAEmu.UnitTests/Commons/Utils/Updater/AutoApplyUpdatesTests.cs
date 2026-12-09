using AAEmu.Commons.Models;
using AAEmu.Game.Models;
using AAEmu.Login.Models;

namespace AAEmu.UnitTests.Commons.Utils.Updater;

public class AutoApplyUpdatesTests
{
    [Test]
    public async Task GameDefaultsToAutomaticUpdates()
    {
        await Assert.That(new AAEmu.Game.Models.AppConfiguration.DBConnections().AutoApplyUpdates).IsTrue();
    }

    [Test]
    public async Task LoginDefaultsToAutomaticUpdates()
    {
        var connections = new DBConnectionsConfig
        {
            MySQLProvider = new MySqlConnectionSettings()
        };

        await Assert.That(connections.AutoApplyUpdates).IsTrue();
    }
}
