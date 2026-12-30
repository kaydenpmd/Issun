using System.IO;
using System.Net.Http;
using Issun.Core;

namespace Issun.Artwork;

/// <summary>
/// Fetches cover art for the now-playing card, off the UI thread, and
/// caches it. A WinUI image belongs to the thread that made it, so this
/// returns the bytes, and the view model decodes them at the card's size.
///
/// The URL is whatever Discord was given: an Apple CDN address from the
/// store-ID lookup, or &lt;public base&gt;/art/&lt;hash&gt;.jpg for a JPEG the phone
/// uploaded. The phone sends that JPEG once per track and the heartbeat repeats
/// the same URL every 30 s, so without a cache the window would re-download the
/// same cover on every check-in.
///
/// A cover that fails is logged and left alone for a minute, while the card
/// shows its placeholder. After that it's asked for again, if it's still the
/// song's. Retrying on every refresh would turn one unreachable image into a
/// line in the log four times a second.
/// </summary>
public sealed class CoverLoader
{
    private const int Capacity = 24;
    private static readonly TimeSpan RetryFailuresAfter = TimeSpan.FromSeconds(60);

    private readonly IClock _clock;
    private readonly HttpClient _http;
    private readonly object _gate = new();
    private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);
    private readonly LinkedList<string> _order = new();

    private sealed record Entry(Task<byte[]?> Load, LinkedListNode<string> Node)
    {
        public double? FailedAt { get; set; }
    }

    /// <param name="timeLimit">How long a whole cover may take. Only the tests set one.</param>
    public CoverLoader(IClock? clock = null, TimeSpan? timeLimit = null)
    {
        _clock = clock ?? SystemClock.Instance;
        _http = new HttpClient { Timeout = timeLimit ?? TimeSpan.FromSeconds(15) };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd($"Issun/{IssunInfo.Version}");
    }

    /// <summary>The cover's bytes; null when it could not be had. Never throws.</summary>
    public Task<byte[]?> LoadAsync(string url)
    {
        lock (_gate)
        {
            if (_entries.TryGetValue(url, out var existing))
            {
                if (!IsDue(existing))
                {
                    _order.Remove(existing.Node);
                    _order.AddFirst(existing.Node);
                    return existing.Load;
                }
                _order.Remove(existing.Node);
                _entries.Remove(url);
            }

            var node = _order.AddFirst(url);
            var entry = new Entry(Task.Run(async () =>
            {
                var bytes = await FetchAsync(url);
                if (bytes is null)
                    Failed(url);
                return bytes;
            }), node);
            _entries[url] = entry;

            while (_order.Count > Capacity)
            {
                var oldest = _order.Last!.Value;
                _order.RemoveLast();
                _entries.Remove(oldest);
            }
            return entry.Load;
        }
    }

    /// <summary>Counts a cover as failed. The view model says so of bytes that aren't a picture.</summary>
    public void Failed(string url)
    {
        lock (_gate)
        {
            if (_entries.TryGetValue(url, out var entry))
                entry.FailedAt ??= _clock.Now;
        }
    }

    /// <summary>Whether this cover failed, a minute ago or more, so that a song that still shows it asks again.</summary>
    public bool ShouldRetry(string? url)
    {
        lock (_gate)
            return url is not null && _entries.TryGetValue(url, out var entry) && IsDue(entry);
    }

    private bool IsDue(Entry entry) =>
        entry.FailedAt is { } failed && _clock.Now - failed >= RetryFailuresAfter.TotalSeconds;

    private async Task<byte[]?> FetchAsync(string url)
    {
        try
        {
            return await ReadAsync(url);
        }
        catch (Exception ex)
        {
            Log.Write($"[ui] cover art didn't load from {Describe(url)}: {ex.GetType().Name}: {ex.Message}");
            return null;
        }
    }

    private async Task<byte[]?> ReadAsync(string url)
    {
        // Checked before Uri parsing, which refuses anything over 65,519
        // characters, and a base64 cover is several times that.
        if (url.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
        {
            // Only the demo produces these; the real host never does.
            var comma = url.IndexOf(',');
            if (comma < 0 || !url[..comma].EndsWith(";base64", StringComparison.OrdinalIgnoreCase))
            {
                Log.Write("[ui] cover art data URL isn't base64");
                return null;
            }
            return Convert.FromBase64String(url[(comma + 1)..]);
        }

        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
        {
            Log.Write($"[ui] cover art URL isn't an http(s) address: {Describe(url)}");
            return null;
        }

        // Waits for the whole cover. HttpClient's time limit ends with this
        // call, so a wait for the headers alone would leave the rest without one.
        using var response = await _http.GetAsync(uri);
        if (!response.IsSuccessStatusCode)
        {
            Log.Write($"[ui] cover art didn't load from {Describe(url)}: HTTP {(int)response.StatusCode}");
            return null;
        }
        return await response.Content.ReadAsByteArrayAsync();
    }

    /// <summary>The URL for a log line: never a data URL's payload, never a query string.</summary>
    private static string Describe(string url)
    {
        if (url.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            return "an inline image";
        return Uri.TryCreate(url, UriKind.Absolute, out var uri)
            ? uri.GetLeftPart(UriPartial.Path)
            : url.Length > 80 ? url[..80] + "…" : url;
    }
}
