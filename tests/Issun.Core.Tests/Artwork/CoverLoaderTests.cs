using System.Net;
using System.Net.Sockets;
using System.Text;
using Issun.Artwork;

namespace Issun.Core.Tests.Artwork;

/// <summary>Covers from a server of the test's own on a free port.</summary>
public class CoverLoaderTests
{
    private const string Refuses = "HTTP/1.1 503 Service Unavailable\r\nContent-Length: 0\r\nConnection: close\r\n\r\n";
    private const string StopsHalfway = "HTTP/1.1 200 OK\r\nContent-Length: 10\r\n\r\ncover";
    private const string Works = "HTTP/1.1 200 OK\r\nContent-Length: 5\r\nConnection: close\r\n\r\ncover";

    private readonly ManualClock _clock = new();
    private readonly CoverLoader _covers;

    public CoverLoaderTests() => _covers = new CoverLoader(_clock, timeLimit: TimeSpan.FromSeconds(2));

    private Task<byte[]?> Load(Server server) => _covers.LoadAsync(server.Url).WaitAsync(TimeSpan.FromSeconds(20));

    [Fact]
    public async Task A_cover_that_fails_is_asked_for_again_after_a_minute()
    {
        using var server = new Server(Refuses, StopsHalfway, Works);
        using var log = Log.Capture();

        Assert.Null(await Load(server));
        _clock.Advance(59);
        Assert.False(_covers.ShouldRetry(server.Url));
        Assert.Null(await Load(server));
        Assert.Equal(1, server.Requests);

        _clock.Advance(1);
        Assert.True(_covers.ShouldRetry(server.Url));
        Assert.Null(await Load(server));
        Assert.Equal(2, server.Requests);

        _clock.Advance(60);
        Assert.True(_covers.ShouldRetry(server.Url));
        Assert.Equal("cover"u8.ToArray(), await Load(server));
        Assert.Equal(3, server.Requests);

        _clock.Advance(60);
        Assert.False(_covers.ShouldRetry(server.Url));
        Assert.Collection(log.Lines,
            line => Assert.Equal($"[ui] cover art didn't load from {server.Url}: HTTP 503", line),
            line => Assert.StartsWith($"[ui] cover art didn't load from {server.Url}: TaskCanceledException", line));
    }

    [Fact]
    public async Task Bytes_that_arent_a_picture_count_as_a_failure()
    {
        using var server = new Server(Works, Works);
        Assert.NotNull(await Load(server));

        _covers.Failed(server.Url);

        _clock.Advance(60);
        Assert.True(_covers.ShouldRetry(server.Url));
        Assert.NotNull(await Load(server));
        Assert.Equal(2, server.Requests);
    }

    /// <summary>Gives each request the next of its answers, and then says nothing more on that connection.</summary>
    private sealed class Server : IDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly List<TcpClient> _connections = [];
        private int _requests;

        public Server(params string[] answers)
        {
            _listener.Start();
            _ = AnswerAsync(answers);
        }

        public string Url => $"http://{_listener.LocalEndpoint}/cover.jpg";

        public int Requests => Volatile.Read(ref _requests);

        private async Task AnswerAsync(string[] answers)
        {
            foreach (var answer in answers)
            {
                var connection = await _listener.AcceptTcpClientAsync();
                _connections.Add(connection);
                var stream = connection.GetStream();
                await stream.ReadAtLeastAsync(new byte[4096], 1);
                Interlocked.Increment(ref _requests);
                await stream.WriteAsync(Encoding.ASCII.GetBytes(answer));
            }
        }

        public void Dispose()
        {
            _listener.Dispose();
            _connections.ForEach(connection => connection.Dispose());
        }
    }
}
