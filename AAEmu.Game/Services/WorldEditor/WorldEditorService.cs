using System.Net;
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
            // Loopback only: the editor can (later) change the world, so nobody else may reach it
            _server = new WorldEditorServer(IPAddress.Loopback, config.WorldEditorPort);
            _server.Start();
            Logger.Info($"World editor started on http://127.0.0.1:{config.WorldEditorPort}/ (this PC only)");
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
