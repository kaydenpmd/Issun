using Issun.Presentation;

namespace Issun.Core.Tests.Presentation;

public class AnimationLengthTests
{
    /// <summary>ControlNormalAnimationDuration and ControlFasterAnimationDuration, as WinUI 2.6.5's generic.xaml has them.</summary>
    [Theory]
    [InlineData("00:00:00.250", 250)]
    [InlineData("00:00:00.083", 83)]
    public void WinUIs_lengths_are_read(string resource, int milliseconds) =>
        Assert.Equal(TimeSpan.FromMilliseconds(milliseconds), AnimationLength.Read(resource));

    [Theory]
    [InlineData(null)]
    [InlineData("Forever")]
    [InlineData(250)]
    public void Anything_else_isnt_a_length(object? resource) => Assert.Null(AnimationLength.Read(resource));
}
