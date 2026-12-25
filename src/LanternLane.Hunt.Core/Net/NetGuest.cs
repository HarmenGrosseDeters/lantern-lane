using System.Net;
using System.Security.Cryptography;

namespace LanternLane.Hunt.Core;

public enum NetGuestState { Connecting, Connected, NoAnswer, Refused, HostClosed, Lost }

/// <summary>
/// The joining side: sends intentions, receives the host's snapshots and copies them into its own simulation, a few
/// steps behind the newest one so that an uneven network does not make the picture jerk. It never runs the rules.
/// </summary>
public sealed class NetGuest : IDisposable
{
    public const double TimeoutSec = NetHost.TimeoutSec;
    public const double ConnectTimeoutSec = 6.0;
    /// <summary>Steps of the game held back against jitter (3 steps are 50 ms).</summary>
    public const int DelaySteps = 3;

    private readonly INetLink link;
    private readonly string version;
    private readonly IPEndPoint host;
    private readonly uint nonce = OperatingSystem.IsBrowser() ? (uint)Random.Shared.NextInt64() : BitConverter.ToUInt32(RandomNumberGenerator.GetBytes(4));
    private readonly double startedAt;
    private double lastHello = -1e9, lastHeard;
    private ulong token;
    private uint inputSeq;
    private readonly byte[] counts = new byte[7];

    private readonly SortedDictionary<uint, byte[]> buffer = new();
    private uint newest, applied;
    private double playAt = -1;
    private uint eventsPlayed;
    private bool anyApplied;

    public NetGuest(INetLink link, string version, IPEndPoint host, double now)
    {
        this.link = link;
        this.version = version;
        this.host = host;
        startedAt = lastHeard = now;
    }

    public NetGuestState State { get; private set; } = NetGuestState.Connecting;
    public NetRefusal Refusal { get; private set; }
    /// <summary>The host's text for the present in the bell tower.</summary>
    public string GiftText { get; private set; } = "";
    public NetHostView View { get; private set; } = new();
    /// <summary>True once a state of the game has been copied.</summary>
    public bool HasState => anyApplied;

    public void Poll(double now)
    {
        for (int i = 0; i < 512 && link.TryReceive(out var data, out var from); i++)
        {
            if (!from.Equals(host)) continue;
            try { Handle(data, now); }
            catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException) { }
        }

        if (State == NetGuestState.Connecting)
        {
            if (now - startedAt > ConnectTimeoutSec) State = NetGuestState.NoAnswer;
            else if (now - lastHello >= 0.4)
            {
                lastHello = now;
                link.Send(NetWire.Pack(NetWire.Kind.Hello, w => { var o = new NetSync(w); o.U(nonce); o.S(version, 100); }), host);
            }
        }
        else if (State == NetGuestState.Connected && now - lastHeard > TimeoutSec) State = NetGuestState.Lost;
    }

    private void Handle(byte[] data, double now)
    {
        if (!NetWire.TryOpen(data, out byte protocol, out var kind, out var r)) return;
        var s = new NetSync(r);
        switch (kind)
        {
            case NetWire.Kind.Welcome when State == NetGuestState.Connecting && protocol == NetWire.Protocol:
                if (s.U(0) != nonce) return;
                token = r.ReadUInt64();
                s.S("", 100);
                GiftText = s.S("", 2000);
                State = NetGuestState.Connected;
                lastHeard = now;
                break;
            case NetWire.Kind.Refuse when State == NetGuestState.Connecting:
                if (s.U(0) != nonce) return;
                Refusal = (NetRefusal)r.ReadByte();
                State = NetGuestState.Refused;
                break;
            case NetWire.Kind.Snapshot when State == NetGuestState.Connected && protocol == NetWire.Protocol:
            {
                if (r.ReadUInt64() != token) return;
                uint seq = r.ReadUInt32();
                lastHeard = now;
                if (seq <= applied || buffer.ContainsKey(seq)) return;
                buffer[seq] = NetWire.Inflate(r.BaseStream);
                if (seq > newest) newest = seq;
                while (buffer.Count > 60) buffer.Remove(buffer.Keys.First());
                break;
            }
            case NetWire.Kind.Bye when State == NetGuestState.Connected:
                if (r.ReadUInt64() == token) State = NetGuestState.HostClosed;
                break;
        }
    }

    public void SendInput(in NetIntent i)
    {
        if (State != NetGuestState.Connected) return;
        // Presses travel as running counts: each packet says how often each one happened so far, so a lost packet
        // loses no key press.
        if (i.Up) counts[0]++;
        if (i.Down) counts[1]++;
        if (i.Jump) counts[2]++;
        if (i.Use) counts[3]++;
        if (i.Hook) counts[4]++;
        if (i.Trap) counts[5]++;
        if (i.Poke) counts[6]++;
        var x = i;
        uint seq = ++inputSeq;
        link.Send(NetWire.Pack(NetWire.Kind.Input, w =>
        {
            var o = new NetSync(w);
            w.Write(token); o.U(seq); o.D(x.MoveX);
            o.B(x.UpHeld); o.B(x.DownHeld); o.B(x.JumpHeld); o.B(x.Beam); o.B(x.Instrument); o.B(x.HasAim); o.D(x.AimX); o.D(x.AimY);
            w.Write(counts);
        }), host);
    }

    /// <summary>
    /// Call once per step of the own clock. Copies the state that is due into <paramref name="sim"/> and leaves in
    /// <see cref="ManorSimulation.TickAudioEvents"/> the sounds that have not been played yet. False while nothing has arrived.
    /// </summary>
    public bool Step(ManorSimulation sim)
    {
        sim.TickAudioEvents.Clear();
        if (newest == 0) return false;
        double due = (double)newest - DelaySteps;
        if (playAt < 0 || Math.Abs(due - playAt) > 15) playAt = due;
        else playAt += 1.0 + Math.Clamp((due - playAt - 1.0) * 0.05, -0.25, 0.25);

        uint pick = 0;
        foreach (var seq in buffer.Keys)
        {
            if (seq > playAt && anyApplied) break;
            pick = seq;
            if (seq >= playAt) break;
        }
        if (pick == 0)
        {
            Hold(sim);
            return anyApplied;
        }

        var bytes = buffer[pick];
        foreach (var seq in buffer.Keys.TakeWhile(k => k <= pick).ToList()) buffer.Remove(seq);
        applied = pick;
        try { Apply(sim, bytes); }
        catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException) { sim.TickAudioEvents.Clear(); Hold(sim); }
        return anyApplied;
    }

    /// <summary>No news in this step: stand still, do not show the last movement again.</summary>
    private static void Hold(ManorSimulation sim)
    {
        foreach (var c in new[] { sim.Player1, sim.Player2 }) { c.PrevRoomId = c.RoomId; c.PrevX = c.X; c.PrevY = c.Y; c.PrevAim = c.AimAngleRad; }
        sim.HoldGhost();
    }

    private void Apply(ManorSimulation sim, byte[] bytes)
    {
        var s = new NetSync(new BinaryReader(new MemoryStream(bytes, writable: false)));
        var view = new NetHostView().Sync(s);
        uint lastEvent = s.U(0);
        int count = s.Range(0, 0, 128);
        var fresh = new List<VillaAudioEvent>();
        for (int i = 0; i < count; i++)
        {
            uint seq = s.U(0);
            var e = new VillaAudioEvent(s.I(0), s.D(0), s.D(0), s.Range(0, 0, sim.Rooms.Length - 1), s.I(0));
            if (anyApplied && seq > eventsPlayed) fresh.Add(e); // nothing that sounded before joining
        }
        sim.SyncState(s);
        View = view;
        eventsPlayed = Math.Max(eventsPlayed, lastEvent);
        anyApplied = true;
        sim.TickAudioEvents.AddRange(fresh);
    }

    public void Dispose()
    {
        if (State == NetGuestState.Connected)
            for (int i = 0; i < 3; i++) link.Send(NetWire.Pack(NetWire.Kind.Bye, w => w.Write(token)), host);
        link.Dispose();
    }
}
