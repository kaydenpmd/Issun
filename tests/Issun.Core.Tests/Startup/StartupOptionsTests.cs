using Issun.Startup;

namespace Issun.Core.Tests.Startup;

public class StartupOptionsTests
{
    /// <summary>Without the file name it's still a picture, which never runs the real host and never opens a window.</summary>
    [Theory]
    [InlineData("--screenshot")]
    [InlineData("--screenshot --theme dark")]
    public void A_picture_without_a_file_name_doesnt_start_Issun(string line)
    {
        var options = StartupOptions.Parse(line.Split(' '));

        Assert.Equal("", options.ScreenshotPath);
        Assert.True(options.UsesDemoHost);
        Assert.Equal(["--screenshot needs a value"], options.Problems);
    }

    [Fact]
    public void An_ordinary_start_isnt_a_picture()
    {
        var options = StartupOptions.Parse(["--background"]);

        Assert.Null(options.ScreenshotPath);
        Assert.False(options.UsesDemoHost);
        Assert.Empty(options.Problems);
    }
}
