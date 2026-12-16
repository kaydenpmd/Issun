using System.Net;
using System.Net.Sockets;

namespace Issun.Core.Platform;

/// <summary>
/// Whether a port is free on this computer's loopback address, found by
/// listening on it for a moment there, as the receiver will
/// (<see cref="Server.RelayServer"/> binds 127.0.0.1 only). A port another
/// program holds, or one Windows has reserved for Hyper-V, WSL or Docker,
/// refuses the listener the same way it would refuse the receiver.
/// </summary>
public static class PortProbe
{
    public static bool IsFree(int port)
    {
        try
        {
            using var listener = new TcpListener(IPAddress.Loopback, port);
            listener.Start();
            return true;
        }
        catch (SocketException ex)
        {
            Log.Write($"[config] port {port} isn't free: {ex.SocketErrorCode}");
            return false;
        }
    }
}
