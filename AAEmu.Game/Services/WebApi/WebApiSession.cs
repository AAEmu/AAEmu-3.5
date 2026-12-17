using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using AAEmu.Game.Models;
using NetCoreServer;
using NLog;

namespace AAEmu.Game.Services.WebApi;

public class WebApiSession(WebApiServer server) : HttpSession(server)
{
    private static Logger Logger { get; } = LogManager.GetCurrentClassLogger();

    protected override void OnReceivedRequest(HttpRequest request)
    {
        HttpResponse response = null;
        try
        {
            if (IPAddress.IsLoopback(server.ListenAddress) &&
                (!TryGetHeader(request, "Host", out var host) || !WebApiSecurity.IsAllowedLoopbackHost(host, server.ListenPort)))
            {
                response = new HttpResponse((int)HttpStatusCode.BadRequest);
                response.SetBody("Invalid Host");
                InternalSendResponseAsync(response);
                return;
            }

            if (!IsAuthorized(request))
            {
                response = new HttpResponse((int)HttpStatusCode.Unauthorized);
                response.SetBody("Unauthorized");
                InternalSendResponseAsync(response);
                return;
            }

            var (foundRoute, matches) = server.RouteMapper.GetRoute(request.Url, new HttpMethod(request.Method));
            if (foundRoute is null)
            {
                response = new HttpResponse((int)HttpStatusCode.NotFound);
                response.SetBody("Not found");

                InternalSendResponseAsync(response);
                return;
            }

            List<object> parameters = [];
            foreach (var parameter in foundRoute.TargetMethod.GetParameters())
            {
                if (parameter.ParameterType == typeof(HttpRequest))
                {
                    parameters.Add(request);
                }
                else if (parameter.ParameterType == typeof(MatchCollection))
                {
                    parameters.Add(matches);
                }
            }

            var args = parameters.ToArray();

            var activate = Activator.CreateInstance(foundRoute.TargetMethod.DeclaringType);
            response = (HttpResponse)foundRoute.TargetMethod.Invoke(activate, args);
        }
        catch (Exception e)
        {
            Logger.Error(e);
            response = new HttpResponse((int)HttpStatusCode.InternalServerError);
            response.SetContentType("text/plain");
            response.SetBody("Internal server error");
        }

        InternalSendResponseAsync(response);
    }

    private static bool IsAuthorized(HttpRequest request)
    {
        var secretKey = AppConfiguration.Instance?.SecretKey;
        if (string.IsNullOrWhiteSpace(secretKey))
            return false;

        for (var i = 0; i < request.Headers; i++)
        {
            var (name, value) = request.Header(i);
            if (string.Equals(name, "X-Api-Key", StringComparison.OrdinalIgnoreCase) &&
                WebApiSecurity.MatchesSecret(value, secretKey))
            {
                return true;
            }

            if (string.Equals(name, "Authorization", StringComparison.OrdinalIgnoreCase) &&
                value.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            {
                var token = value["Bearer ".Length..].Trim();
                if (WebApiSecurity.MatchesSecret(token, secretKey))
                    return true;
            }
        }

        return false;
    }

    private static bool TryGetHeader(HttpRequest request, string header, out string value)
    {
        value = null;
        for (var i = 0; i < request.Headers; i++)
        {
            var (name, field) = request.Header(i);
            if (!name.Equals(header, StringComparison.OrdinalIgnoreCase))
                continue;
            if (value != null)
                return false;
            value = field;
        }
        return true;
    }

    protected virtual void InternalSendResponseAsync(HttpResponse response)
    {
        SendResponseAsync(AddSecurityHeaders(response));
    }

    internal static HttpResponse AddSecurityHeaders(HttpResponse response)
    {
        if (response == null)
            return null;

        // NetCoreServer caches the serialized response when SetBody is called, so headers added afterwards
        // are not sent. Build a fresh response with the headers set before the body is copied.
        var secured = new HttpResponse((int)response.Status);
        secured.SetBegin((int)response.Status, response.StatusPhrase,
            string.IsNullOrEmpty(response.Protocol) ? "HTTP/1.1" : response.Protocol);
        for (var i = 0; i < response.Headers; i++)
        {
            var (name, value) = response.Header(i);
            if (!string.Equals(name, "Content-Length", StringComparison.OrdinalIgnoreCase))
                secured.SetHeader(name, value);
        }
        secured.SetHeader("Cache-Control", "no-store");
        secured.SetHeader("X-Content-Type-Options", "nosniff");
        secured.SetHeader("Referrer-Policy", "no-referrer");
        secured.SetBody(response.Body ?? string.Empty);
        return secured;
    }

    protected override void OnReceivedRequestError(HttpRequest request, string error)
    {
        Logger.Warn($"Request error: {error}");
    }

    protected override void OnError(SocketError error)
    {
        Logger.Warn($"HTTP session caught an error: {error}");
    }
}
