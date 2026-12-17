using AAEmu.Game.Models;
using Microsoft.Extensions.Hosting;
using NLog;

namespace AAEmu.Game.Services.WorldEditor;

/// <summary>Starts the 3D world editor page on 127.0.0.1 (World.json WorldEditor* settings).</summary>
public class WorldEditorService : IHostedService
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private WorldEditorServer _server;

    public Task StartAsync(CancellationToken cancellationToken)
    {
        var config = AppConfiguration.Instance?.World;
        if (config is not { WorldEditorEnabled: true })
            return Task.CompletedTask;

        try
        {
            if (config.WorldEditorPort is < 1 or > 65535)
                throw new InvalidOperationException("The World Editor port must be between 1 and 65535.");

            // Loopback only: the editor can change the world, so nobody else may reach it
            var password = WorldEditorCredentials.LoadOrCreatePassword(config.WorldEditorPort);
            _server = new WorldEditorServer(config.WorldEditorPort, password);
            if (!_server.Start())
                throw new InvalidOperationException("The World Editor could not bind its loopback listener.");
            Logger.Info($"World editor started on http://127.0.0.1:{config.WorldEditorPort}/ (this PC only; user '{WorldEditorCredentials.UserName}', password file in local app data: AAEmu.WorldEditor\\password-{config.WorldEditorPort}.txt)");
        }
        catch (Exception e)
        {
            Logger.Error(e, $"World editor could not start on port {config.WorldEditorPort}");
        }

        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        if (_server?.IsStarted ?? false)
            _server.Stop();
        return Task.CompletedTask;
    }
}
