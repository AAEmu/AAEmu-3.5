using AAEmu.Game.Services.WorldEditor;

namespace AAEmu.UnitTests.Services.WorldEditor;

public sealed class WorldEditorSecurityTests
{
    [Test]
    [Arguments("127.0.0.1:1290", true)]
    [Arguments("localhost:1290", true)]
    [Arguments("127.0.0.1:1280", false)]
    [Arguments("localhost.example.invalid:1290", false)]
    [Arguments(null, false)]
    public async Task IsLocalHost_ShouldAcceptOnlyEditorLoopbackAuthority(string host, bool expected)
    {
        await Assert.That(WorldEditorSession.IsLocalHost(host, 1290)).IsEqualTo(expected);
    }

    [Test]
    [Arguments(null, false)]
    [Arguments("Bearer ZWRpdG9yOnRlc3Q=", false)]
    [Arguments("Basic ZWRpdG9yOmJhZA==", false)]
    [Arguments("Basic ZWRpdG9yOnRlc3Q=", true)]
    public async Task IsAuthorized_ShouldRequireMatchingBasicCredential(string authorization, bool expected)
    {
        await Assert.That(WorldEditorSession.IsAuthorized(authorization, "ZWRpdG9yOnRlc3Q=")).IsEqualTo(expected);
    }

    [Test]
    [Arguments("http://127.0.0.1:1290", "1", true)]
    [Arguments("http://localhost:1290", "1", false)]
    [Arguments("http://127.0.0.1:1290", null, false)]
    [Arguments("null", "1", false)]
    [Arguments(null, "1", false)]
    public async Task IsSameOriginEdit_ShouldRequireMatchingOriginAndMarker(string origin, string marker, bool expected)
    {
        await Assert.That(WorldEditorSession.IsSameOriginEdit("127.0.0.1:1290", origin, marker)).IsEqualTo(expected);
    }
}
