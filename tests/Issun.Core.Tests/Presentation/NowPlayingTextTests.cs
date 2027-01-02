using Issun.Presentation;

namespace Issun.Core.Tests.Presentation;

public class NowPlayingTextTests
{
    [Theory]
    [InlineData(0, "Connected")]
    [InlineData(1, "Connected")]
    [InlineData(2, "Connected to 2 devices")]
    [InlineData(12, "Connected to 12 devices")]
    public void Status_counts_the_sources_only_when_there_are_several(int sources, string expected) =>
        Assert.Equal(expected, NowPlayingText.Connected(sources));
}
