using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Threading;
using LanternLane.Hunt.Core;
using Xunit;

namespace LanternLane.Hunt.Core.Tests;

public sealed class ManorNetTests
{
    private const double Dt = 1.0 / 60.0;

    /// <summary>A network in memory with delay, jitter (which reorders) and loss. Time is set by the test.</summary>
    private sealed class FakeNet
    {
        public double Now;
        public double Delay, Jitter, Loss;
        public bool Cut;
        private readonly Random random = new(7);
        private readonly Dictionary<IPEndPoint, List<(double At, long No, byte[] Data, IPEndPoint From)>> boxes = new();
        private long sent;

        public Link Join(string ip, int port) => new(this, new IPEndPoint(IPAddress.Parse(ip), port));

        public sealed class Link : INetLink
        {
            private readonly FakeNet net;
            public readonly IPEndPoint Address;
            public Link(FakeNet net, IPEndPoint address) { this.net = net; Address = address; net.boxes[address] = new(); }
            public void Send(byte[] data, IPEndPoint to)
            {
                if (net.Cut || net.random.NextDouble() < net.Loss || !net.boxes.TryGetValue(to, out var box)) return;
                box.Add((net.Now + net.Delay + net.random.NextDouble() * net.Jitter, ++net.sent, data.ToArray(), Address));
            }
            public bool TryReceive(out byte[] data, out IPEndPoint from)
            {
                var box = net.boxes[Address];
                int best = -1;
                for (int i = 0; i < box.Count; i++)
                    if (box[i].At <= net.Now && (best < 0 || (box[i].At, box[i].No).CompareTo((box[best].At, box[best].No)) < 0)) best = i;
                if (best < 0) { data = []; from = new IPEndPoint(IPAddress.Any, 0); return false; }
                (data, from) = (box[best].Data, box[best].From);
                box.RemoveAt(best);
                return true;
            }
            public void Dispose() { }
        }
    }

    /// <summary>A host and a guest that run like the two games do, one step at a time.</summary>
    private sealed class Pair
    {
        public readonly FakeNet Net = new();
        public readonly ManorSimulation HostSim, GuestSim = new(seed: 1, nightNumber: 1);
        public readonly NetHost Host;
        public NetGuest Guest;
        public readonly List<VillaAudioEvent> HostSounds = new(), GuestSounds = new();
        public VillaV2PlayerInput LastGuestInput;
        public int Uses, Traps;
        public bool Halted;

        public Pair(int night = 1, int seed = 4012, double delay = 0, double jitter = 0, double loss = 0)
        {
            HostSim = new ManorSimulation(seed, night);
            (Net.Delay, Net.Jitter, Net.Loss) = (delay, jitter, loss);
            var h = Net.Join("192.168.1.2", NetHost.DefaultPort);
            Host = new NetHost(h, "v1", "host", "Geschenk");
            Guest = new NetGuest(Net.Join("192.168.1.3", 5000), "v1", h.Address, 0);
        }

        public void Step(NetIntent intent = default, VillaV2PlayerInput host = default)
        {
            Net.Now += Dt;
            Host.Poll(Net.Now);
            bool was = HostSim.RemoteSecondPlayer;
            if (Host.HasGuest) HostSim.RemoteSecondPlayer = true;
            var p2 = Host.TakeInput(Net.Now);
            LastGuestInput = p2;
            if (p2.UsePressed) Uses++;
            if (p2.TrapPressed) Traps++;
            if (was && !Host.HasGuest) { HostSim.LeavePlayer2(); HostSim.RemoteSecondPlayer = false; }
            HostSim.StepFixed(new VillaV2FrameInput(host, p2, Player2Active: Host.HasGuest), computeRenderVisibility: false);
            if (was && Host.HasGuest) HostSounds.AddRange(HostSim.TickAudioEvents);
            Host.AddEvents(HostSim.TickAudioEvents, Net.Now);
            Host.SendSnapshot(HostSim, new NetHostView(Round: 3, OutcomeAge: HostSim.Time, Halted: Halted), Net.Now);

            Guest.Poll(Net.Now);
            Guest.SendInput(intent);
            if (Guest.Step(GuestSim)) GuestSounds.AddRange(GuestSim.TickAudioEvents);
        }

        public void Run(int steps, NetIntent intent = default, VillaV2PlayerInput host = default)
        {
            for (int i = 0; i < steps; i++) Step(intent, host);
        }
    }

    // ---------------------------------------------------------------- the state that travels

    private static readonly HashSet<string> NotSent = ["Settings", "Layout", "Rooms", "TickAudioEvents", "LastStepMs", "TapWords", "P1Visibility", "P2Visibility"];

    private static void SameState(object a, object b, string path, int depth = 0)
    {
        if (a is null || b is null) { Assert.True(a is null && b is null, path); return; }
        var type = a.GetType();
        if (type.IsPrimitive || type.IsEnum || a is string) { Assert.True(a.Equals(b), $"{path}: {a} / {b}"); return; }
        if (a is IEnumerable ea)
        {
            var la = ea.Cast<object>().ToList();
            var lb = ((IEnumerable)b).Cast<object>().ToList();
            Assert.True(la.Count == lb.Count, $"{path}: {la.Count} / {lb.Count} entries");
            for (int i = 0; i < la.Count; i++) SameState(la[i], lb[i], $"{path}[{i}]", depth + 1);
            return;
        }
        Assert.True(depth < 5, path);
        foreach (var p in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (depth == 0 && NotSent.Contains(p.Name)) continue;
            SameState(p.GetValue(a)!, p.GetValue(b)!, path + "." + p.Name, depth + 1);
        }
    }

    private static void Copy(ManorSimulation from, ManorSimulation to)
    {
        var m = new MemoryStream();
        from.SyncState(new NetSync(new BinaryWriter(m)));
        m.Position = 0;
        to.SyncState(new NetSync(new BinaryReader(m)));
        Assert.Equal(m.Length, m.Position);
    }

    /// <summary>Every public value of the game, after every half second of whole rounds in all six nights. A new one that is not sent fails here.</summary>
    [Fact]
    public void Copy_HasEveryPublicValueOfTheHostsGame_ThroughWholeRounds()
    {
        var seen = new HashSet<VillaGhostPhase>();
        var guest = new ManorSimulation(seed: 9, nightNumber: 1);
        for (int night = 1; night <= 6; night++)
        {
            var host = new ManorSimulation(seed: 500 + night, nightNumber: night) { RemoteSecondPlayer = night % 2 == 0 };
            ManorTests.RunHintBotRound(host, 420, s =>
            {
                seen.Add(s.GhostPhase);
                if (s.Tick % 30 != 0 && s.Outcome == VillaRoundOutcome.InProgress) return;
                Copy(s, guest);
                SameState(s, guest, $"night {night} tick {s.Tick}");
                Assert.Equal(s.ComputeDeterminismHash(), guest.ComputeDeterminismHash());
                Assert.Equal(s.GetGoalLineDe(), guest.GetGoalLineDe());
                Assert.Equal(s.BuildPrompts(s.Player2), guest.BuildPrompts(guest.Player2));
            });
        }
        Assert.Contains(VillaGhostPhase.TrappedTugOfWar, seen);
        Assert.Contains(VillaGhostPhase.Caught, seen);
    }

    [Fact]
    public void Copy_RefusesCutOffOrImpossibleData()
    {
        var host = new ManorSimulation(seed: 5, nightNumber: 2);
        var m = new MemoryStream();
        host.SyncState(new NetSync(new BinaryWriter(m)));
        var good = m.ToArray();
        var guest = new ManorSimulation(seed: 6, nightNumber: 1);
        var random = new Random(3);
        for (int i = 0; i < 3000; i++)
        {
            var bad = good.ToArray();
            if (i % 3 == 0) bad = bad[..random.Next(bad.Length)];
            else for (int k = 0; k <= i % 5; k++) bad[random.Next(bad.Length)] = (byte)(i % 3 == 1 ? random.Next(256) : 0xFF);
            try { guest.SyncState(new NetSync(new BinaryReader(new MemoryStream(bad)))); }
            catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException) { }
            // whatever was taken over, the game must still be drawable: every index points at something
            _ = guest.Rooms[guest.Player1.RoomId];
            _ = guest.Rooms[guest.Player2.RoomId];
            _ = guest.Rooms[guest.GhostRoomId];
            _ = guest.Spots[guest.CurrentSpotId];
            _ = guest.GetGoalLineDe();
            _ = guest.BuildPrompts(guest.Player2);
            _ = guest.BuildSoundFrameState(forPlayer2: true);
        }
    }

    // ---------------------------------------------------------------- two games over a network

    [Theory]
    [InlineData(0.0, 0.0, 0.0)]
    [InlineData(0.040, 0.030, 0.0)]
    [InlineData(0.030, 0.040, 0.20)]
    public void Guest_Walks_PressesArriveOnce_SoundsArriveOnce_AndThePictureFollows(double delay, double jitter, double loss)
    {
        var p = new Pair(delay: delay, jitter: jitter, loss: loss);
        p.Run(90);
        Assert.Equal(NetGuestState.Connected, p.Guest.State);
        Assert.Equal("Geschenk", p.Guest.GiftText);
        Assert.True(p.HostSim.Player2Active);
        double from = p.HostSim.Player2.X;

        p.Run(40, new NetIntent(MoveX: 1));
        for (int i = 0; i < 25; i++)
        {
            p.Step(new NetIntent(Use: true)); // one press each
            p.Run(8);
            if (i % 5 == 0) p.Step(new NetIntent(Trap: true));
            p.Run(8);
        }
        p.Run(120);

        Assert.True(p.HostSim.Player2.X > from + 3, "the guest's child walked");
        Assert.Equal(25, p.Uses);
        Assert.Equal(5, p.Traps);
        Assert.NotEmpty(p.HostSounds);
        // Every sound once. The last few steps are still on their way.
        var heard = p.GuestSounds;
        Assert.InRange(heard.Count, p.HostSounds.Count - 3, p.HostSounds.Count);
        Assert.Equal(p.HostSounds.Skip(p.HostSounds.Count - heard.Count), heard);
        // The guest's picture is the host's, a moment later.
        Assert.InRange(p.HostSim.Tick - p.GuestSim.Tick, 0, 20);
        Assert.Equal(p.HostSim.Player2.RoomId, p.GuestSim.Player2.RoomId);
        Assert.Equal(p.HostSim.Player2.X, p.GuestSim.Player2.X, 1);
        Assert.Equal(3, p.Guest.View.Round);
    }

    [Fact]
    public void Guest_StopsWalking_WhenNothingArrives_AndTheComputerTakesOverAfterTheTimeout()
    {
        var p = new Pair();
        p.Run(60);
        p.Run(30, new NetIntent(MoveX: 1, Beam: true));
        Assert.Equal(1, p.LastGuestInput.MoveX);

        p.Net.Cut = true;
        p.Run(30);
        Assert.True(p.Host.HasGuest);
        Assert.Equal(0, p.LastGuestInput.MoveX);
        Assert.False(p.LastGuestInput.BeamHeld);

        p.Run((int)(NetHost.TimeoutSec * 60) + 10);
        Assert.False(p.Host.HasGuest);
        Assert.False(p.HostSim.Player2Active);
        Assert.False(p.HostSim.RemoteSecondPlayer);
        Assert.Equal(NetGuestState.Lost, p.Guest.State);
        Assert.Contains("Computer", p.HostSim.LastFeedbackDe);
    }

    [Fact]
    public void Guest_LearnsThatTheHostStandsStill_AndRaisesNoThermometer()
    {
        var pair = new Pair();
        pair.Run(60, new NetIntent(Instrument: true));
        Assert.True(pair.GuestSim.Player2.InstrumentHeld);
        Assert.False(pair.GuestSim.BuildSoundFrameState(forPlayer2: true).InstrumentHeld);
        Assert.False(pair.Guest.View.Halted);
        pair.Halted = true;
        pair.Run(10);
        Assert.True(pair.Guest.View.Halted);
    }

    [Fact]
    public void Leaving_AndClosing_TellTheOtherSideAtOnce()
    {
        var p = new Pair();
        p.Run(30);
        p.Guest.Dispose();
        p.Run(2);
        Assert.False(p.Host.HasGuest);

        var q = new Pair();
        q.Run(30);
        q.Host.Dispose();
        q.Net.Now += Dt;
        q.Guest.Poll(q.Net.Now);
        Assert.Equal(NetGuestState.HostClosed, q.Guest.State);
    }

    [Fact]
    public void Join_IsRefused_ForAnotherVersion_ASecondGuest_AndOutsideTheOwnNetwork()
    {
        var net = new FakeNet();
        var h = net.Join("192.168.1.2", NetHost.DefaultPort);
        var host = new NetHost(h, "v2", "host");
        NetGuest Try(string ip, string version)
        {
            var g = new NetGuest(net.Join(ip, 5000), version, h.Address, net.Now);
            for (int i = 0; i < 500 && g.State == NetGuestState.Connecting; i++) { net.Now += Dt; g.Poll(net.Now); host.Poll(net.Now); }
            return g;
        }

        var old = Try("192.168.1.3", "v1");
        Assert.Equal((NetGuestState.Refused, NetRefusal.OtherVersion), (old.State, old.Refusal));
        Assert.False(host.HasGuest);
        Assert.Equal("192.168.1.3", host.RefusedOtherVersion);

        Assert.Equal(NetGuestState.NoAnswer, Try("93.184.216.34", "v2").State);
        Assert.False(host.HasGuest);

        Assert.Equal(NetGuestState.Connected, Try("192.168.1.4", "v2").State);
        var third = Try("192.168.1.5", "v2");
        Assert.Equal((NetGuestState.Refused, NetRefusal.Full), (third.State, third.Refusal));
        // the same PC again, eg after the game crashed there
        Assert.Equal(NetGuestState.Connected, Try("192.168.1.4", "v2").State);
    }

    [Fact]
    public void Host_IgnoresRubbish_AndInputWithoutTheTicket()
    {
        var p = new Pair();
        p.Run(30);
        var other = p.Net.Join("192.168.1.3", 6000);
        var sameAddress = new IPEndPoint(IPAddress.Parse("192.168.1.2"), NetHost.DefaultPort);
        var random = new Random(11);
        for (int i = 0; i < 2000; i++)
        {
            var junk = new byte[random.Next(0, 120)];
            random.NextBytes(junk);
            if (junk.Length >= 4 && i % 2 == 0) (junk[0], junk[1], junk[2], junk[3]) = ((byte)'S', (byte)'V', 1, (byte)random.Next(1, 9));
            other.Send(junk, sameAddress);
            if (i % 50 == 0) p.Step(new NetIntent(MoveX: 1));
        }
        p.Run(10, new NetIntent(MoveX: 1));
        Assert.True(p.Host.HasGuest);
        Assert.Equal(1, p.LastGuestInput.MoveX);
    }

    [Theory]
    [InlineData("192.168.1.20", "192.168.1.20:47810")]
    [InlineData(" 10.0.0.7:5000 ", "10.0.0.7:5000")]
    [InlineData("172.20.1.1", "172.20.1.1:47810")]
    [InlineData("8.8.8.8", null)]
    [InlineData("172.40.0.1", null)]
    [InlineData("192.168.1", null)]
    [InlineData("192.168.1.5:0", null)]
    [InlineData("hallo", null)]
    [InlineData("", null)]
    public void Address_OnlyFullAddressesOfTheOwnNetwork(string typed, string? expected) =>
        Assert.Equal(expected, NetFinder.ParseAddress(typed)?.ToString());

    [Fact]
    public void RealSockets_OnThisPc_SearchJoinAndPlay()
    {
        var hostLink = new UdpLink(0);
        var address = new IPEndPoint(IPAddress.Loopback, hostLink.Port);
        using var host = new NetHost(hostLink, "v1", "Wohnzimmer");
        using var finder = new NetFinder(new UdpLink(0), "v1", [address]);
        var hostSim = new ManorSimulation(seed: 8, nightNumber: 1) { RemoteSecondPlayer = true };
        var guestSim = new ManorSimulation(seed: 2, nightNumber: 3);
        using var guest = new NetGuest(new UdpLink(0), "v1", address, 0);
        double now = 0;
        for (int i = 0; i < 600 && (finder.Games.Count == 0 || guestSim.Tick < 60); i++)
        {
            now += Dt;
            finder.Poll(now);
            host.Poll(now);
            hostSim.StepFixed(new VillaV2FrameInput(default, host.TakeInput(now), Player2Active: host.HasGuest), computeRenderVisibility: false);
            host.SendSnapshot(hostSim, new NetHostView(), now);
            guest.Poll(now);
            guest.SendInput(new NetIntent(MoveX: 1));
            guest.Step(guestSim);
            Thread.Sleep(1);
        }
        var game = Assert.Single(finder.Games);
        Assert.Equal(("Wohnzimmer", true), (game.Name, game.SameVersion));
        Assert.True(guestSim.Tick >= 60);
        Assert.Equal(1, guestSim.CurrentNight.NightNumber);
    }

    [Fact]
    public void AGuestWhoLeaves_KeepsNothingOfTheHostsGame()
    {
        var host = new ManorSimulation(seed: 500, nightNumber: 2) { RemoteSecondPlayer = true };
        for (int i = 0; i < host.CollectedStars.Length; i++) host.CollectedStars[i] = true;
        var guest = new ManorSimulation(seed: 9, nightNumber: 1);
        Copy(host, guest);

        guest.LeaveRemoteGame();
        guest.Reset(seed: 77, nightNumber: 1);

        // what a reset keeps and the game would then write into the own save
        Assert.All(guest.CollectedStars, Assert.False);
        Assert.False(guest.RemoteSecondPlayer);
    }

    [Fact]
    public void RealSockets_AnEmptyDatagramDoesNotBlockTheQueue()
    {
        using var link = new UdpLink(0);
        using var other = new UdpLink(0);
        var to = new IPEndPoint(IPAddress.Loopback, link.Port);
        other.Send([], to);
        other.Send([1, 2, 3], to);
        var got = new List<int>();
        for (int i = 0; i < 500 && !got.Contains(3); i++)
        {
            if (link.TryReceive(out var data, out _)) got.Add(data.Length);
            else Thread.Sleep(2);
        }
        Assert.Contains(3, got);
    }

    // ---------------------------------------------------------------- what is new in the rules

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SecondPlayersBeam_FrightensTheGhost_OnlyAtTheirOwnPc(bool ownPc)
    {
        var sim = new ManorSimulation(seed: 40, nightNumber: 1) { RemoteSecondPlayer = ownPc };
        sim.Player2.RoomId = sim.GhostRoomId;
        sim.Player2.X = sim.GhostX - 4;
        sim.Player1.RoomId = (sim.GhostRoomId + 1) % 4;
        var aim = new VillaV2PlayerInput(HasAim: true, AimX: sim.GhostX, AimY: sim.GhostY, BeamHeld: true);
        for (int i = 0; i < 3; i++) sim.StepFixed(new VillaV2FrameInput(default, aim, Player2Active: true), computeRenderVisibility: false);
        Assert.Equal(ownPc ? 1 : 0, sim.FrightCount);
        Assert.Equal(ownPc, sim.Player2.BeamHeld);
    }

    [Fact]
    public void TwoPcs_ShowOneChildEach_NeverTheSplitScreen()
    {
        var sim = new ManorSimulation(seed: 41, nightNumber: 1);
        sim.StepFixed(new VillaV2FrameInput(default, default, Player2Active: true), computeRenderVisibility: false);
        sim.Player2.RoomId = 1;
        Assert.True(sim.IsSplitScreen);
        sim.RemoteSecondPlayer = true;
        Assert.False(sim.IsSplitScreen);
    }
}
