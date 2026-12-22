using System.Diagnostics;
using g3;
using LanternLane.Core.Geometry;

namespace LanternLane.Hunt.Core;

public sealed class VillaSpotState
{
    public int Id { get; init; }
    public int Room { get; init; }
    public int Floor { get; init; }
    public double X { get; init; }
    public double Y { get; init; }
    public double W { get; init; }
    public double H { get; init; }
    public string Shape { get; init; } = "wardrobe";
    public int[] Neighbors { get; init; } = Array.Empty<int>();
    public bool HasTrap { get; set; }
    public double CenterX => X;
    public double CenterY => Y + H * 0.5;
}

public sealed class VillaLampState
{
    public int Id { get; init; }
    public int Room { get; init; }
    public int Floor { get; init; }
    public double X { get; init; }
    public double Y { get; init; }
    public bool Lit { get; set; }
}

public sealed class VillaChildState
{
    public double X { get; set; }
    public double Y { get; set; }
    public double Vx { get; set; }
    public double Vy { get; set; }
    public int Facing { get; set; } = 1;
    public double AimAngleRad { get; set; }
    public bool Grounded { get; set; }
    public bool BeamHeld { get; set; }
    public bool InstrumentHeld { get; set; }
    public double CoyoteTimer { get; set; }
    public double JumpBufferTimer { get; set; }
    public double DropThroughTimer { get; set; }
    public double StillTimer { get; set; }
    public double LastMoveTime { get; set; }
}

/// <summary>
/// Villa Hunt (grey test) headless fixed-timestep (1/60 s) deterministic simulation.
/// Three connected 45x14 rooms, two floors, 5 stairs, 18 distinct ghost spots, 6 lamps,
/// locked chamber puzzle above room 3, Thermometer + Ear Trumpet half-clue instruments,
/// calm-trap-avoiding ghost, fright-flee-into-trap deduction, 10s hunts, and 12s tug-of-war catch.
/// </summary>
public sealed class VillaSimulation
{
    // Event bitmask flags cleared every tick (for procedural audio + telemetry).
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

    public VillaSettings Settings { get; }
    public VillaRoomData Room { get; }

    public VillaChildState Player1 { get; } = new();
    public VillaChildState Player2 { get; } = new();
    public bool Player2Active { get; private set; }
    public bool PartnerWaiting { get; private set; }
    public bool PartnerPullingLever { get; private set; }
    public double PartnerPuffTimer { get; private set; }
    public double PartnerPuffX { get; private set; }
    public double PartnerPuffY { get; private set; }
    public int PartnerPuffCount { get; private set; }

    public VillaSpotState[] Spots { get; private set; } = Array.Empty<VillaSpotState>();
    public VillaLampState[] Lamps { get; private set; } = Array.Empty<VillaLampState>();
    public List<PlatformData> Platforms { get; } = new();
    public List<VillaFootprint> Footprints { get; } = new();

    // Locked chamber puzzle state
    public bool GateBoltedOpen { get; private set; }
    public bool ChamberTrapTaken { get; private set; }
    public bool GateOpen => GateBoltedOpen || HookState == VillaHookState.HoldingLever;

    // Hook (Player 2 / Computer partner)
    public VillaHookState HookState { get; private set; } = VillaHookState.Idle;
    public double HookTipX { get; private set; }
    public double HookTipY { get; private set; }
    private double hookDirX = 1.0, hookDirY = 0.0;
    private double hookHoldTimer;

    // Resources & traps
    public int Flames { get; private set; }
    public int TrapsCarried { get; private set; }
    public int SettingTrapSpotId { get; private set; } = -1;
    public double SettingTrapTimer { get; private set; }
    public int LastCatchTrapSpotId { get; private set; } = -1;

    // Ghost state (internal/rendered; NEVER exposed in VillaSensorView while invisible!)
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
    public int TugLungeState { get; private set; } // 0=calm, 1=lean, 2=lunge
    public int TugLungeDir { get; private set; } = 1;
    private double tugLungeTimer;
    private double tugAnchorX, tugAnchorY;

    // Signs & telemetry
    public VillaSoundCue LastSound { get; private set; }
    public double DoorSlamTimer { get; private set; }
    public double DoorSlamX { get; private set; }
    public double LastSignTime { get; private set; }
    public double MaxSignGapSec { get; private set; }
    public int FrightCount { get; private set; }
    public int TrapSnapCount { get; private set; }
    public int WastedFrightCount { get; private set; }

    // Instruments
    public int ThermometerStep { get; private set; }
    public EarDirection EarReading { get; private set; }
    public bool EarReady => Player2.StillTimer >= Settings.EarTrumpetStillSec;

    // Interpolation snapshots for smooth 120 / 144 Hz rendering
    public double PrevP1X { get; private set; }
    public double PrevP1Y { get; private set; }
    public double PrevP1Aim { get; private set; }
    public double PrevP2X { get; private set; }
    public double PrevP2Y { get; private set; }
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
    public Polygon2d CurrentVisibility { get; private set; } = new();

    private readonly List<Polygon2d> lightOccluders = new();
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

    // Partner stuck tracking
    private double partnerBestTargetDist = double.MaxValue;
    private double partnerStuckTimer;
    private double partnerWaitLeverTimeout;

    // Edge-trigger memory
    private bool prevP1Use, prevP1PartnerToggle, prevP2Use, prevP2Hook;
    private ulong rngState;

    public VillaSimulation(int seed = 1, VillaSettings? settings = null, VillaRoomData? room = null)
    {
        Settings = settings ?? VillaDataLoader.LoadSettings();
        Room = room ?? VillaDataLoader.LoadVillaRoom();
        BuildGeometry();
        Reset(seed);
    }

    private void BuildGeometry()
    {
        Platforms.Clear();
        lightOccluders.Clear();

        double totalW = Room.TotalWidth;
        double wt = Room.WallThickness;
        double upY = Room.UpperFloorY;
        const double slabH = 0.40;

        // Solid ground floor across all 3 rooms.
        Platforms.Add(new PlatformData { X = 0.0, Y = -0.6, W = totalW, H = 0.6, OneWay = false });

        // Upper floor slabs split around the 5 stair openings (each opening = 2.8 units wide).
        var stairsSorted = Room.Stairs.OrderBy(s => s.X).ToArray();
        double cursorX = wt;
        foreach (var st in stairsSorted)
        {
            double gapL = st.X - 1.4;
            double gapR = st.X + 1.4;
            if (gapL > cursorX + 0.1)
            {
                double w = gapL - cursorX;
                Platforms.Add(new PlatformData { X = cursorX, Y = upY - slabH, W = w, H = slabH, OneWay = true });
                lightOccluders.Add(MakeRect(cursorX, upY - slabH, gapL, upY));
            }
            // 3 one-way stair steps inside the opening so A/D + Space climbs & descends effortlessly.
            double sw = st.Width;
            double sx = st.X - sw * 0.5;
            Platforms.Add(new PlatformData { X = sx, Y = 1.65 - 0.30, W = sw, H = 0.30, OneWay = true });
            Platforms.Add(new PlatformData { X = sx, Y = 3.30 - 0.30, W = sw, H = 0.30, OneWay = true });
            Platforms.Add(new PlatformData { X = sx, Y = 4.95 - 0.30, W = sw, H = 0.30, OneWay = true });
            cursorX = gapR;
        }
        if (totalW - wt > cursorX + 0.1)
        {
            double w = (totalW - wt) - cursorX;
            Platforms.Add(new PlatformData { X = cursorX, Y = upY - slabH, W = w, H = slabH, OneWay = true });
            lightOccluders.Add(MakeRect(cursorX, upY - slabH, totalW - wt, upY));
        }

        // Locked chamber mezzanine & access step above room 3.
        var ch = Room.Chamber;
        Platforms.Add(new PlatformData { X = ch.StepX, Y = ch.StepY - 0.30, W = ch.StepW, H = 0.30, OneWay = true });
        Platforms.Add(new PlatformData { X = ch.FloorX, Y = ch.FloorY - 0.35, W = ch.FloorW, H = 0.35, OneWay = true });
        lightOccluders.Add(MakeRect(ch.FloorX, ch.FloorY - 0.35, ch.FloorX + ch.FloorW, ch.FloorY));

        // Room divider lintels (open doorways on ground y=0..4.0 and upper y=6.5..10.5).
        for (int r = 1; r < Room.RoomCount; r++)
        {
            double wallX = r * Room.RoomWidth;
            lightOccluders.Add(MakeRect(wallX - 0.2, 4.0, wallX + 0.2, upY - slabH));
            lightOccluders.Add(MakeRect(wallX - 0.2, 10.5, wallX + 0.2, Room.Height - wt));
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

    private int NextInt(int maxExclusive) => maxExclusive <= 1 ? 0 : (int)(NextRng() % (ulong)maxExclusive);

    private double NextDouble(double min, double max) =>
        min + (NextRng() / (double)ulong.MaxValue) * (max - min);

    public void Reset(int seed)
    {
        Seed = seed;
        rngState = (ulong)(uint)(seed * 747796405 + 2891336453) ^ 0xA5A5A5A55A5A5A5AUL;
        if (rngState == 0) rngState = 1;

        Tick = 0;
        Time = 0.0;
        EventMask = 0;
        Player2Active = false;
        PartnerWaiting = false;
        PartnerPullingLever = false;
        PartnerPuffTimer = 0;
        PartnerPuffCount = 0;
        GateBoltedOpen = false;
        ChamberTrapTaken = false;
        HookState = VillaHookState.Idle;
        hookHoldTimer = 0;

        Flames = Settings.MaxFlames;
        TrapsCarried = Settings.StartingTraps;
        SettingTrapSpotId = -1;
        SettingTrapTimer = 0;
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

        Footprints.Clear();

        var sp0 = Room.PlayerSpawns.Length > 0 ? Room.PlayerSpawns[0] : new SpawnPoint { X = 3.2, Y = 0.0 };
        var sp1 = Room.PlayerSpawns.Length > 1 ? Room.PlayerSpawns[1] : new SpawnPoint { X = 5.0, Y = 0.0 };
        ResetChild(Player1, sp0.X, sp0.Y, 1);
        ResetChild(Player2, sp1.X, sp1.Y, 1);
        HookTipX = Player2.X;
        HookTipY = Player2.Y + Settings.PlayerHeight * 0.62;

        // Pick 5 distinct random favourite spots per round.
        int[] deck = Enumerable.Range(0, Spots.Length).ToArray();
        for (int i = deck.Length - 1; i > 0; i--)
        {
            int j = NextInt(i + 1);
            (deck[i], deck[j]) = (deck[j], deck[i]);
        }
        int favCount = Math.Clamp(Settings.GhostFavoriteSpotCount, 2, Spots.Length);
        FavoriteSpotIds = deck.Take(favCount).ToArray();

        CurrentSpotId = FavoriteSpotIds[0];
        GhostX = Spots[CurrentSpotId].X;
        GhostY = Spots[CurrentSpotId].Y + 1.15;
        lastFootprintX = GhostX;
        lastFootprintY = Spots[CurrentSpotId].Y;
        footprintStrideAccum = 0;
        nextFootLeft = true;

        GhostPhase = VillaGhostPhase.Calm;
        Outcome = VillaRoundOutcome.InProgress;
        ghostPath.Clear();
        ghostPathStep = 0;
        ghostEdgeProgress = 0;
        ghostStayTimer = NextDouble(Settings.GhostStayMinSec, Settings.GhostStayMaxSec);
        ghostSoundTimer = NextDouble(Settings.GhostSoundMinSec * 0.5, Settings.GhostSoundMaxSec);
        ghostDisturbanceTimer = NextDouble(Settings.GhostDisturbanceMinSec, Settings.GhostDisturbanceMaxSec);
        fleeTargetSpotId = -1;
        FrightCooldown = 0;
        HuntTimer = 0;
        PostHuntBreakTimer = 0;
        GhostRevealFlashTimer = 0;
        GhostInBeam = false;
        hitInvulnTimer = 0;

        TugProgressSec = 0;
        TugBeamLostTimer = 0;
        TugEngaged = false;
        TugArrivalTimer = 0;
        TugLungeState = 0;
        TugLungeDir = 1;
        tugLungeTimer = 0;

        LastSound = default;
        DoorSlamTimer = 0;
        LastSignTime = 0.0;
        MaxSignGapSec = 0.0;
        FrightCount = 0;
        TrapSnapCount = 0;
        WastedFrightCount = 0;

        partnerBestTargetDist = double.MaxValue;
        partnerStuckTimer = 0;
        partnerWaitLeverTimeout = 0;
        prevP1Use = false;
        prevP1PartnerToggle = false;
        prevP2Use = false;
        prevP2Hook = false;

        UpdateInstruments();
        CapturePrevState();
        RecomputeVisibility();
    }

    private static void ResetChild(VillaChildState c, double x, double y, int facing)
    {
        c.X = x; c.Y = y; c.Vx = 0; c.Vy = 0;
        c.Facing = facing; c.AimAngleRad = facing >= 0 ? 0.0 : Math.PI;
        c.Grounded = true; c.BeamHeld = false; c.InstrumentHeld = false;
        c.CoyoteTimer = 0; c.JumpBufferTimer = 0; c.DropThroughTimer = 0;
        c.StillTimer = 0; c.LastMoveTime = 0;
    }

    private void CapturePrevState()
    {
        PrevP1X = Player1.X; PrevP1Y = Player1.Y; PrevP1Aim = Player1.AimAngleRad;
        PrevP2X = Player2.X; PrevP2Y = Player2.Y;
        PrevGhostX = GhostX; PrevGhostY = GhostY;
        PrevHookX = HookTipX; PrevHookY = HookTipY;
    }

    /// <summary>Advances the simulation by exactly one fixed 1/60 s step.</summary>
    public void StepFixed(VillaFrameInput input, bool computeRenderVisibility = true)
    {
        long t0 = Stopwatch.GetTimestamp();
        CapturePrevState();
        double dt = Settings.FixedDt;
        Tick++;
        Time += dt;
        EventMask = 0;

        if (input.Player2Active) Player2Active = true;
        if (PartnerPuffTimer > 0) PartnerPuffTimer = Math.Max(0.0, PartnerPuffTimer - dt);
        if (DoorSlamTimer > 0) DoorSlamTimer = Math.Max(0.0, DoorSlamTimer - dt);
        if (GhostRevealFlashTimer > 0) GhostRevealFlashTimer = Math.Max(0.0, GhostRevealFlashTimer - dt);
        if (FrightCooldown > 0) FrightCooldown = Math.Max(0.0, FrightCooldown - dt);
        if (PostHuntBreakTimer > 0) PostHuntBreakTimer = Math.Max(0.0, PostHuntBreakTimer - dt);
        if (hitInvulnTimer > 0) hitInvulnTimer = Math.Max(0.0, hitInvulnTimer - dt);

        if (Outcome != VillaRoundOutcome.InProgress)
        {
            if (computeRenderVisibility) RecomputeVisibility();
            LastStepMs = (Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency;
            return;
        }

        var p1In = input.Player1;
        bool p1UseEdge = p1In.UsePressed && !prevP1Use;
        prevP1Use = p1In.UsePressed;
        bool p1ToggleEdge = p1In.PartnerTogglePressed && !prevP1PartnerToggle;
        prevP1PartnerToggle = p1In.PartnerTogglePressed;

        if (!Player2Active && p1ToggleEdge)
        {
            PartnerPullingLever = false;
            PartnerWaiting = !PartnerWaiting;
            partnerStuckTimer = 0;
            partnerBestTargetDist = double.MaxValue;
        }

        VillaPlayerInput p2In;
        bool p2UseEdge, p2HookEdge;
        if (Player2Active)
        {
            p2In = input.Player2;
            PartnerWaiting = false;
            PartnerPullingLever = false;
            p2UseEdge = p2In.UsePressed && !prevP2Use;
            prevP2Use = p2In.UsePressed;
            p2HookEdge = p2In.HookPressed && !prevP2Hook;
            prevP2Hook = p2In.HookPressed;
        }
        else
        {
            p2In = ComputePartnerInput(dt, out p2HookEdge);
            p2UseEdge = false;
            prevP2Use = false;
            prevP2Hook = p2HookEdge;
        }

        StepChildPhysics(Player1, p1In, isLighter: true, dt);
        StepChildPhysics(Player2, p2In, isLighter: false, dt);

        // Two-player camera tether: if too far apart, the one behind hops to the other with a puff!
        if (Player2Active && Math.Abs(Player1.X - Player2.X) > Settings.TwoPlayerMaxSeparation)
        {
            if (Player2.LastMoveTime <= Player1.LastMoveTime)
                TeleportPartnerWithPuff(Player1.X - Player1.Facing * 1.5, Player1.Y);
            else
                TeleportPlayer1ToPartner();
        }

        // Interactions: lamps, chamber gate/bolt/trap, trap setting & pickup.
        if (p1UseEdge) HandleUseAction(Player1, isPlayer1: true);
        if (p2UseEdge) HandleUseAction(Player2, isPlayer1: false);
        StepTrapSetting(dt);
        StepHook(p2HookEdge, dt);

        // Footprints age & fade after 20 s.
        StepFootprints(dt);

        // Ghost state machine (roam, sounds, disturbances, beam fright, flee, hunt, tug-of-war).
        StepGhost(dt, p1In);

        // Track max gap between any two ghost signs.
        double curGap = Time - LastSignTime;
        if (curGap > MaxSignGapSec) MaxSignGapSec = curGap;

        // Instruments (Thermometer distance steps + Ear Trumpet 1 s still direction).
        UpdateInstruments();

        if (computeRenderVisibility) RecomputeVisibility();
        LastStepMs = (Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency;
    }

    private void StepChildPhysics(VillaChildState c, VillaPlayerInput inp, bool isLighter, double dt)
    {
        if (c.CoyoteTimer > 0) c.CoyoteTimer = Math.Max(0.0, c.CoyoteTimer - dt);
        if (c.JumpBufferTimer > 0) c.JumpBufferTimer = Math.Max(0.0, c.JumpBufferTimer - dt);
        if (c.DropThroughTimer > 0) c.DropThroughTimer = Math.Max(0.0, c.DropThroughTimer - dt);

        if (inp.JumpPressed) c.JumpBufferTimer = Settings.JumpBufferSec;
        if (inp.DropDown && c.Grounded && c.Y > 0.2)
        {
            c.DropThroughTimer = 0.24;
            c.Grounded = false;
            c.Y -= 0.08;
        }

        c.BeamHeld = isLighter && inp.BeamHeld;
        c.InstrumentHeld = inp.InstrumentHeld;

        double maxSpd = c.BeamHeld ? Settings.FocusMoveSpeed : Settings.MoveSpeed;
        double mv = double.IsFinite(inp.MoveX) ? Math.Clamp(inp.MoveX, -1.0, 1.0) : 0.0;
        double accel = c.Grounded ? Settings.GroundAccel : Settings.AirAccel;
        c.Vx = MoveToward(c.Vx, mv * maxSpd, accel * dt);

        if (Math.Abs(mv) > 0.08)
        {
            c.Facing = mv > 0 ? 1 : -1;
            c.LastMoveTime = Time;
        }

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
        else if (Math.Abs(mv) > 0.15)
        {
            c.AimAngleRad = mv > 0 ? 0.0 : Math.PI;
        }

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
        double minX = Room.WallThickness + hw;
        double maxX = Room.TotalWidth - Room.WallThickness - hw;
        double nextX = Math.Clamp(c.X + c.Vx * dt, minX, maxX);

        // Closed chamber gate physically blocks children at chamber elevation!
        if (!GateOpen)
        {
            var ch = Room.Chamber;
            bool atGateHeight = c.Y + Settings.PlayerHeight > ch.GateY + 0.1 && c.Y < ch.GateY + ch.GateH;
            if (atGateHeight)
            {
                double gateL = ch.GateX - hw;
                double gateR = ch.GateX + ch.GateW + hw;
                if (prevX <= gateL + 0.05 && nextX > gateL) { nextX = gateL; c.Vx = 0; }
                else if (prevX >= gateR - 0.05 && nextX < gateR) { nextX = gateR; c.Vx = 0; }
            }
        }

        c.X = nextX;
        c.Y += c.Vy * dt;

        bool wasGrounded = c.Grounded;
        c.Grounded = false;
        foreach (var p in Platforms)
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

        if (c.Y > Room.Height - Room.WallThickness - Settings.PlayerHeight)
        {
            c.Y = Room.Height - Room.WallThickness - Settings.PlayerHeight;
            if (c.Vy > 0) c.Vy = 0;
        }

        if (c.Grounded || wasGrounded) c.CoyoteTimer = Settings.CoyoteSec;

        if (c.Grounded && Math.Abs(c.Vx) < 0.25 && Math.Abs(c.Vy) < 0.1)
            c.StillTimer += dt;
        else
            c.StillTimer = 0.0;
    }

    private VillaPlayerInput ComputePartnerInput(double dt, out bool fireHook)
    {
        fireHook = false;
        var ch = Room.Chamber;

        if (PartnerPullingLever)
        {
            if (GateBoltedOpen)
            {
                PartnerPullingLever = false;
                partnerWaitLeverTimeout = 0;
            }
            else
            {
                partnerWaitLeverTimeout += dt;
                if (partnerWaitLeverTimeout > 35.0)
                {
                    PartnerPullingLever = false;
                    partnerWaitLeverTimeout = 0;
                }
                else
                {
                    double lx = ch.LeverX - 1.2;
                    double ly = Room.UpperFloorY;
                    double d = Dist(Player2.X, Player2.Y, lx, ly);
                    if (d <= 2.4 && Player2.Grounded)
                    {
                        if (HookState == VillaHookState.Idle) fireHook = true;
                        partnerStuckTimer = 0;
                        return new VillaPlayerInput(MoveX: 0.0);
                    }
                    return SteerPartnerToward(lx, ly, dt, allowPuffHop: true);
                }
            }
        }

        if (PartnerWaiting)
        {
            partnerStuckTimer = 0;
            partnerBestTargetDist = double.MaxValue;
            return new VillaPlayerInput(MoveX: 0.0);
        }

        // If Player 1 raises Thermometer (RMB) and partner is already close, pause cleanly so Ear Trumpet reads in 1 s!
        if (Player1.InstrumentHeld && Dist(Player2.X, Player2.Y, Player1.X, Player1.Y) <= 6.0 && Math.Abs(Player2.Y - Player1.Y) < 1.8)
        {
            partnerStuckTimer = 0;
            return new VillaPlayerInput(MoveX: 0.0);
        }

        double followX = Math.Clamp(Player1.X - Player1.Facing * Settings.PartnerFollowDistance, 1.5, Room.TotalWidth - 1.5);
        double followY = Player1.Y;

        // If player is inside the unbolted chamber behind a closed gate, wait just outside until E is pressed.
        if (!GateOpen && followY >= ch.FloorY - 0.5 && followX > ch.GateX)
            followX = ch.GateX - 1.0;

        double distToTarget = Dist(Player2.X, Player2.Y, followX, followY);
        if (distToTarget <= 1.2 && Math.Abs(Player2.Y - followY) < 1.2)
        {
            partnerStuckTimer = 0;
            partnerBestTargetDist = double.MaxValue;
            return new VillaPlayerInput(MoveX: 0.0);
        }

        return SteerPartnerToward(followX, followY, dt, allowPuffHop: true);
    }

    private VillaPlayerInput SteerPartnerToward(double targetX, double targetY, double dt, bool allowPuffHop)
    {
        double curDist = Dist(Player2.X, Player2.Y, targetX, targetY);
        if (curDist < partnerBestTargetDist - 0.5)
        {
            partnerBestTargetDist = curDist;
            partnerStuckTimer = 0.0;
        }
        else
        {
            partnerStuckTimer += dt;
        }

        if (allowPuffHop && partnerStuckTimer >= Settings.PartnerStuckHopSec)
        {
            TeleportPartnerWithPuff(targetX, targetY);
            return new VillaPlayerInput(MoveX: 0.0);
        }

        double px = Player2.X;
        double py = Player2.Y;
        double navX = targetX;
        bool jump = false;
        bool jumpHeld = false;
        bool dropDown = false;

        int curFloor = py > 9.0 ? 2 : (py > 5.0 ? 1 : 0);
        int dstFloor = targetY > 9.0 ? 2 : (targetY > 5.0 ? 1 : 0);

        if (dstFloor > curFloor)
        {
            if (curFloor == 1 && dstFloor == 2)
            {
                // Climb into chamber mezzanine via step at Chamber.StepX.
                var ch = Room.Chamber;
                if (py < ch.StepY - 0.3)
                {
                    navX = ch.StepX + 1.0;
                    if (Math.Abs(px - navX) < 1.8 && Player2.Grounded) { jump = true; jumpHeld = true; }
                }
                else
                {
                    navX = ch.FloorX + 1.4;
                    if (Player2.Grounded) { jump = true; jumpHeld = true; }
                }
            }
            else
            {
                // Climb from ground floor to upper floor via best stair.
                var stair = PickBestStair(px, targetX);
                if (py < 4.5)
                {
                    navX = stair.X;
                    if (Math.Abs(px - stair.X) < 1.6) { jump = Player2.Grounded; jumpHeld = true; }
                }
                else
                {
                    // On top stair step (y=4.95): jump onto upper slab toward targetX!
                    navX = targetX >= stair.X ? stair.X + 2.6 : stair.X - 2.6;
                    if (Player2.Grounded) { jump = true; jumpHeld = true; }
                }
            }
        }
        else if (dstFloor < curFloor)
        {
            if (curFloor == 2)
            {
                // Drop down from chamber mezzanine to Room 3 upper floor.
                navX = Room.Chamber.FloorX - 1.2;
                if (px <= Room.Chamber.FloorX + 0.5) dropDown = true;
            }
            else
            {
                // Drop from upper floor to ground via nearest stair opening.
                var stair = PickBestStair(px, targetX);
                navX = stair.X;
                if (Math.Abs(px - stair.X) < 1.35) dropDown = true;
            }
        }
        else if (curFloor == 1)
        {
            // Moving horizontally on upper floor: jump cleanly over any stair gap in our path!
            double dir = Math.Sign(targetX - px);
            foreach (var st in Room.Stairs)
            {
                double ahead = (st.X - px) * dir;
                if (ahead > 0.6 && ahead < 2.6 && Player2.Grounded)
                {
                    jump = true;
                    jumpHeld = true;
                    break;
                }
            }
        }
        else if (curFloor == 0 && py > 0.3 && Math.Abs(targetY) < 0.5)
        {
            dropDown = true;
        }

        double dx = navX - px;
        double mv = Math.Abs(dx) < 0.25 ? 0.0 : Math.Sign(dx);
        return new VillaPlayerInput(MoveX: mv, JumpPressed: jump, JumpHeld: jumpHeld, DropDown: dropDown);
    }

    private VillaStairData PickBestStair(double fromX, double targetX)
    {
        VillaStairData best = Room.Stairs[0];
        double bestCost = double.MaxValue;
        foreach (var st in Room.Stairs)
        {
            double cost = Math.Abs(st.X - fromX) + 0.35 * Math.Abs(st.X - targetX);
            if (cost < bestCost) { bestCost = cost; best = st; }
        }
        return best;
    }

    private void TeleportPartnerWithPuff(double tx, double ty)
    {
        double clampedX = Math.Clamp(tx, Room.WallThickness + 0.8, Room.TotalWidth - Room.WallThickness - 0.8);
        if (!GateOpen && ty >= Room.Chamber.FloorY - 0.5 && clampedX > Room.Chamber.GateX - 0.5)
            clampedX = Room.Chamber.GateX - 0.9;

        Player2.X = clampedX;
        Player2.Y = Math.Max(0.0, ty);
        Player2.Vx = 0;
        Player2.Vy = 0;
        Player2.Grounded = true;
        PartnerPuffX = Player2.X;
        PartnerPuffY = Player2.Y + 0.7;
        PartnerPuffTimer = Settings.PuffDurationSec;
        PartnerPuffCount++;
        partnerStuckTimer = 0.0;
        partnerBestTargetDist = double.MaxValue;
        EventMask |= EventPartnerPuff;
    }

    private void TeleportPlayer1ToPartner()
    {
        Player1.X = Math.Clamp(Player2.X - Player2.Facing * 1.5, Room.WallThickness + 0.8, Room.TotalWidth - Room.WallThickness - 0.8);
        Player1.Y = Math.Max(0.0, Player2.Y);
        Player1.Vx = 0;
        Player1.Vy = 0;
        Player1.Grounded = true;
        PartnerPuffX = Player1.X;
        PartnerPuffY = Player1.Y + 0.7;
        PartnerPuffTimer = Settings.PuffDurationSec;
        EventMask |= EventPartnerPuff;
    }

    private void HandleUseAction(VillaChildState actor, bool isPlayer1)
    {
        double ax = actor.X;
        double ay = actor.Y + Settings.PlayerHeight * 0.65;
        var ch = Room.Chamber;

        // 1. Inside locked chamber: bolt gate open.
        if (!GateBoltedOpen && actor.Y >= ch.FloorY - 0.6 && actor.X >= ch.GateX && Dist(ax, actor.Y, ch.BoltX, ch.BoltY) <= Settings.GateInteractRange)
        {
            GateBoltedOpen = true;
            PartnerPullingLever = false;
            EventMask |= EventGateBolt;
            return;
        }

        // 2. Inside locked chamber: pick up second trap.
        if (!ChamberTrapTaken && actor.Y >= ch.FloorY - 0.6 && actor.X >= ch.GateX && Dist(ax, actor.Y, ch.TrapPickupX, ch.TrapPickupY) <= Settings.GateInteractRange)
        {
            ChamberTrapTaken = true;
            TrapsCarried = Math.Min(Settings.MaxTraps, TrapsCarried + 1);
            EventMask |= EventTrapPickup;
            return;
        }

        // 3. Outside closed gate (1P): tell computer partner to pull the lever!
        if (isPlayer1 && !Player2Active && !GateOpen && actor.Y >= ch.FloorY - 0.6 && Dist(ax, actor.Y, ch.GateX, ch.GateY) <= Settings.GateInteractRange)
        {
            PartnerWaiting = false;
            PartnerPullingLever = true;
            partnerWaitLeverTimeout = 0;
            partnerStuckTimer = 0;
            partnerBestTargetDist = double.MaxValue;
            return;
        }

        // 4. Light nearest unlit lamp.
        VillaLampState? bestLamp = null;
        double bestLampD2 = Settings.LampInteractRange * Settings.LampInteractRange;
        foreach (var l in Lamps)
        {
            if (l.Lit) continue;
            double dx = l.X - ax;
            double dy = (l.Y - ay) * 0.65;
            double d2 = dx * dx + dy * dy;
            if (d2 <= bestLampD2) { bestLampD2 = d2; bestLamp = l; }
        }
        if (bestLamp != null)
        {
            bestLamp.Lit = true;
            EventMask |= EventLampLit;
            return;
        }

        // 5. Pick up an existing trap OR start 2-second trap placement at nearest ghost spot.
        VillaSpotState? nearSpot = FindNearestSpot(ax, actor.Y, Settings.TrapInteractRange);
        if (nearSpot != null)
        {
            if (nearSpot.HasTrap)
            {
                nearSpot.HasTrap = false;
                TrapsCarried = Math.Min(Settings.MaxTraps, TrapsCarried + 1);
                SettingTrapSpotId = -1;
                SettingTrapTimer = 0;
                EventMask |= EventTrapPickup;
                return;
            }
            if (TrapsCarried > 0 && SettingTrapSpotId != nearSpot.Id)
            {
                SettingTrapSpotId = nearSpot.Id;
                SettingTrapTimer = 0.0;
            }
        }
    }

    private void StepTrapSetting(double dt)
    {
        if (SettingTrapSpotId < 0) return;
        var spot = Spots[SettingTrapSpotId];
        bool p1Near = Dist(Player1.X, Player1.Y, spot.X, spot.Y) <= Settings.TrapInteractRange + 0.5 && Math.Abs(Player1.Y - spot.Y) < 1.5;
        bool p2Near = Player2Active && Dist(Player2.X, Player2.Y, spot.X, spot.Y) <= Settings.TrapInteractRange + 0.5 && Math.Abs(Player2.Y - spot.Y) < 1.5;
        if ((!p1Near && !p2Near) || TrapsCarried <= 0 || spot.HasTrap)
        {
            SettingTrapSpotId = -1;
            SettingTrapTimer = 0;
            return;
        }

        SettingTrapTimer += dt;
        if (SettingTrapTimer >= Settings.TrapSetSec)
        {
            spot.HasTrap = true;
            TrapsCarried--;
            SettingTrapSpotId = -1;
            SettingTrapTimer = 0;
            EventMask |= EventTrapSet;
        }
    }

    private void StepHook(bool hookEdge, double dt)
    {
        double handX = Player2.X;
        double handY = Player2.Y + Settings.PlayerHeight * 0.62;
        var ch = Room.Chamber;

        if (HookState == VillaHookState.Idle)
        {
            HookTipX = handX;
            HookTipY = handY;
            if (hookEdge)
            {
                double dLever = Dist(handX, handY, ch.LeverX, ch.LeverY);
                if (dLever <= Settings.HookRange + 0.8)
                {
                    double dx = ch.LeverX - handX;
                    double dy = ch.LeverY - handY;
                    double d = Math.Max(1e-4, Math.Sqrt(dx * dx + dy * dy));
                    hookDirX = dx / d;
                    hookDirY = dy / d;
                }
                else
                {
                    hookDirX = Player2.Facing >= 0 ? 1.0 : -1.0;
                    hookDirY = 0.2;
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
                HookTipX = ch.LeverX;
                HookTipY = ch.LeverY;
                HookState = VillaHookState.HoldingLever;
                hookHoldTimer = Settings.HookLeverHoldSec;
                EventMask |= EventLeverPull;
                return;
            }

            if (Dist(HookTipX, HookTipY, handX, handY) >= Settings.HookRange ||
                HookTipX < Room.WallThickness || HookTipX > Room.TotalWidth - Room.WallThickness ||
                HookTipY < 0.1 || HookTipY > Room.Height - 0.1)
            {
                HookState = VillaHookState.Retracting;
            }
            return;
        }

        if (HookState == VillaHookState.HoldingLever)
        {
            HookTipX = ch.LeverX;
            HookTipY = ch.LeverY;
            // Release early if gate bolted, or partner moved away, or P2 presses hook again.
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
            double dx = handX - HookTipX;
            double dy = handY - HookTipY;
            double d = Math.Sqrt(dx * dx + dy * dy);
            if (d <= Settings.HookRetractSpeed * dt + 0.3)
            {
                HookState = VillaHookState.Idle;
                HookTipX = handX;
                HookTipY = handY;
            }
            else
            {
                HookTipX += (dx / d) * Settings.HookRetractSpeed * dt;
                HookTipY += (dy / d) * Settings.HookRetractSpeed * dt;
            }
        }
    }

    private void StepFootprints(double dt)
    {
        for (int i = Footprints.Count - 1; i >= 0; i--)
        {
            var fp = Footprints[i];
            double age = fp.Age + dt;
            if (age >= fp.MaxAge)
                Footprints.RemoveAt(i);
            else
                Footprints[i] = fp with { Age = age };
        }
    }

    private void TryStampFootprint(double gx, double floorY, double dirX)
    {
        double dx = gx - lastFootprintX;
        double dy = floorY - lastFootprintY;
        double d = Math.Sqrt(dx * dx + dy * dy);
        if (d > 4.5)
        {
            lastFootprintX = gx;
            lastFootprintY = floorY;
            return;
        }
        footprintStrideAccum += d;
        lastFootprintX = gx;
        lastFootprintY = floorY;
        if (footprintStrideAccum >= Settings.FootprintStrideUnits)
        {
            footprintStrideAccum -= Settings.FootprintStrideUnits;
            Footprints.Add(new VillaFootprint(gx, floorY + 0.08, Math.Abs(dirX) > 0.05 ? Math.Sign(dirX) : 1.0, nextFootLeft, 0.0, Settings.FootprintFadeSec));
            nextFootLeft = !nextFootLeft;
            if (Footprints.Count > 64) Footprints.RemoveAt(0);
        }
    }

    private void StepGhost(double dt, VillaPlayerInput p1In)
    {
        GhostInBeam = IsPointInNarrowBeam(GhostX, GhostY, Settings.GhostRadius + 0.45);

        // Periodic sound sign (guaranteed <= 10 s while active/calm!).
        ghostSoundTimer -= dt;
        if (ghostSoundTimer <= 0)
        {
            EmitSoundCue(VillaSignKind.GhostSound, GhostX, GhostY);
            EventMask |= EventGhostSound;
            ghostSoundTimer = NextDouble(Settings.GhostSoundMinSec, Settings.GhostSoundMaxSec);
        }

        // Periodic lamp blowout or door slam every 45..60 s.
        ghostDisturbanceTimer -= dt;
        if (ghostDisturbanceTimer <= 0 && GhostPhase == VillaGhostPhase.Calm)
        {
            TriggerDisturbance();
            ghostDisturbanceTimer = NextDouble(Settings.GhostDisturbanceMinSec, Settings.GhostDisturbanceMaxSec);
        }

        switch (GhostPhase)
        {
            case VillaGhostPhase.Calm:
            {
                // Narrow beam within 15 units frightens the ghost!
                if (GhostInBeam && FrightCooldown <= 0)
                {
                    TriggerFright();
                    return;
                }

                if (ghostPath.Count > 0 && ghostPathStep < ghostPath.Count)
                {
                    int nextSpotId = ghostPath[ghostPathStep];
                    // Calm ghost NEVER enters a spot with a trap!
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
                    double floorY = GhostY > 4.0 ? Room.UpperFloorY : 0.0;
                    TryStampFootprint(GhostX, floorY, ghostEdgeEndX - ghostEdgeStartX);

                    if (ghostEdgeProgress >= 1.0)
                    {
                        CurrentSpotId = nextSpotId;
                        GhostX = Spots[CurrentSpotId].X;
                        GhostY = Spots[CurrentSpotId].Y + 1.15;
                        ghostPathStep++;
                        if (ghostPathStep < ghostPath.Count)
                        {
                            StartNextCalmEdge();
                        }
                        else
                        {
                            ghostPath.Clear();
                            ghostStayTimer = NextDouble(Settings.GhostStayMinSec, Settings.GhostStayMaxSec);
                        }
                    }
                }
                else
                {
                    GhostX = Spots[CurrentSpotId].X;
                    GhostY = Spots[CurrentSpotId].Y + 1.15;
                    ghostStayTimer -= dt;
                    if (ghostStayTimer <= 0)
                        ChooseNextCalmPath();
                }
                break;
            }

            case VillaGhostPhase.Fleeing:
            {
                RecordSign();
                var dst = Spots[fleeTargetSpotId];
                double tx = dst.X;
                double ty = dst.Y + 1.15;
                double dx = tx - GhostX;
                double dy = ty - GhostY;
                double d = Math.Sqrt(dx * dx + dy * dy);
                if (d <= Settings.GhostFleeSpeed * dt + 0.25)
                {
                    CurrentSpotId = fleeTargetSpotId;
                    GhostX = tx;
                    GhostY = ty;
                    fleeTargetSpotId = -1;
                    ghostPath.Clear();

                    if (dst.HasTrap)
                    {
                        // SNAP! Enter tug-of-war catch!
                        dst.HasTrap = false;
                        LastCatchTrapSpotId = dst.Id;
                        TrapSnapCount++;
                        GhostPhase = VillaGhostPhase.TrappedTugOfWar;
                        TugProgressSec = 0.0;
                        TugBeamLostTimer = 0.0;
                        TugEngaged = GhostInBeam;
                        TugArrivalTimer = 5.0; // seconds for player to bring beam onto snapped trap
                        TugLungeState = 0;
                        TugLungeDir = NextInt(2) == 0 ? -1 : 1;
                        tugLungeTimer = NextDouble(Settings.TugLungeIntervalMinSec, Settings.TugLungeIntervalMaxSec);
                        tugAnchorX = tx;
                        tugAnchorY = ty;
                        EventMask |= EventTrapSnap;
                        EmitSoundCue(VillaSignKind.GhostVisible, GhostX, GhostY);
                    }
                    else
                    {
                        // Wasted fright! Costs 1 flame and triggers 10 s hunt (unless in 20 s break).
                        WastedFrightCount++;
                        LoseFlame();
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
                else
                {
                    GhostX += (dx / d) * Settings.GhostFleeSpeed * dt;
                    GhostY += (dy / d) * Settings.GhostFleeSpeed * dt;
                    double floorY = GhostY > 4.0 ? Room.UpperFloorY : 0.0;
                    TryStampFootprint(GhostX, floorY, dx);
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
                    break;
                }

                // Target Player 1 (or Player 2 if active and closer & unprotected).
                var target = Player1;
                bool p1Safe = IsChildInLitLamp(Player1);
                bool p2Safe = !Player2Active || IsChildInLitLamp(Player2);
                if (Player2Active && !p2Safe && (p1Safe || Dist(GhostX, GhostY, Player2.X, Player2.Y) < Dist(GhostX, GhostY, Player1.X, Player1.Y)))
                    target = Player2;

                bool targetSafe = IsChildInLitLamp(target);
                double tx = target.X;
                double ty = target.Y + 0.9;
                if (targetSafe)
                {
                    // Hover menacingly outside the lit lamp's safe halo!
                    double dir = GhostX >= tx ? 1.0 : -1.0;
                    tx = Math.Clamp(tx + dir * (Settings.LampSafeRadius + 1.2), 1.0, Room.TotalWidth - 1.0);
                }

                double dx = tx - GhostX;
                double dy = ty - GhostY;
                double d = Math.Sqrt(dx * dx + dy * dy);
                if (d > 0.25)
                {
                    GhostX += (dx / d) * Settings.GhostHuntSpeed * dt;
                    GhostY += (dy / d) * Settings.GhostHuntSpeed * dt;
                }

                if (!targetSafe && hitInvulnTimer <= 0 && Dist(GhostX, GhostY, target.X, target.Y + 0.75) <= Settings.GhostRadius + 0.45)
                {
                    hitInvulnTimer = 1.5;
                    LoseFlame();
                    if (Outcome == VillaRoundOutcome.InProgress)
                    {
                        GhostPhase = VillaGhostPhase.Calm;
                        PostHuntBreakTimer = Settings.GhostPostHuntBreakSec;
                        CurrentSpotId = FindNearestSpotId(GhostX, GhostY);
                        ghostStayTimer = NextDouble(Settings.GhostStayMinSec * 0.5, Settings.GhostStayMaxSec * 0.7);
                    }
                }
                break;
            }

            case VillaGhostPhase.TrappedTugOfWar:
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
                        GhostX = tugAnchorX + Math.Sin(Time * 16.0) * 0.22;
                        GhostY = tugAnchorY + Math.Cos(Time * 13.0) * 0.14;
                        if (TugArrivalTimer <= 0)
                        {
                            BreakFreeFromTug();
                        }
                        break;
                    }
                }

                // Lunge cycle: every 1.8..3.0 s lean for 0.6 s, then lunge for 0.75 s!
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
                        EventMask |= EventTugLean;
                    }
                }
                else if (TugLungeState == 1)
                {
                    // 0.6 s telegraph lean to TugLungeDir!
                    double leanX = tugAnchorX + TugLungeDir * 0.75;
                    GhostX = MoveToward(GhostX, leanX, dt * 4.0);
                    GhostY = MoveToward(GhostY, tugAnchorY + 0.18, dt * 3.0);
                    if (tugLungeTimer <= 0)
                    {
                        TugLungeState = 2;
                        tugLungeTimer = Settings.TugLungeSec;
                    }
                }
                else
                {
                    // Lunge! Walking against TugLungeDir halves pull and speeds up catch!
                    bool countering = (p1In.MoveX * TugLungeDir) < -0.2;
                    double shift = countering ? Settings.TugLungeShiftUnits * 0.55 : Settings.TugLungeShiftUnits;
                    double lungeX = Math.Clamp(tugAnchorX + TugLungeDir * shift, 1.0, Room.TotalWidth - 1.0);
                    GhostX = MoveToward(GhostX, lungeX, dt * 8.5);
                    GhostY = MoveToward(GhostY, tugAnchorY + Math.Sin(Time * 18.0) * 0.25, dt * 5.0);

                    // Subtle tug force on Lighter (halved when countering).
                    double pull = (countering ? 0.35 : 1.0) * Settings.TugPullStrength * TugLungeDir * dt;
                    Player1.X = Math.Clamp(Player1.X + pull, Room.WallThickness + 0.5, Room.TotalWidth - Room.WallThickness - 0.5);

                    if (tugLungeTimer <= 0)
                    {
                        TugLungeState = 0;
                        tugLungeTimer = NextDouble(Settings.TugLungeIntervalMinSec, Settings.TugLungeIntervalMaxSec);
                    }
                }

                // Re-check beam after ghost shift.
                GhostInBeam = IsPointInNarrowBeam(GhostX, GhostY, Settings.GhostRadius + 0.55);
                if (GhostInBeam)
                {
                    TugBeamLostTimer = 0.0;
                    bool countering = TugLungeState == 2 && (p1In.MoveX * TugLungeDir) < -0.2;
                    TugProgressSec += dt * (countering ? Settings.TugCounterBonus : 1.0);
                    if (TugProgressSec >= Settings.TugDurationSec)
                    {
                        GhostPhase = VillaGhostPhase.Caught;
                        Outcome = VillaRoundOutcome.Won;
                        EventMask |= EventGhostCaught;
                    }
                }
                else
                {
                    TugBeamLostTimer += dt;
                    if (TugBeamLostTimer >= Settings.TugBeamGraceSec)
                    {
                        BreakFreeFromTug();
                    }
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
            TugEngaged = false;
            TugLungeState = 0;
            ghostStayTimer = NextDouble(Settings.GhostStayMinSec * 0.5, Settings.GhostStayMaxSec * 0.8);
            ChooseNextCalmPath();
        }
    }

    private void LoseFlame()
    {
        Flames = Math.Max(0, Flames - 1);
        EventMask |= EventFlameLost;
        if (Flames <= 0)
        {
            GhostPhase = VillaGhostPhase.Lost;
            Outcome = VillaRoundOutcome.Lost;
        }
    }

    private void TriggerFright()
    {
        FrightCount++;
        FrightCooldown = Settings.GhostFrightCooldownSec;
        GhostRevealFlashTimer = 1.2;
        EventMask |= EventGhostFright;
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

            double edgeX = n.X - anchor.X;
            double edgeY = n.Y - anchor.Y;
            double dot = edgeX * awayX + edgeY * awayY;
            if (dot > 0.1) unblockedAway.Add(nid);
        }

        if (unblockedAway.Count > 0)
        {
            fleeTargetSpotId = unblockedAway[NextInt(unblockedAway.Count)];
        }
        else if (unblocked.Count > 0)
        {
            fleeTargetSpotId = unblocked[NextInt(unblocked.Count)];
        }
        else
        {
            // Completely boxed in by both children: pick neighbor farthest from Lighter.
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

    private bool IsNeighborBlockedByChild(VillaSpotState from, VillaSpotState to, VillaChildState c)
    {
        // 1. Child standing at or right next to destination spot blocks it!
        if (Math.Abs(c.Y - to.Y) < 2.2 && Math.Abs(c.X - to.X) <= Settings.ChildBlockRadius)
            return true;

        // 2. Same-floor corridor: ghost NEVER flees past a child standing between from and to!
        if (from.Floor == to.Floor && Math.Abs(c.Y - from.Y) < 2.2)
        {
            double minX = Math.Min(from.X, to.X) - 1.5;
            double maxX = Math.Max(from.X, to.X) + 1.5;
            if (c.X >= minX && c.X <= maxX)
            {
                // Make sure child is actually on the side of 'to' relative to 'from' (not behind 'from').
                double dirTo = Math.Sign(to.X - from.X);
                if ((c.X - from.X) * dirTo > -1.0)
                    return true;
            }
        }

        return false;
    }

    private void ChooseNextCalmPath()
    {
        // Try picking one of the other favourite spots reachable without entering any trapped spot.
        var candidates = FavoriteSpotIds.Where(id => id != CurrentSpotId && !Spots[id].HasTrap).ToList();
        if (candidates.Count == 0)
        {
            ghostStayTimer = NextDouble(4.0, 8.0);
            return;
        }

        // Shuffle attempts so ghost visits all favourites naturally.
        for (int tries = 0; tries < candidates.Count; tries++)
        {
            int idx = NextInt(candidates.Count);
            int target = candidates[idx];
            candidates.RemoveAt(idx);

            var path = FindCalmSpotPath(CurrentSpotId, target);
            if (path.Count > 0)
            {
                ghostPath.Clear();
                ghostPath.AddRange(path);
                ghostPathStep = 0;
                StartNextCalmEdge();
                return;
            }
        }

        ghostStayTimer = NextDouble(4.0, 8.0);
    }

    private void StartNextCalmEdge()
    {
        int nextId = ghostPath[ghostPathStep];
        ghostEdgeStartX = GhostX;
        ghostEdgeStartY = GhostY;
        ghostEdgeEndX = Spots[nextId].X;
        ghostEdgeEndY = Spots[nextId].Y + 1.15;
        ghostEdgeProgress = 0.0;
    }

    private List<int> FindCalmSpotPath(int startId, int goalId)
    {
        var prev = new int[Spots.Length];
        Array.Fill(prev, -1);
        var q = new Queue<int>();
        prev[startId] = startId;
        q.Enqueue(startId);

        while (q.Count > 0)
        {
            int cur = q.Dequeue();
            if (cur == goalId) break;
            foreach (int nb in Spots[cur].Neighbors)
            {
                if (prev[nb] != -1) continue;
                if (Spots[nb].HasTrap) continue; // Calm ghost avoids traps!
                prev[nb] = cur;
                q.Enqueue(nb);
            }
        }

        var path = new List<int>();
        if (prev[goalId] == -1) return path;
        int n = goalId;
        while (n != startId)
        {
            path.Add(n);
            n = prev[n];
        }
        path.Reverse();
        return path;
    }

    private void TriggerDisturbance()
    {
        // Blow out nearest lit lamp if any is lit; otherwise slam nearest room doorway!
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
            EventMask |= EventLampBlowout;
        }
        else
        {
            double d1 = Math.Abs(GhostX - Room.RoomWidth);
            double d2 = Math.Abs(GhostX - Room.RoomWidth * 2.0);
            DoorSlamX = d1 <= d2 ? Room.RoomWidth : Room.RoomWidth * 2.0;
            DoorSlamTimer = 1.0;
            EmitSoundCue(VillaSignKind.DoorSlam, DoorSlamX, GhostY);
            EventMask |= EventDoorSlam;
        }
    }

    /// <summary>Builds a read-only frame snapshot for VillaSoundEngine (zero gameplay or RNG change).</summary>
    public VillaSoundFrameState BuildSoundFrameState()
    {
        var evs = new List<VillaAudioEvent>();
        if ((EventMask & EventGhostSound) != 0) evs.Add(new VillaAudioEvent(VillaV2Simulation.EventGhostSound, GhostX, GhostY));
        if ((EventMask & EventLampLit) != 0) evs.Add(new VillaAudioEvent(VillaV2Simulation.EventLampLit, Player1.X, Player1.Y + 1.5));
        if ((EventMask & EventLampBlowout) != 0) evs.Add(new VillaAudioEvent(VillaV2Simulation.EventLampBlowout, GhostX, GhostY));
        if ((EventMask & EventDoorSlam) != 0) evs.Add(new VillaAudioEvent(VillaV2Simulation.EventDoorSlam, DoorSlamX, GhostY));
        if ((EventMask & EventTrapSet) != 0) evs.Add(new VillaAudioEvent(VillaV2Simulation.EventTrapSet, Player1.X, Player1.Y));
        if ((EventMask & EventTrapPickup) != 0) evs.Add(new VillaAudioEvent(VillaV2Simulation.EventTrapPickup, Player1.X, Player1.Y));
        if ((EventMask & EventGhostFright) != 0) evs.Add(new VillaAudioEvent(VillaV2Simulation.EventGhostFright, GhostX, GhostY));
        if ((EventMask & EventTrapSnap) != 0) evs.Add(new VillaAudioEvent(VillaV2Simulation.EventTrapSnap, GhostX, GhostY));
        if ((EventMask & EventFlameLost) != 0) evs.Add(new VillaAudioEvent(VillaV2Simulation.EventFlameLost, Player1.X, Player1.Y));
        if ((EventMask & EventGhostCaught) != 0) evs.Add(new VillaAudioEvent(VillaV2Simulation.EventGhostCaught, GhostX, GhostY));
        if ((EventMask & EventPartnerPuff) != 0) evs.Add(new VillaAudioEvent(VillaV2Simulation.EventPartnerPuff, PartnerPuffX, PartnerPuffY));
        if ((EventMask & EventLeverPull) != 0) evs.Add(new VillaAudioEvent(VillaV2Simulation.EventLeverPull, Room.Chamber.LeverX, Room.Chamber.LeverY));
        if ((EventMask & EventGateBolt) != 0) evs.Add(new VillaAudioEvent(VillaV2Simulation.EventGateBolt, Room.Chamber.BoltX, Room.Chamber.BoltY));
        if ((EventMask & EventTugLean) != 0) evs.Add(new VillaAudioEvent(VillaV2Simulation.EventTugLean, GhostX, GhostY, 0, TugLungeDir));

        int roomIdx = Math.Clamp((int)(Player1.X / Room.RoomWidth), 0, Room.RoomCount - 1);
        bool p1Moving = Math.Abs(Player1.X - PrevP1X) > 0.015;
        bool p2Moving = Math.Abs(Player2.X - PrevP2X) > 0.015;
        double trapX = SettingTrapSpotId >= 0 ? Spots[SettingTrapSpotId].X : Player1.X;
        double trapY = SettingTrapSpotId >= 0 ? Spots[SettingTrapSpotId].Y : Player1.Y;
        bool ghostMovingCalm = GhostPhase == VillaGhostPhase.Calm && ghostPath.Count > 0 && ghostPathStep < ghostPath.Count;

        return new VillaSoundFrameState(
            Time: Time,
            Dt: Settings.FixedDt,
            ListenerLayer: 0,
            ListenerX: Player1.X,
            ListenerY: Player1.Y,
            ListenerRoomIndex: roomIdx,
            ListenerMoving: p1Moving,
            ListenerOnStair: false,
            ListenerStairDir: 0.0,
            ListenerGrounded: Player1.Grounded,
            PartnerLayer: 0,
            PartnerX: Player2.X,
            PartnerY: Player2.Y,
            PartnerMoving: p2Moving,
            PartnerOnStair: false,
            PartnerStairDir: 0.0,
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
            GhostIsMovingCalm: ghostMovingCalm,
            GhostX: GhostX,
            GhostY: GhostY,
            TugLungeDir: TugLungeDir,
            IsMuffledFn: (_, _, ly, _, _, sy) => Math.Abs(sy - ly) >= 3.5,
            TickEvents: evs);
    }

    private void EmitSoundCue(VillaSignKind kind, double wx, double wy)
    {
        double pan = Math.Clamp((wx - Player1.X) / 28.0, -1.0, 1.0);
        double d = Dist(Player1.X, Player1.Y + 0.9, wx, wy);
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
        // Thermometer (Child 1): distance in 4 steps, NO direction!
        double dx = GhostX - Player1.X;
        double dy = (GhostY - (Player1.Y + 0.9)) * Settings.ThermoFloorPenalty;
        double effDist = Math.Sqrt(dx * dx + dy * dy);
        ThermometerStep = effDist <= Settings.ThermoStep3MaxDist ? 3
                        : effDist <= Settings.ThermoStep2MaxDist ? 2
                        : effDist <= Settings.ThermoStep1MaxDist ? 1
                        : 0;

        // Ear Trumpet (Child 2): direction ONLY after standing still for 1 second!
        if (!EarReady)
        {
            EarReading = EarDirection.None;
            return;
        }
        double edx = GhostX - Player2.X;
        double edy = GhostY - (Player2.Y + 0.9);
        double ed = Math.Sqrt(edx * edx + edy * edy);
        if (ed <= 4.5)
        {
            EarReading = EarDirection.Here;
            return;
        }
        int sx = Math.Abs(edx) > 4.2 ? Math.Sign(edx) : 0;
        int sy = Math.Abs(edy) > 2.6 ? Math.Sign(edy) : 0;
        EarReading = (sx, sy) switch
        {
            (0, > 0) => EarDirection.Up,
            (0, < 0) => EarDirection.Down,
            (> 0, 0) => EarDirection.Right,
            (< 0, 0) => EarDirection.Left,
            (> 0, > 0) => EarDirection.UpRight,
            (< 0, > 0) => EarDirection.UpLeft,
            (> 0, < 0) => EarDirection.DownRight,
            (< 0, < 0) => EarDirection.DownLeft,
            _ => EarDirection.Here
        };
    }

    public bool IsChildInLitLamp(VillaChildState c)
    {
        foreach (var l in Lamps)
        {
            if (!l.Lit) continue;
            if (Math.Abs(c.Y - (l.Floor == 0 ? 0.0 : Room.UpperFloorY)) < 2.2 &&
                Math.Abs(c.X - l.X) <= Settings.LampSafeRadius)
                return true;
        }
        return false;
    }

    public bool IsPointLitByAnyLight(double px, double py)
    {
        foreach (var l in Lamps)
        {
            if (l.Lit && Dist(px, py, l.X, l.Y) <= Settings.LampSafeRadius + 1.2)
                return true;
        }
        if (Dist(px, py, Player1.X, Player1.Y + 0.9) <= (Player1.BeamHeld ? Settings.BeamFocusAuraRadius + 1.2 : Settings.WideGlowRadius))
            return true;
        return IsPointInNarrowBeam(px, py, 0.5);
    }

    public bool IsPointInNarrowBeam(double px, double py, double padRadius)
    {
        if (!Player1.BeamHeld) return false;
        double ox = Player1.X;
        double oy = Player1.Y + Settings.PlayerHeight * 0.65;
        double dx = px - ox;
        double dy = py - oy;
        double d = Math.Sqrt(dx * dx + dy * dy);
        if (d > Settings.BeamRange + padRadius) return false;
        if (d > Settings.BeamFocusAuraRadius + padRadius)
        {
            double ang = Math.Atan2(dy, dx);
            double diff = Math.Abs(WrapAngle(ang - Player1.AimAngleRad));
            double half = Settings.BeamHalfAngleRad + Math.Atan2(padRadius, Math.Max(0.5, d));
            if (diff > half) return false;
        }

        // Ray-segment occlusion check against floor slabs & doorway lintels.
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

    public void RecomputeVisibility()
    {
        double ox = Player1.X;
        double oy = Player1.Y + Settings.PlayerHeight * 0.65;
        double range = Player1.BeamHeld ? Settings.BeamRange : Settings.WideGlowRadius;
        double half = Player1.BeamHeld ? Settings.BeamHalfAngleRad : Math.PI;
        double aura = Player1.BeamHeld ? Settings.BeamFocusAuraRadius : Settings.WideGlowRadius;
        var fwd = new Vector2d(Math.Cos(Player1.AimAngleRad), Math.Sin(Player1.AimAngleRad));

        // Clamp nearby occluders horizontally to [ox - range, ox + range] so VisibilityPolygon2d
        // always casts rays to the exact corridor endpoints (full 15-unit beam reach!).
        var nearby = new List<Polygon2d>();
        double minX = Math.Max(0.0, ox - range);
        double maxX = Math.Min(Room.TotalWidth, ox + range);
        foreach (var occ in lightOccluders)
        {
            var b = occ.Bounds;
            if (b.Max.x <= minX || b.Min.x >= maxX) continue;
            double cx0 = Math.Max(b.Min.x, minX);
            double cx1 = Math.Min(b.Max.x, maxX);
            if (cx1 - cx0 > 0.05)
                nearby.Add(MakeRect(cx0, b.Min.y, cx1, b.Max.y));
        }
        // Include ground floor & ceiling within range so rays terminate cleanly at room bounds.
        nearby.Add(MakeRect(minX, -0.6, maxX, 0.0));
        nearby.Add(MakeRect(minX, Room.Height - Room.WallThickness, maxX, Room.Height));
        if (!GateOpen)
        {
            var ch = Room.Chamber;
            if (ch.GateX >= minX && ch.GateX <= maxX)
                nearby.Add(MakeRect(ch.GateX, ch.GateY, ch.GateX + ch.GateW, ch.GateY + ch.GateH));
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
        else
        {
            CurrentVisibility = new Polygon2d();
        }
    }

    /// <summary>Builds a strict instrument-only sensor view (ZERO hidden ghost coordinates leaked).</summary>
    public VillaSensorView GetSensorView()
    {
        bool ghostVisible = GhostPhase is VillaGhostPhase.Fleeing or VillaGhostPhase.Hunting or VillaGhostPhase.TrappedTugOfWar or VillaGhostPhase.Caught
                            || GhostRevealFlashTimer > 0;
        var trapped = Spots.Where(s => s.HasTrap).Select(s => s.Id).ToArray();
        var litLamps = Lamps.Where(l => l.Lit).Select(l => l.Id).ToArray();
        var litPrints = Footprints.Where(fp => IsPointLitByAnyLight(fp.X, fp.Y)).ToArray();

        return new VillaSensorView(
            Time: Time,
            Outcome: Outcome,
            Flames: Flames,
            TrapsCarried: TrapsCarried,
            PlayerX: Player1.X,
            PlayerY: Player1.Y,
            PartnerX: Player2.X,
            PartnerY: Player2.Y,
            PartnerWaiting: PartnerWaiting,
            IsSettingTrap: SettingTrapSpotId >= 0,
            TrapSetProgress: SettingTrapSpotId >= 0 ? Math.Clamp(SettingTrapTimer / Settings.TrapSetSec, 0.0, 1.0) : 0.0,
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
            TrappedSpotIds: trapped,
            LitLampIds: litLamps,
            LitFootprints: litPrints);
    }

    /// <summary>Short single-line goal prompt displayed at the top of the screen.</summary>
    public string GetGoalLine()
    {
        if (Outcome == VillaRoundOutcome.Won)
            return "Ghost caught! Press R for a new round.";
        if (Outcome == VillaRoundOutcome.Lost)
            return "No lantern flames left. Press R to try again.";
        if (GhostPhase == VillaGhostPhase.TrappedTugOfWar)
            return TugEngaged
                ? "Hold LMB on the ghost! Walk against its lunge."
                : "Trap snapped! Run over and hold LMB on the trapped ghost!";
        if (GhostPhase == VillaGhostPhase.Hunting)
            return Lamps.Any(l => l.Lit)
                ? "Ghost is hunting! Run into a lit lamp!"
                : "Ghost is hunting! Light a lamp with E for safety!";
        if (SettingTrapSpotId >= 0)
            return "Setting trap... hold still (2 s).";

        var ch = Room.Chamber;
        if (!GateBoltedOpen && Player1.Y >= ch.FloorY - 0.6 && Player1.X >= ch.FloorX - 1.0)
        {
            if (!GateOpen)
                return Player2Active
                    ? "P2: hook the lever below (Enter). P1: pass through and bolt (E)."
                    : "Press E at the gate — your partner will pull the lever.";
            return "Go through the open gate and press E to bolt it open.";
        }
        if (GateBoltedOpen && !ChamberTrapTaken && Player1.Y >= ch.FloorY - 0.6 && Player1.X >= ch.GateX)
            return "Press E to pick up the second trap.";

        bool anyTrapSet = Spots.Any(s => s.HasTrap);
        if (anyTrapSet)
            return "Approach the ghost from the other side and hold LMB to drive it into your trap.";
        if (Player1.InstrumentHeld && ThermometerStep >= 2)
            return "Ghost is close! Set a trap on an escape spot (E), or park partner (Q).";
        return "Explore, hold RMB (Thermometer) + watch partner's arrow, then trap an exit (E).";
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

    public double ComputeDeterminismHash()
    {
        double h = Player1.X * 13.0 + Player1.Y * 17.0 + Player2.X * 19.0 + Player2.Y * 23.0 +
                   GhostX * 29.0 + GhostY * 31.0 + (int)GhostPhase * 37.0 + Flames * 41.0 +
                   TrapsCarried * 43.0 + TugProgressSec * 47.0;
        for (int i = 0; i < Spots.Length; i++) if (Spots[i].HasTrap) h += (i + 1) * 53.0;
        for (int i = 0; i < Lamps.Length; i++) if (Lamps[i].Lit) h += (i + 1) * 59.0;
        return h;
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
