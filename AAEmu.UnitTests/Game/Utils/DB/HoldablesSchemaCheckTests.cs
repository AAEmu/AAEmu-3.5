using System.Globalization;
using System.Text;

using AAEmu.Game.Utils.DB;

using Microsoft.Data.Sqlite;

namespace AAEmu.UnitTests.Game.Utils.DB;

public class HoldablesSchemaCheckTests
{
    [Test]
    public async Task EnsureColumns_RollsBackAllSchemaChangesWhenAnAddFails()
    {
        var directory = Directory.CreateTempSubdirectory("aaemu-holdables-");
        try
        {
            using var connection = OpenDatabase(directory.FullName);
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT compile_options FROM pragma_compile_options WHERE compile_options LIKE 'MAX_COLUMN=%';";
            var option = (string)command.ExecuteScalar();
            var maxColumns = int.Parse(option.AsSpan("MAX_COLUMN=".Length), CultureInfo.InvariantCulture);

            // Leave room for only the first of the two missing animation columns.
            var schema = new StringBuilder("CREATE TABLE holdables (id INTEGER, anim_r1_id INT, anim_l1_id INT, anim_r2_id INT, anim_l2_id INT");
            for (var column = 5; column < maxColumns - 1; column++)
                schema.Append($", extra_{column} INT");
            schema.Append("); INSERT INTO holdables (id, anim_r1_id) VALUES (10, 123);");
            command.CommandText = schema.ToString();
            command.ExecuteNonQuery();

            HoldablesSchemaCheck.EnsureColumns(directory.FullName);

            command.CommandText = "SELECT count(*) FROM pragma_table_info('holdables') WHERE name IN ('anim_r3_id', 'anim_l3_id');";
            await Assert.That((long)command.ExecuteScalar()).IsEqualTo(0L);
            command.CommandText = "SELECT anim_r1_id FROM holdables WHERE id = 10;";
            await Assert.That((long)command.ExecuteScalar()).IsEqualTo(123L);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task EnsureColumns_PreservesExistingAnimationIdsOnRestart(bool generatedColumn)
    {
        var directory = Directory.CreateTempSubdirectory("aaemu-holdables-");
        try
        {
            using var connection = OpenDatabase(directory.FullName);
            using var command = connection.CreateCommand();
            command.CommandText = generatedColumn
                ? "CREATE TABLE holdables (id INTEGER, ANIM_R1_ID INT GENERATED ALWAYS AS (id + 113)); INSERT INTO holdables (id) VALUES (10);"
                : "CREATE TABLE holdables (id INTEGER, ANIM_R1_ID INT); INSERT INTO holdables VALUES (10, 123);";
            command.ExecuteNonQuery();

            HoldablesSchemaCheck.EnsureColumns(directory.FullName);
            HoldablesSchemaCheck.EnsureColumns(directory.FullName);

            command.CommandText = "SELECT ANIM_R1_ID FROM holdables WHERE id = 10;";
            await Assert.That((long)command.ExecuteScalar()).IsEqualTo(123L);
            command.CommandText = "SELECT anim_l1_id + anim_r2_id + anim_l2_id + anim_r3_id + anim_l3_id FROM holdables WHERE id = 10;";
            await Assert.That((long)command.ExecuteScalar()).IsEqualTo(0L);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static SqliteConnection OpenDatabase(string directory)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(directory, "compact.sqlite3"),
            Pooling = false
        }.ToString());
        connection.Open();
        return connection;
    }
}
