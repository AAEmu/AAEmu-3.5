using AAEmu.Commons.Models;
using AAEmu.Commons.Utils.DB;
using MySql.Data.MySqlClient;
using Testcontainers.MySql;
using Xunit;

namespace AAEmu.Login.IntegrationTests.Fixtures;

public class MySqlFixture : IAsyncLifetime
{
    private MySqlContainer? _container;

    public async ValueTask InitializeAsync()
    {
        try
        {
            _container = new MySqlBuilder()
                .WithImage("mysql:8.0")
                .WithDatabase("aaemu_login")
                .WithUsername("test")
                .WithPassword("test")
                .Build();

            await _container.StartAsync();
        }
        catch (Exception ex)
        {
            // Docker is not available, tests will be skipped via Skip attribute
            return;
        }

        var schemaPath = Path.Combine(AppContext.BaseDirectory, "SQL", "aaemu_login.sql");
        var schemaSql = await File.ReadAllTextAsync(schemaPath);

        await using var connection = new MySqlConnection(_container!.GetConnectionString());
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandText = schemaSql;
        await command.ExecuteNonQueryAsync();

        // Point the static MySQL connection factory at the container
        var connectionString = _container.GetConnectionString();
        var builder = new MySqlConnectionStringBuilder(connectionString);
        MySQL.SetConfiguration(new MySqlConnectionSettings
        {
            Host = builder.Server,
            Port = (ushort)builder.Port,
            User = builder.UserID,
            Password = builder.Password,
            Database = builder.Database
        });
    }

    public async ValueTask DisposeAsync()
    {
        if (_container != null)
        {
            await _container.DisposeAsync();
        }
    }
}

[CollectionDefinition("MySql")]
public class MySqlCollection : ICollectionFixture<MySqlFixture>;
