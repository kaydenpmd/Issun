using System.Globalization;

namespace Issun.Presentation;

/// <summary>The length of one of WinUI's own animations, such as ControlNormalAnimationDuration.</summary>
public static class AnimationLength
{
    /// <summary>
    /// The length a resource holds, or null when it holds none. WinUI writes its
    /// lengths as text, such as "00:00:00.250" (WinUI 2.6.5's generic.xaml).
    /// </summary>
    public static TimeSpan? Read(object? resource) =>
        TimeSpan.TryParse(resource as string, CultureInfo.InvariantCulture, out var length) ? length : null;
}
