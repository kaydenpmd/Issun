using System.Globalization;
using System.Net;
using System.Net.Sockets;

namespace Issun.Core.Tests;

public class LogTextTests
{
    private static void Check(LogText line, string full, string shared)
    {
        Assert.Equal(full, line.Full);
        Assert.Equal(shared, line.Shared);
    }

    [Fact]
    public void Text_is_private_unless_the_code_says_it_isnt()
    {
        string title = "Some Years", state = "Running";
        Check($"[rpc] {title}", "[rpc] Some Years", "[rpc] <private>");
        Check($"[tailscale] backend state {state:public}", "[tailscale] backend state Running", "[tailscale] backend state Running");
        Check($"{state:pubilc}", "Running", "<private>");   // a mistyped word stays private
    }

    [Fact]
    public void Numbers_dates_flags_and_enums_are_public()
    {
        var at = new DateTime(2026, 12, 23, 1, 15, 12);
        Check($"{8787} {1.5:0.00} {true} {SocketError.ConnectionRefused} {at:HH:mm} {TimeSpan.FromSeconds(90)}",
            "8787 1.50 True ConnectionRefused 01:15 00:01:30", "8787 1.50 True ConnectionRefused 01:15 00:01:30");
        Check($"store id {1440857781L:private}", "store id 1440857781", "store id <private>");
    }

    [Fact]
    public void An_address_is_private_although_it_formats_like_a_number()
    {
        Check($"{IPAddress.Loopback} {Guid.Empty}", "127.0.0.1 00000000-0000-0000-0000-000000000000", "<private> <private>");
        Check($"{new Uri("https://example-tailnet.ts.net/")}", "https://example-tailnet.ts.net/", "<private>");
    }

    [Fact]
    public void A_line_inside_a_line_keeps_its_own_private_values()
    {
        string title = "Some Years";
        LogText inner = $"no artwork for {title} after {3} tries";
        Check($"[art] {inner}", "[art] no artwork for Some Years after 3 tries", "[art] no artwork for <private> after 3 tries");
        Check($"[art] {inner:public}", "[art] no artwork for Some Years after 3 tries", "[art] no artwork for <private> after 3 tries");
        Check(new LogText("[ui] from the app", null), "[ui] from the app", "<private>");
        Check(LogText.Join("; ", [inner, $"gave up"]), "no artwork for Some Years after 3 tries; gave up", "no artwork for <private> after 3 tries; gave up");
    }

    [Fact]
    public void An_empty_value_shows_as_empty()
    {
        var none = "";
        Check($"[art] store_id={none}, link={(string?)null}", "[art] store_id=, link=", "[art] store_id=, link=");
    }

    [Fact]
    public void Numbers_read_the_same_in_every_language()
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            Check($"{1234.5}", "1234.5", "1234.5");
        }
        finally { CultureInfo.CurrentCulture = before; }
    }

    [Fact]
    public void An_errors_message_stays_here_and_its_type_and_number_dont()
    {
        const string File = @"C:\Users\someone\settings.json";
        var inUse = new IOException("in use: " + File, unchecked((int)0x80070020));
        Check($"[config] could not write it: {inUse:message}",
            "[config] could not write it: in use: " + File, "[config] could not write it: IOException 0x80070020");
        Check($"[config] could not write it: {inUse:type}",
            "[config] could not write it: IOException: in use: " + File, "[config] could not write it: IOException 0x80070020");

        // The system's own number: 10061 on Windows, 111 on Linux and 61 on the Mac.
        var socket = new SocketException((int)SocketError.ConnectionRefused);
        Exception refused = new HttpRequestException("example.com refused", socket);
        LogText line = $"{refused:message}";
        Assert.Equal("example.com refused", line.Full);
        Assert.Matches($"^HttpRequestException 0x[0-9A-F]{{8}}, from SocketException {socket.NativeErrorCode}$", line.Shared);
    }

    [Fact]
    public void A_whole_error_says_where_it_happened_without_the_build_folder()
    {
        LogText line;
        try { throw new InvalidOperationException("secret"); }
        catch (Exception ex) { line = $"[http] {ex}"; }

        Assert.StartsWith("[http] System.InvalidOperationException: secret", line.Full);
        Assert.StartsWith("[http] InvalidOperationException 0x80131509" + Environment.NewLine + "at Issun.Core.Tests.LogTextTests.", line.Shared);
        Assert.Matches(@" in LogTextTests\.cs:line \d+$", line.Shared);
        Assert.DoesNotContain("secret", line.Shared);
        Assert.DoesNotContain(@"\", line.Shared);
    }
}
