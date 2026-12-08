using Microsoft.Data.Sqlite;

using NLog;

using SQLitePCL;

namespace AAEmu.Game.Utils.DB;

internal static class CompactDatabasePatcher
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private static readonly delegate_authorizer s_denyTransactionControl = static (_, action, _, _, _, _) =>
        action == raw.SQLITE_TRANSACTION ? raw.SQLITE_DENY : raw.SQLITE_OK;

    internal static void Apply(string appPath)
    {
        // Client-side game data (compact.sqlite3).
        ApplyDatabase(appPath, "compact.sqlite3", Path.Combine(appPath, "SQL", "patches", "compact", "startup"));
        // Server-only tables that the 10.x game database ships but the client archive does not.
        ApplyDatabase(appPath, "compact.server.table.sqlite3",
            Path.Combine(appPath, "SQL", "patches", "server", "startup"));
    }

    private static void ApplyDatabase(string appPath, string databaseName, string directory)
    {
        if (!Directory.Exists(directory))
            return;

        var patches = Directory.GetFiles(directory, "*.sql");
        if (patches.Length == 0)
            return;

        Array.Sort(patches, StringComparer.Ordinal);
        var database = Path.Combine(appPath, "Data", databaseName);
        if (!File.Exists(database))
        {
            // A missing server table database is a data-install problem, not a reason to abort the
            // client patches; the game server reports the missing data when a loader asks for it.
            Logger.Warn("Skipping {0} patches: database {1} does not exist.", databaseName, database);
            return;
        }

        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = database,
            Mode = SqliteOpenMode.ReadWrite,
            Pooling = false
        }.ToString());
        connection.Open();

        using (var command = connection.CreateCommand())
        {
            command.CommandText = """
                                  CREATE TABLE IF NOT EXISTS sql_patches_applied (
                                      patch_name TEXT NOT NULL PRIMARY KEY,
                                      applied_at TEXT NOT NULL
                                  );
                                  """;
            command.ExecuteNonQuery();
        }

        foreach (var patch in patches)
        {
            var name = Path.GetFileName(patch);
            try
            {
                // Acquire the write lock before checking the journal so concurrent startups cannot run a patch twice.
                using var transaction = connection.BeginTransaction(deferred: false);
                using var command = connection.CreateCommand();
                command.Transaction = transaction;
                command.CommandText = "SELECT 1 FROM sql_patches_applied WHERE patch_name = $name;";
                command.Parameters.AddWithValue("$name", name);
                if (command.ExecuteScalar() != null)
                    continue;

                command.Parameters.Clear();
                command.CommandText = File.ReadAllText(patch);

                // Only this runner can commit or roll back the patch and its journal entry.
                var handle = connection.Handle;
                SqliteException.ThrowExceptionForRC(raw.sqlite3_set_authorizer(handle, s_denyTransactionControl, null), handle);
                try
                {
                    command.ExecuteNonQuery();
                }
                finally
                {
                    SqliteException.ThrowExceptionForRC(raw.sqlite3_set_authorizer(handle, (delegate_authorizer)null, null), handle);
                }

                command.CommandText = "INSERT INTO sql_patches_applied (patch_name, applied_at) VALUES ($name, CURRENT_TIMESTAMP);";
                command.Parameters.AddWithValue("$name", name);
                command.ExecuteNonQuery();
                transaction.Commit();
                Logger.Info("Applied {0} patch: {1}", databaseName, name);
            }
            catch (SqliteException ex)
            {
                throw new InvalidOperationException($"Failed to apply {databaseName} patch '{name}' to '{database}': {ex.Message}", ex);
            }
        }
    }
}
