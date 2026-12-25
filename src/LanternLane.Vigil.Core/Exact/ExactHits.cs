using g3;

namespace LanternLane.Vigil.Core.Exact;

/// <summary>Where and when in a step a blade met something.</summary>
public readonly record struct Contact(double Time, Part Part, Vector3d Point);

/// <summary>
/// Does the blade meet a part of the body within one step? Two stages: a rounded shape around each part says which parts the
/// blade can have reached, and only for those the blade's strip is swept against the part's own mesh with geometry3Sharp.
/// Between the two ends of a step every point moves in a straight line. One instance per fight; it is not thread safe.
/// </summary>
public sealed class ExactHits
{
    private readonly DMesh3 blade = Strip();
    private readonly Vector3d[] bladeFrom = new Vector3d[2 * (Body.BladePieces + 1)], bladeTo = new Vector3d[2 * (Body.BladePieces + 1)];
    private readonly DMesh3[] parts = new DMesh3[Body.Parts];
    private readonly Vector3d[][] local = new Vector3d[Body.Parts][];
    // how far each part reaches from its bone at most, and how far at least
    private readonly double[] outer = new double[Body.Parts], inner = new double[Body.Parts];

    /// <summary>Parts a blade goes through as if they were not there.</summary>
    public IReadOnlySet<Part>? Air { get; init; }

    /// <summary>How often a part's mesh was swept, to watch the cost.</summary>
    public int Sweeps { get; private set; }

    public ExactHits()
    {
        var one = new Body();
        one.Set(Moves.Guard, 0, 1);
        for (int p = 0; p < Body.Parts; p++)
        {
            var (from, to) = Body.Radius[p];
            parts[p] = Tapered((one.Bones[p].Tail - one.Bones[p].Head).Length, from, to);
            local[p] = parts[p].Vertices().ToArray();
            (outer[p], inner[p]) = (Math.Max(from, to), Math.Min(from, to));
        }
    }

    /// <summary>
    /// For a figure with shapes of its own, in the measure of a body of size 1: x and y across the bone, z along it. What is hit is then the
    /// mesh that is drawn.
    /// </summary>
    public ExactHits(IReadOnlyList<DMesh3> shapes)
    {
        var one = new Body();
        one.Set(Moves.Guard, 0, 1);
        for (int p = 0; p < Body.Parts; p++)
        {
            parts[p] = new DMesh3(shapes[p]);
            local[p] = parts[p].Vertices().ToArray();
            var bone = new Segment3d(Vector3d.Zero, new Vector3d(0, 0, (one.Bones[p].Tail - one.Bones[p].Head).Length));
            outer[p] = local[p].Max(v => Math.Sqrt(bone.DistanceSquared(v)));
            inner[p] = Math.Min(Body.Radius[p].From, Body.Radius[p].To);
        }
    }

    /// <summary>The mesh of one part where the body has it: x and y across the bone, z along it.</summary>
    public DMesh3 Mesh(Body body, Part part, double girth = 1)
    {
        var mesh = new DMesh3(parts[(int)part]);
        var at = Placed(body, (int)part, girth);
        for (int i = 0; i < at.Length; i++) mesh.SetVertex(i, at[i]);
        return mesh;
    }

    /// <summary>A part's own axes where the body has it: from its near end, x and y across it, z along it.</summary>
    public static (Vector3d Head, Vector3d X, Vector3d Y, Vector3d Z, double Length) Frame(Body body, int p)
    {
        var (head, tail) = body.Bones[p];
        var z = (tail - head).Normalized;
        var right = body.RightOf((Part)p);
        var x = right - z * right.Dot(z);
        if (x.Length < 0.2) x = new Vector3d(1, 0, 0) - z * z.x;
        x.Normalize();
        return (head, x, z.Cross(x), z, (tail - head).Length);
    }

    private Vector3d[] Placed(Body body, int p, double girth)
    {
        var (head, x, y, z, _) = Frame(body, p);
        return local[p].Select(v => head + x * (v.x * girth * body.Size) + y * (v.y * girth * body.Size) + z * (v.z * body.Size)).ToArray();
    }

    /// <summary>
    /// The first part of <paramref name="to"/> that the blade of <paramref name="from"/> meets while both move.
    /// <paramref name="girth"/> makes the parts it can hit slimmer or fuller than drawn.
    /// </summary>
    public Contact? Blow(Body from, Body fromNext, Body to, Body toNext, double girth = 1)
    {
        from.BladePoints(bladeFrom);
        fromNext.BladePoints(bladeTo);
        Contact? first = null;
        for (int p = 0; p < Body.Parts; p++)
        {
            if (Air != null && Air.Contains((Part)p)) continue;
            // the curve stands off the chord from guard to point by at most a quarter of its bend
            double r = girth * to.Size * outer[p] + from.Shape.HalfWidth + from.Shape.Curve / 4;
            if (Meet(from.BladeBase, from.BladeTip, fromNext.BladeBase, fromNext.BladeTip,
                     to.Bones[p].Head, to.Bones[p].Tail, toNext.Bones[p].Head, toNext.Bones[p].Tail, r) == null) continue;
            // a blade that starts deep inside crosses nothing: the sweep would not see it
            var (near, onBone) = Closest(from.BladeBase, from.BladeTip, to.Bones[p].Head, to.Bones[p].Tail);
            if ((near - onBone).Length < 0.7 * girth * to.Size * inner[p])
            {
                if (first is not { Time: <= 0 }) first = new Contact(0, (Part)p, near);
                continue;
            }
            var start = Placed(to, p, girth);
            var end = Placed(toNext, p, girth);
            var part = parts[p];
            for (int i = 0; i < start.Length; i++) part.SetVertex(i, start[i]);
            for (int i = 0; i < bladeFrom.Length; i++) blade.SetVertex(i, bladeFrom[i]);
            var sweep = new MeshSweepCollision(blade, bladeTo, part, end) { Parallel = false };
            Sweeps++;
            var status = sweep.Compute();
            if (status == MeshSweepStatus.InvalidInput) throw new InvalidOperationException("the sweep refused its input");
            if (status == MeshSweepStatus.NoCollision) continue;
            double t = Math.Clamp(sweep.EarliestTimeOfImpact, 0, 1);
            if (first is { } f && f.Time <= t) continue;
            var (a, b) = (Vector3d.Lerp(from.BladeBase, fromNext.BladeBase, t), Vector3d.Lerp(from.BladeTip, fromNext.BladeTip, t));
            var bone = new Segment3d(Vector3d.Lerp(to.Bones[p].Head, toNext.Bones[p].Head, t), Vector3d.Lerp(to.Bones[p].Tail, toNext.Bones[p].Tail, t));
            first = new Contact(t, (Part)p, Closest(a, b, bone.P0, bone.P1).On1);
        }
        return first;
    }

    /// <summary>The straight pieces that stand for a curved blade where two blades or a near miss are measured.</summary>
    private const int Chords = 3;

    /// <summary>The room between the blade and the nearest part, over a step; below zero it is inside.</summary>
    public static double Clearance(Body from, Body fromNext, Body to, Body toNext, double girth)
    {
        double least = double.MaxValue;
        for (int i = 1; i <= 4; i++)
        {
            double t = i / 4.0;
            for (int k = 0; k < Chords; k++)
            {
                var a = Vector3d.Lerp(from.Blade((double)k / Chords), fromNext.Blade((double)k / Chords), t);
                var b = Vector3d.Lerp(from.Blade((k + 1.0) / Chords), fromNext.Blade((k + 1.0) / Chords), t);
                for (int p = 0; p < Body.Parts; p++)
                {
                    var on = Closest(a, b, Vector3d.Lerp(to.Bones[p].Head, toNext.Bones[p].Head, t), Vector3d.Lerp(to.Bones[p].Tail, toNext.Bones[p].Tail, t));
                    double radius = girth * (Body.Radius[p].From + Body.Radius[p].To) / 2;
                    least = Math.Min(least, (on.On0 - on.On1).Length - radius - from.Shape.HalfWidth);
                }
            }
        }
        return least;
    }

    /// <summary>Do the two blades cross within the step? Blades are thin, so rounded lines along their curve are their shape.</summary>
    public static (double Time, Vector3d Point)? Clash(Body a, Body aNext, Body b, Body bNext)
    {
        double both = a.Shape.HalfWidth + b.Shape.HalfWidth;
        (double Time, Vector3d Point)? first = null;
        for (int i = 0; i < Chords; i++)
            for (int j = 0; j < Chords; j++)
            {
                double i0 = (double)i / Chords, i1 = (i + 1.0) / Chords, j0 = (double)j / Chords, j1 = (j + 1.0) / Chords;
                if (Meet(a.Blade(i0), a.Blade(i1), aNext.Blade(i0), aNext.Blade(i1), b.Blade(j0), b.Blade(j1), bNext.Blade(j0), bNext.Blade(j1), both) is not { } t) continue;
                if (first is { } f && f.Time <= t) continue;
                var on = Closest(Vector3d.Lerp(a.Blade(i0), aNext.Blade(i0), t), Vector3d.Lerp(a.Blade(i1), aNext.Blade(i1), t),
                                 Vector3d.Lerp(b.Blade(j0), bNext.Blade(j0), t), Vector3d.Lerp(b.Blade(j1), bNext.Blade(j1), t));
                first = (t, (on.On0 + on.On1) * 0.5);
            }
        return first;
    }

    /// <summary>The first time two moving lines come within <paramref name="radius"/>, by stepping as far as they are sure to be apart.</summary>
    private static double? Meet(Vector3d a0, Vector3d a1, Vector3d an0, Vector3d an1, Vector3d b0, Vector3d b1, Vector3d bn0, Vector3d bn1, double radius)
    {
        double speed = Math.Max((an0 - a0).Length, (an1 - a1).Length) + Math.Max((bn0 - b0).Length, (bn1 - b1).Length);
        double t = 0;
        for (int i = 0; i < 64; i++)
        {
            var (p, q) = Closest(Vector3d.Lerp(a0, an0, t), Vector3d.Lerp(a1, an1, t), Vector3d.Lerp(b0, bn0, t), Vector3d.Lerp(b1, bn1, t));
            double apart = (p - q).Length - radius;
            if (apart <= 0.001) return t;
            if (speed < 1e-12) return null;
            t += apart / speed;
            if (t > 1) return null;
        }
        return t; // still creeping closer: let the exact stage decide
    }

    internal static (Vector3d On0, Vector3d On1) Closest(Vector3d p0, Vector3d p1, Vector3d q0, Vector3d q1)
    {
        var d1 = p1 - p0;
        var d2 = q1 - q0;
        var r = p0 - q0;
        double a = d1.LengthSquared, e = d2.LengthSquared, f = d2.Dot(r), c = d1.Dot(r), b = d1.Dot(d2), den = a * e - b * b;
        double s = den > 1e-12 ? Math.Clamp((b * f - c * e) / den, 0, 1) : 0, t = (b * s + f) / e;
        if (t < 0) (t, s) = (0, Math.Clamp(-c / a, 0, 1));
        else if (t > 1) (t, s) = (1, Math.Clamp((b - c) / a, 0, 1));
        return (p0 + d1 * s, q0 + d2 * t);
    }

    private static DMesh3 Strip()
    {
        var m = new DMesh3();
        for (int i = 0; i < 2 * (Body.BladePieces + 1); i++) m.AppendVertex(new Vector3d(i % 2, i / 2, 0));
        for (int i = 0; i < Body.BladePieces; i++)
        {
            m.AppendTriangle(2 * i, 2 * i + 1, 2 * i + 3);
            m.AppendTriangle(2 * i, 2 * i + 3, 2 * i + 2);
        }
        return m;
    }

    /// <summary>A closed rounded shape along z from 0 to <paramref name="length"/>, about a hundred triangles.</summary>
    private static DMesh3 Tapered(double length, double from, double to)
    {
        const int around = 10;
        var m = new DMesh3();
        var rings = new List<int[]>();
        int bottom = m.AppendVertex(new Vector3d(0, 0, -from));
        foreach (var (z, r) in new[] { (-from * 0.7, from * 0.72), (0.0, from), (length * 0.5, (from + to) / 2), (length, to), (length + to * 0.7, to * 0.72) })
            rings.Add(Enumerable.Range(0, around).Select(j => m.AppendVertex(new Vector3d(r * Math.Cos(2 * Math.PI * j / around), r * Math.Sin(2 * Math.PI * j / around), z))).ToArray());
        int top = m.AppendVertex(new Vector3d(0, 0, length + to));
        for (int j = 0; j < around; j++)
        {
            int k = (j + 1) % around;
            m.AppendTriangle(bottom, rings[0][k], rings[0][j]);
            m.AppendTriangle(top, rings[^1][j], rings[^1][k]);
            for (int i = 0; i + 1 < rings.Count; i++)
            {
                m.AppendTriangle(rings[i][j], rings[i][k], rings[i + 1][k]);
                m.AppendTriangle(rings[i][j], rings[i + 1][k], rings[i + 1][j]);
            }
        }
        return m;
    }
}
