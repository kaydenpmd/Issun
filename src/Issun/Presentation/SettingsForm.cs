using System.Globalization;
using Issun.Core;

namespace Issun.Presentation;

/// <summary>
/// The settings the window lets a person edit, as the text they typed. Only
/// these fields, because the key and the public address have their own controls in
/// Connect your relay, and building a Settings from a stale copy of either
/// would quietly undo a change made there since the form loaded. (The public
/// address had a field here, under Advanced, until Nov 12, 2026. The owner had
/// it removed once the endpoint field did the same.)
/// </summary>
public sealed record SettingsFields
{
    public bool PublicRead { get; init; }
    public string Port { get; init; } = "8787";

    public static SettingsFields From(Settings s) => new()
    {
        PublicRead = s.PublicRead,
        Port = s.Port.ToString(CultureInfo.InvariantCulture),
    };
}

public sealed record SettingsValidation(Settings? Settings, IReadOnlyList<string> Errors)
{
    public bool Ok => Settings is not null;
}

public static class SettingsForm
{
    /// <summary>
    /// Checks the typed fields and, when all are valid, lays them over
    /// <paramref name="current"/>, the host's settings at the moment of
    /// applying, so everything the form doesn't edit is kept as it
    /// is now rather than as it was when the form loaded.
    /// </summary>
    public static SettingsValidation Validate(SettingsFields f, Settings current)
    {
        var errors = new List<string>();

        if (!int.TryParse(f.Port.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var port) || port is < 1 or > 65535)
            errors.Add("The port must be a whole number from 1 through 65535.");

        if (errors.Count > 0)
            return new(null, errors);

        return new(current with
        {
            PublicRead = f.PublicRead,
            Port = port,
        }, errors);
    }

    /// <summary>Whether the typed fields describe something other than <paramref name="s"/>.</summary>
    public static bool Differs(SettingsFields f, Settings s)
    {
        var validated = Validate(f, s);
        // Anything that doesn't validate is an edit in progress by definition.
        return validated.Settings is not { } parsed || parsed != s;
    }
}
