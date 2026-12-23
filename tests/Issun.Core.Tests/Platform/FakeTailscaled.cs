#if !WINDOWS
using System.Net.Sockets;
using System.Text;

namespace Issun.Core.Tests.Platform;

/// <summary>
/// Plays tailscaled's side of its socket, in a test's own temporary folder, so
/// no test ever talks to a real tailscaled. One request a connection, answered
/// by <see cref="Answer"/>, and every request is recorded.
/// </summary>
internal sealed class FakeTailscaled : IDisposable
{
    private readonly TempFolder _dir = new();
    private readonly Socket _listener;
    private readonly CancellationTokenSource _cts = new(TimeSpan.FromSeconds(30));

    public sealed record Request(string Method, string Target, Dictionary<string, string> Headers, string Body);

    public sealed record Reply(int Status, string Body = "", string? ETag = null);

    public FakeTailscaled(Func<Request, Reply> answer)
    {
        Answer = answer;
        Path = _dir.File("tailscaled.sock");
        _listener = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        _listener.Bind(new UnixDomainSocketEndPoint(Path));
        _listener.Listen(8);
        _ = Task.Run(ServeAsync);
    }

    public string Path { get; }

    public Func<Request, Reply> Answer { get; set; }

    public List<Request> Requests { get; } = [];

    private async Task ServeAsync()
    {
        try
        {
            while (true)
            {
                var client = await _listener.AcceptAsync(_cts.Token);
                _ = Task.Run(() => HandleAsync(client));
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or SocketException or ObjectDisposedException)
        {
        }
    }

    private async Task HandleAsync(Socket client)
    {
        using var _ = client;
        await using var stream = new NetworkStream(client);
        var head = new StringBuilder();
        var buffer = new byte[1];
        while (!head.ToString().EndsWith("\r\n\r\n", StringComparison.Ordinal))
        {
            if (await stream.ReadAsync(buffer, _cts.Token) == 0)
                return;
            head.Append((char)buffer[0]);
        }
        var lines = head.ToString().Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        var first = lines[0].Split(' ');
        var headers = lines.Skip(1)
            .Select(l => l.Split(':', 2))
            .ToDictionary(p => p[0].Trim(), p => p[1].Trim(), StringComparer.OrdinalIgnoreCase);
        var body = new byte[headers.TryGetValue("Content-Length", out var length) ? int.Parse(length) : 0];
        await stream.ReadExactlyAsync(body, _cts.Token);

        var request = new Request(first[0], first[1], headers, Encoding.UTF8.GetString(body));
        lock (Requests)
            Requests.Add(request);
        var reply = Answer(request);

        var content = Encoding.UTF8.GetBytes(reply.Body);
        var response = new StringBuilder($"HTTP/1.1 {reply.Status} Whatever\r\n");
        response.Append("Content-Type: application/json\r\n");
        if (reply.ETag is not null)
            response.Append($"Etag: {reply.ETag}\r\n");
        response.Append($"Content-Length: {content.Length}\r\nConnection: close\r\n\r\n");
        await stream.WriteAsync(Encoding.ASCII.GetBytes(response.ToString()), _cts.Token);
        await stream.WriteAsync(content, _cts.Token);
    }

    public void Dispose()
    {
        _cts.Cancel();
        _listener.Dispose();
        _dir.Dispose();
    }
}
#endif
