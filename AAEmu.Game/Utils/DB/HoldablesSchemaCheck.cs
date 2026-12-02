using AAEmu.Commons.IO;

using Microsoft.Data.Sqlite;

using NLog;

namespace AAEmu.Game.Utils.DB;

/// <summary>
/// Defensive boot-time check that the `holdables` table in compact.sqlite3 has the
/// six attack-animation columns (anim_r1_id, anim_l1_id, anim_r2_id, anim_l2_id,
/// anim_r3_id, anim_l3_id) required by the Auto-Attack system.
///
/// The shipped ArcheAge compact.sqlite3 already contains these columns with real
/// data. This helper only matters if the user is running with a stripped/custom
/// SQLite that lacks them — in that case it adds them as INT columns defaulting to 0.
///
/// All ops are best-effort; failures are logged but never throw the server.
/// </summary>
public static class HoldablesSchemaCheck
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    private static readonly string[] RequiredColumns =
    [
        "anim_r1_id", "anim_l1_id",
        "anim_r2_id", "anim_l2_id",
        "anim_r3_id", "anim_l3_id"
    ];

    public static void EnsureColumns(string directory = "Data", string sqlite = "compact.sqlite3")
    {
        var dbPath = Path.Combine(FileManager.AppPath, directory, sqlite);
        if (!File.Exists(dbPath))
        {
            Logger.Warn("HoldablesSchemaCheck: {0} not found — skipping.", dbPath);
            return;
        }

        try
        {
            var settings = new SqliteConnectionStringBuilder
            {
                DataSource = dbPath,
                Mode = SqliteOpenMode.ReadOnly,
                Pooling = false
            };
            using (var readConnection = new SqliteConnection(settings.ToString()))
            {
                readConnection.Open();
                if (GetMissingColumns(readConnection).Count == 0)
                {
                    Logger.Info("HoldablesSchemaCheck: all 6 anim columns present, no migration needed.");
                    return;
                }
            }

            settings.Mode = SqliteOpenMode.ReadWrite;
            using var writeConnection = new SqliteConnection(settings.ToString());
            writeConnection.Open();
            using var transaction = writeConnection.BeginTransaction(deferred: false);
            // Another startup may have added the columns after the read-only check.
            var missing = GetMissingColumns(writeConnection, transaction);
            if (missing.Count == 0)
                return;

            using var alter = writeConnection.CreateCommand();
            alter.Transaction = transaction;
            foreach (var column in missing)
            {
                alter.CommandText = $"ALTER TABLE holdables ADD COLUMN {column} INT DEFAULT 0;";
                alter.ExecuteNonQuery();
            }

            transaction.Commit();
            Logger.Info("HoldablesSchemaCheck: added columns with animation IDs defaulting to 0: {0}", string.Join(", ", missing));
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "HoldablesSchemaCheck failed — server will continue without migration");
        }
    }

    private static List<string> GetMissingColumns(SqliteConnection connection, SqliteTransaction transaction = null)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "PRAGMA table_xinfo(holdables);";
        using var reader = command.ExecuteReader();

        var existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        while (reader.Read())
            existing.Add(reader.GetString(1));

        var missing = new List<string>();
        foreach (var column in RequiredColumns)
        {
            if (!existing.Contains(column))
                missing.Add(column);
        }

        return missing;
    }
}
