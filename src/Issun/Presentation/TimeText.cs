using System.Globalization;
using Issun.Core;

namespace Issun.Presentation;

/// <summary>
/// Durations and moments as the window writes them. Durations are in invariant
/// culture. Moments are in the user's own formats for times and dates.
/// </summary>
public static class TimeText
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>"12s ago", "4m ago", "2h 5m ago". Seconds are kept up to 90 so a healthy 30 s heartbeat reads as seconds.</summary>
    public static string Ago(double seconds)
    {
        if (!double.IsFinite(seconds) || seconds < 1)
            return "just now";
        var total = (long)Math.Floor(seconds);
        if (total < 90)
            return string.Format(Inv, "{0}s ago", total);
        if (total < 3600)
            return string.Format(Inv, "{0}m ago", total / 60);
        return string.Format(Inv, "{0}h {1}m ago", total / 3600, total % 3600 / 60);
    }

    /// <summary>
    /// A past moment in local time, in the user's short time and month and day
    /// formats: "9:14 PM" today and "September 20, 9:14 PM" otherwise, in
    /// English (United States).
    /// </summary>
    public static string Moment(double unixSeconds, DateTime nowLocal)
    {
        var at = UnixTime.ToLocal(unixSeconds);
        var culture = CultureInfo.CurrentCulture;
        var time = at.ToString("t", culture);
        return at.Date == nowLocal.Date ? time : at.ToString("M", culture) + ", " + time;
    }
}
