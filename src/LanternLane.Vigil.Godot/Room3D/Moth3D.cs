using Godot;
using g3;
using LanternLane.Vigil.Core.Duel;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// The moth: as wide as an arm span, dusty pale wings with two dark spots and a skull on its back. It flutters round the light, raises its wings and
/// stands still before it dives into the lantern, and lies on the floor with its wings spread when the light has gone out before it.
/// </summary>
public sealed partial class Moth3D : Node3D
{
    private readonly MeshBin flesh = new(), dark = new(), eyes = new();
    private readonly ArrayMesh fleshMesh = new(), darkMesh = new(), eyeMesh = new();
    private readonly ShaderMaterial spirit;

    /// <summary>The ghost turns thin where it would hide this point.</summary>
    public Vector3 SeenThrough { set => spirit.SetShaderParameter("seen_through", value); }

    private Vector2d pos;
    private double clock, heading, seen, high = 1.35, wings, sweep, nod;

    // half a wing seen from above, as shares of its length: outwards and forwards
    private static readonly Vector2d[] fore = { new(0, 0.10), new(0.22, 0.30), new(0.55, 0.46), new(0.86, 0.50), new(1.0, 0.40), new(0.92, 0.18), new(0.84, 0.02), new(0.62, -0.08), new(0.34, -0.10), new(0, -0.08) };
    private static readonly Vector2d[] hind = { new(0, 0.02), new(0.40, 0.0), new(0.80, -0.10), new(0.98, -0.32), new(0.86, -0.58), new(0.66, -0.70), new(0.50, -0.62), new(0.36, -0.74), new(0.16, -0.50), new(0, -0.22) };

    public Moth3D(Material glow, DuelGhost g)
    {
        spirit = Stage.Shade("spirit");
        spirit.SetShaderParameter("deep", new Color(0.20f, 0.17f, 0.17f));
        spirit.SetShaderParameter("light", new Color(0.92f, 0.86f, 0.74f));
        foreach (var (m, mat) in new[] { (fleshMesh, (Material)spirit), (darkMesh, glow), (eyeMesh, glow) })
            AddChild(new MeshInstance3D { Mesh = m, MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        (pos, heading, clock) = (g.Position, g.Heading, g.Id * 1.7);
    }

    public void Step(double dt, DuelGhost g, bool lit)
    {
        clock += dt;
        pos = g.Position;
        heading += Math.IEEERemainder(g.Heading - heading, Math.PI * 2) * (1 - Math.Exp(-14 * dt));
        double u = g.Mood == GhostMood.Windup ? g.Timer / g.Attack!.Windup : 0;
        // height, how far the wings stand up, how far they lie back, how far the head points down
        var (h, w, s, n) = g.Mood switch
        {
            GhostMood.Windup => (1.45 + 0.25 * Math.Min(1, u * 1.5), 1.15 + 0.06 * Math.Sin(clock * 60), 0.0, 0.25),
            GhostMood.Attack => (1.05, 0.35, 0.75, 0.15),
            GhostMood.Stunned => (0.10, 0.06 + 0.10 * Math.Abs(Math.Sin(clock * 21)) * Math.Max(0, Math.Sin(clock * 2.3)), 0.05, 0.0),
            GhostMood.Recover => (0.95 + 0.10 * Math.Sin(clock * 7), 0.35 + 0.75 * Math.Sin(clock * 24), 0.1, -0.35),
            _ => (1.32 + 0.14 * Math.Sin(clock * 2.6) + 0.07 * Math.Sin(clock * 6.1), 0.28 + 0.80 * Math.Sin(clock * 17), 0.0, -0.20)
        };
        double k = 1 - Math.Exp(-(g.Mood is GhostMood.Attack or GhostMood.Stunned ? 16 : 9) * dt);
        high += (h - high) * k;
        sweep += (s - sweep) * k;
        nod += (n - nod) * k;
        wings += (w - wings) * (1 - Math.Exp(-40 * dt));
        seen += ((lit || g.Seal != null ? 1 : 0.22) - seen) * (1 - Math.Exp(-9 * dt));
        spirit.SetShaderParameter("glow", (float)((g.Flash > 0 ? 2.4 : g.Mood == GhostMood.Stunned ? 1.25 : 1.0) * Math.Max(0.35, seen)));
    }

    public void Draw(DuelGhost g)
    {
        flesh.Clear();
        dark.Clear();
        eyes.Clear();
        double ch = Math.Cos(heading), sh = Math.Sin(heading), cn = Math.Cos(nod), sn = Math.Sin(nod);
        // forwards, to its left, up
        Vector3d Way(double f, double l, double z)
        {
            double a = f * cn + z * sn, b = -f * sn + z * cn;
            return new Vector3d(ch * a - sh * l, sh * a + ch * l, b);
        }
        var middle = new Vector3d(pos.x, pos.y, high);
        float there = (float)Math.Clamp(seen, 0.16, 1);
        Color fur = new(0.62f, 0.54f, 0.48f, there), pale = new(1f, 0.96f, 0.88f, 0.94f * there), dust = new(0.74f, 0.66f, 0.58f, 0.92f * there), hem = new(0.34f, 0.28f, 0.28f, 0.96f * there);
        foreach (int side in new[] { -1, 1 })
        {
            Wing(fore, 0.66, 0.05, wings, sweep * 0.9, 0.62);
            Wing(hind, 0.46, -0.05, wings * 0.85 - 0.06, sweep * 0.5, 0.60);

            void Wing(Vector2d[] shape, double length, double root, double up, double back, double inner)
            {
                double cu = Math.Cos(up), su = Math.Sin(up), cb = Math.Cos(back), sb = Math.Sin(back);
                Vector3d On(Vector2d p, double lift = 0)
                {
                    // laid back round the shoulder, then raised; the outer end bends a little
                    double o = (p.x * cb + p.y * sb * 0.4) * length, f = (p.y * cb - p.x * sb) * length, bend = 0.10 * p.x * p.x * length * (up > 0.6 ? -1 : 1);
                    return middle + Way(root + f, side * (0.045 + o * cu - (bend + lift) * su), o * su + (bend + lift) * cu + 0.03);
                }
                var heart = new Vector2d(0.42, shape.Average(p => p.y));
                var ins = shape.Select(p => heart + (p - heart) * inner).ToArray();
                var top = Way(0, -side * su, cu);
                for (int i = 0; i < shape.Length; i++)
                {
                    int j = (i + 1) % shape.Length;
                    flesh.Tri(On(heart), On(ins[i]), On(ins[j]), top, pale, dust, dust);
                    flesh.Tri(On(ins[i]), On(shape[i]), On(shape[j]), top, dust, hem, hem);
                    flesh.Tri(On(ins[i]), On(shape[j]), On(ins[j]), top, dust, hem, dust);
                }
                // the spot that looks like an eye, on both faces of the wing
                var spot = heart + new Vector2d(0.16, 0.02);
                double burn = g.Mood == GhostMood.Windup ? g.Timer / g.Attack!.Windup : 0;
                foreach (double lift in new[] { 0.008, -0.008 })
                    for (int i = 0; i < 9; i++)
                    {
                        Vector2d R(int q, double r) => spot + new Vector2d(Math.Cos(q * Math.PI * 2 / 9), Math.Sin(q * Math.PI * 2 / 9)) * r;
                        dark.Tri(On(spot, lift), On(R(i, 0.12), lift), On(R(i + 1, 0.12), lift), top, new Color(0.03f, 0.02f, 0.02f));
                        double e = 0.035 + 0.055 * burn;
                        eyes.Tri(On(spot, lift * 1.8), On(R(i, e), lift * 1.8), On(R(i + 1, e), lift * 1.8), top, new Color(1f, 0.90f, 0.68f) * (float)((0.35 + 0.65 * burn) * Math.Max(0.3, seen)));
                    }
            }
        }
        // body: a thick furry back, a long banded belly, a small head with feathered feelers
        Hunter3D.Ring(flesh, middle + Way(-0.12, 0, 0.02), middle + Way(0.02, 0, 0.05), 0.075, 0.098, fur, 9);
        Hunter3D.Ring(flesh, middle + Way(0.02, 0, 0.05), middle + Way(0.15, 0, 0.03), 0.098, 0.055, fur, 9);
        for (int i = 0; i < 5; i++)
        {
            double r0 = 0.072 - 0.011 * i, r1 = r0 - 0.014;
            Hunter3D.Ring(flesh, middle + Way(-0.12 - 0.066 * i, 0, 0.02 - 0.012 * i), middle + Way(-0.186 - 0.066 * i, 0, 0.008 - 0.012 * i), r0, r1, i % 2 == 0 ? dust : hem, 8);
        }
        Hunter3D.Ring(flesh, middle + Way(0.14, 0, 0.03), middle + Way(0.23, 0, 0.01), 0.055, 0.030, hem, 7);
        foreach (int side in new[] { -1, 1 })
        {
            Vector3d a = middle + Way(0.20, 0.025 * side, 0.04), b = middle + Way(0.32, 0.11 * side, 0.12), c = middle + Way(0.36, 0.21 * side, 0.13);
            Hunter3D.Ring(flesh, a, b, 0.008, 0.006, dust, 4);
            Hunter3D.Ring(flesh, b, c, 0.006, 0.002, dust, 4);
            for (int i = 1; i < 6; i++)
            {
                var p = a + (b - a) * (i / 5.0);
                foreach (int q in new[] { -1, 1 }) Hunter3D.Ring(flesh, p, p + Way(0.02, 0.028 * q, 0.012), 0.004, 0.001, dust, 3);
            }
        }
        // the skull lies on its back and looks up at whoever looks down on it
        Vector3d Face(double f, double l, double u) => Way(u - 0.25 * f, -l, f);
        var skull = middle + Way(0.0, 0, 0.075);
        Hunter3D.Ring(flesh, skull + Face(-0.05, 0, 0), skull + Face(0.045, 0, 0), 0.085, 0.066, pale, 10);
        GhostFace.Draw(dark, eyes, skull + Face(-0.045, 0, 0), 0.50, Face, new Color(1f, 0.93f, 0.80f) * 0.5f, 0, 0.8, 0.9);
        flesh.Commit(fleshMesh);
        dark.Commit(darkMesh);
        eyes.Commit(eyeMesh);
    }
}
