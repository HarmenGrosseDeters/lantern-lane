using g3;
using g3.Clipper2;
using LanternLane.Vigil.Core.Geometry;

namespace LanternLane.Vigil.Core.Duel;

/// <summary>
/// The lantern. Lifted at the right moment its glare blinds whoever is about to strike, and that charges it. Opening it with a charge lets a flash out that dazzles everything it lights, and stone keeps
/// the flash off like any light. Kept closed it hides the hunter, who then walks slowly and unheard; opening it close to a ghost that is
/// still searching startles it, and the flash is strongest then. Afterwards the lantern burns low, and the lurker makes use of that.
/// </summary>
public sealed partial class DuelSimulation
{
    public const int FullCharge = 3;
    public const double BlinkTime = 0.25, FlashReach = 7, DazzleTime = 1.8, LowTime = 5, SneakSpeed = 2.4;
    /// <summary>A ghost is startled when the lantern was closed this long and it stands this near without knowing where the hunter is.</summary>
    public const double HiddenTime = 0.8, StartleReach = 3.4;

    /// <summary>One for each good glare, up to <see cref="FullCharge"/>. The fight begins with one, so that it can be seen what a charge is.</summary>
    public int Charge { get; private set; } = 1;
    /// <summary>For so long the lantern still burns low after a flash.</summary>
    public double Low { get; private set; }
    /// <summary>How long the lantern has been closed.</summary>
    public double ClosedFor { get; private set; }

    private void StepLantern(in DuelInput input)
    {
        Low = Math.Max(0, Low - Dt);
        bool opened = ShutterClosed && !input.ShutterHeld;
        if (input.ShutterHeld != ShutterClosed)
        {
            ShutterClosed = input.ShutterHeld;
            Tell(ShutterClosed ? DuelEventKind.ShutterClosed : DuelEventKind.ShutterOpened, Hunter);
        }
        // on the way down the hunter is above the wall under the ledge, which in the plan they pass through
        if (State != HunterState.Drop) Light = ComputeLight(!ShutterClosed && !Sunk);
        if (Glaring) Glare();
        if (ShutterClosed) ClosedFor += Dt;
        bool flash = input.Flash && !ShutterClosed && Charge >= FullCharge;
        if (!opened && !flash) return;
        double closed = ClosedFor;
        ClosedFor = 0;
        if (!Lost) LetOut(closed, flash);
    }

    /// <summary>A blinded ghost first throws an arm before its eyes, facing the light, and only then reels round.</summary>
    public const double CoverTime = 0.20;
    public const double GlareReach = 5.0, GlareAngle = 64;

    /// <summary>The lantern is lifted and its cone is bright.</summary>
    public bool Glaring => State == HunterState.Glare && StateTime <= GlareTime + 1e-9 && !ShutterClosed;
    /// <summary>The glare was for nothing: the flame has sunk and it is dark round the hunter for a moment.</summary>
    public bool Sunk => State == HunterState.Glare && !Glaring;

    /// <summary>The ground the glare lights: a cone from the lantern towards the mouse without what lies behind stone. What is drawn is what counts.</summary>
    public IReadOnlyList<GeneralPolygon2d> GlareCone()
    {
        if (Light.Seen == null) return Array.Empty<GeneralPolygon2d>();
        const int n = 16;
        double first = Angle(Aim) - GlareAngle * Math.PI / 360;
        var cone = new Polygon2d(new[] { Light.Eye - Aim * 0.1 });
        for (int i = 0; i <= n; i++)
        {
            double a = first + GlareAngle * Math.PI / 180 * i / n;
            cone.AppendVertex(Light.Eye + new Vector2d(Math.Cos(a), Math.Sin(a)) * GlareReach);
        }
        return Light.LitPart(cone);
    }

    /// <summary>Whoever is about to strike with light in its eyes breaks the blow off, however heavy it is.</summary>
    private void Glare()
    {
        IReadOnlyList<GeneralPolygon2d>? cone = null;
        bool any = false;
        foreach (var g in Ghosts)
        {
            if (!g.Alive || g.Asleep || g.Kind is GhostKind.BellRinger or GhostKind.Moth || g.HasHit && g.Mood == GhostMood.Attack || g.Attack == null) continue; // more light only draws a moth on
            if (!(g.Mood == GhostMood.Attack || g.Mood == GhostMood.Windup && g.Kind == GhostKind.Warden && (g.Carries || g.Timer >= g.Attack.Windup - GlareMoment))) continue;
            if (g.Faded || g.Attack.Shape == AttackShape.Throw && !g.Carries) continue; // too early, or the block is in the air already
            cone ??= GlareCone();
            if (!Covers(cone, g.Position, g.Radius * 0.5))
            {
                // the moment was right, the direction was not
                if (!astray && WouldTouch(g)) Tell(DuelEventKind.GlareAstray, g.Position, Light.IsDark(g.Position) ? 1 : 0);
                astray = true;
                continue;
            }
            if (Shields(g) || hooks?.PackLurkers == true && g.Kind == GhostKind.Lurker && g.Expects == Habit.Glare)
            {
                answer = Habit.Glare;
                Tell(DuelEventKind.Braced, g.Position);
                continue;
            }
            any = true;
            answer = Habit.Glare;
            g.HasHit = true;
            g.Velocity = (g.Position - Hunter).Normalized * 3.0;
            Tell(DuelEventKind.Glared, g.Position);
            ChargeLantern();
            if (g.Kind != GhostKind.Warden) continue;
            if (g.Mood == GhostMood.Windup) Attacks++;
            // whoever is blinded again and again holds a hand before its eyes: they glow amber beforehand
            bool braced = g.Firm || g.Expects == Habit.Glare;
            EndAttack(g);
            if (braced) Tell(DuelEventKind.Braced, g.Position);
            else
            {
                Open(g, CoverTime + OpenTime);
                g.ReelsFrom = Time + CoverTime;
            }
            g.Blinded = true;
        }
        if (!any) return;
        Pause = 0.09;
        Enter(HunterState.Free);
        Safe = Math.Max(Safe, 0.15);
    }

    private bool astray;

    private void LetOut(double closed, bool asked)
    {
        bool blink = asked || closed <= BlinkTime;
        var lit = Ghosts.Where(g => g.Alive && !g.Asleep && g.Kind != GhostKind.BellRinger && (g.Position - Hunter).Length < FlashReach && Light.IsLit(g.Position)).ToList();
        var startled = lit.Where(g => closed >= HiddenTime && g.Kind == GhostKind.Warden && g.Mood == GhostMood.Search && g.Seal == null &&
                                      (g.Position - Hunter).Length < StartleReach).ToList();
        // only somebody hard to read can frighten it. Otherwise hiding would be a free opening for whoever always does the same
        var unmoved = startled.Where(g => !g.Still && !Memory.Puzzled).ToList();
        startled = startled.Except(unmoved).ToList();
        // whoever opens a charged lantern with nobody before it keeps the charge, unless it was meant as a flash
        if (Charge >= FullCharge && (blink || lit.Count > 0))
        {
            Charge = 0;
            Low = LowTime;
            Tell(DuelEventKind.LanternFlash, Hunter, FlashReach);
            foreach (var g in lit) Dazzle(g, startled.Contains(g));
            return;
        }
        // closed for a moth, not for a flash
        bool meant = !fooled;
        fooled = false;
        if (blink && meant && Charge < FullCharge) { Tell(DuelEventKind.LanternEmpty, Hunter, Charge); return; }
        foreach (var g in unmoved) if (Time >= g.StartledUntil) Tell(DuelEventKind.Unmoved, g.Position);
        foreach (var g in startled)
        {
            if (Time < g.StartledUntil) continue;
            g.StartledUntil = Time + g.StartleRest;
            Tell(DuelEventKind.Startled, g.Position);
            Open(g);
        }
    }

    private void Dazzle(DuelGhost g, bool startled)
    {
        double time = DazzleTime * (startled ? 1.7 : 1);
        // even a heavy blow breaks off
        if (startled) Open(g); else Stun(g, time);
        g.Timer = -time;
        g.Dazzled = true;
        g.Expects = Habit.None;
        Tell(DuelEventKind.Dazzled, g.Position, time);
    }

    internal void LoseCharge() => Charge = Math.Max(0, Charge - 1);

    private void ChargeLantern()
    {
        if (Charge >= FullCharge) return;
        Charge++;
        Tell(DuelEventKind.LanternCharged, Hunter, Charge);
    }
}
