using g3;

namespace LanternLane.Vigil.Core.Exact;

/// <summary>
/// Where a blade went into a part: a line on the part's surface, in the part's own measure (across it in metres, along it as a
/// share of its length), so that it stays on the body as that moves. <paramref name="Age"/> is in seconds.
/// </summary>
public sealed record Cut(Part Part, Vector3d[] Line, double Age)
{
    /// <summary>Whether the edge that made it carried the lantern's light.</summary>
    public bool Bright { get; init; }

    /// <summary>After this long a cut is gone.</summary>
    public const double Lasts = 20;

    public Vector3d[] On(Body body)
    {
        var (head, x, y, z, length) = ExactHits.Frame(body, (int)Part);
        return Line.Select(p => head + x * p.x + y * p.y + z * (p.z * length)).ToArray();
    }

    /// <summary>
    /// The line the blade's steel draws on a part as it goes on from the moment of contact: at each of a few moments the first
    /// point where the blade, from the guard outwards, enters the part's surface.
    /// </summary>
    internal static Cut Trace(DMesh3 surface, Body target, Part part, Body striker, Body next, Contact contact)
    {
        var (head, x, y, z, length) = ExactHits.Frame(target, (int)part);
        var line = new List<Vector3d>();
        // the blade is carried on beyond the step, straight, a little past where it was stopped
        for (int s = 0; s <= 16; s++)
        {
            double t = contact.Time + s / 8.0;
            var point = Enter(surface, striker, next, t);
            if (point is { } at) Add(at);
        }
        // no moment of it met the surface (the step ended deep inside): the spot of the surface next to the contact
        if (line.Count == 0) Add(surface.Vertices().MinBy(v => (v - contact.Point).LengthSquared));
        return new Cut(part, line.ToArray(), 0);

        void Add(Vector3d at)
        {
            var d = at - head;
            var local = new Vector3d(d.Dot(x), d.Dot(y), d.Dot(z) / length);
            if (line.Count == 0 || (line[^1] - local).Length > 0.004) line.Add(local);
        }
    }

    private static Vector3d? Enter(DMesh3 surface, Body striker, Body next, double t)
    {
        const int pieces = 6;
        for (int k = 0; k < pieces; k++)
        {
            Vector3d a = Vector3d.Lerp(striker.Blade((double)k / pieces), next.Blade((double)k / pieces), t),
                     b = Vector3d.Lerp(striker.Blade((k + 1.0) / pieces), next.Blade((k + 1.0) / pieces), t);
            var way = b - a;
            double long_ = way.Length, nearest = double.MaxValue;
            if (long_ < 1e-9) continue;
            var ray = new Ray3d(a, way / long_);
            foreach (var tri in surface.Triangles())
            {
                var hit = new IntrRay3Triangle3(ray, new Triangle3d(surface.GetVertex(tri.a), surface.GetVertex(tri.b), surface.GetVertex(tri.c)));
                if (hit.Find() && hit.RayParameter <= long_) nearest = Math.Min(nearest, hit.RayParameter);
            }
            if (nearest < double.MaxValue) return a + way * (nearest / long_);
        }
        return null;
    }
}
