using System.Diagnostics;
using g3;
using LanternLane.Core.Geometry;

namespace LanternLane.Hunt.Core;

public sealed class RoomDoorState
{
    public int Id { get; init; }
    public double X { get; init; }
    public int Floor { get; init; }
    public double Y { get; init; }
    public double W { get; init; }
    public double H { get; init; }
    public bool IsOpen { get; set; }
    public double SlamTimer { get; set; }
}

public sealed class SecretPassageState
{
    public int Id { get; init; }
    public string FurnitureShape { get; init; } = "wardrobe";
    public double EntryX { get; init; }
    public double EntryY { get; init; }
    public double ExitX { get; init; }
    public double ExitY { get; init; }
    public string MarkA { get; init; } = "S1→";
    public string MarkB { get; init; } = "←S1";
    public bool Opened { get; set; }
    public double SlideFraction { get; set; } // 0 = closed, 1 = slid aside
}

public sealed class VillaV2ChildState
{
    public int Layer { get; set; } // 0 = Main Villa, 1 = Back Room A, 2 = Back Room B
    public double X { get; set; }
    public double Y { get; set; }
    public double Vx { get; set; }
    public double Vy { get; set; }
    public int Facing { get; set; } = 1;
    public double AimAngleRad { get; set; }
    public bool Grounded { get; set; }
    public bool BeamHeld { get; set; }
    public bool InstrumentHeld { get; set; }
    public int OnStairId { get; set; } = -1;
    public double StairT { get; set; }
    public double CoyoteTimer { get; set; }
    public double JumpBufferTimer { get; set; }
    public double DropThroughTimer { get; set; }
    public double PortalCooldown { get; set; }
    public double StillTimer { get; set; }
    public double LastMoveTime { get; set; }
}

/// <summary>
/// Villa Hunt v2 (grey test) headless fixed-timestep (1/60 s) deterministic simulation.
/// Adds walkable diagonal stairs (W/S), 2 purposeful jump spots (broken floorboards & high-lamp trunk),
/// openable/closable light-blocking room doors (ghost passes & audibly slams), 2 looping back rooms (W),
/// 1 unlatchable trapdoor, and 2 slide-aside secret passages (1.5 s, children-only advantage),
/// keeping v1 ghost rules, instruments, trap, flames, and tug-of-war intact.
/// </summary>
public sealed class VillaV2Simulation
{
    public const int EventGhostSound = 1 << 0;
    public const int EventLampLit = 1 << 1;
    public const int EventLampBlowout = 1 << 2;
    public const int EventDoorSlam = 1 << 3;
    public const int EventTrapSet = 1 << 4;
    public const int EventTrapPickup = 1 << 5;
    public const int EventGhostFright = 1 << 6;
    public const int EventTrapSnap = 1 << 7;
    public const int EventFlameLost = 1 << 8;
    public const int EventGhostCaught = 1 << 9;
    public const int EventPartnerPuff = 1 << 10;
    public const int EventLeverPull = 1 << 11;
    public const int EventGateBolt = 1 << 12;
    public const int EventTugLean = 1 << 13;
    public const int EventDoorToggle = 1 << 14;
    public const int EventBackDoor = 1 << 15;
    public const int EventTrapdoorOpen = 1 << 16;
    public const int EventSecretSlide = 1 << 17;
    public const int EventSecretTraverse = 1 << 18;
    public const int EventHuntOver = 1 << 19;

    public VillaV2Settings Settings { get; }
    public VillaV2RoomData Room { get; }

    public VillaV2ChildState Player1 { get; } = new();
    public VillaV2ChildState Player2 { get; } = new();
    public bool Player2Active { get; private set; }
    public bool PartnerWaiting { get; private set; }
    public bool PartnerPullingLever { get; private set; }
    public double PartnerPuffTimer { get; private set; }
    public int PartnerPuffLayer { get; private set; }
    public double PartnerPuffX { get; private set; }
    public double PartnerPuffY { get; private set; }
    public int PartnerPuffCount { get; private set; }

    public VillaSpotState[] Spots { get; private set; } = Array.Empty<VillaSpotState>();
    public VillaLampState[] Lamps { get; private set; } = Array.Empty<VillaLampState>();
    public bool[] BackRoomLampLit { get; private set; } = Array.Empty<bool>();
    public RoomDoorState[] Doors { get; private set; } = Array.Empty<RoomDoorState>();
    public SecretPassageState[] SecretPassages { get; private set; } = Array.Empty<SecretPassageState>();
    public bool TrapdoorOpen { get; private set; }

    public List<PlatformData> MainPlatforms { get; } = new();
    public List<VillaFootprint> Footprints { get; } = new();

    // Locked chamber above Room 3
    public bool GateBoltedOpen { get; private set; }
    public bool ChamberTrapTaken { get; private set; }
    public bool GateOpen => GateBoltedOpen || HookState == VillaHookState.HoldingLever;

    // Hook (Partner / P2)
    public VillaHookState HookState { get; private set; } = VillaHookState.Idle;
    public double HookTipX { get; private set; }
    public double HookTipY { get; private set; }
    private double hookDirX = 1.0, hookDirY = 0.0;
    private double hookHoldTimer;

    // Resources, traps, secret sliding
    public int Flames { get; private set; }
    public int TrapsCarried { get; private set; }
    public int SettingTrapSpotId { get; private set; } = -1;
    public double SettingTrapTimer { get; private set; }
    public int SlidingSecretId { get; private set; } = -1;
    public double SlidingSecretTimer { get; private set; }
    public int LastCatchTrapSpotId { get; private set; } = -1;

    // Ghost state (always on Layer 0 — never enters back rooms or secret passages!)
    public VillaGhostPhase GhostPhase { get; private set; } = VillaGhostPhase.Calm;
    public VillaRoundOutcome Outcome { get; private set; } = VillaRoundOutcome.InProgress;
    public int[] FavoriteSpotIds { get; private set; } = Array.Empty<int>();
    public int CurrentSpotId { get; private set; }
    public double GhostX { get; private set; }
    public double GhostY { get; private set; }
    public bool GhostInBeam { get; private set; }
    public double FrightCooldown { get; private set; }
    public double HuntTimer { get; private set; }
    public double PostHuntBreakTimer { get; private set; }
    public double GhostRevealFlashTimer { get; private set; }

    // Tug-of-war state
    public double TugProgressSec { get; private set; }
    public double TugBeamLostTimer { get; private set; }
    public bool TugEngaged { get; private set; }
    public double TugArrivalTimer { get; private set; }
    public int TugLungeState { get; private set; }
    public int TugLungeDir { get; private set; } = 1;
    private double tugLungeTimer;
    private double tugAnchorX, tugAnchorY;

    // Signs & telemetry
    public VillaSoundCue LastSound { get; private set; }
    public double LastSignTime { get; private set; }
    public double MaxSignGapSec { get; private set; }
    public int FrightCount { get; private set; }
    public int TrapSnapCount { get; private set; }
    public int WastedFrightCount { get; private set; }
    public int DoorSlamCount { get; private set; }
    public int SecretTraverseCount { get; private set; }
    public int TrapdoorDropCount { get; private set; }
    public int BackRoomEnterCount { get; private set; }

    // Instruments
    public int ThermometerStep { get; private set; }
    public EarDirection EarReading { get; private set; }
    public bool EarReady => Player2.StillTimer >= Settings.EarTrumpetStillSec;

    // Interpolation snapshots for smooth 120 / 144 Hz rendering
    public double PrevP1X { get; private set; }
    public double PrevP1Y { get; private set; }
    public double PrevP1Aim { get; private set; }
    public int PrevP1Layer { get; private set; }
    public double PrevP2X { get; private set; }
    public double PrevP2Y { get; private set; }
    public int PrevP2Layer { get; private set; }
    public double PrevGhostX { get; private set; }
    public double PrevGhostY { get; private set; }
    public double PrevHookX { get; private set; }
    public double PrevHookY { get; private set; }

    // Timers / determinism / visibility
    public int Seed { get; private set; }
    public int Tick { get; private set; }
    public double Time { get; private set; }
    public double LastStepMs { get; private set; }
    public int EventMask { get; private set; }
    public List<VillaAudioEvent> TickAudioEvents { get; } = new();
    public bool GhostIsMovingCalm => GhostPhase == VillaGhostPhase.Calm && ghostPath.Count > 0 && ghostPathStep < ghostPath.Count;
    public Polygon2d CurrentVisibility { get; private set; } = new();

    private readonly List<Polygon2d> staticMainOccluders = new();
    private readonly Polygon2d[] emptyHidingSpots = Array.Empty<Polygon2d>();
    private readonly List<int> ghostPath = new();
    private int ghostPathStep;
    private double ghostEdgeStartX, ghostEdgeStartY, ghostEdgeEndX, ghostEdgeEndY;
    private double ghostEdgeProgress;
    private double ghostStayTimer;
    private double ghostSoundTimer;
    private double ghostDisturbanceTimer;
    private int fleeTargetSpotId = -1;
    private double lastFootprintX, lastFootprintY;
    private bool nextFootLeft;
    private double footprintStrideAccum;
    private double hitInvulnTimer;

    // Partner stuck & 2P layer-separation timers
    private double partnerBestTargetDist = double.MaxValue;
    private double partnerStuckTimer;
    private double partnerWaitLeverTimeout;
    private double twoPlayerDiffLayerTimer;

    // Edge triggers
    private bool prevP1Use, prevP1Toggle, prevP1Up, prevP1Down;
    private bool prevP2Use, prevP2Hook, prevP2Up, prevP2Down;
    private ulong rngState;

    public VillaV2Simulation(int seed = 1, VillaV2Settings? settings = null, VillaV2RoomData? room = null)
    {
        Settings = settings ?? VillaV2DataLoader.LoadSettings();
        Room = room ?? VillaV2DataLoader.LoadVillaV2Room();
        BuildGeometry();
        Reset(seed);
    }

    private void BuildGeometry()
    {
        MainPlatforms.Clear();
        staticMainOccluders.Clear();

        double totalW = Room.TotalWidth;
        double wt = Room.WallThickness;
        double upY = Room.UpperFloorY;
        const double slabH = 0.40;

        // Solid ground floor across all 3 rooms.
        MainPlatforms.Add(new PlatformData { X = 0.0, Y = -0.6, W = totalW, H = 0.6, OneWay = false });

        // Continuous upper floor slab EXCEPT the single broken-floorboard gap (Jump Spot #1)!
        var gap = Room.BrokenGap;
        double gapL = gap.X;
        double gapR = gap.X + gap.Width;
        if (gapL > wt + 0.1)
        {
            MainPlatforms.Add(new PlatformData { X = wt, Y = upY - slabH, W = gapL - wt, H = slabH, OneWay = true });
            staticMainOccluders.Add(MakeRect(wt, upY - slabH, gapL, upY));
        }
        if (totalW - wt > gapR + 0.1)
        {
            MainPlatforms.Add(new PlatformData { X = gapR, Y = upY - slabH, W = (totalW - wt) - gapR, H = slabH, OneWay = true });
            staticMainOccluders.Add(MakeRect(gapR, upY - slabH, totalW - wt, upY));
        }

        // Climbable Steamer Trunk under High Lamp 1 (Jump Spot #2)!
        var tr = Room.ClimbTrunk;
        MainPlatforms.Add(new PlatformData { X = tr.X, Y = tr.Y, W = tr.W, H = tr.H, OneWay = true });

        // Locked chamber mezzanine above Room 3 (reached via diagonal Stair 3, no jumping needed!).
        var ch = Room.Chamber;
        MainPlatforms.Add(new PlatformData { X = ch.FloorX, Y = ch.FloorY - 0.35, W = ch.FloorW, H = 0.35, OneWay = true });
        staticMainOccluders.Add(MakeRect(ch.FloorX, ch.FloorY - 0.35, ch.FloorX + ch.FloorW, ch.FloorY));

        // Room divider lintels above the 4 swinging doors.
        for (int r = 1; r < Room.RoomCount; r++)
        {
            double wx = r * Room.RoomWidth;
            staticMainOccluders.Add(MakeRect(wx - 0.22, 3.8, wx + 0.22, upY - slabH));
            staticMainOccluders.Add(MakeRect(wx - 0.22, 10.3, wx + 0.22, Room.Height - wt));
        }
    }

    private static Polygon2d MakeRect(double minX, double minY, double maxX, double maxY) =>
        new([new Vector2d(minX, minY), new Vector2d(maxX, minY), new Vector2d(maxX, maxY), new Vector2d(minX, maxY)]);

    private ulong NextRng()
    {
        ulong x = rngState;
        if (x == 0) x = 0x9E3779B97F4A7C15UL;
        x ^= x << 13; x ^= x >> 7; x ^= x << 17;
        rngState = x;
        return x;
    }

    private int NextInt(int maxExclusive) => maxExclusive <= 1 ? 0 : (int)(NextRng() % (ulong)maxExclusive);
    private double NextDouble(double min, double max) => min + (NextRng() / (double)ulong.MaxValue) * (max - min);

    public void Reset(int seed)
    {
        Seed = seed;
        rngState = (ulong)(uint)(seed * 747796405 + 2891336453) ^ 0xA5A5A5A55A5A5A5AUL;
        if (rngState == 0) rngState = 1;

        Tick = 0; Time = 0.0; EventMask = 0; TickAudioEvents.Clear(); ListeningTestFreezeGhost = false;
        Player2Active = false; PartnerWaiting = false; PartnerPullingLever = false;
        PartnerPuffTimer = 0; PartnerPuffCount = 0; PartnerPuffLayer = 0;
        GateBoltedOpen = false; ChamberTrapTaken = false;
        TrapdoorOpen = false;
        HookState = VillaHookState.Idle; hookHoldTimer = 0;

        Flames = Settings.MaxFlames;
        TrapsCarried = Settings.StartingTraps;
        SettingTrapSpotId = -1; SettingTrapTimer = 0;
        SlidingSecretId = -1; SlidingSecretTimer = 0;
        LastCatchTrapSpotId = -1;

        Spots = Room.Spots.Select(s => new VillaSpotState
        {
            Id = s.Id, Room = s.Room, Floor = s.Floor, X = s.X, Y = s.Y, W = s.W, H = s.H, Shape = s.Shape,
            Neighbors = s.Neighbors.ToArray(), HasTrap = false
        }).ToArray();

        Lamps = Room.Lamps.Select(l => new VillaLampState
        {
            Id = l.Id, Room = l.Room, Floor = l.Floor, X = l.X, Y = l.Y, Lit = false
        }).ToArray();

        BackRoomLampLit = new bool[Room.BackRooms.Length];

        Doors = Room.RoomDoors.Select(d => new RoomDoorState
        {
            Id = d.Id, X = d.X, Floor = d.Floor, Y = d.Y, W = d.W, H = d.H, IsOpen = d.StartsOpen, SlamTimer = 0
        }).ToArray();

        SecretPassages = Room.SecretPassages.Select(p => new SecretPassageState
        {
            Id = p.Id, FurnitureShape = p.FurnitureShape, EntryX = p.EntryX, EntryY = p.EntryY,
            ExitX = p.ExitX, ExitY = p.ExitY, MarkA = p.MarkA, MarkB = p.MarkB, Opened = false, SlideFraction = 0
        }).ToArray();

        Footprints.Clear();

        var sp0 = Room.PlayerSpawns.Length > 0 ? Room.PlayerSpawns[0] : new SpawnPoint { X = 3.2, Y = 0.0 };
        var sp1 = Room.PlayerSpawns.Length > 1 ? Room.PlayerSpawns[1] : new SpawnPoint { X = 5.0, Y = 0.0 };
        ResetChild(Player1, sp0.X, sp0.Y, 1);
        ResetChild(Player2, sp1.X, sp1.Y, 1);
        HookTipX = Player2.X;
        HookTipY = Player2.Y + Settings.PlayerHeight * 0.62;

        // Pick 5 random favourite spots for the ghost.
        int[] deck = Enumerable.Range(0, Spots.Length).ToArray();
        for (int i = deck.Length - 1; i > 0; i--)
        {
            int j = NextInt(i + 1);
            (deck[i], deck[j]) = (deck[j], deck[i]);
        }
        FavoriteSpotIds = deck.Take(Math.Clamp(Settings.GhostFavoriteSpotCount, 2, Spots.Length)).ToArray();

        CurrentSpotId = FavoriteSpotIds[0];
        GhostX = Spots[CurrentSpotId].X;
        GhostY = Spots[CurrentSpotId].Y + 1.15;
        lastFootprintX = GhostX; lastFootprintY = Spots[CurrentSpotId].Y;
        footprintStrideAccum = 0; nextFootLeft = true;

        GhostPhase = VillaGhostPhase.Calm;
        Outcome = VillaRoundOutcome.InProgress;
        ghostPath.Clear(); ghostPathStep = 0; ghostEdgeProgress = 0;
        ghostStayTimer = NextDouble(Settings.GhostStayMinSec, Settings.GhostStayMaxSec);
        ghostSoundTimer = NextDouble(Settings.GhostSoundMinSec * 0.5, Settings.GhostSoundMaxSec);
        ghostDisturbanceTimer = NextDouble(Settings.GhostDisturbanceMinSec, Settings.GhostDisturbanceMaxSec);
        fleeTargetSpotId = -1; FrightCooldown = 0; HuntTimer = 0; PostHuntBreakTimer = 0; GhostRevealFlashTimer = 0;
        GhostInBeam = false; hitInvulnTimer = 0;

        TugProgressSec = 0; TugBeamLostTimer = 0; TugEngaged = false; TugArrivalTimer = 0;
        TugLungeState = 0; TugLungeDir = 1; tugLungeTimer = 0;

        LastSound = default; LastSignTime = 0; MaxSignGapSec = 0;
        FrightCount = 0; TrapSnapCount = 0; WastedFrightCount = 0;
        DoorSlamCount = 0; SecretTraverseCount = 0; TrapdoorDropCount = 0; BackRoomEnterCount = 0;

        partnerBestTargetDist = double.MaxValue; partnerStuckTimer = 0; partnerWaitLeverTimeout = 0;
        twoPlayerDiffLayerTimer = 0;
        prevP1Use = prevP1Toggle = prevP1Up = prevP1Down = false;
        prevP2Use = prevP2Hook = prevP2Up = prevP2Down = false;

        UpdateInstruments();
        CapturePrevState();
        RecomputeVisibility();
    }

    /// <summary>When true (only during F4 Listening Test Part B), ghost stays at its spot and never hunts.</summary>
    public bool ListeningTestFreezeGhost { get; set; }

    /// <summary>Helper for reachability tests: opens all doors, trapdoor, and secret passages.</summary>
    public void OpenAllShortcutsForTest()
    {
        foreach (var d in Doors) d.IsOpen = true;
        TrapdoorOpen = true;
        foreach (var p in SecretPassages) { p.Opened = true; p.SlideFraction = 1.0; }
    }

    /// <summary>Configures F4 Listening Test Part B: all doors open, no hunting, ghost stays stationary at one random spot.</summary>
    public void SetupListeningTestPartB(int seed)
    {
        Reset(seed);
        ListeningTestFreezeGhost = true;
        foreach (var d in Doors) d.IsOpen = true;
        ghostPath.Clear();
        ghostPathStep = 0;
        GhostX = Spots[CurrentSpotId].X;
        GhostY = Spots[CurrentSpotId].Y + 1.15;
        ghostSoundTimer = 1.2;
        UpdateInstruments();
    }

    private static void ResetChild(VillaV2ChildState c, double x, double y, int facing)
    {
        c.Layer = 0; c.X = x; c.Y = y; c.Vx = 0; c.Vy = 0;
        c.Facing = facing; c.AimAngleRad = facing >= 0 ? 0.0 : Math.PI;
        c.Grounded = true; c.BeamHeld = false; c.InstrumentHeld = false;
        c.OnStairId = -1; c.StairT = 0;
        c.CoyoteTimer = 0; c.JumpBufferTimer = 0; c.DropThroughTimer = 0; c.PortalCooldown = 0;
        c.StillTimer = 0; c.LastMoveTime = 0;
    }

    private void CapturePrevState()
    {
        PrevP1X = Player1.X; PrevP1Y = Player1.Y; PrevP1Aim = Player1.AimAngleRad; PrevP1Layer = Player1.Layer;
        PrevP2X = Player2.X; PrevP2Y = Player2.Y; PrevP2Layer = Player2.Layer;
        PrevGhostX = GhostX; PrevGhostY = GhostY;
        PrevHookX = HookTipX; PrevHookY = HookTipY;
    }

    /// <summary>Maps any child position (Main Villa OR Back Room) to Main Villa coordinates for instruments/pan.</summary>
    public (double X, double Y) GetEffectiveMainPos(VillaV2ChildState c)
    {
        if (c.Layer == 0) return (c.X, c.Y);
        var br = Room.BackRooms.FirstOrDefault(b => b.Id == c.Layer);
        if (br == null) return (c.X, c.Y);
        double t = Math.Clamp((c.X - br.LeftBackX) / Math.Max(0.5, br.RightBackX - br.LeftBackX), 0.0, 1.0);
        return (br.LeftMainX + (br.RightMainX - br.LeftMainX) * t, br.MainFloorY);
    }

    public void StepFixed(VillaV2FrameInput input, bool computeRenderVisibility = true)
    {
        long t0 = Stopwatch.GetTimestamp();
        CapturePrevState();
        double dt = Settings.FixedDt;
        Tick++;
        Time += dt;
        EventMask = 0;
        TickAudioEvents.Clear();

        if (input.Player2Active) Player2Active = true;
        if (PartnerPuffTimer > 0) PartnerPuffTimer = Math.Max(0.0, PartnerPuffTimer - dt);
        if (GhostRevealFlashTimer > 0) GhostRevealFlashTimer = Math.Max(0.0, GhostRevealFlashTimer - dt);
        if (FrightCooldown > 0) FrightCooldown = Math.Max(0.0, FrightCooldown - dt);
        if (PostHuntBreakTimer > 0) PostHuntBreakTimer = Math.Max(0.0, PostHuntBreakTimer - dt);
        if (hitInvulnTimer > 0) hitInvulnTimer = Math.Max(0.0, hitInvulnTimer - dt);
        foreach (var d in Doors) if (d.SlamTimer > 0) d.SlamTimer = Math.Max(0.0, d.SlamTimer - dt);

        if (Outcome != VillaRoundOutcome.InProgress)
        {
            if (computeRenderVisibility) RecomputeVisibility();
            LastStepMs = (Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency;
            return;
        }

        var p1In = input.Player1;
        bool p1UseEdge = p1In.UsePressed && !prevP1Use; prevP1Use = p1In.UsePressed;
        bool p1ToggleEdge = p1In.PartnerTogglePressed && !prevP1Toggle; prevP1Toggle = p1In.PartnerTogglePressed;
        bool p1UpEdge = (p1In.UpPressed || p1In.UpHeld) && !prevP1Up; prevP1Up = p1In.UpPressed || p1In.UpHeld;
        bool p1DownEdge = (p1In.DownPressed || p1In.DownHeld) && !prevP1Down; prevP1Down = p1In.DownPressed || p1In.DownHeld;

        if (!Player2Active && p1ToggleEdge)
        {
            PartnerPullingLever = false;
            PartnerWaiting = !PartnerWaiting;
            partnerStuckTimer = 0;
            partnerBestTargetDist = double.MaxValue;
        }

        VillaV2PlayerInput p2In;
        bool p2UseEdge, p2HookEdge, p2UpEdge, p2DownEdge;
        if (Player2Active)
        {
            p2In = input.Player2;
            PartnerWaiting = false;
            PartnerPullingLever = false;
            p2UseEdge = p2In.UsePressed && !prevP2Use; prevP2Use = p2In.UsePressed;
            p2HookEdge = p2In.HookPressed && !prevP2Hook; prevP2Hook = p2In.HookPressed;
            p2UpEdge = (p2In.UpPressed || p2In.UpHeld) && !prevP2Up; prevP2Up = p2In.UpPressed || p2In.UpHeld;
            p2DownEdge = (p2In.DownPressed || p2In.DownHeld) && !prevP2Down; prevP2Down = p2In.DownPressed || p2In.DownHeld;
        }
        else
        {
            p2In = ComputePartnerInput(dt, out p2HookEdge, out p2UseEdge, out p2UpEdge, out p2DownEdge);
            prevP2Use = p2UseEdge; prevP2Hook = p2HookEdge; prevP2Up = p2UpEdge; prevP2Down = p2DownEdge;
        }

        StepChildPhysics(Player1, p1In, p1UpEdge, p1DownEdge, isLighter: true, dt);
        StepChildPhysics(Player2, p2In, p2UpEdge, p2DownEdge, isLighter: false, dt);

        // Two-player back-room / camera tether hop!
        if (Player2Active)
        {
            if (Player1.Layer != Player2.Layer)
            {
                twoPlayerDiffLayerTimer += dt;
                if (twoPlayerDiffLayerTimer >= Settings.TwoPlayerLayerHopSec)
                {
                    if (Player2.LastMoveTime <= Player1.LastMoveTime)
                        TeleportChildWithPuff(Player2, Player1.Layer, Player1.X - Player1.Facing * 1.4, Player1.Y);
                    else
                        TeleportChildWithPuff(Player1, Player2.Layer, Player2.X - Player2.Facing * 1.4, Player2.Y);
                    twoPlayerDiffLayerTimer = 0;
                }
            }
            else
            {
                twoPlayerDiffLayerTimer = 0;
                if (Math.Abs(Player1.X - Player2.X) > Settings.TwoPlayerMaxSeparation)
                {
                    if (Player2.LastMoveTime <= Player1.LastMoveTime)
                        TeleportChildWithPuff(Player2, Player1.Layer, Player1.X - Player1.Facing * 1.4, Player1.Y);
                    else
                        TeleportChildWithPuff(Player1, Player2.Layer, Player2.X - Player2.Facing * 1.4, Player2.Y);
                }
            }
        }

        if (p1UseEdge) HandleUseAction(Player1, isPlayer1: true);
        if (p2UseEdge) HandleUseAction(Player2, isPlayer1: false);
        StepTrapSetting(dt);
        StepSecretSliding(dt);
        StepHook(p2HookEdge, dt);
        StepFootprints(dt);
        StepGhost(dt, p1In);

        double curGap = Time - LastSignTime;
        if (curGap > MaxSignGapSec) MaxSignGapSec = curGap;

        UpdateInstruments();
        if (computeRenderVisibility) RecomputeVisibility();
        LastStepMs = (Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency;
    }

    private void StepChildPhysics(VillaV2ChildState c, VillaV2PlayerInput inp, bool upEdge, bool downEdge, bool isLighter, double dt)
    {
        if (c.CoyoteTimer > 0) c.CoyoteTimer = Math.Max(0.0, c.CoyoteTimer - dt);
        if (c.JumpBufferTimer > 0) c.JumpBufferTimer = Math.Max(0.0, c.JumpBufferTimer - dt);
        if (c.DropThroughTimer > 0) c.DropThroughTimer = Math.Max(0.0, c.DropThroughTimer - dt);
        if (c.PortalCooldown > 0) c.PortalCooldown = Math.Max(0.0, c.PortalCooldown - dt);

        c.BeamHeld = isLighter && inp.BeamHeld;
        c.InstrumentHeld = inp.InstrumentHeld;

        if (inp.HasAim && double.IsFinite(inp.AimX) && double.IsFinite(inp.AimY))
        {
            double eyeY = c.Y + Settings.PlayerHeight * 0.65;
            double adx = inp.AimX - c.X;
            double ady = inp.AimY - eyeY;
            if (adx * adx + ady * ady > 0.09)
            {
                c.AimAngleRad = Math.Atan2(ady, adx);
                if (Math.Abs(adx) > 0.15) c.Facing = adx >= 0 ? 1 : -1;
            }
        }
        else if (Math.Abs(inp.MoveX) > 0.15)
        {
            c.AimAngleRad = inp.MoveX > 0 ? 0.0 : Math.PI;
        }

        // 1. Check Back Doors & Open Secret Passages on W press (when not on a stair).
        if (upEdge && c.OnStairId < 0 && c.Grounded && c.PortalCooldown <= 0)
        {
            if (TryUseBackDoorOrSecret(c))
            {
                c.LastMoveTime = Time;
                return;
            }
        }

        // 2. Check Open Trapdoor drop on S press (Layer 0, y=6.5).
        if ((downEdge || inp.DownHeld) && c.Layer == 0 && c.OnStairId < 0 && c.Grounded && TrapdoorOpen)
        {
            var td = Room.Trapdoor;
            if (Math.Abs(c.Y - td.TopY) < 0.4 && Math.Abs(c.X - td.X) <= td.W * 0.55)
            {
                c.DropThroughTimer = 0.28;
                c.Grounded = false;
                c.Y -= 0.15;
                c.Vy = -3.0;
                c.LastMoveTime = Time;
                if (isLighter) TrapdoorDropCount++;
                return;
            }
        }

        // 3. Diagonal Stairs (Layer 0): W takes them up, S down; without W/S walk right past!
        if (c.Layer == 0)
        {
            if (c.OnStairId < 0 && c.Grounded)
            {
                if (inp.UpHeld)
                {
                    foreach (var st in Room.DiagonalStairs)
                    {
                        if (Math.Abs(c.Y - st.BottomY) <= 0.5 && Math.Abs(c.X - st.BottomX) <= 1.8)
                        {
                            c.OnStairId = st.Id; c.StairT = 0.02; c.Vx = 0; c.Vy = 0;
                            break;
                        }
                    }
                }
                else if (inp.DownHeld)
                {
                    foreach (var st in Room.DiagonalStairs)
                    {
                        if (Math.Abs(c.Y - st.TopY) <= 0.5 && Math.Abs(c.X - st.TopX) <= 1.8)
                        {
                            c.OnStairId = st.Id; c.StairT = 0.98; c.Vx = 0; c.Vy = 0;
                            break;
                        }
                    }
                }
            }

            if (c.OnStairId >= 0)
            {
                var st = Room.DiagonalStairs[c.OnStairId];
                double dx = st.TopX - st.BottomX;
                double dy = st.TopY - st.BottomY;
                double len = Math.Max(0.5, Math.Sqrt(dx * dx + dy * dy));
                double speed = c.BeamHeld ? Settings.FocusMoveSpeed : Settings.StairSpeed;
                double dir = 0.0;
                if (inp.UpHeld) dir = 1.0;
                else if (inp.DownHeld) dir = -1.0;
                else if (Math.Abs(inp.MoveX) > 0.12) dir = Math.Sign(inp.MoveX) * Math.Sign(dx);

                c.StairT += dir * (speed * dt / len);
                if (Math.Abs(dir) > 0.05)
                {
                    c.Facing = (dir * dx) >= 0 ? 1 : -1;
                    c.LastMoveTime = Time;
                    c.StillTimer = 0;
                }
                else
                {
                    c.StillTimer += dt;
                }

                if (c.StairT >= 1.0)
                {
                    c.X = st.TopX; c.Y = st.TopY; c.OnStairId = -1; c.Grounded = true; c.Vx = 0; c.Vy = 0;
                }
                else if (c.StairT <= 0.0)
                {
                    c.X = st.BottomX; c.Y = st.BottomY; c.OnStairId = -1; c.Grounded = true; c.Vx = 0; c.Vy = 0;
                }
                else
                {
                    c.X = st.BottomX + dx * c.StairT;
                    c.Y = st.BottomY + dy * c.StairT;
                    c.Grounded = true;
                }
                return;
            }
        }

        // 4. Flat walking & purposeful jumping (broken-floorboard gap & climbable trunk).
        if (inp.JumpPressed) c.JumpBufferTimer = Settings.JumpBufferSec;
        double maxSpd = c.BeamHeld ? Settings.FocusMoveSpeed : Settings.MoveSpeed;
        double mv = double.IsFinite(inp.MoveX) ? Math.Clamp(inp.MoveX, -1.0, 1.0) : 0.0;
        double accel = c.Grounded ? Settings.GroundAccel : Settings.AirAccel;
        c.Vx = MoveToward(c.Vx, mv * maxSpd, accel * dt);
        if (Math.Abs(mv) > 0.08) { c.Facing = mv > 0 ? 1 : -1; c.LastMoveTime = Time; }

        if (c.JumpBufferTimer > 0 && (c.Grounded || c.CoyoteTimer > 0))
        {
            c.Vy = Settings.JumpSpeed;
            c.Grounded = false;
            c.CoyoteTimer = 0;
            c.JumpBufferTimer = 0;
            c.LastMoveTime = Time;
        }

        if (!inp.JumpHeld && c.Vy > Settings.JumpSpeed * 0.45)
            c.Vy *= 0.86;
        c.Vy = Math.Max(-Settings.MaxFallSpeed, c.Vy - Settings.Gravity * dt);

        double prevX = c.X;
        double prevY = c.Y;
        double hw = Settings.PlayerHalfWidth;
        double layerWidth = c.Layer == 0 ? Room.TotalWidth : GetBackRoom(c.Layer).Width;
        double layerHeight = c.Layer == 0 ? Room.Height : GetBackRoom(c.Layer).Height;
        double nextX = Math.Clamp(c.X + c.Vx * dt, Room.WallThickness + hw, layerWidth - Room.WallThickness - hw);

        if (c.Layer == 0)
        {
            // Closed room doors block children until opened with E!
            foreach (var d in Doors)
            {
                if (d.IsOpen) continue;
                bool atDoorY = c.Y + Settings.PlayerHeight > d.Y + 0.1 && c.Y < d.Y + d.H;
                if (!atDoorY) continue;
                double dL = d.X - d.W * 0.5 - hw;
                double dR = d.X + d.W * 0.5 + hw;
                if (prevX <= dL + 0.06 && nextX > dL) { nextX = dL; c.Vx = 0; }
                else if (prevX >= dR - 0.06 && nextX < dR) { nextX = dR; c.Vx = 0; }
            }

            // Closed locked chamber gate blocks children!
            if (!GateOpen)
            {
                var ch = Room.Chamber;
                bool atGateY = c.Y + Settings.PlayerHeight > ch.GateY + 0.1 && c.Y < ch.GateY + ch.GateH;
                if (atGateY)
                {
                    double gL = ch.GateX - hw;
                    double gR = ch.GateX + ch.GateW + hw;
                    if (prevX <= gL + 0.06 && nextX > gL) { nextX = gL; c.Vx = 0; }
                    else if (prevX >= gR - 0.06 && nextX < gR) { nextX = gR; c.Vx = 0; }
                }
            }
        }

        c.X = nextX;
        c.Y += c.Vy * dt;

        bool wasGrounded = c.Grounded;
        c.Grounded = false;

        if (c.Layer == 0)
        {
            foreach (var p in MainPlatforms)
            {
                double top = p.Y + p.H;
                if (c.X + hw <= p.X || c.X - hw >= p.X + p.W) continue;
                if (!p.OneWay)
                {
                    if (c.Y <= top) { c.Y = top; c.Vy = 0; c.Grounded = true; }
                }
                else if (c.DropThroughTimer <= 0 && c.Vy <= 0 && prevY >= top - 0.25 && c.Y <= top)
                {
                    c.Y = top; c.Vy = 0; c.Grounded = true;
                }
            }
        }
        else
        {
            // Back rooms have a single flat solid floor at y = 0.
            if (c.Y <= 0.0) { c.Y = 0.0; c.Vy = 0; c.Grounded = true; }
        }

        if (c.Y > layerHeight - Room.WallThickness - Settings.PlayerHeight)
        {
            c.Y = layerHeight - Room.WallThickness - Settings.PlayerHeight;
            if (c.Vy > 0) c.Vy = 0;
        }

        if (c.Grounded || wasGrounded) c.CoyoteTimer = Settings.CoyoteSec;

        if (c.Grounded && Math.Abs(c.Vx) < 0.25 && Math.Abs(c.Vy) < 0.1)
            c.StillTimer += dt;
        else
            c.StillTimer = 0.0;
    }

    private bool TryUseBackDoorOrSecret(VillaV2ChildState c)
    {
        if (c.Layer == 0)
        {
            // Open Secret Passages (Layer 0 -> Layer 0 opposite end)
            foreach (var sp in SecretPassages)
            {
                if (!sp.Opened) continue;
                if (Math.Abs(c.Y - sp.EntryY) < 0.8 && Math.Abs(c.X - sp.EntryX) <= 1.8)
                {
                    c.X = sp.ExitX; c.Y = sp.ExitY; c.Vx = 0; c.Vy = 0; c.PortalCooldown = 0.30;
                    if (c == Player1) SecretTraverseCount++;
                    EmitAudioEvent(EventSecretTraverse, sp.ExitX, sp.ExitY, 0);
                    return true;
                }
                if (Math.Abs(c.Y - sp.ExitY) < 0.8 && Math.Abs(c.X - sp.ExitX) <= 1.8)
                {
                    c.X = sp.EntryX; c.Y = sp.EntryY; c.Vx = 0; c.Vy = 0; c.PortalCooldown = 0.30;
                    if (c == Player1) SecretTraverseCount++;
                    EmitAudioEvent(EventSecretTraverse, sp.EntryX, sp.EntryY, 0);
                    return true;
                }
            }

            // Back Doors (Main Villa -> Back Room A or B)
            foreach (var br in Room.BackRooms)
            {
                if (Math.Abs(c.Y - br.MainFloorY) > 0.8) continue;
                if (Math.Abs(c.X - br.LeftMainX) <= 1.8)
                {
                    c.Layer = br.Id; c.X = br.LeftBackX; c.Y = 0.0; c.Vx = 0; c.Vy = 0; c.PortalCooldown = 0.30;
                    if (c == Player1) BackRoomEnterCount++;
                    EmitAudioEvent(EventBackDoor, br.LeftBackX, 0.0, br.Id, aux: 1);
                    return true;
                }
                if (Math.Abs(c.X - br.RightMainX) <= 1.8)
                {
                    c.Layer = br.Id; c.X = br.RightBackX; c.Y = 0.0; c.Vx = 0; c.Vy = 0; c.PortalCooldown = 0.30;
                    if (c == Player1) BackRoomEnterCount++;
                    EmitAudioEvent(EventBackDoor, br.RightBackX, 0.0, br.Id, aux: 1);
                    return true;
                }
            }
        }
        else
        {
            var br = GetBackRoom(c.Layer);
            if (Math.Abs(c.X - br.LeftBackX) <= 1.8)
            {
                c.Layer = 0; c.X = br.LeftMainX; c.Y = br.MainFloorY; c.Vx = 0; c.Vy = 0; c.PortalCooldown = 0.30;
                EmitAudioEvent(EventBackDoor, br.LeftMainX, br.MainFloorY, 0, aux: 1);
                return true;
            }
            if (Math.Abs(c.X - br.RightBackX) <= 1.8)
            {
                c.Layer = 0; c.X = br.RightMainX; c.Y = br.MainFloorY; c.Vx = 0; c.Vy = 0; c.PortalCooldown = 0.30;
                EmitAudioEvent(EventBackDoor, br.RightMainX, br.MainFloorY, 0, aux: 1);
                return true;
            }
        }
        return false;
    }

    private BackRoomData GetBackRoom(int layer) =>
        Room.BackRooms.First(b => b.Id == layer);

    private void HandleUseAction(VillaV2ChildState actor, bool isPlayer1)
    {
        double ax = actor.X;
        double ay = actor.Y + Settings.PlayerHeight * 0.65;

        if (actor.Layer != 0)
        {
            // Back room lamp
            var br = GetBackRoom(actor.Layer);
            int idx = Array.FindIndex(Room.BackRooms, b => b.Id == actor.Layer);
            if (idx >= 0 && !BackRoomLampLit[idx] && Dist(ax, ay, br.LampX, br.LampY) <= Settings.LampInteractRange + 0.5)
            {
                BackRoomLampLit[idx] = true;
                EmitAudioEvent(EventLampLit, br.LampX, br.LampY, actor.Layer);
            }
            return;
        }

        var ch = Room.Chamber;

        // 1. Inside locked chamber: bolt gate open.
        if (!GateBoltedOpen && actor.Y >= ch.FloorY - 0.6 && actor.X >= ch.GateX && Dist(ax, actor.Y, ch.BoltX, ch.BoltY) <= Settings.GateInteractRange)
        {
            GateBoltedOpen = true;
            PartnerPullingLever = false;
            EmitAudioEvent(EventGateBolt, ch.BoltX, ch.BoltY, 0);
            return;
        }

        // 2. Inside locked chamber: pick up 2nd trap.
        if (!ChamberTrapTaken && actor.Y >= ch.FloorY - 0.6 && actor.X >= ch.GateX && Dist(ax, actor.Y, ch.TrapPickupX, ch.TrapPickupY) <= Settings.GateInteractRange)
        {
            ChamberTrapTaken = true;
            TrapsCarried = Math.Min(Settings.MaxTraps, TrapsCarried + 1);
            EmitAudioEvent(EventTrapPickup, ch.TrapPickupX, ch.TrapPickupY, 0);
            return;
        }

        // 3. Outside closed chamber gate (1P): computer partner pulls lever.
        if (isPlayer1 && !Player2Active && !GateOpen && actor.Y >= ch.FloorY - 0.6 && Dist(ax, actor.Y, ch.GateX, ch.GateY) <= Settings.GateInteractRange)
        {
            PartnerWaiting = false;
            PartnerPullingLever = true;
            partnerWaitLeverTimeout = 0;
            partnerStuckTimer = 0;
            partnerBestTargetDist = double.MaxValue;
            return;
        }

        // 4. Open / close swinging room doors!
        foreach (var d in Doors)
        {
            if (Math.Abs(actor.Y - d.Y) < 1.5 && Math.Abs(ax - d.X) <= Settings.DoorInteractRange)
            {
                d.IsOpen = !d.IsOpen;
                EmitAudioEvent(EventDoorToggle, d.X, d.Y + 1.4, 0, aux: d.IsOpen ? 1 : 0);
                return;
            }
        }

        // 5. Unlatch trapdoor from above!
        if (!TrapdoorOpen && Math.Abs(actor.Y - Room.Trapdoor.TopY) < 0.8 && Math.Abs(ax - Room.Trapdoor.X) <= 2.0)
        {
            TrapdoorOpen = true;
            EmitAudioEvent(EventTrapdoorOpen, Room.Trapdoor.X, Room.Trapdoor.TopY, 0);
            return;
        }

        // 6. Slide aside secret wardrobe/bookcase (1.5 s, audible)!
        foreach (var sp in SecretPassages)
        {
            if (sp.Opened) continue;
            bool atEntry = Math.Abs(actor.Y - sp.EntryY) < 1.0 && Math.Abs(ax - sp.EntryX) <= 2.2;
            bool atExit = Math.Abs(actor.Y - sp.ExitY) < 1.0 && Math.Abs(ax - sp.ExitX) <= 2.2;
            if (atEntry || atExit)
            {
                if (SlidingSecretId != sp.Id)
                {
                    SlidingSecretId = sp.Id;
                    SlidingSecretTimer = 0.0;
                    EmitAudioEvent(EventSecretSlide, atEntry ? sp.EntryX : sp.ExitX, atEntry ? sp.EntryY : sp.ExitY, 0, aux: 0);
                }
                return;
            }
        }

        // 7. Light nearest unlit lamp (note: High Lamp 1 at y=4.35 requires climbing the trunk at y=1.25!).
        VillaLampState? bestLamp = null;
        double bestLampD2 = Settings.LampInteractRange * Settings.LampInteractRange;
        foreach (var l in Lamps)
        {
            if (l.Lit) continue;
            double dx = l.X - ax;
            double dy = (l.Y - ay) * 0.85;
            double d2 = dx * dx + dy * dy;
            if (d2 <= bestLampD2) { bestLampD2 = d2; bestLamp = l; }
        }
        if (bestLamp != null)
        {
            bestLamp.Lit = true;
            EmitAudioEvent(EventLampLit, bestLamp.X, bestLamp.Y, 0);
            return;
        }

        // 8. Pick up or set trap at nearest ghost spot!
        VillaSpotState? nearSpot = FindNearestSpot(ax, actor.Y, Settings.TrapInteractRange);
        if (nearSpot != null)
        {
            if (nearSpot.HasTrap)
            {
                nearSpot.HasTrap = false;
                TrapsCarried = Math.Min(Settings.MaxTraps, TrapsCarried + 1);
                SettingTrapSpotId = -1; SettingTrapTimer = 0;
                EmitAudioEvent(EventTrapPickup, nearSpot.X, nearSpot.Y, 0);
                return;
            }
            if (TrapsCarried > 0 && SettingTrapSpotId != nearSpot.Id)
            {
                SettingTrapSpotId = nearSpot.Id;
                SettingTrapTimer = 0.0;
            }
        }
    }

    private void StepSecretSliding(double dt)
    {
        if (SlidingSecretId < 0) return;
        var sp = SecretPassages[SlidingSecretId];
        bool near(VillaV2ChildState c) =>
            c.Layer == 0 &&
            ((Math.Abs(c.Y - sp.EntryY) < 1.0 && Math.Abs(c.X - sp.EntryX) <= 2.6) ||
             (Math.Abs(c.Y - sp.ExitY) < 1.0 && Math.Abs(c.X - sp.ExitX) <= 2.6));

        if (sp.Opened || (!near(Player1) && !(Player2Active && near(Player2))))
        {
            SlidingSecretId = -1;
            SlidingSecretTimer = 0;
            if (!sp.Opened) sp.SlideFraction = 0;
            return;
        }

        SlidingSecretTimer += dt;
        sp.SlideFraction = Math.Clamp(SlidingSecretTimer / Math.Max(0.1, Settings.SecretSlideSec), 0.0, 1.0);
        if (SlidingSecretTimer >= Settings.SecretSlideSec)
        {
            sp.Opened = true;
            sp.SlideFraction = 1.0;
            SlidingSecretId = -1;
            SlidingSecretTimer = 0;
            EmitAudioEvent(EventSecretSlide, sp.EntryX, sp.EntryY, 0, aux: 1);
        }
    }

    private void StepTrapSetting(double dt)
    {
        if (SettingTrapSpotId < 0) return;
        var spot = Spots[SettingTrapSpotId];
        bool p1Near = Player1.Layer == 0 && Dist(Player1.X, Player1.Y, spot.X, spot.Y) <= Settings.TrapInteractRange + 0.5 && Math.Abs(Player1.Y - spot.Y) < 1.5;
        bool p2Near = Player2Active && Player2.Layer == 0 && Dist(Player2.X, Player2.Y, spot.X, spot.Y) <= Settings.TrapInteractRange + 0.5 && Math.Abs(Player2.Y - spot.Y) < 1.5;
        if ((!p1Near && !p2Near) || TrapsCarried <= 0 || spot.HasTrap)
        {
            SettingTrapSpotId = -1; SettingTrapTimer = 0;
            return;
        }

        SettingTrapTimer += dt;
        if (SettingTrapTimer >= Settings.TrapSetSec)
        {
            spot.HasTrap = true;
            TrapsCarried--;
            SettingTrapSpotId = -1; SettingTrapTimer = 0;
            EmitAudioEvent(EventTrapSet, spot.X, spot.Y, 0);
        }
    }

    private void StepHook(bool hookEdge, double dt)
    {
        double handX = Player2.X;
        double handY = Player2.Y + Settings.PlayerHeight * 0.62;
        var ch = Room.Chamber;

        if (Player2.Layer != 0)
        {
            HookState = VillaHookState.Idle;
            HookTipX = handX; HookTipY = handY;
            return;
        }

        if (HookState == VillaHookState.Idle)
        {
            HookTipX = handX; HookTipY = handY;
            if (hookEdge)
            {
                double dLever = Dist(handX, handY, ch.LeverX, ch.LeverY);
                if (dLever <= Settings.HookRange + 0.8)
                {
                    double dx = ch.LeverX - handX, dy = ch.LeverY - handY;
                    double d = Math.Max(1e-4, Math.Sqrt(dx * dx + dy * dy));
                    hookDirX = dx / d; hookDirY = dy / d;
                }
                else
                {
                    hookDirX = Player2.Facing >= 0 ? 1.0 : -1.0; hookDirY = 0.2;
                    double len = Math.Sqrt(hookDirX * hookDirX + hookDirY * hookDirY);
                    hookDirX /= len; hookDirY /= len;
                }
                HookState = VillaHookState.Extending;
            }
            return;
        }

        if (HookState == VillaHookState.Extending)
        {
            HookTipX += hookDirX * Settings.HookSpeed * dt;
            HookTipY += hookDirY * Settings.HookSpeed * dt;
            if (Dist(HookTipX, HookTipY, ch.LeverX, ch.LeverY) <= 1.25)
            {
                HookTipX = ch.LeverX; HookTipY = ch.LeverY;
                HookState = VillaHookState.HoldingLever;
                hookHoldTimer = Settings.HookLeverHoldSec;
                EmitAudioEvent(EventLeverPull, ch.LeverX, ch.LeverY, 0);
                return;
            }
            if (Dist(HookTipX, HookTipY, handX, handY) >= Settings.HookRange ||
                HookTipX < Room.WallThickness || HookTipX > Room.TotalWidth - Room.WallThickness ||
                HookTipY < 0.1 || HookTipY > Room.Height - 0.1)
                HookState = VillaHookState.Retracting;
            return;
        }

        if (HookState == VillaHookState.HoldingLever)
        {
            HookTipX = ch.LeverX; HookTipY = ch.LeverY;
            if (GateBoltedOpen || Dist(handX, handY, ch.LeverX, ch.LeverY) > Settings.HookRange + 1.5 || (Player2Active && hookEdge))
            {
                HookState = VillaHookState.Retracting;
                return;
            }
            if (!PartnerPullingLever)
            {
                hookHoldTimer -= dt;
                if (hookHoldTimer <= 0) HookState = VillaHookState.Retracting;
            }
            return;
        }

        if (HookState == VillaHookState.Retracting)
        {
            double dx = handX - HookTipX, dy = handY - HookTipY;
            double d = Math.Sqrt(dx * dx + dy * dy);
            if (d <= Settings.HookRetractSpeed * dt + 0.3)
            {
                HookState = VillaHookState.Idle;
                HookTipX = handX; HookTipY = handY;
            }
            else
            {
                HookTipX += (dx / d) * Settings.HookRetractSpeed * dt;
                HookTipY += (dy / d) * Settings.HookRetractSpeed * dt;
            }
        }
    }

    // -------------------------------------------------------------------------
    // Computer Partner AI (uses diagonal stairs, doors, back rooms, trapdoor, passages!)
    // -------------------------------------------------------------------------

    private VillaV2PlayerInput ComputePartnerInput(double dt, out bool fireHook, out bool pressUse, out bool pressUp, out bool pressDown)
    {
        fireHook = false; pressUse = false; pressUp = false; pressDown = false;
        var ch = Room.Chamber;

        if (PartnerPullingLever)
        {
            if (GateBoltedOpen) { PartnerPullingLever = false; partnerWaitLeverTimeout = 0; }
            else
            {
                partnerWaitLeverTimeout += dt;
                if (partnerWaitLeverTimeout > 35.0) { PartnerPullingLever = false; partnerWaitLeverTimeout = 0; }
                else
                {
                    double lx = ch.LeverX - 1.2, ly = Room.UpperFloorY;
                    if (Player2.Layer == 0 && Dist(Player2.X, Player2.Y, lx, ly) <= 2.4 && Player2.Grounded)
                    {
                        if (HookState == VillaHookState.Idle) fireHook = true;
                        partnerStuckTimer = 0;
                        return default;
                    }
                    return SteerChildTo(Player2, 0, lx, ly, allowSecretShortcuts: true, dt, out pressUse, out pressUp, out pressDown, trackStuck: true);
                }
            }
        }

        if (PartnerWaiting)
        {
            partnerStuckTimer = 0;
            partnerBestTargetDist = double.MaxValue;
            return default;
        }

        if (Player1.InstrumentHeld && Player1.Layer == Player2.Layer && Dist(Player2.X, Player2.Y, Player1.X, Player1.Y) <= 6.0 && Math.Abs(Player2.Y - Player1.Y) < 1.8)
        {
            partnerStuckTimer = 0;
            return default;
        }

        double maxW = Player1.Layer == 0 ? Room.TotalWidth : GetBackRoom(Player1.Layer).Width;
        double followX = Math.Clamp(Player1.X - Player1.Facing * Settings.PartnerFollowDistance, 1.5, maxW - 1.5);
        double followY = Player1.Y;
        if (Player1.Layer == 0 && !GateOpen && followY >= ch.FloorY - 0.5 && followX > ch.GateX)
            followX = ch.GateX - 1.0;

        if (Player2.Layer == Player1.Layer && Dist(Player2.X, Player2.Y, followX, followY) <= 1.4 && Math.Abs(Player2.Y - followY) < 1.2 && Player2.OnStairId < 0)
        {
            partnerStuckTimer = 0;
            partnerBestTargetDist = double.MaxValue;
            return default;
        }

        return SteerChildTo(Player2, Player1.Layer, followX, followY, allowSecretShortcuts: true, dt, out pressUse, out pressUp, out pressDown, trackStuck: true);
    }

    /// <summary>
    /// Shared, honest spatial navigator over the villa's real architecture (diagonal stairs, swinging doors,
    /// back rooms, open trapdoor, open secret passages, and jumping the broken-floorboard gap).
    /// Used by the computer partner AND available to fair bots (uses ZERO ghost data!).
    /// </summary>
    public VillaV2PlayerInput SteerChildTo(
        VillaV2ChildState c,
        int targetLayer,
        double targetX,
        double targetY,
        bool allowSecretShortcuts,
        double dt,
        out bool pressUse,
        out bool pressUp,
        out bool pressDown,
        bool trackStuck = false)
    {
        pressUse = false; pressUp = false; pressDown = false;

        // Effective distance for partner stuck-hop detection (3.0 s without progress -> puff hop!).
        if (trackStuck)
        {
            var effC = GetEffectiveMainPos(c);
            double effTx = targetLayer == 0 ? targetX : MapBackToMain(targetLayer, targetX).X;
            double effTy = targetLayer == 0 ? targetY : MapBackToMain(targetLayer, targetX).Y;
            double curDist = Dist(effC.X, effC.Y, effTx, effTy) + (c.Layer != targetLayer ? 6.0 : 0.0);
            if (curDist < partnerBestTargetDist - 0.5)
            {
                partnerBestTargetDist = curDist;
                partnerStuckTimer = 0.0;
            }
            else
            {
                partnerStuckTimer += dt;
            }
            if (partnerStuckTimer >= Settings.PartnerStuckHopSec)
            {
                TeleportChildWithPuff(c, targetLayer, targetX, targetY);
                return default;
            }
        }

        // If currently climbing/descending a diagonal stair, pick the stair exit with lower total Dijkstra time!
        if (c.OnStairId >= 0)
        {
            var st = Room.DiagonalStairs[c.OnStairId];
            double len = Dist(st.BottomX, st.BottomY, st.TopX, st.TopY);
            double costViaTop = (1.0 - c.StairT) * len / Settings.StairSpeed + PlanNextMove(0, st.TopX, st.TopY, targetLayer, targetX, targetY, allowSecretShortcuts).Cost;
            double costViaBot = c.StairT * len / Settings.StairSpeed + PlanNextMove(0, st.BottomX, st.BottomY, targetLayer, targetX, targetY, allowSecretShortcuts).Cost;
            bool goUp = costViaTop <= costViaBot;
            return new VillaV2PlayerInput(UpHeld: goUp, DownHeld: !goUp);
        }

        // Choose the fastest immediate sub-step using shortest-time path across real villa edges!
        // Snap airborne Y to its floor plane so mid-jump height never disconnects from the floor graph.
        double planSrcY = c.Layer != 0 ? 0.0 :
            c.Y >= Room.Chamber.FloorY - 0.6 ? Room.Chamber.FloorY :
            c.Y >= Room.UpperFloorY - 0.6 ? Room.UpperFloorY : 0.0;
        var nextAction = PlanNextMove(c.Layer, c.X, planSrcY, targetLayer, targetX, targetY, allowSecretShortcuts).Action;

        // Execute the planned immediate action cleanly with real controls!
        if (nextAction.Kind == NavActionKind.UseBackDoorOrSecret)
        {
            if (Math.Abs(c.X - nextAction.X) <= 1.2)
            {
                if (!c.Grounded || c.PortalCooldown > 0) return default;
                pressUp = true;
                return new VillaV2PlayerInput(UpPressed: true);
            }
            return WalkHorizontalOnLayer(c, nextAction.X, out pressUse);
        }

        if (nextAction.Kind == NavActionKind.ClimbStairUp)
        {
            var st = Room.DiagonalStairs[nextAction.Id];
            if (Math.Abs(c.X - st.BottomX) <= 1.2)
                return new VillaV2PlayerInput(UpHeld: true, UpPressed: true);
            return WalkHorizontalOnLayer(c, st.BottomX, out pressUse);
        }

        if (nextAction.Kind == NavActionKind.DescendStairDown)
        {
            var st = Room.DiagonalStairs[nextAction.Id];
            if (Math.Abs(c.X - st.TopX) <= 1.2)
                return new VillaV2PlayerInput(DownHeld: true, DownPressed: true);
            return WalkHorizontalOnLayer(c, st.TopX, out pressUse);
        }

        if (nextAction.Kind == NavActionKind.DropTrapdoor)
        {
            var td = Room.Trapdoor;
            if (Math.Abs(c.X - td.X) <= 0.9)
            {
                if (!c.Grounded || c.DropThroughTimer > 0) return default;
                pressDown = true;
                return new VillaV2PlayerInput(DownPressed: true);
            }
            return WalkHorizontalOnLayer(c, td.X, out pressUse);
        }

        return WalkHorizontalOnLayer(c, nextAction.X, out pressUse);
    }

    private VillaV2PlayerInput WalkHorizontalOnLayer(VillaV2ChildState c, double goalX, out bool pressUse)
    {
        pressUse = false;
        double dx = goalX - c.X;
        double mv = Math.Abs(dx) < 0.25 ? 0.0 : Math.Sign(dx);
        bool jump = false;
        bool jumpHeld = !c.Grounded;

        if (c.Layer == 0)
        {
            // Open any closed room door directly in front of us!
            foreach (var d in Doors)
            {
                if (d.IsOpen) continue;
                if (Math.Abs(c.Y - d.Y) < 1.2 && Math.Abs(c.X - d.X) <= 2.2 && Math.Sign(d.X - c.X) == Math.Sign(dx))
                {
                    pressUse = true;
                    break;
                }
            }

            // Jump cleanly over the single broken-floorboard gap on upper floor (x = 74.0..77.2)!
            var gap = Room.BrokenGap;
            if (Math.Abs(c.Y - gap.FloorY) < 0.8 && Math.Abs(mv) > 0.1)
            {
                double gapCenter = gap.X + gap.Width * 0.5;
                double ahead = (gapCenter - c.X) * mv;
                if (ahead > 1.0 && ahead < gap.Width * 0.5 + 1.3 && c.Grounded)
                {
                    jump = true;
                    jumpHeld = true;
                }
            }
        }

        return new VillaV2PlayerInput(MoveX: mv, JumpPressed: jump, JumpHeld: jumpHeld, UsePressed: pressUse);
    }

    private enum NavActionKind { Walk, ClimbStairUp, DescendStairDown, UseBackDoorOrSecret, DropTrapdoor }
    private readonly record struct NavAction(NavActionKind Kind, double X, int Id = -1);

    private (NavAction Action, double Cost) PlanNextMove(int srcLayer, double srcX, double srcY, int dstLayer, double dstX, double dstY, bool allowSecretShortcuts)
    {
        // Build small waypoint graph (~20 nodes) and run Dijkstra by travel time!
        // Node 0 = start, Node 1 = goal, followed by stair ends, back door ends, trapdoor ends, secret passage ends.
        var nodes = new List<(int Layer, double X, double Y)>
        {
            (srcLayer, srcX, srcY),
            (dstLayer, dstX, dstY)
        };

        var edges = new List<(int From, int To, double Cost, NavAction FirstAction)>();
        double spd = Settings.MoveSpeed;

        int AddNode(int l, double x, double y)
        {
            nodes.Add((l, x, y));
            return nodes.Count - 1;
        }

        // Diagonal stairs
        foreach (var st in Room.DiagonalStairs)
        {
            int b = AddNode(0, st.BottomX, st.BottomY);
            int t = AddNode(0, st.TopX, st.TopY);
            double len = Dist(st.BottomX, st.BottomY, st.TopX, st.TopY);
            double cost = len / Settings.StairSpeed + 0.15;
            edges.Add((b, t, cost, new NavAction(NavActionKind.ClimbStairUp, st.BottomX, st.Id)));
            edges.Add((t, b, cost, new NavAction(NavActionKind.DescendStairDown, st.TopX, st.Id)));
        }

        // Back rooms (always usable!)
        foreach (var br in Room.BackRooms)
        {
            int ml = AddNode(0, br.LeftMainX, br.MainFloorY);
            int mr = AddNode(0, br.RightMainX, br.MainFloorY);
            int bl = AddNode(br.Id, br.LeftBackX, 0.0);
            int brn = AddNode(br.Id, br.RightBackX, 0.0);
            edges.Add((ml, bl, 0.35, new NavAction(NavActionKind.UseBackDoorOrSecret, br.LeftMainX)));
            edges.Add((bl, ml, 0.35, new NavAction(NavActionKind.UseBackDoorOrSecret, br.LeftBackX)));
            edges.Add((mr, brn, 0.35, new NavAction(NavActionKind.UseBackDoorOrSecret, br.RightMainX)));
            edges.Add((brn, mr, 0.35, new NavAction(NavActionKind.UseBackDoorOrSecret, br.RightBackX)));
        }

        // Open trapdoor (if allowed and open)
        if (allowSecretShortcuts && TrapdoorOpen)
        {
            int top = AddNode(0, Room.Trapdoor.X, Room.Trapdoor.TopY);
            int bot = AddNode(0, Room.Trapdoor.X, Room.Trapdoor.BottomY);
            edges.Add((top, bot, 0.55, new NavAction(NavActionKind.DropTrapdoor, Room.Trapdoor.X)));
        }

        // Open secret passages (if allowed and opened)
        if (allowSecretShortcuts)
        {
            foreach (var sp in SecretPassages)
            {
                if (!sp.Opened) continue;
                int a = AddNode(0, sp.EntryX, sp.EntryY);
                int b = AddNode(0, sp.ExitX, sp.ExitY);
                edges.Add((a, b, 0.35, new NavAction(NavActionKind.UseBackDoorOrSecret, sp.EntryX)));
                edges.Add((b, a, 0.35, new NavAction(NavActionKind.UseBackDoorOrSecret, sp.ExitX)));
            }
        }

        // Connect all same-layer, same-floor nodes horizontally!
        int nCount = nodes.Count;
        for (int i = 0; i < nCount; i++)
        {
            for (int j = i + 1; j < nCount; j++)
            {
                if (nodes[i].Layer != nodes[j].Layer) continue;
                if (Math.Abs(nodes[i].Y - nodes[j].Y) > 1.3) continue;
                // Don't cross closed chamber gate horizontally
                if (nodes[i].Layer == 0 && !GateOpen && nodes[i].Y >= Room.Chamber.FloorY - 0.6)
                {
                    if ((nodes[i].X < Room.Chamber.GateX && nodes[j].X > Room.Chamber.GateX) ||
                        (nodes[j].X < Room.Chamber.GateX && nodes[i].X > Room.Chamber.GateX))
                        continue;
                }
                double walkCost = Math.Abs(nodes[i].X - nodes[j].X) / spd;
                // Add slight penalty for crossing closed doors (takes a tap of E) and broken gap (jump)
                if (nodes[i].Layer == 0)
                {
                    double xMin = Math.Min(nodes[i].X, nodes[j].X);
                    double xMax = Math.Max(nodes[i].X, nodes[j].X);
                    foreach (var d in Doors)
                        if (!d.IsOpen && Math.Abs(nodes[i].Y - d.Y) < 1.2 && d.X > xMin && d.X < xMax)
                            walkCost += 0.25;
                    if (Math.Abs(nodes[i].Y - Room.BrokenGap.FloorY) < 0.8 && Room.BrokenGap.X > xMin && Room.BrokenGap.X < xMax)
                        walkCost += 0.35;
                }
                edges.Add((i, j, walkCost, new NavAction(NavActionKind.Walk, nodes[j].X)));
                edges.Add((j, i, walkCost, new NavAction(NavActionKind.Walk, nodes[i].X)));
            }
        }

        // Dijkstra from node 0 to node 1
        var dist = new double[nCount];
        var prev = new int[nCount];
        var prevAct = new NavAction[nCount];
        var used = new bool[nCount];
        Array.Fill(dist, double.PositiveInfinity);
        Array.Fill(prev, -1);
        dist[0] = 0.0;

        for (int iter = 0; iter < nCount; iter++)
        {
            int u = -1;
            double best = double.PositiveInfinity;
            for (int i = 0; i < nCount; i++)
                if (!used[i] && dist[i] < best) { best = dist[i]; u = i; }
            if (u < 0 || u == 1) break;
            used[u] = true;

            foreach (var e in edges)
            {
                if (e.From != u) continue;
                double nd = dist[u] + e.Cost;
                if (nd < dist[e.To])
                {
                    dist[e.To] = nd;
                    prev[e.To] = u;
                    prevAct[e.To] = e.FirstAction;
                }
            }
        }

        if (prev[1] == -1) return (new NavAction(NavActionKind.Walk, dstX), 9999.0);
        int cur = 1;
        while (prev[cur] != 0 && prev[cur] != -1) cur = prev[cur];
        var act = prevAct[cur];
        // If first step is Walk to node `cur`, and next step from `cur` is a portal/stair right where we already are, execute it!
        if (act.Kind == NavActionKind.Walk && cur != 1 && Math.Abs(srcX - nodes[cur].X) < 0.9)
        {
            // Find the step leaving `cur` toward `1`
            int nextAfter = 1;
            while (prev[nextAfter] != cur && prev[nextAfter] != -1) nextAfter = prev[nextAfter];
            if (prev[nextAfter] == cur) return (prevAct[nextAfter], dist[1]);
        }
        return (act, dist[1]);
    }

    private (double X, double Y) MapBackToMain(int layer, double bx)
    {
        var br = GetBackRoom(layer);
        double t = Math.Clamp((bx - br.LeftBackX) / Math.Max(0.5, br.RightBackX - br.LeftBackX), 0.0, 1.0);
        return (br.LeftMainX + (br.RightMainX - br.LeftMainX) * t, br.MainFloorY);
    }

    private void TeleportChildWithPuff(VillaV2ChildState c, int targetLayer, double tx, double ty)
    {
        double maxW = targetLayer == 0 ? Room.TotalWidth : GetBackRoom(targetLayer).Width;
        double cx = Math.Clamp(tx, Room.WallThickness + 0.8, maxW - Room.WallThickness - 0.8);
        if (targetLayer == 0 && !GateOpen && ty >= Room.Chamber.FloorY - 0.5 && cx > Room.Chamber.GateX - 0.5)
            cx = Room.Chamber.GateX - 0.9;

        c.Layer = targetLayer;
        c.X = cx;
        c.Y = Math.Max(0.0, ty);
        c.Vx = 0; c.Vy = 0; c.OnStairId = -1; c.Grounded = true;
        PartnerPuffLayer = targetLayer;
        PartnerPuffX = c.X;
        PartnerPuffY = c.Y + 0.7;
        PartnerPuffTimer = Settings.PuffDurationSec;
        if (c == Player2) PartnerPuffCount++;
        partnerStuckTimer = 0;
        partnerBestTargetDist = double.MaxValue;
        EmitAudioEvent(EventPartnerPuff, c.X, c.Y + 0.7, targetLayer);
    }

    // -------------------------------------------------------------------------
    // Ghost AI (identical v1 rules + audibly slams closed doors when passing!)
    // -------------------------------------------------------------------------

    private void StepFootprints(double dt)
    {
        for (int i = Footprints.Count - 1; i >= 0; i--)
        {
            var fp = Footprints[i];
            double age = fp.Age + dt;
            if (age >= fp.MaxAge) Footprints.RemoveAt(i);
            else Footprints[i] = fp with { Age = age };
        }
    }

    private void TryStampFootprint(double gx, double floorY, double dirX)
    {
        double dx = gx - lastFootprintX, dy = floorY - lastFootprintY;
        double d = Math.Sqrt(dx * dx + dy * dy);
        if (d > 4.5) { lastFootprintX = gx; lastFootprintY = floorY; return; }
        footprintStrideAccum += d;
        lastFootprintX = gx; lastFootprintY = floorY;
        if (footprintStrideAccum >= Settings.FootprintStrideUnits)
        {
            footprintStrideAccum -= Settings.FootprintStrideUnits;
            Footprints.Add(new VillaFootprint(gx, floorY + 0.08, Math.Abs(dirX) > 0.05 ? Math.Sign(dirX) : 1.0, nextFootLeft, 0.0, Settings.FootprintFadeSec));
            nextFootLeft = !nextFootLeft;
            if (Footprints.Count > 64) Footprints.RemoveAt(0);
        }
    }

    private void CheckGhostClosedDoorSlam(double prevX, double newX, double gy)
    {
        foreach (var d in Doors)
        {
            if (d.IsOpen || d.SlamTimer > 0.2) continue;
            if (Math.Abs(gy - (d.Y + 1.15)) > 2.2) continue;
            if ((prevX <= d.X && newX >= d.X) || (prevX >= d.X && newX <= d.X))
            {
                d.SlamTimer = 1.0;
                DoorSlamCount++;
                EmitSoundCue(VillaSignKind.DoorSlam, d.X, d.Y + 1.5);
                EmitAudioEvent(EventDoorSlam, d.X, d.Y + 1.5, 0);
            }
        }
    }

    private void StepGhost(double dt, VillaV2PlayerInput p1In)
    {
        GhostInBeam = Player1.Layer == 0 && IsPointInNarrowBeam(GhostX, GhostY, Settings.GhostRadius + 0.45);

        ghostSoundTimer -= dt;
        if (ghostSoundTimer <= 0)
        {
            EmitSoundCue(VillaSignKind.GhostSound, GhostX, GhostY);
            EmitAudioEvent(EventGhostSound, GhostX, GhostY, 0);
            ghostSoundTimer = ListeningTestFreezeGhost ? 3.5 : NextDouble(Settings.GhostSoundMinSec, Settings.GhostSoundMaxSec);
        }

        if (ListeningTestFreezeGhost)
        {
            GhostX = Spots[CurrentSpotId].X;
            GhostY = Spots[CurrentSpotId].Y + 1.15;
            return;
        }

        ghostDisturbanceTimer -= dt;
        if (ghostDisturbanceTimer <= 0 && GhostPhase == VillaGhostPhase.Calm)
        {
            TriggerDisturbance();
            ghostDisturbanceTimer = NextDouble(Settings.GhostDisturbanceMinSec, Settings.GhostDisturbanceMaxSec);
        }

        double prevGx = GhostX;

        switch (GhostPhase)
        {
            case VillaGhostPhase.Calm:
            {
                if (GhostInBeam && FrightCooldown <= 0)
                {
                    TriggerFright();
                    return;
                }

                if (ghostPath.Count > 0 && ghostPathStep < ghostPath.Count)
                {
                    int nextSpotId = ghostPath[ghostPathStep];
                    if (Spots[nextSpotId].HasTrap)
                    {
                        ghostPath.Clear();
                        ghostStayTimer = NextDouble(2.0, 4.5);
                        GhostX = Spots[CurrentSpotId].X;
                        GhostY = Spots[CurrentSpotId].Y + 1.15;
                        break;
                    }

                    ghostEdgeProgress += dt / Math.Max(0.5, Settings.GhostTravelSecPerSpot);
                    double t = Math.Clamp(ghostEdgeProgress, 0.0, 1.0);
                    GhostX = ghostEdgeStartX + (ghostEdgeEndX - ghostEdgeStartX) * t;
                    GhostY = ghostEdgeStartY + (ghostEdgeEndY - ghostEdgeStartY) * t;
                    CheckGhostClosedDoorSlam(prevGx, GhostX, GhostY);
                    TryStampFootprint(GhostX, GhostY > 4.0 ? Room.UpperFloorY : 0.0, ghostEdgeEndX - ghostEdgeStartX);

                    if (ghostEdgeProgress >= 1.0)
                    {
                        CurrentSpotId = nextSpotId;
                        GhostX = Spots[CurrentSpotId].X;
                        GhostY = Spots[CurrentSpotId].Y + 1.15;
                        ghostPathStep++;
                        if (ghostPathStep < ghostPath.Count) StartNextCalmEdge();
                        else { ghostPath.Clear(); ghostStayTimer = NextDouble(Settings.GhostStayMinSec, Settings.GhostStayMaxSec); }
                    }
                }
                else
                {
                    GhostX = Spots[CurrentSpotId].X;
                    GhostY = Spots[CurrentSpotId].Y + 1.15;
                    ghostStayTimer -= dt;
                    if (ghostStayTimer <= 0) ChooseNextCalmPath();
                }
                break;
            }

            case VillaGhostPhase.Fleeing:
            {
                RecordSign();
                var dst = Spots[fleeTargetSpotId];
                double tx = dst.X, ty = dst.Y + 1.15;
                double dx = tx - GhostX, dy = ty - GhostY;
                double d = Math.Sqrt(dx * dx + dy * dy);
                if (d <= Settings.GhostFleeSpeed * dt + 0.25)
                {
                    CurrentSpotId = fleeTargetSpotId;
                    GhostX = tx; GhostY = ty;
                    CheckGhostClosedDoorSlam(prevGx, GhostX, GhostY);
                    fleeTargetSpotId = -1; ghostPath.Clear();

                    if (dst.HasTrap)
                    {
                        dst.HasTrap = false;
                        LastCatchTrapSpotId = dst.Id;
                        TrapSnapCount++;
                        GhostPhase = VillaGhostPhase.TrappedTugOfWar;
                        TugProgressSec = 0; TugBeamLostTimer = 0;
                        TugEngaged = GhostInBeam;
                        TugArrivalTimer = 5.0;
                        TugLungeState = 0;
                        TugLungeDir = NextInt(2) == 0 ? -1 : 1;
                        tugLungeTimer = NextDouble(Settings.TugLungeIntervalMinSec, Settings.TugLungeIntervalMaxSec);
                        tugAnchorX = tx; tugAnchorY = ty;
                        EmitAudioEvent(EventTrapSnap, GhostX, GhostY, 0);
                        EmitSoundCue(VillaSignKind.GhostVisible, GhostX, GhostY);
                    }
                    else
                    {
                        WastedFrightCount++;
                        LoseFlame();
                        if (Outcome == VillaRoundOutcome.InProgress)
                        {
                            if (PostHuntBreakTimer <= 0) { GhostPhase = VillaGhostPhase.Hunting; HuntTimer = Settings.GhostHuntDurationSec; }
                            else { GhostPhase = VillaGhostPhase.Calm; ghostStayTimer = NextDouble(Settings.GhostStayMinSec * 0.6, Settings.GhostStayMaxSec * 0.8); }
                        }
                    }
                }
                else
                {
                    GhostX += (dx / d) * Settings.GhostFleeSpeed * dt;
                    GhostY += (dy / d) * Settings.GhostFleeSpeed * dt;
                    CheckGhostClosedDoorSlam(prevGx, GhostX, GhostY);
                    TryStampFootprint(GhostX, GhostY > 4.0 ? Room.UpperFloorY : 0.0, dx);
                }
                break;
            }

            case VillaGhostPhase.Hunting:
            {
                RecordSign();
                HuntTimer -= dt;
                if (HuntTimer <= 0)
                {
                    GhostPhase = VillaGhostPhase.Calm;
                    PostHuntBreakTimer = Settings.GhostPostHuntBreakSec;
                    CurrentSpotId = FindNearestSpotId(GhostX, GhostY);
                    ghostStayTimer = NextDouble(Settings.GhostStayMinSec * 0.5, Settings.GhostStayMaxSec * 0.7);
                    EmitAudioEvent(EventHuntOver, GhostX, GhostY, 0);
                    break;
                }

                // Target Player 1 on Layer 0 (if Player 1 ducked into a back room, ghost hovers near the door outside).
                var effP1 = GetEffectiveMainPos(Player1);
                bool p1Safe = Player1.Layer != 0 || IsChildInLitLamp(Player1);
                double tx = effP1.X, ty = effP1.Y + 0.9;
                if (p1Safe)
                {
                    double dir = GhostX >= tx ? 1.0 : -1.0;
                    tx = Math.Clamp(tx + dir * (Settings.LampSafeRadius + 1.2), 1.0, Room.TotalWidth - 1.0);
                }

                double dx = tx - GhostX, dy = ty - GhostY;
                double d = Math.Sqrt(dx * dx + dy * dy);
                if (d > 0.25)
                {
                    GhostX += (dx / d) * Settings.GhostHuntSpeed * dt;
                    GhostY += (dy / d) * Settings.GhostHuntSpeed * dt;
                    CheckGhostClosedDoorSlam(prevGx, GhostX, GhostY);
                }

                if (!p1Safe && hitInvulnTimer <= 0 && Dist(GhostX, GhostY, Player1.X, Player1.Y + 0.75) <= Settings.GhostRadius + 0.45)
                {
                    hitInvulnTimer = 1.5;
                    LoseFlame();
                    if (Outcome == VillaRoundOutcome.InProgress)
                    {
                        GhostPhase = VillaGhostPhase.Calm;
                        PostHuntBreakTimer = Settings.GhostPostHuntBreakSec;
                        CurrentSpotId = FindNearestSpotId(GhostX, GhostY);
                        ghostStayTimer = NextDouble(Settings.GhostStayMinSec * 0.5, Settings.GhostStayMaxSec * 0.7);
                        EmitAudioEvent(EventHuntOver, GhostX, GhostY, 0);
                    }
                }
                break;
            }

            case VillaGhostPhase.TrappedTugOfWar:
            {
                RecordSign();
                if (!TugEngaged)
                {
                    if (GhostInBeam) { TugEngaged = true; TugBeamLostTimer = 0; }
                    else
                    {
                        TugArrivalTimer -= dt;
                        GhostX = tugAnchorX + Math.Sin(Time * 16.0) * 0.22;
                        GhostY = tugAnchorY + Math.Cos(Time * 13.0) * 0.14;
                        if (TugArrivalTimer <= 0) BreakFreeFromTug();
                        break;
                    }
                }

                tugLungeTimer -= dt;
                if (TugLungeState == 0)
                {
                    GhostX = MoveToward(GhostX, tugAnchorX + Math.Sin(Time * 6.0) * 0.35, dt * 4.5);
                    GhostY = MoveToward(GhostY, tugAnchorY + Math.Sin(Time * 4.5) * 0.20, dt * 3.5);
                    if (tugLungeTimer <= 0)
                    {
                        TugLungeState = 1;
                        TugLungeDir = NextInt(2) == 0 ? -1 : 1;
                        tugLungeTimer = Settings.TugLeanSec;
                        EmitAudioEvent(EventTugLean, GhostX, GhostY, 0, aux: TugLungeDir);
                    }
                }
                else if (TugLungeState == 1)
                {
                    GhostX = MoveToward(GhostX, tugAnchorX + TugLungeDir * 0.75, dt * 4.0);
                    GhostY = MoveToward(GhostY, tugAnchorY + 0.18, dt * 3.0);
                    if (tugLungeTimer <= 0) { TugLungeState = 2; tugLungeTimer = Settings.TugLungeSec; }
                }
                else
                {
                    bool countering = (p1In.MoveX * TugLungeDir) < -0.2;
                    double shift = countering ? Settings.TugLungeShiftUnits * 0.55 : Settings.TugLungeShiftUnits;
                    GhostX = MoveToward(GhostX, Math.Clamp(tugAnchorX + TugLungeDir * shift, 1.0, Room.TotalWidth - 1.0), dt * 8.5);
                    GhostY = MoveToward(GhostY, tugAnchorY + Math.Sin(Time * 18.0) * 0.25, dt * 5.0);

                    if (Player1.Layer == 0)
                    {
                        double pull = (countering ? 0.35 : 1.0) * Settings.TugPullStrength * TugLungeDir * dt;
                        Player1.X = Math.Clamp(Player1.X + pull, Room.WallThickness + 0.5, Room.TotalWidth - Room.WallThickness - 0.5);
                    }
                    if (tugLungeTimer <= 0)
                    {
                        TugLungeState = 0;
                        tugLungeTimer = NextDouble(Settings.TugLungeIntervalMinSec, Settings.TugLungeIntervalMaxSec);
                    }
                }

                GhostInBeam = Player1.Layer == 0 && IsPointInNarrowBeam(GhostX, GhostY, Settings.GhostRadius + 0.55);
                if (GhostInBeam)
                {
                    TugBeamLostTimer = 0;
                    bool countering = TugLungeState == 2 && (p1In.MoveX * TugLungeDir) < -0.2;
                    TugProgressSec += dt * (countering ? Settings.TugCounterBonus : 1.0);
                    if (TugProgressSec >= Settings.TugDurationSec)
                    {
                        GhostPhase = VillaGhostPhase.Caught;
                        Outcome = VillaRoundOutcome.Won;
                        EmitAudioEvent(EventGhostCaught, GhostX, GhostY, 0);
                    }
                }
                else
                {
                    TugBeamLostTimer += dt;
                    if (TugBeamLostTimer >= Settings.TugBeamGraceSec) BreakFreeFromTug();
                }
                break;
            }
        }
    }

    private void BreakFreeFromTug()
    {
        LoseFlame();
        if (Outcome == VillaRoundOutcome.InProgress)
        {
            GhostPhase = VillaGhostPhase.Calm;
            FrightCooldown = Settings.GhostFrightCooldownSec;
            TugEngaged = false; TugLungeState = 0;
            ghostStayTimer = NextDouble(Settings.GhostStayMinSec * 0.5, Settings.GhostStayMaxSec * 0.8);
            ChooseNextCalmPath();
        }
    }

    private void LoseFlame()
    {
        Flames = Math.Max(0, Flames - 1);
        EmitAudioEvent(EventFlameLost, Player1.X, Player1.Y, Player1.Layer);
        if (Flames <= 0) { GhostPhase = VillaGhostPhase.Lost; Outcome = VillaRoundOutcome.Lost; }
    }

    private void TriggerFright()
    {
        FrightCount++;
        FrightCooldown = Settings.GhostFrightCooldownSec;
        GhostRevealFlashTimer = 1.2;
        EmitAudioEvent(EventGhostFright, GhostX, GhostY, 0);
        RecordSign();

        int anchorId = FindNearestSpotId(GhostX, GhostY);
        var anchor = Spots[anchorId];
        var unblocked = new List<int>();
        var unblockedAway = new List<int>();
        double awayX = anchor.X - Player1.X;
        double awayY = (anchor.Y + 1.0) - (Player1.Y + 1.0);

        foreach (int nid in anchor.Neighbors)
        {
            var n = Spots[nid];
            bool blocked = IsNeighborBlockedByChild(anchor, n, Player1) || IsNeighborBlockedByChild(anchor, n, Player2);
            if (blocked) continue;
            unblocked.Add(nid);
            double dot = (n.X - anchor.X) * awayX + (n.Y - anchor.Y) * awayY;
            if (dot > 0.1) unblockedAway.Add(nid);
        }

        if (unblockedAway.Count > 0) fleeTargetSpotId = unblockedAway[NextInt(unblockedAway.Count)];
        else if (unblocked.Count > 0) fleeTargetSpotId = unblocked[NextInt(unblocked.Count)];
        else
        {
            int farId = anchor.Neighbors[0];
            double farD = -1;
            foreach (int nid in anchor.Neighbors)
            {
                double d = Dist(Spots[nid].X, Spots[nid].Y, Player1.X, Player1.Y);
                if (d > farD) { farD = d; farId = nid; }
            }
            fleeTargetSpotId = farId;
        }
        GhostPhase = VillaGhostPhase.Fleeing;
    }

    private bool IsNeighborBlockedByChild(VillaSpotState from, VillaSpotState to, VillaV2ChildState c)
    {
        if (c.Layer != 0) return false;
        if (Math.Abs(c.Y - to.Y) < 2.2 && Math.Abs(c.X - to.X) <= Settings.ChildBlockRadius) return true;
        if (from.Floor == to.Floor && Math.Abs(c.Y - from.Y) < 2.2)
        {
            double minX = Math.Min(from.X, to.X) - 1.5;
            double maxX = Math.Max(from.X, to.X) + 1.5;
            if (c.X >= minX && c.X <= maxX && (c.X - from.X) * Math.Sign(to.X - from.X) > -1.0)
                return true;
        }
        return false;
    }

    private void ChooseNextCalmPath()
    {
        var candidates = FavoriteSpotIds.Where(id => id != CurrentSpotId && !Spots[id].HasTrap).ToList();
        if (candidates.Count == 0) { ghostStayTimer = NextDouble(4.0, 8.0); return; }
        for (int tries = 0; tries < candidates.Count; tries++)
        {
            int idx = NextInt(candidates.Count);
            int target = candidates[idx];
            candidates.RemoveAt(idx);
            var path = FindCalmSpotPath(CurrentSpotId, target);
            if (path.Count > 0)
            {
                ghostPath.Clear(); ghostPath.AddRange(path); ghostPathStep = 0;
                StartNextCalmEdge();
                return;
            }
        }
        ghostStayTimer = NextDouble(4.0, 8.0);
    }

    private void StartNextCalmEdge()
    {
        int nextId = ghostPath[ghostPathStep];
        ghostEdgeStartX = GhostX; ghostEdgeStartY = GhostY;
        ghostEdgeEndX = Spots[nextId].X; ghostEdgeEndY = Spots[nextId].Y + 1.15;
        ghostEdgeProgress = 0.0;
    }

    private List<int> FindCalmSpotPath(int startId, int goalId)
    {
        var prev = new int[Spots.Length];
        Array.Fill(prev, -1);
        var q = new Queue<int>();
        prev[startId] = startId; q.Enqueue(startId);
        while (q.Count > 0)
        {
            int cur = q.Dequeue();
            if (cur == goalId) break;
            foreach (int nb in Spots[cur].Neighbors)
            {
                if (prev[nb] != -1 || Spots[nb].HasTrap) continue;
                prev[nb] = cur; q.Enqueue(nb);
            }
        }
        var path = new List<int>();
        if (prev[goalId] == -1) return path;
        int n = goalId;
        while (n != startId) { path.Add(n); n = prev[n]; }
        path.Reverse();
        return path;
    }

    private void TriggerDisturbance()
    {
        VillaLampState? bestLit = null;
        double bestD = double.MaxValue;
        foreach (var l in Lamps)
        {
            if (!l.Lit) continue;
            double d = Dist(GhostX, GhostY, l.X, l.Y);
            if (d < bestD) { bestD = d; bestLit = l; }
        }
        if (bestLit != null)
        {
            bestLit.Lit = false;
            EmitSoundCue(VillaSignKind.LampBlowout, bestLit.X, bestLit.Y);
            EmitAudioEvent(EventLampBlowout, bestLit.X, bestLit.Y, 0);
        }
        else
        {
            var door = Doors.OrderBy(d => Dist(GhostX, GhostY, d.X, d.Y + 1.5)).First();
            door.SlamTimer = 1.0;
            DoorSlamCount++;
            EmitSoundCue(VillaSignKind.DoorSlam, door.X, door.Y + 1.5);
            EmitAudioEvent(EventDoorSlam, door.X, door.Y + 1.5, 0);
        }
    }

    private void EmitAudioEvent(int bit, double x, double y, int layer = 0, int aux = 0)
    {
        EventMask |= bit;
        TickAudioEvents.Add(new VillaAudioEvent(bit, x, y, layer, aux));
    }

    /// <summary>
    /// True if a sound source is on another floor, in another layer (back room), or behind a closed door.
    /// Another floor and a closed door both return true so they sound identically muffled (~900 Hz low-pass).
    /// </summary>
    public bool IsMuffledBetween(int listenerLayer, double lx, double ly, int srcLayer, double sx, double sy)
    {
        if (listenerLayer != srcLayer) return true;
        if (Math.Abs(sy - ly) >= 3.5) return true;
        if (listenerLayer == 0)
        {
            double lo = Math.Min(lx, sx), hi = Math.Max(lx, sx);
            foreach (var d in Doors)
            {
                if (d.IsOpen) continue;
                if (Math.Abs(d.Y - ly) < 2.2 && d.X > lo && d.X < hi) return true;
            }
        }
        return false;
    }

    /// <summary>Builds a read-only frame snapshot for VillaSoundEngine (never mutates gameplay or leaks to visuals).</summary>
    public VillaSoundFrameState BuildSoundFrameState()
    {
        var effP1 = GetEffectiveMainPos(Player1);
        int roomIdx = Math.Clamp((int)(effP1.X / Room.RoomWidth), 0, Room.RoomCount - 1);
        double p1StairDir = Player1.OnStairId >= 0 ? Math.Sign(Player1.Y - PrevP1Y) : 0.0;
        double p2StairDir = Player2.OnStairId >= 0 ? Math.Sign(Player2.Y - PrevP2Y) : 0.0;
        bool p1Moving = Math.Abs(Player1.X - PrevP1X) > 0.015 || Math.Abs(Player1.Y - PrevP1Y) > 0.015;
        bool p2Moving = Math.Abs(Player2.X - PrevP2X) > 0.015 || Math.Abs(Player2.Y - PrevP2Y) > 0.015;
        double trapX = SettingTrapSpotId >= 0 ? Spots[SettingTrapSpotId].X : Player1.X;
        double trapY = SettingTrapSpotId >= 0 ? Spots[SettingTrapSpotId].Y : Player1.Y;

        return new VillaSoundFrameState(
            Time: Time,
            Dt: Settings.FixedDt,
            ListenerLayer: Player1.Layer,
            ListenerX: effP1.X,
            ListenerY: effP1.Y,
            ListenerRoomIndex: roomIdx,
            ListenerMoving: p1Moving,
            ListenerOnStair: Player1.OnStairId >= 0,
            ListenerStairDir: p1StairDir,
            ListenerGrounded: Player1.Grounded,
            PartnerLayer: Player2.Layer,
            PartnerX: Player2.X,
            PartnerY: Player2.Y,
            PartnerMoving: p2Moving,
            PartnerOnStair: Player2.OnStairId >= 0,
            PartnerStairDir: p2StairDir,
            PartnerGrounded: Player2.Grounded,
            Player2Active: Player2Active,
            InstrumentHeld: Player1.InstrumentHeld,
            ThermometerStep: ThermometerStep,
            EarReady: EarReady,
            IsSettingTrap: SettingTrapSpotId >= 0,
            TrapSetProgress: SettingTrapSpotId >= 0 ? Math.Clamp(SettingTrapTimer / Math.Max(0.1, Settings.TrapSetSec), 0.0, 1.0) : 0.0,
            SettingTrapX: trapX,
            SettingTrapY: trapY,
            GhostPhase: GhostPhase,
            GhostIsMovingCalm: GhostIsMovingCalm,
            GhostX: GhostX,
            GhostY: GhostY,
            TugLungeDir: TugLungeDir,
            IsMuffledFn: IsMuffledBetween,
            TickEvents: TickAudioEvents);
    }

    private void EmitSoundCue(VillaSignKind kind, double wx, double wy)
    {
        var eff = GetEffectiveMainPos(Player1);
        double pan = Math.Clamp((wx - eff.X) / 28.0, -1.0, 1.0);
        double d = Dist(eff.X, eff.Y + 0.9, wx, wy);
        double loud = Math.Clamp(1.0 - d / 70.0, 0.14, 1.0);
        int roomIdx = Math.Clamp((int)(wx / Room.RoomWidth), 0, Room.RoomCount - 1);
        LastSound = new VillaSoundCue(kind, pan, loud, Time, roomIdx);
        RecordSign();
    }

    private void RecordSign()
    {
        double gap = Time - LastSignTime;
        if (gap > MaxSignGapSec) MaxSignGapSec = gap;
        LastSignTime = Time;
    }

    private void UpdateInstruments()
    {
        var eff1 = GetEffectiveMainPos(Player1);
        double dx = GhostX - eff1.X;
        double dy = (GhostY - (eff1.Y + 0.9)) * Settings.ThermoFloorPenalty;
        double effDist = Math.Sqrt(dx * dx + dy * dy);
        ThermometerStep = effDist <= Settings.ThermoStep3MaxDist ? 3
                        : effDist <= Settings.ThermoStep2MaxDist ? 2
                        : effDist <= Settings.ThermoStep1MaxDist ? 1
                        : 0;

        if (!EarReady) { EarReading = EarDirection.None; return; }
        var eff2 = GetEffectiveMainPos(Player2);
        double edx = GhostX - eff2.X;
        double edy = GhostY - (eff2.Y + 0.9);
        if (Math.Sqrt(edx * edx + edy * edy) <= 4.5) { EarReading = EarDirection.Here; return; }
        int sx = Math.Abs(edx) > 4.2 ? Math.Sign(edx) : 0;
        int sy = Math.Abs(edy) > 2.6 ? Math.Sign(edy) : 0;
        EarReading = (sx, sy) switch
        {
            (0, > 0) => EarDirection.Up, (0, < 0) => EarDirection.Down,
            (> 0, 0) => EarDirection.Right, (< 0, 0) => EarDirection.Left,
            (> 0, > 0) => EarDirection.UpRight, (< 0, > 0) => EarDirection.UpLeft,
            (> 0, < 0) => EarDirection.DownRight, (< 0, < 0) => EarDirection.DownLeft,
            _ => EarDirection.Here
        };
    }

    public bool IsChildInLitLamp(VillaV2ChildState c)
    {
        if (c.Layer != 0)
        {
            int idx = Array.FindIndex(Room.BackRooms, b => b.Id == c.Layer);
            return idx >= 0 && BackRoomLampLit[idx];
        }
        foreach (var l in Lamps)
        {
            if (!l.Lit) continue;
            if (Math.Abs(c.Y - (l.Floor == 0 ? 0.0 : Room.UpperFloorY)) < 2.2 && Math.Abs(c.X - l.X) <= Settings.LampSafeRadius)
                return true;
        }
        return false;
    }

    public bool IsPointLitByAnyLight(double px, double py)
    {
        foreach (var l in Lamps)
            if (l.Lit && Dist(px, py, l.X, l.Y) <= Settings.LampSafeRadius + 1.2) return true;
        if (Player1.Layer != 0) return false;
        if (Dist(px, py, Player1.X, Player1.Y + 0.9) <= (Player1.BeamHeld ? Settings.BeamFocusAuraRadius + 1.2 : Settings.WideGlowRadius))
            return true;
        return IsPointInNarrowBeam(px, py, 0.5);
    }

    public bool IsPointInNarrowBeam(double px, double py, double padRadius)
    {
        if (!Player1.BeamHeld || Player1.Layer != 0) return false;
        double ox = Player1.X, oy = Player1.Y + Settings.PlayerHeight * 0.65;
        double dx = px - ox, dy = py - oy;
        double d = Math.Sqrt(dx * dx + dy * dy);
        if (d > Settings.BeamRange + padRadius) return false;
        if (d > Settings.BeamFocusAuraRadius + padRadius)
        {
            double diff = Math.Abs(WrapAngle(Math.Atan2(dy, dx) - Player1.AimAngleRad));
            if (diff > Settings.BeamHalfAngleRad + Math.Atan2(padRadius, Math.Max(0.5, d))) return false;
        }

        var seg = new Segment2d(new Vector2d(ox, oy), new Vector2d(px, py));
        foreach (var occ in staticMainOccluders)
        {
            for (int i = 0; i < occ.VertexCount; i++)
            {
                var intr = new IntrSegment2Segment2(seg, new Segment2d(occ[i], occ[(i + 1) % occ.VertexCount]));
                intr.Find();
                if (intr.Quantity > 0) return false;
            }
        }
        // Closed room doors BLOCK light!
        foreach (var door in Doors)
        {
            if (door.IsOpen) continue;
            var intr = new IntrSegment2Segment2(seg, new Segment2d(new Vector2d(door.X, door.Y), new Vector2d(door.X, door.Y + door.H)));
            intr.Find();
            if (intr.Quantity > 0) return false;
        }
        return true;
    }

    public void RecomputeVisibility()
    {
        double ox = Player1.X;
        double oy = Player1.Y + Settings.PlayerHeight * 0.65;
        double range = Player1.BeamHeld ? Settings.BeamRange : Settings.WideGlowRadius;
        double half = Player1.BeamHeld ? Settings.BeamHalfAngleRad : Math.PI;
        double aura = Player1.BeamHeld ? Settings.BeamFocusAuraRadius : Settings.WideGlowRadius;
        var fwd = new Vector2d(Math.Cos(Player1.AimAngleRad), Math.Sin(Player1.AimAngleRad));

        var nearby = new List<Polygon2d>();
        if (Player1.Layer == 0)
        {
            double minX = Math.Max(0.0, ox - range);
            double maxX = Math.Min(Room.TotalWidth, ox + range);
            foreach (var occ in staticMainOccluders)
            {
                var b = occ.Bounds;
                if (b.Max.x <= minX || b.Min.x >= maxX) continue;
                double cx0 = Math.Max(b.Min.x, minX), cx1 = Math.Min(b.Max.x, maxX);
                if (cx1 - cx0 > 0.05) nearby.Add(MakeRect(cx0, b.Min.y, cx1, b.Max.y));
            }
            // Closed doors block light visibly!
            foreach (var d in Doors)
            {
                if (d.IsOpen || d.X < minX || d.X > maxX) continue;
                nearby.Add(MakeRect(d.X - d.W * 0.5, d.Y, d.X + d.W * 0.5, d.Y + d.H));
            }
            if (!GateOpen && Room.Chamber.GateX >= minX && Room.Chamber.GateX <= maxX)
                nearby.Add(MakeRect(Room.Chamber.GateX, Room.Chamber.GateY, Room.Chamber.GateX + Room.Chamber.GateW, Room.Chamber.GateY + Room.Chamber.GateH));
            nearby.Add(MakeRect(minX, -0.6, maxX, 0.0));
            nearby.Add(MakeRect(minX, Room.Height - Room.WallThickness, maxX, Room.Height));
        }
        else
        {
            var br = GetBackRoom(Player1.Layer);
            nearby.Add(MakeRect(0, -0.5, br.Width, 0.0));
            nearby.Add(MakeRect(0, br.Height - 0.4, br.Width, br.Height));
            nearby.Add(MakeRect(0, 0, 0.4, br.Height));
            nearby.Add(MakeRect(br.Width - 0.4, 0, br.Width, br.Height));
        }

        var polys = VisibilityPolygon2d.ComputeDirectionalWithHidingCutouts(
            new Vector2d(ox, oy), fwd, nearby, emptyHidingSpots, range, half, aura);

        if (polys.Count > 0 && polys[0].Outer.VertexCount >= 3)
        {
            var best = polys[0].Outer;
            double bestA = Math.Abs(best.SignedArea);
            for (int i = 1; i < polys.Count; i++)
            {
                double a = Math.Abs(polys[i].Outer.SignedArea);
                if (a > bestA) { bestA = a; best = polys[i].Outer; }
            }
            CurrentVisibility = best;
        }
        else CurrentVisibility = new Polygon2d();
    }

    public VillaV2SensorView GetSensorView()
    {
        bool ghostVisible = Player1.Layer == 0 && (GhostPhase is VillaGhostPhase.Fleeing or VillaGhostPhase.Hunting or VillaGhostPhase.TrappedTugOfWar or VillaGhostPhase.Caught || GhostRevealFlashTimer > 0);
        return new VillaV2SensorView(
            Time: Time,
            Outcome: Outcome,
            Flames: Flames,
            TrapsCarried: TrapsCarried,
            PlayerLayer: Player1.Layer,
            PlayerX: Player1.X,
            PlayerY: Player1.Y,
            PlayerOnStairId: Player1.OnStairId,
            PartnerLayer: Player2.Layer,
            PartnerX: Player2.X,
            PartnerY: Player2.Y,
            PartnerWaiting: PartnerWaiting,
            IsSettingTrap: SettingTrapSpotId >= 0,
            TrapSetProgress: SettingTrapSpotId >= 0 ? Math.Clamp(SettingTrapTimer / Settings.TrapSetSec, 0.0, 1.0) : 0.0,
            IsSlidingSecret: SlidingSecretId >= 0,
            SecretSlideProgress: SlidingSecretId >= 0 ? Math.Clamp(SlidingSecretTimer / Settings.SecretSlideSec, 0.0, 1.0) : 0.0,
            ThermometerStep: Player1.InstrumentHeld ? ThermometerStep : -1,
            EarReading: EarReading,
            EarReady: EarReady,
            LastSound: LastSound,
            GhostVisibleNow: ghostVisible,
            VisibleGhostX: ghostVisible ? GhostX : double.NaN,
            VisibleGhostY: ghostVisible ? GhostY : double.NaN,
            GhostInTugOfWar: GhostPhase == VillaGhostPhase.TrappedTugOfWar,
            TugLungeState: TugLungeState,
            TugLungeDir: TugLungeDir,
            GhostHuntingNow: GhostPhase == VillaGhostPhase.Hunting,
            PlayerInLitLamp: IsChildInLitLamp(Player1),
            TrappedSpotIds: Spots.Where(s => s.HasTrap).Select(s => s.Id).ToArray(),
            LitLampIds: Lamps.Where(l => l.Lit).Select(l => l.Id).ToArray(),
            DoorOpenStates: Doors.Select(d => d.IsOpen).ToArray(),
            TrapdoorOpen: TrapdoorOpen,
            SecretPassageOpened: SecretPassages.Select(p => p.Opened).ToArray(),
            LitFootprints: Player1.Layer == 0 ? Footprints.Where(fp => IsPointLitByAnyLight(fp.X, fp.Y)).ToArray() : Array.Empty<VillaFootprint>());
    }

    public string GetGoalLine()
    {
        if (Outcome == VillaRoundOutcome.Won) return "Ghost caught! Press R for a new round.";
        if (Outcome == VillaRoundOutcome.Lost) return "No lantern flames left. Press R to try again.";
        if (GhostPhase == VillaGhostPhase.TrappedTugOfWar)
            return TugEngaged
                ? "CATCH (12 s)! Hold LMB on the ghost & walk AGAINST its lunge (A/D)!"
                : "TRAP SNAPPED! Run to the trapped ghost and hold LMB on it!";
        if (GhostPhase == VillaGhostPhase.Hunting)
            return "Ghost escaped & is hunting! Reach a lit lamp (E) or slip into a back room (W)!";
        if (SlidingSecretId >= 0) return "Sliding furniture aside... (1.5 s)";
        if (SettingTrapSpotId >= 0) return "Setting trap (2 s)... catches a ghost fleeing here from next spots.";
        if (Player1.Layer != 0)
            return $"Back Room {GetBackRoom(Player1.Layer).Name}: cross & press W at a door to flank the ghost.";
        if (Spots.Any(s => s.HasTrap))
            return "3/3 Drive: Go to the OTHER side of the ghost & hold LMB to chase it into your trap!";
        if (Player1.InstrumentHeld && ThermometerStep >= 3)
            return "2/3 Trap: Ghost is right here! Go to a NEXT furniture spot & press E to trap its escape.";
        if (Player1.InstrumentHeld && ThermometerStep == 2)
            return "1/3 Locate: Getting cold! Follow the Ear Trumpet until the Thermometer ticks fastest.";
        return "1/3 Locate: Hold RMB (Thermometer + Ear) to find the ghost — calm ghosts avoid traps.";
    }

    public ulong ComputeDeterminismHash()
    {
        ulong h = 14695981039346656037UL;
        void Mix(long v) { h ^= (ulong)v; h *= 1099511628211UL; }
        void MixD(double d) => Mix(BitConverter.DoubleToInt64Bits(Math.Round(d, 5)));

        Mix(Tick);
        Mix(Flames);
        Mix(TrapsCarried);
        Mix((long)GhostPhase);
        Mix((long)Outcome);
        Mix(CurrentSpotId);
        Mix(Player1.Layer); MixD(Player1.X); MixD(Player1.Y); Mix(Player1.OnStairId);
        Mix(Player2.Layer); MixD(Player2.X); MixD(Player2.Y); Mix(Player2.OnStairId);
        MixD(GhostX); MixD(GhostY);
        Mix(TrapdoorOpen ? 1 : 0);
        Mix(GateBoltedOpen ? 1 : 0);
        Mix(ChamberTrapTaken ? 1 : 0);
        foreach (var d in Doors) Mix(d.IsOpen ? 1 : 0);
        foreach (var sp in SecretPassages) Mix(sp.Opened ? 1 : 0);
        foreach (var s in Spots) Mix(s.HasTrap ? 1 : 0);
        foreach (var l in Lamps) Mix(l.Lit ? 1 : 0);
        return h;
    }

    private VillaSpotState? FindNearestSpot(double x, double y, double maxRange)
    {
        VillaSpotState? best = null;
        double bestD = maxRange;
        foreach (var s in Spots)
        {
            if (Math.Abs(s.Y - y) > 1.8) continue;
            double d = Math.Abs(s.X - x);
            if (d <= bestD) { bestD = d; best = s; }
        }
        return best;
    }

    private int FindNearestSpotId(double x, double y)
    {
        int best = 0;
        double bestD = double.MaxValue;
        for (int i = 0; i < Spots.Length; i++)
        {
            double d = Dist(x, y, Spots[i].X, Spots[i].Y + 1.0);
            if (d < bestD) { bestD = d; best = i; }
        }
        return best;
    }

    private static double MoveToward(double cur, double target, double maxDelta) =>
        Math.Abs(target - cur) <= maxDelta ? target : cur + Math.Sign(target - cur) * maxDelta;

    private static double Dist(double ax, double ay, double bx, double by)
    {
        double dx = ax - bx, dy = ay - by;
        return Math.Sqrt(dx * dx + dy * dy);
    }

    private static double WrapAngle(double a)
    {
        while (a > Math.PI) a -= Math.PI * 2.0;
        while (a < -Math.PI) a += Math.PI * 2.0;
        return a;
    }
}
