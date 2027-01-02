using System.Globalization;
using Issun.Core;
using Issun.Platform;
using Issun.Presentation;
using Issun.Startup;
using Issun.Views;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Media;

namespace Issun.ViewModels;

/// <summary>
/// Connect your relay: whether a source is checking in, the QR code, the
/// endpoint, the key and the port. The setup window's page and the main window's
/// section are the same cards on this one view model (the owner, Nov 12, 2026:
/// "i want parity between the connect your source screen on setup and on the
/// main screen", "favor the setup screen"), so they can't differ.
///
/// The endpoint is a field: Tailscale's endpoint until edited, editable either
/// way, and applied by Regenerate or when the owner leaves (the setup page,
/// or the main window closing). Applying puts it in the QR code and saves
/// nothing, because Issun's own address is always Tailscale's. The QR code is
/// blurred and the key is dots until Show.
/// </summary>
public sealed class PairingViewModel : Observable
{
    private readonly IIssunHost _host;
    private readonly UiState? _uiState;
    private readonly LogText _tag;

    /// <param name="uiState">Keeps whether the list of sources is open. A screenshot has none.</param>
    /// <param name="tag">The log lines' tag: "setup" or "ui", the window it's in.</param>
    public PairingViewModel(IIssunHost host, DispatcherQueue dispatcher, UiState? uiState, string tag)
    {
        _host = host;
        _uiState = uiState;
        _tag = $"{tag:public}";
        EndpointCopied = new Flash(dispatcher);
        KeyCopied = new Flash(dispatcher);

        CopyEndpointCommand = new AsyncCommand($"{tag}: copy endpoint", async () =>
        {
            if (_endpointText.Trim() is { Length: > 0 } url)
                EndpointProblem = Copied(EndpointCopied, await DesktopShell.CopyAsync(url, "endpoint"), EndpointProblem);
        }, _ => EndpointProblem = Copied(EndpointCopied, false, EndpointProblem), () => _endpointText.Trim().Length > 0);

        ReloadQrCommand = new AsyncCommand($"{tag}: reload QR code", async () => { await ApplyEndpointAsync(); },
            ex => EndpointProblem = $"Couldn't regenerate the QR code: {ex.Message}");

        // A new key straight away: the owner asked for the button, not a
        // confirmation (Nov 12, 2026, for the setup page, and the main window
        // follows it).
        NewKeyCommand = new AsyncCommand($"{tag}: new key", async () =>
        {
            KeyProblem = null;
            Log.Write($"[{_tag}] making a new key");
            await _host.RegenerateKeyAsync();
            KeyShown = true;
            Raise(nameof(KeyText));
            Raise(nameof(KeyDisplay));
            Raise(nameof(KeyName));
            KeyChanged();
        }, ex =>
        {
            Log.Write($"[{_tag}] couldn't make a new key: {ex:message}");
            KeyProblem = $"Couldn't create a new key: {ex.Message}";
        });

        CopyKeyCommand = new AsyncCommand($"{tag}: copy key", async () =>
        {
            KeyProblem = Copied(KeyCopied, await DesktopShell.CopyAsync(_host.Settings.Key, "key"), KeyProblem);
        }, _ => KeyProblem = Copied(KeyCopied, false, KeyProblem));

        // Show and Hide, the owner's words; the same pair for the key and the code.
        ToggleKeyCommand = new Command(() => KeyShown = !KeyShown);
        ToggleQrCommand = new Command(() => QrShown = !QrShown, () => _qrPixels is not null, this);
    }

    /// <summary>
    /// Reports a card's copy, and returns the card's problem after it. A copy
    /// that failed says so in the card's error line until one works, where
    /// the cards showed nothing either way (the guidelines check of Dec 27,
    /// 2026). The owner approved the words for the two cards on Dec 11, 2026.
    /// </summary>
    private static string? Copied(Flash flash, bool copied, string? problem)
    {
        flash.ShowCopied(copied);
        if (!copied)
            return Flash.CouldntCopy;
        return problem == Flash.CouldntCopy ? null : problem;
    }

    public Flash EndpointCopied { get; }
    public Flash KeyCopied { get; }
    public AsyncCommand CopyEndpointCommand { get; }
    public AsyncCommand CopyKeyCommand { get; }
    public Command ToggleKeyCommand { get; }
    public Command ToggleQrCommand { get; }
    public AsyncCommand ReloadQrCommand { get; }
    public AsyncCommand NewKeyCommand { get; }

    /// <summary>Reads the host's state again. UI thread; the owning view model calls it on every refresh.</summary>
    public void Refresh(HostSnapshot s)
    {
        // Until the field is edited, it follows what Issun knows: Tailscale's
        // endpoint, or the public address already set.
        if (!_endpointTouched && s.EndpointUrl != _qrEndpoint)
            FillEndpoint(s.EndpointUrl);
        Raise(nameof(KeyText));
        Raise(nameof(KeyDisplay));
        Raise(nameof(KeyName));
        KeyChanged();
        UpdateQr();
        if (!Sources.SequenceEqual(s.Sources))
        {
            Sources = s.Sources;
            Raise(nameof(Sources));
            Raise(nameof(HasSources));
            Raise(nameof(SourcesExpanded));
        }
        SourceConnected = s.LastCheckinAt > 0 && !s.PhoneSilent;
        Status = SourceConnected ? NowPlayingText.Connected(Sources.Count) : "Waiting...";
    }

    /// <summary>
    /// A source is checking in now. Until it is, the Status card shows a
    /// ProgressRing and the owner's "Waiting..." (Nov 12, 2026), then
    /// "Connected", with no mark since Dec 17, 2026.
    /// </summary>
    public bool SourceConnected { get => _sourceConnected; private set => Set(ref _sourceConnected, value); }
    private bool _sourceConnected;

    /// <summary>The Status card's words.</summary>
    public string Status
    {
        get => _status;
        private set
        {
            if (Set(ref _status, value))
                Raise(nameof(StatusName));
        }
    }
    private string _status = "Waiting...";

    /// <summary>The whole card for a screen reader, which reads a card that opens by its title alone.</summary>
    public string StatusName => $"Status, {Status}";

    /// <summary>
    /// The sources under Status, such as "Ammy on iPhone" (the owner, Jan 1,
    /// 2027: "a drop-down list of endpoints that's expanded by default", "same
    /// approach in issun since i'll want to connect that to multiple"). While
    /// it's empty the card doesn't open.
    /// </summary>
    public IReadOnlyList<string> Sources { get; private set; } = [];

    public bool HasSources => Sources.Count > 0;

    /// <summary>The list starts closed from this many sources on, as Ammy's list of endpoints does.</summary>
    private const int ManySources = 4;

    /// <summary>The list is open: as someone left it, or while it's short.</summary>
    public bool SourcesExpanded
    {
        get => _uiState?.SourcesExpanded ?? Sources.Count < ManySources;
        set
        {
            if (value == SourcesExpanded)
                return;
            _uiState?.SaveSourcesExpanded(value);
            Log.Write($"[{_tag}] the list under Status {(value ? "opened" : "closed"):public}");
            Raise(nameof(SourcesExpanded));
        }
    }

    /// <summary>The port Issun listens on, as the settings file has it. Only the file changes it, so the card reads it once.</summary>
    public string PortText => _host.Settings.Port.ToString(CultureInfo.InvariantCulture);

    // ───────────────────────────── Endpoint ─────────────────────────────

    private string _endpointText = "";

    /// <summary>The endpoint the QR code encodes, as last applied; null for none.</summary>
    private string? _qrEndpoint;

    /// <summary>
    /// The key the QR code encodes. Not read live from the settings, so a new key
    /// made while the endpoint is being edited waits for the reload button
    /// (the owner, Nov 12, 2026).
    /// </summary>
    private string? _qrKey;

    /// <summary>The field's text when it was last filled in or applied; an edit back to it is undone.</summary>
    private string _appliedEndpointText = "";

    /// <summary>The field differs from what was last applied.</summary>
    private bool _endpointDirty;

    /// <summary>
    /// A new key was made while the endpoint was being edited, so the code
    /// still encodes the old one. Keeps the reload button up even if the edit
    /// is undone, until it is pressed.
    /// </summary>
    private bool _qrKeyStale;

    /// <summary>Edited at all, so Tailscale no longer fills the field in.</summary>
    private bool _endpointTouched;

    /// <summary>
    /// The endpoint field (the owner, Nov 12, 2026): Tailscale's endpoint when
    /// it has one, editable whether or not it does. An edit shows the QR
    /// code's reload button, as an edited field in Ammy shows Restart.
    /// </summary>
    public string EndpointText
    {
        get => _endpointText;
        set
        {
            if (!Set(ref _endpointText, value ?? ""))
                return;
            _endpointTouched = true;
            EndpointProblem = null;
            // As in Ammy: typing back what was there undoes the edit, and the
            // button goes, unless a new key is waiting to go into the code.
            var dirty = _endpointText != _appliedEndpointText;
            if (dirty != _endpointDirty)
                Log.Write($"[{_tag}] endpoint {(dirty ? "edited" : "edit undone"):public}");
            _endpointDirty = dirty;
            Raise(nameof(ShowReload));
            Raise(nameof(QrBlurAmount));
        Raise(nameof(QrOpacity));
            CopyEndpointCommand.RaiseCanExecuteChanged();
        }
    }

    /// <summary>Fills the field without counting it as an edit.</summary>
    private void FillEndpoint(string? endpoint)
    {
        _qrEndpoint = endpoint;
        _appliedEndpointText = endpoint ?? "";
        if (Set(ref _endpointText, _appliedEndpointText, nameof(EndpointText)))
            CopyEndpointCommand.RaiseCanExecuteChanged();
        UpdateQr();
    }

    public bool ShowReload => _endpointDirty || _qrKeyStale;

    /// <summary>An edit, or a new key, is waiting to be applied.</summary>
    public bool HasPendingEdit => _endpointDirty || _qrKeyStale;

    /// <summary>Applies a waiting edit, as leaving the page or closing the window does. Never throws; logs.</summary>
    public async Task ApplyPendingAsync()
    {
        if (!HasPendingEdit)
            return;
        try
        {
            await ApplyEndpointAsync();
        }
        catch (Exception ex)
        {
            Log.Write($"[{_tag}] couldn't apply the endpoint: {ex:message}");
        }
    }

    /// <summary>
    /// The key changed (the New key button, in either window). Not mid-edit,
    /// the code is redrawn with it at once; mid-edit, the code waits for the
    /// reload button, since the endpoint may not be finished.
    /// </summary>
    private void KeyChanged()
    {
        var key = _host.Settings.Key;
        if (key == _qrKey)
            return;
        if (_qrKey is null)
        {
            // The first look at the key, when the window opens: not a change.
            _qrKey = key;
            UpdateQr();
            return;
        }
        // Mid-edit, or after an edit that was undone while a new key waited:
        // the button stays the only way to redraw (the owner, Nov 12, 2026).
        if (_endpointDirty || _qrKeyStale)
        {
            if (!_qrKeyStale)
                Log.Write($"[{_tag}] new key during an endpoint edit: the QR code waits for the reload button");
            _qrKeyStale = true;
            Raise(nameof(ShowReload));
            Raise(nameof(QrBlurAmount));
        Raise(nameof(QrOpacity));
            return;
        }
        _qrKey = key;
        UpdateQr();
        Log.Write($"[{_tag}] QR code redrawn with the new key");
    }

    public string? EndpointProblem { get => _endpointProblem; private set => Set(ref _endpointProblem, value); }
    private string? _endpointProblem;

    public string? KeyProblem { get => _keyProblem; private set => Set(ref _keyProblem, value); }
    private string? _keyProblem;

    /// <summary>
    /// What the typed text means as a public base, or null when it can't be one.
    /// "https://" is assumed when no scheme is typed, and a pasted endpoint
    /// loses its "/now-playing", since that is added back for the source.
    /// </summary>
    internal static string? NormaliseAddress(string typed)
    {
        var text = typed.Trim().TrimEnd('/');
        if (text.Length == 0)
            return "";
        if (!text.Contains("://", StringComparison.Ordinal))
            text = "https://" + text;
        if (text.EndsWith("/now-playing", StringComparison.OrdinalIgnoreCase))
            text = text[..^"/now-playing".Length].TrimEnd('/');
        return Uri.TryCreate(text, UriKind.Absolute, out var uri)
               && uri.Scheme == Uri.UriSchemeHttps && uri.Host.Contains('.')
               && uri.Query.Length == 0 && uri.Fragment.Length == 0
            ? text
            : null;
    }

    /// <summary>
    /// Applies the field to the QR code. The code is redrawn with it, and a
    /// blank field leaves the endpoint out of the code, so the source keeps its
    /// own. Nothing is saved. Issun's own address is always Tailscale's. The
    /// Public address override that this used to save went on Nov 13, 2026 (the
    /// owner: "clear that publicbase mechanic"), after the old Cloudflare
    /// address it held from relay.py's .env kept showing in setup.
    /// </summary>
    private Task<bool> ApplyEndpointAsync()
    {
        var typed = _endpointText;
        var address = NormaliseAddress(typed);
        if (address is null)
        {
            // Names an example, as Windows Settings does for a bad address
            // ("Please enter a valid URL, like https://www.contoso.com."),
            // because an address that starts with https:// can be wrong too.
            EndpointProblem = "Enter a valid endpoint, like https://example.com/now-playing.";
            Log.Write($"[{_tag}] not applying an endpoint of {typed.Trim().Length} characters: not an https address");
            return Task.FromResult(false);
        }
        var tailscale = _host.Snapshot.Tailscale?.PublicBase?.TrimEnd('/');
        var applied = address.Length == 0 ? "none, so the code carries only the key"
            : address == tailscale ? "Tailscale's address"
            : $"an address of {address.Length} characters, for the QR code only";
        Log.Write($"[{_tag}] endpoint applied: {applied:public}");
        _endpointDirty = false;
        _qrKeyStale = false;
        _qrKey = _host.Settings.Key;
        Raise(nameof(ShowReload));
        Raise(nameof(QrBlurAmount));
        Raise(nameof(QrOpacity));
        FillEndpoint(address.Length > 0 ? address + "/now-playing" : null);
        Log.Write($"[{_tag}] QR code redrawn {(address.Length > 0 ? "with" : "without"):public} an endpoint");
        return Task.FromResult(true);
    }

    // ───────────────────────────── Key ─────────────────────────────

    public bool KeyShown
    {
        get => _keyShown;
        private set
        {
            if (Set(ref _keyShown, value))
            {
                Raise(nameof(KeyDisplay));
                Raise(nameof(KeyName));
                Raise(nameof(ToggleKeyLabel));
                Raise(nameof(ToggleKeyName));
                Log.Write($"[{_tag}] key {(value ? "shown" : "hidden"):public}");
            }
        }
    }
    private bool _keyShown;

    /// <summary>The key itself, for Copy and the QR code.</summary>
    public string KeyText => _host.Settings.Key;

    /// <summary>
    /// The key as the card shows it: itself after Show, and until then one
    /// ● (U+25CF) per character, the character a Windows PasswordBox hides
    /// its text with (the owner, Nov 13, 2026: "change the key blur to dots";
    /// it was blurred). The QR code keeps its blur.
    /// </summary>
    public string KeyDisplay => _keyShown ? KeyText : new string('●', KeyText.Length);
    public string ToggleKeyLabel => _keyShown ? "Hide" : "Show";

    /// <summary>
    /// What a screen reader gets for the key's line and for its Show or Hide
    /// button. While the key is hidden, the line's own text is a circle for
    /// each character. The button's one word doesn't say what it acts on when
    /// it's read alone, as in a list of buttons.
    /// </summary>
    public string KeyName => _keyShown ? KeyText : "Hidden";
    public string ToggleKeyName => _keyShown ? "Hide key" : "Show key";

    /// <summary>
    /// MetaMask's blurs, the owner's choice of Nov 13, 2026 ("go metamask
    /// method"), measured in its code (design library,
    /// cross-platform/secret-blur-values): a secret hidden until it's revealed
    /// gets <c>filter: blur(8px)</c> (its recovery phrase and private keys), and
    /// a QR code that has expired gets <c>blur(4px)</c> at 30% opacity. A CSS
    /// blur's length is the Gaussian's standard deviation, as WinUI's
    /// BlurAmount is, so these go in as they are, in DIPs. No system value
    /// exists for this. Windows itself doesn't blur secrets. A blur hides the
    /// code from a glance or a screenshot; it isn't encryption.
    /// </summary>
    private const double HiddenBlur = 8, StaleBlur = 4, StaleOpacity = 0.3;

    // ───────────────────────────── QR code ─────────────────────────────

    /// <summary>
    /// The QR code encodes the key, so like the key it is blurred until Show.
    /// A screenshot of the window shouldn't give the key away.
    /// </summary>
    public bool QrShown
    {
        get => _qrShown;
        private set
        {
            if (!Set(ref _qrShown, value))
                return;
            Raise(nameof(ToggleQrLabel));
            Raise(nameof(ToggleQrName));
            Raise(nameof(QrBlurAmount));
        Raise(nameof(QrOpacity));
            Log.Write($"[{_tag}] QR code {(value ? "shown" : "hidden"):public}");
        }
    }
    private bool _qrShown;

    /// <summary>--screenshot --expanded: draw the QR code too. Only ever on the demo host's made-up key.</summary>
    public void ShowQrForScreenshot() => QrShown = true;

    public string ToggleQrLabel => _qrShown ? "Hide" : "Show";

    /// <summary>The button's name for a screen reader, which says what it shows or hides.</summary>
    public string ToggleQrName => _qrShown ? "Hide QR code" : "Show QR code";

    /// <summary>
    /// How blurred the code is drawn, as a Gaussian standard deviation in DIPs:
    /// MetaMask's 8 while hidden, its 4 for an expired code while the code
    /// needs regenerating (the owner, Nov 12, 2026: a code that's out of date
    /// shouldn't be scanned, and Regenerate is where Show was), else
    /// sharp. PairingCards animates between them.
    /// </summary>
    public double QrBlurAmount => !_qrShown ? HiddenBlur : ShowReload ? StaleBlur : 0;

    /// <summary>MetaMask's 30% for an expired code, while the code needs regenerating and isn't hidden.</summary>
    public double QrOpacity => _qrShown && ShowReload ? StaleOpacity : 1;

    public bool HasQr => _qrPixels is not null;

    /// <summary>The code's pixels, always sharp. The blur is drawn over them by the compositor (PairingCards), so the picture is never a copy blurred in advance.</summary>
    public Pixels? QrPixels => _qrPixels;
    private Pixels? _qrPixels;

    /// <summary>
    /// The sharp code as an image, for the Image that occupies the code's place
    /// at no opacity, so UI Automation sees a real image there (PairingCards).
    /// Never visible. What's seen is the compositor's blurred copy.
    /// </summary>
    public ImageSource? QrSource { get => _qrSource; private set => Set(ref _qrSource, value); }
    private ImageSource? _qrSource;

    private void SetQrPixels(Pixels? pixels)
    {
        _qrPixels = pixels;
        QrSource = pixels is null ? null : Images.FromPixels(pixels);
        Raise(nameof(HasQr));
        Raise(nameof(QrPixels));
    }

    private string? _qrFor;

    private void UpdateQr()
    {
        // Either half may be missing; the source fills in only what the code
        // encodes (the owner, Nov 12, 2026).
        _qrKey ??= _host.Settings.Key;
        var key = _qrKey is { Length: > 0 } k ? k : null;
        if (_qrEndpoint is null && key is null)
        {
            SetQrPixels(null);
            _qrFor = null;
            return;
        }
        var payload = PairingCode.Payload(_qrEndpoint, key);
        // White on black in dark mode (the owner, Nov 12, 2026), so the drawn
        // code follows a theme switch too. Refresh runs on every change.
        var dark = AppTheme.IsDark;
        var drawn = (dark ? "dark:" : "light:") + payload;
        if (drawn == _qrFor)
            return;
        try
        {
            SetQrPixels(PairingCode.Render(payload, dark));
            if (_qrFor is not null && _qrFor[.._qrFor.IndexOf(':')] != drawn[..drawn.IndexOf(':')])
                Log.Write($"[{_tag}] QR code redrawn for the {(dark ? "dark" : "light"):public} theme");
            _qrFor = drawn;
        }
        catch (Exception ex)
        {
            Log.Write($"[{_tag}] couldn't draw the QR code: {ex:message}");
            SetQrPixels(null);
        }
    }
}
