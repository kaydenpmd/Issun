namespace Issun.Core.Tests.Platform;

/// <summary>A folder of its own for one test, removed afterwards.</summary>
public sealed class TempFolder : IDisposable
{
    /// <summary>
    /// The folder's name is 12 of a new GUID's 32 digits, so a socket in it fits.
    /// A socket's path can be at most 104 characters on the Mac, whose temporary
    /// folder alone takes 49, and with all 32 digits the fake tailscaled's socket
    /// took 108 (CI run 51256621552). FakeDiscordServer.NewPrefix is short for
    /// the same reason.
    /// </summary>
    public TempFolder()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "IssunTests", Guid.NewGuid().ToString("N")[..12]);
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public string File(string name) => System.IO.Path.Combine(Path, name);

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path, recursive: true);
        }
        catch (IOException)
        {
            // Something still has a file open; the OS temp cleaner gets it later.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
