using Issun.Presentation;

namespace Issun.Core.Tests.Presentation;

public class NowPlayingTextTests
{
    [Theory]
    [InlineData("Ammy", "iPhone", "Connected to Ammy on iPhone")]
    [InlineData("Ammy", null, "Connected to Ammy")]
    [InlineData(null, "iPhone", "Connected to iPhone")]
    [InlineData(null, null, null)]
    [InlineData("  ", "", null)]
    public void Who_is_connected_is_as_much_as_the_source_says(string? name, string? device, string? expected) =>
        Assert.Equal(expected, NowPlayingText.ConnectedTo(name, device));
}
