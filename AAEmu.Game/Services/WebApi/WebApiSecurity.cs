using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace AAEmu.Game.Services.WebApi;

/// <summary>
/// Startup and authentication helpers for the management WebApi.
/// Non-loopback binds require a strong non-default <c>SecretKey</c>.
/// </summary>
public static class WebApiSecurity
{
    private const int MinRemoteSecretLength = 16;

    private static readonly HashSet<string> PlaceholderSecrets = new(StringComparer.OrdinalIgnoreCase)
    {
        "test",
        "secret",
        "changeme",
        "change-me",
        "password",
        "admin",
        "1234",
        "123456"
    };

    public static string NormalizeHost(string host)
        => string.IsNullOrWhiteSpace(host) ? "127.0.0.1" : host.Trim();

    public static bool IsLoopbackHost(string host)
    {
        var normalized = NormalizeHost(host);
        if (normalized is "*" or "+" or "0.0.0.0" or "::")
            return false;

        if (string.Equals(normalized, "localhost", StringComparison.OrdinalIgnoreCase))
            return true;

        return IPAddress.TryParse(normalized, out var ip) && IPAddress.IsLoopback(ip);
    }

    public static bool IsStrongSecret(string secretKey)
    {
        if (string.IsNullOrWhiteSpace(secretKey))
            return false;
        return secretKey.Length >= MinRemoteSecretLength && !PlaceholderSecrets.Contains(secretKey);
    }

    public static bool TryValidateStartup(string host, string secretKey, out string error)
    {
        if (string.IsNullOrWhiteSpace(secretKey))
        {
            error = "WebApi refuses to start without SecretKey. Set a random SecretKey of at least 16 characters.";
            return false;
        }

        if (!IsStrongSecret(secretKey))
        {
            error = "WebApi refuses to start with a weak or default SecretKey. Use a random SecretKey of at least 16 characters.";
            return false;
        }

        error = null;
        return true;
    }

    public static bool IsAllowedLoopbackHost(string host, int port)
    {
        return string.Equals(host, $"127.0.0.1:{port}", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(host, $"localhost:{port}", StringComparison.OrdinalIgnoreCase);
    }

    public static IPAddress ResolveListenAddress(string host)
    {
        var normalized = NormalizeHost(host);
        if (normalized is "*" or "+")
            return IPAddress.Any;
        if (normalized == "::")
            return IPAddress.IPv6Any;
        return IPAddress.Parse(normalized);
    }

    public static bool MatchesSecret(string provided, string secretKey)
    {
        if (string.IsNullOrEmpty(provided) || string.IsNullOrEmpty(secretKey))
            return false;

        var providedBytes = Encoding.UTF8.GetBytes(provided);
        var secretBytes = Encoding.UTF8.GetBytes(secretKey);
        return providedBytes.Length == secretBytes.Length &&
               CryptographicOperations.FixedTimeEquals(providedBytes, secretBytes);
    }
}
