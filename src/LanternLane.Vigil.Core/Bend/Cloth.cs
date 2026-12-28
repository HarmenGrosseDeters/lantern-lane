using g3;

namespace LanternLane.Vigil.Core.Bend;

/// <summary>
/// A flat piece of painted cloth. Every corner has weight; threads between the corners hold it together, strong against pulling and weak
/// against folding. It can be cut along any line, also while it moves. y runs down, lengths are pixels of the painting.
/// </summary>
public sealed class Cloth
{
    public const double Step = 1 / 60.0;
    private const int Rounds = 10;
    /// <summary>Painted pixels for one metre.</summary>
    public const double PerMetre = 292;
    private const double Gravity = 9.81 * PerMetre, Air = 2.6;

    private struct Thread { public int A, B; public double Long; }

    private readonly List<Vector2d> at = new(), before = new(), paint = new();
    private readonly List<double> held = new();       // 1: sewn on, 0: free, between: keeps near the shape of the painting
    private readonly List<bool> sewn = new(), born = new();
    private List<Index3i> triangles;
    private Thread[] threads = [];

    /// <summary>Where every corner is now.</summary>
    public IReadOnlyList<Vector2d> At => at;
    /// <summary>Where every corner is on the painting. A cut gives new corners, but never moves the picture on the cloth.</summary>
    public IReadOnlyList<Vector2d> Paint => paint;
    public IReadOnlyList<Index3i> Triangles => triangles;
    /// <summary>The edges that a blade has made.</summary>
    public List<Index2i> CutEdges { get; private set; } = new();
    /// <summary>Counts the cuts, so that whoever draws it knows when the triangles are new.</summary>
    public int Changes { get; private set; }

    /// <param name="hold">For every place on the painting: 1 is sewn on, 0 hangs free.</param>
    public Cloth(FlatMesh mesh, Func<Vector2d, double> hold)
    {
        triangles = mesh.Triangles.ToList();
        foreach (var p in mesh.Points) Corner(p, p, p, Math.Clamp(hold(p), 0, 1), false);
        Tie();
    }

    private Cloth(Cloth whole, List<Index3i> part, Func<Vector2d, Vector2d> move)
    {
        var place = new Dictionary<int, int>();
        int Put(int i)
        {
            if (place.TryGetValue(i, out int j)) return j;
            place[i] = at.Count;
            Corner(move(whole.at[i]), move(whole.before[i]), whole.paint[i], 0, whole.born[i]);
            return place[i];
        }
        triangles = part.Select(t => new Index3i(Put(t.a), Put(t.b), Put(t.c))).ToList();
        Tie();
    }

    private int Corner(Vector2d now, Vector2d was, Vector2d painted, double hold, bool cut)
    {
        at.Add(now);
        before.Add(was);
        paint.Add(painted);
        held.Add(hold);
        sewn.Add(hold >= 1);
        born.Add(cut);
        return at.Count - 1;
    }

    /// <summary>One thread for every edge, and the borders that a blade has made.</summary>
    private void Tie()
    {
        var count = new Dictionary<Index2i, int>();
        foreach (var t in triangles)
            for (int k = 0; k < 3; k++)
            {
                var e = Edge(t[k], t[(k + 1) % 3]);
                count[e] = count.GetValueOrDefault(e) + 1;
            }
        threads = count.Keys.Select(e => new Thread { A = e.a, B = e.b, Long = paint[e.a].Distance(paint[e.b]) }).ToArray();
        CutEdges = count.Where(e => e.Value == 1 && born[e.Key.a] && born[e.Key.b]).Select(e => e.Key).ToList();
        Changes++;
    }

    private static Index2i Edge(int a, int b) => a < b ? new Index2i(a, b) : new Index2i(b, a);

    /// <summary>One sixtieth of a second.</summary>
    /// <param name="goal">Where a place of the painting would be if the cloth were stiff.</param>
    /// <param name="wind">How the air moves here. For a figure that walks, the air comes against it.</param>
    /// <param name="floor">No corner gets below this.</param>
    public void Pass(Func<Vector2d, Vector2d> goal, Vector2d wind, double floor)
    {
        double keep = Math.Exp(-Air * Step);
        for (int i = 0; i < at.Count; i++)
        {
            if (sewn[i]) { before[i] = at[i]; at[i] = goal(paint[i]); continue; }
            var move = (at[i] - before[i]) * keep + wind * (Step * (1 - keep));
            before[i] = at[i];
            at[i] += move + new Vector2d(0, Gravity * Step * Step);
            if (held[i] > 0) at[i] = Vector2d.Lerp(at[i], goal(paint[i]), held[i]);
        }
        for (int round = 0; round < Rounds; round++)
        {
            foreach (var h in threads)
            {
                double wa = sewn[h.A] ? 0 : 1, wb = sewn[h.B] ? 0 : 1;
                if (wa + wb == 0) continue;
                var d = at[h.B] - at[h.A];
                double far = d.Length;
                if (far < 1e-9) continue;
                // pulled it is strong, pushed it folds, but never to nothing
                double much = far > h.Long ? 0.9 : far > 0.7 * h.Long ? 0.16 : 0.6;
                var push = d * (much * (far - h.Long) / (far * (wa + wb)));
                at[h.A] += push * wa;
                at[h.B] -= push * wb;
            }
        }
        for (int i = 0; i < at.Count; i++)
        {
            if (sewn[i] || at[i].y <= floor) continue;
            // it lies on the ground and does not slide
            at[i] = new Vector2d(at[i].x + (before[i].x - at[i].x) * 0.6, floor);
            before[i] = new Vector2d(before[i].x, Math.Min(before[i].y, floor));
        }
    }

    /// <summary>Gives the whole cloth more speed, in pixels of the painting for one second.</summary>
    public void Push(Vector2d speed)
    {
        for (int i = 0; i < at.Count; i++) before[i] -= speed * Step;
    }

    /// <summary>The largest speed of any corner, in metres for one second.</summary>
    public double Fastest() => at.Count == 0 ? 0 : Enumerable.Range(0, at.Count).Max(i => at[i].Distance(before[i])) / Step / PerMetre;

    /// <summary>
    /// Cuts along the line from a to b, as the cloth hangs now. The new corners lie on the line. A line that ends inside leaves a slit; it
    /// ends at the last edge of a triangle before b. Returns how many triangles were parted.
    /// </summary>
    public int Cut(Vector2d a, Vector2d b)
    {
        var way = b - a;
        double long2 = way.LengthSquared;
        if (long2 < 1e-12) return 0;
        // each corner is on one side, decided once, so two triangles never disagree about it
        var side = at.Select(p => way.x * (p.y - a.y) - way.y * (p.x - a.x)).ToArray();
        bool Left(int i) => side[i] >= 0;

        var crossed = new Dictionary<Index2i, double>();
        bool Crossing(int i, int j)
        {
            if (Left(i) == Left(j)) return false;
            var e = Edge(i, j);
            if (crossed.TryGetValue(e, out double t)) return !double.IsNaN(t);
            t = side[e.a] / (side[e.a] - side[e.b]);
            double along = (Vector2d.Lerp(at[e.a], at[e.b], t) - a).Dot(way) / long2;
            crossed[e] = along is >= 0 and <= 1 ? t : double.NaN;
            return along is >= 0 and <= 1;
        }

        var marks = triangles.Select(t => (Crossing(t.a, t.b) ? 1 : 0) + (Crossing(t.b, t.c) ? 1 : 0) + (Crossing(t.c, t.a) ? 1 : 0)).ToArray();
        int parted = marks.Count(m => m == 2);
        if (parted == 0) return 0;

        // where the slit ends, both sides still share the corner
        var ends = new HashSet<Index2i>();
        for (int n = 0; n < marks.Length; n++)
            if (marks[n] == 1)
                for (int k = 0; k < 3; k++)
                    if (Crossing(triangles[n][k], triangles[n][(k + 1) % 3])) ends.Add(Edge(triangles[n][k], triangles[n][(k + 1) % 3]));

        var corners = new Dictionary<Index2i, (int Left, int Right)>();
        int On(int i, int j, bool left)
        {
            var e = Edge(i, j);
            if (!corners.TryGetValue(e, out var c))
            {
                double t = crossed[e];
                int One() => Corner(Vector2d.Lerp(at[e.a], at[e.b], t), Vector2d.Lerp(before[e.a], before[e.b], t), Vector2d.Lerp(paint[e.a], paint[e.b], t),
                    sewn[e.a] && sewn[e.b] ? 1 : Math.Min(0.99, held[e.a] + (held[e.b] - held[e.a]) * t), true);
                int first = One();
                corners[e] = c = (first, ends.Contains(e) ? first : One());
            }
            return left ? c.Left : c.Right;
        }

        var result = new List<Index3i>(triangles.Count + parted * 2);
        for (int n = 0; n < marks.Length; n++)
        {
            var t = triangles[n];
            if (marks[n] == 0) { result.Add(t); continue; }
            if (marks[n] == 1)
            {
                int k = 0;
                while (!Crossing(t[k], t[(k + 1) % 3])) k++;
                int p = t[k], q = t[(k + 1) % 3], r = t[(k + 2) % 3], m = On(p, q, true);
                result.Add(new Index3i(p, m, r));
                result.Add(new Index3i(m, q, r));
                continue;
            }
            // one corner is alone on its side
            int one = Left(t.a) == Left(t.b) ? 2 : Left(t.b) == Left(t.c) ? 0 : 1;
            int o = t[one], u = t[(one + 1) % 3], v = t[(one + 2) % 3];
            bool l = Left(o);
            result.Add(new Index3i(o, On(o, u, l), On(v, o, l)));
            int x = On(o, u, !l), y = On(v, o, !l);
            result.Add(new Index3i(x, u, v));
            result.Add(new Index3i(x, v, y));
        }
        triangles = result;
        Tie();
        return parted;
    }

    /// <summary>Takes away everything that no longer hangs on a sewn corner, each connected piece as a cloth of its own.</summary>
    /// <param name="move">From the places of this cloth to those of the pieces.</param>
    public List<Cloth> TakeLoose(Func<Vector2d, Vector2d> move)
    {
        var root = Enumerable.Range(0, at.Count).ToArray();
        int Root(int i) { while (root[i] != i) i = root[i] = root[root[i]]; return i; }
        foreach (var t in triangles) { root[Root(t.a)] = Root(t.b); root[Root(t.b)] = Root(t.c); }
        var hanging = Enumerable.Range(0, at.Count).Where(i => sewn[i]).Select(Root).ToHashSet();
        var loose = triangles.Where(t => !hanging.Contains(Root(t.a))).GroupBy(t => Root(t.a)).Select(g => g.ToList()).ToList();
        if (loose.Count == 0) return [];
        var pieces = loose.Select(part => new Cloth(this, part, move)).ToList();
        triangles = triangles.Where(t => hanging.Contains(Root(t.a))).ToList();
        Tidy();
        return pieces;
    }

    /// <summary>Forgets corners that no triangle uses.</summary>
    private void Tidy()
    {
        var used = new SortedSet<int>(triangles.SelectMany(t => new[] { t.a, t.b, t.c }));
        var place = new int[at.Count];
        int n = 0;
        foreach (int i in used)
        {
            (at[n], before[n], paint[n], held[n], sewn[n], born[n]) = (at[i], before[i], paint[i], held[i], sewn[i], born[i]);
            place[i] = n++;
        }
        int rest = at.Count - n;
        at.RemoveRange(n, rest);
        before.RemoveRange(n, rest);
        paint.RemoveRange(n, rest);
        held.RemoveRange(n, rest);
        sewn.RemoveRange(n, rest);
        born.RemoveRange(n, rest);
        triangles = triangles.Select(t => new Index3i(place[t.a], place[t.b], place[t.c])).ToList();
        Tie();
    }

    /// <summary>The area on the painting. No cut may change it.</summary>
    public double PaintedArea() => triangles.Sum(t => Math.Abs((paint[t.b] - paint[t.a]).DotPerp(paint[t.c] - paint[t.a]))) / 2;
}
