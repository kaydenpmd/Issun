using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;

namespace Issun.Core.Platform;

/// <summary>
/// Issun's entry in the Start menu.
///
/// Issun ships as one .exe with no installer, so nothing else would ever put it
/// there. Once "Start with Windows" hides it in the tray, the Start menu is
/// the only way most people will think to open it again. So a run does what an
/// installer would have: it adds the entry the first time, and repoints it when
/// the .exe has moved (the same rule <see cref="Autostart.RepairIfMoved"/>
/// follows, so the two always agree about which copy is Issun).
///
/// What it deliberately does not do is put back an entry the person deleted. A
/// marker file records that the entry was added once; after that, a missing
/// shortcut means somebody removed it, and recreating it on every launch would
/// undo their choice. Deleting the marker brings the behavior back.
///
/// Local builds leave the Start menu alone. They run out of a
/// bin folder, and repointing the owner's entry at one is exactly the kind of
/// quiet damage nobody would notice until the build folder was cleaned.
/// </summary>
public sealed class StartMenuShortcut
{
    public const string FileName = "Issun.lnk";

    /// <summary>
    /// The ID Windows knows Issun by, its AppUserModelID. The Start menu entry
    /// has it, and the app gives its process the same one before its first
    /// window. Windows matches a window to its Start menu entry and its
    /// taskbar pin by this ID, and uses it to put the entry back on a new PC.
    /// </summary>
    public const string AppId = "kaydenpmd.Issun";

    private readonly string _markerPath;
    private readonly string _pinsFolder;
    private readonly bool _releaseBuild;

    /// <param name="programsFolder">The per-user Start menu Programs folder; null means the real one.</param>
    /// <param name="markerPath">Where "the entry was added once" is recorded; null means beside Issun's data.</param>
    /// <param name="exePath">The .exe the entry opens; null means this process's own.</param>
    /// <param name="releaseBuild">False for local builds, which never touch the Start menu.</param>
    /// <param name="taskbarPinsFolder">Where Windows keeps the taskbar's pins; null means the real one.</param>
    public StartMenuShortcut(
        string? programsFolder = null,
        string? markerPath = null,
        string? exePath = null,
        bool? releaseBuild = null,
        string? taskbarPinsFolder = null)
    {
        _pinsFolder = taskbarPinsFolder ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "Microsoft", "Internet Explorer", "Quick Launch", "User Pinned", "TaskBar");
        ShortcutPath = Path.Combine(
            programsFolder ?? Environment.GetFolderPath(Environment.SpecialFolder.Programs), FileName);
        _markerPath = markerPath ?? Path.Combine(Paths.DataDir, "start-menu-added");
        ExePath = exePath ?? Environment.ProcessPath ?? "";
        _releaseBuild = releaseBuild ?? IssunInfo.IsRelease;
    }

    public string ShortcutPath { get; }

    public string ExePath { get; }

    /// <summary>
    /// What earlier builds put in the entry's description, which Windows shows
    /// when the pointer rests on the entry. The entry has none now. A run takes
    /// these off an existing entry; a description the person wrote stays.
    /// </summary>
    internal static readonly string[] OldDescriptions =
    [
        "Shows what Ammy is playing on Discord",
        "Shows what you're playing on Discord",
    ];

    /// <summary>
    /// Adds the entry on first run, repoints it if Issun has moved, takes off a
    /// description an earlier build gave it, gives it and the taskbar's pins
    /// of this .exe the app ID, and otherwise leaves it alone. Never throws. A
    /// Start menu problem is logged, not allowed to stop the receiver from
    /// starting.
    /// </summary>
    public void Ensure()
    {
        try
        {
            if (!_releaseBuild)
                return;
            if (string.IsNullOrWhiteSpace(ExePath)
                || string.Equals(Path.GetFileName(ExePath), "dotnet.exe", StringComparison.OrdinalIgnoreCase))
            {
                Log.Write($"[startmenu] not adding a Start menu entry: not running as Issun.exe");
                return;
            }

            if (File.Exists(ShortcutPath))
            {
                // Also covers an entry made by hand before Issun did this itself.
                // It counts as added, so deleting it later is respected too.
                MarkAdded();
                var target = ReadTarget(ShortcutPath);
                if (target is null || !SamePath(target, ExePath))
                {
                    Write();
                    Log.Write($"[startmenu] the Start menu entry opened {target ?? "nothing"}; it now opens {ExePath}");
                }
                else
                {
                    if (IsOldDescription(ReadDescription(ShortcutPath)))
                    {
                        ClearDescription();
                        Log.Write($"[startmenu] took the old description off the Start menu entry");
                    }
                    // An entry from a build before Issun had an app ID.
                    if (GiveAppId(ShortcutPath))
                        Log.Write($"[startmenu] gave the Start menu entry the app ID {AppId:public}");
                }
            }
            else if (!File.Exists(_markerPath))
            {
                // With the marker, the entry was added once and the person has
                // since removed it, so it stays removed.
                Write();
                MarkAdded();
                Log.Write($"[startmenu] added Issun to the Start menu ({ShortcutPath})");
            }
            GivePinsAppId();
        }
        catch (Exception ex)
        {
            Log.Write($"[startmenu] could not update the Start menu entry: {ex:message}");
        }
    }

    /// <summary>The .exe an existing shortcut opens, or null if it has none.</summary>
    internal static string? ReadTarget(string shortcutPath) =>
        WithShortcut(shortcutPath, link => (string?)link.TargetPath is { Length: > 0 } t ? t : null);

    /// <summary>An existing shortcut's description, or null if it has none.</summary>
    internal static string? ReadDescription(string shortcutPath) =>
        WithShortcut(shortcutPath, link => (string?)link.Description is { Length: > 0 } d ? d : null);

    private static bool IsOldDescription(string? description) =>
        description is not null && Array.IndexOf(OldDescriptions, description) >= 0;

    private void Write()
    {
        WithShortcut(ShortcutPath, link =>
        {
            link.TargetPath = ExePath;
            link.WorkingDirectory = Path.GetDirectoryName(ExePath) ?? "";
            link.IconLocation = ExePath + ",0";
            if (IsOldDescription((string?)link.Description))
                link.Description = "";
            link.Save();
            return 0;
        });
        GiveAppId(ShortcutPath);
    }

    /// <summary>
    /// Gives each taskbar pin that opens this .exe the app ID. A pin made
    /// before Issun had one has none, and Issun's window would then show as a
    /// second button beside its pin. Chrome does the same for its own pins
    /// (MigrateTaskbarPins). Other apps' pins aren't written to or logged.
    /// </summary>
    private void GivePinsAppId()
    {
        if (!Directory.Exists(_pinsFolder))
            return;
        foreach (var pin in Directory.EnumerateFiles(_pinsFolder, "*.lnk"))
        {
            string? target;
            try
            {
                target = ReadTarget(pin);
            }
            catch (Exception ex) when (ex is COMException or IOException or UnauthorizedAccessException)
            {
                continue; // Not a shortcut Windows can read, so not a pin of Issun.
            }
            if (target is null || !SamePath(target, ExePath))
                continue;
            try
            {
                if (GiveAppId(pin))
                    Log.Write($"[startmenu] gave the taskbar pin {Path.GetFileName(pin)} the app ID {AppId:public}");
            }
            catch (Exception ex) when (ex is COMException or IOException or UnauthorizedAccessException)
            {
                Log.Write($"[startmenu] could not give the taskbar pin {Path.GetFileName(pin)} the app ID: {ex:message}");
            }
        }
    }

    // Only the description: an icon or Start-in folder the person chose stays.
    private void ClearDescription() =>
        WithShortcut(ShortcutPath, link =>
        {
            link.Description = "";
            link.Save();
            return 0;
        });

    /// <summary>
    /// For uninstalling: the entry and the marker both go, so installing
    /// again adds the entry again.
    /// </summary>
    public void Remove()
    {
        if (File.Exists(ShortcutPath))
        {
            File.Delete(ShortcutPath);
            Log.Write($"[startmenu] removed the Start menu entry ({ShortcutPath})");
        }
        if (File.Exists(_markerPath))
            File.Delete(_markerPath);
    }

    private void MarkAdded()
    {
        if (File.Exists(_markerPath))
            return;
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_markerPath))!);
        File.WriteAllText(_markerPath, "Issun added its Start menu entry once. Delete this file to have it added again.\r\n");
    }

    /// <summary>
    /// .lnk files are written through Windows Script Host's shell object, the
    /// same one PowerShell scripts use, rather than hand-declaring IShellLinkW
    /// and IPersistFile, which is fifty lines of interop for four properties.
    /// </summary>
    private static T WithShortcut<T>(string shortcutPath, Func<dynamic, T> use)
    {
        var type = Type.GetTypeFromProgID("WScript.Shell")
            ?? throw new PlatformNotSupportedException("Windows Script Host (WScript.Shell) is not available");
        dynamic shell = Activator.CreateInstance(type)!;
        try
        {
            dynamic link = shell.CreateShortcut(shortcutPath);
            try { return use(link); }
            finally { Marshal.FinalReleaseComObject(link); }
        }
        finally
        {
            Marshal.FinalReleaseComObject(shell);
        }
    }

    /// <summary>A shortcut's app ID, or null if it has none.</summary>
    internal static string? ReadAppId(string shortcutPath) =>
        WithLink(shortcutPath, StgmRead, (_, store) =>
        {
            store.GetValue(AppIdKey, out var value);
            try
            {
                return value.Type == VtLpwstr ? Marshal.PtrToStringUni(value.Pointer) : null;
            }
            finally
            {
                PropVariantClear(ref value);
            }
        });

    /// <summary>Gives a shortcut the app ID if it has another or none. True when it wrote the file.</summary>
    private static bool GiveAppId(string shortcutPath)
    {
        if (ReadAppId(shortcutPath) == AppId)
            return false;
        return WithLink(shortcutPath, StgmReadWrite, (link, store) =>
        {
            var value = new PropVariant { Type = VtLpwstr, Pointer = Marshal.StringToCoTaskMemUni(AppId) };
            try
            {
                store.SetValue(AppIdKey, value);
                store.Commit();
            }
            finally
            {
                PropVariantClear(ref value);
            }
            link.Save(shortcutPath, true);
            return true;
        });
    }

    /// <summary>
    /// Windows Script Host's shortcut has no app ID, so that one property goes
    /// through the shell's own link object, as Microsoft's sample for a
    /// desktop app's shortcut sets it.
    /// </summary>
    private static T WithLink<T>(string shortcutPath, int mode, Func<IPersistFile, IPropertyStore, T> use)
    {
        var link = (IPersistFile)Activator.CreateInstance(Type.GetTypeFromCLSID(ShellLinkClass)!)!;
        try
        {
            link.Load(shortcutPath, mode);
            return use(link, (IPropertyStore)link);
        }
        finally
        {
            Marshal.FinalReleaseComObject(link);
        }
    }

    private static readonly Guid ShellLinkClass = new("00021401-0000-0000-C000-000000000046");

    // System.AppUserModel.ID, PKEY_AppUserModel_ID in propkey.h.
    private static readonly PropertyKey AppIdKey = new() { FormatId = new("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), PropertyId = 5 };

    private const int StgmRead = 0, StgmReadWrite = 2;
    private const ushort VtLpwstr = 31;

    [StructLayout(LayoutKind.Sequential)]
    private struct PropertyKey
    {
        public Guid FormatId;
        public uint PropertyId;
    }

    // PROPVARIANT, 24 bytes in a 64-bit process: its type, and for a string the pointer to it.
    [StructLayout(LayoutKind.Explicit, Size = 24)]
    private struct PropVariant
    {
        [FieldOffset(0)] public ushort Type;
        [FieldOffset(8)] public nint Pointer;
    }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore
    {
        void GetCount(out uint count);
        void GetAt(uint index, out PropertyKey key);
        void GetValue(in PropertyKey key, out PropVariant value);
        void SetValue(in PropertyKey key, in PropVariant value);
        void Commit();
    }

    [DllImport("ole32.dll")]
    private static extern int PropVariantClear(ref PropVariant value);

    private static bool SamePath(string a, string b)
    {
        try
        {
            return string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }
}
