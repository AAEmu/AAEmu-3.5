using System.Security.Cryptography;
using System.Text;

using MySql.Data.MySqlClient;
using NLog;

namespace AAEmu.Commons.Utils.Updater;

public static class MySqlSchemaBootstrap
{
    private const int UnknownDatabase = 1049;
    private const string BootstrapRecord = "aaemu/schema-bootstrap";
    private const string ResourcePrefix = "AAEmu.MySql.";
    private static Logger Logger { get; } = LogManager.GetCurrentClassLogger();

    /// <summary>
    /// Opens a startup connection and installs the bundled schema when needed.
    /// Disposing the connection releases the server-side lock for this schema.
    /// </summary>
    public static MySqlConnection Open(string connectionString, string moduleName)
    {
        return Open(connectionString, moduleName, out _);
    }

    public static void Initialize(string connectionString, string moduleName, bool autoApply)
    {
        Initialize(connectionString, moduleName, autoApply, Path.Combine(AppContext.BaseDirectory, "SQL", "updates"));
    }

    internal static void Initialize(string connectionString, string moduleName, bool autoApply, string updatesDirectory)
    {
        using var connection = Open(connectionString, moduleName, out var installedSchema);
        MySqlDatabaseUpdater.Run(connection, moduleName, updatesDirectory, autoApply || installedSchema);
    }

    private static MySqlConnection Open(string connectionString, string moduleName, out bool installedSchema)
    {
        if (moduleName is not ("aaemu_game" or "aaemu_login"))
            throw new ArgumentOutOfRangeException(nameof(moduleName));

        var builder = new MySqlConnectionStringBuilder(connectionString);
        var database = builder.Database;
        if (string.IsNullOrWhiteSpace(database))
            throw new InvalidOperationException("Configure a MySQL database name before starting the server.");

        builder.Database = string.Empty;
        builder.Pooling = false;
        builder.AllowUserVariables = true;
        var connection = new MySqlConnection(builder.ConnectionString);
        try
        {
            connection.Open();
            AcquireLock(connection, database);
            var created = SelectDatabase(connection, database, moduleName);
            installedSchema = created || NeedsBootstrap(connection);
            if (installedSchema)
            {
                if (!created)
                    MySqlStartupPrivileges.CheckBootstrap(connection, database, moduleName);
                InstallSchema(connection, moduleName, database);
            }

            return connection;
        }
        catch (MySqlException exception) when (exception.Number is 1044 or 1045 or 1142 or 1143 or 1227 or 1419)
        {
            connection.Dispose();
            throw new InvalidOperationException($"MySQL denied access while preparing database '{database}'. Check the startup account's privileges. {exception.Message}", exception);
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    private static void AcquireLock(MySqlConnection connection, string database)
    {
        var lockName = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"aaemu-schema:{database.ToUpperInvariant()}")));
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT GET_LOCK(@name, 60)";
        command.CommandTimeout = 65;
        command.Parameters.AddWithValue("@name", lockName);
        if (command.ExecuteScalar() is not 1L and not 1)
            throw new InvalidOperationException($"Could not acquire the startup lock for MySQL database '{database}'.");
    }

    private static bool SelectDatabase(MySqlConnection connection, string database, string moduleName)
    {
        try
        {
            connection.ChangeDatabase(database);
            return false;
        }
        catch (MySqlException exception) when (exception.Number == UnknownDatabase)
        {
            MySqlStartupPrivileges.CheckBootstrap(connection, database, moduleName);
            var identifier = database.Replace("`", "``", StringComparison.Ordinal);
            using var command = connection.CreateCommand();
            command.CommandText = $"CREATE DATABASE `{identifier}`";
            command.ExecuteNonQuery();
            connection.ChangeDatabase(database);
            return true;
        }
    }

    private static bool NeedsBootstrap(MySqlConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT COUNT(*), COUNT(CASE WHEN TABLE_NAME = 'updates' THEN 1 END)
            FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_SCHEMA = DATABASE()
            """;
        long tableCount;
        using (var reader = command.ExecuteReader())
        {
            reader.Read();
            tableCount = reader.GetInt64(0);
            if (tableCount == 0)
                return true;
            if (reader.GetInt64(1) == 0)
                return false;
        }

        command.CommandText = "SELECT installed FROM `updates` WHERE script_name = @script";
        command.Parameters.AddWithValue("@script", BootstrapRecord);
        var state = command.ExecuteScalar();
        if (state != null)
            return Convert.ToInt32(state) == 0;
        if (tableCount != 1)
            return false;

        // A previous start can stop after creating the journal and before writing its first record.
        command.CommandText = "SELECT COUNT(*) FROM `updates`";
        command.Parameters.Clear();
        return Convert.ToInt64(command.ExecuteScalar()) == 0;
    }

    private static void InstallSchema(MySqlConnection connection, string moduleName, string database)
    {
        using var schema = OpenResource($"{moduleName}.sql");
        Logger.Info("Installing the initial MySQL schema in '{0}'.", database);
        MySqlDatabaseUpdater.CreateUpdatesTable(connection);
        MySqlDatabaseUpdater.WriteRecord(connection, BootstrapRecord, installed: false, error: string.Empty);

        using (var command = connection.CreateCommand())
        {
            command.CommandText = schema.ReadToEnd();
            command.ExecuteNonQuery();
            if (moduleName == "aaemu_game")
            {
                command.CommandText = "SET SESSION foreign_key_checks = DEFAULT";
                command.ExecuteNonQuery();
            }
        }

        InstallExampleData(connection, moduleName);

        // DDL commits implicitly. Keep the pending record until both the schema and its journal are ready.
        using var transaction = connection.BeginTransaction();
        MySqlDatabaseUpdater.RecordBaseline(connection, moduleName, transaction);
        MySqlDatabaseUpdater.WriteRecord(connection, BootstrapRecord, installed: true, error: string.Empty, transaction: transaction);
        transaction.Commit();
        Logger.Info("Initial MySQL schema installed in '{0}'.", database);
    }

    private static void InstallExampleData(MySqlConnection connection, string moduleName)
    {
        var resourceName = moduleName switch
        {
            "aaemu_game" => "Examples.example-ics-default-en.sql",
            "aaemu_login" => "Examples.test-user.sql",
            _ => throw new ArgumentOutOfRangeException(nameof(moduleName))
        };

        using var example = OpenResource(resourceName);
        Logger.Info("Installing bundled MySQL example data in '{0}'.", connection.Database);
        using var command = connection.CreateCommand();
        command.CommandText = example.ReadToEnd();
        command.ExecuteNonQuery();
        if (moduleName == "aaemu_game")
        {
            command.CommandText = "SET SESSION foreign_key_checks = DEFAULT";
            command.ExecuteNonQuery();
        }
    }

    internal static StreamReader OpenResource(string name)
    {
        var stream = typeof(MySqlSchemaBootstrap).Assembly.GetManifestResourceStream(ResourcePrefix + name)
            ?? throw new InvalidOperationException($"The bundled MySQL resource '{name}' is missing.");
        return new StreamReader(stream);
    }
}
