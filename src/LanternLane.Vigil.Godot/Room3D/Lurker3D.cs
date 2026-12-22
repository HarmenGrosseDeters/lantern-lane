using Godot;
using g3;
using LanternLane.Vigil.Core.Duel;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// The one in the shadow: long thin limbs under a hunched back. In the dark only its eyes show. It folds up before it leaps, stretches
/// in the air and hides its face when the light has caught it.
/// </summary>
public sealed partial class Lurker3D : Node3D
{
    private readonly MeshBin flesh = new(), dark = new(), eyes = new();
    private readonly ArrayMesh fleshMesh = new(), darkMesh = new(), eyeMesh = new();
    private readonly ShaderMaterial spirit;

    /// <summary>The ghost turns thin where it would hide this point.</summary>
    public Vector3 SeenThrough { set => spirit.SetShaderParameter("seen_through", value); }

    private readonly Vector2d[] foot = new Vector2d[4], from = new Vector2d[4];
    private readonly double[] step = { 1, 1, 1, 1 };
    private double clock, heading, seen, high = 0.55, pull, fold, air;
    private Vector2d pos, vel;

    public Lurker3D(Material glow, DuelGhost g)
    {
        spirit = Stage.Shade("spirit");
        spirit.SetShaderParameter("deep", new Color(0.10f, 0.07f, 0.26f));
        spirit.SetShaderParameter("light", new Color(0.62f, 0.55f, 1.0f));
        foreach (var (m, mat) in new[] { (fleshMesh, (Material)spirit), (darkMesh, glow), (eyeMesh, glow) })
            AddChild(new MeshInstance3D { Mesh = m, MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        pos = g.Position;
        heading = g.Heading;
        for (int i = 0; i < 4; i++) foot[i] = Home(i);
    }

    private Vector2d Dir(double forward, double left) =>
        new(Math.Cos(heading) * forward - Math.Sin(heading) * left, Math.Sin(heading) * forward + Math.Cos(heading) * left);

    private Vector3d At(double forward, double left, double up)
    {
        var p = pos + Dir(forward, left);
        return new Vector3d(p.x, p.y, up);
    }

    private Vector2d Home(int i) => pos + Dir(i < 2 ? 0.52 : -0.34, i % 2 == 0 ? 0.40 : -0.40) + vel * 0.10;

    public void Step(double dt, DuelGhost g, bool lit)
    {
        clock += dt;
        vel = (g.Position - pos) / Math.Max(dt, 1e-9);
        if (vel.Length > 14) vel = vel.Normalized * 14;
        pos = g.Position;
        heading += Math.IEEERemainder(g.Heading - heading, Math.PI * 2) * (1 - Math.Exp(-16 * dt));
        double u = g.Mood == GhostMood.Windup ? g.Timer / g.Attack!.Windup : 0;
        double wantHigh = 0.55, wantPull = 0, wantFold = 0, wantAir = 0;
        switch (g.Mood)
        {
            case GhostMood.Windup: wantHigh = 0.55 - 0.32 * Math.Min(1, u * 1.6); wantPull = -0.32 * Math.Min(1, u * 1.4); break;
            case GhostMood.Attack: wantHigh = 0.60; wantPull = 0.34; wantAir = 1; break;
            case GhostMood.Exposed: case GhostMood.Stunned: wantHigh = 0.40; wantFold = 1; break;
        }
        double k = 1 - Math.Exp(-(g.Mood == GhostMood.Attack ? 40 : 12) * dt);
        high += (wantHigh - high) * k;
        pull += (wantPull - pull) * k;
        fold += (wantFold - fold) * (1 - Math.Exp(-14 * dt));
        air += (wantAir - air) * k;
        seen += ((lit || g.Seal != null ? 1 : 0.12) - seen) * (1 - Math.Exp(-9 * dt));
        spirit.SetShaderParameter("glow", (float)((g.Flash > 0 ? 2.6 : g.Mood is GhostMood.Exposed or GhostMood.Stunned ? 1.5 : 1.05) * Math.Max(0.3, seen)));

        // diagonal pairs of limbs step in turn
        for (int i = 0; i < 4; i++)
        {
            var home = Home(i);
            if (step[i] < 1) { step[i] = Math.Min(1, step[i] + dt * 9); foot[i] = from[i] + (home - from[i]) * step[i]; }
            else if ((foot[i] - home).Length > 0.30 && step[(i + 1) % 4] >= 1 && step[(i + 3) % 4] >= 1) { from[i] = foot[i]; step[i] = 0; }
        }
    }

    public void Draw(DuelGhost g)
    {
        flesh.Clear();
        dark.Clear();
        eyes.Clear();
        double shake = fold * 0.02 * Math.Sin(clock * 38), lift = air * 0.35 * Math.Sin(Math.PI * Math.Clamp(g.Attack != null ? g.Timer / g.Attack.Active : 1, 0, 1));
        var c = new Color(1, 1, 1, (float)Math.Clamp(seen, 0.10, 1));
        var hips = At(-0.34 + pull * 0.5, shake, high * 0.86 + lift);
        var back = At(-0.05 + pull, shake, high + 0.24 - 0.08 * air + lift);
        var chest = At(0.24 + pull, -shake, high + 0.10 + lift);
        var head = At(0.52 + pull * 1.1 - 0.22 * fold, -shake * 2, high + 0.10 - 0.26 * fold + lift);
        Hunter3D.Ring(flesh, hips, back, 0.10, 0.17, c, 8);
        Hunter3D.Ring(flesh, back, chest, 0.17, 0.15, c, 8);
        Hunter3D.Ring(flesh, chest, head, 0.12, 0.07, c, 8);
        // spines along the back
        for (int i = 0; i < 5; i++)
        {
            double t = i / 4.0;
            var p = t < 0.5 ? hips + (back - hips) * (t * 2) : back + (chest - back) * (t * 2 - 1);
            Hunter3D.Ring(flesh, p + new Vector3d(0, 0, 0.10), p + new Vector3d(0, 0, 0.30 - 0.10 * Math.Abs(t - 0.5)) + At(-0.12, 0, 0) - At(0, 0, 0), 0.045, 0.004, c, 5);
        }
        for (int i = 0; i < 4; i++)
        {
            bool front = i < 2;
            double s = i % 2 == 0 ? 1 : -1;
            var root = front ? chest + (At(0, 0.13 * s, 0.02) - At(0, 0, 0)) : hips + (At(0, 0.09 * s, 0) - At(0, 0, 0));
            var end = new Vector3d(foot[i].x, foot[i].y, 0.05 + (step[i] < 1 ? 0.16 * Math.Sin(step[i] * Math.PI) : 0));
            if (front)
            {
                end += (At(0.95 + pull, 0.22 * s, 0.55 + lift) - end) * air;
                end += (head + (At(0.12, 0.10 * s, 0.02) - At(0, 0, 0)) - end) * fold;
            }
            else end += (At(-0.95, 0.20 * s, 0.35 + lift) - end) * air;
            var knee = Hunter3D.Bend(root, end, 0.52, 0.56, root + (At(front ? 0.1 : -0.3, 0.9 * s, 1.1) - At(0, 0, 0)));
            Hunter3D.Ring(flesh, root, knee, 0.060, 0.035, c, 6);
            Hunter3D.Ring(flesh, knee, end, 0.040, 0.018, c, 6);
            for (int f = -1; f <= 1; f++)
                Hunter3D.Ring(flesh, end, end + (At(0.16, 0.07 * f, -0.03) - At(0, 0, 0)), 0.018, 0.002, c, 4);
        }
        var face = GhostFace.Frame(heading, 0.15, 0.35);
        Hunter3D.Ring(flesh, head - face(0.14, 0, 0), head + face(0.02, 0, 0), 0.10, 0.165, c, 9);
        Hunter3D.Ring(flesh, head + face(0.02, 0, 0), head + face(0.16, 0, -0.03), 0.165, 0.09, c, 9);
        double side = g.Expects switch { Habit.DodgeLeft => 1, Habit.DodgeRight => -1, _ => 0 };
        double blaze = g.Mood == GhostMood.Windup ? 1.6 + 2.2 * g.Timer / g.Attack!.Windup : 1.7;
        if (fold < 0.6) GhostFace.Draw(dark, eyes, head, 0.82, face, g.Expects != Habit.None ? GhostFace.Knowing : new Color(0.85f, 0.75f, 1f), side, 1 + air, blaze);
        flesh.Commit(fleshMesh);
        dark.Commit(darkMesh);
        eyes.Commit(eyeMesh);
    }
}
