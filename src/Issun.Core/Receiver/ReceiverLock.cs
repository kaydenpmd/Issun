namespace Issun.Core.Receiver;

/// <summary>
/// One receiver for each person on a Mac. The app won't open a second copy of
/// itself, and this is the receiver's own check, for a second copy of the app
/// in another folder. The first receiver holds the file open with no sharing,
/// which .NET makes an exclusive lock on the Mac as on Windows, and a second
/// receiver can't open it.
/// </summary>
public static class ReceiverLock
{
    /// <summary>The open lock file, to hold until the receiver ends, or null when another receiver has it.</summary>
    public static FileStream? TryTake(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        try
        {
            return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException)
        {
            return null;
        }
    }
}
