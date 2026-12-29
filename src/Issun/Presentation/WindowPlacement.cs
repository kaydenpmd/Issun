namespace Issun.Presentation;

/// <summary>
/// Where a window was left, to open it there again: its outside's top-left
/// corner in screen pixels, its inside's size in view pixels, which keeps the
/// content's size when the display's scale changes, and whether it was
/// maximized.
/// </summary>
public sealed record WindowPlacement(int X, int Y, double Width, double Height, bool Maximized = false)
{
    /// <summary>A window's outside in pixels: its inside in view pixels at a scale, and Windows' frame around it.</summary>
    public static (int Width, int Height) Outside(double width, double height, uint dpi, int frameWidth, int frameHeight) =>
        ((int)Math.Round(width * dpi / 96.0) + frameWidth, (int)Math.Round(height * dpi / 96.0) + frameHeight);

    /// <summary>
    /// The place nearest to (x, y) where a window of that outside is all
    /// within an area. A window larger than the area is made as small as the
    /// area first.
    /// </summary>
    public static (int X, int Y, int Width, int Height) Into(
        int x, int y, int width, int height, int areaX, int areaY, int areaWidth, int areaHeight)
    {
        width = Math.Min(width, areaWidth);
        height = Math.Min(height, areaHeight);
        return (Math.Clamp(x, areaX, areaX + areaWidth - width), Math.Clamp(y, areaY, areaY + areaHeight - height), width, height);
    }
}
