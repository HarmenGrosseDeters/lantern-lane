using System.Net;
using System.Security.Cryptography;

namespace LanternLane.Hunt.Core;

/// <summary>
/// The hosting side: answers searches, lets one guest in, takes the guest's intentions and sends the state of the game
/// after every step. Polled from the game loop, no threads. Times are seconds of any steady clock.
/// </summary>
public sealed class NetHost : IDisposable
{
    public const int DefaultPort = NetWire.DefaultPort;
    /// <summary>Silence after which the guest counts as gone.</summary>
    public const double TimeoutSec = 5.0;
    /// <summary>Silence after which the guest's child stops walking until news arrives.</summary>
    public const double StaleInputSec = 0.3;
    private const double EventKeepSec = 1.0;
    private const int MaxEvents = 128;

    private readonly INetLink link;
    private readonly string version, name, giftText;

    private IPEndPoint? guest;
    private uint guestNonce;
    private ulong token;
    private double lastHeard;
    private uint inputSeq;
    private bool anyInput;
    private NetIntent latest;
    private readonly byte[] counts = new byte[7], taken = new byte[7];

    private uint snapshotSeq, eventSeq;
    private readonly List<(uint Seq, double At, VillaAudioEvent Event)> events = new();

    public NetHost(INetLink link, string version, string name, string giftText = "")
    {
        this.link = link;
        this.version = version;
        this.name = name;
        this.giftText = giftText;
    }

    public bool HasGuest => guest != null;
    /// <summary>Address of the last PC that was turned away because of its version, for a message on screen.</summary>
    public string? RefusedOtherVersion { get; private set; }

    public void Poll(double now)
    {
        for (int i = 0; i < 256 && link.TryReceive(out var data, out var from); i++)
        {
            if (!NetWire.IsLocalAddress(from.Address)) continue;
            try { Handle(data, from, now); }
            catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException) { } // garbage is ignored
        }
        if (guest != null && now - lastHeard > TimeoutSec) guest = null;
    }

    private void Handle(byte[] data, IPEndPoint from, double now)
    {
        if (!NetWire.TryOpen(data, out byte protocol, out var kind, out var r)) return;
        var s = new NetSync(r);
        switch (kind)
        {
            case NetWire.Kind.Discover:
            {
                uint nonce = s.U(0);
                link.Send(NetWire.Pack(NetWire.Kind.Found, w =>
                {
                    var o = new NetSync(w);
                    o.U(nonce); o.S(version, 100); o.S(name, 64); o.B(guest != null);
                }), from);
                break;
            }
            case NetWire.Kind.Hello:
            {
                uint nonce = s.U(0);
                string theirs = s.S("", 100);
                if (protocol != NetWire.Protocol || theirs != version) { RefusedOtherVersion = from.Address.ToString(); Refuse(from, nonce, NetRefusal.OtherVersion); return; }
                // The same PC may come back after a crash before its old place has timed out.
                if (guest != null && !guest.Address.Equals(from.Address) && now - lastHeard <= TimeoutSec) { Refuse(from, nonce, NetRefusal.Full); return; }
                if (guest == null || !guest.Equals(from) || guestNonce != nonce)
                {
                    guest = from;
                    guestNonce = nonce;
                    token = OperatingSystem.IsBrowser() ? (ulong)Random.Shared.NextInt64() : BitConverter.ToUInt64(RandomNumberGenerator.GetBytes(8));
                    anyInput = false;
                    inputSeq = 0;
                    latest = default;
                    Array.Clear(counts);
                    Array.Clear(taken);
                    RefusedOtherVersion = null;
                }
                lastHeard = now;
                link.Send(NetWire.Pack(NetWire.Kind.Welcome, w =>
                {
                    var o = new NetSync(w);
                    o.U(nonce); w.Write(token); o.S(version, 100); o.S(giftText, 2000);
                }), from);
                break;
            }
            case NetWire.Kind.Input when protocol == NetWire.Protocol && guest != null && from.Equals(guest):
            {
                if (r.ReadUInt64() != token) return;
                uint seq = s.U(0);
                if (anyInput && seq <= inputSeq) return; // late or twice
                double move = s.D(0);
                var intent = new NetIntent(
                    Math.Clamp(move, -1, 1), s.B(false), s.B(false), s.B(false), s.B(false), s.B(false), s.B(false), s.D(0), s.D(0));
                var fresh = r.ReadBytes(counts.Length);
                if (fresh.Length != counts.Length) return;
                fresh.CopyTo(counts, 0);
                latest = intent;
                inputSeq = seq;
                anyInput = true;
                lastHeard = now;
                break;
            }
            case NetWire.Kind.Bye when guest != null && from.Equals(guest):
                if (r.ReadUInt64() == token) guest = null;
                break;
        }
    }

    private void Refuse(IPEndPoint to, uint nonce, NetRefusal why) =>
        link.Send(NetWire.Pack(NetWire.Kind.Refuse, w =>
        {
            var o = new NetSync(w);
            o.U(nonce); w.Write((byte)why); o.S(version, 100);
        }), to);

    /// <summary>The guest's input for one step of the game. A key press is handed out exactly once.</summary>
    public VillaV2PlayerInput TakeInput(double now)
    {
        if (guest == null || !anyInput) return default;
        Span<bool> pressed = stackalloc bool[7];
        for (int i = 0; i < counts.Length; i++)
        {
            pressed[i] = counts[i] != taken[i];
            taken[i] = counts[i];
        }
        bool stale = now - lastHeard > StaleInputSec;
        var x = stale ? latest with { MoveX = 0, UpHeld = false, DownHeld = false, JumpHeld = false, Beam = false, Instrument = false } : latest;
        return new VillaV2PlayerInput(
            MoveX: x.MoveX, UpHeld: x.UpHeld, UpPressed: pressed[0], DownHeld: x.DownHeld, DownPressed: pressed[1],
            JumpPressed: pressed[2], JumpHeld: x.JumpHeld, AimX: x.AimX, AimY: x.AimY, HasAim: x.HasAim,
            BeamHeld: x.Beam, InstrumentHeld: x.Instrument, UsePressed: pressed[3], HookPressed: pressed[4], TrapPressed: pressed[5], PokePressed: pressed[6]);
    }

    /// <summary>Call after every step, so that no sound is missed. Each one is sent again for a second, against losses.</summary>
    public void AddEvents(IReadOnlyList<VillaAudioEvent> stepEvents, double now)
    {
        foreach (var e in stepEvents) events.Add((++eventSeq, now, e));
        events.RemoveAll(e => now - e.At > EventKeepSec);
        if (events.Count > MaxEvents) events.RemoveRange(0, events.Count - MaxEvents);
    }

    public void SendSnapshot(ManorSimulation sim, in NetHostView view, double now)
    {
        if (guest == null) return;
        events.RemoveAll(e => now - e.At > EventKeepSec);
        var raw = new MemoryStream(4096);
        using (var w = new BinaryWriter(raw, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            var s = new NetSync(w);
            view.Sync(s);
            s.U(eventSeq);
            s.I(events.Count);
            foreach (var (seq, _, e) in events) { s.U(seq); s.I(e.EventBit); s.D(e.X); s.D(e.Y); s.I(e.Layer); s.I(e.Aux); }
            sim.SyncState(s);
        }
        var packed = NetWire.Deflate(raw.ToArray());
        uint number = ++snapshotSeq;
        link.Send(NetWire.Pack(NetWire.Kind.Snapshot, w => { w.Write(token); w.Write(number); w.Write(packed); }), guest);
    }

    /// <summary>Says goodbye and closes the port.</summary>
    public void Dispose()
    {
        if (guest != null)
            for (int i = 0; i < 3; i++) link.Send(NetWire.Pack(NetWire.Kind.Bye, w => w.Write(token)), guest);
        guest = null;
        link.Dispose();
    }
}
