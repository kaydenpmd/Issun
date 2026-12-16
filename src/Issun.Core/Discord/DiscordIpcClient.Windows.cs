using System.Globalization;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Issun.Core.Discord;

/// <summary>Discord's named pipes, \\.\pipe\discord-ipc-0..9, on Windows.</summary>
public sealed partial class DiscordIpcClient
{
    // What PeekNamedPipe reports once the other end has gone.
    private const int ErrorBrokenPipe = 109;
    private const int ErrorNoData = 232;
    private const int ErrorPipeNotConnected = 233;

    private static int _enumerationFailureLogged;

    private async Task<Stream> OpenPipeAsync(string name, CancellationToken ct)
    {
        var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
        try
        {
            await pipe.ConnectAsync((int)_connectTimeout.TotalMilliseconds, ct).ConfigureAwait(false);
            return pipe;
        }
        catch
        {
            await pipe.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>
    /// The pipe names worth trying, in order. pypresence listed \\?\pipe\ too
    /// and only tried names that were there. Asking for a pipe that does not
    /// exist costs the full connect timeout in .NET, which keeps retrying in case
    /// the pipe appears. With Discord closed that would be ten seconds a
    /// retry, so absent names are skipped. If the listing itself fails, every
    /// name is tried rather than none.
    /// </summary>
    private IEnumerable<string> CandidatePipeNames()
    {
        HashSet<string>? present = null;
        try
        {
            present = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var path in Directory.EnumerateFiles(@"\\.\pipe\"))
            {
                var name = Path.GetFileName(path);
                if (name.StartsWith(_pipePrefix, StringComparison.OrdinalIgnoreCase))
                    present.Add(name);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            present = null;
            if (Interlocked.Exchange(ref _enumerationFailureLogged, 1) == 0)
                Log.Write($"[rpc] couldn't list named pipes ({ex.Message}); trying each Discord pipe in turn");
        }

        for (var i = 0; i < PipeCount; i++)
        {
            var name = _pipePrefix + i.ToString(CultureInfo.InvariantCulture);
            if (present is null || present.Contains(name))
                yield return name;
        }
    }

    /// <summary>
    /// False once Discord's end of the pipe has closed. Only the three errors
    /// that mean exactly that count; anything else reads as still open, because
    /// a false "closed" here would reconnect a healthy connection every tick.
    /// </summary>
    private static bool PipeIsOpen(Stream stream)
    {
        if (stream is not PipeStream pipe)
            return false;
        try
        {
            var handle = pipe.SafePipeHandle;
            if (handle.IsClosed || handle.IsInvalid)
                return false;
            if (PeekNamedPipe(handle, IntPtr.Zero, 0, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero))
                return true;
            return Marshal.GetLastPInvokeError() is not (ErrorBrokenPipe or ErrorNoData or ErrorPipeNotConnected);
        }
        catch (Exception ex) when (ex is ObjectDisposedException or InvalidOperationException)
        {
            return false;
        }
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PeekNamedPipe(
        SafePipeHandle pipe, IntPtr buffer, uint bufferSize, IntPtr bytesRead, IntPtr totalBytesAvailable, IntPtr bytesLeftThisMessage);
}
