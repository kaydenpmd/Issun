using Issun.Presentation;

namespace Issun.Core.Tests.Presentation;

public class WindowPlacementTests
{
    // The main window's smallest inside, with the frame Windows 11 gives a
    // normal window's style at 100% and at 150% (AdjustWindowRectExForDpi).
    [Theory]
    [InlineData(96u, 16, 39, 536, 519)]
    [InlineData(144u, 22, 56, 802, 776)]
    public void The_outside_is_the_inside_at_the_scale_with_the_frame(uint dpi, int frameWidth, int frameHeight, int width, int height) =>
        Assert.Equal((width, height), WindowPlacement.Outside(520, 480, dpi, frameWidth, frameHeight));

    [Theory]
    // All in view: it stays.
    [InlineData(100, 100, 500, 400, 100, 100, 500, 400)]
    // Over the right and bottom edges: it moves back in.
    [InlineData(1700, 900, 500, 400, 1420, 632, 500, 400)]
    // Above and left of the area: it moves to the corner.
    [InlineData(-300, -50, 500, 400, 0, 0, 500, 400)]
    // Larger than the area: as large as the area.
    [InlineData(100, 100, 2000, 1200, 0, 0, 1920, 1032)]
    public void A_place_is_moved_only_as_far_as_the_area_asks(int x, int y, int width, int height, int toX, int toY, int toWidth, int toHeight) =>
        Assert.Equal((toX, toY, toWidth, toHeight), WindowPlacement.Into(x, y, width, height, 0, 0, 1920, 1032));

    [Fact]
    public void A_display_left_of_the_main_one_has_negative_places() =>
        Assert.Equal((-1920, 50, 500, 400), WindowPlacement.Into(-2500, 50, 500, 400, -1920, 0, 1920, 1080));
}
