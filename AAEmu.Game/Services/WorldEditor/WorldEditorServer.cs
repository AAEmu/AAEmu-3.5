using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text.Json;
using NetCoreServer;
using NLog;

namespace AAEmu.Game.Services.WorldEditor;

/// <summary>
/// HTTP server for the 3D world editor. Bound to 127.0.0.1 only (see WorldEditorService): it is meant for the
/// person running the server, never for players.
/// </summary>
public class WorldEditorServer(IPAddress address, int port) : HttpServer(address, port)
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    protected override TcpSession CreateSession() => new WorldEditorSession(this);

    protected override void OnError(SocketError error) => Logger.Warn($"World editor server error: {error}");
}

public class WorldEditorSession(WorldEditorServer server) : HttpSession(server)
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    private static readonly Lazy<string> EmbeddedPage = new(LoadEmbeddedPage);

    /// <summary>The page is read from WorldEditor\index.html next to the server when it exists (so it can be
    /// changed with just a browser refresh), otherwise from the copy built into the server.</summary>
    private static string PagePath => Path.Combine(AppContext.BaseDirectory, "WorldEditor", "index.html");

    private static string PageHtml()
    {
        try
        {
            if (File.Exists(PagePath))
                return File.ReadAllText(PagePath);
        }
        catch (IOException)
        {
            // being written right now: fall back to the built-in copy
        }
        return EmbeddedPage.Value;
    }

    protected override void OnReceivedRequest(HttpRequest request)
    {
        HttpResponse response;
        try
        {
            response = request.Method == "POST" ? RouteEdit(request) : Route(request.Method, request.Url);
        }
        catch (Exception e)
        {
            Logger.Error(e, $"World editor request failed: {request.Url}");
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
                return Body(HttpStatusCode.OK, "text/html; charset=utf-8", System.Text.Encoding.UTF8.GetBytes(PageHtml()), "no-cache");
            case "/api/info":
                return Json(WorldEditorData.GetInfo());
            case "/api/zonegrid":
                return Body(HttpStatusCode.OK, "application/octet-stream", WorldEditorData.GetZoneGrid(), "max-age=3600");
            case "/api/zonenames":
                return Json(WorldEditorData.GetZoneNames());
            case "/api/terrain":
            {
                var data = WorldEditorData.GetTerrain(Int(query, "cx"), Int(query, "cy"), Int(query, "step", 8));
                return data == null
                    ? Text(HttpStatusCode.NotFound, "No such cell")
                    : Body(HttpStatusCode.OK, "application/octet-stream", data, "max-age=3600");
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
                // An object's shape (at a build stage); cached by the browser, the game files don't change while running
                var model = WorldEditorModels.Get((uint)Int(query, "id"), (uint)Int(query, "phase"));
                return model == null ? Text(HttpStatusCode.NotFound, "No model") : JsonCached(model);
            }
        }

        return Text(HttpStatusCode.NotFound, "Not found");
    }

    /// <summary>
    /// Changes to the live world. Only the editor page itself may send them: the request must carry the
    /// X-World-Editor header (which another website can't add without the browser asking us first, and we never
    /// agree) and, if the browser says where it came from, that must be this editor's own address.
    /// </summary>
    private HttpResponse RouteEdit(HttpRequest request)
    {
        string origin = null, marker = null;
        for (var i = 0; i < request.Headers; i++)
        {
            var (name, value) = request.Header(i);
            if (name.Equals("Origin", StringComparison.OrdinalIgnoreCase))
                origin = value;
            else if (name.Equals("X-World-Editor", StringComparison.OrdinalIgnoreCase))
                marker = value;
        }

        var port = ((WorldEditorServer)Server).Port;
        var allowedOrigins = new[] { $"http://127.0.0.1:{port}", $"http://localhost:{port}" };
        if (marker != "1" || (origin != null && !allowedOrigins.Contains(origin, StringComparer.OrdinalIgnoreCase)))
        {
            Logger.Warn($"World editor: refused an edit request (origin {origin ?? "none"})");
            return Text(HttpStatusCode.Forbidden, "Edits are only accepted from the editor page");
        }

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
        Body(HttpStatusCode.OK, "application/json", JsonSerializer.SerializeToUtf8Bytes(value, JsonOptions), "no-cache");

    private static HttpResponse JsonCached(object value) =>
        Body(HttpStatusCode.OK, "application/json", JsonSerializer.SerializeToUtf8Bytes(value, JsonOptions), "max-age=3600");

    private static HttpResponse Text(HttpStatusCode status, string text) =>
        Body(status, "text/plain; charset=utf-8", System.Text.Encoding.UTF8.GetBytes(text), "no-cache");

    private static HttpResponse Body(HttpStatusCode status, string contentType, byte[] body, string cache)
    {
        var response = new HttpResponse();
        response.SetBegin((int)status);
        response.SetHeader("Content-Type", contentType);
        response.SetHeader("Cache-Control", cache);
        response.SetHeader("X-Content-Type-Options", "nosniff");
        response.SetBody(body);
        return response;
    }

    private static string LoadEmbeddedPage()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("AAEmu.Game.WorldEditor.index.html");
        if (stream == null)
            return "<h1>World editor page is missing from the build</h1>";
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    protected override void OnReceivedRequestError(HttpRequest request, string error) => Logger.Debug($"World editor request error: {error}");

    protected override void OnError(SocketError error) => Logger.Debug($"World editor session error: {error}");
}
