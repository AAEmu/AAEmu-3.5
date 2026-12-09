using AAEmu.Game.GameData;

using Microsoft.Data.Sqlite;

namespace AAEmu.UnitTests.Game.GameData;

public class NationGameDataTests
{
    [Test]
    public async Task LoadsTheShippedMemberLimitsAndRelationConfig()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Data", "compact.sqlite3");
        if (!File.Exists(path))
            return;

        using var connection = new SqliteConnection($"Data Source={path};Mode=ReadOnly");
        connection.Open();
        NationGameData.Instance.Load(connection, connection);

        await Assert.That(NationGameData.Instance.MemberLimits.Count).IsEqualTo(7);
        await Assert.That(NationGameData.Instance.MaxMembersForDominions(0)).IsEqualTo(100);
        await Assert.That(NationGameData.Instance.MaxMembersForDominions(3)).IsEqualTo(200);

        var config = NationGameData.Instance.RelationConfig;
        await Assert.That(config).IsNotNull();
        await Assert.That(config!.ItemId).IsEqualTo(26880u);
        await Assert.That(config.DefaultMemberCount).IsEqualTo(100);
    }
}
