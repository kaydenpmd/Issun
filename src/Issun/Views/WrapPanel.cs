using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace Issun.Views;

/// <summary>
/// WPF's WrapPanel, horizontal only, which WinUI doesn't have: children left
/// to right, and onto the next line when the next one doesn't fit. For a row
/// of buttons that is wider than its card at a large text size, where a
/// horizontal StackPanel cut the last button off (text size 225%, the
/// guidelines check of Dec 27, 2026). Each child gets its line's whole
/// height, as in a horizontal StackPanel, so a line of text can center itself
/// beside a button.
/// </summary>
public sealed partial class WrapPanel : Panel
{
    /// <summary>The gap between two children on a line, as StackPanel's Spacing. Set once, in XAML.</summary>
    public double HorizontalSpacing { get; set; }

    /// <summary>The gap between two lines. Set once, in XAML.</summary>
    public double VerticalSpacing { get; set; }

    protected override Size MeasureOverride(Size available)
    {
        foreach (var child in Children)
            child.Measure(new Size(available.Width, double.PositiveInfinity));
        return Lay(available.Width, arrange: false);
    }

    protected override Size ArrangeOverride(Size final)
    {
        Lay(final.Width, arrange: true);
        return final;
    }

    /// <summary>Breaks the children into lines for a width, places them if asked, and returns the size they take.</summary>
    private Size Lay(double width, bool arrange)
    {
        var line = new List<UIElement>();
        double x = 0, y = 0, lineHeight = 0, widest = 0, height = 0;
        foreach (var child in Children)
        {
            var size = child.DesiredSize;
            // A child without width, which is a collapsed one or a line of
            // text that is empty, takes no room and no gap.
            if (size.Width == 0)
            {
                if (arrange)
                    child.Arrange(new Rect(0, 0, 0, 0));
                continue;
            }
            if (line.Count > 0 && x + HorizontalSpacing + size.Width > width)
                EndLine();
            x += (line.Count > 0 ? HorizontalSpacing : 0) + size.Width;
            line.Add(child);
            lineHeight = Math.Max(lineHeight, size.Height);
            widest = Math.Max(widest, x);
            height = y + lineHeight;
        }
        EndLine();
        return new Size(widest, height);

        void EndLine()
        {
            if (arrange)
            {
                double left = 0;
                foreach (var placed in line)
                {
                    placed.Arrange(new Rect(left, y, placed.DesiredSize.Width, lineHeight));
                    left += placed.DesiredSize.Width + HorizontalSpacing;
                }
            }
            line.Clear();
            y += lineHeight + VerticalSpacing;
            x = 0;
            lineHeight = 0;
        }
    }
}
