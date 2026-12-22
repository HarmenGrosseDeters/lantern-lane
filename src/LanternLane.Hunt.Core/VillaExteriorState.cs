using System;
using System.Collections.Generic;

namespace LanternLane.Hunt.Core;

/// <summary>
/// Deterministic exterior approach state in front of the nocturnal forest-sunken villa.
/// The ghost hunters start on the mossy brick forest path outside, sweep their lantern across
/// the ivy-draped stone facade and giant arched window, and open the arched front door (E or W)
/// to transition seamlessly into Room 1 of Villa Hunt v2.
/// </summary>
public sealed class VillaExteriorState
{
    public const double WorldWidth = 28.0;
    public const double WorldHeight = 15.75; // 16:9 matching 1920x1080
    public const double MinWalkX = 1.9;
    public const double MaxWalkX = 25.9;
    public const double DoorX = 16.8;               // u = 0.600 on 16:9 backdrop
    public const double DoorInteractHalfWidth = 2.0;
    public const double WindowCenterX = 12.66;      // u = 0.452 giant arched window
    public const double WindowCenterY = 3.7;
    public const double TransitionDurationSec = 0.55;

    private readonly VillaV2Settings settings;
    private readonly List<VillaAudioEvent> tickAudioEvents = new(4);
    private uint rngState;

    public double Time { get; private set; }
    public int Tick { get; private set; }

    public VillaV2ChildState Player1 { get; } = new();
    public VillaV2ChildState Player2 { get; } = new();
    public bool Player2Active { get; private set; }
    public bool PartnerWaiting { get; private set; }

    // Previous-tick positions for smooth 120/144 Hz interpolation
    public double PrevP1X { get; private set; }
    public double PrevP1Y { get; private set; }
    public double PrevP1Aim { get; private set; }
    public double PrevP2X { get; private set; }
    public double PrevP2Y { get; private set; }

    // Door & transition
    public bool NearDoor { get; private set; }
    public bool EnteringDoor { get; private set; }
    public double TransitionTimer { get; private set; }
    public double TransitionAlpha => Math.Clamp(TransitionTimer / TransitionDurationSec, 0.0, 1.0);
    public bool EnteredVilla { get; private set; }

    // Atmospheric ghostly wisp inside the giant arched window
    public double WindowWispOffsetX { get; private set; }
    public double WindowWispOffsetY { get; private set; }
    public double WindowWispAlpha { get; private set; }
    public double WindowWispSpookTimer { get; private set; }

    // Per-tick audio cues
    public bool TickDoorOpen { get; private set; }
    public bool TickDistantGhostSigh { get; private set; }

    private double nextSighTime;
    private double p1Coyote;
    private double p1JumpBuf;
    private double p2Coyote;
    private double p2JumpBuf;

    public VillaExteriorState(int seed = 4012, VillaV2Settings? settings = null)
    {
        this.settings = settings ?? VillaV2DataLoader.LoadSettings();
        Reset(seed);
    }

    public void Reset(int seed)
    {
        rngState = (uint)(seed * 747796405 + 2891336453);
        if (rngState == 0) rngState = 0x51A7F3C9u;

        Time = 0.0;
        Tick = 0;
        Player2Active = false;
        PartnerWaiting = false;
        NearDoor = false;
        EnteringDoor = false;
        TransitionTimer = 0.0;
        EnteredVilla = false;

        InitChild(Player1, 5.2, 1);
        InitChild(Player2, 3.3, 1);
        PrevP1X = Player1.X;
        PrevP1Y = Player1.Y;
        PrevP1Aim = Player1.AimAngleRad;
        PrevP2X = Player2.X;
        PrevP2Y = Player2.Y;

        WindowWispOffsetX = 0.0;
        WindowWispOffsetY = 0.0;
        WindowWispAlpha = 0.55;
        WindowWispSpookTimer = 0.0;

        p1Coyote = 0.0;
        p1JumpBuf = 0.0;
        p2Coyote = 0.0;
        p2JumpBuf = 0.0;
        nextSighTime = 2.6 + NextRand01() * 2.4;

        ClearTickEvents();
    }

    private static void InitChild(VillaV2ChildState c, double x, int facing)
    {
        c.Layer = 0;
        c.X = x;
        c.Y = 0.0;
        c.Vx = 0.0;
        c.Vy = 0.0;
        c.Facing = facing;
        c.Grounded = true;
        c.OnStairId = -1;
        c.AimAngleRad = facing >= 0 ? 0.14 : Math.PI - 0.14;
        c.BeamHeld = false;
        c.InstrumentHeld = false;
        c.StillTimer = 0.0;
        c.PortalCooldown = 0.0;
    }

    private void ClearTickEvents()
    {
        TickDoorOpen = false;
        TickDistantGhostSigh = false;
        tickAudioEvents.Clear();
    }

    private double NextRand01()
    {
        uint x = rngState;
        x ^= x << 13;
        x ^= x >> 17;
        x ^= x << 5;
        rngState = x;
        return (x & 0x00FFFFFFu) / 16777216.0;
    }

    public void StepFixed(in VillaV2FrameInput input)
    {
        double dt = settings.FixedDt;
        ClearTickEvents();

        PrevP1X = Player1.X;
        PrevP1Y = Player1.Y;
        PrevP1Aim = Player1.AimAngleRad;
        PrevP2X = Player2.X;
        PrevP2Y = Player2.Y;

        Time += dt;
        Tick++;

        if (EnteredVilla) return;

        // Detect Player 2 join
        var p2In = input.Player2;
        if (!Player2Active &&
            (input.Player2Active || Math.Abs(p2In.MoveX) > 0.1 || p2In.JumpPressed || p2In.UsePressed || p2In.UpPressed || p2In.HookPressed))
        {
            Player2Active = true;
            PartnerWaiting = false;
        }

        if (input.Player1.PartnerTogglePressed && !Player2Active)
            PartnerWaiting = !PartnerWaiting;

        if (EnteringDoor)
        {
            // Smoothly walk both children toward the threshold while fading into the villa
            Player1.Vx = Math.Clamp((DoorX - Player1.X) * 4.0, -3.5, 3.5);
            Player1.X = Math.Clamp(Player1.X + Player1.Vx * dt, MinWalkX, MaxWalkX);
            Player2.Vx = Math.Clamp((DoorX - 0.9 - Player2.X) * 4.0, -3.5, 3.5);
            Player2.X = Math.Clamp(Player2.X + Player2.Vx * dt, MinWalkX, MaxWalkX);
            TransitionTimer += dt;
            if (TransitionTimer >= TransitionDurationSec)
            {
                TransitionTimer = TransitionDurationSec;
                EnteredVilla = true;
            }
            UpdateWindowWisp(dt);
            return;
        }

        // Step Player 1
        StepChild(Player1, input.Player1, dt, ref p1Coyote, ref p1JumpBuf);

        // Step Player 2 (human or gentle partner follow)
        VillaV2PlayerInput effectiveP2 = Player2Active ? p2In : ComputePartnerInput();
        StepChild(Player2, effectiveP2, dt, ref p2Coyote, ref p2JumpBuf);

        // Check proximity to arched wooden front door
        bool p1AtDoor = Math.Abs(Player1.X - DoorX) <= DoorInteractHalfWidth && Player1.Y <= 1.2;
        bool p2AtDoor = Player2Active && Math.Abs(Player2.X - DoorX) <= DoorInteractHalfWidth && Player2.Y <= 1.2;
        NearDoor = p1AtDoor || p2AtDoor;

        bool p1Enter = p1AtDoor && (input.Player1.UsePressed || input.Player1.UpPressed);
        bool p2Enter = p2AtDoor && (p2In.UsePressed || p2In.UpPressed);
        if (p1Enter || p2Enter)
        {
            EnteringDoor = true;
            TransitionTimer = 0.0;
            TickDoorOpen = true;
            tickAudioEvents.Add(new VillaAudioEvent(VillaV2Simulation.EventDoorToggle, DoorX, 1.2, 0, 1));
        }

        // Occasional muffled ghostly sigh drifting from behind the giant arched window
        if (Time >= nextSighTime)
        {
            TickDistantGhostSigh = true;
            tickAudioEvents.Add(new VillaAudioEvent(VillaV2Simulation.EventGhostSound, WindowCenterX, WindowCenterY, 0, 0));
            nextSighTime = Time + 6.5 + NextRand01() * 4.5;
        }

        UpdateWindowWisp(dt);
    }

    private VillaV2PlayerInput ComputePartnerInput()
    {
        if (PartnerWaiting)
            return new VillaV2PlayerInput(InstrumentHeld: true);

        double desiredX = Player1.X - Player1.Facing * 1.9;
        desiredX = Math.Clamp(desiredX, MinWalkX, MaxWalkX);
        double dx = desiredX - Player2.X;
        double mv = Math.Abs(dx) > 0.45 ? Math.Sign(dx) : 0.0;
        return new VillaV2PlayerInput(MoveX: mv, InstrumentHeld: Math.Abs(mv) < 0.01);
    }

    private void StepChild(
        VillaV2ChildState c,
        in VillaV2PlayerInput inp,
        double dt,
        ref double coyote,
        ref double jumpBuf)
    {
        c.BeamHeld = inp.BeamHeld;
        c.InstrumentHeld = inp.InstrumentHeld;

        double maxSpd = inp.BeamHeld ? settings.FocusMoveSpeed : settings.MoveSpeed * 0.78;
        double targetVx = Math.Clamp(inp.MoveX, -1.0, 1.0) * maxSpd;
        double accel = c.Grounded ? settings.GroundAccel : settings.AirAccel;

        if (c.Vx < targetVx) c.Vx = Math.Min(targetVx, c.Vx + accel * dt);
        else if (c.Vx > targetVx) c.Vx = Math.Max(targetVx, c.Vx - accel * dt);

        if (Math.Abs(inp.MoveX) > 0.1)
            c.Facing = inp.MoveX > 0 ? 1 : -1;

        if (inp.HasAim)
        {
            double dx = inp.AimX - c.X;
            double dy = inp.AimY - (c.Y + 1.0);
            if (dx * dx + dy * dy > 0.01)
            {
                c.AimAngleRad = Math.Atan2(dy, dx);
                if (Math.Abs(inp.MoveX) < 0.1 && Math.Abs(dx) > 0.25)
                    c.Facing = dx >= 0 ? 1 : -1;
            }
        }
        else
        {
            c.AimAngleRad = c.Facing >= 0 ? 0.12 : Math.PI - 0.12;
        }

        if (c.Grounded) coyote = settings.CoyoteSec;
        else coyote = Math.Max(0.0, coyote - dt);

        if (inp.JumpPressed) jumpBuf = settings.JumpBufferSec;
        else jumpBuf = Math.Max(0.0, jumpBuf - dt);

        if (jumpBuf > 0.0 && coyote > 0.0)
        {
            c.Vy = settings.JumpSpeed * 0.78;
            c.Grounded = false;
            coyote = 0.0;
            jumpBuf = 0.0;
        }

        c.Vy = Math.Max(-settings.MaxFallSpeed, c.Vy - settings.Gravity * dt);

        double prevX = c.X;
        c.X = Math.Clamp(c.X + c.Vx * dt, MinWalkX, MaxWalkX);
        c.Y += c.Vy * dt;
        if (c.Y <= 0.0)
        {
            c.Y = 0.0;
            c.Vy = 0.0;
            c.Grounded = true;
        }

        if (c.Grounded && Math.Abs(c.X - prevX) > 1e-4)
            c.StillTimer = 0.0;
        else
            c.StillTimer += dt;
    }

    private void UpdateWindowWisp(double dt)
    {
        // Check if Player 1's focused narrow beam hits the giant arched mullioned window
        if (Player1.BeamHeld && WindowWispSpookTimer <= 0.0)
        {
            double ox = Player1.X;
            double oy = Player1.Y + 1.05;
            double wx = WindowCenterX + WindowWispOffsetX;
            double wy = WindowCenterY + WindowWispOffsetY;
            double dx = wx - ox;
            double dy = wy - oy;
            double dist = Math.Sqrt(dx * dx + dy * dy);
            if (dist <= settings.BeamRange)
            {
                double ang = Math.Atan2(dy, dx);
                double diff = Math.Abs(Math.Atan2(Math.Sin(ang - Player1.AimAngleRad), Math.Cos(ang - Player1.AimAngleRad)));
                if (diff <= settings.BeamHalfAngleRad * 1.15)
                {
                    WindowWispSpookTimer = 2.8;
                    if (!TickDistantGhostSigh)
                    {
                        TickDistantGhostSigh = true;
                        tickAudioEvents.Add(new VillaAudioEvent(VillaV2Simulation.EventGhostSound, WindowCenterX, WindowCenterY, 0, 0));
                    }
                }
            }
        }

        if (WindowWispSpookTimer > 0.0)
        {
            WindowWispSpookTimer = Math.Max(0.0, WindowWispSpookTimer - dt);
            WindowWispOffsetX += dt * 1.4;
            WindowWispAlpha = Math.Max(0.05, WindowWispAlpha - dt * 1.8);
        }
        else
        {
            WindowWispOffsetX = Math.Sin(Time * 0.65) * 0.72;
            WindowWispOffsetY = Math.Sin(Time * 1.15 + 0.6) * 0.32;
            double targetAlpha = 0.42 + 0.28 * Math.Sin(Time * 1.4);
            WindowWispAlpha += (targetAlpha - WindowWispAlpha) * Math.Min(1.0, dt * 2.5);
        }
    }

    /// <summary>
    /// Builds a VillaSoundFrameState compatible with the 32-voice VillaSoundEngine so the exterior
    /// forest uses the exact same CC0 wind ambience, muffled villa ghost sighs, footsteps, and door creak.
    /// </summary>
    public VillaSoundFrameState BuildSoundFrameState()
    {
        bool p1Moving = Player1.Grounded && Math.Abs(Player1.Vx) > 0.35;
        bool p2Moving = Player2.Grounded && Math.Abs(Player2.Vx) > 0.35;
        bool earReady = Player1.InstrumentHeld && Player2.StillTimer >= settings.EarTrumpetStillSec;
        int thermoStep = Player1.InstrumentHeld
            ? (Math.Abs(Player1.X - WindowCenterX) < 5.5 ? 2 : 1)
            : -1;

        return new VillaSoundFrameState(
            Time: Time,
            Dt: settings.FixedDt,
            ListenerLayer: 0,
            ListenerX: Player1.X,
            ListenerY: Player1.Y + 1.0,
            ListenerRoomIndex: 1, // Room 2 gentle wind ambience fits the nocturnal forest clearing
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
            ThermometerStep: thermoStep,
            EarReady: earReady,
            IsSettingTrap: false,
            TrapSetProgress: 0.0,
            SettingTrapX: 0.0,
            SettingTrapY: 0.0,
            GhostPhase: VillaGhostPhase.Calm,
            GhostIsMovingCalm: false,
            GhostX: WindowCenterX,
            GhostY: WindowCenterY,
            TugLungeDir: 0,
            IsMuffledFn: (_, _, _, _, sx, sy) => Math.Abs(sx - WindowCenterX) < 1.5 && sy > 2.0, // Ghost behind stone/glass is muffled; door & footsteps outside are clear
            TickEvents: tickAudioEvents);
    }
}
