#if !WINDOWS
using System.Net.Sockets;
using System.Text.Json.Nodes;
using Issun.Core.Platform;
using static Issun.Core.Tests.Platform.TailscaleFixtures;
using Reply = Issun.Core.Tests.Platform.FakeTailscaled.Reply;
using Request = Issun.Core.Tests.Platform.FakeTailscaled.Request;

namespace Issun.Core.Tests.Platform;

/// <summary>
/// The Linux app's Tailscale, against <see cref="FakeTailscaled"/>. The port
/// numbers here are only data in Funnel's settings, and nothing binds them.
/// The text comes from TailscaleCli, which picks it for the system it runs on,
/// so the Mac's run of these tests checks the Mac's text, from the fields of
/// <see cref="TailscaleCliTests"/>. With Linux's alone, three tests failed on
/// the Mac in CI run 51274726813.
/// </summary>
public class TailscaleLocalApiTests
{
    private const string StatusPath = "/localapi/v0/status?peers=false";
    private const string ServeConfigPath = "/localapi/v0/serve-config";

    private static Func<Request, Reply> Tailscaled(string status, string serveConfig, string etag = "etag-1") => r =>
        (r.Method, r.Target) switch
        {
            ("GET", StatusPath) => new Reply(200, status),
            ("GET", ServeConfigPath) => new Reply(200, serveConfig, etag),
            _ => new Reply(404, "not found"),
        };

    private static TailscaleLocalApi Api(FakeTailscaled fake) => new(() => fake.Path);

    [Fact]
    public async Task The_captured_setup_is_ready()
    {
        using var fake = new FakeTailscaled(Tailscaled(StatusRunning, FunnelToIssun));
        using var api = Api(fake);

        var status = await api.ProbeAsync(8787, CancellationToken.None);

        Assert.Equal(new TailscaleStatus(true, true, DnsName, true, true, null), status);
    }

    [Fact]
    public async Task A_probe_only_reads_and_asks_as_tailscaleds_own_client_does()
    {
        using var fake = new FakeTailscaled(Tailscaled(StatusRunning, FunnelToIssun));
        using var api = Api(fake);

        await api.ProbeAsync(8787, CancellationToken.None);

        Assert.Equal([("GET", StatusPath), ("GET", ServeConfigPath)], fake.Requests.Select(r => (r.Method, r.Target)));
        Assert.All(fake.Requests, r => Assert.Equal("local-tailscaled.sock", r.Headers["Host"]));
        Assert.All(fake.Requests, r => Assert.False(r.Headers.ContainsKey("Origin") || r.Headers.ContainsKey("Referer")));
    }

    [Fact]
    public async Task No_socket_says_where_to_get_tailscale_and_asks_nothing()
    {
        using var api = new TailscaleLocalApi(() => null);

        var status = await api.ProbeAsync(8787, CancellationToken.None);

        Assert.False(status.Installed);
        Assert.Equal(TailscaleLocalApi.NotFoundDetail, status.Detail);
    }

    [Fact]
    public async Task A_socket_nobody_listens_on_is_a_stopped_tailscaled()
    {
        using var dir = new TempFolder();
        var path = dir.File("tailscaled.sock");
        using (var left = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified))
            left.Bind(new UnixDomainSocketEndPoint(path));
        using var api = new TailscaleLocalApi(() => path);

        var status = await api.ProbeAsync(8787, CancellationToken.None);

        Assert.True(status.Installed);
        Assert.False(status.Running);
        Assert.Equal(TailscaleCliTests.NotRunningDetail, status.Detail);
    }

    [Fact]
    public async Task Signed_out_says_how_to_sign_in()
    {
        using var fake = new FakeTailscaled(Tailscaled(StatusNeedsLogin, "null"));
        using var api = Api(fake);

        var status = await api.ProbeAsync(8787, CancellationToken.None);

        Assert.Equal(TailscaleCliTests.SignedOutDetail, status.Detail);
        Assert.Single(fake.Requests);
    }

    [Fact]
    public async Task Settings_that_were_never_made_read_as_funnel_off()
    {
        using var fake = new FakeTailscaled(Tailscaled(StatusRunning, "null"));
        using var api = Api(fake);

        var status = await api.ProbeAsync(8787, CancellationToken.None);

        Assert.False(status.FunnelOn);
        Assert.Equal("Funnel is off, so nothing outside your tailnet can reach Issun. Turn it on from Issun, "
                     + $"or run: {(OperatingSystem.IsLinux() ? "sudo " : "")}tailscale funnel --bg --https=443 localhost:8787", status.Detail);
    }

    [Fact]
    public async Task Turning_funnel_on_adds_issuns_route_to_the_settings_it_read()
    {
        using var fake = new FakeTailscaled(Tailscaled(StatusRunning, ServeOnly, etag: "abc"));
        fake.Answer = WithPost(fake.Answer, _ => new Reply(200));
        using var api = Api(fake);

        var (ok, output) = await api.EnableFunnelAsync(8787, CancellationToken.None);

        Assert.True(ok, output);
        var post = Assert.Single(fake.Requests, r => r.Method == "POST");
        Assert.Equal("abc", post.Headers["If-Match"]);
        var sent = JsonNode.Parse(post.Body)!;
        Assert.True((bool)sent["TCP"]!["443"]!["HTTPS"]!);
        Assert.Equal("http://localhost:8787", (string?)sent["Web"]![$"{DnsName}:443"]!["Handlers"]!["/"]!["Proxy"]);
        Assert.True((bool)sent["AllowFunnel"]![$"{DnsName}:443"]!);
    }

    [Fact]
    public void Other_routes_stay_as_they_were()
    {
        const string before = """{"TCP":{"8443":{"HTTPS":true}},"Web":{"other.example-tailnet.ts.net:8443":{"Handlers":{"/":{"Proxy":"http://127.0.0.1:3000"}}}}}""";

        var after = TailscaleLocalApi.WithFunnel(before, DnsName, 8787);

        Assert.Equal("http://127.0.0.1:3000", (string?)after["Web"]!["other.example-tailnet.ts.net:8443"]!["Handlers"]!["/"]!["Proxy"]);
        Assert.True((bool)after["TCP"]!["8443"]!["HTTPS"]!);
        Assert.Null(after["AllowFunnel"]!["other.example-tailnet.ts.net:8443"]);
    }

    [Fact]
    public async Task A_user_who_isnt_the_operator_gets_the_command_that_makes_them_one()
    {
        using var fake = new FakeTailscaled(Tailscaled(StatusRunning, FunnelOff));
        fake.Answer = WithPost(fake.Answer, _ => new Reply(403, "serve config denied\n"));
        using var api = Api(fake);

        var (ok, output) = await api.EnableFunnelAsync(8787, CancellationToken.None);

        Assert.False(ok);
        Assert.Equal(TailscaleLocalApi.OperatorDetail, output);
        Assert.Contains("sudo tailscale set --operator=$USER", output);
    }

    [Fact]
    public async Task Settings_changed_in_between_are_read_again_once()
    {
        using var fake = new FakeTailscaled(Tailscaled(StatusRunning, FunnelOff));
        var posts = 0;
        fake.Answer = WithPost(fake.Answer, _ => ++posts == 1 ? new Reply(412, "etag mismatch") : new Reply(200));
        using var api = Api(fake);

        var (ok, _) = await api.EnableFunnelAsync(8787, CancellationToken.None);

        Assert.True(ok);
        Assert.Equal(2, posts);
        Assert.Equal(2, fake.Requests.Count(r => r is { Method: "GET", Target: ServeConfigPath }));
    }

    [Fact]
    public async Task A_tailnet_without_funnel_gets_tailscales_link_and_nothing_changes()
    {
        using var fake = new FakeTailscaled(Tailscaled(StatusRunningWithoutFunnelCaps, FunnelOff));
        fake.Answer = WithPost(fake.Answer, r => r.Target == "/localapi/v0/query-feature?feature=funnel"
            ? new Reply(200, """{"Text":"Funnel is not enabled on your tailnet.\nTo enable, visit:","URL":"https://login.tailscale.com/f/funnel?node=example","ShouldWait":true}""")
            : new Reply(500, "unexpected"));
        using var api = Api(fake);

        var (ok, output) = await api.EnableFunnelAsync(8787, CancellationToken.None);

        Assert.False(ok);
        Assert.Contains("https://login.tailscale.com/f/funnel?node=example", output);
        Assert.EndsWith("Open the link, allow Funnel, then turn Funnel on again.", output);
        Assert.DoesNotContain(fake.Requests, r => r is { Method: "POST", Target: ServeConfigPath });
    }

    [Fact]
    public void Port_443_forwarded_elsewhere_isnt_taken_over()
    {
        const string before = """{"TCP":{"443":{"TCPForward":"127.0.0.1:22"}}}""";
        Assert.ThrowsAny<Exception>(() => TailscaleLocalApi.WithFunnel(before, DnsName, 8787));
    }

    private static Func<Request, Reply> WithPost(Func<Request, Reply> gets, Func<Request, Reply> posts) =>
        r => r.Method == "POST" ? posts(r) : gets(r);
}
#endif
