using AAEmu.Login.Models;
using Microsoft.Extensions.Options;

namespace AAEmu.Login.Utils;

public class MySqlInitializer(MySqlConnectionFactory connectionFactory, IOptions<DBConnectionsConfig> configuration,
    ILogger<MySqlInitializer> logger)
    : IHostedService
{
    // Not using BackgroundService here due to it not preventing other hosted services from starting:
    // https://learn.microsoft.com/en-us/dotnet/core/compatibility/extensions/10.0/backgroundservice-executeasync-task
    // This service needs to run before any other service that relies on the database.

    public Task StartAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            connectionFactory.InitializeStartupDatabase(configuration.Value.AutoApplyUpdates);
            logger.LogInformation("Login MySQL database is ready.");
        }
        catch (Exception ex)
        {
            logger.LogCritical(ex, "Could not prepare the Login MySQL database.");
            throw;
        }

        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
