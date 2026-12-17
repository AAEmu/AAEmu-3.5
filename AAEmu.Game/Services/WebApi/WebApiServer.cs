using System.Net;
using System.Net.Sockets;
using NetCoreServer;
using NLog;

namespace AAEmu.Game.Services.WebApi;

public class WebApiServer : HttpServer
{
    private static Logger Logger { get; } = LogManager.GetCurrentClassLogger();

    internal RouteMapper RouteMapper { get; private set; }
    internal IPAddress ListenAddress { get; }
    internal int ListenPort { get; }

    public WebApiServer(IPAddress address, int port) : base(address, port)
    {
        ListenAddress = address;
        ListenPort = port;
        RegisterRoutes();
    }

    public WebApiServer(IPAddress address, int port, RouteMapper routeMapper) : base(address, port)
    {
        ListenAddress = address;
        ListenPort = port;
        RouteMapper = routeMapper;
    }

    private void RegisterRoutes()
    {
        RouteMapper = new RouteMapper();
        RouteMapper.DiscoverRoutes<IController>();
    }

    protected override TcpSession CreateSession() => new WebApiSession(this);

    protected override void OnError(SocketError error)
    {
        Logger.Warn($"WebApi server caught an error with code {error}");
    }
}
