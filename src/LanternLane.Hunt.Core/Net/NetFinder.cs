using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;

namespace LanternLane.Hunt.Core;

public sealed record NetFoundGame(IPEndPoint Address, string Name, bool SameVersion, bool Full, double SeenAt);

/// <summary>Looks for hosted games in the own network. Typing the address works without it.</summary>
public sealed class NetFinder : IDisposable
{
    private readonly INetLink link;
    private readonly string version;
    private readonly IPEndPoint[] targets;
    private readonly uint nonce = BitConverter.ToUInt32(RandomNumberGenerator.GetBytes(4));
    private double lastAsk = -1e9;
    private readonly List<NetFoundGame> games = new();

    public NetFinder(INetLink link, string version, IPEndPoint[]? targets = null)
    {
        this.link = link;
        this.version = version;
        this.targets = targets ?? BroadcastTargets(NetHost.DefaultPort);
    }

    public IReadOnlyList<NetFoundGame> Games => games;

    public void Poll(double now)
    {
        if (now - lastAsk >= 1.0)
        {
            lastAsk = now;
            var ask = NetWire.Pack(NetWire.Kind.Discover, w => w.Write(nonce));
            foreach (var t in targets) link.Send(ask, t);
        }
        for (int i = 0; i < 64 && link.TryReceive(out var data, out var from); i++)
        {
            if (!NetWire.IsLocalAddress(from.Address) || !NetWire.TryOpen(data, out _, out var kind, out var r) || kind != NetWire.Kind.Found) continue;
            try
            {
                var s = new NetSync(r);
                if (s.U(0) != nonce) continue;
                string theirs = s.S("", 100), name = s.S("", 64);
                bool full = s.B(false);
                // A PC with several network cards answers more than once: show it once.
                games.RemoveAll(g => g.Address.Equals(from) || g.Name == name && g.Address.Port == from.Port);
                if (games.Count < 8) games.Add(new NetFoundGame(from, name, theirs == version, full, now));
            }
            catch (Exception e) when (e is IOException or InvalidDataException) { }
        }
        games.RemoveAll(g => now - g.SeenAt > 3.5);
        games.Sort((a, b) => string.CompareOrdinal(a.Name + a.Address, b.Name + b.Address));
    }

    /// <summary>"192.168.1.20" or "192.168.1.20:47810" of the own network, or null.</summary>
    public static IPEndPoint? ParseAddress(string text)
    {
        text = text.Trim();
        int colon = text.IndexOf(':');
        string ip = colon < 0 ? text : text[..colon];
        int port = NetHost.DefaultPort;
        if (colon >= 0 && (!int.TryParse(text[(colon + 1)..], out port) || port is < 1 or > 65535)) return null;
        // IPAddress.TryParse also takes "5" or "10.1"; only the full form is meant here.
        if (ip.Split('.').Length != 4 || !IPAddress.TryParse(ip, out var a) || !NetWire.IsLocalAddress(a)) return null;
        return new IPEndPoint(a, port);
    }

    /// <summary>The addresses of this PC in the own network, the most likely home network first.</summary>
    public static string[] OwnAddresses() => Interfaces()
        .Select(u => u.Address).Where(a => !IPAddress.IsLoopback(a) && NetWire.IsLocalAddress(a))
        .Select(a => a.ToString()).Distinct()
        .OrderBy(a => a.StartsWith("192.168.") ? 0 : a.StartsWith("10.") ? 1 : a.StartsWith("169.254.") ? 3 : 2).ToArray();

    private static IEnumerable<UnicastIPAddressInformation> Interfaces()
    {
        try
        {
            return NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up)
                .SelectMany(n => n.GetIPProperties().UnicastAddresses).Where(u => u.Address.AddressFamily == AddressFamily.InterNetwork).ToList();
        }
        catch (Exception e) when (e is NetworkInformationException or PlatformNotSupportedException) { return []; }
    }

    private static IPEndPoint[] BroadcastTargets(int port)
    {
        var list = new List<IPAddress> { IPAddress.Broadcast };
        foreach (var u in Interfaces())
        {
            if (IPAddress.IsLoopback(u.Address)) continue;
            byte[] a = u.Address.GetAddressBytes(), m;
            try { m = u.IPv4Mask.GetAddressBytes(); }
            catch (Exception e) when (e is PlatformNotSupportedException or NotImplementedException) { continue; }
            var b = new byte[4];
            for (int i = 0; i < 4; i++) b[i] = (byte)(a[i] | ~m[i]);
            var all = new IPAddress(b);
            if (NetWire.IsLocalAddress(all)) list.Add(all);
        }
        list.Add(IPAddress.Loopback); // two games on one PC
        return list.Distinct().Select(a => new IPEndPoint(a, port)).ToArray();
    }

    public void Dispose() => link.Dispose();
}
