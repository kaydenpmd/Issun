namespace Issun.Core.State;

/// <summary>
/// Everything relay.py's do_POST did with a push once it was authenticated and
/// parsed, as one atomic step.
///
/// relay.py ran the same sequence without a lock around it, and it showed. On
/// Sept 14, 2026, a push ended a 38-minute silence and a second push, most likely the
/// correction Ammy fires right after a change, arrived with it.
/// Both read the same pre-gap check-in as "previous", so the gap was logged
/// twice; and by the time the second one ran, the first had already replaced
/// the uptime it compared against, so the second verdict read "app restarted
/// 3358s -> 3359s — it died". Uptime going *up* by a second is not a restart.
/// One of the fourteen death verdicts in the log was double-counted and wrong.
/// Here the whole sequence holds one lock, so the second push sees the first
/// as its previous check-in, measures no gap, and writes nothing.
/// </summary>
public sealed class CheckinProcessor : ICheckinProcessor
{
    private readonly object _gate = new();
    private readonly PhoneState _state;
    private readonly PhoneDiagnostics _diag;
    private readonly UptimeLog _uptime;
    private readonly IClock _clock;

    public CheckinProcessor(PhoneState state, PhoneDiagnostics diag, UptimeLog uptime, IClock clock)
    {
        _state = state;
        _diag = diag;
        _uptime = uptime;
        _clock = clock;
    }

    public CheckinResult Accept(NowPlayingPush push)
    {
        lock (_gate)
        {
            var now = _clock.Now;
            var previous = _state.LastCheckinAt;

            // The build that checked in last, read before this push can replace
            // it, because a different build ending a gap is an update, not a death.
            var previousBuild = _diag.PhoneVersionAndCommit;
            // The version and the commit name one build, so both come from one
            // push. A push without a version keeps the last build's pair.
            if (_diag.RecordVersion(push.Raw["app_version"]))
                _diag.RecordCommit(push.Raw["app_commit"]);
            _diag.RecordName(push.Raw["app_name"]);
            _diag.RecordDevice(push.Raw["device_name"]);
            // The raw node rather than push.Diag, because record_phone_diag took whatever
            // json.loads produced, and the log's rendering of it depends on that.
            var diag = _diag.RecordDiag(push.Raw["diag"], now);

            // push.Track is null for playing:false, so a farewell clears the
            // track, as in relay.py's state.set(body if body.get("playing") else None).
            var result = _state.Apply(push.Track, push.Seq, diag.CurrentUptime, now);

            // Ammy's Stop says goodbye with playing:false and no diag, and every
            // other push it sends has one. The gap that follows a goodbye is
            // the person's doing, and the uptime log says so. A source that has
            // never sent a diag has no goodbye to tell apart from a pause. A
            // push the seq dropped was overtaken by the one applied before it,
            // so it can't say whether the session was still running.
            bool? goodbye = result.Applied ? !push.Playing && push.Diag is null && _diag.LatestAt > 0 : null;
            _uptime.NoteCheckin(previous, now, diag.PreviousUptime, diag.Current, goodbye, previousBuild,
                diag.PreviousDeviceUptime);
            return result;
        }
    }
}
