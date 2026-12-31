using System.IO.Compression;
using System.Net;
using System.Net.Sockets;

namespace LanternLane.Hunt.Core;

/// <summary>Sends and receives datagrams. The game uses UDP; tests put a slow and lossy network in between.</summary>
public interface INetLink : IDisposable
{
    void Send(byte[] data, IPEndPoint to);
    bool TryReceive(out byte[] data, out IPEndPoint from);
}

public sealed class UdpLink : INetLink
{
    private readonly Socket socket;
    private readonly byte[] buffer = new byte[65536];

    /// <param name="port">0 takes any free port.</param>
    /// <exception cref="SocketException">The port is taken.</exception>
    public UdpLink(int port)
    {
        socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp) { Blocking = false, EnableBroadcast = true };
        try
        {
            socket.ReceiveBufferSize = 1 << 20;
            socket.Bind(new IPEndPoint(IPAddress.Any, port));
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    public int Port => ((IPEndPoint)socket.LocalEndPoint!).Port;

    public void Send(byte[] data, IPEndPoint to)
    {
        try { socket.SendTo(data, to); }
        catch (SocketException) { } // a datagram may get lost; the next one follows in a moment
        catch (ObjectDisposedException) { }
    }

    public bool TryReceive(out byte[] data, out IPEndPoint from)
    {
        data = Array.Empty<byte>();
        from = new IPEndPoint(IPAddress.Any, 0);
        // Windows reports "nobody listens there" for an earlier send as an error of the next receive: skip it.
        for (int attempt = 0; attempt < 8; attempt++)
        {
            try
            {
                // Not Available: an empty datagram has none, and would stay at the head of the queue for ever.
                if (!socket.Poll(0, SelectMode.SelectRead)) return false;
                EndPoint sender = from;
                int n = socket.ReceiveFrom(buffer, ref sender);
                data = buffer.AsSpan(0, n).ToArray();
                from = (IPEndPoint)sender;
                return true;
            }
            catch (SocketException) { }
            catch (ObjectDisposedException) { return false; }
        }
        return false;
    }

    public void Dispose() => socket.Dispose();
}

public enum NetRefusal : byte { OtherVersion = 1, Full = 2 }

/// <summary>What the guest wants to do right now: intentions, not keys, so that any kind of controls can send them.</summary>
public readonly record struct NetIntent(
    double MoveX = 0, bool UpHeld = false, bool DownHeld = false, bool JumpHeld = false,
    bool Beam = false, bool Instrument = false, bool HasAim = false, double AimX = 0, double AimY = 0,
    bool Up = false, bool Down = false, bool Jump = false, bool Use = false, bool Hook = false, bool Trap = false, bool Poke = false);

/// <summary>What the host's screen shows around the game, so that the guest's screen can follow it.</summary>
public readonly record struct NetHostView(
    bool Outside = false, bool Paused = false, bool VictoryDismissed = false, double NightCardAge = 99, double OutcomeAge = 0,
    int Round = 0, int CompletedNights = 0, int HighestUnlockedNight = 1, bool Halted = false)
{
    internal NetHostView Sync(NetSync s) => new(
        s.B(Outside), s.B(Paused), s.B(VictoryDismissed), s.D(NightCardAge), s.D(OutcomeAge),
        s.I(Round), s.Range(CompletedNights, 0, 0xFFFF), s.Range(HighestUnlockedNight, 0, 99), s.B(Halted));
}

/// <summary>Layout of the datagrams: 'S', 'V', protocol number, kind, then the content.</summary>
internal static class NetWire
{
    public const byte Protocol = 2;
    public const int DefaultPort = 47810;
    public const int MaxBodyBytes = 1 << 17;

    public enum Kind : byte { Discover = 1, Found, Hello, Welcome, Refuse, Input, Snapshot, Bye }

    public static byte[] Pack(Kind kind, Action<BinaryWriter> content)
    {
        var m = new MemoryStream(256);
        var w = new BinaryWriter(m);
        w.Write((byte)'S'); w.Write((byte)'V'); w.Write(Protocol); w.Write((byte)kind);
        content(w);
        w.Flush();
        return m.ToArray();
    }

    public static bool TryOpen(byte[] data, out byte protocol, out Kind kind, out BinaryReader body)
    {
        protocol = 0; kind = 0; body = null!;
        if (data.Length < 4 || data[0] != 'S' || data[1] != 'V') return false;
        protocol = data[2];
        kind = (Kind)data[3];
        body = new BinaryReader(new MemoryStream(data, 4, data.Length - 4, writable: false));
        return true;
    }

    public static byte[] Deflate(byte[] raw)
    {
        if (OperatingSystem.IsBrowser()) return raw; // the web build has no zlib; both sides are browsers
        var m = new MemoryStream();
        using (var z = new DeflateStream(m, CompressionLevel.Fastest, leaveOpen: true)) z.Write(raw);
        return m.ToArray();
    }

    /// <summary>Unpacks at most <see cref="MaxBodyBytes"/>; a datagram that claims more is refused.</summary>
    public static byte[] Inflate(Stream packed)
    {
        using Stream z = OperatingSystem.IsBrowser() ? packed : new DeflateStream(packed, CompressionMode.Decompress);
        var m = new MemoryStream();
        var chunk = new byte[4096];
        int n;
        while ((n = z.Read(chunk)) > 0)
        {
            if (m.Length + n > MaxBodyBytes) throw new InvalidDataException("packet too large");
            m.Write(chunk, 0, n);
        }
        return m.ToArray();
    }

    /// <summary>Only the own network is served: private, link-local and loopback IPv4 addresses.</summary>
    public static bool IsLocalAddress(IPAddress a)
    {
        if (a.IsIPv4MappedToIPv6) a = a.MapToIPv4();
        if (a.AddressFamily != AddressFamily.InterNetwork) return false;
        var b = a.GetAddressBytes();
        return b[0] is 10 or 127 || b[0] == 192 && b[1] == 168 || b[0] == 172 && b[1] is >= 16 and <= 31 || b[0] == 169 && b[1] == 254;
    }
}
