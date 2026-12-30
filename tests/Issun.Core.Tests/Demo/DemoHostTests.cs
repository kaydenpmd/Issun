using Issun.Core.Demo;

namespace Issun.Core.Tests.Demo;

public class DemoHostTests
{
    [Fact]
    public async Task The_check_in_history_has_one_line_end_after_each_line()
    {
        await using var host = new DemoHost();

        var lines = host.UptimeSummary().Split(Environment.NewLine);

        Assert.Equal(["relay starts            : 14", "silences detected live  : 9", "gaps including downtime : 3", ""], lines[..4]);
        Assert.DoesNotContain(lines, line => line.Contains('\r') || line.Contains('\n'));
    }
}
