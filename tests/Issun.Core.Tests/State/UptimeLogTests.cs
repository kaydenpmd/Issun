using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using Issun.Core.State;

namespace Issun.Core.Tests.State;

/// <summary>An IPhoneDiagnostics that says whatever the test sets.</summary>
internal sealed class FakeDiagnostics : IPhoneDiagnostics
{
    public string PhoneVersion { get; set; } = "unknown";
    public string PhoneVersionAndCommit { get; set; } = "unknown";
    public string? SourceName { get; set; }
    public JsonObject? Latest { get; set; }
    public double LatestAt { get; set; }
    public string SummaryText { get; set; } = "no diagnostics (app build predates them)";
    public string Summary() => SummaryText;
}

/// <summary>A folder under %TEMP% that disappears with the test.</summary>
internal sealed class TempFolder : IDisposable
{
    public TempFolder() => Directory.CreateDirectory(Path);

    public string Path { get; } =
        System.IO.Path.Combine(System.IO.Path.GetTempPath(), "issun-state-tests", Guid.NewGuid().ToString("N"));

    public string File(string name) => System.IO.Path.Combine(Path, name);

    public void Dispose()
    {
        try { Directory.Delete(Path, recursive: true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}

public class UptimeLogTests : IDisposable
{
    // The instant gen.py pinned relay.py's clock to; offsets in RelayParityData are from here.
    private const double Base = 1_750_000_000.0;

    private readonly TempFolder _temp = new();

    public void Dispose() => _temp.Dispose();

    private static string Tags(string phoneVersion) => $"  [{IssunInfo.Wire} / app {phoneVersion}]";

    private static string Stamp(double at) =>
        UnixTime.ToLocal(at).ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture);

    private static string When(double at) => UnixTime.ToLocal(at).ToString("HH:mm:ss", CultureInfo.InvariantCulture);

    /// <summary>The text each [uptime] line had, with the stamp's tags removed.</summary>
    private static string[] UptimeTexts(IEnumerable<string> lines, string phoneVersion)
    {
        var tags = Tags(phoneVersion);
        return lines.Where(l => l.StartsWith("[uptime] ", StringComparison.Ordinal))
            .Select(l =>
            {
                Assert.EndsWith(tags, l);
                return l["[uptime] ".Length..^tags.Length];
            })
            .ToArray();
    }

    [Fact]
    public void Format_gap_matches_relay()
    {
        foreach (var (seconds, expected) in RelayParityData.FormatGaps)
            Assert.Equal(expected, UptimeLog.FormatGap(seconds));
    }

    private static PyValue Int(string json) => PyValue.FromJson(JsonNode.Parse(json));

    private static PyDict Dict(string json) => PyDict.FromJson(JsonNode.Parse(json)!.AsObject());

    /// <summary>A UTC ISO 8601 instant in this machine's local time, as the log prints it.</summary>
    private static string Local(string utc, string format) =>
        DateTimeOffset.Parse(utc, CultureInfo.InvariantCulture).ToLocalTime().ToString(format, CultureInfo.InvariantCulture);

    /// <summary>
    /// relay.py's verdicts that Issun deliberately doesn't repeat (CLAUDE.md,
    /// "Where Issun deliberately differs from relay.py"), keyed by the case's
    /// inputs, with what Issun says instead.
    /// </summary>
    private static readonly Dictionary<(double Gap, bool Down, string Prev, string Diag), string> IssunVerdicts = new()
    {
        // Each of these processes is older than one started during its gap
        // could be, so it is the same process, however little it gained.
        [(2270.0, false, "3358", "{\"app_uptime_s\": 3359}")] =
            ", app stayed up 3358s -> 3359s — the path failed, not the app",
        [(100.0, false, "1000", "{\"app_uptime_s\": 1089}")] =
            ", app stayed up 1000s -> 1089s — the path failed, not the app",
        [(157.0, false, "20852", "{\"app_uptime_s\": 20852}")] =
            ", app stayed up 20852s -> 20852s — the path failed, not the app",
        [(91.3, false, "500", "{\"app_uptime_s\": 582}")] =
            ", app stayed up 500s -> 582s — the path failed, not the app",
        // Not one push failed, so the app wasn't trying to send. It was suspended.
        [(157.0, false, "20695", "{\"app_uptime_s\": 20852, \"push_fails\": 0, \"offline_s\": 156}")] =
            ", app stayed up 20695s -> 20852s — suspended, no pushes failed",
    };

    [Fact]
    public void Gap_verdict_matches_relay_except_where_issun_deliberately_differs()
    {
        foreach (var (gap, down, prevJson, diagJson, expected) in RelayParityData.Verdicts)
        {
            var issun = IssunVerdicts.GetValueOrDefault((gap, down, prevJson, diagJson), expected);
            Assert.Equal(issun, UptimeLog.GapVerdict(gap, down, Int(prevJson), Dict(diagJson)));
        }

        // Every difference is still one of relay.py's cases, and still differs.
        foreach (var (key, issun) in IssunVerdicts)
        {
            var relay = Assert.Single(RelayParityData.Verdicts, v => (v.Gap, v.RelayWasDown, v.PrevJson, v.DiagJson) == key);
            Assert.NotEqual(relay.Expected, issun);
        }
    }

    [Theory]
    // The two "it died" lines Issun wrote itself, Oct 16 and Nov 8, 2026: each
    // push that ended the gap included a snapshot taken well before it arrived.
    [InlineData(93.0, 89081, 89165)]
    [InlineData(133.0, 6211, 6242)]
    public void A_process_older_than_its_gap_stayed_up(double gap, int prev, int up)
    {
        var diag = Dict($"{{\"app_uptime_s\": {up}, \"push_fails\": 0}}");
        Assert.Equal($", app stayed up {prev}s -> {up}s — suspended, no pushes failed",
            UptimeLog.GapVerdict(gap, false, Int($"{prev}"), diag));
    }

    [Fact]
    public void A_process_young_enough_to_have_started_in_the_gap_is_judged_by_what_it_gained()
    {
        // A 100 s gap: a process started in it can be at most 100 + 20 s old.
        Assert.Equal(", app restarted 50s -> 119s — it died",
            UptimeLog.GapVerdict(100, false, Int("50"), Dict("{\"app_uptime_s\": 119, \"push_fails\": 0}")));
        Assert.Equal(", app stayed up 50s -> 120s — suspended, no pushes failed",
            UptimeLog.GapVerdict(100, false, Int("50"), Dict("{\"app_uptime_s\": 120, \"push_fails\": 0}")));
        // Uptime that went backwards is a new process at any age.
        Assert.Equal(", app restarted 90000s -> 5000s — it died",
            UptimeLog.GapVerdict(100, false, Int("90000"), Dict("{\"app_uptime_s\": 5000, \"push_fails\": 0}")));
    }

    [Fact]
    public void Staying_up_without_a_failed_push_is_a_suspension()
    {
        var prev = Int("20695");
        Assert.Equal(", app stayed up 20695s -> 20852s — suspended, no pushes failed",
            UptimeLog.GapVerdict(157, false, prev, Dict("{\"app_uptime_s\": 20852, \"push_fails\": 0}")));
        Assert.Equal(", app stayed up 20695s -> 20852s — the path failed, not the app, 4 pushes failed over 00:02:36",
            UptimeLog.GapVerdict(157, false, prev, Dict("{\"app_uptime_s\": 20852, \"push_fails\": 4, \"offline_s\": 156}")));
        // A build that doesn't count failed pushes can't tell the two apart.
        Assert.Equal(", app stayed up 20695s -> 20852s — the path failed, not the app",
            UptimeLog.GapVerdict(157, false, prev, Dict("{\"app_uptime_s\": 20852}")));
        // The receiver being down explains the silence by itself.
        Assert.Equal(", app stayed up 20695s -> 20852s",
            UptimeLog.GapVerdict(157, true, prev, Dict("{\"app_uptime_s\": 20852, \"push_fails\": 0}")));
    }

    [Fact]
    public void A_death_says_when_the_dead_process_last_ran()
    {
        var at = Local("2026-11-04T18:50:06Z", "HH:mm:ss");
        var prev = Int("6554");

        Assert.Equal($", app restarted 6554s -> 12s — it died, last ran {at} engine=no",
            UptimeLog.GapVerdict(3000, false, prev,
                Dict("{\"app_uptime_s\": 12, \"push_fails\": 0, \"prev_alive\": \"2026-11-04T18:50:06Z engine=no\"}")));
        // The new process's own failed pushes come after.
        Assert.Equal($", app restarted 6554s -> 12s — it died, last ran {at} engine=yes, 2 pushes failed over 00:00:10",
            UptimeLog.GapVerdict(3000, false, prev,
                Dict("{\"app_uptime_s\": 12, \"push_fails\": 2, \"offline_s\": 10, \"prev_alive\": \"2026-11-04T18:50:06Z engine=yes\"}")));
        // A stamp that doesn't parse goes on as it came, on one line.
        Assert.Equal(", app restarted 6554s -> 12s — it died, last ran soon after noon",
            UptimeLog.GapVerdict(3000, false, prev, Dict("{\"app_uptime_s\": 12, \"prev_alive\": \"soon\\nafter noon\"}")));
        Assert.Equal(", app restarted 6554s -> 12s — it died",
            UptimeLog.GapVerdict(3000, false, prev, Dict("{\"app_uptime_s\": 12, \"prev_alive\": 5}")));
        // A process that stayed up had no predecessor, whatever it reports.
        Assert.Equal(", app stayed up 6554s -> 9554s — suspended, no pushes failed",
            UptimeLog.GapVerdict(3000, false, prev,
                Dict("{\"app_uptime_s\": 9554, \"push_fails\": 0, \"prev_alive\": \"2026-11-04T18:50:06Z engine=no\"}")));
    }

    [Fact]
    public void A_journal_that_ends_in_stop_was_a_stop_on_the_phone()
    {
        // Dec 20, 2026: Ammy stopped at 23:06:51, 20 minutes after the last
        // push Issun got from it, and Issun logged a death.
        var at = Local("2026-12-21T05:06:43Z", "HH:mm:ss");
        var prev = Int("75916");
        PyDict After(string journal) =>
            Dict("{\"app_uptime_s\": 1, \"push_fails\": 0, \"prev_alive\": \"2026-12-21T05:06:43Z engine=yes\", \"prev_tail\": " + journal + "}");

        Assert.Equal($", app restarted 75916s -> 1s — stopped on the phone, last ran {at} engine=yes",
            UptimeLog.GapVerdict(2458, false, prev, After("[\"2026-12-21T04:47:10Z interrupted\", \"2026-12-21T05:06:51Z stop\"]")));
        // Stopped, started again, and then it died.
        Assert.Equal($", app restarted 75916s -> 1s — it died, last ran {at} engine=yes",
            UptimeLog.GapVerdict(2458, false, prev, After("[\"2026-12-21T04:47:10Z stop\", \"2026-12-21T04:47:12Z start\"]")));
        Assert.Equal($", app restarted 75916s -> 1s — it died, last ran {at} engine=yes",
            UptimeLog.GapVerdict(2458, false, prev, After("[]")));
    }

    [Fact]
    public void A_gap_after_the_goodbye_was_a_stop_on_the_phone()
    {
        var prev = Int("1000");
        Assert.Equal(", app stayed up 1000s -> 4600s — stopped on the phone",
            UptimeLog.GapVerdict(3600, false, prev, Dict("{\"app_uptime_s\": 4600, \"push_fails\": 0}"), afterStop: true));
        // Ended while stopped: no death, and no last run to name.
        Assert.Equal(", app restarted 1000s -> 30s — stopped on the phone",
            UptimeLog.GapVerdict(3600, false, prev,
                Dict("{\"app_uptime_s\": 30, \"push_fails\": 0, \"prev_alive\": \"2026-11-04T18:50:06Z engine=yes\"}"), afterStop: true));
    }

    [Fact]
    public void A_restart_that_brings_a_new_build_was_an_update()
    {
        // Nov 14, 2026 04:02:23: Ammy 184 installed over 181, logged as a death.
        var at = Local("2026-11-14T12:00:46Z", "HH:mm:ss");
        var prev = Int("5937");
        var update = ("1.0 (181)", "1.0 (184)");

        Assert.Equal($", app restarted 5937s -> 0s — updated, 1.0 (181) -> 1.0 (184), last ran {at} engine=yes",
            UptimeLog.GapVerdict(99, false, prev,
                Dict("{\"app_uptime_s\": 0, \"push_fails\": 0, \"prev_alive\": \"2026-11-14T12:00:46Z engine=yes\"}"),
                update: update));
        // The new process's own failed pushes come after, as on a death.
        Assert.Equal(", app restarted 5937s -> 0s — updated, 1.0 (181) -> 1.0 (184), 2 pushes failed over 00:00:10",
            UptimeLog.GapVerdict(99, false, prev, Dict("{\"app_uptime_s\": 0, \"push_fails\": 2, \"offline_s\": 10}"),
                update: update));
        // The same build restarting is still a death.
        Assert.Equal(", app restarted 5937s -> 0s — it died",
            UptimeLog.GapVerdict(99, false, prev, Dict("{\"app_uptime_s\": 0, \"push_fails\": 0}")));
        // A process that stayed up wasn't replaced, whatever the builds say.
        Assert.Equal(", app stayed up 5937s -> 6036s — suspended, no pushes failed",
            UptimeLog.GapVerdict(99, false, prev, Dict("{\"app_uptime_s\": 6036, \"push_fails\": 0}"), update: update));
        // A gap that began with the goodbye is still explained by it.
        Assert.Equal(", app restarted 5937s -> 0s — stopped on the phone",
            UptimeLog.GapVerdict(99, false, prev, Dict("{\"app_uptime_s\": 0, \"push_fails\": 0}"),
                afterStop: true, update: update));
    }

    [Fact]
    public void Only_a_change_between_two_named_builds_is_an_update()
    {
        var clock = new ManualClock(Base);
        var diag = new FakeDiagnostics { PhoneVersionAndCommit = "1.0 (184)" };
        var log = new UptimeLog(_temp.File("update.log"), diag, clock, Base - 100_000);
        var restarted = Dict("{\"app_uptime_s\": 0, \"push_fails\": 0}");

        using var capture = Log.Capture();
        log.NoteCheckin(Base, Base + 99, Int("5937"), restarted, previousBuild: "1.0 (181)");
        // Nothing had named a build before this push.
        log.NoteCheckin(Base, Base + 99, Int("5937"), restarted, previousBuild: PhoneDiagnostics.UnknownVersion);
        log.NoteCheckin(Base, Base + 99, Int("5937"), restarted, previousBuild: "1.0 (184)");
        log.NoteCheckin(Base, Base + 99, Int("5937"), restarted);

        Assert.Equal(new[]
        {
            "gap 00:01:39  phone silent, relay up throughout, app restarted 5937s -> 0s — updated, 1.0 (181) -> 1.0 (184)",
            "gap 00:01:39  phone silent, relay up throughout, app restarted 5937s -> 0s — it died",
            "gap 00:01:39  phone silent, relay up throughout, app restarted 5937s -> 0s — it died",
            "gap 00:01:39  phone silent, relay up throughout, app restarted 5937s -> 0s — it died",
        }, UptimeTexts(capture.Lines, "1.0 (184)"));
    }

    [Fact]
    public void A_restart_on_a_new_boot_says_the_phone_restarted()
    {
        // Nov 15, 2026: last seen 22:36:14, back at 00:32:12 (01:55:57), logged
        // as a death. The phone had been up 232063 s before the gap.
        var at = Local("2026-11-16T04:36:11Z", "HH:mm:ss");
        var prev = Int("153233");
        var prevDev = Int("232063");
        string Restarted(string device, string more = "") =>
            "{\"app_uptime_s\": 0, \"push_fails\": 0" + (device.Length > 0 ? ", \"device_uptime_s\": " + device : "") + more + "}";

        Assert.Equal($", app restarted 153233s -> 0s — the phone restarted, devup 232063s -> 3452s, last ran {at} engine=yes",
            UptimeLog.GapVerdict(6957, false, prev,
                Dict(Restarted("3452", ", \"prev_alive\": \"2026-11-16T04:36:11Z engine=yes\"")), previousDeviceUptime: prevDev));
        // The new process's own failed pushes come after, as on a death.
        Assert.Equal(", app restarted 153233s -> 0s — the phone restarted, devup 232063s -> 3452s, 2 pushes failed over 00:00:10",
            UptimeLog.GapVerdict(6957, false, prev,
                Dict("{\"app_uptime_s\": 0, \"device_uptime_s\": 3452, \"push_fails\": 2, \"offline_s\": 10}"),
                previousDeviceUptime: prevDev));

        // The same boot: the device uptime went on, so the app died.
        Assert.Equal(", app restarted 153233s -> 0s — it died",
            UptimeLog.GapVerdict(6957, false, prev, Dict(Restarted("235000")), previousDeviceUptime: prevDev));
        // A new boot is no older than the gap plus a push's time in flight.
        Assert.Equal(", app restarted 153233s -> 0s — the phone restarted, devup 232063s -> 6976s",
            UptimeLog.GapVerdict(6957, false, prev, Dict(Restarted("6976")), previousDeviceUptime: prevDev));
        Assert.Equal(", app restarted 153233s -> 0s — it died",
            UptimeLog.GapVerdict(6957, false, prev, Dict(Restarted("6977")), previousDeviceUptime: prevDev));
        // Either side without a whole number of seconds says nothing.
        Assert.Equal(", app restarted 153233s -> 0s — it died",
            UptimeLog.GapVerdict(6957, false, prev, Dict(Restarted("3452"))));
        Assert.Equal(", app restarted 153233s -> 0s — it died",
            UptimeLog.GapVerdict(6957, false, prev, Dict(Restarted("3452")), previousDeviceUptime: PyValue.None));
        Assert.Equal(", app restarted 153233s -> 0s — it died",
            UptimeLog.GapVerdict(6957, false, prev, Dict(Restarted("")), previousDeviceUptime: prevDev));
        Assert.Equal(", app restarted 153233s -> 0s — it died",
            UptimeLog.GapVerdict(6957, false, prev, Dict(Restarted("3452.0")), previousDeviceUptime: prevDev));

        // A process that stayed up wasn't ended by a restart, whatever the device says.
        Assert.Equal(", app stayed up 153233s -> 160000s — suspended, no pushes failed",
            UptimeLog.GapVerdict(6957, false, prev,
                Dict("{\"app_uptime_s\": 160000, \"device_uptime_s\": 3452, \"push_fails\": 0}"), previousDeviceUptime: prevDev));
        // An update and a goodbye are still the explanation when they apply.
        Assert.Equal(", app restarted 153233s -> 0s — updated, 1.0 (181) -> 1.0 (184)",
            UptimeLog.GapVerdict(6957, false, prev, Dict(Restarted("3452")),
                update: ("1.0 (181)", "1.0 (184)"), previousDeviceUptime: prevDev));
        Assert.Equal(", app restarted 153233s -> 0s — stopped on the phone",
            UptimeLog.GapVerdict(6957, false, prev, Dict(Restarted("3452")), afterStop: true, previousDeviceUptime: prevDev));
    }

    [Fact]
    public void A_silence_after_the_goodbye_says_so_and_the_next_push_ends_it()
    {
        var clock = new ManualClock(Base);
        var diag = new FakeDiagnostics { PhoneVersionAndCommit = "1.0 (80)", SummaryText = "engine=yes want=yes" };
        var log = new UptimeLog(_temp.File("stop.log"), diag, clock, Base - 100_000);

        using var capture = Log.Capture();
        log.NoteCheckin(0, Base, PyValue.None, null, goodbye: true);
        clock.Advance(120);
        log.NoteSilence(Base);
        // Started again; and this time the silence is nobody's doing.
        log.NoteCheckin(Base, clock.Now, PyValue.None, null, goodbye: false);
        clock.Advance(120);
        log.NoteSilence(Base + 120);

        Assert.Equal(new[]
        {
            $"phone stopped checking in  last seen {When(Base)}, stopped on the phone  last state: engine=yes want=yes",
            "gap 00:02:00  phone silent, relay up throughout",
            $"phone stopped checking in  last seen {When(Base + 120)}  last state: engine=yes want=yes",
        }, UptimeTexts(capture.Lines, "1.0 (80)"));

        // Still counted as a silence and a gap, as relay.py counted them.
        Assert.StartsWith("relay starts            : 0\nsilences detected live  : 2\n", log.Summarize());
    }

    [Fact]
    public void A_push_without_diag_gets_no_verdict()
    {
        // relay.py fell back on whatever snapshot it last held, which described
        // an earlier push rather than this one.
        Assert.Equal("", UptimeLog.GapVerdict(2270, false, PyValue.FromJson(JsonNode.Parse("1000")), null));
    }

    [Fact]
    public void Checkin_lines_match_relay()
    {
        var clock = new ManualClock(Base);
        var diag = new FakeDiagnostics { PhoneVersionAndCommit = "1.0 (80)" };

        foreach (var (startedOffset, previousOffset, nowOffset, prevJson, diagJson, expected) in RelayParityData.Checkins)
        {
            var path = _temp.File($"checkin-{Guid.NewGuid():N}.log");
            var log = new UptimeLog(path, diag, clock, Base + startedOffset);
            var now = Base + nowOffset;
            clock.Now = now;

            using var capture = Log.Capture();
            log.NoteCheckin(previousOffset is { } p ? Base + p : 0, now,
                PyValue.FromJson(JsonNode.Parse(prevJson)),
                PyDict.FromJson(JsonNode.Parse(diagJson)!.AsObject()));

            Assert.Equal(expected, UptimeTexts(capture.Lines, "1.0 (80)"));
            if (expected.Length == 0)
                Assert.False(File.Exists(path));
            else
                Assert.Equal(expected.Select(t => Stamp(now) + "  " + t + Tags("1.0 (80)")), File.ReadAllLines(path));
        }
    }

    [Fact]
    public void Silence_lines_match_relay()
    {
        var clock = new ManualClock(Base);
        var failing = RelayParityData.Summaries.Single(s => s.Name == "failing");
        var diag = new FakeDiagnostics { PhoneVersionAndCommit = "1.0 (80)", SummaryText = failing.Expected };
        var log = new UptimeLog(_temp.File("silence.log"), diag, clock, Base - 100_000);

        foreach (var (lastSeenOffset, nowOffset, expected) in RelayParityData.Silences)
        {
            var lastSeen = lastSeenOffset < 0 ? 0 : Base + lastSeenOffset;
            clock.Now = Base + nowOffset;

            using var capture = Log.Capture();
            log.NoteSilence(lastSeen);

            var when = When(lastSeen);
            Assert.Equal(expected.Select(e => e.Replace("{when}", when)), UptimeTexts(capture.Lines, "1.0 (80)"));
        }
    }

    [Fact]
    public void Silence_line_reads_the_real_diagnostics()
    {
        var clock = new ManualClock(Base);
        var diag = new PhoneDiagnostics();
        using (Log.Capture())
        {
            diag.RecordVersion(JsonNode.Parse("\"1.0 (80)\""));
            diag.RecordDiag(JsonNode.Parse(RelayParityData.Summaries.Single(s => s.Name == "failing").Json), Base);
        }
        var log = new UptimeLog(_temp.File("silence.log"), diag, clock, Base - 100_000);

        clock.Now = Base + 3000;
        using var capture = Log.Capture();
        log.NoteSilence(Base);

        var line = Assert.Single(UptimeTexts(capture.Lines, "1.0 (80)"));
        Assert.Equal(RelayParityData.Silences[2].Lines[0].Replace("{when}", When(Base)), line);
    }

    [Fact]
    public void Lines_are_stamped_with_issun_and_the_phone_build_and_end_in_crlf()
    {
        var clock = new ManualClock(Base);
        var diag = new FakeDiagnostics { PhoneVersionAndCommit = "1.0 (80)" };
        var path = Path.Combine(_temp.Path, "nested", "folder", "ammy-uptime.log");
        var log = new UptimeLog(path, diag, clock, Base);

        using var capture = Log.Capture();
        log.Line("issun started");
        diag.PhoneVersionAndCommit = "1.0 (81)";
        log.Line("second");

        Assert.Equal(new[]
        {
            $"[uptime] issun started  [{IssunInfo.Wire} / app 1.0 (80)]",
            $"[uptime] second  [{IssunInfo.Wire} / app 1.0 (81)]",
        }, capture.Lines);

        var expected = $"{Stamp(Base)}  issun started  [{IssunInfo.Wire} / app 1.0 (80)]\r\n"
                     + $"{Stamp(Base)}  second  [{IssunInfo.Wire} / app 1.0 (81)]\r\n";
        Assert.Equal(expected, File.ReadAllText(path));
        // No BOM: relay.py wrote plain UTF-8, and an imported history continues in place.
        Assert.NotEqual(0xEF, File.ReadAllBytes(path)[0]);
    }

    [Fact]
    public void A_line_that_cannot_be_written_says_so()
    {
        // A directory where the file should be: AppendAllText throws.
        var log = new UptimeLog(_temp.Path, new FakeDiagnostics(), new ManualClock(Base), Base);

        using var capture = Log.Capture();
        log.Line("gap 00:01:30  phone silent, relay up throughout");

        Assert.Equal(2, capture.Lines.Count);
        Assert.StartsWith("[uptime] gap 00:01:30", capture.Lines[0]);
        Assert.StartsWith($"[uptime] could not write {_temp.Path} (", capture.Lines[1]);
    }

    public static TheoryData<string> SummaryNames()
    {
        var data = new TheoryData<string>();
        foreach (var s in RelayParityData.UptimeSummaries)
            data.Add(s.Name);
        return data;
    }

    [Theory]
    [MemberData(nameof(SummaryNames))]
    public void Summary_matches_relay_reading_the_trailing_stamp(string name)
    {
        var (_, content, expected, _) = RelayParityData.UptimeSummaries.Single(s => s.Name == name);
        var path = _temp.File($"{name}.log");
        File.WriteAllBytes(path, new UTF8Encoding(false).GetBytes(content));

        var log = new UptimeLog(path, new FakeDiagnostics(), new ManualClock(), 0);
        Assert.Equal(expected, log.Summarize());
    }

    [Fact]
    public void Summary_files_verdict_lines_under_their_build_where_relay_did_not()
    {
        // relay.py's regex took the first "app ...]" on the line, and from 1.8.0
        // the verdict itself starts with "app". This is what it printed.
        var (_, content, expected, original) = RelayParityData.UptimeSummaries.Single(s => s.Name == "mixed_history");
        Assert.Contains("  restarted 16048s -> 0s \x2014 it died  [relay 1.8.0 / app 1.0 (38)\n", original);
        Assert.DoesNotContain("restarted", expected);
        Assert.Contains("\n  1.0 (38)\n    count    : 1\n", expected);
    }

    [Fact]
    public void Summary_without_a_log()
    {
        var log = new UptimeLog(_temp.File("missing.log"), new FakeDiagnostics(), new ManualClock(), 0);
        Assert.Equal(RelayParityData.SummaryWithoutLog, log.Summarize());
    }

    [Fact]
    public void Summary_reads_back_what_line_wrote()
    {
        var clock = new ManualClock(Base);
        var diag = new FakeDiagnostics { PhoneVersionAndCommit = "1.0 (80)" };
        var path = _temp.File("roundtrip.log");
        var log = new UptimeLog(path, diag, clock, Base);

        using (Log.Capture())
        {
            log.Line("issun started");
            clock.Advance(4000);
            log.NoteSilence(Base + 100);
            log.NoteCheckin(Base + 100, clock.Now, PyValue.FromJson(JsonNode.Parse("100")),
                PyDict.FromJson(JsonNode.Parse("{\"app_uptime_s\": 4000}")!.AsObject()));
        }

        Assert.Equal(
            "relay starts            : 1\n" +
            "silences detected live  : 1\n" +
            "gaps including downtime : 0\n" +
            "\n" +
            "phone-only gaps, by app build\n" +
            "  1.0 (80)\n" +
            "    count    : 1\n" +
            "    longest  : 01:05:00\n" +
            "    median   : 01:05:00\n" +
            "    total    : 01:05:00",
            log.Summarize());
    }
}
