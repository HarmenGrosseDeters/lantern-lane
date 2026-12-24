using g3;
using LanternLane.Vigil.Core.Duel;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// How the hunter moves from picture to picture: the pose of the move, the turning, the two feet and the hips over them. It holds no
/// Godot types, so the tests drive it beside the rules; <see cref="Hunter3D"/> only draws what it says.
/// </summary>
public sealed class HunterMotion
{
    private readonly HunterMoves moves = new();
    private Vector2d pos, vel;
    private double heading, lean, sink, look, lookWanted = double.NaN, tired;
    private HunterAct act = new(HunterState.Free, 0, 1, 0, 0, 0, 0);
    private Vector2d? aimed;
    private bool fell, strode;
    // 1 while nothing is under way: the arms hang and the weight rests on one leg
    private double relax = 1;

    private Striding? striding;
    private Striding.Sway sway;
    // the hips turned towards where the legs go, while the shoulders stay on the enemy
    private double travel;

    public Gait Gait { get; }
    /// <summary>Walking and running go by recordings when there are any.</summary>
    public bool Recorded => striding != null;
    public HunterPose Pose => moves.Pose;
    public HunterState State => act.State;
    /// <summary>The turn of the head beyond that of the shoulders.</summary>
    public double Look => look;

    public HunterMotion(Vector2d at, (Recorded Walk, Recorded Run)? recordings = null)
    {
        if (recordings is { } r) striding = new Striding(r.Walk, r.Run, HunterRig.Bones);
        pos = at;
        Gait = new Gait(at, 0, 0.13);
    }

    // the body rises between two steps
    public double Bob => strode ? sway.Bob : vel.Length > 0.45 ? 0.04 * Math.Abs(Math.Sin(Gait.Phase * Math.PI * 2)) : 0;

    public HunterRig Rig => strode
        ? new(pos, heading, Leaning(Pose with { Hips = Pose.Hips + sway.Hips + travel, Twist = Pose.Twist + sway.Shoulders, LeanForward = Pose.LeanForward + sway.Lean }),
            lean, sink + dip, Bob, sway.Aside, sway.RightArm, relax)
        : new(pos, heading, Leaning(Pose with { Hips = Pose.Hips + travel }), lean, sink + dip, Bob, 0.035 * relax * (1 - Math.Min(1, vel.Length)), 0, relax);

    /// <summary>How far the shoulders are turned by the stride, which the head does not follow.</summary>
    public double Stride => strode ? sway.Shoulders : 0;
    /// <summary>How far forward the head tips in the stride, and the lantern arm swings.</summary>
    public double Nod => strode ? sway.Nod : 0;
    public double LanternArm => strode ? sway.LeftArm : 0;

    // the body is drawn into starts, stops and turns: it leans with the change of speed and overshoots a little
    private Vector2d was, push, tilt, tilting;
    // and the knees give when the speed changes at once: a stop, the end of a dodge, a blow taken
    private double dip, dipping;

    private void Lean(double dt)
    {
        if (dt <= 0) return;
        push += ((vel - was) * (1 / dt) - push) * (1 - Math.Exp(-12 * dt));
        dipping += 0.14 * (vel - was).Length + (-180 * dip - 19 * dipping) * dt;
        dip = Math.Clamp(dip + dipping * dt, -0.01, 0.07);
        was = vel;
        var want = act.State == HunterState.Free ? push * 0.014 : Vector2d.Zero;
        if (want.Length > 0.24) want *= 0.24 / want.Length;
        tilting += ((want - tilt) * 110 - tilting * 13) * dt;
        tilt += tilting * dt;
    }

    private HunterPose Leaning(HunterPose p)
    {
        Vector2d f = new(Math.Cos(heading), Math.Sin(heading)), r = new(f.y, -f.x);
        return p with { LeanForward = p.LeanForward + tilt.Dot(f), LeanRight = p.LeanRight + tilt.Dot(r) };
    }

    public Vector3d Foot(int i)
    {
        var f = Gait[i];
        return new Vector3d(f.At.x, f.At.y, HunterRig.Ankle + f.Lift);
    }

    public Vector3d Blade => Rig.Blade(aimed);

    /// <summary>What the rules say happens now.</summary>
    public void Act(DuelSimulation s)
    {
        act = HunterAct.Of(s);
        aimed = HunterMoves.Aimed(s);
        tired = Math.Clamp((0.6 - s.Hp / DuelSimulation.FullHp) / 0.5, 0, 1);
        // the head goes to whoever is nearest and awake
        DuelGhost? near = null;
        foreach (var g in s.Ghosts)
            if (g.Alive && !g.Asleep && (near == null || (g.Position - s.Hunter).LengthSquared < (near.Position - s.Hunter).LengthSquared)) near = g;
        lookWanted = double.NaN;
        if (near != null && (near.Position - s.Hunter).Length < 7)
        {
            var to = near.Position - s.Hunter;
            lookWanted = Math.Atan2(to.y, to.x);
        }
    }

    public void Step(double dt, Vector2d position, Vector2d velocity, Vector2d aim)
    {
        pos = position;
        vel = velocity;
        Lean(dt);
        moves.Step(dt, act, tired);
        relax += ((act.State == HunterState.Free ? 1 : 0) - relax) * (1 - Math.Exp(-12 * dt));
        // a blow is committed to its aim, so the body is there at once
        bool striking = act.State is HunterState.Strike or HunterState.Cut;
        double turn = Math.IEEERemainder(Math.Atan2(aim.y, aim.x) - heading, Math.PI * 2);
        heading += turn * (1 - Math.Exp(-(striking ? 45 : 14) * dt));
        lean += (Math.Min(0.10, vel.Length * 0.022) - lean) * (1 - Math.Exp(-8 * dt));

        Span<Vector2d> home = stackalloc Vector2d[2];
        HunterRig.Stance(act.State, home);
        // the feet go by where the hips are, which a blow throws forward
        // without the sway of the stride: the recording's feet bring their own
        var unswayed = Rig with { Aside = 0 };
        var hips = (unswayed.Hip(0) + unswayed.Hip(1)).xy * 0.5;
        bool air = act.State == HunterState.Drop;
        if (fell && !air) Gait.Plant();
        fell = air;
        // falling, the feet are drawn up under the body and reach down again for the floor
        strode = striding != null && act.State == HunterState.Free && vel.Length > 0.6;
        if (strode) sway = striding!.Step(dt, hips, vel, heading, Gait);
        else striding?.Release();
        // most of the way there and never more than an eighth of a turn; it comes back as softly
        double turned = strode ? Math.Clamp(0.75 * striding!.Way, -0.8, 0.8) : 0;
        travel += (turned - travel) * (1 - Math.Exp(-10 * dt));
        if (!strode && act.State != HunterState.Down) Gait.Step(dt, hips, vel, heading, home, air || act.State == HunterState.Dodge, air ? 0.40 * Math.Sin(Math.PI * Math.Clamp(act.Time / 0.55, 0, 1)) : 0.11);
        // the hips come down at once as far as the legs need it, and go up again gently
        var rig = Rig;
        double need = 0;
        for (int i = 0; i < 2; i++) need = Math.Max(need, rig.Need(i, Foot(i)));
        // in a stride the recording says how high the body rides; a far foot stretches its shin a little instead of pulling it down
        if (strode) sink += (Math.Min(need, 0.05) - sink) * (1 - Math.Exp(-9 * dt));
        else sink = need > sink ? need : sink + (need - sink) * (1 - Math.Exp(-10 * dt));

        double to = double.IsNaN(lookWanted) || act.State == HunterState.Down ? 0 : Math.Clamp(Math.IEEERemainder(lookWanted - heading - Pose.Twist, Math.PI * 2), -0.9, 0.9);
        look += (to - look) * (1 - Math.Exp(-9 * dt));
    }
}
