using System.Buffers;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Threading.Channels;

namespace Issun.Core.Receiver;

/// <summary>
/// The Mac app's receiver: Issun's host, run by the app as a program of its
/// own (src/Issun.Receiver) and driven over standard input and output, one
/// JSON object a line.
///
/// The app sends commands, each with an "op": log, settings, newKey,
/// refreshTailscale, enableFunnel, uptimeSummary and quit. A command with an
/// "id" gets a "reply" event with the same id and "ok". The receiver sends
/// events, each with an "event": hello and settings at the start, settings
/// again whenever they change, and a snapshot whenever what the host shows
/// has changed. The host signals most changes, but some parts of its snapshot
/// change with the clock alone, such as the phone going quiet, so the
/// receiver also reads the snapshot every second and sends it when it differs.
///
/// The receiver stops when the app sends quit or closes its end of the input.
/// The system closes a pipe when the process that held it ends, however it
/// ends, so an app that crashed leaves no receiver behind.
/// </summary>
public sealed class ReceiverLoop
{
    // The output goes to the app over a pipe, never into a web page, so it
    // needs only JSON's own escapes, and a cover's base64 keeps its "+" signs.
    private static readonly JsonWriterOptions Json = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private readonly IIssunHost _host;
    private readonly TextReader _input;
    private readonly Stream _output;
    private readonly Lock _writeGate = new();
    private bool _outputLost;

    private static readonly TimeSpan ClockTick = TimeSpan.FromSeconds(1);

    // Holds one pending "send a snapshot". A change while one is pending adds
    // nothing, so a burst of changes becomes one snapshot of the latest state.
    private readonly Channel<bool> _changed = Channel.CreateBounded<bool>(
        new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite, SingleReader = true });

    private Task _started = Task.CompletedTask;

    private readonly Action? _askingTailscale;

    /// <param name="askingTailscale">Called when the app asks Tailscale again; the Linux app's sandbox watch looks then too.</param>
    public ReceiverLoop(IIssunHost host, TextReader input, Stream output, Action? askingTailscale = null)
    {
        _host = host;
        _input = input;
        _output = output;
        _askingTailscale = askingTailscale;
    }

    public async Task RunAsync(CancellationToken ct = default)
    {
        _host.Changed += OnChanged;
        var pump = PumpSnapshotsAsync();
        try
        {
            Send(Hello);
            Send(SettingsEvent);
            _started = StartHostAsync(ct);
            await ReadCommandsAsync(ct).ConfigureAwait(false);
            // Stopping the host while it's still starting would leave its server half made.
            await _started.ConfigureAwait(false);
        }
        finally
        {
            _host.Changed -= OnChanged;
            _changed.Writer.TryComplete();
            await pump.ConfigureAwait(false);
        }
    }

    /// <summary>Never throws, so the commands that wait for it still run, and the snapshot shows what failed.</summary>
    private async Task StartHostAsync(CancellationToken ct)
    {
        try
        {
            await _host.StartAsync(ct).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Log.Write($"[receiver] the host didn't start: {ex:type}");
        }
        OnChanged();
    }

    private async Task ReadCommandsAsync(CancellationToken ct)
    {
        while (await _input.ReadLineAsync(ct).ConfigureAwait(false) is { } line)
        {
            if (line.Length == 0)
                continue;
            ReceiverCommand command;
            try
            {
                command = ReceiverCommand.Parse(line);
            }
            catch (JsonException ex)
            {
                // Never the line itself, which may hold the key.
                Log.Write($"[receiver] couldn't read a line from the app: {ex:message}");
                continue;
            }

            switch (command.Op)
            {
                case "log":
                    if (command.Line is { Length: > 0 } text)
                        Log.Write(new LogText(text, command.Shared));
                    break;
                case "quit":
                    Log.Write($"[receiver] the app asked the receiver to stop");
                    return;
                case "settings":
                    Start(command, ChangeSettingsAsync);
                    break;
                case "newKey":
                    Start(command, NewKeyAsync);
                    break;
                case "refreshTailscale":
                    Start(command, RefreshTailscaleAsync);
                    break;
                case "enableFunnel":
                    Start(command, EnableFunnelAsync);
                    break;
                case "uptimeSummary":
                    Start(command, UptimeSummaryAsync);
                    break;
                default:
                    Log.Write($"[receiver] the app sent a command the receiver doesn't know: {command.Op}");
                    Reply(command.Id, false, w => w.WriteString("error", $"unknown command {command.Op}"));
                    break;
            }
        }
        Log.Write($"[receiver] the app closed its end of the input");
    }

    /// <summary>
    /// Runs a command beside the others, because turning Funnel on can take
    /// 30 seconds, and the app's log lines and other commands go on meanwhile.
    /// </summary>
    private void Start(ReceiverCommand command, Func<ReceiverCommand, Task> run)
    {
        Log.Write(command.Id switch
        {
            { } id => $"[receiver] {command.Op:public} (request {id})",
            null => $"[receiver] {command.Op:public}",
        });
        _ = Task.Run(async () =>
        {
            try
            {
                await _started.ConfigureAwait(false);
                await run(command).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                Log.Write($"[receiver] {command.Op:public} failed: {ex:type}");
                Reply(command.Id, false, w => w.WriteString("error", ReceiverEvents.Prose(ex.Message)));
            }
        });
    }

    private async Task ChangeSettingsAsync(ReceiverCommand command)
    {
        var updated = _host.Settings;
        if (command.PublicRead is { } publicRead)
            updated = updated with { PublicRead = publicRead };
        if (command.ShareLog is { } share)
            updated = updated.WithLogShared(share);
        // A host that refuses throws, and Start logs it and answers with its reason.
        await _host.UpdateSettingsAsync(updated).ConfigureAwait(false);
        Send(SettingsEvent);
        Reply(command.Id, true);
    }

    private async Task NewKeyAsync(ReceiverCommand command)
    {
        await _host.RegenerateKeyAsync().ConfigureAwait(false);
        Send(SettingsEvent);
        Reply(command.Id, true);
    }

    private async Task RefreshTailscaleAsync(ReceiverCommand command)
    {
        _askingTailscale?.Invoke();
        await _host.RefreshTailscaleAsync().ConfigureAwait(false);
        Reply(command.Id, true);
    }

    private async Task EnableFunnelAsync(ReceiverCommand command)
    {
        var (ok, output) = await _host.EnableFunnelAsync().ConfigureAwait(false);
        Reply(command.Id, ok, w => w.WriteString("output", ReceiverEvents.Prose(output)));
    }

    private Task UptimeSummaryAsync(ReceiverCommand command)
    {
        var text = _host.UptimeSummary();
        Reply(command.Id, true, w => w.WriteString("text", text));
        return Task.CompletedTask;
    }

    private void OnChanged() => _changed.Writer.TryWrite(true);

    private async Task PumpSnapshotsAsync()
    {
        byte[]? last = null;
        while (true)
        {
            using (var tick = new CancellationTokenSource(ClockTick))
            {
                try
                {
                    if (!await _changed.Reader.WaitToReadAsync(tick.Token).ConfigureAwait(false))
                        return;
                    _changed.Reader.TryRead(out _);
                }
                catch (OperationCanceledException)
                {
                    // A second passed with no change signaled. The clock may have changed something.
                }
            }
            var line = Line(w => ReceiverEvents.Snapshot(w, _host.Snapshot));
            if (last is not null && line.AsSpan().SequenceEqual(last))
                continue;
            last = line;
            Write(line);
        }
    }

    private void Hello(Utf8JsonWriter w) => ReceiverEvents.Hello(w, _host.FirstRun);

    private void SettingsEvent(Utf8JsonWriter w) => ReceiverEvents.Settings(w, _host.Settings);

    private void Reply(long? id, bool ok, Action<Utf8JsonWriter>? more = null)
    {
        if (id is not { } value)
            return;
        Send(w =>
        {
            w.WriteString("event", "reply");
            w.WriteNumber("id", value);
            w.WriteBoolean("ok", ok);
            more?.Invoke(w);
        });
    }

    private void Send(Action<Utf8JsonWriter> write) => Write(Line(write));

    /// <summary>One event as one line of JSON, ending in a newline.</summary>
    private static byte[] Line(Action<Utf8JsonWriter> write)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer, Json))
        {
            writer.WriteStartObject();
            write(writer);
            writer.WriteEndObject();
        }
        buffer.Write("\n"u8);
        return buffer.WrittenSpan.ToArray();
    }

    /// <summary>
    /// Sends nothing more, without a line in the log. The receiver calls it
    /// before it stops for a new sandbox (Program.cs), because its output
    /// closes before the host's last change would reach the app.
    /// </summary>
    public void StopSending()
    {
        lock (_writeGate)
            _outputLost = true;
    }

    /// <summary>Lines from different threads never interleave.</summary>
    private void Write(byte[] line)
    {
        lock (_writeGate)
        {
            if (_outputLost)
                return;
            try
            {
                _output.Write(line);
                _output.Flush();
            }
            catch (Exception ex) when (ex is IOException or ObjectDisposedException)
            {
                // The app has gone. Its end of the input closes too, which
                // stops the receiver, so this is said once.
                _outputLost = true;
                Log.Write($"[receiver] couldn't write to the app: {ex:message}");
            }
        }
    }
}
