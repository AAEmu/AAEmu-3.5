using AAEmu.Commons.Utils.Updater;
using MySql.Data.MySqlClient;
using Xunit;

namespace AAEmu.Login.IntegrationTests;

public class MySqlSchemaBootstrapTests
{
    private static string? TestConnectionString => Environment.GetEnvironmentVariable("AAEMU_MYSQL_TEST_CONNECTION");
    public static bool HasTestDatabase => !string.IsNullOrWhiteSpace(TestConnectionString);

    [Theory(Skip = "Set AAEMU_MYSQL_TEST_CONNECTION to a disposable MySQL instance with schema creation rights.", SkipUnless = nameof(HasTestDatabase))]
    [InlineData("aaemu_login", "users", "2026-03-15_aaemu_login_user_2fa.sql", 1L)]
    [InlineData("aaemu_game", "characters", "2026-11-23_aaemu_game_character_buff_caster.sql", 0L)]
    public void MissingSchemaIsCreatedUnderTheConfiguredName(string module, string table, string update, long expectedRows)
    {
        using var database = new TestDatabase();

        using var connection = MySqlSchemaBootstrap.Open(database.ConnectionString, module);

        Assert.Equal(database.Name, Execute(connection, "SELECT DATABASE()"));
        Assert.Equal(expectedRows, Execute(connection, $"SELECT COUNT(*) FROM `{table}`"));
        Assert.Equal(1L, Execute(connection, $"SELECT COUNT(*) FROM `updates` WHERE script_name = '{update}' AND installed = 1"));
    }

    [Fact(Skip = "Set AAEMU_MYSQL_TEST_CONNECTION to a disposable MySQL instance with schema creation rights.", SkipUnless = nameof(HasTestDatabase))]
    public void FreshSchemasIncludeBundledExamplesOnce()
    {
        using var loginDatabase = new TestDatabase();
        MySqlSchemaBootstrap.Initialize(loginDatabase.ConnectionString, "aaemu_login", autoApply: true);
        MySqlSchemaBootstrap.Initialize(loginDatabase.ConnectionString, "aaemu_login", autoApply: true);

        using (var login = MySqlSchemaBootstrap.Open(loginDatabase.ConnectionString, "aaemu_login"))
        {
            Assert.Equal(1L, Execute(login, "SELECT COUNT(*) FROM `users` WHERE `username` = 'test'"));
        }

        using var gameDatabase = new TestDatabase();
        MySqlSchemaBootstrap.Initialize(gameDatabase.ConnectionString, "aaemu_game", autoApply: true);
        MySqlSchemaBootstrap.Initialize(gameDatabase.ConnectionString, "aaemu_game", autoApply: true);

        using var game = MySqlSchemaBootstrap.Open(gameDatabase.ConnectionString, "aaemu_game");
        Assert.Equal(1L, Execute(game, "SELECT COUNT(*) FROM `ics_menu` WHERE `id` = 2 AND `shop_id` = 2000003"));
        Assert.Equal(1L, Execute(game, "SELECT COUNT(*) FROM `ics_shop_items` WHERE `shop_id` = 2000000"));
        Assert.Equal(1L, Execute(game, "SELECT COUNT(*) FROM `ics_skus` WHERE `sku` = 1000000 AND `shop_id` = 2000000"));
    }

    [Fact(Skip = "Set AAEMU_MYSQL_TEST_CONNECTION to a disposable MySQL instance with schema creation rights.", SkipUnless = nameof(HasTestDatabase))]
    public void ExistingSchemaWithDataIsLeftForTheUpdater()
    {
        using var database = new TestDatabase();
        database.Create();
        using var existingConnection = new MySqlConnection(database.ConnectionString);
        existingConnection.Open();
        Execute(existingConnection, "CREATE TABLE `users` (`id` INT PRIMARY KEY); INSERT INTO `users` VALUES (7)");

        using var connection = MySqlSchemaBootstrap.Open(database.ConnectionString, "aaemu_login");

        Assert.Equal(7, Execute(connection, "SELECT id FROM `users`"));
        Assert.Equal(1L, Execute(connection, "SELECT COUNT(*) FROM information_schema.TABLES WHERE TABLE_SCHEMA = DATABASE()"));
    }

    [Fact(Skip = "Set AAEMU_MYSQL_TEST_CONNECTION to a disposable MySQL instance with schema creation rights.", SkipUnless = nameof(HasTestDatabase))]
    public async Task ConcurrentStartsInitializeAnEmptySchemaOnce()
    {
        using var database = new TestDatabase();
        database.Create();

        var starts = new Task<object>[2];
        for (var i = 0; i < starts.Length; i++)
        {
            starts[i] = Task.Run(() =>
            {
                using var connection = MySqlSchemaBootstrap.Open(database.ConnectionString, "aaemu_game");
                return Execute(connection, "SELECT COUNT(*) FROM `housings`");
            }, TestContext.Current.CancellationToken);
        }

        Assert.All(await Task.WhenAll(starts), count => Assert.Equal(12L, count));
    }

    [Fact(Skip = "Set AAEMU_MYSQL_TEST_CONNECTION to a disposable MySQL instance with schema creation rights.", SkipUnless = nameof(HasTestDatabase))]
    public void PendingBootstrapIsResumedAfterPartialSchemaCreation()
    {
        using var database = new TestDatabase();
        using (var connection = MySqlSchemaBootstrap.Open(database.ConnectionString, "aaemu_login"))
        {
            Execute(connection, """
                DROP TABLE `user_2fa`;
                DELETE FROM `updates` WHERE script_name = '2026-03-15_aaemu_login_user_2fa.sql';
                UPDATE `updates` SET installed = 0 WHERE script_name = 'aaemu/schema-bootstrap';
                """);
        }

        using var resumed = MySqlSchemaBootstrap.Open(database.ConnectionString, "aaemu_login");

        Assert.Equal(0L, Execute(resumed, "SELECT COUNT(*) FROM `user_2fa`"));
        Assert.Equal(1L, Execute(resumed, "SELECT COUNT(*) FROM `updates` WHERE script_name = '2026-03-15_aaemu_login_user_2fa.sql' AND installed = 1"));
    }

    [Fact(Skip = "Set AAEMU_MYSQL_TEST_CONNECTION to a disposable MySQL instance with schema creation rights.", SkipUnless = nameof(HasTestDatabase))]
    public void FreshGameSchemaAppliesPackagedUpdatesBeyondTheBaseline()
    {
        using var database = new TestDatabase();

        MySqlSchemaBootstrap.Initialize(database.ConnectionString, "aaemu_game", autoApply: false);

        using var connection = MySqlSchemaBootstrap.Open(database.ConnectionString, "aaemu_game");
        Assert.Equal(2L, Execute(connection, """
            SELECT COUNT(*) FROM `updates` WHERE installed = 1 AND script_name IN
                ('2026-12-02_aaemu_game_arena_visits.sql', '2026-12-02_aaemu_game_expedition_contribution_point.sql')
            """));
    }

    [Theory(Skip = "Set AAEMU_MYSQL_TEST_CONNECTION to a disposable MySQL instance with schema creation rights.", SkipUnless = nameof(HasTestDatabase))]
    [InlineData(false)]
    [InlineData(true)]
    public void ImportedGameSchemaAppliesNewUpdatesEvenWithLegacyJournalEntries(bool hasLegacyJournal)
    {
        using var database = new TestDatabase();
        using (var connection = MySqlSchemaBootstrap.Open(database.ConnectionString, "aaemu_game"))
        {
            Execute(connection, """
                DROP TABLE `character_arena_visits`;
                ALTER TABLE `expedition_members` DROP COLUMN `contribution_point`;
                INSERT INTO `expedition_members` (`expedition_id`, `character_id`, `name`, `level`, `role`, `ability1`, `ability2`, `ability3`, `memo`)
                VALUES (2, 7, 'Test', 1, 0, 0, 0, 0, '');
                """);
            if (hasLegacyJournal)
                Execute(connection, """
                    DELETE FROM `updates` WHERE script_name = 'aaemu/schema-bootstrap';
                    UPDATE `updates` SET last_error = 'Initialized';
                    INSERT INTO `updates` VALUES
                      ('2026-12-02_aaemu_game_arena_visits.sql', 1, UTC_TIMESTAMP(), 'Initialized'),
                      ('2026-12-02_aaemu_game_expedition_contribution_point.sql', 1, UTC_TIMESTAMP(), 'Initialized');
                    """);
            else
                Execute(connection, "DROP TABLE `updates`");
        }

        MySqlSchemaBootstrap.Initialize(database.ConnectionString, "aaemu_game", autoApply: true);
        MySqlSchemaBootstrap.Initialize(database.ConnectionString, "aaemu_game", autoApply: true);

        using var updated = MySqlSchemaBootstrap.Open(database.ConnectionString, "aaemu_game");
        Assert.Equal(0L, Execute(updated, "SELECT COUNT(*) FROM `character_arena_visits`"));
        Assert.Equal(0, Execute(updated, "SELECT contribution_point FROM `expedition_members` WHERE character_id = 7"));
    }

    [Theory(Skip = "Set AAEMU_MYSQL_TEST_CONNECTION to a disposable MySQL instance with schema creation rights.", SkipUnless = nameof(HasTestDatabase))]
    [InlineData("aaemu_game", "TRIGGER")]
    [InlineData("aaemu_login", "REFERENCES")]
    public void MissingSchemaWithInsufficientPrivilegesIsLeftUncreated(string module, string missingPrivilege)
    {
        using var database = new TestDatabase();
        using var admin = database.OpenServerConnection();
        var user = $"aac_{Guid.NewGuid():N}"[..28];
        var credential = $"Aa1!{Guid.NewGuid():N}";
        Execute(admin, $"CREATE USER '{user}'@'localhost' IDENTIFIED BY '{credential}'");
        try
        {
            Execute(admin, $"GRANT CREATE, SELECT, INSERT, UPDATE, DELETE, ALTER ON `{database.Name}`.* TO '{user}'@'localhost'");
            var restricted = new MySqlConnectionStringBuilder(database.ConnectionString) { UserID = user, Password = credential };

            var exception = Assert.Throws<InvalidOperationException>(() =>
                MySqlSchemaBootstrap.Initialize(restricted.ConnectionString, module, autoApply: true));

            Assert.Contains(database.Name, exception.Message);
            Assert.Contains(missingPrivilege, exception.Message);
            Assert.Equal(0L, Execute(admin, $"SELECT COUNT(*) FROM information_schema.SCHEMATA WHERE SCHEMA_NAME = '{database.Name}'"));
        }
        finally
        {
            Execute(admin, $"DROP USER '{user}'@'localhost'");
        }
    }

    [Fact(Skip = "Set AAEMU_MYSQL_TEST_CONNECTION to a disposable MySQL instance with schema creation rights.", SkipUnless = nameof(HasTestDatabase))]
    public async Task ConcurrentStartsApplyExistingSchemaUpdatesOnceAndInFilenameOrder()
    {
        using var database = new TestDatabase();
        using (var connection = MySqlSchemaBootstrap.Open(database.ConnectionString, "aaemu_login"))
        {
            Execute(connection, """
                CREATE TABLE migration_counter (value INT NOT NULL);
                INSERT INTO migration_counter VALUES (0);
                INSERT INTO `updates` VALUES ('2099-01-02_aaemu_login_multiply.sql', 0, UTC_TIMESTAMP(), 'Earlier attempt failed');
                """);
        }

        using var scripts = new UpdateScripts();
        scripts.Add("2099-01-01_aaemu_login_increment.sql", "-- AAEmu: transactional\nUPDATE migration_counter SET value = value + 1;");
        scripts.Add("2099-01-02_aaemu_login_multiply.sql", "-- AAEmu: transactional\nUPDATE migration_counter SET value = value * 10;");

        var first = Task.Run(() => MySqlSchemaBootstrap.Initialize(database.ConnectionString, "aaemu_login", true, scripts.Path), TestContext.Current.CancellationToken);
        var second = Task.Run(() => MySqlSchemaBootstrap.Initialize(database.ConnectionString, "aaemu_login", true, scripts.Path), TestContext.Current.CancellationToken);
        await Task.WhenAll(first, second);

        using var updated = MySqlSchemaBootstrap.Open(database.ConnectionString, "aaemu_login");
        Assert.Equal(10, Execute(updated, "SELECT value FROM migration_counter"));
        Assert.Equal(2L, Execute(updated, "SELECT COUNT(*) FROM `updates` WHERE script_name LIKE '2099-%' AND installed = 1"));
    }

    [Fact(Skip = "Set AAEMU_MYSQL_TEST_CONNECTION to a disposable MySQL instance with account administration rights.", SkipUnless = nameof(HasTestDatabase))]
    public void FreshLoginSchemaCanUseDatabasePrivilegesGrantedThroughAnActiveRole()
    {
        using var database = new TestDatabase();
        using var admin = database.OpenServerConnection();
        var user = $"aac_{Guid.NewGuid():N}"[..28];
        var role = $"aac_{Guid.NewGuid():N}"[..28];
        var credential = $"Aa1!{Guid.NewGuid():N}";
        Execute(admin, $"CREATE USER '{user}'@'localhost' IDENTIFIED BY '{credential}'; CREATE ROLE '{role}'");
        try
        {
            Execute(admin, $"""
                GRANT CREATE, SELECT, INSERT, DELETE, REFERENCES ON `{database.Name}`.* TO '{role}';
                GRANT '{role}' TO '{user}'@'localhost';
                SET DEFAULT ROLE '{role}' TO '{user}'@'localhost';
                """);
            var restricted = new MySqlConnectionStringBuilder(database.ConnectionString) { UserID = user, Password = credential };

            MySqlSchemaBootstrap.Initialize(restricted.ConnectionString, "aaemu_login", autoApply: true);

            Assert.Equal(0L, Execute(admin, $"SELECT COUNT(*) FROM `{database.Name}`.user_2fa"));
        }
        finally
        {
            Execute(admin, $"DROP USER '{user}'@'localhost'; DROP ROLE '{role}'");
        }
    }

    [Fact(Skip = "Set AAEMU_MYSQL_TEST_CONNECTION to a disposable MySQL instance with schema creation rights.", SkipUnless = nameof(HasTestDatabase))]
    public void OldLoginListingMigrationPreservesTheHistoricalTableAndRows()
    {
        using var database = new TestDatabase();
        using (var connection = MySqlSchemaBootstrap.Open(database.ConnectionString, "aaemu_login"))
        {
            Execute(connection, """
                CREATE TABLE game_servers (id INT NOT NULL PRIMARY KEY);
                INSERT INTO game_servers VALUES (7);
                DELETE FROM `updates` WHERE script_name = '2026-01-31_aaemu_login_game_servers.sql';
                """);
        }

        MySqlSchemaBootstrap.Initialize(database.ConnectionString, "aaemu_login", true);

        using var updated = MySqlSchemaBootstrap.Open(database.ConnectionString, "aaemu_login");
        Assert.Equal(7, Execute(updated, "SELECT id FROM game_servers"));
        Assert.Equal(1L, Execute(updated, "SELECT COUNT(*) FROM `updates` WHERE script_name = '2026-01-31_aaemu_login_game_servers.sql' AND installed = 1"));
    }

    [Fact(Skip = "Set AAEMU_MYSQL_TEST_CONNECTION to a disposable MySQL instance with schema creation rights.", SkipUnless = nameof(HasTestDatabase))]
    public void HistoricalGameUpdateUsesTheConfiguredSchema()
    {
        using var database = new TestDatabase();
        using (var connection = MySqlSchemaBootstrap.Open(database.ConnectionString, "aaemu_game"))
        {
            Execute(connection, """
                ALTER TABLE characters DROP COLUMN died_in_pvp, DROP COLUMN died_in_pvp_war_zone;
                DELETE FROM `updates` WHERE script_name = '2026-05-20_aaemu_game_died_in_pvp_flags.sql';
                """);
        }

        MySqlSchemaBootstrap.Initialize(database.ConnectionString, "aaemu_game", true);

        using var updated = MySqlSchemaBootstrap.Open(database.ConnectionString, "aaemu_game");
        Assert.Equal(2L, Execute(updated, """
            SELECT COUNT(*) FROM information_schema.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'characters'
                AND COLUMN_NAME IN ('died_in_pvp', 'died_in_pvp_war_zone');
            """));
    }

    [Fact(Skip = "Set AAEMU_MYSQL_TEST_CONNECTION to a disposable MySQL instance with schema creation rights.", SkipUnless = nameof(HasTestDatabase))]
    public void PendingTableDropStopsBeforeChangingExistingData()
    {
        using var database = new TestDatabase();
        using (var connection = MySqlSchemaBootstrap.Open(database.ConnectionString, "aaemu_login"))
            Execute(connection, "CREATE TABLE migration_counter (value INT NOT NULL); INSERT INTO migration_counter VALUES (7);");

        using var scripts = new UpdateScripts();
        scripts.Add("2099-01-01_aaemu_login_increment.sql", "-- AAEmu: transactional\nUPDATE migration_counter SET value = value + 1;");
        scripts.Add("2099-01-02_aaemu_login_drop.sql", "DROP TABLE migration_counter;");

        var failure = Assert.Throws<InvalidOperationException>(() => MySqlSchemaBootstrap.Initialize(database.ConnectionString, "aaemu_login", true, scripts.Path));

        Assert.Contains("table or database removal", failure.Message);
        using var updated = MySqlSchemaBootstrap.Open(database.ConnectionString, "aaemu_login");
        Assert.Equal(7, Execute(updated, "SELECT value FROM migration_counter"));
    }

    [Fact(Skip = "Set AAEMU_MYSQL_TEST_CONNECTION to a disposable MySQL instance with schema creation rights.", SkipUnless = nameof(HasTestDatabase))]
    public void InterruptedNonReplayableUpdateStopsBeforeReexecutingCommittedDdl()
    {
        using var database = new TestDatabase();
        using var scripts = new UpdateScripts();
        const string migration = "2099-01-01_aaemu_login_ddl.sql";
        scripts.Add(migration, "CREATE TABLE migrated_data (value INT NOT NULL); INSERT INTO missing_table VALUES(1);");

        var failure = Assert.Throws<InvalidOperationException>(() => MySqlSchemaBootstrap.Initialize(database.ConnectionString, "aaemu_login", true, scripts.Path));
        Assert.Contains("missing_table", failure.Message);

        scripts.Add(migration, "INSERT INTO migrated_data VALUES (7);");
        var restart = Assert.Throws<InvalidOperationException>(() => MySqlSchemaBootstrap.Initialize(database.ConnectionString, "aaemu_login", true, scripts.Path));
        Assert.Contains("may have been partly applied", restart.Message);
        using var connection = MySqlSchemaBootstrap.Open(database.ConnectionString, "aaemu_login");
        Assert.Equal(0L, Execute(connection, "SELECT COUNT(*) FROM migrated_data"));
    }

    [Fact(Skip = "Set AAEMU_MYSQL_TEST_CONNECTION to a disposable MySQL instance with schema creation rights.", SkipUnless = nameof(HasTestDatabase))]
    public void FailedTransactionalUpdateRollsBackAndCanBeRetried()
    {
        using var database = new TestDatabase();
        using (var connection = MySqlSchemaBootstrap.Open(database.ConnectionString, "aaemu_login"))
            Execute(connection, "CREATE TABLE migration_counter (value INT NOT NULL); INSERT INTO migration_counter VALUES (0);");

        using var scripts = new UpdateScripts();
        const string migration = "2099-01-01_aaemu_login_retry.sql";
        const string increment = "-- AAEmu: transactional\nUPDATE migration_counter SET value = value + 1;";
        scripts.Add(migration, increment + "UPDATE missing_table SET value = 0;");
        scripts.Add("2099-01-02_aaemu_login_after_retry.sql", increment);

        var failure = Assert.Throws<InvalidOperationException>(() => MySqlSchemaBootstrap.Initialize(database.ConnectionString, "aaemu_login", true, scripts.Path));
        Assert.Contains("missing_table", failure.Message);
        using (var connection = MySqlSchemaBootstrap.Open(database.ConnectionString, "aaemu_login"))
        {
            Assert.Equal(0, Execute(connection, "SELECT value FROM migration_counter"));
            Assert.Equal(1L, Execute(connection, "SELECT COUNT(*) FROM `updates` WHERE installed = 0 AND script_name LIKE '2099-%' AND last_error LIKE '%missing_table%'"));
        }

        scripts.Add(migration, increment);
        MySqlSchemaBootstrap.Initialize(database.ConnectionString, "aaemu_login", true, scripts.Path);
        using var updated = MySqlSchemaBootstrap.Open(database.ConnectionString, "aaemu_login");
        Assert.Equal(2, Execute(updated, "SELECT value FROM migration_counter"));
    }

    [Fact(Skip = "Set AAEMU_MYSQL_TEST_CONNECTION to a disposable MySQL instance with schema creation rights.", SkipUnless = nameof(HasTestDatabase))]
    public void UnversionedOldSchemaIsNotSilentlyMarkedAsCurrent()
    {
        using var database = new TestDatabase();
        database.Create();
        using var existing = new MySqlConnection(database.ConnectionString);
        existing.Open();
        Execute(existing, "CREATE TABLE users (id INT PRIMARY KEY); INSERT INTO users VALUES (7);");

        var failure = Assert.Throws<InvalidOperationException>(() => MySqlSchemaBootstrap.Initialize(database.ConnectionString, "aaemu_login", true));

        Assert.Contains("migration baseline", failure.Message);
        Assert.Equal(7, Execute(existing, "SELECT id FROM users"));
        Assert.Equal(1L, Execute(existing, "SELECT COUNT(*) FROM information_schema.TABLES WHERE TABLE_SCHEMA = DATABASE()"));
    }

    private sealed class UpdateScripts : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory("aac-mysql-updates-").FullName;

        public void Add(string name, string sql) => File.WriteAllText(System.IO.Path.Combine(Path, name), sql);

        public void Dispose() => Directory.Delete(Path, recursive: true);
    }

    private static object Execute(MySqlConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar()!;
    }

    private sealed class TestDatabase : IDisposable
    {
        private readonly string _serverConnectionString;

        public TestDatabase()
        {
            var builder = new MySqlConnectionStringBuilder(TestConnectionString)
            {
                Database = string.Empty,
                Pooling = false
            };
            _serverConnectionString = builder.ConnectionString;
            builder.Database = Name;
            ConnectionString = builder.ConnectionString;
        }

        public string Name { get; } = $"aac-bootstrap-{Guid.NewGuid():N}";
        public string ConnectionString { get; }

        public void Create()
        {
            using var connection = OpenServerConnection();
            Execute(connection, $"CREATE DATABASE `{Name}`");
        }

        public MySqlConnection OpenServerConnection()
        {
            var connection = new MySqlConnection(_serverConnectionString);
            connection.Open();
            return connection;
        }

        public void Dispose()
        {
            using var connection = OpenServerConnection();
            Execute(connection, $"DROP DATABASE IF EXISTS `{Name}`");
        }
    }
}
