using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Issun.Core.State;

/// <summary>
/// What <see cref="PhoneDiagnostics.RecordDiag"/> saw, for the rest of the
/// check-in: the app uptime of the snapshot it replaced (what _gap_verdict
/// calls _prev_app_uptime), and the snapshot this push included. Current is
/// null when the push had no diag object at all. PreviousDeviceUptime is
/// the replaced snapshot's device_uptime_s, which tells a phone restart from
/// a death (not relay.py's).
/// </summary>
internal readonly record struct DiagRecord(PyValue PreviousUptime, PyDict? Current, PyValue PreviousDeviceUptime)
{
    public static readonly DiagRecord None = new(PyValue.None, null, PyValue.None);

    /// <summary>This push's app_uptime_s, when it is an integer.</summary>
    public BigInteger? CurrentUptime =>
        Current?.Get("app_uptime_s") is { IsInt: true } up ? up.IntValue : null;
}

/// <summary>
/// The phone's own account of itself: which Ammy build is talking, and the
/// <c>diag</c> snapshot every push includes.
///
/// The app cannot report its own death. By the time anyone notices it is gone
/// there is nothing left running to ask. So the most recent snapshot is kept
/// and printed on the "phone stopped checking in" line. Two readings decide
/// most cases:
///
///   engine_running false while running is true means the keepalive was already
///   dead before the app was, and iOS suspended it for having no audio to
///   justify its background time.
///
///   mem_mb increasing toward a death means iOS reclaimed the app under memory
///   pressure instead, which is a different bug and is not fixed by anything in
///   KeepAlive.swift.
///
/// Values are stored with Python's types (<see cref="PyValue"/>) because every
/// line this class writes is compared, character for character, with months of
/// relay.log that Python wrote.
/// </summary>
public sealed partial class PhoneDiagnostics : IPhoneDiagnostics
{
    // Logged the moment they change, rather than only at a death.
    private static readonly string[] Flags =
    [
        "engine_running", "running", "low_power", "app_state", "route", "thermal",
        // Ammy build 167 on: the reason the last interruption gave, raw
        // (AVAudioSessionInterruptionReasonKey).
        "int_reason",
    ];

    // Counters only ever increase, so any increase is an event that just happened.
    private static readonly string[] Counters =
    [
        "resume_failures", "self_heals", "config_changes", "media_resets",
        // A memory warning arriving before a death is direct evidence of
        // pressure, rather than the inference you are left with from footprint
        // alone.
        "mem_warnings",
        // Both halves of the interruption pair. began exceeding ended is the
        // case KeepAlive.swift warns about. iOS does not guarantee .ended, and
        // before relay 1.5.1 only began was logged, so the mismatch that
        // motivated counting them separately was the one thing the log could
        // not show.
        "int_began", "int_ended",
        // Ammy build 167 on: .began notices iOS delivered late, when it woke
        // the app. Each one is a suspension the app lived through.
        "int_on_resume",
    ];

    // Ammy sends at most 25 journal lines; these only bound a source that
    // sends something else.
    private const int MaxJournalLines = 100;
    private const int MaxJournalLineLength = 500;

    private readonly object _gate = new();

    /// <summary><see cref="PhoneVersion"/> until a source reports a build.</summary>
    internal const string UnknownVersion = "unknown";

    // The build matters more than Issun's own version. Whether the phone
    // survives backgrounding is decided by code in the iOS build, so it is the
    // axis every uptime-log line is attributed to.
    private string _version = UnknownVersion;

    private PyDict _diag = PyDict.Empty;
    private JsonObject? _diagJson;
    private double _diagAt;

    // The previous-run account last logged, so one that arrives twice is
    // logged once. Ammy sends it until a push succeeds, and a push can arrive here
    // while the phone, timing out, counts it as failed and sends it again.
    private string? _previousRunKey;

    public string PhoneVersion
    {
        get { lock (_gate) return _version; }
    }

    public string PhoneVersionAndCommit
    {
        get
        {
            lock (_gate)
                return _version == UnknownVersion ? _version : IssunInfo.WithCommit(_version, _commit);
        }
    }

    // The commit beside the version (app_commit), which Ammy sends since Dec
    // 17, 2026, when its version became the commit's date, so two builds of
    // one day share the version. Null for a push without one, as from older
    // Ammy builds, whose app_version holds their build number.
    private string? _commit;

    // What the source calls itself (app_name). Null until a source sends one;
    // older Ammy builds don't.
    private string? _name;

    public string? SourceName
    {
        get { lock (_gate) return _name; }
    }

    /// <summary>
    /// The source's name from <c>app_name</c>: a non-empty JSON string, clipped
    /// to 32 code points like the version. Anything else is ignored, so a
    /// source that sends no name keeps showing only its version.
    /// </summary>
    internal void RecordName(JsonNode? value)
    {
        if (Text(value, 32) is not { } text)
            return;
        lock (_gate)
            _name = text;
    }

    // The device the source runs on (device_name), which Ammy sends since Dec
    // 30, 2026. Null until a source sends one.
    private string? _device;

    public string? SourceDevice
    {
        get { lock (_gate) return _device; }
    }

    /// <summary>
    /// The device's name from <c>device_name</c>: a non-empty JSON string,
    /// clipped to 64 code points. A push without one keeps the last. It's
    /// never logged, because people put their own names in it.
    /// </summary>
    internal void RecordDevice(JsonNode? value)
    {
        if (Text(value, 64) is not { } text)
            return;
        lock (_gate)
            _device = text;
    }

    /// <summary>
    /// The source's commit from <c>app_commit</c>: a non-empty JSON string,
    /// clipped to 16 code points, which <see cref="PhoneVersionAndCommit"/>
    /// puts beside the version for the logs. CheckinProcessor calls it only
    /// for a push that has a version, so the two always come from one push,
    /// and a push with a version and no commit, as from Ammy builds before
    /// Dec 17, 2026, clears it. A change is logged.
    /// </summary>
    internal void RecordCommit(JsonNode? value)
    {
        var text = Text(value, 16);
        lock (_gate)
        {
            if (text == _commit)
                return;
            _commit = text;
        }
        if (text is not null)
            Log.Write($"[init] phone reports commit {VersionForLog(text)}");
    }

    /// <summary>A non-empty JSON string, trimmed and clipped to <paramref name="max"/> code points; null for anything else.</summary>
    private static string? Text(JsonNode? value, int max) =>
        NowPlayingPush.JsonString(value)?.Trim() is { Length: > 0 } text ? PyText.Clip(text, max) : null;

    /// <summary>
    /// A version or a commit from the phone, for the log. It's shared only in
    /// the forms Ammy's have had, because a source can send any text:
    /// "2026.12.17.1-dev", "1.0 (184)", "a1b2c3d", or a version with its commit.
    /// </summary>
    internal static LogText VersionForLog(string text) =>
        new(text, text == UnknownVersion || VersionForm().IsMatch(text) ? text : null);

    [GeneratedRegex(@"^(20\d\d(\.\d{1,3}){2,3}(-dev)?|\d{1,2}\.\d{1,2})( \(([0-9a-f]{1,16}|local)\))?\z|^[0-9a-f]{7,16}\z")]
    private static partial Regex VersionForm();

    /// <summary>
    /// A copy of the latest snapshot, so a caller can't mutate the stored one
    /// or read it while another thread replaces it. An empty object reads as
    /// none, as relay.py's <c>if not _phone_diag</c> did.
    /// </summary>
    public JsonObject? Latest
    {
        get
        {
            lock (_gate)
                return _diag.Count > 0 ? _diagJson?.DeepClone().AsObject() : null;
        }
    }

    public double LatestAt
    {
        get { lock (_gate) return _diagAt; }
    }

    public LogText Summary()
    {
        lock (_gate)
            return Summarize(_diag);
    }

    /// <summary>
    /// relay.py's <c>record_phone_version()</c>. Anything falsy is ignored;
    /// anything else is rendered with Python's str() and clipped to 32 code
    /// points, and a change is logged. Returns whether the push had a version,
    /// which CheckinProcessor reads before it records the commit.
    /// </summary>
    internal bool RecordVersion(JsonNode? value)
    {
        PyValue parsed;
        try
        {
            parsed = PyValue.FromJson(value);
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or FormatException)
        {
            Log.Write($"[init] unreadable app_version ignored ({ex:message})");
            return false;
        }
        if (!parsed.Truthy)
            return false;

        var text = PyText.Clip(parsed.ToString(), 32);
        lock (_gate)
        {
            if (text == _version)
                return true;
            _version = text;
        }
        Log.Write($"[init] phone reports Ammy {VersionForLog(text)}");
        return true;
    }

    /// <summary>
    /// relay.py's <c>record_phone_diag()</c>: store the phone's latest
    /// self-report, and log whatever changed.
    ///
    /// Logging changes as they happen, rather than only dumping state at a
    /// death, is what turns the log into a sequence: a route change stopping
    /// the engine, a resume failing, a self-heal putting it back. A death
    /// preceded by "config_changes +1" and no recovery says something a
    /// timestamp cannot.
    /// </summary>
    internal DiagRecord RecordDiag(JsonNode? value, double now)
    {
        if (value is not JsonObject json)
            return DiagRecord.None;

        PyDict current;
        JsonObject copy;
        try
        {
            current = PyDict.FromJson(json);
            copy = json.DeepClone().AsObject();
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or FormatException)
        {
            // Nothing Ammy sends does this; a push that does must not fail the
            // check-in over its self-report.
            Log.Write($"[keepalive] unreadable diag ignored ({ex:message})");
            return DiagRecord.None;
        }

        PyDict previous;
        JsonObject? previousJson;
        lock (_gate)
        {
            previous = _diag;
            previousJson = _diagJson;
            _diag = current;
            _diagJson = copy;
            _diagAt = now;
        }

        // Captured here, at the moment the snapshot is replaced, because note_checkin
        // runs after this and compares the two uptimes to decide whether a
        // silence was a death or a network outage.
        var record = new DiagRecord(
            previous.Count > 0 ? previous.Get("app_uptime_s") : PyValue.None,
            current,
            previous.Count > 0 ? previous.Get("device_uptime_s") : PyValue.None);

        foreach (var line in Changes(previous, current))
            Log.Write(line);
        foreach (var line in PreviousRun(current))
            Log.Write(line);
        // signing_expires is when iOS stops opening the phone's copy of the app:
        // the expiry of the provisioning profile the copy was signed with, in
        // UTC, which Ammy sends since Dec 22, 2026. A date the last snapshot
        // didn't have is logged in local time, so the log says when a copy was
        // signed again.
        if (Text(json["signing_expires"], 32) is { } expires && expires != Text(previousJson?["signing_expires"], 32))
            Log.Write($"[init] phone reports its signing expires {LocalStamp(expires)}");
        return record;
    }

    /// <summary>
    /// Ammy's account of how its previous process ended, from build 167 on:
    /// <c>prev_alive</c>, the last stamp its keepalive's 10 s tick wrote, and
    /// <c>prev_tail</c>, the last 25 lines of its keepalive journal. A new
    /// process sends them on every push until one succeeds, so they arrive once
    /// per launch, with the first push that gets through. Nothing else can say
    /// what happened after the previous process's last push, since a suspended
    /// or killed app reports nothing, and the next snapshot replaces this one,
    /// so the log is the only place they are kept.
    /// </summary>
    internal List<LogText> PreviousRun(PyDict d)
    {
        var alive = d.Get("prev_alive");
        var tail = d.Get("prev_tail");
        if (alive.Kind == PyKind.None && tail.Kind == PyKind.None)
            return [];

        var key = alive.Repr() + "\n" + tail.Repr();
        lock (_gate)
        {
            if (key == _previousRunKey)
                return [];
            _previousRunKey = key;
        }

        var lines = tail.ListValue?.Select(v => v.ToString()).ToList()
                    ?? (tail.Kind == PyKind.None ? [] : [tail.ToString()]);
        LogText ran = alive.Kind switch
        {
            PyKind.None => $"previous run left no last-ran stamp",
            _ => $"previous run last ran {LocalStamp(PyText.Clip(alive.ToString(), MaxJournalLineLength))}",
        };
        var output = new List<LogText>
        {
            lines.Count switch
            {
                0 => $"[keepalive] {ran}; its journal was empty",
                _ => $"[keepalive] {ran}; its journal's last {lines.Count} lines follow",
            },
        };
        foreach (var line in lines.Take(MaxJournalLines))
            output.Add($"[keepalive] journal: {LocalStamp(PyText.Clip(line, MaxJournalLineLength))}");
        if (lines.Count > MaxJournalLines)
            output.Add($"[keepalive] journal: {lines.Count - MaxJournalLines} more lines not logged");
        return output;
    }

    /// <summary>
    /// A leading UTC stamp, as Ammy writes them in its journal
    /// ("2026-11-04T18:50:06Z failed ..."), split from the rest of
    /// <paramref name="text"/> and turned into local time, which is what
    /// Issun's logs use. Null when the text doesn't start with one.
    /// </summary>
    internal static (DateTime Local, string After)? SplitStamp(string text)
    {
        var space = text.IndexOf(' ');
        var head = space < 0 ? text : text[..space];
        if (!DateTime.TryParseExact(head, "yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var utc))
            return null;
        return (utc.ToLocalTime(), space < 0 ? "" : text[(space + 1)..]);
    }

    /// <summary><paramref name="text"/> on one line, with a leading UTC stamp rewritten in local time, as Issun's own lines are stamped.</summary>
    private static LogText LocalStamp(string text) => SplitStamp(text) switch
    {
        { } s => $"{s.Local:yyyy-MM-dd'T'HH:mm:ss}{(s.After.Length == 0 ? "" : " "):public}{OneLine(s.After)}",
        null => $"{OneLine(text)}",
    };

    // A line break inside a value would start a log line with no tag.
    internal static string OneLine(string text) => text.ReplaceLineEndings(" ");

    /// <summary>A value from the phone as <paramref name="text"/> spells it. A number, true, false or None is shared, and text isn't.</summary>
    private static LogText Shown(PyValue value, string text) =>
        new(text, value.Kind is PyKind.None or PyKind.Bool or PyKind.Int or PyKind.Float ? text : null);

    internal static IEnumerable<LogText> Changes(PyDict previous, PyDict value)
    {
        if (previous.Count == 0)
        {
            yield return $"[keepalive] first report: {Summarize(value)}";
            yield break;
        }

        // A relaunch resets every counter at once, so the comparison below sees
        // only decreases and prints nothing. The app restarting would be the
        // one event the log stays silent about. Report it and stop, because every other
        // field here is being compared across two different processes and means
        // nothing.
        var wasUp = previous.Get("app_uptime_s");
        var nowUp = value.Get("app_uptime_s");
        if (wasUp.IsInt && nowUp.IsInt && nowUp.IntValue < wasUp.IntValue)
        {
            yield return $"[keepalive] app restarted: uptime {wasUp.IntValue}s -> {nowUp.IntValue}s, counters reset";
            yield break;
        }

        static LogText Repr(PyValue v) => Shown(v, v.Repr());

        var changes = new List<LogText>();
        foreach (var key in Flags)
        {
            if (value.ContainsKey(key) && !PyValue.Equal(previous.Get(key), value.Get(key)))
                changes.Add($"{key:public} {Repr(previous.Get(key))} -> {Repr(value.Get(key))}");
        }
        foreach (var key in Counters)
        {
            // Python's isinstance(x, int) accepts True and False; this doesn't.
            // A bool is not a count, and no build of Ammy sends one here.
            var was = previous.Get(key, PyValue.Zero);
            var now = value.Get(key, PyValue.Zero);
            if (was.IsInt && now.IsInt && now.IntValue > was.IntValue)
                changes.Add($"{key:public} +{now.IntValue - was.IntValue} (now {now.IntValue})");
        }

        if (changes.Count > 0)
            yield return $"[keepalive] {LogText.Join("; ", changes)}";

        var error = value.Get("last_error");
        if (error.Truthy && !PyValue.Equal(error, previous.Get("last_error")))
            yield return $"[keepalive] resume failed: {error}";
    }

    /// <summary>relay.py's <c>_diag_summary()</c>: the phone's last self-report on one line, for the silence entry.</summary>
    internal static LogText Summarize(PyDict d)
    {
        if (d.Count == 0)
            return $"no diagnostics (app build predates them)";

        string Flag(string key) => d.Get(key).Truthy ? "yes" : "no";
        LogText Value(string key) => d.TryGet(key, out var v) ? Shown(v, v.ToString()) : $"?";

        var parts = new List<LogText>
        {
            $"engine={Flag("engine_running"):public}",
            $"want={Flag("running"):public}",
            $"route={Value("route")}",
            $"resumes={Value("resumes")}",
            $"fails={Value("resume_failures")}",
        };

        // Fields a build may leave out, printed only when it sent them (and not
        // as null), so a line from a build without them reads as it always has.
        void Optional(string key, string name, string unit = "")
        {
            if (d.Get(key).Kind != PyKind.None)
                parts.Add($"{name:public}={Value(key)}{unit:public}");
        }

        // Ammy build 167 on, beside the failure count: the run of failed tries
        // (now and longest), the step and code of the last failure and its age,
        // and how long the engine has been down. The step and code stay after a
        // recovery, which last_error doesn't.
        if (d.ContainsKey("fail_run") || d.ContainsKey("fail_run_max"))
            parts.Add($"failrun={Value("fail_run")}/{Value("fail_run_max")}");
        Optional("fail_stage", "failstage");
        Optional("fail_code", "failcode");
        Optional("secs_since_fail", "sincefail", "s");
        Optional("down_s", "down", "s");

        parts.AddRange(
        [
            $"heals={Value("self_heals")}",
            $"cfg={Value("config_changes")}",
            $"routechg={Value("route_changes")}",
            $"int={Value("int_began")}/{Value("int_ended")}",
        ]);

        // Build 167 on, beside the interruption counts: .began notices iOS
        // delivered late (each a suspension the app lived through), the last
        // one's reason, and how long ago an interruption last began and ended.
        Optional("int_on_resume", "intlate");
        Optional("int_reason", "intreason");
        Optional("secs_since_began", "sincebegan", "s");
        Optional("secs_since_ended", "sinceended", "s");

        parts.AddRange(
        [
            $"mem={Value("mem_mb")}MB",
            $"avail={Value("mem_avail_mb")}MB",
            $"availmin={Value("mem_avail_min_mb")}MB",
            $"memwarn={Value("mem_warnings")}",
            $"state={Value("app_state")}",
            $"lpm={Flag("low_power"):public}",
            $"thermal={Value("thermal")}",
            $"appup={Value("app_uptime_s")}s",
            $"devup={Value("device_uptime_s")}s",
            $"pushfail={Value("push_fails")}/{Value("push_fails_total")}",
        ]);

        // Present only while the phone is failing to send, so seeing it at all
        // is the signal. On a death line it is absent by definition, because the last
        // push to arrive is one that worked.
        if (d.Get("offline_s").Kind != PyKind.None)
            parts.Add($"offline={Value("offline_s")}s");
        if (d.Get("bg_secs_left").Kind != PyKind.None)
            parts.Add($"bgleft={Value("bg_secs_left")}s");
        var error = d.Get("last_error");
        if (error.Truthy)
            parts.Add($"last_error={Shown(error, error.Repr())}");
        return LogText.Join(" ", parts);
    }
}
