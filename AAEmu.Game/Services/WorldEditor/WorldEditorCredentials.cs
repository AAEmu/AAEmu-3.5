using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;

namespace AAEmu.Game.Services.WorldEditor;

/// <summary>
/// Per-user password used by the local World Editor page (HTTP Basic auth, user "editor").
/// The password is generated once and stored in the current user's local application data folder.
/// </summary>
internal static class WorldEditorCredentials
{
    internal const string UserName = "editor";
    private const UnixFileMode PrivateDirectory = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
    private const UnixFileMode PrivateFile = UnixFileMode.UserRead | UnixFileMode.UserWrite;

    internal static string GetPasswordPath(int port)
    {
        var localData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(localData))
            throw new InvalidOperationException("The server account has no local application data directory.");

        return Path.Combine(localData, "AAEmu.WorldEditor", $"password-{port}.txt");
    }

    internal static string LoadOrCreatePassword(int port)
    {
        var path = GetPasswordPath(port);
        var directory = Path.GetDirectoryName(path)!;
        if (OperatingSystem.IsWindows())
            ProtectWindowsDirectory(directory);
        else
            Directory.CreateDirectory(directory, PrivateDirectory);

        RejectLink(directory);
        if (!OperatingSystem.IsWindows())
            File.SetUnixFileMode(directory, PrivateDirectory);

        if (!File.Exists(path))
        {
            var password = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
            if (!OperatingSystem.IsWindows())
                options.UnixCreateMode = PrivateFile;
            using var stream = new FileStream(path, options);
            using var writer = new StreamWriter(stream);
            writer.Write(password);
            return password;
        }

        RejectLink(path);
        if (OperatingSystem.IsWindows())
            ProtectWindowsFile(path);
        else
            File.SetUnixFileMode(path, PrivateFile);

        var existing = File.ReadAllText(path).Trim();
        if (existing.Length != 64 || existing.AsSpan().ContainsAnyExcept("0123456789ABCDEFabcdef"))
            throw new InvalidDataException("The World Editor password file must contain 64 hexadecimal characters.");

        return existing;
    }

    private static void RejectLink(string path)
    {
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("The World Editor credential path contains a symbolic link or reparse point.");
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static void ProtectWindowsDirectory(string path)
    {
        using var identity = WindowsIdentity.GetCurrent();
        var owner = identity.User ?? throw new InvalidOperationException("The server account has no security identifier.");
        var security = new DirectorySecurity();
        security.SetOwner(owner);
        security.SetAccessRuleProtection(true, false);
        security.AddAccessRule(new FileSystemAccessRule(owner, FileSystemRights.FullControl,
            InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        var directory = new DirectoryInfo(path);
        if (directory.Exists)
        {
            RejectLink(path);
            directory.SetAccessControl(security);
        }
        else
        {
            directory.Create(security);
        }
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static void ProtectWindowsFile(string path)
    {
        using var identity = WindowsIdentity.GetCurrent();
        var owner = identity.User ?? throw new InvalidOperationException("The server account has no security identifier.");
        var security = new FileSecurity();
        security.SetOwner(owner);
        security.SetAccessRuleProtection(true, false);
        security.AddAccessRule(new FileSystemAccessRule(owner, FileSystemRights.FullControl, AccessControlType.Allow));
        new FileInfo(path).SetAccessControl(security);
    }
}
