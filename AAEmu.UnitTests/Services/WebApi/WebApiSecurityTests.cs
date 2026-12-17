using AAEmu.Game.Services.WebApi;

namespace AAEmu.UnitTests.Services.WebApi;

public class WebApiSecurityTests
{
    private const string StrongSecret = "0123456789abcdef0123456789abcdef";

    [Test]
    [Arguments(null)]
    [Arguments("")]
    [Arguments("   ")]
    [Arguments("127.0.0.1")]
    [Arguments("localhost")]
    [Arguments("::1")]
    public async Task IsLoopbackHost_ShouldAcceptLoopback(string host)
    {
        await Assert.That(WebApiSecurity.IsLoopbackHost(host)).IsTrue();
    }

    [Test]
    [Arguments("*")]
    [Arguments("+")]
    [Arguments("0.0.0.0")]
    [Arguments("::")]
    [Arguments("192.168.1.10")]
    public async Task IsLoopbackHost_ShouldRejectPublicHosts(string host)
    {
        await Assert.That(WebApiSecurity.IsLoopbackHost(host)).IsFalse();
    }

    [Test]
    [Arguments("127.0.0.1:1280", true)]
    [Arguments("localhost:1280", true)]
    [Arguments("127.0.0.1:1281", false)]
    [Arguments("evil.example:1280", false)]
    [Arguments(null, false)]
    public async Task IsAllowedLoopbackHost_ShouldAcceptOnlyWebApiLoopbackAuthority(string host, bool expected)
    {
        await Assert.That(WebApiSecurity.IsAllowedLoopbackHost(host, 1280)).IsEqualTo(expected);
    }

    [Test]
    public async Task TryValidateStartup_ShouldRejectMissingSecret()
    {
        var ok = WebApiSecurity.TryValidateStartup("127.0.0.1", null, out var error);
        await Assert.That(ok).IsFalse();
        await Assert.That(error).Contains("SecretKey");
    }

    [Test]
    [Arguments("127.0.0.1")]
    [Arguments("*")]
    public async Task TryValidateStartup_ShouldRejectWeakOrDefaultSecret(string host)
    {
        var ok = WebApiSecurity.TryValidateStartup(host, "test", out var error);
        await Assert.That(ok).IsFalse();
        await Assert.That(error).Contains("SecretKey");
    }

    [Test]
    [Arguments("127.0.0.1")]
    [Arguments("*")]
    public async Task TryValidateStartup_ShouldAllowStrongSecret(string host)
    {
        var ok = WebApiSecurity.TryValidateStartup(host, StrongSecret, out var error);
        await Assert.That(ok).IsTrue();
        await Assert.That(error).IsNull();
    }

    [Test]
    public async Task NormalizeHost_ShouldDefaultEmptyToLoopback()
    {
        await Assert.That(WebApiSecurity.NormalizeHost(null)).IsEqualTo("127.0.0.1");
        await Assert.That(WebApiSecurity.NormalizeHost("")).IsEqualTo("127.0.0.1");
    }

    [Test]
    public async Task MatchesSecret_ShouldRejectMismatchAndNull()
    {
        await Assert.That(WebApiSecurity.MatchesSecret(null, "secret")).IsFalse();
        await Assert.That(WebApiSecurity.MatchesSecret("secret", null)).IsFalse();
        await Assert.That(WebApiSecurity.MatchesSecret("wrong", "secret")).IsFalse();
        await Assert.That(WebApiSecurity.MatchesSecret("secret", "secret")).IsTrue();
    }
}
