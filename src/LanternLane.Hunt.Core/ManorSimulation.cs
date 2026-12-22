using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using g3;
using LanternLane.Core.Geometry;

namespace LanternLane.Hunt.Core;

public sealed class ManorLampState
{
    public int Id { get; init; }
    public int RoomId { get; init; }
    public double X { get; init; }
    public double Y { get; init; }
    public bool Lit { get; set; }
}

public sealed class ManorLinkState
{
    public int Id { get; init; }
    public string Kind { get; init; } = "SideDoor";
    public int RoomA { get; init; }
    public double XA { get; init; }
    public double YA { get; init; }
    public string LabelADe { get; init; } = "";
    public int RoomB { get; init; }
    public double XB { get; init; }
    public double YB { get; init; }
    public string LabelBDe { get; init; } = "";
    public bool GhostCanUse { get; init; }
    public bool IsOpen { get; set; }
    public bool IsUnlocked { get; set; }
    public double SlideFraction { get; set; }
    public double SlamTimer { get; set; }

    public bool ConnectsRoom(int roomId) => RoomA == roomId || RoomB == roomId;
    public int OtherRoom(int roomId) => roomId == RoomA ? RoomB : RoomA;
    public double EndpointX(int roomId) => roomId == RoomA ? XA : XB;
    public double EndpointY(int roomId) => roomId == RoomA ? YA : YB;
    public string EndpointLabelDe(int roomId) => roomId == RoomA ? LabelADe : LabelBDe;
}

public sealed class ManorSpotState
{
    public int Id { get; init; }
    public int RoomId { get; init; }
    public double X { get; init; }
    public double Y { get; init; }
    public double W { get; init; }
    public double H { get; init; }
    public string Shape { get; init; } = "wardrobe";
    public string NameDe { get; init; } = "";
    public int[] Neighbors { get; init; } = Array.Empty<int>();
    public bool HasTrap { get; set; }
    public double TraceTimer { get; set; } // Subtle animated disturbance trace (tilting painting, swinging lamp, etc.)
}

public sealed class ManorFootprint
{
    public int RoomId { get; init; }
    public double X { get; init; }
    public double Y { get; init; }
    public double DirX { get; init; }
    public bool IsLeft { get; init; }
    public double Age { get; set; }
    public double MaxAge { get; init; }
}

public sealed class ManorChildState
{
    public int RoomId { get; set; }
    public double X { get; set; }
    public double Y { get; set; }
    public double Vx { get; set; }
    public double Vy { get; set; }
    public int Facing { get; set; } = 1;
    public double AimAngleRad { get; set; }
    public bool Grounded { get; set; } = true;
    public bool BeamHeld { get; set; }
    public bool InstrumentHeld { get; set; }
    public double CoyoteTimer { get; set; }
    public double JumpBufferTimer { get; set; }
    public double PortalCooldown { get; set; }
    public double StillTimer { get; set; }
    public double RoomFadeTimer { get; set; }
    public double FrightPoseTimer { get; set; }
    public double CheerTimer { get; set; }
    public double StepPhase { get; set; }

    public int PrevRoomId { get; set; }
    public double PrevX { get; set; }
    public double PrevY { get; set; }
    public double PrevAim { get; set; }
}

/// <summary>
/// Strict instrument-only perception snapshot for ManorSimulation (ZERO hidden ghost coordinates leaked).
/// </summary>
public readonly record struct ManorSensorView(
    double Time,
    VillaRoundOutcome Outcome,
    int Flames,
    int TrapsCarried,
    int P1RoomId,
    double P1X,
    double P1Y,
    int P2RoomId,
    double P2X,
    double P2Y,
    bool PartnerWaiting,
    bool IsSettingTrap,
    bool IsSlidingSecret,
    int ThermometerStep,
    EarDirection EarReading,
    bool EarReady,
    VillaSoundCue LastSound,
    bool GhostVisibleNow,
    int VisibleGhostRoomId,
    double VisibleGhostX,
    double VisibleGhostY,
    bool GhostInTugOfWar,
    int TugLungeState,
    int TugLungeDir,
    bool GhostHuntingNow,
    int[] TrappedSpotIds,
    int[] LitLampIds,
    bool[] LinkOpenStates,
    ManorFootprint[] LitFootprints);

/// <summary>
/// Deterministic fixed-timestep (1/60 s) room-graph simulation for the Illustrated Haunted Villa.
/// Starts with the 4-room Night 1 foundation (Eingangshalle, Küche, Galerie, Bibliothek) and scales
/// cleanly to all 9 rooms and 5 nights with Easy Mode, German hints, split-screen 2P, and 3D spatial audio.
/// </summary>
public sealed class ManorSimulation
{
    public ManorSettings Settings { get; }
    public ManorLayoutData Layout { get; }
    public ManorNightDef CurrentNight { get; private set; } = new();

    public ManorChildState Player1 { get; } = new();
    public ManorChildState Player2 { get; } = new();
    public bool Player2Active { get; private set; }
    public bool PartnerWaiting { get; private set; }
    public bool IsSplitScreen => Player2Active && Player1.RoomId != Player2.RoomId;

    public ManorRoomDef[] Rooms => Layout.Rooms;
    public ManorLampState[] Lamps { get; private set; } = Array.Empty<ManorLampState>();
    public ManorLinkState[] Links { get; private set; } = Array.Empty<ManorLinkState>();
    public ManorSpotState[] Spots { get; private set; } = Array.Empty<ManorSpotState>();
    public bool[] VisitedRooms { get; private set; } = Array.Empty<bool>();
    public bool[] CollectedStars { get; private set; } = Array.Empty<bool>();
    public List<ManorFootprint> Footprints { get; } = new();
    public List<VillaAudioEvent> TickAudioEvents { get; } = new();

    public int Tick { get; private set; }
    public double Time { get; private set; }
    public double LastStepMs { get; private set; }
    public int Flames { get; private set; }
    public int TrapsCarried { get; private set; }
    public int ExtraHints { get; private set; }
    public VillaRoundOutcome Outcome { get; private set; } = VillaRoundOutcome.InProgress;

    // Trap & secret progress
    public int SettingTrapSpotId { get; private set; } = -1;
    public double SettingTrapTimer { get; private set; }
    public int SlidingLinkId { get; private set; } = -1;
    public double SlidingLinkTimer { get; private set; }

    // Ghost state (NEVER exposed via ManorSensorView while Calm)
    public VillaGhostPhase GhostPhase { get; private set; } = VillaGhostPhase.Calm;
    public int GhostRoomId { get; private set; }
    public double GhostX { get; private set; }
    public double GhostY { get; private set; }
    public double PrevGhostX { get; private set; }
    public double PrevGhostY { get; private set; }
    public int CurrentSpotId { get; private set; }
    public int[] FavoriteSpotIds { get; private set; } = Array.Empty<int>();
    public double GhostRevealFlashTimer { get; private set; }
    public bool GhostInBeam { get; private set; }
    public double FrightCooldown { get; private set; }
    public double HuntTimer { get; private set; }
    public double PostHuntBreakTimer { get; private set; }
    public bool GhostIsMovingCalm => GhostPhase == VillaGhostPhase.Calm && ghostPath.Count > 0 && ghostPathStep < ghostPath.Count;

    // Tug-of-war & feel feedback
    public int TrappedSpotId { get; private set; } = -1;
    public double TugProgressSec { get; private set; }
    public double TugBeamLostTimer { get; private set; }
    public double TugArrivalTimer { get; private set; }
    public bool TugEngaged { get; private set; }
    public int TugLungeState { get; private set; }
    public int TugLungeDir { get; private set; } = 1;
    public double HitStopTimer { get; private set; }
    public double ScreenShakeTimer { get; private set; }
    public double SparkBurstTimer { get; private set; }
    public int SparkBurstRoomId { get; private set; }
    public double SparkBurstX { get; private set; }
    public double SparkBurstY { get; private set; }

    // Instruments, speech bubbles & German feedback
    public int ThermometerStep { get; private set; }
    public EarDirection EarReading { get; private set; } = EarDirection.None;
    public bool EarReady { get; private set; }
    public VillaSoundCue LastSound { get; private set; } = new(VillaSignKind.None, 0.0, 0.0, -10.0, -1);
    public int LastSoundVertical { get; private set; } // -1 below, 0 same floor, +1 above
    public string LastSoundLabelDe { get; private set; } = "";
    public string PartnerSpeechDe { get; private set; } = "";
    public double PartnerSpeechTimer { get; private set; }
    public string LastFeedbackDe { get; private set; } = "";
    public double LastFeedbackTimer { get; private set; }
    public bool LastFeedbackWarning { get; private set; }

    // Stats & visibility
    public int FrightCount { get; private set; }
    public int TrapSnapCount { get; private set; }
    public int DoorSlamCount { get; private set; }
    public int SecretUseCount { get; private set; }
    public double MaxSignGapSec { get; private set; }
    public Polygon2d P1Visibility { get; private set; } = new();
    public Polygon2d P2Visibility { get; private set; } = new();

    private uint rngState;
    private double ghostStayTimer;
    private readonly List<int> ghostPath = new();
    private int ghostPathStep;
    private double ghostFootprintAccum;
    private bool ghostFootprintLeft;
    private double ghostSoundTimer;
    private double ghostDisturbanceTimer;
    private double localTracePulseTimer;
    private bool freeNoTrapWarningUsed;
    private int fleeTargetSpotId = -1;
    private double tugAnchorX, tugAnchorY, tugLungeTimer;
    private double lastSignTime;
    private double partnerStuckTimer;
    private double partnerLastX;
    private int partnerLastRoomId;
    private readonly List<Polygon2d>[] roomLightOccluders;

    public ManorSimulation(int seed = 4012, int nightNumber = 1, ManorSettings? settings = null, ManorLayoutData? layout = null)
    {
        Settings = settings ?? ManorDataLoader.LoadSettings();
        Layout = layout ?? ManorDataLoader.LoadLayout();
        roomLightOccluders = new List<Polygon2d>[Layout.Rooms.Length];
        for (int i = 0; i < roomLightOccluders.Length; i++)
            roomLightOccluders[i] = new List<Polygon2d>();
        Reset(seed, nightNumber, keepExtraHints: false);
    }

    public void Reset(int seed, int nightNumber = 1, bool keepExtraHints = false)
    {
        rngState = (uint)(seed * 747796405 + 2891336453);
        if (rngState == 0) rngState = 0x51A7F3C9u;

        CurrentNight = Layout.Nights.FirstOrDefault(n => n.NightNumber == nightNumber)
                       ?? Layout.Nights[0];

        Tick = 0;
        Time = 0.0;
        LastStepMs = 0.0;
        Flames = Settings.MaxFlames;
        TrapsCarried = Settings.StartingTraps;
        if (!keepExtraHints) ExtraHints = 0;
        Outcome = VillaRoundOutcome.InProgress;

        SettingTrapSpotId = -1;
        SettingTrapTimer = 0.0;
        SlidingLinkId = -1;
        SlidingLinkTimer = 0.0;

        Player2Active = false;
        PartnerWaiting = false;
        InitChild(Player1, Layout.StartRoomId, Layout.StartP1X, 1);
        InitChild(Player2, Layout.StartRoomId, Layout.StartP2X, 1);

        VisitedRooms = new bool[Layout.Rooms.Length];
        CollectedStars = new bool[Layout.Rooms.Length];
        VisitedRooms[Layout.StartRoomId] = true;

        var lampsList = new List<ManorLampState>();
        foreach (var r in Layout.Rooms)
        {
            foreach (var l in r.Lamps)
                lampsList.Add(new ManorLampState { Id = l.Id, RoomId = r.Id, X = l.X, Y = l.Y, Lit = l.StartsLit });
        }
        Lamps = lampsList.ToArray();

        Links = Layout.Links.Select(l => new ManorLinkState
        {
            Id = l.Id,
            Kind = l.Kind,
            RoomA = l.RoomA, XA = l.XA, YA = l.YA, LabelADe = l.LabelADe,
            RoomB = l.RoomB, XB = l.XB, YB = l.YB, LabelBDe = l.LabelBDe,
            GhostCanUse = l.GhostCanUse,
            IsOpen = l.StartsOpen,
            IsUnlocked = l.StartsUnlocked,
            SlideFraction = l.StartsOpen ? 1.0 : 0.0
        }).ToArray();

        Spots = Layout.Spots.Select(s => new ManorSpotState
        {
            Id = s.Id,
            RoomId = s.RoomId,
            X = s.X, Y = s.Y, W = s.W, H = s.H,
            Shape = s.Shape, NameDe = s.NameDe,
            Neighbors = s.Neighbors.ToArray(),
            HasTrap = false
        }).ToArray();

        Footprints.Clear();
        TickAudioEvents.Clear();

        // Pick ghost favorite spots from rooms open this night
        var openSet = new HashSet<int>(CurrentNight.OpenRoomIds);
        var validSpotIds = Spots.Where(s => openSet.Contains(s.RoomId)).Select(s => s.Id).ToList();
        for (int i = validSpotIds.Count - 1; i > 0; i--)
        {
            int j = NextInt(i + 1);
            (validSpotIds[i], validSpotIds[j]) = (validSpotIds[j], validSpotIds[i]);
        }
        int favCount = Math.Min(Settings.GhostFavoriteSpotCount, validSpotIds.Count);
        FavoriteSpotIds = validSpotIds.Take(favCount).ToArray();

        // Prefer starting the ghost away from the entry foyer so the first search feels exciting
        int startIdx = FavoriteSpotIds.FirstOrDefault(id => Spots[id].RoomId != Layout.StartRoomId);
        if (startIdx == 0 && Spots[0].RoomId == Layout.StartRoomId && FavoriteSpotIds.Length > 1)
            startIdx = FavoriteSpotIds[1];
        CurrentSpotId = startIdx;
        var gs = Spots[CurrentSpotId];
        GhostRoomId = gs.RoomId;
        GhostX = gs.X;
        GhostY = gs.Y + 1.15;
        PrevGhostX = GhostX;
        PrevGhostY = GhostY;
        GhostPhase = VillaGhostPhase.Calm;
        GhostRevealFlashTimer = 0.0;
        GhostInBeam = false;
        FrightCooldown = 0.0;
        HuntTimer = 0.0;
        PostHuntBreakTimer = 0.0;

        TrappedSpotId = -1;
        TugProgressSec = 0.0;
        TugBeamLostTimer = 0.0;
        TugArrivalTimer = 0.0;
        TugEngaged = false;
        TugLungeState = 0;
        HitStopTimer = 0.0;
        ScreenShakeTimer = 0.0;
        SparkBurstTimer = 0.0;

        ghostPath.Clear();
        ghostPathStep = 0;
        ghostStayTimer = NextDouble(Settings.GhostStayMinSec * 0.5, Settings.GhostStayMaxSec * 0.75);
        ghostSoundTimer = NextDouble(1.8, 3.2);
        ghostDisturbanceTimer = NextDouble(Settings.GhostDisturbanceMinSec, Settings.GhostDisturbanceMaxSec);
        localTracePulseTimer = 1.2;
        freeNoTrapWarningUsed = false;
        ghostFootprintAccum = 0.0;

        ThermometerStep = 0;
        EarReading = EarDirection.None;
        EarReady = false;
        LastSound = new(VillaSignKind.None, 0.0, 0.0, -10.0, -1);
        LastSoundVertical = 0;
        LastSoundLabelDe = "";
        PartnerSpeechDe = ExtraHints > 0
            ? "Tipp: Halte Rechtsklick zum Horchen — stelle die Falle am Nachbar-Versteck!"
            : "Ich höre mit dem Hörrohr! Halte Rechtsklick gedrückt.";
        PartnerSpeechTimer = 5.5;
        LastFeedbackDe = "";
        LastFeedbackTimer = 0.0;

        FrightCount = 0;
        TrapSnapCount = 0;
        DoorSlamCount = 0;
        SecretUseCount = 0;
        lastSignTime = 0.0;
        MaxSignGapSec = 0.0;
        partnerStuckTimer = 0.0;
        partnerLastX = Player2.X;
        partnerLastRoomId = Player2.RoomId;

        RebuildRoomOccluders();
        RecomputeVisibility();
    }

    public void LeavePlayer2()
    {
        Player2Active = false;
        PartnerWaiting = false;
        SetPartnerSpeech("Ich folge dir wieder!", 2.5);
    }

    private static void InitChild(ManorChildState c, int roomId, double x, int facing)
    {
        c.RoomId = roomId; c.X = x; c.Y = 0.0; c.Vx = 0.0; c.Vy = 0.0;
        c.Facing = facing; c.Grounded = true; c.AimAngleRad = 0.0;
        c.BeamHeld = false; c.InstrumentHeld = false;
        c.CoyoteTimer = 0; c.JumpBufferTimer = 0; c.PortalCooldown = 0; c.StillTimer = 0;
        c.RoomFadeTimer = 0; c.FrightPoseTimer = 0; c.CheerTimer = 0; c.StepPhase = 0;
        c.PrevRoomId = roomId; c.PrevX = x; c.PrevY = 0.0; c.PrevAim = 0.0;
    }

    private uint NextUInt()
    {
        uint x = rngState;
        x ^= x << 13;
        x ^= x >> 17;
        x ^= x << 5;
        rngState = x;
        return x;
    }

    private int NextInt(int max) => max <= 1 ? 0 : (int)(NextUInt() % (uint)max);
    private double NextDouble01() => (NextUInt() & 0x00FFFFFFu) / 16777216.0;
    private double NextDouble(double a, double b) => a + (b - a) * NextDouble01();

    private void EmitAudioEvent(int bit, int roomId, double localX, double localY, int aux = 0)
    {
        var r = Rooms[roomId];
        TickAudioEvents.Add(new VillaAudioEvent(bit, r.WorldX + localX, r.WorldY + localY, 0, aux));
    }

    private void SetFeedback(string msgDe, double sec = 4.5, bool warning = false)
    {
        LastFeedbackDe = msgDe;
        LastFeedbackTimer = sec;
        LastFeedbackWarning = warning;
    }

    private void SetPartnerSpeech(string msgDe, double sec = 3.2)
    {
        PartnerSpeechDe = msgDe;
        PartnerSpeechTimer = sec;
    }

    public (double wx, double wy) ToGlobalPos(int roomId, double localX, double localY)
    {
        var r = Rooms[roomId];
        return (r.WorldX + localX, r.WorldY + localY);
    }

    public void StepFixed(in VillaV2FrameInput input, bool computeRenderVisibility = true)
    {
        long t0 = Stopwatch.GetTimestamp();
        double dt = Settings.FixedDt;
        TickAudioEvents.Clear();

        Player1.PrevRoomId = Player1.RoomId; Player1.PrevX = Player1.X; Player1.PrevY = Player1.Y; Player1.PrevAim = Player1.AimAngleRad;
        Player2.PrevRoomId = Player2.RoomId; Player2.PrevX = Player2.X; Player2.PrevY = Player2.Y; Player2.PrevAim = Player2.AimAngleRad;
        PrevGhostX = GhostX; PrevGhostY = GhostY;

        Tick++;
        Time += dt;

        // Visual feedback timers always tick
        if (ScreenShakeTimer > 0) ScreenShakeTimer = Math.Max(0, ScreenShakeTimer - dt);
        if (SparkBurstTimer > 0) SparkBurstTimer = Math.Max(0, SparkBurstTimer - dt);
        if (PartnerSpeechTimer > 0) PartnerSpeechTimer = Math.Max(0, PartnerSpeechTimer - dt);
        if (LastFeedbackTimer > 0) LastFeedbackTimer = Math.Max(0, LastFeedbackTimer - dt);
        if (Player1.RoomFadeTimer > 0) Player1.RoomFadeTimer = Math.Max(0, Player1.RoomFadeTimer - dt);
        if (Player2.RoomFadeTimer > 0) Player2.RoomFadeTimer = Math.Max(0, Player2.RoomFadeTimer - dt);
        if (Player1.FrightPoseTimer > 0) Player1.FrightPoseTimer = Math.Max(0, Player1.FrightPoseTimer - dt);
        if (Player2.FrightPoseTimer > 0) Player2.FrightPoseTimer = Math.Max(0, Player2.FrightPoseTimer - dt);
        if (Player1.CheerTimer > 0) Player1.CheerTimer = Math.Max(0, Player1.CheerTimer - dt);
        if (Player2.CheerTimer > 0) Player2.CheerTimer = Math.Max(0, Player2.CheerTimer - dt);
        foreach (var l in Links) if (l.SlamTimer > 0) l.SlamTimer = Math.Max(0, l.SlamTimer - dt);
        foreach (var s in Spots) if (s.TraceTimer > 0) s.TraceTimer = Math.Max(0, s.TraceTimer - dt);

        if (Outcome != VillaRoundOutcome.InProgress)
        {
            if (computeRenderVisibility) RecomputeVisibility();
            LastStepMs = (Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency;
            return;
        }

        // Brief dramatic hit-stop freeze when the trap snaps shut (Block C #10!)
        if (HitStopTimer > 0)
        {
            HitStopTimer = Math.Max(0, HitStopTimer - dt);
            if (computeRenderVisibility) RecomputeVisibility();
            LastStepMs = (Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency;
            return;
        }

        var p1In = input.Player1;
        var p2In = input.Player2;

        // Drop-in 2P join
        if (!Player2Active && (input.Player2Active || Math.Abs(p2In.MoveX) > 0.1 || p2In.JumpPressed || p2In.UsePressed || p2In.UpPressed || p2In.DownPressed || p2In.HookPressed))
        {
            Player2Active = true;
            PartnerWaiting = false;
            SetFeedback("Spieler 2 ist beigetreten! (Geteilter Bildschirm bei verschiedenen Räumen)", 4.0);
        }

        if (p1In.PartnerTogglePressed && !Player2Active)
        {
            PartnerWaiting = !PartnerWaiting;
            SetPartnerSpeech(PartnerWaiting ? "Ich warte hier und passe auf!" : "Ich komme mit!", 2.5);
        }

        // Step Player 1
        StepChild(Player1, p1In, dt, isPlayer1: true);

        // Step Player 2 (human or smart computer partner)
        VillaV2PlayerInput effP2 = Player2Active ? p2In : ComputePartnerInput(dt);
        StepChild(Player2, effP2, dt, isPlayer1: false);

        // Collect hidden golden star per room!
        CheckStarPickup(Player1);
        CheckStarPickup(Player2);

        // Progress timed trap setting (1.5 s) and secret bookcase sliding (1.5 s)
        StepTimedActions(dt);

        // Update footprints fade
        for (int i = Footprints.Count - 1; i >= 0; i--)
        {
            Footprints[i].Age += dt;
            if (Footprints[i].Age >= Footprints[i].MaxAge)
                Footprints.RemoveAt(i);
        }

        // Update Ghost AI
        StepGhost(p1In, dt);

        // Update Instruments (Thermometer + Partner Ear Trumpet)
        UpdateInstruments();

        // Update sign gap metric
        double gap = Time - lastSignTime;
        if (gap > MaxSignGapSec) MaxSignGapSec = gap;

        if (computeRenderVisibility) RecomputeVisibility();
        LastStepMs = (Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency;
    }

    private void StepChild(ManorChildState c, in VillaV2PlayerInput inp, double dt, bool isPlayer1)
    {
        if (c.PortalCooldown > 0) c.PortalCooldown = Math.Max(0, c.PortalCooldown - dt);
        c.BeamHeld = isPlayer1 && inp.BeamHeld;
        c.InstrumentHeld = inp.InstrumentHeld;

        double maxSpd = c.BeamHeld ? Settings.FocusMoveSpeed : Settings.MoveSpeed;
        double targetVx = Math.Clamp(inp.MoveX, -1.0, 1.0) * maxSpd;
        double accel = c.Grounded ? Settings.GroundAccel : Settings.AirAccel;

        if (c.Vx < targetVx) c.Vx = Math.Min(targetVx, c.Vx + accel * dt);
        else if (c.Vx > targetVx) c.Vx = Math.Max(targetVx, c.Vx - accel * dt);

        if (Math.Abs(inp.MoveX) > 0.1) c.Facing = inp.MoveX > 0 ? 1 : -1;

        if (inp.HasAim)
        {
            double dx = inp.AimX - c.X;
            double dy = inp.AimY - (c.Y + 1.05);
            if (dx * dx + dy * dy > 0.01)
            {
                c.AimAngleRad = Math.Atan2(dy, dx);
                if (Math.Abs(inp.MoveX) < 0.1 && Math.Abs(dx) > 0.25)
                    c.Facing = dx >= 0 ? 1 : -1;
            }
        }
        else
        {
            c.AimAngleRad = c.Facing >= 0 ? 0.08 : Math.PI - 0.08;
        }

        if (c.Grounded) c.CoyoteTimer = Settings.CoyoteSec;
        else c.CoyoteTimer = Math.Max(0, c.CoyoteTimer - dt);

        if (inp.JumpPressed) c.JumpBufferTimer = Settings.JumpBufferSec;
        else c.JumpBufferTimer = Math.Max(0, c.JumpBufferTimer - dt);

        if (c.JumpBufferTimer > 0 && c.CoyoteTimer > 0)
        {
            c.Vy = Settings.JumpSpeed;
            c.Grounded = false;
            c.CoyoteTimer = 0;
            c.JumpBufferTimer = 0;
        }

        c.Vy = Math.Max(-Settings.MaxFallSpeed, c.Vy - Settings.Gravity * dt);

        double prevX = c.X;
        c.X += c.Vx * dt;
        c.Y += c.Vy * dt;
        if (c.Y <= 0.0) { c.Y = 0.0; c.Vy = 0.0; c.Grounded = true; }

        // Check walking straight through an OPEN SideDoor at the left/right room edge!
        if (c.PortalCooldown <= 0)
        {
            foreach (var link in Links)
            {
                if (link.Kind != "SideDoor" || !link.IsOpen || !link.ConnectsRoom(c.RoomId)) continue;
                double ex = link.EndpointX(c.RoomId);
                bool rightEdge = ex > Layout.RoomWidth * 0.5;
                if ((rightEdge && c.X >= Layout.RoomWidth - 1.15 && inp.MoveX > 0.1) ||
                    (!rightEdge && c.X <= 1.15 && inp.MoveX < -0.1))
                {
                    TraverseLink(c, link);
                    return;
                }
            }
        }

        c.X = Math.Clamp(c.X, 1.0, Layout.RoomWidth - 1.0);

        double moved = Math.Abs(c.X - prevX);
        if (c.Grounded && moved > 1e-4)
        {
            c.StillTimer = 0.0;
            c.StepPhase += moved * 2.2;
        }
        else
        {
            c.StillTimer += dt;
        }

        // Stairs, BackDoors, Open SecretPassages & Open SideDoors via W / S
        if (c.PortalCooldown <= 0 && (inp.UpPressed || inp.DownPressed))
        {
            var nearLink = FindNearestLink(c.RoomId, c.X, Settings.InteractRange);
            if (nearLink != null && nearLink.IsUnlocked)
            {
                if (nearLink.Kind == "Stairs")
                {
                    int otherRoom = nearLink.OtherRoom(c.RoomId);
                    bool goesUp = Rooms[otherRoom].FloorLevel > Rooms[c.RoomId].FloorLevel;
                    if ((goesUp && inp.UpPressed) || (!goesUp && inp.DownPressed) || inp.UpPressed)
                    {
                        TraverseLink(c, nearLink);
                        return;
                    }
                }
                else if (nearLink.Kind == "SideDoor" && inp.UpPressed)
                {
                    if (!nearLink.IsOpen)
                    {
                        nearLink.IsOpen = true;
                        RebuildRoomOccluders();
                        EmitAudioEvent(VillaV2Simulation.EventDoorToggle, c.RoomId, nearLink.EndpointX(c.RoomId), 1.2, 1);
                    }
                    TraverseLink(c, nearLink);
                    return;
                }
                else if (nearLink.Kind is "BackDoor" or "SecretPassage" && nearLink.IsOpen && inp.UpPressed)
                {
                    if (nearLink.Kind == "SecretPassage") SecretUseCount++;
                    TraverseLink(c, nearLink);
                    return;
                }
            }
        }

        // Context-sensitive E (Use): Secret slide -> SideDoor toggle -> Lamp -> Trap set/pickup -> Stairs fallback
        if (inp.UsePressed)
            HandleUseAction(c);
    }

    private void HandleUseAction(ManorChildState c)
    {
        // Find closest furniture spot in room first so standing right at a spot (e.g. Standuhr near a door) always traps cleanly!
        ManorSpotState? bestSpot = null;
        double bestSpotDist = Settings.InteractRange;
        foreach (var s in Spots)
        {
            if (s.RoomId != c.RoomId) continue;
            double d = Math.Abs(c.X - s.X);
            if (d <= bestSpotDist) { bestSpotDist = d; bestSpot = s; }
        }

        // 1. Closed SecretPassage: start 1.5 s slide
        var nearLink = FindNearestLink(c.RoomId, c.X, Settings.InteractRange);
        double nearLinkDist = nearLink != null ? Math.Abs(c.X - nearLink.EndpointX(c.RoomId)) : double.MaxValue;
        if (nearLink != null && nearLink.Kind == "SecretPassage" && !nearLink.IsOpen && nearLinkDist <= 1.8)
        {
            if (SlidingLinkId < 0)
            {
                SlidingLinkId = nearLink.Id;
                SlidingLinkTimer = 0.0;
                EmitAudioEvent(VillaV2Simulation.EventSecretSlide, c.RoomId, nearLink.EndpointX(c.RoomId), 1.2);
            }
            return;
        }

        // 2. If standing directly on a furniture spot (closer than any door) with a trap action available, handle trap!
        bool spotCanTrap = bestSpot != null && (bestSpot.HasTrap || (TrapsCarried > 0 && SettingTrapSpotId < 0));
        if (spotCanTrap && bestSpotDist <= 1.5 && bestSpotDist < nearLinkDist)
        {
            ToggleOrStartTrapAtSpot(bestSpot!);
            return;
        }

        // 3. SideDoor: open or close
        if (nearLink != null && nearLink.Kind == "SideDoor")
        {
            nearLink.IsOpen = !nearLink.IsOpen;
            RebuildRoomOccluders();
            EmitAudioEvent(VillaV2Simulation.EventDoorToggle, c.RoomId, nearLink.EndpointX(c.RoomId), 1.2, nearLink.IsOpen ? 1 : 0);
            SetFeedback(nearLink.IsOpen ? $"Tür zu {Rooms[nearLink.OtherRoom(c.RoomId)].NameDe} geöffnet." : "Tür geschlossen — hält Licht ab, aber der Geist knallt sie zu!", 3.2);
            return;
        }

        // 4. Unlit lamp in range: light it!
        foreach (var l in Lamps)
        {
            if (l.RoomId == c.RoomId && !l.Lit && Math.Abs(c.X - l.X) <= Settings.InteractRange)
            {
                l.Lit = true;
                EmitAudioEvent(VillaV2Simulation.EventLampLit, l.RoomId, l.X, l.Y);
                SetFeedback("Lampe angezündet! Hier bist du sicher vor dem Geist.", 3.0);
                return;
            }
        }

        // 5. Furniture spot fallback within full InteractRange
        if (spotCanTrap)
        {
            ToggleOrStartTrapAtSpot(bestSpot!);
            return;
        }

        // 6. Open SecretPassage or Stairs fallback via E
        if (nearLink != null && nearLink.IsOpen && nearLink.IsUnlocked && c.PortalCooldown <= 0)
        {
            if (nearLink.Kind == "SecretPassage") SecretUseCount++;
            TraverseLink(c, nearLink);
        }
    }

    private void ToggleOrStartTrapAtSpot(ManorSpotState spot)
    {
        if (spot.HasTrap)
        {
            spot.HasTrap = false;
            TrapsCarried++;
            EmitAudioEvent(VillaV2Simulation.EventTrapPickup, spot.RoomId, spot.X, 0.2);
            SetFeedback($"Falle bei {spot.NameDe} wieder eingesammelt.", 2.5);
            return;
        }
        if (TrapsCarried > 0 && SettingTrapSpotId < 0)
        {
            SettingTrapSpotId = spot.Id;
            SettingTrapTimer = 0.0;
        }
    }

    private void TraverseLink(ManorChildState c, ManorLinkState link)
    {
        int dstRoom = link.OtherRoom(c.RoomId);
        double dstX = link.EndpointX(dstRoom);
        // Nudge slightly inward from side doors so you don't immediately bounce back
        if (link.Kind == "SideDoor")
            dstX = dstX < Layout.RoomWidth * 0.5 ? dstX + 1.0 : dstX - 1.0;

        c.RoomId = dstRoom;
        c.X = Math.Clamp(dstX, 1.4, Layout.RoomWidth - 1.4);
        c.Y = 0.0;
        c.Vx = 0.0;
        c.Vy = 0.0;
        c.PortalCooldown = 0.35;
        c.RoomFadeTimer = Settings.RoomFadeSec;
        VisitedRooms[dstRoom] = true;

        int evBit = link.Kind == "SecretPassage" ? VillaV2Simulation.EventSecretTraverse : VillaV2Simulation.EventBackDoor;
        EmitAudioEvent(evBit, dstRoom, c.X, 1.0);
    }

    private ManorLinkState? FindNearestLink(int roomId, double x, double maxRange)
    {
        ManorLinkState? best = null;
        double bestD = maxRange;
        foreach (var l in Links)
        {
            if (!l.ConnectsRoom(roomId)) continue;
            double d = Math.Abs(x - l.EndpointX(roomId));
            if (d <= bestD) { bestD = d; best = l; }
        }
        return best;
    }

    private void CheckStarPickup(ManorChildState c)
    {
        if (CollectedStars[c.RoomId]) return;
        var r = Rooms[c.RoomId];
        if (Math.Abs(c.X - r.StarX) <= 1.45 && Math.Abs((c.Y + 1.1) - r.StarY) <= 1.8)
        {
            CollectedStars[c.RoomId] = true;
            EmitAudioEvent(VillaV2Simulation.EventLampLit, c.RoomId, r.StarX, r.StarY);
            int total = CollectedStars.Count(x => x);
            SetFeedback($"Goldener Stern in {r.NameDe} gefunden! ({total}/{Rooms.Length})", 3.5);
        }
    }

    private void StepTimedActions(double dt)
    {
        if (SettingTrapSpotId >= 0)
        {
            var s = Spots[SettingTrapSpotId];
            bool p1Near = Player1.RoomId == s.RoomId && Math.Abs(Player1.X - s.X) <= Settings.InteractRange + 0.5;
            bool p2Near = Player2Active && Player2.RoomId == s.RoomId && Math.Abs(Player2.X - s.X) <= Settings.InteractRange + 0.5;
            if ((!p1Near && !p2Near) || TrapsCarried <= 0 || s.HasTrap)
            {
                SettingTrapSpotId = -1;
                SettingTrapTimer = 0.0;
            }
            else
            {
                SettingTrapTimer += dt;
                if (SettingTrapTimer >= Settings.TrapSetSec)
                {
                    s.HasTrap = true;
                    TrapsCarried--;
                    SettingTrapSpotId = -1;
                    SettingTrapTimer = 0.0;
                    EmitAudioEvent(VillaV2Simulation.EventTrapSet, s.RoomId, s.X, 0.2);

                    // If the player just placed a trap directly on the spot where the Calm ghost was hiding,
                    // startle the ghost so it slips 1 spot over (leaving bright footprints!) — turning the #1
                    // beginner confusion into an immediate "AHA! Flush it back into my trap!" moment!
                    if (GhostPhase == VillaGhostPhase.Calm && CurrentSpotId == s.Id)
                    {
                        var sameRoomNbs = s.Neighbors.Where(id => Spots[id].RoomId == s.RoomId && !Spots[id].HasTrap).ToList();
                        var fallbackNbs = s.Neighbors.Where(id => !Spots[id].HasTrap).ToList();
                        int slipTarget = sameRoomNbs.Count > 0 ? sameRoomNbs[NextInt(sameRoomNbs.Count)]
                                       : fallbackNbs.Count > 0 ? fallbackNbs[0] : -1;
                        if (slipTarget >= 0)
                        {
                            ghostPath.Clear();
                            ghostPath.Add(slipTarget);
                            ghostPathStep = 0;
                            GhostRevealFlashTimer = 1.1;
                            EmitAudioEvent(VillaV2Simulation.EventGhostSound, GhostRoomId, GhostX, GhostY);
                            string sideHint = Spots[slipTarget].X > s.X ? "rechts daneben" : "links daneben";
                            SetFeedback($"Huch! Der Geist war HIER und huscht zu {Spots[slipTarget].NameDe}! Geh {sideHint} und scheuche ihn mit Linksklick in deine Falle!", 6.0);
                            SetPartnerSpeech($"Er huscht zu {Spots[slipTarget].NameDe}!", 4.0);
                        }
                    }
                    else
                    {
                        SetFeedback($"Falle bei {s.NameDe} scharf! Geh auf die andere Seite vom Geist und scheuche ihn mit Linksklick hinein!", 5.0);
                        SetPartnerSpeech("Falle scharf!", 2.5);
                    }
                }
            }
        }

        if (SlidingLinkId >= 0)
        {
            var l = Links[SlidingLinkId];
            bool p1Near = l.ConnectsRoom(Player1.RoomId) && Math.Abs(Player1.X - l.EndpointX(Player1.RoomId)) <= Settings.InteractRange + 0.6;
            bool p2Near = Player2Active && l.ConnectsRoom(Player2.RoomId) && Math.Abs(Player2.X - l.EndpointX(Player2.RoomId)) <= Settings.InteractRange + 0.6;
            if ((!p1Near && !p2Near) || l.IsOpen)
            {
                SlidingLinkId = -1;
                SlidingLinkTimer = 0.0;
            }
            else
            {
                SlidingLinkTimer += dt;
                l.SlideFraction = Math.Clamp(SlidingLinkTimer / Math.Max(0.1, Settings.SecretSlideSec), 0.0, 1.0);
                if (SlidingLinkTimer >= Settings.SecretSlideSec)
                {
                    l.IsOpen = true;
                    l.SlideFraction = 1.0;
                    SlidingLinkId = -1;
                    SlidingLinkTimer = 0.0;
                    SetFeedback("Geheimgang entdeckt! Nur ihr Kinder könnt ihn nutzen — der Geist nicht!", 4.8);
                    SetPartnerSpeech("Geheimgang offen!", 3.0);
                }
            }
        }
    }

    // -------------------------------------------------------------------------
    // Smart Computer Partner & Multi-Room Pathing (SteerChildTo)
    // -------------------------------------------------------------------------

    private VillaV2PlayerInput ComputePartnerInput(double dt)
    {
        if (PartnerWaiting)
            return new VillaV2PlayerInput(InstrumentHeld: true);

        // Immediately stop walking and listen with the Ear Trumpet when Player 1 raises instruments in the same room!
        if (Player1.InstrumentHeld && Player2.RoomId == Player1.RoomId)
        {
            partnerStuckTimer = 0.0;
            return new VillaV2PlayerInput(InstrumentHeld: true);
        }

        double desiredX = Math.Clamp(Player1.X - Player1.Facing * Settings.PartnerFollowDistance, 1.8, Layout.RoomWidth - 1.8);
        if (Player2.RoomId == Player1.RoomId && Math.Abs(Player2.X - desiredX) <= 0.7)
        {
            partnerStuckTimer = 0.0;
            return new VillaV2PlayerInput(InstrumentHeld: true);
        }

        // Stuck safety hop (matches v1/v2 spec!)
        if (Player2.RoomId == partnerLastRoomId && Math.Abs(Player2.X - partnerLastX) < 0.05)
        {
            partnerStuckTimer += dt;
            if (partnerStuckTimer >= Settings.PartnerStuckHopSec)
            {
                partnerStuckTimer = 0.0;
                Player2.RoomId = Player1.RoomId;
                Player2.X = desiredX;
                Player2.Y = 0.0;
                EmitAudioEvent(VillaV2Simulation.EventPartnerPuff, Player2.RoomId, Player2.X, 1.0);
                return new VillaV2PlayerInput(InstrumentHeld: true);
            }
        }
        else
        {
            partnerStuckTimer = 0.0;
            partnerLastX = Player2.X;
            partnerLastRoomId = Player2.RoomId;
        }

        return SteerChildTo(Player2, Player1.RoomId, desiredX, allowSecrets: true);
    }

    /// <summary>
    /// Navigates a child cleanly across any room, SideDoor, Staircase, or open SecretPassage
    /// using BFS on the room graph (never reads hidden ghost data!).
    /// </summary>
    public VillaV2PlayerInput SteerChildTo(ManorChildState c, int targetRoomId, double targetX, bool allowSecrets)
    {
        if (c.RoomId == targetRoomId)
        {
            double dx = targetX - c.X;
            return Math.Abs(dx) > 0.45
                ? new VillaV2PlayerInput(MoveX: Math.Sign(dx))
                : new VillaV2PlayerInput();
        }

        // BFS to find first link toward targetRoomId
        int nRooms = Rooms.Length;
        var prevRoom = new int[nRooms];
        var prevLink = new int[nRooms];
        Array.Fill(prevRoom, -1);
        Array.Fill(prevLink, -1);
        var q = new Queue<int>();
        prevRoom[c.RoomId] = c.RoomId;
        q.Enqueue(c.RoomId);

        while (q.Count > 0)
        {
            int cur = q.Dequeue();
            if (cur == targetRoomId) break;
            foreach (var l in Links)
            {
                if (!l.ConnectsRoom(cur) || !l.IsUnlocked) continue;
                if (l.Kind == "SecretPassage" && (!allowSecrets || !l.IsOpen)) continue;
                int nxt = l.OtherRoom(cur);
                if (prevRoom[nxt] != -1) continue;
                prevRoom[nxt] = cur;
                prevLink[nxt] = l.Id;
                q.Enqueue(nxt);
            }
        }

        if (prevRoom[targetRoomId] == -1) return default;

        // Backtrack to the link leaving c.RoomId
        int stepRoom = targetRoomId;
        int firstLinkId = -1;
        while (stepRoom != c.RoomId)
        {
            firstLinkId = prevLink[stepRoom];
            stepRoom = prevRoom[stepRoom];
        }
        if (firstLinkId < 0) return default;

        var link = Links[firstLinkId];
        double ex = link.EndpointX(c.RoomId);
        double dist = Math.Abs(ex - c.X);
        if (dist <= 1.25)
        {
            if (link.Kind == "SideDoor" && !link.IsOpen)
                return new VillaV2PlayerInput(UsePressed: true);
            return new VillaV2PlayerInput(UpPressed: true, DownPressed: true);
        }
        return new VillaV2PlayerInput(MoveX: Math.Sign(ex - c.X));
    }

    // -------------------------------------------------------------------------
    // Ghost AI, Frightening, Footprints & Tug-of-War
    // -------------------------------------------------------------------------

    private void StepGhost(in VillaV2PlayerInput p1In, double dt)
    {
        if (FrightCooldown > 0) FrightCooldown = Math.Max(0, FrightCooldown - dt);
        if (GhostRevealFlashTimer > 0) GhostRevealFlashTimer = Math.Max(0, GhostRevealFlashTimer - dt);
        if (PostHuntBreakTimer > 0) PostHuntBreakTimer = Math.Max(0, PostHuntBreakTimer - dt);

        // Check if Player 1's focused narrow beam hits the ghost in the same room
        // During Tug-of-War, use a generous Rope-of-Light lock cone so holding on feels fair & exciting!
        GhostInBeam = Player1.RoomId == GhostRoomId && Player1.BeamHeld &&
                      (GhostPhase == VillaGhostPhase.TrappedTugOfWar
                          ? IsPointInTugBeam(Player1, GhostX, GhostY)
                          : IsPointInNarrowBeam(Player1, GhostX, GhostY, Settings.GhostRadius + 0.65));

        if (GhostPhase == VillaGhostPhase.Calm && GhostInBeam && FrightCooldown <= 0)
        {
            TriggerFright();
            return;
        }

        // Subtle diegetic furniture shiver / cold mist wisp when Player 1 is in the ghost's room (never reveals ghost sprite!)
        if (GhostPhase == VillaGhostPhase.Calm && Player1.RoomId == GhostRoomId && Math.Abs(Player1.X - GhostX) <= 10.5)
        {
            localTracePulseTimer -= dt;
            if (localTracePulseTimer <= 0)
            {
                Spots[CurrentSpotId].TraceTimer = Math.Max(Spots[CurrentSpotId].TraceTimer, 2.4);
                localTracePulseTimer = 2.6;
            }
        }

        // Periodic calm ghost sigh
        ghostSoundTimer -= dt;
        if (ghostSoundTimer <= 0 && GhostPhase == VillaGhostPhase.Calm)
        {
            EmitGhostSoundSign(VillaSignKind.GhostSound, VillaV2Simulation.EventGhostSound);
            ghostSoundTimer = NextDouble(Settings.GhostSoundMinSec, Settings.GhostSoundMaxSec);
        }

        // Periodic disturbance (blows out a lit lamp or slams a door)
        ghostDisturbanceTimer -= dt;
        if (ghostDisturbanceTimer <= 0 && GhostPhase == VillaGhostPhase.Calm)
        {
            TriggerDisturbance();
            ghostDisturbanceTimer = NextDouble(Settings.GhostDisturbanceMinSec, Settings.GhostDisturbanceMaxSec);
        }

        switch (GhostPhase)
        {
            case VillaGhostPhase.Calm:
                StepGhostCalm(dt);
                break;

            case VillaGhostPhase.Fleeing:
                StepGhostFleeing(dt);
                break;

            case VillaGhostPhase.Hunting:
                StepGhostHunting(dt);
                break;

            case VillaGhostPhase.TrappedTugOfWar:
                StepGhostTugOfWar(p1In, dt);
                break;
        }
    }

    private void StepGhostCalm(double dt)
    {
        if (ghostPath.Count > 0 && ghostPathStep < ghostPath.Count)
        {
            int dstId = ghostPath[ghostPathStep];
            var dst = Spots[dstId];
            if (dst.HasTrap) { ghostPath.Clear(); ghostStayTimer = 2.0; return; }

            if (MoveGhostTowardSpot(dst, dt, Settings.GhostTravelSecPerSpot))
            {
                CurrentSpotId = dstId;
                Spots[dstId].TraceTimer = 5.0; // Subtle animated furniture trace!
                ghostPathStep++;
                if (ghostPathStep >= ghostPath.Count)
                {
                    ghostPath.Clear();
                    ghostStayTimer = NextDouble(Settings.GhostStayMinSec, Settings.GhostStayMaxSec);
                }
            }
        }
        else
        {
            ghostStayTimer -= dt;
            var cur = Spots[CurrentSpotId];
            GhostRoomId = cur.RoomId;
            GhostX = cur.X + Math.Sin(Time * 1.4) * 0.25;
            GhostY = cur.Y + 1.15 + Math.Sin(Time * 2.1) * 0.14;
            if (ghostStayTimer <= 0)
                PlanNextCalmGhostPath();
        }
    }

    private bool MoveGhostTowardSpot(ManorSpotState dst, double dt, double secPerSpot)
    {
        double speed = 15.0 / Math.Max(0.5, secPerSpot);
        if (GhostRoomId != dst.RoomId)
        {
            // Find the link between GhostRoomId and dst.RoomId
            var link = Links.FirstOrDefault(l => l.GhostCanUse && l.ConnectsRoom(GhostRoomId) && l.ConnectsRoom(dst.RoomId));
            double exitX = link != null ? link.EndpointX(GhostRoomId) : Layout.RoomWidth * 0.5;
            double dx = exitX - GhostX;
            double step = speed * dt;
            if (Math.Abs(dx) <= step + 0.15)
            {
                if (link != null && link.Kind == "SideDoor")
                {
                    link.SlamTimer = 1.5;
                    DoorSlamCount++;
                    EmitGhostSoundSign(VillaSignKind.DoorSlam, VillaV2Simulation.EventDoorSlam);
                }
                GhostRoomId = dst.RoomId;
                GhostX = link != null ? link.EndpointX(dst.RoomId) : dst.X;
                GhostY = 1.15;
                ghostFootprintAccum = 0;
            }
            else
            {
                GhostX += Math.Sign(dx) * step;
                DropGhostFootprint(Math.Sign(dx), step);
            }
            return false;
        }
        else
        {
            double dx = dst.X - GhostX;
            double step = speed * dt;
            if (Math.Abs(dx) <= step + 0.12)
            {
                GhostX = dst.X;
                GhostY = dst.Y + 1.15;
                return true;
            }
            GhostX += Math.Sign(dx) * step;
            GhostY = dst.Y + 1.15 + Math.Sin(Time * 4.5) * 0.12;
            DropGhostFootprint(Math.Sign(dx), step);
            return false;
        }
    }

    private void DropGhostFootprint(double dirX, double moved)
    {
        ghostFootprintAccum += moved;
        if (ghostFootprintAccum >= Settings.FootprintStrideUnits)
        {
            ghostFootprintAccum -= Settings.FootprintStrideUnits;
            ghostFootprintLeft = !ghostFootprintLeft;
            Footprints.Add(new ManorFootprint
            {
                RoomId = GhostRoomId,
                X = GhostX,
                Y = 0.0,
                DirX = dirX,
                IsLeft = ghostFootprintLeft,
                Age = 0.0,
                MaxAge = Settings.FootprintFadeSec
            });
        }
    }

    private void PlanNextCalmGhostPath()
    {
        var candidates = FavoriteSpotIds.Where(id => id != CurrentSpotId && !Spots[id].HasTrap).ToList();
        if (candidates.Count == 0)
            candidates = Spots.Where(s => s.Id != CurrentSpotId && !s.HasTrap).Select(s => s.Id).ToList();
        if (candidates.Count == 0) { ghostStayTimer = 4.0; return; }

        int goal = candidates[NextInt(candidates.Count)];
        var prev = new int[Spots.Length];
        Array.Fill(prev, -1);
        var q = new Queue<int>();
        prev[CurrentSpotId] = CurrentSpotId;
        q.Enqueue(CurrentSpotId);

        while (q.Count > 0)
        {
            int cur = q.Dequeue();
            if (cur == goal) break;
            foreach (int nb in Spots[cur].Neighbors)
            {
                if (prev[nb] != -1 || Spots[nb].HasTrap) continue;
                prev[nb] = cur;
                q.Enqueue(nb);
            }
        }
        if (prev[goal] == -1) { ghostStayTimer = 4.0; return; }

        ghostPath.Clear();
        int step = goal;
        while (step != CurrentSpotId) { ghostPath.Add(step); step = prev[step]; }
        ghostPath.Reverse();
        ghostPathStep = 0;
    }

    private void TriggerFright()
    {
        FrightCount++;
        FrightCooldown = Settings.GhostFrightCooldownSec;
        GhostRevealFlashTimer = 1.4;
        EmitAudioEvent(VillaV2Simulation.EventGhostFright, GhostRoomId, GhostX, GhostY);
        RecordSign();

        int anchorId = FindNearestSpotInRoom(GhostRoomId, GhostX);
        var anchor = Spots[anchorId];
        var (p1gx, p1gy) = ToGlobalPos(Player1.RoomId, Player1.X, Player1.Y);
        var (agx, agy) = ToGlobalPos(anchor.RoomId, anchor.X, anchor.Y);
        double awayX = agx - p1gx;
        double awayY = agy - p1gy;

        var unblocked = new List<int>();
        var unblockedAway = new List<int>();
        foreach (int nid in anchor.Neighbors)
        {
            var nb = Spots[nid];
            bool blocked = IsNeighborBlockedByChild(anchor, nb, Player1) || IsNeighborBlockedByChild(anchor, nb, Player2);
            if (blocked) continue;
            unblocked.Add(nid);
            var (ngx, ngy) = ToGlobalPos(nb.RoomId, nb.X, nb.Y);
            double dot = (ngx - agx) * awayX + (ngy - agy) * awayY;
            if (dot > 0.1) unblockedAway.Add(nid);
        }

        // In Easy Mode, reward trapping a neighboring escape spot cleanly — even near room edges!
        // Only refuse a trapped neighbor if Player 1 is standing directly on top of that trapped spot.
        var trappedAway = unblockedAway.Where(id => Spots[id].HasTrap).ToList();
        var trappedUnblocked = unblocked.Where(id => Spots[id].HasTrap &&
            !(Player1.RoomId == Spots[id].RoomId && Math.Abs(Player1.X - Spots[id].X) < 2.2)).ToList();
        if (Settings.EasyMode && trappedAway.Count > 0)
            fleeTargetSpotId = trappedAway[0];
        else if (Settings.EasyMode && trappedUnblocked.Count > 0)
            fleeTargetSpotId = trappedUnblocked[0];
        else if (unblockedAway.Count > 0)
            fleeTargetSpotId = unblockedAway[NextInt(unblockedAway.Count)];
        else if (unblocked.Count > 0)
            fleeTargetSpotId = unblocked[NextInt(unblocked.Count)];
        else
            fleeTargetSpotId = anchor.Neighbors[0];

        GhostPhase = VillaGhostPhase.Fleeing;
    }

    private bool IsNeighborBlockedByChild(ManorSpotState from, ManorSpotState to, ManorChildState c)
    {
        if (to.HasTrap) return false; // Never accidentally bounce a frightened ghost away from an armed trap!
        if (c.RoomId == to.RoomId && Math.Abs(c.X - to.X) <= Settings.ChildBlockRadius) return true;
        if (from.RoomId == to.RoomId && c.RoomId == from.RoomId)
        {
            double minX = Math.Min(from.X, to.X) - 1.2;
            double maxX = Math.Max(from.X, to.X) + 1.2;
            if (c.X >= minX && c.X <= maxX && (c.X - from.X) * Math.Sign(to.X - from.X) > -0.8)
                return true;
        }
        return false;
    }

    private void StepGhostFleeing(double dt)
    {
        var dst = Spots[fleeTargetSpotId];
        if (MoveGhostTowardSpot(dst, dt, 15.0 / Settings.GhostFleeSpeed))
        {
            CurrentSpotId = dst.Id;
            if (dst.HasTrap)
            {
                dst.HasTrap = false;
                TrappedSpotId = dst.Id;
                TrapSnapCount++;
                GhostPhase = VillaGhostPhase.TrappedTugOfWar;
                TugProgressSec = 0.0;
                TugBeamLostTimer = 0.0;
                TugArrivalTimer = Settings.TugArrivalGraceSec;
                TugEngaged = false;
                TugLungeState = 0;
                tugAnchorX = dst.X;
                tugAnchorY = dst.Y + 1.2;
                tugLungeTimer = NextDouble(Settings.TugLungeIntervalMinSec, Settings.TugLungeIntervalMaxSec);

                // Feel juice: short freeze, screen shake, sparks, bell!
                HitStopTimer = 0.12;
                ScreenShakeTimer = 0.38;
                SparkBurstTimer = 0.75;
                SparkBurstRoomId = dst.RoomId;
                SparkBurstX = dst.X;
                SparkBurstY = 1.0;

                EmitAudioEvent(VillaV2Simulation.EventTrapSnap, dst.RoomId, dst.X, 1.0);
                string rName = Rooms[dst.RoomId].NameDe;
                SetFeedback($"FALLE ZUGESCHNAPPT in {rName}! Halte Linksklick auf den Geist!", 5.0);
                SetPartnerSpeech($"Gefangen in {rName}!", 3.5);
            }
            else
            {
                // First time in Easy Mode if the player accidentally shines before placing ANY trap:
                // show a friendly guiding message instead of immediately taking a flame & hunting!
                bool anyTrapArmed = Spots.Any(s => s.HasTrap);
                if (Settings.EasyMode && !anyTrapArmed && !freeNoTrapWarningUsed)
                {
                    freeNoTrapWarningUsed = true;
                    GhostPhase = VillaGhostPhase.Calm;
                    ghostStayTimer = NextDouble(Settings.GhostStayMinSec * 0.8, Settings.GhostStayMaxSec);
                    SetFeedback("Aufgescheucht — aber noch keine Falle gestellt! Stelle zuerst mit [E] eine Falle am Nachbar-Versteck!", 6.0);
                    SetPartnerSpeech("Erst [E] Falle stellen!", 3.5);
                    return;
                }

                LoseFlame();
                SetFeedback("Entwischt! Stelle erst die Falle am Nachbar-Versteck, dann scheuche ihn hinein!", 5.5, warning: true);
                Player1.FrightPoseTimer = 0.75;
                if (Outcome == VillaRoundOutcome.InProgress)
                {
                    if (PostHuntBreakTimer <= 0)
                    {
                        GhostPhase = VillaGhostPhase.Hunting;
                        HuntTimer = Settings.GhostHuntDurationSec;
                    }
                    else
                    {
                        GhostPhase = VillaGhostPhase.Calm;
                        ghostStayTimer = NextDouble(Settings.GhostStayMinSec * 0.6, Settings.GhostStayMaxSec * 0.8);
                    }
                }
            }
        }
    }

    private void StepGhostHunting(double dt)
    {
        RecordSign();
        HuntTimer -= dt;
        if (HuntTimer <= 0)
        {
            GhostPhase = VillaGhostPhase.Calm;
            PostHuntBreakTimer = Settings.GhostPostHuntBreakSec;
            EmitAudioEvent(VillaV2Simulation.EventHuntOver, GhostRoomId, GhostX, GhostY);
            SetFeedback("Der Geist hat sich wieder beruhigt.", 3.0);
            return;
        }

        // If Player 1 is safe under a lit lamp, ghost paces outside the light pool
        bool p1Safe = IsChildInLitLamp(Player1);
        if (GhostRoomId != Player1.RoomId)
        {
            var targetSpot = Spots.FirstOrDefault(s => s.RoomId == Player1.RoomId) ?? Spots[CurrentSpotId];
            MoveGhostTowardSpot(targetSpot, dt, 15.0 / Settings.GhostHuntSpeed);
            return;
        }

        double dx = Player1.X - GhostX;
        double dist = Math.Abs(dx);
        if (!p1Safe && dist <= 1.15)
        {
            LoseFlame();
            Player1.FrightPoseTimer = 0.9;
            if (Outcome == VillaRoundOutcome.InProgress)
            {
                GhostPhase = VillaGhostPhase.Calm;
                PostHuntBreakTimer = Settings.GhostPostHuntBreakSec;
                EmitAudioEvent(VillaV2Simulation.EventHuntOver, GhostRoomId, GhostX, GhostY);
                SetFeedback("Buh! Eine Flamme verloren — eine brennende Lampe schützt dich!", 4.5, warning: true);
            }
            return;
        }

        if (!p1Safe)
            GhostX = Math.Clamp(GhostX + Math.Sign(dx) * Settings.GhostHuntSpeed * dt, 1.2, Layout.RoomWidth - 1.2);
        else
            GhostX = Math.Clamp(GhostX - Math.Sign(dx == 0 ? 1 : dx) * Settings.GhostHuntSpeed * 0.45 * dt, 1.2, Layout.RoomWidth - 1.2);
        GhostY = 1.2 + Math.Sin(Time * 8.0) * 0.18;
    }

    private void StepGhostTugOfWar(in VillaV2PlayerInput p1In, double dt)
    {
        RecordSign();
        if (!TugEngaged)
        {
            if (GhostInBeam)
            {
                TugEngaged = true;
                TugBeamLostTimer = 0.0;
            }
            else
            {
                TugArrivalTimer -= dt;
                GhostX = tugAnchorX + Math.Sin(Time * 15.0) * 0.25;
                GhostY = tugAnchorY + Math.Cos(Time * 12.0) * 0.14;
                if (TugArrivalTimer <= 0) BreakFreeFromTug();
                return;
            }
        }

        tugLungeTimer -= dt;
        if (TugLungeState == 0)
        {
            GhostX = MoveToward(GhostX, tugAnchorX + Math.Sin(Time * 6.0) * 0.35, dt * 4.5);
            GhostY = MoveToward(GhostY, tugAnchorY + Math.Sin(Time * 4.5) * 0.18, dt * 3.5);
            if (tugLungeTimer <= 0)
            {
                TugLungeState = 1;
                TugLungeDir = NextInt(2) == 0 ? -1 : 1;
                tugLungeTimer = Settings.TugLeanSec;
                EmitAudioEvent(VillaV2Simulation.EventTugLean, GhostRoomId, GhostX, GhostY, aux: TugLungeDir);
            }
        }
        else if (TugLungeState == 1)
        {
            GhostX = MoveToward(GhostX, tugAnchorX + TugLungeDir * 0.75, dt * 4.0);
            GhostY = MoveToward(GhostY, tugAnchorY + 0.20, dt * 3.0);
            if (tugLungeTimer <= 0) { TugLungeState = 2; tugLungeTimer = Settings.TugLungeSec; }
        }
        else
        {
            bool countering = (p1In.MoveX * TugLungeDir) < -0.2;
            double shift = countering ? Settings.TugLungeShiftUnits * 0.55 : Settings.TugLungeShiftUnits;
            GhostX = MoveToward(GhostX, Math.Clamp(tugAnchorX + TugLungeDir * shift, 1.4, Layout.RoomWidth - 1.4), dt * 8.0);
            GhostY = MoveToward(GhostY, tugAnchorY + Math.Sin(Time * 18.0) * 0.22, dt * 5.0);
            if (Player1.RoomId == GhostRoomId)
            {
                double pull = (countering ? 0.35 : 1.0) * Settings.TugPullStrength * TugLungeDir * dt;
                Player1.X = Math.Clamp(Player1.X + pull, 1.2, Layout.RoomWidth - 1.2);
            }
            if (tugLungeTimer <= 0)
            {
                TugLungeState = 0;
                tugLungeTimer = NextDouble(Settings.TugLungeIntervalMinSec, Settings.TugLungeIntervalMaxSec);
            }
        }

        if (GhostInBeam)
        {
            TugBeamLostTimer = 0.0;
            bool countering = TugLungeState == 2 && (p1In.MoveX * TugLungeDir) < -0.2;
            TugProgressSec += dt * (countering ? Settings.TugCounterBonus : 1.0);
            if (TugProgressSec >= Settings.TugDurationSec)
            {
                GhostPhase = VillaGhostPhase.Caught;
                Outcome = VillaRoundOutcome.Won;
                Player1.CheerTimer = 4.0;
                Player2.CheerTimer = 4.0;
                SparkBurstTimer = 2.0;
                SparkBurstRoomId = GhostRoomId;
                SparkBurstX = GhostX;
                SparkBurstY = GhostY;
                EmitAudioEvent(VillaV2Simulation.EventGhostCaught, GhostRoomId, GhostX, GhostY);
                SetFeedback($"Hurra! {CurrentNight.GhostNameDe} gefangen!", 8.0);
                SetPartnerSpeech("Geschafft! Super Teamarbeit!", 6.0);
            }
        }
        else
        {
            TugBeamLostTimer += dt;
            if (TugBeamLostTimer >= Settings.TugBeamGraceSec) BreakFreeFromTug();
        }
    }

    private void BreakFreeFromTug()
    {
        LoseFlame();
        if (Outcome == VillaRoundOutcome.InProgress)
        {
            GhostPhase = VillaGhostPhase.Calm;
            FrightCooldown = Settings.GhostFrightCooldownSec;
            TugEngaged = false;
            TugLungeState = 0;
            TrappedSpotId = -1;
            TrapsCarried = Math.Min(Settings.MaxTraps, TrapsCarried + 1);
            SetFeedback("Losgerissen! Halte Linksklick durchgehend auf den Geist.", 5.0, warning: true);
        }
    }

    private void LoseFlame()
    {
        Flames = Math.Max(0, Flames - 1);
        EmitAudioEvent(VillaV2Simulation.EventFlameLost, Player1.RoomId, Player1.X, 1.0);
        if (Flames <= 0)
        {
            GhostPhase = VillaGhostPhase.Lost;
            Outcome = VillaRoundOutcome.Lost;
            ExtraHints++;
            foreach (var l in Lamps) l.Lit = false; // Gentle lights-out on mild loss!
            SetFeedback("Fast geschafft! Alle Lampen sind aus — drücke R für einen neuen Versuch mit Extra-Tipp!", 10.0, warning: true);
        }
    }

    private void TriggerDisturbance()
    {
        var litNear = Lamps.Where(l => l.Lit && l.RoomId == GhostRoomId).ToList();
        if (litNear.Count > 0)
        {
            var l = litNear[NextInt(litNear.Count)];
            l.Lit = false;
            EmitGhostSoundSign(VillaSignKind.LampBlowout, VillaV2Simulation.EventLampBlowout);
            return;
        }
        var roomDoors = Links.Where(l => l.Kind == "SideDoor" && l.ConnectsRoom(GhostRoomId)).ToList();
        if (roomDoors.Count > 0)
        {
            var d = roomDoors[NextInt(roomDoors.Count)];
            d.SlamTimer = 1.5;
            DoorSlamCount++;
            EmitGhostSoundSign(VillaSignKind.DoorSlam, VillaV2Simulation.EventDoorSlam);
            return;
        }
        EmitGhostSoundSign(VillaSignKind.GhostSound, VillaV2Simulation.EventGhostSound);
    }

    private void EmitGhostSoundSign(VillaSignKind kind, int eventBit)
    {
        var (p1gx, p1gy) = ToGlobalPos(Player1.RoomId, Player1.X, Player1.Y);
        var (ggx, ggy) = ToGlobalPos(GhostRoomId, GhostX, GhostY);
        double dx = ggx - p1gx, dy = ggy - p1gy;
        double dist = Math.Sqrt(dx * dx + dy * dy);
        double pan = Math.Clamp(dx / 28.0, -1.0, 1.0);
        double loud = Math.Clamp(1.0 - dist / 65.0, 0.22, 1.0);
        LastSound = new(kind, pan, loud, Time, GhostRoomId);
        LastSoundVertical = dy > 3.0 ? 1 : dy < -3.0 ? -1 : 0;

        string verb = kind switch
        {
            VillaSignKind.DoorSlam => "Tür knallt",
            VillaSignKind.LampBlowout => "Lampe erlischt",
            _ => Player1.RoomId == GhostRoomId ? "Leises Rascheln" : "Leises Seufzen"
        };
        string where;
        if (Player1.RoomId == GhostRoomId)
            where = dx < -2.2 ? "hier im Raum (links)" : dx > 2.2 ? "hier im Raum (rechts)" : "direkt hier im Raum!";
        else if (LastSoundVertical > 0)
            where = dx < -4.0 ? "von oben links" : dx > 4.0 ? "von oben rechts" : "von oben";
        else if (LastSoundVertical < 0)
            where = dx < -4.0 ? "von unten links" : dx > 4.0 ? "von unten rechts" : "von unten";
        else
            where = dx < 0 ? "von links (Nachbarraum)" : "von rechts (Nachbarraum)";

        LastSoundLabelDe = $"♪ {verb} {where}";
        RecordSign();
        EmitAudioEvent(eventBit, GhostRoomId, GhostX, GhostY);
    }

    private void RecordSign() => lastSignTime = Time;

    public bool IsChildInLitLamp(ManorChildState c)
    {
        foreach (var l in Lamps)
            if (l.Lit && l.RoomId == c.RoomId && Math.Abs(c.X - l.X) <= Settings.LampSafeRadius)
                return true;
        return false;
    }

    public bool IsPointLitInRoom(int roomId, double x, double y)
    {
        foreach (var l in Lamps)
            if (l.Lit && l.RoomId == roomId && Math.Abs(x - l.X) <= Settings.LampSafeRadius)
                return true;
        if (Player1.RoomId == roomId)
        {
            if (Math.Abs(x - Player1.X) <= Settings.WideGlowRadius) return true;
            if (Player1.BeamHeld && IsPointInNarrowBeam(Player1, x, y, 0.9)) return true;
        }
        if (Player2Active && Player2.RoomId == roomId && Math.Abs(x - Player2.X) <= Settings.WideGlowRadius)
            return true;
        return false;
    }

    private bool IsPointInNarrowBeam(ManorChildState c, double tx, double ty, double tol)
    {
        double ox = c.X, oy = c.Y + 1.05;
        double dx = tx - ox, dy = ty - oy;
        double dist = Math.Sqrt(dx * dx + dy * dy);
        if (dist > Settings.BeamRange + tol) return false;
        if (dist <= Settings.BeamFocusAuraRadius + tol) return true;
        double ang = Math.Atan2(dy, dx);
        double diff = Math.Abs(Math.Atan2(Math.Sin(ang - c.AimAngleRad), Math.Cos(ang - c.AimAngleRad)));
        double half = Settings.BeamHalfAngleRad + Math.Atan2(tol, Math.Max(0.5, dist));
        return diff <= half;
    }

    /// <summary>Generous Rope-of-Light lock cone during Tug-of-War so tracking a lunging ghost feels responsive and fair.</summary>
    private bool IsPointInTugBeam(ManorChildState c, double tx, double ty)
    {
        double ox = c.X, oy = c.Y + 1.05;
        double dx = tx - ox, dy = ty - oy;
        double dist = Math.Sqrt(dx * dx + dy * dy);
        if (dist > 17.5) return false;
        if (dist <= 3.0) return true;
        double ang = Math.Atan2(dy, dx);
        double diff = Math.Abs(Math.Atan2(Math.Sin(ang - c.AimAngleRad), Math.Cos(ang - c.AimAngleRad)));
        double half = 0.48 + Math.Atan2(Settings.GhostRadius + 1.35, Math.Max(0.5, dist));
        return diff <= half;
    }

    private void UpdateInstruments()
    {
        var (p1gx, p1gy) = ToGlobalPos(Player1.RoomId, Player1.X, Player1.Y + 0.9);
        var (ggx, ggy) = ToGlobalPos(GhostRoomId, GhostX, GhostY);
        double dy = (ggy - p1gy) * Settings.ThermoFloorPenalty;
        double d = Math.Sqrt((ggx - p1gx) * (ggx - p1gx) + dy * dy);
        ThermometerStep = d <= Settings.ThermoStep3MaxDist ? 3
                        : d <= Settings.ThermoStep2MaxDist ? 2
                        : d <= Settings.ThermoStep1MaxDist ? 1 : 0;

        EarReady = Player2.StillTimer >= Settings.EarTrumpetStillSec;
        if (EarReady)
        {
            var (p2gx, p2gy) = ToGlobalPos(Player2.RoomId, Player2.X, Player2.Y + 0.9);
            double edx = ggx - p2gx;
            double edy = ggy - p2gy;
            if (Player2.RoomId == GhostRoomId && Math.Abs(edx) <= 3.4)
                EarReading = EarDirection.Here;
            else
            {
                int sx = Math.Abs(edx) > 2.8 ? Math.Sign(edx) : 0;
                int sy = Math.Abs(edy) > 3.0 ? Math.Sign(edy) : 0;
                EarReading = (sx, sy) switch
                {
                    (0, > 0) => EarDirection.Up, (0, < 0) => EarDirection.Down,
                    (> 0, 0) => EarDirection.Right, (< 0, 0) => EarDirection.Left,
                    (> 0, > 0) => EarDirection.UpRight, (< 0, > 0) => EarDirection.UpLeft,
                    (> 0, < 0) => EarDirection.DownRight, (< 0, < 0) => EarDirection.DownLeft,
                    _ => EarDirection.Here
                };
            }

            // Helpful, room-aware German partner speech bubble when Player 1 raises instruments!
            if (Player1.InstrumentHeld && !Player2Active && PartnerSpeechTimer <= 0.1)
            {
                bool sameRoom = Player2.RoomId == GhostRoomId;
                string line = EarReading switch
                {
                    EarDirection.Here => "Psst — direkt hier! EISKALT!",
                    EarDirection.Left => sameRoom ? "Hier im Raum — weiter links!" : "Ich höre ihn links nebenan!",
                    EarDirection.Right => sameRoom ? "Hier im Raum — weiter rechts!" : "Ich höre ihn rechts nebenan!",
                    EarDirection.Up => "Er ist direkt über uns (oben)!",
                    EarDirection.UpLeft => "Es kommt von oben links!",
                    EarDirection.UpRight => "Es kommt von oben rechts!",
                    EarDirection.Down => "Er ist direkt unter uns (unten)!",
                    EarDirection.DownLeft => "Es kommt von unten links!",
                    EarDirection.DownRight => "Es kommt von unten rechts!",
                    _ => "Ganz still..."
                };
                SetPartnerSpeech(line, 2.2);
            }
        }
        else
        {
            EarReading = EarDirection.None;
        }
    }

    private int FindNearestSpotInRoom(int roomId, double x)
    {
        int best = CurrentSpotId;
        double bestD = double.MaxValue;
        foreach (var s in Spots)
        {
            if (s.RoomId != roomId) continue;
            double d = Math.Abs(s.X - x);
            if (d < bestD) { bestD = d; best = s.Id; }
        }
        return best;
    }

    private static double MoveToward(double a, double b, double maxDelta) =>
        Math.Abs(b - a) <= maxDelta ? b : a + Math.Sign(b - a) * maxDelta;

    // -------------------------------------------------------------------------
    // Per-room geometry3Sharp visibility polygons & spatial sound snapshot
    // -------------------------------------------------------------------------

    private void RebuildRoomOccluders()
    {
        double w = Layout.RoomWidth, h = Layout.RoomHeight;
        for (int r = 0; r < Rooms.Length; r++)
        {
            var polys = roomLightOccluders[r];
            polys.Clear();
            // Outer room walls as thin Polygon2d rectangles so VisibilityPolygon2d clips cleanly
            polys.Add(Polygon2d.MakeRectangle(new Vector2d(w * 0.5, -0.25), w + 1.0, 0.5));
            polys.Add(Polygon2d.MakeRectangle(new Vector2d(w * 0.5, h + 0.25), w + 1.0, 0.5));
            polys.Add(Polygon2d.MakeRectangle(new Vector2d(-0.25, h * 0.5), 0.5, h + 1.0));
            polys.Add(Polygon2d.MakeRectangle(new Vector2d(w + 0.25, h * 0.5), 0.5, h + 1.0));
        }
    }

    public void RecomputeVisibility()
    {
        P1Visibility = ComputeChildVisibility(Player1);
        if (Player2Active)
            P2Visibility = ComputeChildVisibility(Player2);
    }

    private Polygon2d ComputeChildVisibility(ManorChildState c)
    {
        var origin = new Vector2d(c.X, c.Y + 1.05);
        double radius = c.BeamHeld ? Settings.BeamRange : Settings.WideGlowRadius;
        return VisibilityPolygon2d.Compute(origin, roomLightOccluders[c.RoomId], radius);
    }

    public bool IsMuffledBetween(int roomA, int roomB)
    {
        if (roomA == roomB) return false;
        if (Rooms[roomA].FloorLevel != Rooms[roomB].FloorLevel) return true;
        var direct = Links.FirstOrDefault(l => l.ConnectsRoom(roomA) && l.ConnectsRoom(roomB));
        return direct == null || !direct.IsOpen;
    }

    public VillaSoundFrameState BuildSoundFrameState()
    {
        var (p1gx, p1gy) = ToGlobalPos(Player1.RoomId, Player1.X, Player1.Y);
        var (p2gx, p2gy) = ToGlobalPos(Player2.RoomId, Player2.X, Player2.Y);
        var (ggx, ggy) = ToGlobalPos(GhostRoomId, GhostX, GhostY);
        var r1 = Rooms[Player1.RoomId];
        int ambIdx = r1.Ambience switch
        {
            "clock" => 0,
            "wind" => 1,
            "rain" => 2,
            _ => 3
        };
        double sx = SettingTrapSpotId >= 0 ? ToGlobalPos(Spots[SettingTrapSpotId].RoomId, Spots[SettingTrapSpotId].X, 0).wx : 0;
        double sy = SettingTrapSpotId >= 0 ? ToGlobalPos(Spots[SettingTrapSpotId].RoomId, Spots[SettingTrapSpotId].X, 0).wy : 0;
        int ghostRoomSnapshot = GhostRoomId;
        int p1RoomSnapshot = Player1.RoomId;

        return new VillaSoundFrameState(
            Time: Time,
            Dt: Settings.FixedDt,
            ListenerLayer: 0,
            ListenerX: p1gx,
            ListenerY: p1gy,
            ListenerRoomIndex: ambIdx,
            ListenerMoving: Player1.Grounded && Math.Abs(Player1.Vx) > 0.35,
            ListenerOnStair: false,
            ListenerStairDir: 0,
            ListenerGrounded: Player1.Grounded,
            PartnerLayer: 0,
            PartnerX: p2gx,
            PartnerY: p2gy,
            PartnerMoving: Player2.Grounded && Math.Abs(Player2.Vx) > 0.35,
            PartnerOnStair: false,
            PartnerStairDir: 0,
            PartnerGrounded: Player2.Grounded,
            Player2Active: Player2Active,
            InstrumentHeld: Player1.InstrumentHeld,
            ThermometerStep: Player1.InstrumentHeld ? ThermometerStep : -1,
            EarReady: EarReady,
            IsSettingTrap: SettingTrapSpotId >= 0,
            TrapSetProgress: SettingTrapSpotId >= 0 ? Math.Clamp(SettingTrapTimer / Math.Max(0.1, Settings.TrapSetSec), 0.0, 1.0) : 0.0,
            SettingTrapX: sx,
            SettingTrapY: sy,
            GhostPhase: GhostPhase,
            GhostIsMovingCalm: GhostIsMovingCalm,
            GhostX: ggx,
            GhostY: ggy,
            TugLungeDir: TugLungeDir,
            IsMuffledFn: (_, _, ly, _, sx2, sy2) => Math.Abs(sy2 - ly) > 3.5 || (Math.Abs(sx2 - ggx) < 1.5 && IsMuffledBetween(p1RoomSnapshot, ghostRoomSnapshot)),
            TickEvents: TickAudioEvents);
    }

    public ManorSensorView GetSensorView()
    {
        bool ghostVis = GhostPhase is VillaGhostPhase.Fleeing or VillaGhostPhase.Hunting or VillaGhostPhase.TrappedTugOfWar or VillaGhostPhase.Caught || GhostRevealFlashTimer > 0;
        return new ManorSensorView(
            Time: Time,
            Outcome: Outcome,
            Flames: Flames,
            TrapsCarried: TrapsCarried,
            P1RoomId: Player1.RoomId,
            P1X: Player1.X,
            P1Y: Player1.Y,
            P2RoomId: Player2.RoomId,
            P2X: Player2.X,
            P2Y: Player2.Y,
            PartnerWaiting: PartnerWaiting,
            IsSettingTrap: SettingTrapSpotId >= 0,
            IsSlidingSecret: SlidingLinkId >= 0,
            ThermometerStep: Player1.InstrumentHeld ? ThermometerStep : -1,
            EarReading: EarReady ? EarReading : EarDirection.None,
            EarReady: EarReady,
            LastSound: LastSound,
            GhostVisibleNow: ghostVis,
            VisibleGhostRoomId: ghostVis ? GhostRoomId : -1,
            VisibleGhostX: ghostVis ? GhostX : double.NaN,
            VisibleGhostY: ghostVis ? GhostY : double.NaN,
            GhostInTugOfWar: GhostPhase == VillaGhostPhase.TrappedTugOfWar,
            TugLungeState: TugLungeState,
            TugLungeDir: TugLungeDir,
            GhostHuntingNow: GhostPhase == VillaGhostPhase.Hunting,
            TrappedSpotIds: Spots.Where(s => s.HasTrap).Select(s => s.Id).ToArray(),
            LitLampIds: Lamps.Where(l => l.Lit).Select(l => l.Id).ToArray(),
            LinkOpenStates: Links.Select(l => l.IsOpen).ToArray(),
            LitFootprints: Footprints.Where(f => IsPointLitInRoom(f.RoomId, f.X, f.Y)).ToArray());
    }

    /// <summary>
    /// German next-step goal line (uses ONLY public player/sensor state — NEVER leaks hidden ghost coords!).
    /// </summary>
    public string GetGoalLineDe()
    {
        if (Outcome == VillaRoundOutcome.Won)
            return $"Geschafft! {CurrentNight.GhostNameDe} gefangen — R für neue Runde!";
        if (Outcome == VillaRoundOutcome.Lost)
            return "Fast geschafft! Alle Lampen aus — R für neuen Versuch mit Extra-Tipp.";
        if (GhostPhase == VillaGhostPhase.TrappedTugOfWar)
            return TugEngaged
                ? "FANGEN! Halte Linksklick auf den Geist & lauf gegen seinen Ruck (A/D)!"
                : "FALLE ZUGESCHNAPPT! Schnell zum gefangenen Geist und Linksklick halten!";
        if (GhostPhase == VillaGhostPhase.Hunting)
            return "Der Geist jagt! Lauf unter eine brennende Lampe (E zum Anzünden)!";
        if (SlidingLinkId >= 0) return "Geheimregal wird aufgeschoben... (1,5 s)";
        if (SettingTrapSpotId >= 0) return "Falle wird aufgestellt... kurz stillhalten (1,5 s).";
        if (Spots.Any(s => s.HasTrap))
            return "3/3 Scheuchen: Geh auf die ANDERE Seite vom Geist & halte Linksklick!";
        if (Player1.InstrumentHeld && ThermometerStep >= 3)
            return "2/3 Falle: Eiskalt! Stelle mit E eine Falle am NACHBAR-Versteck (nicht hier).";
        if (Player1.InstrumentHeld && ThermometerStep == 2)
            return "1/3 Suchen: Es wird kühl! Folge dem Hörrohr bis das Thermometer ganz schnell tickt.";
        return "1/3 Suchen: Halte Rechtsklick (Thermometer + Hörrohr), Tab = Hauskarte, H = Hilfe.";
    }

    public ulong ComputeDeterminismHash()
    {
        ulong h = 14695981039346656037UL;
        void Mix(long v) { h ^= (ulong)v; h *= 1099511628211UL; }
        void MixD(double d) => Mix(BitConverter.DoubleToInt64Bits(Math.Round(d, 5)));
        Mix(Tick); Mix(Flames); Mix(TrapsCarried); Mix((long)GhostPhase);
        Mix(Player1.RoomId); MixD(Player1.X); Mix(Player2.RoomId); MixD(Player2.X);
        Mix(GhostRoomId); MixD(GhostX); Mix(CurrentSpotId);
        foreach (var s in Spots) Mix(s.HasTrap ? 1 : 0);
        foreach (var l in Links) Mix(l.IsOpen ? 1 : 0);
        return h;
    }
}
