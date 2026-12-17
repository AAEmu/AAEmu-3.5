using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Text.Json;

using AAEmu.Game.Services.WebApi;
using NetCoreServer;
using NLog;

namespace AAEmu.Game.Services.WorldEditor;

/// <summary>
/// HTTP server for the 3D world editor. Bound to 127.0.0.1 only (see WorldEditorService): it is meant for the
/// person running the server, never for players.
/// </summary>
public class WorldEditorServer(int port, string password) : HttpServer(IPAddress.Loopback, port)
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    internal string ExpectedCredential { get; } = Convert.ToBase64String(Encoding.ASCII.GetBytes($"{WorldEditorCredentials.UserName}:{password}"));

    protected override TcpSession CreateSession()
    {
        return new WorldEditorSession(this)
        {
            OptionReceiveBufferLimit = 16 * 1024,
            OptionSendBufferLimit = 8 * 1024 * 1024
        };
    }

    protected override void OnError(SocketError error) => Logger.Warn($"World editor server error: {error}");
}

public class WorldEditorSession(WorldEditorServer server) : HttpSession(server)
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    private const int MaxBodyBytes = 4096;
    private const string ContentSecurityPolicy = "default-src 'none'; script-src 'self'; connect-src 'self'; style-src 'unsafe-inline'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'";
    private static readonly Lazy<byte[]> Page = new(() => LoadAsset("index.html"));
    private static readonly Lazy<byte[]> EditorScript = new(() => LoadAsset("editor.js"));
    private static readonly Lazy<byte[]> Three = new(() => LoadAsset("three.module.min.js"));
    private static readonly Lazy<byte[]> TransformControls = new(() => LoadAsset("TransformControls.js"));
    private static readonly Lazy<byte[]> BufferGeometryUtils = new(() => LoadAsset("BufferGeometryUtils.js"));
    private static readonly Lock EditLock = new();

    protected override void OnReceivedRequestHeader(HttpRequest request)
    {
        if ((request.Url?.Length ?? 0) > 2048 ||
            !TryGetHeader(request, "Content-Length", out var length) ||
            !TryGetHeader(request, "Transfer-Encoding", out var transferEncoding) || transferEncoding != null ||
            (length != null && (!uint.TryParse(length, NumberStyles.None, CultureInfo.InvariantCulture, out var size) || size > MaxBodyBytes)))
        {
            Disconnect();
        }
    }

    protected override void OnReceivedRequest(HttpRequest request)
    {
        HttpResponse response;
        try
        {
            if (!TryGetHeader(request, "Host", out var host) || !IsLocalHost(host, server.Port))
            {
                response = Text(HttpStatusCode.BadRequest, "Invalid Host");
            }
            else if (!TryGetHeader(request, "Authorization", out var authorization) ||
                     !IsAuthorized(authorization, server.ExpectedCredential))
            {
                response = Text(HttpStatusCode.Unauthorized, "World Editor authentication required");
                response.SetHeader("WWW-Authenticate", "Basic realm=\"AAEmu World Editor\", charset=\"UTF-8\"");
            }
            else if (request.BodyLength > MaxBodyBytes)
            {
                response = Text(HttpStatusCode.RequestEntityTooLarge, "Request body too large");
            }
            else if (request.Method == "POST")
            {
                lock (EditLock)
                    response = RouteEdit(request, host);
            }
            else
            {
                response = Route(request.Method, request.Url);
            }
        }
        catch (JsonException)
        {
            response = Text(HttpStatusCode.BadRequest, "Invalid JSON");
        }
        catch (Exception e)
        {
            Logger.Error(e, "World editor request failed");
            response = Text(HttpStatusCode.InternalServerError, "Something went wrong");
        }

        SendResponseAsync(response);
    }

    private static HttpResponse Route(string method, string url)
    {
        if (method != "GET")
            return Text(HttpStatusCode.MethodNotAllowed, "Not supported");

        var parts = (url ?? "/").Split('?', 2);
        var path = parts[0];
        var query = ParseQuery(parts.Length > 1 ? parts[1] : "");

        switch (path)
        {
            case "/":
            case "/index.html":
                return Body(HttpStatusCode.OK, "text/html; charset=utf-8", Page.Value);
            case "/assets/editor.js":
                return Script(EditorScript.Value);
            case "/assets/three.module.min.js":
                return Script(Three.Value);
            case "/assets/TransformControls.js":
                return Script(TransformControls.Value);
            case "/assets/BufferGeometryUtils.js":
                return Script(BufferGeometryUtils.Value);
            case "/api/info":
                return Json(WorldEditorData.GetInfo());
            case "/api/zonegrid":
                return Body(HttpStatusCode.OK, "application/octet-stream", WorldEditorData.GetZoneGrid());
            case "/api/zonenames":
                return Json(WorldEditorData.GetZoneNames());
            case "/api/terrain":
            {
                var data = WorldEditorData.GetTerrain(Int(query, "cx"), Int(query, "cy"), Int(query, "step", 8));
                return data == null
                    ? Text(HttpStatusCode.NotFound, "No such cell")
                    : Body(HttpStatusCode.OK, "application/octet-stream", data);
            }
            case "/api/spawns":
                return Json(WorldEditorData.GetSpawns(Num(query, "x"), Num(query, "y"), Num(query, "r", 300)));
            case "/api/players":
                return Json(WorldEditorData.GetPlayers());
            case "/api/ground":
                return Json(new { z = WorldEditorEdits.Ground(Num(query, "x"), Num(query, "y")) });
            case "/api/templates":
                return Json(WorldEditorData.SearchTemplates(query.GetValueOrDefault("type", "npc"), query.GetValueOrDefault("q", ""), Int(query, "limit", 60)));
            case "/api/edit/status":
                return Json(WorldEditorStore.Status());
            case "/api/model":
            {
                // An object's shape (at a build stage)
                var model = WorldEditorModels.Get((uint)Int(query, "id"), (uint)Int(query, "phase"));
                return model == null ? Text(HttpStatusCode.NotFound, "No model") : Json(model);
            }
        }

        return Text(HttpStatusCode.NotFound, "Not found");
    }

    internal static bool IsLocalHost(string host, int port)
    {
        return string.Equals(host, $"127.0.0.1:{port}", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(host, $"localhost:{port}", StringComparison.OrdinalIgnoreCase);
    }

    internal static bool IsAuthorized(string authorization, string expectedCredential)
    {
        return authorization?.StartsWith("Basic ", StringComparison.OrdinalIgnoreCase) == true &&
               WebApiSecurity.MatchesSecret(authorization[6..], expectedCredential);
    }

    internal static bool IsSameOriginEdit(string host, string origin, string marker)
    {
        return marker == "1" && string.Equals(origin, $"http://{host}", StringComparison.OrdinalIgnoreCase);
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

    private static HttpResponse RouteEdit(HttpRequest request, string host)
    {
        if (!TryGetHeader(request, "Origin", out var origin) ||
            !TryGetHeader(request, "X-World-Editor", out var marker) ||
            !IsSameOriginEdit(host, origin, marker))
            return Text(HttpStatusCode.Forbidden, "Edits require a same-origin request");

        if (!TryGetHeader(request, "Content-Type", out var contentType) ||
            !string.Equals(contentType?.Split(';', 2)[0].Trim(), "application/json", StringComparison.OrdinalIgnoreCase))
            return Text(HttpStatusCode.UnsupportedMediaType, "Expected application/json");

        var path = (request.Url ?? "/").Split('?')[0];
        var body = request.Body ?? "";
        switch (path)
        {
            case "/api/edit/move":
                return Json(WorldEditorEdits.Move(JsonSerializer.Deserialize<EditorMoveRequest>(body, JsonOptions)));
            case "/api/edit/remove":
                return Json(WorldEditorEdits.SetRemoved(JsonSerializer.Deserialize<EditorIdRequest>(body, JsonOptions), true));
            case "/api/edit/restore":
                return Json(WorldEditorEdits.SetRemoved(JsonSerializer.Deserialize<EditorIdRequest>(body, JsonOptions), false));
            case "/api/edit/place":
                return Json(WorldEditorEdits.Place(JsonSerializer.Deserialize<EditorPlaceRequest>(body, JsonOptions)));
            case "/api/edit/respawn":
                return Json(WorldEditorEdits.SetRespawn(JsonSerializer.Deserialize<EditorRespawnRequest>(body, JsonOptions)));
            case "/api/edit/scale":
                return Json(WorldEditorEdits.SetScale(JsonSerializer.Deserialize<EditorScaleRequest>(body, JsonOptions)));
            case "/api/edit/save":
                return Json(WorldEditorStore.Save());
        }

        return Text(HttpStatusCode.NotFound, "Not found");
    }

    private static Dictionary<string, string> ParseQuery(string q)
    {
        var result = new Dictionary<string, string>();
        foreach (var pair in q.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var kv = pair.Split('=', 2);
            result[Uri.UnescapeDataString(kv[0])] = kv.Length > 1 ? Uri.UnescapeDataString(kv[1]) : "";
        }
        return result;
    }

    private static int Int(Dictionary<string, string> q, string key, int fallback = 0) =>
        q.TryGetValue(key, out var v) && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : fallback;

    private static double Num(Dictionary<string, string> q, string key, double fallback = 0) =>
        q.TryGetValue(key, out var v) && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) ? n : fallback;

    private static HttpResponse Json(object value) =>
        Body(HttpStatusCode.OK, "application/json", JsonSerializer.SerializeToUtf8Bytes(value, JsonOptions));

    private static HttpResponse Text(HttpStatusCode status, string text) =>
        Body(status, "text/plain; charset=utf-8", Encoding.UTF8.GetBytes(text));

    private static HttpResponse Script(byte[] body) =>
        Body(HttpStatusCode.OK, "text/javascript; charset=utf-8", body);

    private static HttpResponse Body(HttpStatusCode status, string contentType, byte[] body)
    {
        var response = new HttpResponse();
        response.SetBegin((int)status);
        response.SetHeader("Content-Type", contentType);
        response.SetHeader("Cache-Control", "no-store");
        response.SetHeader("Content-Security-Policy", ContentSecurityPolicy);
        response.SetHeader("Referrer-Policy", "no-referrer");
        response.SetHeader("Cross-Origin-Resource-Policy", "same-origin");
        response.SetHeader("X-Content-Type-Options", "nosniff");
        response.SetHeader("X-Frame-Options", "DENY");
        response.SetBody(body);
        return response;
    }

    private static byte[] LoadAsset(string name)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream($"AAEmu.Game.WorldEditor.{name}")
            ?? throw new InvalidOperationException($"Missing embedded World Editor asset: {name}");
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }

    protected override void OnReceivedRequestError(HttpRequest request, string error) => Logger.Debug("World editor request parsing failed");

    protected override void OnError(SocketError error) => Logger.Debug($"World editor session error: {error}");
}
