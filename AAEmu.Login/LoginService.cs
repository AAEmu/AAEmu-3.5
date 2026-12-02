using AAEmu.Login.Core.Controllers;
using AAEmu.Login.Core.Network.Internal;

namespace AAEmu.Login;

public sealed class LoginService(
    IGameController gameController,
    IRequestController requestController,
    IInternalNetwork internalNetwork,
    ILogger<LoginService> logger) : IHostedService, IDisposable
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        logger.LogInformation("Starting daemon: AAEmu.Login");

        requestController.Initialize();
        gameController.Load();
        internalNetwork.Start();
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        logger.LogInformation("Stopping daemon.");
        internalNetwork.Stop();
        return Task.CompletedTask;
    }

    public void Dispose()
    {
        logger.LogInformation("Disposing...");
    }
}
