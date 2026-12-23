using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using static Issun.Core.Platform.TailscaleCli;

namespace Issun.Core.Platform;

/// <summary>
/// Tailscale on Linux, read through tailscaled's own socket, the local API the
/// tailscale command itself uses. Issun's Flatpak has no tailscale command, and
/// its manifest shows the sandbox /run/tailscale, read-only, where tailscaled
/// keeps the socket. Trayscale, a Tailscale window for GNOME, uses the same
/// socket.
///
/// The routes, headers and answers here are tailscaled's own, read in its
/// source at v1.106.7 (ipn/localapi, ipn/ipnserver and client/local). Any user
/// may read the status and the Funnel settings. Only root and Tailscale's
/// operator may change them, and tailscaled answers anyone else's change with
/// 403. Turning Funnel on is the one change, and it's made only when the person
/// clicks.
/// </summary>
public sealed class TailscaleLocalApi : ITailscale, IDisposable
{
    /// <summary>
    /// Where tailscaled keeps its socket on Linux. Its default is under
    /// /var/run, which current distributions link to /run.
    /// </summary>
    internal static readonly string[] SocketPaths = ["/run/tailscale/tailscaled.sock", "/var/run/tailscale/tailscaled.sock"];

    /// <summary>The host name tailscaled's own client sends on the socket.</summary>
    private const string SocketHost = "local-tailscaled.sock";

    /// <summary>
    /// A sandbox can't tell an uninstalled Tailscale from a stopped one: either
    /// way, tailscaled's folder in /run is gone.
    /// </summary>
    internal const string NotFoundDetail =
        "Issun can't find Tailscale. Install it from tailscale.com/download, or if it's installed, "
        + "start it with sudo systemctl enable --now tailscaled. Then check again.";

    /// <summary>
    /// The command is the one Tailscale itself prints when a user who isn't
    /// the operator changes something (cmd/tailscale/cli, v1.106.7).
    /// </summary>
    internal const string OperatorDetail =
        "Tailscale lets only its operator change Funnel. To make yourself the operator, run "
        + "sudo tailscale set --operator=$USER in a terminal, then turn Funnel on again.";

    private readonly Func<string?> _locate;
    private readonly HttpClient _http;
    private readonly ProbeLog _probeLog = new();

    /// <param name="locate">Finds tailscaled's socket; tests give their own.</param>
    public TailscaleLocalApi(Func<string?>? locate = null)
    {
        _locate = locate ?? Locate;
        var handler = new SocketsHttpHandler
        {
            ConnectCallback = ConnectAsync,
            UseProxy = false,
            AllowAutoRedirect = false,
        };
        _http = new HttpClient(handler) { BaseAddress = new Uri($"http://{SocketHost}/"), Timeout = Timeout.InfiniteTimeSpan };
    }

    public static string? Locate() => SocketPaths.FirstOrDefault(File.Exists);

    public async Task<TailscaleStatus> ProbeAsync(int port, CancellationToken ct)
    {
        var lines = new List<LogText>();
        var status = await ProbeCore(port, lines, ct).ConfigureAwait(false);
        Conclude(status, port, lines);
        _probeLog.Write(lines);
        return status;
    }

    private async Task<TailscaleStatus> ProbeCore(int port, List<LogText> log, CancellationToken ct)
    {
        if (_locate() is null)
        {
            log.Add($"[tailscale] no socket at {string.Join(" or ", SocketPaths):public}");
            return new TailscaleStatus(false, false, null, false, false, NotFoundDetail);
        }

        var (self, problem) = await ReadStatusAsync(log, ct).ConfigureAwait(false);
        if (self is null)
            return problem!;
        if (NotReady(self, log) is { } notReady)
            return notReady;

        var config = await AskAsync(HttpMethod.Get, "localapi/v0/serve-config", "serve-config", log, ct).ConfigureAwait(false);
        if (config.Failure is { } failure)
            return new TailscaleStatus(true, true, self.DnsName, false, false, failure);
        if (config.Answer!.Status != HttpStatusCode.OK)
        {
            log.Add($"[tailscale] serve-config answered {(int)config.Answer.Status}: {Clip(OneLine(config.Answer.Body))}");
            return new TailscaleStatus(true, true, self.DnsName, false, false,
                $"Issun couldn't read Tailscale Funnel's settings. Tailscale said: {FirstLine(config.Answer.Body)}");
        }
        return Judge(self, config.Answer.Body, "serve-config", port, log);
    }

    /// <summary>Tailscale's status, or what to show instead when it can't be read.</summary>
    private async Task<(SelfStatus? Self, TailscaleStatus? Problem)> ReadStatusAsync(List<LogText> log, CancellationToken ct)
    {
        var asked = await AskAsync(HttpMethod.Get, "localapi/v0/status?peers=false", "status", log, ct).ConfigureAwait(false);
        if (asked.Failure is { } failure)
            return (null, new TailscaleStatus(true, false, null, false, false, failure));
        var answer = asked.Answer!;
        if (answer.Status != HttpStatusCode.OK)
        {
            log.Add($"[tailscale] status answered {(int)answer.Status}: {Clip(OneLine(answer.Body))}");
            return (null, new TailscaleStatus(true, false, null, false, false, $"Tailscale reported a problem: {FirstLine(answer.Body)}"));
        }
        if (ParseStatus(answer.Body) is { } self)
            return (self, null);
        log.Add($"[tailscale] status answered something that isn't Tailscale's status: {Clip(OneLine(answer.Body))}");
        return (null, new TailscaleStatus(true, false, null, false, false,
            "Tailscale answered with something Issun couldn't read. Updating Tailscale may fix it."));
    }

    public async Task<(bool Ok, string Output)> EnableFunnelAsync(int port, CancellationToken ct)
    {
        if (port is < 1 or > 65535)
        {
            Say($"[tailscale] not turning Funnel on: {port} isn't a port");
            return (false, $"{Num(port)} isn't a usable port.");
        }
        var log = new List<LogText>();
        try
        {
            return await TurnOnFunnelAsync(port, log, ct).ConfigureAwait(false);
        }
        finally
        {
            foreach (var line in log)
                Say(line);
        }
    }

    private async Task<(bool Ok, string Output)> TurnOnFunnelAsync(int port, List<LogText> log, CancellationToken ct)
    {
        if (_locate() is null)
        {
            log.Add($"[tailscale] not turning Funnel on: no socket");
            return (false, NotFoundDetail);
        }
        var (self, problem) = await ReadStatusAsync(log, ct).ConfigureAwait(false);
        if (self is null)
            return (false, problem!.Detail!);
        if (NotReady(self, log) is { } notReady)
            return (false, notReady.Detail!);

        // As the tailscale command does, ask first when the tailnet hasn't
        // allowed Funnel or HTTPS certificates. Tailscale answers with the
        // lines the command prints and a link that allows them.
        if (self.FunnelAllowed == false || self.HttpsAllowed == false)
        {
            var feature = await AskAsync(HttpMethod.Post, "localapi/v0/query-feature?feature=funnel", "query-feature", log, ct).ConfigureAwait(false);
            if (feature.Failure is { } failure)
                return (false, failure);
            if (feature.Answer!.Status != HttpStatusCode.OK)
            {
                log.Add($"[tailscale] query-feature answered {(int)feature.Answer.Status}: {Clip(OneLine(feature.Answer.Body))}");
                return (false, $"Tailscale couldn't say how to allow Funnel. Tailscale said: {FirstLine(feature.Answer.Body)}");
            }
            if (ParseFeature(feature.Answer.Body) is not var (complete, text, link))
            {
                log.Add($"[tailscale] query-feature answered something Issun couldn't read: {Clip(OneLine(feature.Answer.Body))}");
                return (false, "Tailscale answered with something Issun couldn't read. Updating Tailscale may fix it.");
            }
            if (!complete)
            {
                log.Add($"[tailscale] Funnel isn't allowed for this tailnet yet{(link is null ? "" : ", and Tailscale gave a link"):public}");
                var lines = new List<string>();
                if (text.Length > 0) lines.Add(text);
                if (link is not null) lines.Add(link);
                lines.Add(link is null
                    ? "Allow Funnel for your tailnet in the Tailscale admin console, then turn Funnel on again."
                    : "Open the link, allow Funnel, then turn Funnel on again.");
                return (false, string.Join(Environment.NewLine, lines));
            }
        }

        // tailscaled refuses a change made from settings that changed since
        // they were read. One more try covers a change made in between.
        for (var attempt = 1; ; attempt++)
        {
            var current = await AskAsync(HttpMethod.Get, "localapi/v0/serve-config", "serve-config", log, ct).ConfigureAwait(false);
            if (current.Failure is { } failure)
                return (false, failure);
            if (current.Answer!.Status != HttpStatusCode.OK)
            {
                log.Add($"[tailscale] serve-config answered {(int)current.Answer.Status}: {Clip(OneLine(current.Answer.Body))}");
                return (false, $"Issun couldn't read Tailscale Funnel's settings. Tailscale said: {FirstLine(current.Answer.Body)}");
            }

            JsonObject updated;
            try
            {
                updated = WithFunnel(current.Answer.Body, self.DnsName!, port);
            }
            catch (JsonException ex)
            {
                log.Add($"[tailscale] couldn't parse serve-config: {ex:message}");
                return (false, "Tailscale answered with Funnel settings Issun couldn't read. Updating Tailscale may fix it.");
            }
            catch (PortTakenException taken)
            {
                log.Add($"[tailscale] not turning Funnel on: 443 already forwards to {taken.Target}");
                return (false, $"Tailscale already forwards port 443 on this computer to {taken.Target}, so Funnel can't also send it to Issun.");
            }

            var set = await AskAsync(HttpMethod.Post, "localapi/v0/serve-config", "setting serve-config", log, ct,
                body: updated.ToJsonString(), ifMatch: current.Answer.ETag).ConfigureAwait(false);
            if (set.Failure is { } setFailure)
                return (false, setFailure);
            switch (set.Answer!.Status)
            {
                case HttpStatusCode.OK:
                    log.Add($"[tailscale] Funnel turned on: https 443 -> localhost:{port}");
                    return (true, "");
                case HttpStatusCode.PreconditionFailed when attempt == 1:
                    log.Add($"[tailscale] Funnel's settings changed while Issun was changing them; trying again");
                    continue;
                case HttpStatusCode.Forbidden:
                    log.Add($"[tailscale] tailscaled refused the change: this user isn't root or Tailscale's operator");
                    return (false, OperatorDetail);
                default:
                    var said = ErrorText(set.Answer.Body);
                    log.Add($"[tailscale] setting serve-config answered {(int)set.Answer.Status}: {Clip(OneLine(said))}");
                    return (false, $"Tailscale didn't turn Funnel on. Tailscale said: {FirstLine(said)}");
            }
        }
    }

    /// <summary>
    /// Funnel's settings with Issun's route added, as
    /// <c>tailscale funnel --bg --https=443 localhost:&lt;port&gt;</c> adds it
    /// (cmd/tailscale/cli/serve_v2.go, v1.106.7): HTTPS on 443, the whole
    /// address to http://localhost:&lt;port&gt;, and the address public.
    /// Everything else in the settings stays as it was.
    /// </summary>
    internal static JsonObject WithFunnel(string json, string dnsName, int port)
    {
        var root = string.IsNullOrWhiteSpace(json) ? null : JsonNode.Parse(json);
        if (root is not null and not JsonObject)
            throw new JsonException("expected a JSON object");
        var config = (JsonObject?)root ?? [];
        var hostPort = $"{dnsName.TrimEnd('.')}:443";

        var port443 = Child(Child(config, "TCP"), "443");
        if (port443["TCPForward"] is JsonValue forward && forward.TryGetValue<string>(out var target) && target.Length > 0)
            throw new PortTakenException(target);
        port443["HTTPS"] = true;

        var site = Child(Child(config, "Web"), hostPort);
        Child(site, "Handlers")["/"] = new JsonObject { ["Proxy"] = $"http://localhost:{Num(port)}" };
        Child(config, "AllowFunnel")[hostPort] = true;
        return config;
    }

    private static JsonObject Child(JsonObject parent, string name)
    {
        if (parent[name] is JsonObject child)
            return child;
        child = [];
        parent[name] = child;
        return child;
    }

    private sealed class PortTakenException(string target) : Exception
    {
        public string Target { get; } = target;
    }

    /// <summary>tailcfg.QueryFeatureResponse; null when <paramref name="json"/> isn't one.</summary>
    internal static (bool Complete, string Text, string? Link)? ParseFeature(string json)
    {
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(json);
        }
        catch (JsonException)
        {
            return null;
        }
        using var _ = doc;
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
            return null;
        var complete = root.TryGetProperty("Complete", out var c) && c.ValueKind == JsonValueKind.True;
        var text = root.TryGetProperty("Text", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString()!.Trim() : "";
        var link = root.TryGetProperty("URL", out var u) && u.ValueKind == JsonValueKind.String && u.GetString() is { Length: > 0 } url ? url : null;
        return (complete, text, link);
    }

    /// <summary>tailscaled's errors are either plain text or {"error": "..."}.</summary>
    private static string ErrorText(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.ValueKind == JsonValueKind.Object
                && doc.RootElement.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.String)
                return error.GetString()!;
        }
        catch (JsonException)
        {
        }
        return body;
    }

    /// <summary>Run unattended is a Windows setting. The Linux app never offers it.</summary>
    public Task<(bool Ok, string Output)> EnableUnattendedAsync(CancellationToken ct)
    {
        Say($"[tailscale] not turning on Run unattended: Linux doesn't have it");
        return Task.FromResult((false, "Run unattended is a Windows setting."));
    }

    /// <summary>
    /// A Flatpak can't install system software. The Linux app opens Tailscale's
    /// download page instead, and this answers as a PC without winget does,
    /// which sends the window there too.
    /// </summary>
    public Task<TailscaleInstallResult> InstallAsync(CancellationToken ct)
    {
        Say($"[tailscale] not installing: the Linux app installs from Tailscale's download page");
        return Task.FromResult(new TailscaleInstallResult(false, true, ""));
    }

    public void Dispose() => _http.Dispose();

    // ───────────────────────────── The socket ─────────────────────────────

    private sealed record Answer(HttpStatusCode Status, string Body, string? ETag);

    /// <param name="Failure">What to show when tailscaled couldn't be asked at all.</param>
    private sealed record Asked(Answer? Answer, string? Failure);

    private async Task<Asked> AskAsync(HttpMethod method, string path, string what, List<LogText> log, CancellationToken ct,
        string? body = null, string? ifMatch = null)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(ProbeTimeout);
        try
        {
            using var request = new HttpRequestMessage(method, path);
            if (body is not null)
                request.Content = new StringContent(body, Encoding.UTF8, "application/json");
            if (ifMatch is not null)
                request.Headers.TryAddWithoutValidation("If-Match", ifMatch);
            using var response = await _http.SendAsync(request, timeout.Token).ConfigureAwait(false);
            var text = await response.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false);
            var etag = response.Headers.TryGetValues("Etag", out var values) ? values.FirstOrDefault() : null;
            return new Asked(new Answer(response.StatusCode, text, etag), null);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            log.Add($"[tailscale] {what:public} timed out after {ProbeTimeout.TotalSeconds} s");
            return new Asked(null, "Tailscale didn't answer within 5 seconds. " + QuitAndStartAgain);
        }
        catch (HttpRequestException ex) when (ex.InnerException is SocketException socket)
        {
            log.Add($"[tailscale] couldn't connect to tailscaled for {what:public}: {socket.SocketErrorCode}: {socket:message}");
            return socket.SocketErrorCode switch
            {
                // A stopped tailscaled leaves its socket behind, and the socket refuses.
                SocketError.ConnectionRefused or SocketError.AddressNotAvailable => new Asked(null, NotRunningDetail),
                SocketError.AccessDenied => new Asked(null, $"Issun isn't allowed to connect to Tailscale. Tailscale said: {socket.Message}"),
                _ => new Asked(null, $"Tailscale reported a problem: {socket.Message}"),
            };
        }
        catch (HttpRequestException ex)
        {
            log.Add($"[tailscale] {what:public} failed: {ex:message}");
            return new Asked(null, $"Tailscale reported a problem: {ex.Message}");
        }
    }

    private async ValueTask<Stream> ConnectAsync(SocketsHttpConnectionContext context, CancellationToken ct)
    {
        var path = _locate() ?? SocketPaths[0];
        var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        try
        {
            await socket.ConnectAsync(new UnixDomainSocketEndPoint(path), ct).ConfigureAwait(false);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }
}
