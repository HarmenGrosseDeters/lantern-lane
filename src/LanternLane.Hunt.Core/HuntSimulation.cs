using System.Diagnostics;
using g3;
using LanternLane.Core.Geometry;

namespace LanternLane.Hunt.Core;

public sealed class SheetState
{
    public int Id { get; init; }
    public double X { get; init; }
    public double Y { get; init; }
    public double W { get; init; }
    public double H { get; init; }
    public string Zone { get; init; } = "main";
    public double PulledTimer { get; set; }
    public double PulledFraction { get; set; } // 0 = draped, 1 = fully pulled aside
    public double BreathOffset { get; set; }
    public double CenterX => X + W * 0.5;
    public double CenterY => Y + H * 0.5;
}

public sealed class LampState
{
    public int Id { get; init; }
    public double X { get; init; }
    public double Y { get; init; }
    public int SheetId { get; init; }
    public bool Lit { get; set; }
}

public sealed class ChildState
{
    public double X { get; set; }
    public double Y { get; set; } // feet position (Y-up)
    public double Vx { get; set; }
    public double Vy { get; set; }
    public int Facing { get; set; } = 1;
    public double AimAngleRad { get; set; }
    public bool Grounded { get; set; }
    public bool FocusHeld { get; set; }
    public bool HoldingLock { get; set; } // True when swapped away while holding focus or hook line
    public double CoyoteTimer { get; set; }
    public double JumpBufferTimer { get; set; }
}

/// <summary>
/// Step 1 headless, fixed-timestep (1/60 s) deterministic ghost hunt simulation.
/// All tuning numbers come from Data/settings.json and room geometry from Data/room1.json.
/// </summary>
public sealed class HuntSimulation
{
    public const float BinaryMagic = 2.0f;
    public const int HeaderFloatCount = 24;

    public HuntSettings Settings { get; }
    public RoomData Room { get; }

    public ChildState Lighter { get; } = new();
    public ChildState Tinkerer { get; } = new();
    public int ActiveChild { get; private set; } // 0 = Lighter, 1 = Tinkerer
    public bool Player2Active { get; private set; }

    public SheetState[] Sheets { get; private set; } = Array.Empty<SheetState>();
    public LampState[] Lamps { get; private set; } = Array.Empty<LampState>();
    public bool DoorClosed { get; private set; }

    // Ghost state
    public GhostPhase GhostPhase { get; private set; } = GhostPhase.Hidden;
    public int HiddenSheetId { get; private set; }
    public int TargetSheetId { get; private set; } = -1;
    public double GhostX { get; private set; }
    public double GhostY { get; private set; }
    public double StruggleTotalSec { get; private set; }
    public double StruggleProgressSec { get; private set; }
    public double BeamLostTimer { get; private set; }
    public bool GhostInBeam { get; private set; }
    public bool BeamAssistLocked { get; private set; }
    public int BurstState { get; private set; } // 0=calm, 1=warning (0.4s), 2=bursting (1-2s)
    public double QuietTimer { get; private set; }

    // Hook state (Tinkerer)
    public HookState HookState { get; private set; } = HookState.Idle;
    public double HookTipX { get; private set; }
    public double HookTipY { get; private set; }
    public double HookDirX { get; private set; } = 1.0;
    public double HookDirY { get; private set; }
    public int HookTargetId { get; private set; } = -1;
    private double hookCooldownTimer;
    private double hookHoldTimer;
    private bool prevTinkererAction;
    private bool prevLighterAction;
    private bool prevLighterUse;
    private bool prevTinkererUse;
    private bool prevSwap;

    // Previous-tick snapshots for smooth 120 / 144 Hz rendering interpolation
    public double PrevLighterX { get; private set; }
    public double PrevLighterY { get; private set; }
    public double PrevLighterAim { get; private set; }
    public double PrevTinkererX { get; private set; }
    public double PrevTinkererY { get; private set; }
    public double PrevTinkererAim { get; private set; }
    public double PrevGhostX { get; private set; }
    public double PrevGhostY { get; private set; }
    public double PrevHookTipX { get; private set; }
    public double PrevHookTipY { get; private set; }
    public double[] PrevSheetPulled { get; private set; } = Array.Empty<double>();
    public double[] PrevSheetBreath { get; private set; } = Array.Empty<double>();

    // Timers / determinism
    public int Seed { get; private set; }
    public int Tick { get; private set; }
    public double Time { get; private set; }
    public double LastStepMs { get; private set; }
    public int CatchCount { get; private set; }
    public Polygon2d CurrentVisibility { get; private set; } = new();

    private double revealTimer;
    private double nextBurstTimer;
    private double burstWarnTimer;
    private double burstActiveTimer;
    private double victoryLampTimer;
    private int victoryLampIndex;
    private double ghostOriginX, ghostOriginY;
    private ulong rngState;

    private readonly List<Polygon2d> lightOccluders = new();
    private readonly Polygon2d[] emptyHidingSpots = Array.Empty<Polygon2d>();
    private float[] scratchFloats = new float[2048];
    private byte[] scratchBytes = new byte[2048 * 4];

    // Simple event flags cleared each step (for optional minimal placeholder audio in Web)
    public int EventMask { get; private set; } // bit0=sheet, bit1=door, bit2=lamp, bit3=reveal, bit4=catch, bit5=burstWarn, bit6=tired

    public HuntSimulation(int seed = 1, HuntSettings? settings = null, RoomData? room = null)
    {
        Settings = settings ?? HuntDataLoader.LoadSettings();
        Room = room ?? HuntDataLoader.LoadRoom1();
        BuildLightOccluders();
        Reset(seed);
    }

    private void BuildLightOccluders()
    {
        lightOccluders.Clear();
        // Upper floor divider slabs block the warm lantern beam realistically; the barred door lets light & hook pass!
        foreach (var p in Room.Platforms)
        {
            if (p.Y <= 0.1) continue; // ground floor below feet doesn't need ray segment occlusion
            if (p.W < 4.0) continue;  // thin step ledges stay visually airy
            lightOccluders.Add(MakeRect(p.X, p.Y, p.X + p.W, p.Y + p.H));
        }
    }

    private static Polygon2d MakeRect(double minX, double minY, double maxX, double maxY) =>
        new(
        [
            new Vector2d(minX, minY),
            new Vector2d(maxX, minY),
            new Vector2d(maxX, maxY),
            new Vector2d(minX, maxY)
        ]);

    private ulong NextRng()
    {
        ulong x = rngState;
        if (x == 0) x = 0x9E3779B97F4A7C15UL;
        x ^= x << 13;
        x ^= x >> 7;
        x ^= x << 17;
        rngState = x;
        return x;
    }

    private double NextDouble(double min, double max) =>
        min + (NextRng() / (double)ulong.MaxValue) * (max - min);

    public void Reset(int seed)
    {
        Seed = seed;
        rngState = (ulong)(uint)(seed * 747796405 + 2891336453) ^ 0xA5A5A5A55A5A5A5AUL;
        if (rngState == 0) rngState = 1;

        Tick = 0;
        Time = 0.0;
        ActiveChild = 0;
        Player2Active = false;
        DoorClosed = false;
        CatchCount = 0;
        EventMask = 0;

        Sheets = Room.Sheets.Select(s => new SheetState
        {
            Id = s.Id, X = s.X, Y = s.Y, W = s.W, H = s.H, Zone = s.Zone
        }).ToArray();

        Lamps = Room.Lamps.Select(l => new LampState
        {
            Id = l.Id, X = l.X, Y = l.Y, SheetId = l.SheetId, Lit = false
        }).ToArray();

        var s0 = Room.PlayerSpawns.Length > 0 ? Room.PlayerSpawns[0] : new SpawnPoint { X = 2.4, Y = 0.0 };
        var s1 = Room.PlayerSpawns.Length > 1 ? Room.PlayerSpawns[1] : new SpawnPoint { X = 4.2, Y = 0.0 };
        ResetChild(Lighter, s0.X, s0.Y, 1, 0.0);
        ResetChild(Tinkerer, s1.X, s1.Y, 1, 0.0);

        HookState = HookState.Idle;
        HookTipX = Tinkerer.X;
        HookTipY = Tinkerer.Y + Settings.PlayerHeight * 0.6;
        HookTargetId = -1;
        hookCooldownTimer = 0;
        hookHoldTimer = 0;
        prevTinkererAction = false;
        prevLighterAction = false;
        prevSwap = false;

        HiddenSheetId = (int)(NextRng() % (ulong)Sheets.Length);
        TargetSheetId = -1;
        var hs = Sheets[HiddenSheetId];
        GhostX = hs.CenterX;
        GhostY = hs.Y + Settings.GhostRadius + 0.35;
        ghostOriginX = GhostX;
        ghostOriginY = GhostY;
        GhostPhase = GhostPhase.Hidden;
        StruggleTotalSec = 0;
        StruggleProgressSec = 0;
        BeamLostTimer = 0;
        GhostInBeam = false;
        BeamAssistLocked = false;
        BurstState = 0;
        revealTimer = 0;
        nextBurstTimer = 0;
        burstWarnTimer = 0;
        burstActiveTimer = 0;
        QuietTimer = 0;
        victoryLampTimer = 0;
        victoryLampIndex = 0;

        prevLighterUse = false;
        prevTinkererUse = false;
        PrevSheetPulled = new double[Sheets.Length];
        PrevSheetBreath = new double[Sheets.Length];
        CapturePrevState();
        RecomputeVisibility();
    }

    private void CapturePrevState()
    {
        PrevLighterX = Lighter.X; PrevLighterY = Lighter.Y; PrevLighterAim = Lighter.AimAngleRad;
        PrevTinkererX = Tinkerer.X; PrevTinkererY = Tinkerer.Y; PrevTinkererAim = Tinkerer.AimAngleRad;
        PrevGhostX = GhostX; PrevGhostY = GhostY;
        PrevHookTipX = HookTipX; PrevHookTipY = HookTipY;
        if (PrevSheetPulled.Length != Sheets.Length)
        {
            PrevSheetPulled = new double[Sheets.Length];
            PrevSheetBreath = new double[Sheets.Length];
        }
        for (int i = 0; i < Sheets.Length; i++)
        {
            PrevSheetPulled[i] = Sheets[i].PulledFraction;
            PrevSheetBreath[i] = Sheets[i].BreathOffset;
        }
    }

    private static void ResetChild(ChildState c, double x, double y, int facing, double aim)
    {
        c.X = x; c.Y = y; c.Vx = 0; c.Vy = 0;
        c.Facing = facing; c.AimAngleRad = aim;
        c.Grounded = true; c.FocusHeld = false; c.HoldingLock = false;
        c.CoyoteTimer = 0; c.JumpBufferTimer = 0;
    }

    /// <summary>Advances the simulation by exactly one fixed 1/60 s step.</summary>
    public void StepFixed(HuntFrameInput input)
    {
        long t0 = Stopwatch.GetTimestamp();
        CapturePrevState();
        double dt = Settings.FixedDt;
        Tick++;
        Time += dt;
        EventMask = 0;

        if (input.Player2Active) Player2Active = true;

        bool swapEdge = input.SwapPressed && !prevSwap;
        prevSwap = input.SwapPressed;

        if (!Player2Active && swapEdge)
        {
            var leaving = ActiveChild == 0 ? Lighter : Tinkerer;
            // Leaving a child holding focus or an active hook line locks it in place with its aim/line kept!
            leaving.HoldingLock = leaving.FocusHeld || (ActiveChild == 1 && HookState != HookState.Idle);
            ActiveChild = 1 - ActiveChild;
            var entering = ActiveChild == 0 ? Lighter : Tinkerer;
            entering.HoldingLock = false;
        }

        // Resolve per-child input (solo vs 2-player).
        PlayerInput lIn, tIn;
        if (Player2Active)
        {
            lIn = input.Lighter;
            tIn = input.Tinkerer;
            Lighter.HoldingLock = false;
            Tinkerer.HoldingLock = false;
        }
        else if (ActiveChild == 0)
        {
            lIn = input.Lighter;
            tIn = Tinkerer.HoldingLock
                ? new PlayerInput(AimX: Tinkerer.X + Math.Cos(Tinkerer.AimAngleRad) * 2.0,
                                  AimY: Tinkerer.Y + Settings.PlayerHeight * 0.6 + Math.Sin(Tinkerer.AimAngleRad) * 2.0,
                                  HasAim: false, FocusHeld: Tinkerer.FocusHeld)
                : BuildFollowInput(Tinkerer, Lighter);
        }
        else
        {
            tIn = input.Tinkerer;
            lIn = Lighter.HoldingLock
                ? new PlayerInput(FocusHeld: Lighter.FocusHeld)
                : BuildFollowInput(Lighter, Tinkerer);
        }

        bool lighterActEdge = lIn.ActionPressed && !prevLighterAction;
        prevLighterAction = lIn.ActionPressed;
        bool tinkererActEdge = tIn.ActionPressed && !prevTinkererAction;
        prevTinkererAction = tIn.ActionPressed;
        bool lighterUseEdge = lIn.UsePressed && !prevLighterUse;
        prevLighterUse = lIn.UsePressed;
        bool tinkererUseEdge = tIn.UsePressed && !prevTinkererUse;
        prevTinkererUse = tIn.UsePressed;

        StepChildPhysics(Lighter, lIn, isLighter: true, dt);
        StepChildPhysics(Tinkerer, tIn, isLighter: false, dt);

        // Lighter aim assist bends beam softly toward visible ghost near its edge & holds it.
        if (Lighter.FocusHeld || lIn.HasAim)
            ApplyBeamAimAssist();

        if (GhostPhase is not (GhostPhase.Caught or GhostPhase.Complete))
        {
            // Keep ActionPressed lighting lamps for Step 1 Web/tests; E (UsePressed) uses nearby lamps AND door!
            if (lighterActEdge) TryLightNearestLamp();
            if (lighterUseEdge) TryUseNearby(Lighter, canLightLamp: true);
            if (tinkererUseEdge) TryUseNearby(Tinkerer, canLightLamp: false);
        }

        // Tinkerer casts/retracts hook on a line (SmartHook aims at nearest reachable target in facing direction for 2P).
        StepHook(tinkererActEdge, tIn.SmartHook, dt);

        // Sheets animate open/closed & only the ghost's sheet breathes.
        StepSheets(dt);

        // Ghost state machine.
        StepGhost(dt);

        // Ray-clipped warm lantern visibility cone from LanternLane.Core.
        RecomputeVisibility();

        LastStepMs = (Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency;
    }

    private PlayerInput BuildFollowInput(ChildState follower, ChildState leader)
    {
        double dx = leader.X - follower.X;
        double dy = leader.Y - follower.Y;
        double absX = Math.Abs(dx);
        double mv = 0.0;
        if (absX > Settings.FollowDistance)
            mv = Math.Clamp(Math.Sign(dx) * (Settings.FollowMaxSpeed / Settings.MoveSpeed), -1.0, 1.0);
        bool jump = follower.Grounded && dy > Settings.FollowJumpHeight && absX < 6.5;
        return new PlayerInput(MoveX: mv, JumpPressed: jump, JumpHeld: jump);
    }

    private void StepChildPhysics(ChildState c, PlayerInput inp, bool isLighter, double dt)
    {
        if (c.CoyoteTimer > 0) c.CoyoteTimer = Math.Max(0.0, c.CoyoteTimer - dt);
        if (c.JumpBufferTimer > 0) c.JumpBufferTimer = Math.Max(0.0, c.JumpBufferTimer - dt);

        if (inp.JumpPressed) c.JumpBufferTimer = Settings.JumpBufferSec;

        bool focus = isLighter ? (c.HoldingLock ? c.FocusHeld : inp.FocusHeld) : false;
        c.FocusHeld = focus;

        double maxSpd = focus ? Settings.FocusMoveSpeed : Settings.MoveSpeed;
        double mv = double.IsFinite(inp.MoveX) ? Math.Clamp(inp.MoveX, -1.0, 1.0) : 0.0;
        double accel = c.Grounded ? Settings.GroundAccel : Settings.AirAccel;
        double targetVx = mv * maxSpd;
        c.Vx = MoveToward(c.Vx, targetVx, accel * dt);

        if (Math.Abs(mv) > 0.08) c.Facing = mv > 0 ? 1 : -1;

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
        else if (!c.HoldingLock && Math.Abs(mv) > 0.15)
        {
            c.AimAngleRad = mv > 0 ? 0.0 : Math.PI;
        }

        // Jump with 100 ms early (buffer) and 100 ms late (coyote) tolerance.
        if (c.JumpBufferTimer > 0 && (c.Grounded || c.CoyoteTimer > 0))
        {
            c.Vy = Settings.JumpSpeed;
            c.Grounded = false;
            c.CoyoteTimer = 0;
            c.JumpBufferTimer = 0;
        }

        if (!inp.JumpHeld && c.Vy > Settings.JumpSpeed * 0.45)
            c.Vy *= 0.86;

        c.Vy = Math.Max(-Settings.MaxFallSpeed, c.Vy - Settings.Gravity * dt);

        double prevY = c.Y;
        double minX = Room.WallThickness + Settings.PlayerHalfWidth;
        double maxX = Room.Width - Room.WallThickness - Settings.PlayerHalfWidth;
        c.X = Math.Clamp(c.X + c.Vx * dt, minX, maxX);
        c.Y += c.Vy * dt;

        // Platform landing (ground solid + one-way upper floor & steps).
        bool wasGrounded = c.Grounded;
        c.Grounded = false;
        double hw = Settings.PlayerHalfWidth;
        foreach (var p in Room.Platforms)
        {
            double top = p.Y + p.H;
            if (c.X + hw <= p.X || c.X - hw >= p.X + p.W) continue;
            if (!p.OneWay)
            {
                if (c.Y <= top) { c.Y = top; c.Vy = 0; c.Grounded = true; }
            }
            else if (c.Vy <= 0 && prevY >= top - 0.25 && c.Y <= top)
            {
                c.Y = top; c.Vy = 0; c.Grounded = true;
            }
        }

        if (c.Y > Room.Height - Settings.PlayerHeight)
        {
            c.Y = Room.Height - Settings.PlayerHeight;
            if (c.Vy > 0) c.Vy = 0;
        }

        if (c.Grounded) c.CoyoteTimer = Settings.CoyoteSec;
        else if (wasGrounded) c.CoyoteTimer = Settings.CoyoteSec;
    }

    private void ApplyBeamAimAssist()
    {
        if (GhostPhase is not (GhostPhase.Revealed or GhostPhase.Fleeing or GhostPhase.Cornered or GhostPhase.Tired))
        {
            BeamAssistLocked = false;
            return;
        }

        double eyeX = Lighter.X;
        double eyeY = Lighter.Y + Settings.PlayerHeight * 0.65;
        double dx = GhostX - eyeX;
        double dy = GhostY - eyeY;
        double dist = Math.Sqrt(dx * dx + dy * dy);
        if (dist < 0.2 || dist > Settings.BeamRange + Settings.GhostBeamHitRadius)
        {
            BeamAssistLocked = false;
            return;
        }

        double ghostAng = Math.Atan2(dy, dx);
        double diff = WrapAngle(ghostAng - Lighter.AimAngleRad);
        double thresh = BeamAssistLocked ? Settings.BeamAssistStayRad : Settings.BeamAssistEnterRad;
        if (Math.Abs(diff) <= thresh)
        {
            BeamAssistLocked = true;
            Lighter.AimAngleRad = WrapAngle(Lighter.AimAngleRad + diff * Settings.BeamAssistBlend);
        }
        else
        {
            BeamAssistLocked = false;
        }
    }

    private void TryLightNearestLamp()
    {
        double lx = Lighter.X;
        double ly = Lighter.Y + Settings.PlayerHeight * 0.65;
        LampState? best = null;
        double bestD2 = Settings.LampInteractRange * Settings.LampInteractRange;
        foreach (var lamp in Lamps)
        {
            if (lamp.Lit) continue;
            double dx = lamp.X - lx;
            double dy = lamp.Y - ly;
            // Allow lighting a lamp slightly overhead comfortably.
            double d2 = dx * dx + (dy * 0.65) * (dy * 0.65);
            if (d2 <= bestD2) { bestD2 = d2; best = lamp; }
        }
        if (best != null)
        {
            best.Lit = true;
            EventMask |= 1 << 2;
        }
    }

    private void TryUseNearby(ChildState c, bool canLightLamp)
    {
        double cx = c.X;
        double cy = c.Y + Settings.PlayerHeight * 0.65;
        if (canLightLamp)
        {
            LampState? bestLamp = null;
            double bestD2 = Settings.LampInteractRange * Settings.LampInteractRange;
            foreach (var lamp in Lamps)
            {
                if (lamp.Lit) continue;
                double dx = lamp.X - cx;
                double dy = lamp.Y - cy;
                double d2 = dx * dx + (dy * 0.65) * (dy * 0.65);
                if (d2 <= bestD2) { bestD2 = d2; bestLamp = lamp; }
            }
            if (bestLamp != null)
            {
                bestLamp.Lit = true;
                EventMask |= 1 << 2;
                return;
            }
        }

        double doorX = Room.Door.X + Room.Door.W * 0.5;
        double doorY = Math.Clamp(cy, Room.Door.Y, Room.Door.Y + Room.Door.H);
        if (Dist(cx, cy, doorX, doorY) <= Settings.DoorInteractRange)
        {
            DoorClosed = !DoorClosed;
            EventMask |= 1 << 1;
        }
    }

    /// <summary>Returns the nearest sensible reachable hook target in the direction Tinkerer faces (for 2P arrow-key play).</summary>
    public HuntTargetHint FindSmartHookTarget()
    {
        double hx = Tinkerer.X;
        double hy = Tinkerer.Y + Settings.PlayerHeight * 0.62;
        double maxR = Settings.HookRange;
        double fSign = Tinkerer.Facing >= 0 ? 1.0 : -1.0;

        bool InFront(double tx) => (tx - hx) * fSign >= -0.85;

        // 1. Tired ghost takes highest priority when in front and in hook range.
        if (GhostPhase == GhostPhase.Tired && InFront(GhostX) && Dist(hx, hy, GhostX, GhostY) <= maxR + Settings.HookHitRadius * 0.5)
            return new HuntTargetHint(HuntTargetKind.Ghost, 0, GhostX, GhostY);

        // 2. Otherwise pick nearest reachable dust sheet or door in the direction Tinkerer faces.
        HuntTargetHint best = new(HuntTargetKind.None, -1, hx + fSign * 2.0, hy);
        double bestDist = maxR + Settings.HookHitRadius * 0.5;

        double doorX = Room.Door.X + Room.Door.W * 0.5;
        double doorY = Math.Clamp(hy, Room.Door.Y + 0.8, Room.Door.Y + Room.Door.H - 0.8);
        if (InFront(doorX))
        {
            double dd = Dist(hx, hy, doorX, doorY);
            if (dd <= bestDist)
            {
                bestDist = dd;
                best = new HuntTargetHint(HuntTargetKind.Door, 0, doorX, doorY);
            }
        }

        foreach (var s in Sheets)
        {
            if (!InFront(s.CenterX)) continue;
            double sd = Dist(hx, hy, s.CenterX, s.CenterY);
            if (sd <= bestDist)
            {
                bestDist = sd;
                best = new HuntTargetHint(HuntTargetKind.Sheet, s.Id, s.CenterX, s.CenterY);
            }
        }
        return best;
    }

    /// <summary>Returns the reachable target under the pointer for subtle hover highlighting in Godot (zero rules in renderer).</summary>
    public HuntTargetHint GetReachableTarget(double worldX, double worldY)
    {
        var active = ActiveChild == 0 ? Lighter : Tinkerer;
        double ax = active.X;
        double ay = active.Y + Settings.PlayerHeight * 0.65;
        const double pickPad = 1.15;

        if (ActiveChild == 0 || Player2Active)
        {
            // Lighter can highlight reachable unlit lamps (E) and visible ghost (beam).
            foreach (var lamp in Lamps)
            {
                if (lamp.Lit) continue;
                double dx = lamp.X - ax, dy = lamp.Y - ay;
                bool inReach = dx * dx + (dy * 0.65) * (dy * 0.65) <= Settings.LampInteractRange * Settings.LampInteractRange;
                if (inReach && Dist(worldX, worldY, lamp.X, lamp.Y) <= pickPad)
                    return new HuntTargetHint(HuntTargetKind.Lamp, lamp.Id, lamp.X, lamp.Y);
            }
        }

        // Visible ghost under pointer when within beam/hook range.
        bool tinkererActive = ActiveChild == 1 && !Player2Active;
        bool ghostRelevant = tinkererActive
            ? GhostPhase == GhostPhase.Tired
            : GhostPhase is GhostPhase.Revealed or GhostPhase.Fleeing or GhostPhase.Cornered or GhostPhase.Tired;
        if (ghostRelevant)
        {
            double reach = tinkererActive ? Settings.HookRange + 0.5 : Settings.BeamRange;
            if (Dist(ax, ay, GhostX, GhostY) <= reach && Dist(worldX, worldY, GhostX, GhostY) <= Settings.GhostRadius + pickPad * 0.8)
                return new HuntTargetHint(HuntTargetKind.Ghost, 0, GhostX, GhostY);
        }

        // Door under pointer when within E range (Lighter/Tinkerer) or hook range (Tinkerer).
        double doorX = Room.Door.X + Room.Door.W * 0.5;
        bool onDoor = Math.Abs(worldX - doorX) <= 1.0 && worldY >= Room.Door.Y - 0.3 && worldY <= Room.Door.Y + Room.Door.H + 0.3;
        if (onDoor)
        {
            double doorReach = (ActiveChild == 1 && !Player2Active) ? Settings.HookRange + 0.5 : Settings.DoorInteractRange;
            double dyDoor = Math.Clamp(ay, Room.Door.Y, Room.Door.Y + Room.Door.H);
            if (Dist(ax, ay, doorX, dyDoor) <= doorReach)
                return new HuntTargetHint(HuntTargetKind.Door, 0, doorX, Math.Clamp(worldY, Room.Door.Y, Room.Door.Y + Room.Door.H));
        }

        // Sheets under pointer when Tinkerer can hook them.
        if (ActiveChild == 1 && !Player2Active)
        {
            foreach (var s in Sheets)
            {
                bool onSheet = worldX >= s.X - 0.45 && worldX <= s.X + s.W + 0.45 &&
                               worldY >= s.Y - 0.25 && worldY <= s.Y + s.H + 0.45;
                if (onSheet && Dist(ax, ay, s.CenterX, s.CenterY) <= Settings.HookRange + Settings.HookHitRadius * 0.5)
                    return new HuntTargetHint(HuntTargetKind.Sheet, s.Id, s.CenterX, s.CenterY);
            }
        }

        return new HuntTargetHint(HuntTargetKind.None, -1, 0, 0);
    }

    private void StepHook(bool actionEdge, bool smartHook, double dt)
    {
        if (hookCooldownTimer > 0) hookCooldownTimer = Math.Max(0.0, hookCooldownTimer - dt);

        double handX = Tinkerer.X;
        double handY = Tinkerer.Y + Settings.PlayerHeight * 0.62;

        if (HookState == HookState.Idle)
        {
            HookTipX = handX;
            HookTipY = handY;
            if (actionEdge && hookCooldownTimer <= 0 && GhostPhase is not (GhostPhase.Caught or GhostPhase.Complete))
            {
                if (smartHook)
                {
                    var tgt = FindSmartHookTarget();
                    double dx = tgt.X - handX;
                    double dy = tgt.Y - handY;
                    double d = Math.Sqrt(dx * dx + dy * dy);
                    if (d > 1e-4) { HookDirX = dx / d; HookDirY = dy / d; Tinkerer.AimAngleRad = Math.Atan2(dy, dx); }
                    else { HookDirX = Tinkerer.Facing >= 0 ? 1.0 : -1.0; HookDirY = 0.0; }
                }
                else
                {
                    HookDirX = Math.Cos(Tinkerer.AimAngleRad);
                    HookDirY = Math.Sin(Tinkerer.AimAngleRad);
                }
                HookState = HookState.Extending;
                HookTargetId = -1;
            }
            return;
        }

        // If swapped away from Tinkerer with a hook line active, keep the line right where it was left!
        if (!Player2Active && ActiveChild == 1 && actionEdge && HookState is HookState.Extending or HookState.LatchedSheet or HookState.LatchedDoor or HookState.LatchedGhost)
        {
            HookState = HookState.Retracting;
            return;
        }

        if (HookState == HookState.Extending)
        {
            HookTipX += HookDirX * Settings.HookSpeed * dt;
            HookTipY += HookDirY * Settings.HookSpeed * dt;

            // Check hits: tired ghost first, then door, then sheets, then walls/max range.
            if (GhostPhase == GhostPhase.Tired && Dist(HookTipX, HookTipY, GhostX, GhostY) <= Settings.HookHitRadius)
            {
                HookState = HookState.LatchedGhost;
                TriggerCatch();
                return;
            }

            if (Dist(HookTipX, HookTipY, Room.Door.X + Room.Door.W * 0.5, Math.Clamp(HookTipY, Room.Door.Y, Room.Door.Y + Room.Door.H)) <= Settings.HookHitRadius * 0.9)
            {
                DoorClosed = !DoorClosed;
                EventMask |= 1 << 1;
                HookState = HookState.LatchedDoor;
                hookHoldTimer = Settings.HookHoldSec;
                return;
            }

            foreach (var s in Sheets)
            {
                if (Dist(HookTipX, HookTipY, s.CenterX, s.CenterY) <= Settings.HookHitRadius)
                {
                    s.PulledTimer = Settings.SheetPullOpenSec;
                    HookTargetId = s.Id;
                    HookState = HookState.LatchedSheet;
                    hookHoldTimer = Settings.HookHoldSec;
                    EventMask |= 1 << 0;
                    return;
                }
            }

            double dHand = Dist(HookTipX, HookTipY, handX, handY);
            if (dHand >= Settings.HookRange || HookTipX < Room.WallThickness || HookTipX > Room.Width - Room.WallThickness ||
                HookTipY < 0.05 || HookTipY > Room.Height - 0.1)
            {
                HookState = HookState.Retracting;
            }
            return;
        }

        if (HookState is HookState.LatchedSheet or HookState.LatchedDoor or HookState.LatchedGhost)
        {
            // While Tinkerer is holding lock (swapped away), keep the line latched visibly!
            if (Tinkerer.HoldingLock && GhostPhase is not (GhostPhase.Caught or GhostPhase.Complete))
            {
                if (HookState == HookState.LatchedSheet && HookTargetId >= 0 && HookTargetId < Sheets.Length)
                    Sheets[HookTargetId].PulledTimer = Math.Max(Sheets[HookTargetId].PulledTimer, 0.25);
                return;
            }
            hookHoldTimer -= dt;
            if (hookHoldTimer <= 0)
                HookState = HookState.Retracting;
            return;
        }

        if (HookState == HookState.Retracting)
        {
            double dx = handX - HookTipX;
            double dy = handY - HookTipY;
            double d = Math.Sqrt(dx * dx + dy * dy);
            if (d <= Settings.HookRetractSpeed * dt + 0.25)
            {
                HookState = HookState.Idle;
                HookTipX = handX;
                HookTipY = handY;
                hookCooldownTimer = Settings.HookCooldownSec;
            }
            else
            {
                HookTipX += (dx / d) * Settings.HookRetractSpeed * dt;
                HookTipY += (dy / d) * Settings.HookRetractSpeed * dt;
            }
        }
    }

    private void TriggerCatch()
    {
        GhostPhase = GhostPhase.Caught;
        BurstState = 0;
        QuietTimer = Settings.QuietAfterCatchSec;
        victoryLampTimer = 0;
        victoryLampIndex = 0;
        hookHoldTimer = 0.6;
        CatchCount++;
        EventMask |= 1 << 4;
    }

    private void StepSheets(double dt)
    {
        foreach (var s in Sheets)
        {
            if (s.PulledTimer > 0) s.PulledTimer = Math.Max(0.0, s.PulledTimer - dt);
            double target = s.PulledTimer > 0 ? 1.0 : 0.0;
            s.PulledFraction = MoveToward(s.PulledFraction, target, dt * 4.2);

            // ONLY the sheet hiding the ghost gently breathes!
            if (GhostPhase == GhostPhase.Hidden && s.Id == HiddenSheetId && s.PulledFraction < 0.2)
            {
                s.BreathOffset = (Math.Sin(Time * Math.PI * 2.0 * Settings.SheetBreathHz) * 0.5 + 0.5) * Settings.SheetBreathAmp;
            }
            else
            {
                s.BreathOffset = 0.0;
            }
        }
    }

    private void StepGhost(double dt)
    {
        GhostInBeam = IsPointInLighterBeam(GhostX, GhostY, Settings.GhostBeamHitRadius);

        switch (GhostPhase)
        {
            case GhostPhase.Hidden:
            {
                var s = Sheets[HiddenSheetId];
                GhostX = s.CenterX;
                GhostY = s.Y + Settings.GhostRadius + 0.35;
                // Pulling the sheet AND shining the beam reveals it!
                if (s.PulledFraction > 0.35 && GhostInBeam)
                {
                    GhostPhase = GhostPhase.Revealed;
                    revealTimer = Settings.GhostRevealPauseSec;
                    EventMask |= 1 << 3;
                }
                break;
            }
            case GhostPhase.Revealed:
            {
                revealTimer -= dt;
                if (revealTimer <= 0)
                    ChooseEscapeOrCorner();
                break;
            }
            case GhostPhase.Fleeing:
            {
                if (TargetSheetId < 0 || TargetSheetId >= Sheets.Length)
                {
                    ChooseEscapeOrCorner();
                    break;
                }
                var dst = Sheets[TargetSheetId];
                // Re-check if door closed or lamp lit mid-flight!
                if (IsSheetLitByLamp(TargetSheetId) || IsSheetBlockedByDoor(Sheets[HiddenSheetId].Zone, dst.Zone))
                {
                    ChooseEscapeOrCorner();
                    break;
                }
                double tx = dst.CenterX;
                double ty = dst.Y + Settings.GhostRadius + 0.35;
                double dx = tx - GhostX;
                double dy = ty - GhostY;
                double d = Math.Sqrt(dx * dx + dy * dy);
                if (d <= Settings.GhostFleeSpeed * dt + 0.2)
                {
                    HiddenSheetId = TargetSheetId;
                    TargetSheetId = -1;
                    GhostX = tx; GhostY = ty;
                    GhostPhase = GhostPhase.Hidden;
                }
                else
                {
                    GhostX += (dx / d) * Settings.GhostFleeSpeed * dt;
                    GhostY += (dy / d) * Settings.GhostFleeSpeed * dt;
                }
                break;
            }
            case GhostPhase.Cornered:
            {
                if (GhostInBeam)
                {
                    BeamLostTimer = 0.0;
                    StruggleProgressSec += dt * Settings.GhostBeamDrainPerSec;
                }
                else
                {
                    BeamLostTimer += dt;
                    if (BeamLostTimer > Settings.GhostBeamGraceSec)
                    {
                        // Losing beam > 0.8 s frees the ghost!
                        BurstState = 0;
                        BeamLostTimer = 0;
                        EscapeFree();
                        return;
                    }
                }

                // Pull bursts (1–2 s) with visible warning (0.4 s) before each burst!
                if (BurstState == 0)
                {
                    nextBurstTimer -= dt;
                    if (nextBurstTimer <= 0)
                    {
                        BurstState = 1;
                        burstWarnTimer = Settings.GhostBurstWarningSec;
                        EventMask |= 1 << 5;
                    }
                }
                else if (BurstState == 1)
                {
                    burstWarnTimer -= dt;
                    if (burstWarnTimer <= 0)
                    {
                        BurstState = 2;
                        burstActiveTimer = NextDouble(Settings.GhostBurstMinSec, Settings.GhostBurstMaxSec);
                    }
                }
                else
                {
                    burstActiveTimer -= dt;
                    double t = Time * 11.0;
                    GhostX = Math.Clamp(ghostOriginX + Math.Sin(t) * 0.95 * Settings.GhostBurstPullStrength, 1.0, Room.Width - 1.0);
                    GhostY = Math.Clamp(ghostOriginY + Math.Cos(t * 0.8) * 0.65 * Settings.GhostBurstPullStrength, 0.8, Room.Height - 1.2);
                    if (burstActiveTimer <= 0)
                    {
                        BurstState = 0;
                        nextBurstTimer = NextDouble(Settings.GhostBurstIntervalMinSec, Settings.GhostBurstIntervalMaxSec);
                    }
                }

                if (BurstState < 2)
                {
                    GhostX = MoveToward(GhostX, ghostOriginX, dt * 3.0);
                    GhostY = MoveToward(GhostY, ghostOriginY + Math.Sin(Time * 3.4) * 0.18, dt * 3.0);
                }

                if (StruggleProgressSec >= StruggleTotalSec)
                {
                    GhostPhase = GhostPhase.Tired;
                    BurstState = 0;
                    EventMask |= 1 << 6;
                }
                break;
            }
            case GhostPhase.Tired:
            {
                // Still escapes if beam is lost for longer than 0.8 s!
                if (GhostInBeam) BeamLostTimer = 0.0;
                else
                {
                    BeamLostTimer += dt;
                    if (BeamLostTimer > Settings.GhostBeamGraceSec)
                    {
                        BeamLostTimer = 0;
                        EscapeFree();
                        return;
                    }
                }
                GhostX = MoveToward(GhostX, ghostOriginX, dt * 2.0);
                GhostY = MoveToward(GhostY, ghostOriginY - 0.15 + Math.Sin(Time * 2.0) * 0.08, dt * 2.0);
                break;
            }
            case GhostPhase.Caught:
            {
                QuietTimer -= dt;
                if (QuietTimer <= 0)
                {
                    // After 1.5 s of quiet, light the lamps one after another!
                    victoryLampTimer -= dt;
                    if (victoryLampTimer <= 0)
                    {
                        if (victoryLampIndex < Lamps.Length)
                        {
                            Lamps[victoryLampIndex].Lit = true;
                            victoryLampIndex++;
                            victoryLampTimer = Settings.VictoryLampIntervalSec;
                            EventMask |= 1 << 2;
                        }
                        else
                        {
                            GhostPhase = GhostPhase.Complete;
                        }
                    }
                }
                break;
            }
            case GhostPhase.Complete:
                break;
        }
    }

    private void EscapeFree()
    {
        // Try fleeing to a reachable unlit sheet; if none, duck back under the current sheet.
        var cur = Sheets[HiddenSheetId];
        var next = FindBestEscapeSheet(cur.Zone, excludeCurrent: true);
        if (next >= 0)
        {
            TargetSheetId = next;
            GhostPhase = GhostPhase.Fleeing;
        }
        else
        {
            GhostPhase = GhostPhase.Hidden;
            cur.PulledTimer = 0;
            cur.PulledFraction = 0;
        }
    }

    private void ChooseEscapeOrCorner()
    {
        var cur = Sheets[HiddenSheetId];
        int escape = FindBestEscapeSheet(cur.Zone, excludeCurrent: true);
        if (escape >= 0)
        {
            TargetSheetId = escape;
            GhostPhase = GhostPhase.Fleeing;
            return;
        }

        // No reachable unlit sheet exists -> CORNERED!
        GhostPhase = GhostPhase.Cornered;
        ghostOriginX = cur.CenterX;
        ghostOriginY = Math.Max(cur.Y + Settings.GhostRadius + 0.85, 1.4);
        GhostX = ghostOriginX;
        GhostY = ghostOriginY;
        StruggleTotalSec = NextDouble(Settings.GhostCorneredStruggleMinSec, Settings.GhostCorneredStruggleMaxSec);
        StruggleProgressSec = 0.0;
        BeamLostTimer = 0.0;
        BurstState = 0;
        nextBurstTimer = NextDouble(Settings.GhostBurstIntervalMinSec * 0.65, Settings.GhostBurstIntervalMaxSec * 0.85);
    }

    private int FindBestEscapeSheet(string curZone, bool excludeCurrent)
    {
        int best = -1;
        double bestDist = -1.0;
        for (int i = 0; i < Sheets.Length; i++)
        {
            if (excludeCurrent && i == HiddenSheetId) continue;
            if (IsSheetLitByLamp(i)) continue;
            if (IsSheetBlockedByDoor(curZone, Sheets[i].Zone)) continue;

            double d = Dist(Sheets[i].CenterX, Sheets[i].CenterY, Lighter.X, Lighter.Y);
            if (d > bestDist) { bestDist = d; best = i; }
        }
        return best;
    }

    public bool IsSheetLitByLamp(int sheetId)
    {
        foreach (var l in Lamps)
            if (l.SheetId == sheetId && l.Lit) return true;
        return false;
    }

    private bool IsSheetBlockedByDoor(string fromZone, string toZone) =>
        DoorClosed && !string.Equals(fromZone, toZone, StringComparison.Ordinal);

    public bool IsPointInLighterBeam(double px, double py, double padRadius)
    {
        double ox = Lighter.X;
        double oy = Lighter.Y + Settings.PlayerHeight * 0.65;
        double dx = px - ox;
        double dy = py - oy;
        double d = Math.Sqrt(dx * dx + dy * dy);

        // Close wide glow around Lighter reveals nearby ghosts too, though beam focuses further.
        double glowR = Lighter.FocusHeld ? Settings.BeamFocusAuraRadius : Settings.WideGlowRadius;
        if (d <= glowR + padRadius) return true;

        if (!Lighter.FocusHeld || d > Settings.BeamRange + padRadius) return false;
        double ang = Math.Atan2(dy, dx);
        double diff = Math.Abs(WrapAngle(ang - Lighter.AimAngleRad));
        double half = Settings.BeamHalfAngleRad + Math.Atan2(padRadius, Math.Max(0.5, d));
        if (diff > half) return false;

        // Check if solid upper floor slab blocks ray between eye and point.
        var seg = new Segment2d(new Vector2d(ox, oy), new Vector2d(px, py));
        foreach (var occ in lightOccluders)
        {
            for (int i = 0; i < occ.VertexCount; i++)
            {
                var edge = new Segment2d(occ[i], occ[(i + 1) % occ.VertexCount]);
                var intr = new IntrSegment2Segment2(seg, edge);
                intr.Find();
                if (intr.Quantity > 0) return false;
            }
        }
        return true;
    }

    private void RecomputeVisibility()
    {
        double ox = Lighter.X;
        double oy = Lighter.Y + Settings.PlayerHeight * 0.65;
        double range = Lighter.FocusHeld ? Settings.BeamRange : Settings.WideGlowRadius;
        double half = Lighter.FocusHeld ? Settings.BeamHalfAngleRad : Math.PI;
        double aura = Lighter.FocusHeld ? Settings.BeamFocusAuraRadius : Settings.WideGlowRadius;
        var fwd = new Vector2d(Math.Cos(Lighter.AimAngleRad), Math.Sin(Lighter.AimAngleRad));

        var polys = VisibilityPolygon2d.ComputeDirectionalWithHidingCutouts(
            new Vector2d(ox, oy), fwd, lightOccluders, emptyHidingSpots, range, half, aura);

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
        else
        {
            CurrentVisibility = new Polygon2d();
        }
    }

    public double ComputeDeterminismHash()
    {
        double h = Lighter.X * 13.0 + Lighter.Y * 17.0 + Tinkerer.X * 19.0 + Tinkerer.Y * 23.0 +
                   GhostX * 29.0 + GhostY * 31.0 + (int)GhostPhase * 37.0 +
                   StruggleProgressSec * 41.0 + (DoorClosed ? 43.0 : 0.0) + CatchCount * 47.0;
        for (int i = 0; i < Lamps.Length; i++) if (Lamps[i].Lit) h += (i + 1) * 53.0;
        return h;
    }

    /// <summary>Packs the entire Step 1 room + entities + visibility polygon into one binary float32 block (zero JSON).</summary>
    public ArraySegment<byte> PackBinaryFrame()
    {
        int visCount = CurrentVisibility.VertexCount;
        int totalFloats = HeaderFloatCount
                          + 2 * 8
                          + 4 // door
                          + Sheets.Length * 7
                          + Lamps.Length * 4
                          + 1 + Room.Platforms.Length * 4
                          + visCount * 2;
        int totalBytes = totalFloats * sizeof(float);

        if (scratchFloats.Length < totalFloats)
        {
            int cap = Math.Max(totalFloats, scratchFloats.Length * 2);
            scratchFloats = new float[cap];
            scratchBytes = new byte[cap * sizeof(float)];
        }

        int k = 0;
        scratchFloats[k++] = BinaryMagic;
        scratchFloats[k++] = Tick;
        scratchFloats[k++] = (float)Room.Width;
        scratchFloats[k++] = (float)Room.Height;
        scratchFloats[k++] = ActiveChild;
        scratchFloats[k++] = Player2Active ? 1f : 0f;
        scratchFloats[k++] = (float)GhostPhase;
        scratchFloats[k++] = (float)GhostX;
        scratchFloats[k++] = (float)GhostY;
        scratchFloats[k++] = (float)Settings.GhostRadius;
        scratchFloats[k++] = HiddenSheetId;
        scratchFloats[k++] = StruggleTotalSec > 0 ? (float)Math.Clamp(StruggleProgressSec / StruggleTotalSec, 0.0, 1.0) : (GhostPhase == GhostPhase.Tired ? 1f : 0f);
        scratchFloats[k++] = BurstState;
        scratchFloats[k++] = GhostInBeam ? 1f : 0f;
        scratchFloats[k++] = (float)Math.Clamp(BeamLostTimer / Math.Max(0.01, Settings.GhostBeamGraceSec), 0.0, 1.0);
        scratchFloats[k++] = DoorClosed ? 1f : 0f;
        scratchFloats[k++] = (float)HookState;
        scratchFloats[k++] = (float)HookTipX;
        scratchFloats[k++] = (float)HookTipY;
        scratchFloats[k++] = (float)LastStepMs;
        scratchFloats[k++] = Sheets.Length;
        scratchFloats[k++] = Lamps.Length;
        scratchFloats[k++] = visCount;
        scratchFloats[k++] = EventMask;

        PackChild(Lighter, ref k);
        PackChild(Tinkerer, ref k);

        scratchFloats[k++] = (float)Room.Door.X;
        scratchFloats[k++] = (float)Room.Door.Y;
        scratchFloats[k++] = (float)Room.Door.W;
        scratchFloats[k++] = (float)Room.Door.H;

        for (int i = 0; i < Sheets.Length; i++)
        {
            var s = Sheets[i];
            scratchFloats[k++] = (float)s.X;
            scratchFloats[k++] = (float)s.Y;
            scratchFloats[k++] = (float)s.W;
            scratchFloats[k++] = (float)s.H;
            scratchFloats[k++] = (float)s.PulledFraction;
            scratchFloats[k++] = (float)s.BreathOffset;
            scratchFloats[k++] = IsSheetLitByLamp(i) ? 1f : 0f;
        }

        for (int i = 0; i < Lamps.Length; i++)
        {
            var l = Lamps[i];
            scratchFloats[k++] = (float)l.X;
            scratchFloats[k++] = (float)l.Y;
            scratchFloats[k++] = l.Lit ? 1f : 0f;
            scratchFloats[k++] = (float)Settings.LampLightRadius;
        }

        scratchFloats[k++] = Room.Platforms.Length;
        for (int i = 0; i < Room.Platforms.Length; i++)
        {
            var p = Room.Platforms[i];
            scratchFloats[k++] = (float)p.X;
            scratchFloats[k++] = (float)p.Y;
            scratchFloats[k++] = (float)p.W;
            scratchFloats[k++] = (float)p.H;
        }

        for (int i = 0; i < visCount; i++)
        {
            var pt = CurrentVisibility[i];
            scratchFloats[k++] = (float)pt.x;
            scratchFloats[k++] = (float)pt.y;
        }

        Buffer.BlockCopy(scratchFloats, 0, scratchBytes, 0, totalBytes);
        return new ArraySegment<byte>(scratchBytes, 0, totalBytes);
    }

    private void PackChild(ChildState c, ref int k)
    {
        scratchFloats[k++] = (float)c.X;
        scratchFloats[k++] = (float)c.Y;
        scratchFloats[k++] = c.Facing;
        scratchFloats[k++] = (float)c.AimAngleRad;
        scratchFloats[k++] = c.FocusHeld ? 1f : 0f;
        scratchFloats[k++] = c.Grounded ? 1f : 0f;
        scratchFloats[k++] = c.HoldingLock ? 1f : 0f;
        scratchFloats[k++] = (float)c.Vx;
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
