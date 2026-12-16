using System.Globalization;
using Issun.Core;

namespace Issun.Presentation;

/// <summary>
/// Moments as Issun writes them, in the user's own formats for times and dates.
/// </summary>
public static class TimeText
{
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
