using System.Net;
using Issun.Core.Platform;

namespace Issun.Core.Tests.Platform;

public class DeviceNameTests
{
    private const string AskMac = "--get ComputerName";
    private const string AskLinux = "call --system --dest org.freedesktop.hostname1 --object-path /org/freedesktop/hostname1 "
        + "--method org.freedesktop.DBus.Properties.Get org.freedesktop.hostname1 PrettyHostname";

    private static string FromSettings(string name) =>
        OperatingSystem.IsWindows() ? Dns.GetHostName() : name;

    [Fact]
    public async Task It_is_the_name_in_the_systems_own_settings()
    {
        var runner = new FakeRunner().Answer(AskMac, "Example’s Computer\n").Answer(AskLinux, "(<'Example’s Computer'>,)\n");

        Assert.Equal(FromSettings("Example’s Computer"), await new DeviceName(runner).ReadAsync(default));
    }

    [Fact]
    public async Task It_is_the_host_name_where_the_settings_have_none()
    {
        var runner = new FakeRunner().Answer(AskMac, "\n").Answer(AskLinux, "(<''>,)\n");

        Assert.Equal(Dns.GetHostName(), await new DeviceName(runner).ReadAsync(default));
    }

    [Fact]
    public async Task A_failure_leaves_the_host_name_and_one_line_in_the_log()
    {
        var failed = new ProcessResult(true, 1, "", "ComputerName: not set\n", false);
        var name = new DeviceName(new FakeRunner().Answer(AskMac, failed).Answer(AskLinux, failed));
        using var log = Log.Capture();

        Assert.Equal(Dns.GetHostName(), await name.ReadAsync(default));
        Assert.Equal(Dns.GetHostName(), await name.ReadAsync(default));

        if (OperatingSystem.IsWindows())
            Assert.Empty(log.Lines);
        else
            Assert.EndsWith("ComputerName: not set", Assert.Single(log.Lines));
    }

    /// <summary>The system's own command, where there is one. It may have no name for a computer in CI.</summary>
    [Fact]
    public async Task This_computer_has_a_name() =>
        Assert.NotEqual("", await new DeviceName(ProcessRunner.Instance).ReadAsync(default));

    // What GLib 2.80.0 printed for each name on Dec 30, 2026. It didn't know the last emoji.
    [Theory]
    [InlineData("(<'Example’s PC'>,)\n", "Example’s PC")]
    [InlineData("(<\"Example's PC\">,)\n", "Example's PC")]
    [InlineData("(<'say \"hi\" \\\\ there'>,)\n", "say \"hi\" \\ there")]
    [InlineData("(<\"both ' and \\\"\">,)\n", "both ' and \"")]
    [InlineData("(<'👩\\u200d💻'>,)\n", "👩\u200d💻")]
    [InlineData("(<'\\U0001faea'>,)\n", "\U0001faea")]
    [InlineData("(<''>,)\n", "")]
    [InlineData("", "")]
    public void Gdbus_answer_reads_back(string answer, string name) =>
        Assert.Equal(name, DeviceName.FromGdbus(answer));
}
