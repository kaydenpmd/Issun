using System.Net;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace Issun.Core.Tests;

/// <summary>
/// Two checks on every test, set up before the first one runs. No test can
/// send a log to logs.kaydenpmd.net: an outbox that isn't given a receiver has
/// one here that ends the run. And no line that any test makes the code write
/// may have a private value in the copy for the developer. The values are the
/// ones the tests' own data has, and anything shaped like an address, a link,
/// a folder of a person or a Discord ID.
/// </summary>
internal static partial class NothingLeaves
{
    // Songs, people and tailnets in the tests' data, as they'd be in a line.
    private static readonly string[] Values =
    [
        "Kendrick", "Not Like Us", "GNX", "Wiz Khalifa", "Black and Yellow", "Beyonc", "Bedroom Band", "Some Years",
        "Example Person", "example-tailnet", "user@example.com", "mypc", Environment.MachineName,
    ];

    [GeneratedRegex(@"(?<![\d.])(?!127\.0\.0\.1|0\.0\.0\.0)(\d{1,3}\.){3}\d{1,3}(?![\d.])|fd7a:|https?://(?!localhost|127\.0\.0\.1)|\.ts\.net|[\\/](Users|home)[\\/]|(?<![\d.])\d{17,20}(?![\d.])")]
    private static partial Regex Shapes();

    [ModuleInitializer]
    internal static void Watch()
    {
        LogOutbox.DefaultHandler = () => new NoReceiver();
        Log.Written += entry =>
        {
            var found = Values.FirstOrDefault(v => entry.Shared.Contains(v, StringComparison.OrdinalIgnoreCase))
                ?? (Shapes().Match(entry.Shared) is { Success: true } shape ? shape.Value : null);
            if (found is not null)
                Environment.FailFast($"A line's copy for the developer has \"{found}\" in it: {entry.Shared}");
        };
    }

    private sealed class NoReceiver : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Environment.FailFast($"A test tried to send a log to {request.RequestUri}.");
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadRequest));
        }
    }
}
