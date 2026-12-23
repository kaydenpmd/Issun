using System.Diagnostics;
using System.Globalization;
using Microsoft.Win32;

namespace Issun.Core.Platform;

/// <summary>
/// Issun installs itself. A release is one .exe that ends up wherever the browser
/// put it; the first time it runs from anywhere else, it copies itself to
/// <c>%LOCALAPPDATA%\Programs\Issun\Issun.exe</c>, where per-user apps are installed on
/// Windows, registers an entry in Settings › Apps so it can be uninstalled
/// like anything else, and hands over to the copy. No installer, no admin.
///
/// Opening a newer download does the same over the installed copy, which is
/// how an update happens: the running Issun is asked to quit, the old .exe is
/// kept beside the new one as <c>Issun.exe.previous</c>, and the new one
/// starts. That is the procedure this repo's CLAUDE.md records doing by hand
/// ("Updating the installed copy"), rename first, because Windows lets a
/// running .exe be renamed but not overwritten.
///
/// The Run key and the Start menu entry need nothing from here. Both already
/// repoint themselves at whichever copy is running
/// (<see cref="Autostart.RepairIfMoved"/>, <see cref="StartMenuShortcut.Ensure"/>).
///
/// Local builds never install, for the same reason they leave the
/// Start menu alone. A bin folder is not somewhere to point the owner's setup.
/// </summary>
public sealed class SelfInstall
{
    public const string DefaultUninstallKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Issun";
    public const string ExeName = "Issun.exe";
    public const string PreviousName = "Issun.exe.previous";
    public const string UninstallArgument = "--uninstall";

    private readonly string _uninstallKeyPath;
    private readonly bool _releaseBuild;
    private readonly string? _unpackDir;

    /// <param name="installDir">Where Issun is installed; null means <see cref="DefaultInstallDir"/>.</param>
    /// <param name="exePath">The .exe that is running; null means this process's own.</param>
    /// <param name="uninstallKeyPath">Under HKEY_CURRENT_USER. Tests use a throwaway key.</param>
    /// <param name="releaseBuild">False for local builds, which never install.</param>
    /// <param name="unpackDir">What the running .exe unpacked, which uninstalling removes; null means this process's own, if it has one.</param>
    public SelfInstall(
        string? installDir = null,
        string? exePath = null,
        string uninstallKeyPath = DefaultUninstallKeyPath,
        bool? releaseBuild = null,
        string? unpackDir = null)
    {
        _unpackDir = unpackDir ?? UnpackFolder(AppContext.BaseDirectory);
        InstallDir = installDir ?? DefaultInstallDir;
        ExePath = exePath ?? Environment.ProcessPath ?? "";
        _uninstallKeyPath = uninstallKeyPath;
        _releaseBuild = releaseBuild ?? IssunInfo.IsRelease;
    }

    /// <summary>
    /// <c>%LOCALAPPDATA%\Programs\Issun</c>, the folder the owner's copy has
    /// been in since Sept 22, 2026. Under ISSUN_HOME, inside it instead, so a
    /// test copy never replaces the real one.
    /// </summary>
    public static string DefaultInstallDir =>
        Environment.GetEnvironmentVariable("ISSUN_HOME") is { Length: > 0 } home
            ? Path.Combine(home, "Programs", "Issun")
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Issun");

    /// <summary>
    /// The folder a single-file Issun.exe unpacked itself into, about 180 MB,
    /// when <paramref name="baseDirectory"/> is one: %TEMP%\.net\Issun\&lt;hash&gt;.
    /// Null for a build run from bin\, which unpacks nothing.
    /// </summary>
    public static string? UnpackFolder(string baseDirectory)
    {
        var own = new DirectoryInfo(baseDirectory.TrimEnd(Path.DirectorySeparatorChar));
        return own.Parent is { } parent
            && parent.Name.Equals("Issun", StringComparison.OrdinalIgnoreCase)
            && parent.Parent?.Name.Equals(".net", StringComparison.OrdinalIgnoreCase) == true
            ? own.FullName
            : null;
    }

    public string InstallDir { get; }

    public string ExePath { get; }

    public string InstalledExe => Path.Combine(InstallDir, ExeName);

    public string PreviousExe => Path.Combine(InstallDir, PreviousName);

    /// <summary>Running from the installed path already.</summary>
    public bool IsInstalledCopy => SamePath(ExePath, InstalledExe);

    /// <summary>A release build running from somewhere other than the install folder: a download to install.</summary>
    public bool ShouldInstall =>
        _releaseBuild
        && ExePath.Length > 0
        && !string.Equals(Path.GetFileName(ExePath), "dotnet.exe", StringComparison.OrdinalIgnoreCase)
        && !IsInstalledCopy;

    /// <summary>
    /// Copies this .exe into the install folder, keeping any copy already there
    /// as <see cref="PreviousExe"/>, and registers the uninstall entry. Throws
    /// on failure, having put the previous copy back where it was; the caller
    /// shows why. Whoever was running the installed copy must have quit first.
    /// </summary>
    public void Install()
    {
        Directory.CreateDirectory(InstallDir);
        var hadPrevious = File.Exists(InstalledExe);
        var oldVersion = hadPrevious ? DescribeVersion() : null;
        if (hadPrevious)
        {
            if (File.Exists(PreviousExe))
                File.Delete(PreviousExe);
            File.Move(InstalledExe, PreviousExe);
        }

        try
        {
            File.Copy(ExePath, InstalledExe, overwrite: false);
            if (new FileInfo(InstalledExe).Length != new FileInfo(ExePath).Length)
                throw new IOException("the copy came out a different size from the download");
        }
        catch (Exception ex)
        {
            Log.Write($"[install] copying {ExePath} to {InstalledExe} failed: {ex:message}");
            try
            {
                if (File.Exists(InstalledExe))
                    File.Delete(InstalledExe);
                if (hadPrevious)
                    File.Move(PreviousExe, InstalledExe);
            }
            catch (Exception undo)
            {
                Log.Write($"[install] and putting the previous copy back failed too: {undo:message}");
            }
            throw;
        }

        Log.Write(hadPrevious switch
        {
            true => $"[install] replaced {oldVersion:public} in {InstallDir} with {IssunInfo.VersionAndCommit:public}; the old one is kept as {PreviousName:public}",
            false => $"[install] installed {IssunInfo.VersionAndCommit:public} to {InstallDir} from {ExePath}",
        });
        WriteUninstallEntry(InstalledExe);
        RefreshShellIcons();
    }

    /// <summary>
    /// After a new .exe is put at the same path, so the taskbar and the Start
    /// menu show its icon rather than a cached one (<see cref="ShellIcons"/>).
    /// Only for the real install. Tests use a throwaway uninstall key, and
    /// must not touch the desktop's shell.
    /// </summary>
    private void RefreshShellIcons()
    {
        if (_uninstallKeyPath != DefaultUninstallKeyPath)
            return;
        ShellIcons.Refresh(InstalledExe,
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), StartMenuShortcut.FileName));
    }

    /// <summary>
    /// The installed copy keeps its Settings › Apps entry current: the version
    /// after an update, and an entry at all for a copy installed by hand before
    /// Issun did this itself. Never throws.
    /// </summary>
    public void EnsureRegistered()
    {
        try
        {
            if (!_releaseBuild || !IsInstalledCopy)
                return;
            using var key = Registry.CurrentUser.OpenSubKey(_uninstallKeyPath);
            if (key?.GetValue("DisplayVersion") as string == IssunInfo.Version
                && key.GetValue(CommitValue) as string == IssunInfo.Commit
                && SamePath(key.GetValue("InstallLocation") as string ?? "", InstallDir))
                return;
            WriteUninstallEntry(InstalledExe);
            Log.Write($"[install] registered {IssunInfo.VersionAndCommit:public} in Settings › Apps");
            // A new build at the installed path, put there by Install or by
            // hand: either way its icon may be new.
            RefreshShellIcons();
        }
        catch (Exception ex)
        {
            Log.Write($"[install] could not update the Settings › Apps entry: {ex:message}");
        }
    }

    /// <summary>
    /// Not one of Windows' values. Two builds of one day share a version, so
    /// EnsureRegistered reads the commit beside it to tell them apart.
    /// </summary>
    internal const string CommitValue = "IssunCommit";

    /// <summary>
    /// The values Windows' Installed apps list reads. Microsoft documents them
    /// under "Uninstall Registry Key" (learn.microsoft.com, Windows Installer).
    /// No Publisher. That is public text, and the owner's to write.
    /// </summary>
    internal void WriteUninstallEntry(string exe)
    {
        using var key = Registry.CurrentUser.CreateSubKey(_uninstallKeyPath);
        key.SetValue("DisplayName", "Issun");
        key.SetValue("DisplayIcon", exe + ",0");
        key.SetValue("DisplayVersion", IssunInfo.Version);
        key.SetValue(CommitValue, IssunInfo.Commit);
        key.SetValue("InstallLocation", Path.GetDirectoryName(exe) ?? InstallDir);
        key.SetValue("UninstallString", $"\"{exe}\" {UninstallArgument}");
        key.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd", CultureInfo.InvariantCulture));
        key.SetValue("NoModify", 1, RegistryValueKind.DWord);
        key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
        if (File.Exists(exe))
            key.SetValue("EstimatedSize", (int)Math.Min(int.MaxValue, new FileInfo(exe).Length / 1024), RegistryValueKind.DWord);
    }

    /// <summary>
    /// Everything the install added, except the person's settings, key, logs
    /// and history, which stay in %APPDATA% and %LOCALAPPDATA% so a reinstall
    /// uses them again. The .exe can't delete itself, or what it unpacked
    /// into %TEMP%, while it runs, so a hidden cmd removes both once this
    /// process has gone.
    /// </summary>
    public void Uninstall(IAutostart autostart, StartMenuShortcut shortcut)
    {
        try { autostart.Disable(); Log.Write($"[install] uninstall: removed Start with Windows"); }
        catch (Exception ex) { Log.Write($"[install] uninstall: could not remove Start with Windows: {ex:message}"); }

        try { shortcut.Remove(); }
        catch (Exception ex) { Log.Write($"[install] uninstall: could not remove the Start menu entry: {ex:message}"); }

        try
        {
            Registry.CurrentUser.DeleteSubKeyTree(_uninstallKeyPath, throwOnMissingSubKey: false);
            Log.Write($"[install] uninstall: removed the Settings › Apps entry");
        }
        catch (Exception ex) { Log.Write($"[install] uninstall: could not remove the Settings › Apps entry: {ex:message}"); }

        if (!Directory.Exists(InstallDir))
            return;
        try
        {
            // ping waits about two seconds without needing a console, which
            // timeout.exe does; by then this process has exited.
            var dir = InstallDir.TrimEnd('\\');
            // What this build unpacked goes too, and then the folder around it
            // if that leaves it empty. Another build's files stay, because a
            // copy that's still running may be using them.
            var unpacked = _unpackDir is null ? "" : $" & rmdir /s /q \"{_unpackDir}\" & rmdir \"{Path.GetDirectoryName(_unpackDir)}\"";
            Process.Start(new ProcessStartInfo("cmd.exe", $"/d /c ping -n 3 127.0.0.1 >nul & rmdir /s /q \"{dir}\"{unpacked}")
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                WindowStyle = ProcessWindowStyle.Hidden,
                WorkingDirectory = Path.GetTempPath(),
            });
            Log.Write($"[install] uninstall: {dir} will be removed once Issun has quit");
            if (_unpackDir is not null)
                Log.Write($"[install] uninstall: {_unpackDir}, which this build unpacked, will be removed then too");
        }
        catch (Exception ex)
        {
            Log.Write($"[install] uninstall: could not remove {InstallDir}: {ex:message}");
        }
    }

    // The build Install is about to replace, as its uninstall entry names it:
    // "2026.12.17-dev (a1b2c3d)", which tells two builds of one day apart, or
    // "0.1.0 (225)" from a build before Dec 17, 2026, whose DisplayVersion
    // held its build number. The installed copy rewrites the entry whenever it
    // starts (EnsureRegistered), so the entry describes that copy.
    private string DescribeVersion()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(_uninstallKeyPath);
            return key?.GetValue("DisplayVersion") is string { Length: > 0 } version
                ? IssunInfo.WithCommit(version, key.GetValue(CommitValue) as string)
                : "an earlier build";
        }
        catch
        {
            return "an earlier build";
        }
    }

    internal static bool SamePath(string a, string b)
    {
        if (a.Length == 0 || b.Length == 0)
            return false;
        try
        {
            return string.Equals(Path.GetFullPath(a).TrimEnd('\\'), Path.GetFullPath(b).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
        }
        catch (ArgumentException)
        {
            return false;
        }
    }
}
