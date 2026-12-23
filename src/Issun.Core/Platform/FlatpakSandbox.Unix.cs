using System.Buffers;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Issun.Core.Discord;

namespace Issun.Core.Platform;

/// <summary>What a sandbox can reach: Discord's sockets that accept a connection, and whether tailscaled's does.</summary>
public sealed record SandboxView(IReadOnlyList<string> Discord, bool Tailscale);

/// <summary>
/// Issun's Flatpak and the sockets it can't see. Flatpak shows a sandbox a file
/// from outside only if the file existed when the sandbox started, and keeps
/// showing that file after it's deleted. Discord's Linux app makes its socket
/// when it starts, as tailscaled makes its folder in /run. So a receiver that
/// started before Discord, or before tailscaled restarted, can't reach them.
///
/// Each window starts the receiver through flatpak-spawn, in a sandbox of its
/// own. While the receiver can't reach Discord or tailscaled, it runs itself
/// with --probe-sandbox in a new sandbox every 15 s, which lists what that
/// sandbox can reach. When the new sandbox reaches more, the receiver stops with
/// <see cref="RestartExitCode"/>, and the window starts it again at once, in a
/// new sandbox.
/// </summary>
public static class FlatpakSandbox
{
    /// <summary>EX_TEMPFAIL in sysexits.h: the window starts the receiver again at once.</summary>
    public const int RestartExitCode = 75;

    public const string ProbeArgument = "--probe-sandbox";

    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(15);

    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(10);

    /// <summary>Flatpak puts this file in every sandbox.</summary>
    public static bool Inside => File.Exists("/.flatpak-info");

    /// <summary>
    /// What this sandbox reaches. A socket counts only if it accepts a
    /// connection, because a deleted socket stays visible. The connection is
    /// closed at once, before anything is sent.
    /// </summary>
    /// <param name="discord">Whether to look for Discord; when false, the view has none.</param>
    /// <param name="tailscale">Whether to look for tailscaled; when false, the view says no.</param>
    public static async Task<SandboxView> LookAsync(bool discord, bool tailscale, CancellationToken ct)
    {
        var reached = new List<string>();
        if (discord)
        {
            foreach (var socket in DiscordIpcClient.ExistingSockets(DiscordIpcClient.DiscordFolders(), DiscordIpcClient.SocketPrefix))
            {
                if (await AcceptsAsync(socket, ct).ConfigureAwait(false))
                    reached.Add(socket);
            }
        }
        var tailscaled = tailscale && TailscaleLocalApi.Locate() is { } path && await AcceptsAsync(path, ct).ConfigureAwait(false);
        return new SandboxView(reached, tailscaled);
    }

    internal static async Task<bool> AcceptsAsync(string path, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(ConnectTimeout);
        using var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        try
        {
            await socket.ConnectAsync(new UnixDomainSocketEndPoint(path), timeout.Token).ConfigureAwait(false);
            return true;
        }
        catch (Exception ex) when (ex is SocketException or OperationCanceledException && !ct.IsCancellationRequested)
        {
            return false;
        }
    }

    /// <summary>What --probe-sandbox prints: one line of JSON.</summary>
    public static string Describe(SandboxView view)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var w = new Utf8JsonWriter(buffer))
        {
            w.WriteStartObject();
            w.WriteStartArray("discord");
            foreach (var socket in view.Discord)
                w.WriteStringValue(socket);
            w.WriteEndArray();
            w.WriteBoolean("tailscale", view.Tailscale);
            w.WriteEndObject();
        }
        return Encoding.UTF8.GetString(buffer.WrittenSpan) + "\n";
    }

    /// <summary>Null when <paramref name="text"/> isn't what <see cref="Describe"/> prints.</summary>
    public static SandboxView? Parse(string text)
    {
        try
        {
            using var doc = JsonDocument.Parse(text);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("discord", out var discord) || discord.ValueKind != JsonValueKind.Array
                || !root.TryGetProperty("tailscale", out var tailscale) || tailscale.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                return null;
            var sockets = discord.EnumerateArray().Where(s => s.ValueKind == JsonValueKind.String).Select(s => s.GetString()!).ToArray();
            return new SandboxView(sockets, tailscale.GetBoolean());
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Why starting again in a new sandbox helps, or null when it doesn't: the
    /// new sandbox reaches what this one needs and can't reach.
    /// </summary>
    public static LogText? WhatsNew(bool needDiscord, bool needTailscale, SandboxView fresh)
    {
        var reasons = new List<LogText>();
        if (needDiscord && fresh.Discord.Count > 0)
            reasons.Add($"Discord at {fresh.Discord[0]}");
        if (needTailscale && fresh.Tailscale)
            reasons.Add($"tailscaled");
        if (reasons.Count == 0)
            return null;
        return $"a new sandbox reaches {LogText.Join(" and ", reasons)}, which this one can't";
    }

    /// <summary>
    /// Runs this program in a new sandbox with --probe-sandbox, through
    /// flatpak-spawn. --watch-bus ends it if this receiver ends first.
    /// </summary>
    public static async Task<(SandboxView? View, LogText? Problem)> LookFromNewSandboxAsync(IProcessRunner runner, CancellationToken ct)
    {
        var self = Environment.ProcessPath ?? "/app/bin/issun-receiver";
        var result = await runner.RunAsync("flatpak-spawn", ["--watch-bus", self, ProbeArgument], ProbeTimeout, ct).ConfigureAwait(false);
        if (!result.Started)
            return (null, $"couldn't run flatpak-spawn: {result.StartError}");
        if (result.TimedOut)
            return (null, $"flatpak-spawn didn't finish within {ProbeTimeout.TotalSeconds:0} s");
        if (result.ExitCode != 0)
            return (null, $"flatpak-spawn exited {result.ExitCode}: {result.StdErr.Trim()}");
        return Parse(result.StdOut) is { } view ? (view, null) : (null, $"the new sandbox answered something else: {result.StdOut.Trim()}");
    }
}

/// <summary>
/// The receiver's side of <see cref="FlatpakSandbox"/>: every 15 s, or at once
/// when the window asks Tailscale again, it checks what this sandbox can't
/// reach and whether a new one can. <see cref="RunAsync"/> ends with the reason
/// to start again, or null when it's stopped.
/// </summary>
public sealed class SandboxWatch
{
    private readonly Func<bool> _discordConnected;
    private readonly Func<bool> _tailscaleRunning;
    private readonly Func<bool, bool, CancellationToken, Task<SandboxView>> _lookHere;
    private readonly Func<CancellationToken, Task<(SandboxView? View, LogText? Problem)>> _lookFresh;
    private readonly TimeSpan _interval;
    private readonly SemaphoreSlim _nudge = new(0, 1);
    private string? _lastProblem;

    /// <param name="discordConnected">Whether the receiver is connected to Discord, so there's nothing to look for.</param>
    /// <param name="tailscaleRunning">Whether Tailscale answered with its status, so there's nothing to look for.</param>
    public SandboxWatch(
        Func<bool> discordConnected,
        Func<bool> tailscaleRunning,
        Func<bool, bool, CancellationToken, Task<SandboxView>>? lookHere = null,
        Func<CancellationToken, Task<(SandboxView? View, LogText? Problem)>>? lookFresh = null,
        TimeSpan? interval = null)
    {
        _discordConnected = discordConnected;
        _tailscaleRunning = tailscaleRunning;
        _lookHere = lookHere ?? FlatpakSandbox.LookAsync;
        _lookFresh = lookFresh ?? (ct => FlatpakSandbox.LookFromNewSandboxAsync(ProcessRunner.Instance, ct));
        _interval = interval ?? FlatpakSandbox.Interval;
    }

    /// <summary>Looks now rather than at the next 15 s.</summary>
    public void Nudge()
    {
        try
        {
            _nudge.Release();
        }
        catch (SemaphoreFullException)
        {
        }
    }

    public async Task<LogText?> RunAsync(CancellationToken ct)
    {
        try
        {
            while (true)
            {
                await _nudge.WaitAsync(_interval, ct).ConfigureAwait(false);
                var discordOk = _discordConnected();
                var tailscaleOk = _tailscaleRunning();
                if (discordOk && tailscaleOk)
                    continue;

                var here = await _lookHere(!discordOk, !tailscaleOk, ct).ConfigureAwait(false);
                var needDiscord = !discordOk && here.Discord.Count == 0;
                var needTailscale = !tailscaleOk && !here.Tailscale;
                if (!needDiscord && !needTailscale)
                    continue;

                var (fresh, problem) = await _lookFresh(ct).ConfigureAwait(false);
                if (fresh is null)
                {
                    // Once per problem, not every 15 s.
                    if (problem?.Full != _lastProblem)
                        Log.Write($"[sandbox] couldn't look from a new sandbox: {problem}");
                    _lastProblem = problem?.Full;
                    continue;
                }
                _lastProblem = null;
                if (FlatpakSandbox.WhatsNew(needDiscord, needTailscale, fresh) is { } reason)
                    return reason;
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return null;
        }
        catch (Exception ex)
        {
            Log.Write($"[sandbox] stopped looking from new sandboxes: {ex:type}");
            return null;
        }
    }
}
