using Godot;
using g3;
using LanternLane.Vigil.Godot.Room3D;

namespace LanternLane.Vigil.Godot.Village.Props;

/// <summary>
/// Reusable faceted cut-stone, timber, iron and MultiMesh builders for village props.
/// Everything is built from code with per-vertex colour, matching Vigil's cut-stone look.
/// </summary>
public static class PropKit
{
    public static readonly Color WoodDark = new(0.24f, 0.20f, 0.17f);
    public static readonly Color WoodMid = new(0.35f, 0.28f, 0.22f);
    public static readonly Color WoodPale = new(0.46f, 0.38f, 0.29f);
    public static readonly Color StoneDark = new(0.34f, 0.35f, 0.38f);
    public static readonly Color StoneMid = new(0.48f, 0.49f, 0.52f);
    public static readonly Color StonePale = new(0.60f, 0.60f, 0.63f);
    public static readonly Color Iron = new(0.14f, 0.14f, 0.16f);
    public static readonly Color Moss = new(0.20f, 0.29f, 0.19f);
    public static readonly Color Hay = new(0.60f, 0.51f, 0.30f);
    public static readonly Color Linen = new(0.56f, 0.54f, 0.50f);
    public static readonly Color ClothRed = new(0.48f, 0.22f, 0.18f);
    public static readonly Color Earth = new(0.22f, 0.19f, 0.16f);
    public static readonly Color Wax = new(0.86f, 0.80f, 0.64f);
    public static readonly Color Flame = new(1.0f, 0.72f, 0.30f);

    public static Color Shade(Color c, float k) => new(c.R * k, c.G * k, c.B * k, c.A);

    public static Vector3d Dir(double yaw) => new(Math.Cos(yaw), Math.Sin(yaw), 0);
    public static Vector3d Perp(double yaw) => new(-Math.Sin(yaw), Math.Cos(yaw), 0);

    public static void OrthonormalBasis(Vector3d axis, out Vector3d u, out Vector3d v)
    {
        var n = axis.Normalized;
        var pick = Math.Abs(n.z) < 0.9 ? new Vector3d(0, 0, 1) : new Vector3d(1, 0, 0);
        u = n.Cross(pick).Normalized;
        v = n.Cross(u).Normalized;
    }

    /// <summary>An oriented 3D box whose centre is <paramref name="center"/> and whose half-extents are along <paramref name="ax"/>, <paramref name="ay"/>, <paramref name="az"/>.</summary>
    public static void OrientedBox(MeshBin bin, Vector3d center, Vector3d ax, Vector3d ay, Vector3d az, Color col)
    {
        Vector3d P(int sx, int sy, int sz) => center + ax * sx + ay * sy + az * sz;
        void Face(Vector3d a, Vector3d b, Vector3d c, Vector3d d, Vector3d n, float shade)
        {
            var fc = Shade(col, shade);
            bin.Tri(a, b, c, n, fc);
            bin.Tri(a, c, d, n, fc);
        }
        var nx = ax.Normalized; var ny = ay.Normalized; var nz = az.Normalized;
        Face(P(-1, -1, 1), P(1, -1, 1), P(1, 1, 1), P(-1, 1, 1), nz, 1.08f);
        Face(P(-1, 1, -1), P(1, 1, -1), P(1, -1, -1), P(-1, -1, -1), -nz, 0.72f);
        Face(P(1, -1, -1), P(1, 1, -1), P(1, 1, 1), P(1, -1, 1), nx, 0.94f);
        Face(P(-1, 1, -1), P(-1, -1, -1), P(-1, -1, 1), P(-1, 1, 1), -nx, 0.86f);
        Face(P(-1, -1, -1), P(1, -1, -1), P(1, -1, 1), P(-1, -1, 1), -ny, 0.98f);
        Face(P(1, 1, -1), P(-1, 1, -1), P(-1, 1, 1), P(1, 1, 1), ny, 0.82f);
    }

    /// <summary>An upright box resting with its bottom at <paramref name="z0"/> and top at <paramref name="z1"/>.</summary>
    public static void Box(MeshBin bin, Vector2d center, double w, double d, double z0, double z1, double yaw, Color col)
    {
        var ax = Dir(yaw) * (w * 0.5);
        var ay = Perp(yaw) * (d * 0.5);
        var az = new Vector3d(0, 0, (z1 - z0) * 0.5);
        OrientedBox(bin, new Vector3d(center.x, center.y, (z0 + z1) * 0.5), ax, ay, az, col);
    }

    /// <summary>A tapered prism / cylinder from <paramref name="a"/> to <paramref name="b"/>.</summary>
    public static void Cylinder(MeshBin bin, Vector3d a, Vector3d b, double r0, double r1, int sides, Color col, bool cap0 = true, bool cap1 = true, Color? capCol = null)
    {
        var d = b - a;
        if (d.LengthSquared < 1e-9) return;
        var n = d.Normalized;
        OrthonormalBasis(n, out var u, out var v);
        var cc = capCol ?? Shade(col, 1.1f);
        var p0 = new Vector3d[sides];
        var p1 = new Vector3d[sides];
        for (int i = 0; i < sides; i++)
        {
            double ang = 2 * Math.PI * i / sides;
            var dir = u * Math.Cos(ang) + v * Math.Sin(ang);
            p0[i] = a + dir * r0;
            p1[i] = b + dir * r1;
        }
        for (int i = 0; i < sides; i++)
        {
            int j = (i + 1) % sides;
            double am = 2 * Math.PI * (i + 0.5) / sides;
            var outN = (u * Math.Cos(am) + v * Math.Sin(am)).Normalized;
            float k = 0.88f + 0.18f * (float)Math.Cos(am - 0.6);
            var sc = Shade(col, k);
            bin.Tri(p0[i], p0[j], p1[j], outN, sc);
            bin.Tri(p0[i], p1[j], p1[i], outN, sc);
            if (cap0 && r0 > 1e-5) bin.Tri(a, p0[j], p0[i], -n, Shade(cc, 0.78f));
            if (cap1 && r1 > 1e-5) bin.Tri(b, p1[i], p1[j], n, cc);
        }
    }

    /// <summary>A wooden barrel with bulged staves and two iron hoops.</summary>
    public static void Barrel(MeshBin wood, MeshBin iron, Vector3d a, Vector3d b, double radius, int sides = 10, Color? col = null)
    {
        var c = col ?? WoodMid;
        var d = b - a;
        var n = d.Normalized;
        double len = d.Length;
        double rMid = radius * 1.12;
        var p1 = a + n * (len * 0.25);
        var p2 = a + n * (len * 0.75);
        Cylinder(wood, a, p1, radius, rMid, sides, Shade(c, 0.92f), cap0: true, cap1: false);
        Cylinder(wood, p1, p2, rMid, rMid, sides, c, cap0: false, cap1: false);
        Cylinder(wood, p2, b, rMid, radius, sides, Shade(c, 1.04f), cap0: false, cap1: true);
        // two dark iron hoops
        foreach (double t in new[] { 0.20, 0.76 })
        {
            double hr = radius * 1.11;
            Cylinder(iron, a + n * (len * t), a + n * (len * (t + 0.05)), hr, hr, sides, Iron, cap0: false, cap1: false);
        }
    }

    /// <summary>A spoked timber wheel with an iron rim; when <paramref name="broken"/>, two rim arcs are missing and spokes are snapped.</summary>
    public static void Wheel(MeshBin wood, MeshBin iron, Vector3d center, Vector3d axleAxis, double radius, double width, int spokes, bool broken = false)
    {
        var ax = axleAxis.Normalized;
        OrthonormalBasis(ax, out var u, out var v);
        // hub
        Cylinder(wood, center - ax * (width * 0.8), center + ax * (width * 0.8), radius * 0.19, radius * 0.19, 8, WoodDark);
        Cylinder(iron, center - ax * (width * 0.86), center + ax * (width * 0.86), radius * 0.09, radius * 0.09, 6, Iron);
        int segs = spokes * 2;
        double rimR = radius * 0.88;
        for (int i = 0; i < segs; i++)
        {
            if (broken && (i == 0 || i == 1 || i == segs - 1)) continue;
            double a0 = 2 * Math.PI * i / segs, a1 = 2 * Math.PI * (i + 1) / segs;
            var d0 = u * Math.Cos(a0) + v * Math.Sin(a0);
            var d1 = u * Math.Cos(a1) + v * Math.Sin(a1);
            var mid = (d0 + d1) * 0.5;
            var tang = (d1 - d0) * 0.5;
            var rad = mid.Normalized;
            OrientedBox(wood, center + rad * (rimR + radius * 0.05), tang * 1.06, rad * (radius * 0.06), ax * (width * 0.45), WoodMid);
            OrientedBox(iron, center + rad * (radius + 0.008), tang * 1.06, rad * 0.015, ax * (width * 0.48), Iron);
        }
        for (int i = 0; i < spokes; i++)
        {
            double ang = 2 * Math.PI * i / spokes;
            var dir = u * Math.Cos(ang) + v * Math.Sin(ang);
            double endR = broken && (i == 0 || i == spokes - 1) ? radius * 0.48 : rimR;
            Cylinder(wood, center + dir * (radius * 0.14), center + dir * endR, width * 0.20, width * 0.17, 5, WoodDark, cap0: false, cap1: broken);
        }
    }

    /// <summary>A tapered faceted wicker basket, open at the top.</summary>
    public static void Basket(MeshBin bin, Vector3d baseCenter, Vector3d axis, double rBot, double rTop, double height, Color col)
    {
        var n = axis.Normalized;
        var top = baseCenter + n * height;
        Cylinder(bin, baseCenter, top, rBot, rTop, 9, col, cap0: true, cap1: false);
        // woven rim ring + dark interior recess
        Cylinder(bin, top - n * 0.04, top + n * 0.02, rTop * 1.06, rTop * 1.04, 9, Shade(col, 1.14f), cap0: false, cap1: false);
        Cylinder(bin, baseCenter + n * 0.03, top - n * 0.02, rBot * 0.88, rTop * 0.88, 9, Shade(col, 0.48f), cap0: false, cap1: true);
    }

    /// <summary>A faceted cut-stone rock or earth mound resting on its base at <paramref name="center"/>.</summary>
    public static void Rock(MeshBin bin, Vector3d center, double rx, double ry, double rz, int seed, Color col)
    {
        var rng = new RandomNumberGenerator { Seed = (ulong)(seed * 6151 + 19) };
        const int n = 7;
        var low = new Vector3d[n];
        var mid = new Vector3d[n];
        for (int i = 0; i < n; i++)
        {
            double a = 2 * Math.PI * i / n + (rng.Randf() - 0.5) * 0.25;
            double k0 = 0.82 + 0.30 * rng.Randf();
            double k1 = 0.62 + 0.24 * rng.Randf();
            low[i] = center + new Vector3d(Math.Cos(a) * rx * k0, Math.Sin(a) * ry * k0, 0);
            mid[i] = center + new Vector3d(Math.Cos(a + 0.18) * rx * k1, Math.Sin(a + 0.18) * ry * k1, rz * (0.55 + 0.22 * rng.Randf()));
        }
        var crown = center + new Vector3d((rng.Randf() - 0.5) * rx * 0.25, (rng.Randf() - 0.5) * ry * 0.25, rz);
        for (int i = 0; i < n; i++)
        {
            int j = (i + 1) % n;
            float s0 = 0.82f + 0.24f * rng.Randf();
            float s1 = 0.92f + 0.22f * rng.Randf();
            bin.Tri(low[i], low[j], mid[j], (mid[j] - center).Normalized, Shade(col, s0));
            bin.Tri(low[i], mid[j], mid[i], (mid[i] - center).Normalized, Shade(col, s0 * 0.96f));
            bin.Tri(mid[i], mid[j], crown, new Vector3d(0, 0, 1), Shade(col, s1));
        }
    }

    /// <summary>A small stubby candle with an optional glowing flame cone.</summary>
    public static void Candle(MeshBin stoneBin, MeshBin glowBin, Vector3d basePos, double r, double h, bool lit)
    {
        Cylinder(stoneBin, basePos, basePos + new Vector3d(0, 0, h), r, r * 0.88, 6, Wax);
        if (!lit)
        {
            Cylinder(stoneBin, basePos + new Vector3d(0, 0, h), basePos + new Vector3d(0, 0, h + 0.025), 0.005, 0.003, 4, Iron);
            return;
        }
        var lo = basePos + new Vector3d(0, 0, h + 0.01);
        var hi = basePos + new Vector3d(0, 0, h + 0.13);
        double fr = Math.Max(0.022, r * 0.65);
        for (int i = 0; i < 5; i++)
        {
            double a0 = 2 * Math.PI * i / 5, a1 = 2 * Math.PI * (i + 1) / 5;
            var p0 = lo + new Vector3d(Math.Cos(a0) * fr, Math.Sin(a0) * fr, 0.035);
            var p1 = lo + new Vector3d(Math.Cos(a1) * fr, Math.Sin(a1) * fr, 0.035);
            glowBin.Tri(p0, p1, hi, new Vector3d(Math.Cos(a0), Math.Sin(a0), 0.3), Flame, Flame, new Color(1f, 0.42f, 0.12f));
            glowBin.Tri(p0, p1, lo, new Vector3d(Math.Cos(a0), Math.Sin(a0), -0.3), new Color(1f, 0.92f, 0.65f));
        }
    }

    /// <summary>A small wrought-iron framed village lantern centred at <paramref name="c"/>.</summary>
    public static void Lantern(MeshBin iron, MeshBin glow, Vector3d c, double r = 0.12)
    {
        // cap and base
        Cylinder(iron, c + new Vector3d(0, 0, -r * 1.25), c + new Vector3d(0, 0, -r * 1.0), r * 0.95, r * 1.05, 6, Iron);
        Cylinder(iron, c + new Vector3d(0, 0, r * 1.0), c + new Vector3d(0, 0, r * 1.55), r * 1.25, r * 0.25, 6, Iron);
        // glowing core
        Cylinder(glow, c + new Vector3d(0, 0, -r * 1.0), c + new Vector3d(0, 0, r * 1.0), r * 0.78, r * 0.86, 6, Flame, cap0: false, cap1: false);
        // 4 corner ribs
        for (int i = 0; i < 4; i++)
        {
            double a = i * Math.PI / 2 + Math.PI / 4;
            var off = new Vector3d(Math.Cos(a) * r * 0.92, Math.Sin(a) * r * 0.92, 0);
            Cylinder(iron, c + off + new Vector3d(0, 0, -r * 1.0), c + off + new Vector3d(0, 0, r * 1.0), 0.012, 0.012, 4, Iron, false, false);
        }
    }

    /// <summary>Adds a single MultiMeshInstance3D to <paramref name="parent"/> for all repeated instances of <paramref name="proto"/>.</summary>
    public static MultiMeshInstance3D AddMultiMesh(
        Node parent, string name, MeshBin proto,
        IReadOnlyList<(Transform3D Xform, Color Color)> instances,
        Material mat, uint layers, bool shadows = false)
    {
        var mesh = new ArrayMesh();
        proto.Commit(mesh);
        var mm = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            Mesh = mesh,
            InstanceCount = instances.Count
        };
        for (int i = 0; i < instances.Count; i++)
        {
            mm.SetInstanceTransform(i, instances[i].Xform);
            mm.SetInstanceColor(i, instances[i].Color);
        }
        var inst = new MultiMeshInstance3D
        {
            Name = name,
            Multimesh = mm,
            MaterialOverride = mat,
            Layers = layers,
            CastShadow = shadows ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off
        };
        parent.AddChild(inst);
        return inst;
    }

    /// <summary>Builds a Godot Transform3D from game coordinates (x east, y north, z up) with optional yaw/pitch/roll and uniform scale.</summary>
    public static Transform3D GameTransform(Vector3d pos, double yaw = 0, double pitch = 0, double roll = 0, double scale = 1.0)
    {
        var basis = Basis.Identity
            .Rotated(Vector3.Up, (float)yaw)
            .Rotated(Vector3.Right, (float)pitch)
            .Rotated(Vector3.Forward, (float)roll)
            .Scaled(new Vector3((float)scale, (float)scale, (float)scale));
        return new Transform3D(basis, MeshBin.ToGodot(pos));
    }
}
