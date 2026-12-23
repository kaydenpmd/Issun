using System.Net;

namespace Issun.Core.Tests;

/// <summary>Stands in for logs.kaydenpmd.net.</summary>
internal sealed class StandInReceiver(string address) : HttpMessageHandler
{
    public HttpStatusCode Answer { get; set; } = HttpStatusCode.NoContent;

    /// <summary>Happens while a log is on its way.</summary>
    public Action Meanwhile { get; set; } = () => { };

    /// <summary>Happens once the log has come and nothing can stop its answer.</summary>
    public Action Afterwards { get; set; } = () => { };

    public string[] Log { get; private set; } = [];

    public long Bytes { get; private set; }

    /// <summary>One for each log that came.</summary>
    public SemaphoreSlim Came { get; } = new(0);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal(address, request.RequestUri!.ToString());
        Meanwhile();
        ct.ThrowIfCancellationRequested();
        Bytes = request.Content!.Headers.ContentLength!.Value;
        Log = (await request.Content.ReadAsStringAsync(ct)).Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        Came.Release();
        var answer = new HttpResponseMessage(Answer);
        // Told to stop, HttpClient drops an answer that hasn't been read. This one has.
        await answer.Content.LoadIntoBufferAsync(ct);
        Afterwards();
        return answer;
    }
}
