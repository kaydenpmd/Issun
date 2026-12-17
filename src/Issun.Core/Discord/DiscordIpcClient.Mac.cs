using System.Globalization;
using System.Net.Sockets;

namespace Issun.Core.Discord;

/// <summary>
/// Discord's sockets on the Mac: discord-ipc-0..9, socket files in a folder for
/// temporary files. Discord's own library for games, discord-rpc
/// (connection_unix.cpp), connects in the first of XDG_RUNTIME_DIR, TMPDIR, TMP
/// and TEMP that is set, else /tmp. On the Mac that's TMPDIR, a folder of the
/// person's own under /var/folders, and Issun's TMPDIR names the same folder,
/// because both start from the same login. Every folder on the list is looked
/// in, in case the two were started differently, such as Discord from a
/// Terminal window.
/// </summary>
public sealed partial class DiscordIpcClient
{
    private static readonly string[] FolderVariables = ["XDG_RUNTIME_DIR", "TMPDIR", "TMP", "TEMP"];

    private async Task<Stream> OpenPipeAsync(string path, CancellationToken ct)
    {
        var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(_connectTimeout);
        try
        {
            await socket.ConnectAsync(new UnixDomainSocketEndPoint(path), timeout.Token).ConfigureAwait(false);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            socket.Dispose();
            throw new TimeoutException(string.Create(CultureInfo.InvariantCulture,
                $"no connection within {_connectTimeout.TotalSeconds:0.#} s"));
        }
        catch (SocketException ex)
        {
            // Such as a socket file that nothing listens on any more, which a
            // Discord that crashed leaves behind. It refuses the connection.
            socket.Dispose();
            throw new IOException(ex.Message, ex);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    /// <summary>
    /// The sockets that exist, in order. Looking costs nothing, so a Discord
    /// that isn't running costs no timeouts. A prefix that's a full path, as
    /// the tests give, is the only place looked.
    /// </summary>
    private IEnumerable<string> CandidatePipeNames()
    {
        IEnumerable<string> folders = Path.IsPathRooted(_pipePrefix) ? [""] : DiscordFolders();
        foreach (var folder in folders)
        {
            for (var i = 0; i < PipeCount; i++)
            {
                var path = Path.Combine(folder, _pipePrefix + i.ToString(CultureInfo.InvariantCulture));
                if (File.Exists(path))
                    yield return path;
            }
        }
    }

    /// <summary>The folders Discord may have put its sockets in, in the order Discord picks one.</summary>
    internal static IReadOnlyList<string> DiscordFolders()
    {
        var folders = new List<string>();
        foreach (var variable in FolderVariables)
        {
            if (Environment.GetEnvironmentVariable(variable) is { Length: > 0 } folder)
                Add(folder);
        }
        Add("/tmp");
        return folders;

        void Add(string folder)
        {
            folder = Path.TrimEndingDirectorySeparator(folder);
            if (!folders.Contains(folder, StringComparer.Ordinal))
                folders.Add(folder);
        }
    }

    /// <summary>
    /// False once Discord's end of the socket has closed, which reads as ready
    /// with nothing to read. Anything else reads as still open, because a false
    /// "closed" here would reconnect a healthy connection every tick.
    /// </summary>
    private static bool PipeIsOpen(Stream stream)
    {
        if (stream is not NetworkStream network)
            return false;
        try
        {
            var socket = network.Socket;
            return !(socket.Poll(0, SelectMode.SelectRead) && socket.Available == 0);
        }
        catch (Exception ex) when (ex is ObjectDisposedException or SocketException)
        {
            return false;
        }
    }
}
