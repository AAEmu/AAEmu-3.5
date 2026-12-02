using System.Text.RegularExpressions;

using MySql.Data.MySqlClient;
using NLog;

namespace AAEmu.Commons.Utils.Updater;

internal static partial class MySqlDatabaseUpdater
{
    internal const string ResourcePrefix = "AAEmu.MySql.Updates.";
    private const string ExecutionStarted = "Execution started; completion was not confirmed.";
    private const string ReplaySafe = "-- AAEmu: replay-safe";
    private const string Transactional = "-- AAEmu: transactional";
    private const string LegacyBaselineRecord = "Initialized";
    private static Logger Logger { get; } = LogManager.GetCurrentClassLogger();

    internal static void CreateUpdatesTable(MySqlConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS `updates` (
              `script_name` varchar(255) NOT NULL,
              `installed` tinyint NOT NULL DEFAULT '0',
              `install_date` datetime NOT NULL,
              `last_error` text NOT NULL,
              PRIMARY KEY (`script_name`)
            ) ENGINE=InnoDB COMMENT='Table containing SQL update script information' COLLATE='utf8mb4_general_ci'
            """;
        command.ExecuteNonQuery();
    }

    internal static void RecordBaseline(MySqlConnection connection, string moduleName, MySqlTransaction transaction)
    {
        foreach (var fileName in ReadBaseline(moduleName))
            WriteRecord(connection, fileName, installed: true, error: string.Empty, transaction: transaction);
    }

    private static HashSet<string> ReadBaseline(string moduleName)
    {
        var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using var baseline = MySqlSchemaBootstrap.OpenResource("mysql-bootstrap-baseline.txt");
        while (baseline.ReadLine() is { } fileName)
        {
            if (BelongsToModule(fileName, moduleName))
                files.Add(fileName);
        }

        return files;
    }

    internal static void WriteRecord(MySqlConnection connection, string script, bool installed, string error, MySqlTransaction transaction = null)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            REPLACE INTO `updates` (script_name, installed, install_date, last_error)
            VALUES (@script, @installed, UTC_TIMESTAMP(), @error)
            """;
        command.Parameters.AddWithValue("@script", script);
        command.Parameters.AddWithValue("@installed", installed ? 1 : 0);
        command.Parameters.AddWithValue("@error", error);
        command.ExecuteNonQuery();
    }

    internal static void Run(MySqlConnection connection, string moduleName, string updatesDirectory, bool autoApply)
    {
        var scripts = FindScripts(moduleName, updatesDirectory);
        var journal = ReadJournal(connection);
        if (journal.Count == 0)
        {
            CheckUnversionedBaseline(connection, moduleName);
            CreateUpdatesTable(connection);
            using (var transaction = connection.BeginTransaction())
            {
                RecordBaseline(connection, moduleName, transaction);
                transaction.Commit();
            }

            journal = ReadJournal(connection);
        }

        HashSet<string> legacyBaseline = null;
        var pending = new List<(string Name, string Sql, string LastError)>();
        foreach (var (name, path) in scripts)
        {
            journal.TryGetValue(name, out var record);
            if (record.Installed)
            {
                if (record.Error != LegacyBaselineRecord)
                    continue;

                // Earlier versions stamped every discovered filename on a journal-less import.
                // Those records are evidence of installation only for a recognized baseline.
                if (legacyBaseline == null)
                {
                    CheckUnversionedBaseline(connection, moduleName);
                    legacyBaseline = ReadBaseline(moduleName);
                }

                if (legacyBaseline.Contains(name))
                    continue;
            }

            using var embedded = path == null ? MySqlSchemaBootstrap.OpenResource($"Updates.{name}") : null;
            pending.Add((name, embedded?.ReadToEnd() ?? File.ReadAllText(path), record.Error));
        }

        if (pending.Count == 0)
            return;

        Logger.Warn("Pending updates for '{0}': {1}", connection.Database, string.Join(", ", pending.ConvertAll(update => update.Name)));
        if (!autoApply)
        {
            Console.Write("Type YES to install pending MySQL updates, SKIP if they were verified and applied manually, or press Enter to quit: ");
            var answer = Console.ReadLine();
            if (answer == "SKIP")
            {
                using var transaction = connection.BeginTransaction();
                foreach (var update in pending)
                    WriteRecord(connection, update.Name, installed: true, error: "Verified manually", transaction: transaction);
                transaction.Commit();
                return;
            }

            if (answer != "YES")
                throw new InvalidOperationException($"Pending MySQL updates for '{connection.Database}' were not approved.");
        }

        // Check the whole batch before running any migration.
        foreach (var (name, sql, lastError) in pending)
        {
            if (UnsafeStatements().IsMatch(sql))
                throw new InvalidOperationException($"MySQL update '{name}' for '{connection.Database}' contains a table or database removal, or switches schemas. Apply a data-preserving migration manually before recording it in the journal.");

            if (!HasDirective(sql, ReplaySafe) && !HasDirective(sql, Transactional) && !string.IsNullOrEmpty(lastError))
                throw new InvalidOperationException($"MySQL update '{name}' for '{connection.Database}' may have been partly applied. Verify or complete it manually before recording it in the journal. Last attempt: {lastError}");
        }

        foreach (var (name, sql, _) in pending)
        {
            var transactional = HasDirective(sql, Transactional);
            var replaySafe = HasDirective(sql, ReplaySafe);
            try
            {
                if (!transactional && !replaySafe)
                    WriteRecord(connection, name, installed: false, error: ExecutionStarted);

                using var transaction = transactional ? connection.BeginTransaction() : null;
                using var command = connection.CreateCommand();
                command.Transaction = transaction;
                command.CommandText = sql;
                command.ExecuteNonQuery();
                WriteRecord(connection, name, installed: true, error: string.Empty, transaction: transaction);
                transaction?.Commit();
                Logger.Info("Installed MySQL update '{0}' in '{1}'.", name, connection.Database);
            }
            catch (Exception exception)
            {
                try
                {
                    var error = !transactional && !replaySafe ? $"{ExecutionStarted} {exception.Message}" : exception.Message;
                    WriteRecord(connection, name, installed: false, error: error);
                }
                catch (Exception journalException)
                {
                    Logger.Error(journalException, "Could not record failure of MySQL update '{0}'.", name);
                }

                throw new InvalidOperationException($"MySQL update '{name}' failed in '{connection.Database}': {exception.Message}", exception);
            }
        }
    }

    private static Dictionary<string, (bool Installed, string Error)> ReadJournal(MySqlConnection connection)
    {
        var journal = new Dictionary<string, (bool Installed, string Error)>(StringComparer.OrdinalIgnoreCase);
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT script_name, installed, last_error FROM `updates`";
        try
        {
            using var reader = command.ExecuteReader();
            while (reader.Read())
                journal.Add(reader.GetString(0), (reader.GetInt32(1) > 0, reader.GetString(2)));
        }
        catch (MySqlException exception) when (exception.Number == 1146)
        {
            // A schema imported before automatic installation has no journal.
        }

        return journal;
    }

    private static void CheckUnversionedBaseline(MySqlConnection connection, string moduleName)
    {
        // Old manual snapshots have no journal. Recognize the last baseline changes before
        // adopting it instead of marking every discovered migration as completed.
        using var command = connection.CreateCommand();
        command.CommandText = moduleName == "aaemu_login" ? """
            SELECT COUNT(*) = 4 FROM information_schema.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND
              ((TABLE_NAME = 'users' AND COLUMN_NAME IN ('banned', 'ban_reason', 'korea_challenge_hash'))
                OR (TABLE_NAME = 'user_2fa' AND COLUMN_NAME = 'enabled_methods'))
            """ : """
            SELECT COUNT(*) = 11 FROM information_schema.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND
              ((TABLE_NAME = 'characters' AND COLUMN_NAME IN ('died_in_pvp', 'died_in_pvp_war_zone', 'penaltied_exp', 'heir_exp'))
                OR (TABLE_NAME = 'character_active_buffs' AND COLUMN_NAME IN ('caster_kind', 'caster_life'))
                OR (TABLE_NAME = 'accounts' AND COLUMN_NAME IN ('auction_post_allowed', 'auction_post_changed_at'))
                OR (TABLE_NAME IN ('character_high_abilities', 'skill_active_types') AND COLUMN_NAME = 'owner')
                OR (TABLE_NAME = 'character_skill_cooldowns' AND COLUMN_NAME = 'character_id'))
            """;
        if (!Convert.ToBoolean(command.ExecuteScalar()))
            throw new InvalidOperationException($"Cannot determine the migration baseline of existing MySQL database '{connection.Database}'. Restore its updates journal or verify and migrate the schema to the bundled baseline before startup.");
    }

    private static SortedDictionary<string, string> FindScripts(string moduleName, string updatesDirectory)
    {
        var scripts = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var resource in typeof(MySqlDatabaseUpdater).Assembly.GetManifestResourceNames())
        {
            if (resource.StartsWith(ResourcePrefix, StringComparison.Ordinal))
            {
                var name = resource[ResourcePrefix.Length..];
                if (BelongsToModule(name, moduleName))
                    scripts.Add(name, null);
            }
        }

        if (scripts.Count == 0)
            throw new InvalidOperationException($"No MySQL updates for '{moduleName}' were bundled in the server.");

        // Keep support for SQL files added by the installation. Packaged scripts are authoritative.
        if (AddLocalScripts(updatesDirectory, moduleName, scripts))
            return scripts;

        for (var directory = new DirectoryInfo(updatesDirectory).Parent?.Parent?.Parent; directory != null; directory = directory.Parent)
        {
            if (AddLocalScripts(Path.Combine(directory.FullName, "SQL", "updates"), moduleName, scripts))
                break;
        }

        return scripts;
    }

    private static bool AddLocalScripts(string directory, string moduleName, SortedDictionary<string, string> scripts)
    {
        if (!Directory.Exists(directory))
            return false;

        var matched = false;
        foreach (var path in Directory.GetFiles(directory, "*.sql"))
        {
            var name = Path.GetFileName(path).ToLowerInvariant();
            if (BelongsToModule(name, moduleName))
            {
                scripts.TryAdd(name, path);
                matched = true;
            }
        }

        return matched;
    }

    private static bool BelongsToModule(string name, string moduleName)
    {
        var token = name.IndexOf('_');
        return token >= 0 && name.EndsWith(".sql", StringComparison.Ordinal) &&
            (name.AsSpan(token + 1).StartsWith($"{moduleName}_", StringComparison.Ordinal) ||
             name.AsSpan(token + 1).SequenceEqual($"{moduleName}.sql"));
    }

    private static bool HasDirective(string sql, string directive) =>
        sql.AsSpan().TrimStart().StartsWith(directive.AsSpan(), StringComparison.Ordinal);

    [GeneratedRegex(@"(?:\A|[;\r\n])\s*(?:DROP\s+(?:TABLE|SCHEMA|DATABASE)\b|TRUNCATE\b|USE\s)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex UnsafeStatements();
}
