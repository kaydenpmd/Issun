using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Media;
using Issun.Core;
using Issun.Platform;
using Issun.Presentation;
using Issun.Threading;
using Issun.Views;

namespace Issun.ViewModels;

public enum SetupPage { Tailscale = 0, Source = 1, StartWithWindows = 2 }

/// <summary>
/// The setup window: three pages, each one live. Connect your relay comes
/// straight after Tailscale (the owner, Nov 12, 2026), and its endpoint is a
/// field: filled from Tailscale when it has an address, editable either way,
/// and applied by the QR code's reload button or on leaving the page.
/// The Tailscale buttons act when clicked, Start with Windows applies when
/// ticked, and the last page watches for the source's first push. So every page
/// shows the real state of what it set up. Next moves on, except that on the
/// Tailscale page it first checks Tailscale has an address for this PC with
/// Funnel on; Skip moves on without that check. The Discord page that came
/// first went on Nov 16, 2026 (the owner: "remove the first page (discord)
/// from setup").
///
/// The structure is Microsoft's wizard guidance, read Nov 11, 2026, and saved in
/// the design-research library (microsoft/windows-setup-wizards): no welcome
/// page, a main instruction on every page, Back and Next, Cancel that becomes
/// Close on the last page. Everything else is the main window's own cards and
/// type, which follow Windows 11 Settings.
/// </summary>
public sealed class SetupViewModel : Observable, IDisposable
{
    public const string TailscaleDownload = "https://tailscale.com/download";


    private readonly IIssunHost _host;
    private readonly DispatcherQueue _dispatcher;
    private readonly Coalescer _refresh;
    private readonly DispatcherQueueTimer _ticker;
    private HostSnapshot _snapshot = new();
    private bool _disposed;

    /// <param name="firstRun">The setup that opens by itself on a first run, the only one that ticks Start with Windows by itself.</param>
    public SetupViewModel(IIssunHost host, DispatcherQueue dispatcher, SetupPage startPage = SetupPage.Tailscale, bool firstRun = false)
    {
        _host = host;
        _dispatcher = dispatcher;
        _page = startPage;
        _refresh = new Coalescer(dispatcher, TimeSpan.FromMilliseconds(250), "setup refresh", Refresh);
        _ticker = dispatcher.CreateTimer();
        _ticker.Interval = TimeSpan.FromSeconds(1);
        _ticker.Tick += (_, _) => Tick();

        Pairing = new PairingViewModel(host, dispatcher, "setup");
        Pairing.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(PairingViewModel.SourceConnected))
                SourceConnectedChanged();
        };

        BackCommand = new Command(() => Go(_page - 1), () => _page > SetupPage.Tailscale, this);
        NextCommand = new AsyncCommand("setup: next", NextAsync, ex =>
        {
            Log.Write($"[setup] Next failed on the {Describe(_page)} page: {ex.Message}");
            if (_page == SetupPage.Tailscale) TailscaleError = $"Couldn't check Tailscale: {ex.Message}";
        }, () => _page switch
        {
            SetupPage.Source => Pairing.SourceConnected,
            _ => true,
        });
        SkipCommand = new Command(() =>
        {
            Log.Write($"[setup] Skip on the {Describe(_page)} page");
            if (_page == SetupPage.StartWithWindows)
            {
                // Past the last page there's nothing to go to, so Skip ends setup
                // as Finish does, keeping the startup choice as it is.
                Log.Write("[setup] Skip: setup finished");
                CloseRequested?.Invoke();
            }
            else
                Go(_page + 1);
        });
        CloseCommand = new Command(() => CloseRequested?.Invoke());
        // Installs with winget, as the owner asked (Nov 12, 2026). Where there is
        // no winget (some Windows 10 and LTSC installs, Windows Sandbox) it opens
        // the download page instead, as the button did before, and says to
        // install Tailscale from there.
        GetTailscaleCommand = new AsyncCommand("setup: install Tailscale", async () =>
        {
            TailscaleError = null;
            var result = await _host.InstallTailscaleAsync();
            if (result.WingetMissing)
            {
                Open(TailscaleDownload, "Tailscale's download page (no winget)");
                TailscaleError = "Issun can't install Tailscale on this PC. Install it from the download page in your browser, and then select Next.";
            }
            else if (!result.Ok)
                TailscaleError = $"Couldn't install Tailscale: {result.Output}";
        }, ex => TailscaleError = $"Couldn't install Tailscale: {ex.Message}");

        CheckTailscaleCommand = new AsyncCommand("setup: check Tailscale", async () =>
        {
            TailscaleError = null;
            await _host.RefreshTailscaleAsync();
        }, ex => TailscaleError = $"Couldn't check Tailscale: {ex.Message}");

        EnableFunnelCommand = new AsyncCommand("setup: turn on Funnel", async () =>
        {
            TailscaleError = null;
            FunnelOutput = null;
            var (ok, output) = await _host.EnableFunnelAsync();
            var text = output.Trim();
            if (!ok)
                FunnelOutput = text.Length > 0 ? text : "Tailscale didn't say why.";
        }, ex => TailscaleError = $"Couldn't turn on Funnel: {ex.Message}");

        EnableUnattendedCommand = new AsyncCommand("setup: turn on Run unattended", async () =>
        {
            TailscaleError = null;
            var (ok, output) = await _host.EnableUnattendedAsync();
            if (!ok)
                TailscaleError = output;
        }, ex => TailscaleError = $"Couldn't turn on Run unattended: {ex.Message}");

        _host.Changed += OnHostChanged;
        Log.Write($"[setup] opened on the {Describe(_page)} page");
        Refresh();
        // Arriving at the Tailscale page asks Tailscale afresh (Go does it when
        // a page change arrives there); now that setup opens on it, opening does
        // too, so "Set up again" long after Issun started shows what's true now.
        if (_page == SetupPage.Tailscale)
            CheckTailscaleCommand.Execute(null);
        _ = ReadStartWithWindowsAsync(firstRun);
    }

    /// <summary>The window closes itself when this fires: Cancel, Close, or Escape.</summary>
    public event Action? CloseRequested;

    // ───────────────────────────── Pages ─────────────────────────────

    private SetupPage _page;

    public SetupPage Page => _page;

    public bool OnTailscalePage => _page == SetupPage.Tailscale;
    public bool OnStartPage => _page == SetupPage.StartWithWindows;

    /// <summary>The last page's Yes and No radio buttons, both views of <see cref="StartWithWindows"/>.</summary>
    public bool LaunchYes
    {
        get => StartWithWindows;
        set { if (value && !StartWithWindows) { Log.Write("[setup] Launch on startup: Yes"); StartWithWindows = true; } }
    }

    public bool LaunchNo
    {
        get => !StartWithWindows;
        set { if (value && StartWithWindows) { Log.Write("[setup] Launch on startup: No"); StartWithWindows = false; } }
    }
    public bool OnSourcePage => _page == SetupPage.Source;

    /// <summary>"Cancel" until the last page, then "Close": Microsoft's wizard rule once the task is done.</summary>
    /// <summary>
    /// "Cancel" on every page. Next finishes setup on the last one (the owner,
    /// Nov 12, 2026: "make sure Next is still there"), so no page is a finished
    /// one, which is when Microsoft's guidance renames Cancel to Close.
    /// </summary>
    public string CloseLabel => "Cancel";

    public bool ShowNext => true;

    /// <summary>Finish on the last page, where it ends setup (the owner's yes, Nov 12, 2026, after Microsoft's wizard guidance); Next elsewhere.</summary>
    public string NextLabel => _page == SetupPage.StartWithWindows ? "Finish" : "Next";

    public Command BackCommand { get; }
    public AsyncCommand NextCommand { get; }
    public Command SkipCommand { get; }

    /// <summary>
    /// Next, as the owner set it out on Nov 12, 2026. On the Tailscale page it
    /// asks Tailscale for this PC's address and stays put with an error if
    /// there is none, or when Funnel isn't on (Skip is the way past without
    /// Tailscale). Elsewhere it moves on.
    /// </summary>
    private async Task NextAsync()
    {
        switch (_page)
        {
            case SetupPage.Tailscale:
                TailscaleError = null;
                await _host.RefreshTailscaleAsync();
                if (_host.Snapshot.Tailscale?.PublicBase is null)
                {
                    Log.Write("[setup] Next on the Tailscale page: Tailscale has no address for this PC yet, staying");
                    TailscaleError = "This PC doesn't have a Tailscale address. Finish setting up Tailscale, and then select Next.";
                    return;
                }
                // Funnel too, the owner's ask the same day: an address with
                // Funnel off is one the phone can't reach.
                if (_host.Snapshot.Tailscale is not { FunnelOn: true, FunnelTargetsPort: true })
                {
                    Log.Write("[setup] Next on the Tailscale page: Tailscale has an address but Funnel isn't on for Issun's port, staying");
                    TailscaleError = "Funnel isn't on for Issun. Turn on Funnel, and then select Next.";
                    return;
                }
                Log.Write("[setup] Next on the Tailscale page: Tailscale has this PC's address and Funnel is on");
                Go(SetupPage.Source);
                break;
            case SetupPage.StartWithWindows:
                Log.Write("[setup] Finish: setup finished");
                CloseRequested?.Invoke();
                break;
            default:
                Go(_page + 1);
                break;
        }
    }
    public Command CloseCommand { get; }

    private void Go(SetupPage page)
    {
        if (page < SetupPage.Tailscale || page > SetupPage.StartWithWindows || page == _page)
            return;
        // Leaving Connect your relay with an edited endpoint still applies it.
        if (_page == SetupPage.Source)
            _ = Pairing.ApplyPendingAsync();
        Log.Write($"[setup] {Describe(_page)} -> {Describe(page)}");
        _page = page;
        Raise(nameof(Page));
        Raise(nameof(OnTailscalePage));
        Raise(nameof(OnStartPage));
        Raise(nameof(OnSourcePage));
        Raise(nameof(CloseLabel));
        Raise(nameof(ShowNext));
        Raise(nameof(NextLabel));
        if (page == SetupPage.Tailscale)
            CheckTailscaleCommand.Execute(null);
        // Without this Next stayed disabled after Back from the last page
        // (sandbox, Nov 12, 2026, in the WPF build).
        NextCommand.RaiseCanExecuteChanged();
    }

    // The pages' names in the log. The second page's title has been Connect
    // your relay since Dec 11, 2026, and its log lines keep their old name,
    // so a search of the log finds them in every build.
    internal static string Describe(SetupPage page) => page switch
    {
        SetupPage.Tailscale => "Tailscale",
        SetupPage.StartWithWindows => "Start with Windows",
        _ => "Connect your source",
    };

    // ───────────────────────────── Tailscale ─────────────────────────────



    public AsyncCommand GetTailscaleCommand { get; }

    public AsyncCommand CheckTailscaleCommand { get; }
    public AsyncCommand EnableFunnelCommand { get; }
    public AsyncCommand EnableUnattendedCommand { get; }

    public StatusLine TailscaleStatus { get => _tailscaleStatus; private set => Set(ref _tailscaleStatus, value); }
    private StatusLine _tailscaleStatus = new("Checking…");

    /// <summary>Tailscale isn't on this PC. The card says so and offers Install.</summary>
    public bool OfferInstall { get => _offerInstall; private set => Set(ref _offerInstall, value); }
    private bool _offerInstall;

    public bool OfferFunnel { get => _offerFunnel; private set => Set(ref _offerFunnel, value); }
    private bool _offerFunnel;

    public StatusLine UnattendedStatus { get => _unattendedStatus; private set => Set(ref _unattendedStatus, value); }
    private StatusLine _unattendedStatus = new("Checking…");

    public bool ShowUnattended { get => _showUnattended; private set => Set(ref _showUnattended, value); }
    private bool _showUnattended;

    public bool OfferUnattended { get => _offerUnattended; private set => Set(ref _offerUnattended, value); }
    private bool _offerUnattended;

    public string? FunnelOutput { get => _funnelOutput; private set => Set(ref _funnelOutput, value); }
    private string? _funnelOutput;

    public string? TailscaleError { get => _tailscaleError; private set => Set(ref _tailscaleError, value); }
    private string? _tailscaleError;

    /// <summary>
    /// Run unattended, in words. Off, Tailscale waits for its tray app after a
    /// restart, which is what kept Funnel down for three hours after the
    /// Sept 23, 2026, reboot (Issun's CLAUDE.md, the owner's live test).
    /// </summary>
    internal static StatusLine Unattended(bool? on) => on switch
    {
        true => new("On: Tailscale connects when this PC starts, before you sign in"),
        false => new("Off: after a restart, Tailscale waits until you sign in to Windows"),
        null => new("Couldn't tell whether it's on"),
    };

    // ───────────────────────────── Start with Windows ─────────────────────────────

    private bool _startWithWindows;

    public bool StartWithWindows
    {
        get => _startWithWindows;
        set
        {
            if (!SetStartWithWindows(value))
                return;
            Log.Write($"[setup] Start with Windows {(value ? "ticked" : "unticked")}");
            _ = Task.Run(() =>
            {
                try { _host.StartWithWindows = value; }
                catch (Exception ex) { Log.Write($"[setup] couldn't change Start with Windows: {ex.Message}"); }
            });
        }
    }

    /// <summary>
    /// Keeps the value and tells Yes and No as well as StartWithWindows, for
    /// a choice and a reading of the registry alike. The reading once told
    /// only StartWithWindows, so one that came after the page's bindings left
    /// No showing while Windows had Issun on, and picking No then changed
    /// nothing (code review, Nov 27, 2026). False when nothing changed.
    /// </summary>
    private bool SetStartWithWindows(bool on)
    {
        if (!Set(ref _startWithWindows, on, nameof(StartWithWindows)))
            return false;
        Raise(nameof(LaunchYes));
        Raise(nameof(LaunchNo));
        return true;
    }

    private async Task ReadStartWithWindowsAsync(bool firstRun)
    {
        try
        {
            var on = await Task.Run(() => _host.StartWithWindows);
            // A fresh install starts with Windows unless the person unticks it.
            // Issun does nothing for Discord while it isn't running. Only the
            // setup that opened by itself does this. The host's FirstRun stays
            // true for the whole first session, so Set up again later in it
            // turned the entry back on after the person had picked No (code
            // review, Nov 27, 2026). Set up again shows what Windows has.
            if (!on && firstRun)
                StartWithWindows = true;
            else
                SetStartWithWindows(on);
        }
        catch (Exception ex)
        {
            Log.Write($"[setup] couldn't read Start with Windows: {ex.Message}");
        }
    }

    // ───────────────────────────── Source ─────────────────────────────

    /// <summary>Connect your relay's cards: the same ones the main window shows.</summary>
    public PairingViewModel Pairing { get; }

    /// <summary>--screenshot --expanded: draw the QR code too. Only ever on the demo host's made-up key.</summary>
    public void ShowQrForScreenshot() => Pairing.ShowQrForScreenshot();

    public StatusLine SourceStatus { get => _sourceStatus; private set => Set(ref _sourceStatus, value); }
    private StatusLine _sourceStatus = new("Waiting for the first push");

    // ───────────────────────────── Refresh ─────────────────────────────

    private void OnHostChanged() => _refresh.Signal();

    public void SetVisible(bool visible)
    {
        if (visible && !_disposed)
        {
            Refresh();
            _ticker.Start();
        }
        else
        {
            _ticker.Stop();
        }
    }

    private bool _sourceSeenLogged;

    /// <summary>
    /// Next on Connect your relay follows whether a source is checking in
    /// (the owner, Nov 12, 2026: the check runs by itself, so Next only follows
    /// it).
    /// </summary>
    private void SourceConnectedChanged()
    {
        Log.Write(Pairing.SourceConnected ? "[setup] Connect your source: connected, Next available" : "[setup] Connect your source: waiting, Next greyed out");
        NextCommand.RaiseCanExecuteChanged();
    }

    private void Refresh()
    {
        if (_disposed)
            return;
        var s = _snapshot = _host.Snapshot;


        TailscaleStatus = StatusText.Tailscale(s.Tailscale, s.Server.Port);
        OfferInstall = s.Tailscale is { Installed: false };
        OfferFunnel = StatusText.OfferFunnel(s.Tailscale);
        ShowUnattended = s.Tailscale is { Running: true };
        UnattendedStatus = Unattended(s.Tailscale?.Unattended);
        OfferUnattended = s.Tailscale is { Running: true, Unattended: false };

        Pairing.Refresh(s);
        Tick();
    }

    private void Tick()
    {
        var s = _snapshot;
        SourceStatus = StatusText.Phone(s, SystemClock.Instance.Now, DateTime.Now);
        Pairing.Tick(s);
        if (!_sourceSeenLogged && s.LastCheckinAt > 0 && !s.PhoneSilent)
        {
            _sourceSeenLogged = true;
            Log.Write($"[setup] the source is checking in ({NowPlayingText.SourceVersion(s.SourceName, s.PhoneVersion) ?? "unnamed"})");
        }
    }

    private static void Open(string url, string what)
    {
        Log.Write($"[setup] opening {what}");
        DesktopShell.OpenLink(new Uri(url));
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _host.Changed -= OnHostChanged;
        _ticker.Stop();
        _ = Pairing.ApplyPendingAsync();
        Log.Write($"[setup] closed on the {Describe(_page)} page");
    }
}
