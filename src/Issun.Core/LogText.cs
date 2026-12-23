using System.ComponentModel;
using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;

namespace Issun.Core;

/// <summary>
/// A line for the log, built twice from one interpolated string: in full for
/// the log on this computer, and without the private values for the copy that
/// goes to the developer.
///
/// A value is private unless the code says it isn't, as in Apple's own
/// logging. The words in the code are public, and so are numbers, dates, true
/// and false, and enums. <c>{state:public}</c> lets a text through. Use it only
/// for a text the code or the system made, never for one a person typed, a
/// file's place, an address, a song, or anything from another device or the
/// internet. <c>{id:private}</c> hides a number. A LogText inside another
/// keeps its own private values, and an empty value shows as empty.
///
/// <c>{ex:type}</c> is an error's type and message, <c>{ex:message}</c> the
/// message alone, and <c>{ex}</c> all of it. The shared copy has the type and
/// the number in place of the message, which may name any of those.
///
/// <see cref="Log.Write"/> takes nothing else, so a line that was already put
/// together as a string doesn't compile there. A choice between two lines is a
/// switch, because C# makes strings of the two sides of <c>?:</c>.
///
/// Nothing here is about Issun, so the owner's other C# apps can use this file
/// and its tests as they are.
/// </summary>
[InterpolatedStringHandler]
public sealed partial class LogText
{
    private const string Hidden = "<private>";
    private readonly StringBuilder _full, _shared;

    public LogText(int literalLength, int formattedCount)
    {
        var length = literalLength + 16 * formattedCount;
        _full = new StringBuilder(length);
        _shared = new StringBuilder(length);
    }

    /// <summary>For a line whose two texts are ready, such as one from another process. Without a shared text, it's private as a whole.</summary>
    public LogText(string full, string? shared)
    {
        _full = new StringBuilder(full);
        _shared = new StringBuilder(shared ?? Hidden);
    }

    public string Full => _full.ToString();

    public string Shared => _shared.ToString();

    public override string ToString() => Full;

    /// <summary>The parts as one line, each with its own private values.</summary>
    public static LogText Join(string separator, IEnumerable<LogText> parts)
    {
        var line = new LogText(0, 0);
        foreach (var part in parts)
        {
            if (line._full.Length > 0)
                line.AppendLiteral(separator);
            line.AppendFormatted(part);
        }
        return line;
    }

    public void AppendLiteral(string text)
    {
        _full.Append(text);
        _shared.Append(text);
    }

    public void AppendFormatted<T>(T value, string? format = null)
    {
        if (value is LogText line)
        {
            _full.Append(line._full);
            _shared.Append(line._shared);
            return;
        }
        if (value is Exception error)
        {
            _full.Append(format switch
            {
                "type" => $"{error.GetType().Name}: {error.Message}",
                "message" => error.Message,
                _ => error.ToString(),
            });
            AppendShared(error, withTrace: format is not ("type" or "message"));
            return;
        }
        var text = value is IFormattable formattable
            ? formattable.ToString(format is "public" or "private" ? null : format, CultureInfo.InvariantCulture)
            : value?.ToString();
        _full.Append(text);
        _shared.Append(string.IsNullOrEmpty(text) || format == "public" || (format != "private" && IsPublic(value)) ? text : Hidden);
    }

    // By type, because IFormattable has IPAddress and Guid too.
    private static bool IsPublic<T>(T value) => value is bool or Enum
        or int or uint or long or ulong or short or ushort or byte or sbyte or double or float or decimal or BigInteger
        or DateTime or DateTimeOffset or DateOnly or TimeOnly or TimeSpan;

    private void AppendShared(Exception error, bool withTrace)
    {
        for (var e = error; e is not null; e = e.InnerException)
        {
            var number = e is Win32Exception w ? w.NativeErrorCode.ToString(CultureInfo.InvariantCulture) : $"0x{e.HResult:X8}";
            _shared.Append(e == error ? "" : ", from ").Append(e.GetType().Name).Append(' ').Append(number);
            if (withTrace)
                _shared.AppendLine().Append(Trace(e));
        }
    }

    /// <summary>Where an error happened, without the folders of the computer that built the app.</summary>
    public static string Trace(Exception error) => SourceFolder().Replace(error.StackTrace ?? "", " in ").Trim();

    [GeneratedRegex(@" in .*[\\/]")]
    private static partial Regex SourceFolder();
}
