using Godot;
using g3;
using LanternLane.Vigil.Core.Duel;
using static LanternLane.Vigil.Godot.Study.StudyGeometry;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// The entrance hall of the villa after docs/vigil/concepts/gothic/03-entrance-hall.jpg: west the front door and tall windows with fog
/// behind them, north the stair up to a gallery with the iron door, the clock and the lift under it, east the ways to the conservatory and
/// the library. Fighting floor and pillars come from the rules; everything here stands behind their outline or within 0.3 m of it.
/// </summary>
public sealed partial class ChoirPlace
{
    private const double BackWall = 15.4, FlightFace = 13.3, Landing = 1.05, Gallery = 3.0, HallHigh = 9.3;
    private static readonly Color HallWood = new(0.50f, 0.50f, 0.52f), Clean = new(0.52f, 0.54f, 0.56f), DarkIron = new(0.55f, 0.55f, 0.60f);
    private readonly Dictionary<string, MeshBin> hall = new();
    private MeshBin Of(string skin) => hall.TryGetValue(skin, out var b) ? b : hall[skin] = new MeshBin();

    /// <summary>Along a wall: x from a to b, y up, z out into the room.</summary>
    private static Func<Vector3d, Vector3d> On(Vector2d a, Vector2d b, Vector2d outward)
    {
        var d = (b - a).Normalized;
        return p => new(a.x + d.x * p.x + outward.x * p.z, a.y + d.y * p.x + outward.y * p.z, p.y);
    }

    private void BuildHall()
    {
        HallWest();
        HallNorth();
        HallEast();
        HallVault();
        HallThings();
        // cold flames beside the clock and by the piers: from the floor the far wall is the darkest part of the room
        Candles(new(10.4, FlightFace - 0.22, 0.05), 3, 1.3f, 3.0f);
        Candles(new(7.1, FlightFace - 0.22, 0.05), 3, 1.1f, 2.6f);
        // in the east they stand where the way goes on: at the open arch, and at the library's door only once it is unbolted
        if (unbolted) Candles(new(17.4, 9.0, 0.05), 3, 1.2f, 3.0f);
        foreach (double y in new[] { 1.1, 3.95 }) Candles(new(17.45, y, 0.05), 3, 1.1f, 2.6f);
        foreach (var (skin, bin) in hall)
            Put(bin, skin switch
            {
                "plain" => stone, "glow" => glow, "outside" => Gloom.Outside(), "rib" => Surfaces.Of("wall-stone-plain", 0, cutaway: true),
                "step" => Surfaces.Of("floor-slabs-plain", 0.5f), "wall-stone" or "wall-stone-plain" => Surfaces.Of(skin, 0.12f), _ => Surfaces.Of(skin)
            });
        South(-0.45, east, HallHigh, Gloom.Stone, new[] { 0.3, 6, 12, east - 0.3 });
        HallAir();
        HallFurniture();
        HallStains();
        AddChild(cold);
    }

    /// <summary>What damp, smoke and time have done to the stone, sparingly.</summary>
    private void HallStains()
    {
        Vector3d up = new(0, 0, 1), north = new(0, 1, 0), inWest = new(1, 0, 0), inEast = new(-1, 0, 0), south = new(0, -1, 0);
        // rain that ran in below the windows
        Stains.Lay(this, "lime-streaks", new(0, 6.1, 1.35), inWest, up, 1.5, 1.9, 0.35);
        Stains.Lay(this, "lime-streaks", new(0, 9.1, 2.3), inWest, up, -1.4, 2.4, 0.30);
        Stains.Lay(this, "moss-corner", new(0, 1.2, 0.65), inWest, up, 1.7, 1.4, 0.8);
        Stains.Lay(this, "moss-corner", new(east, 4.7, 0.60), inEast, up, -1.5, 1.3, 0.8);
        Stains.Lay(this, "cracks-stone", new(east, 7.9, 2.1), inEast, up, 2.2, 2.2, 0.7);
        Stains.Lay(this, "soot-torch", new(11.2, BackWall, 4.4), south, up, 1.6, 1.9, 0.6);
    }

    // ---------------------------------------------------------------- floor

    /// <summary>Oblong slabs in uneven courses, worn and wet.</summary>
    private void BuildHallFloor()
    {
        // the joints are filled with dirt nearly to the top
        const double bed = 0.046;
        var bin = new MeshBin { Middle = new Vector2d(0, -100) };
        var room = Room;
        var ground = cellar == null ? Offset(room, 0.35) : CellarFloor();
        foreach (var part in ground)
        {
            var joints = Triangulate(part, 27, 0.4)!;
            foreach (var t in joints.Triangles)
            {
                Vector2d a = joints.Positions[t.a], b = joints.Positions[t.b], c = joints.Positions[t.c];
                bin.Tri(new(a.x, a.y, bed), new(b.x, b.y, bed), new(c.x, c.y, bed), new(0, 0, 1), new Color(0.44f, 0.41f, 0.42f));
            }
        }
        int n = 0;
        for (double y = -0.4; y < north + 0.4;)
        {
            double high = 0.62 + 0.30 * rng.NextDouble(), low = y;
            Vector2d Line(double x, double at) => new(x, at + 0.05 * StoneMason.Noise(x * 0.7, at * 3.1, 6));
            double Slant() => (rng.NextDouble() - 0.5) * 0.16;
            double x0 = -0.5 - rng.NextDouble(), up0 = Slant();
            while (x0 < east + 0.4)
            {
                double x1 = x0 + 0.75 + 0.70 * rng.NextDouble(), up1 = Slant();
                var cell = Poly(Line(x0, low), Line(x1, low), Line(x1 + up1, low + high), Line(x0 + up0, low + high));
                (x0, up0) = (x1, up1);
                // some slabs are shorter, some have broken
                var parts = new List<GeneralPolygon2d> { cell };
                double fate = rng.NextDouble();
                Vector2d mid = Centre(cell);
                if (fate < 0.24) parts = Cells(cell, new[] { mid + new Vector2d(0.02, 0.2), mid + new Vector2d(-0.02, -0.2) });
                else if (fate < 0.40) parts = Cells(cell, new[] { mid + new Vector2d(0.3, 0.12), mid + new Vector2d(-0.24, 0.05 + 0.2 * rng.NextDouble()), mid + new Vector2d(0.12, -0.34) });
                else if (fate < 0.52) parts = Cells(cell, new[] { mid + new Vector2d(0.42, 0.30), mid + new Vector2d(-0.10, -0.08) });
                foreach (var q in parts.SelectMany(c => Clip(c, ground.ToArray())).SelectMany(p => Offset(p, -0.013)))
                {
                    n++;
                    if (q.Area < 0.004) continue;
                    bin.Middle = Centre(q);
                    StoneMason.Block(bin, q, cellar != null && Math.Abs(Centre(q).y - (HoleRoom.GapSouth + HoleRoom.GapNorth) / 2) < 1.6 ? -0.30 : -0.03, 0.055 + 0.014 * (rng.NextDouble() - 0.5), Vary(Gloom.Slab, 0.11),
                        new StoneMason.Cut { Bevel = 0.020, Relief = 0.008, Grain = 0.42, MaxArea = 0.06, Tilt = 0.016, Wear = 0.010, AllSides = true }, n);
                }
            }
            y += high;
        }
        Put(bin, slabs);
    }

    // ---------------------------------------------------------------- walls

    /// <summary>
    /// A plastered stone wall: one skin of large, slightly uneven facets with openings cut out, single blocks that stand out of it, and a
    /// carved band with a deep reveal around each opening.
    /// </summary>
    private void Skin(Vector2d a, Vector2d b, Vector2d outward, GeneralPolygon2d shape, IReadOnlyList<GeneralPolygon2d> open, Color colour, double thick = 0.55, double blocks = 0.07, double bareFrom = 0.30)
    {
        var bin = Of("wall-stone-plain");
        var face = Of("wall-stone");
        var place = On(a, b, outward);
        double Bump(Vector2d p) => 0.035 * StoneMason.Noise(p.x * 0.8 + a.x, p.y * 0.8, a.y + 3);
        foreach (var part in open.Count == 0 ? new List<GeneralPolygon2d> { shape } : Minus(new[] { shape }, open))
        {
            var m = Triangulate(part, 28, 0.30);
            if (m == null) continue;
            foreach (var t in m.Triangles)
            {
                Vector2d p = m.Positions[t.a], q = m.Positions[t.b], r = m.Positions[t.c], c = (p + q + r) / 3;
                // smooth plaster over masonry; it has fallen off in patches, more of them low down and beside the openings
                double beside = open.Count == 0 ? 9 : open.Min(h => Math.Sqrt(h.Outer.DistanceSquared(c)));
                bool fallen = 0.75 * StoneMason.Noise(c.x * 0.55 + a.y, c.y * 0.62, a.x + 21) + 0.35 * StoneMason.Noise(c.x * 1.7, c.y * 1.7, a.y + 5) + 0.22 * Math.Exp(-beside / 0.35) + 0.20 * Math.Exp(-c.y / 0.6) > bareFrom;
                double tone = 0.10 * StoneMason.Noise(c.x * 1.5, c.y * 1.5, a.x * 3 + a.y), deep = fallen ? -0.03 : 0;
                (fallen ? face : bin).Tri(place(new(p.x, p.y, Bump(p) + deep)), place(new(q.x, q.y, Bump(q) + deep)), place(new(r.x, r.y, Bump(r) + deep)), new(outward.x, outward.y, 0), Shade(Vary(colour, 0.05), (fallen ? 0.86 : 1) + tone));
            }
            var box = part.Bounds;
            // blocks in courses; they come in clusters, as where the plaster has fallen
            int layer = 0;
            for (double z = box.Min.y; z < box.Max.y - 0.2; z += 0.40, layer++)
                for (double x = box.Min.x + (layer % 2) * 0.38; x < box.Max.x; x += 0.76)
                {
                    double here = 0.5 + 0.5 * StoneMason.Noise(x * 0.55 + a.y, z * 0.65, a.x + 9);
                    var mid = new Vector2d(x + 0.36, z + 0.19);
                    // the stones that carry something were never plastered: beside openings, at the corners and along the ground
                    double near = open.Count == 0 ? 9 : open.Min(h => Math.Sqrt(h.Outer.DistanceSquared(mid)));
                    bool carries = near < 0.62 && rng.NextDouble() < 0.80 || Math.Min(x + 0.36 - box.Min.x, box.Max.x - x - 0.36) < 0.60 && rng.NextDouble() < 0.72 || z < 0.45 && rng.NextDouble() < 0.62;
                    if (!carries && rng.NextDouble() > blocks * (0.25 + 3.2 * here * here)) continue;
                    double w = 0.72 * (rng.NextDouble() < 0.3 ? 0.55 : 1);
                    var stone1 = Rect(x + 0.01, z + 0.01, x + w, z + 0.385);
                    // cut to fit where an opening or the edge of the wall takes a piece away
                    foreach (var fits in Clip(stone1, new[] { part }))
                    {
                        if (fits.Area < stone1.Area * 0.3) continue;
                        foreach (var s in fits.Area > stone1.Area * 0.995 ? new List<GeneralPolygon2d> { stone1 } : Offset(fits, -0.008))
                            StoneMason.Block(bin, s, -0.05, 0.035 + 0.030 * rng.NextDouble(), Vary(Shade(colour, 1.04), 0.08), Carved(0.12, 0.022, 0.008, place), mark++);
                    }
                }
        }
        foreach (var h in open)
        {
            // the reveal
            var ring = h.Outer;
            for (int i = 0; i < ring.VertexCount; i++)
            {
                Vector2d p = ring[i], q = ring[(i + 1) % ring.VertexCount], n = (q - p).Normalized.Perp;
                Vector3d w0 = place(new(p.x, p.y, 0.05)), w1 = place(new(q.x, q.y, 0.05)), i0 = place(new(p.x, p.y, -thick)), i1 = place(new(q.x, q.y, -thick)), o = place(new(n.x, n.y, 0)) - place(Vector3d.Zero);
                var middle = Centre(h);
                if (n.Dot(middle - p) < 0) o = -o;
                bin.Tri(w0, w1, i1, o, Shade(colour, 0.92f));
                bin.Tri(w0, i1, i0, o, Shade(colour, 0.92f));
            }
            // voussoirs
            foreach (var f in Minus(Offset(h, 0.20), new[] { h, Rect(-50, -5, 50, 0) }))
                foreach (var s in Cells(f, Around(h, 0.10, 0.34)).SelectMany(c => Offset(c, -0.006)))
                    if (s.Area > 0.004) StoneMason.Block(bin, s, -0.06, 0.10, Vary(Gloom.Carved, 0.09), Carved(0.10, 0.03, 0.006, place), mark++);
        }
    }

    private static Color Shade(Color c, double k) => new((float)(c.R * k), (float)(c.G * k), (float)(c.B * k));

    /// <summary>Points along the outline, a little outside it.</summary>
    private static List<Vector2d> Around(GeneralPolygon2d h, double off, double every)
    {
        var pts = new List<Vector2d>();
        var c = Centre(h);
        var o = h.Outer;
        double left = 0;
        for (int i = 0; i < o.VertexCount; i++)
        {
            Vector2d a = o[i], b = o[(i + 1) % o.VertexCount], d = b - a, n = d.Normalized.Perp;
            if (n.Dot(a - c) < 0) n = -n;
            double len = d.Length;
            for (; left < len; left += every) pts.Add(a + d * (left / len) + n * off);
            left -= len;
        }
        return pts;
    }

    /// <summary>A half column of three shafts before a wall, with foot and capital.</summary>
    private void WallPier(Vector2d at, Vector2d outward, double foot, double capital, double wide = 0.34)
    {
        var bin = Of("wall-stone-plain");
        var side = outward.Perp;
        GeneralPolygon2d Half(double r) => Poly(at + side * r, at + side * (r * 0.92) + outward * (r * 0.55), at + side * (r * 0.45) + outward * (r * 0.98), at - side * (r * 0.45) + outward * (r * 0.98), at - side * (r * 0.92) + outward * (r * 0.55), at - side * r, at - side * r - outward * 0.2, at + side * r - outward * 0.2);
        StoneMason.Block(bin, Half(wide * 1.30), foot, foot + 0.34, Gloom.Carved, Carved(0.05, 0.05), mark++);
        StoneMason.Block(bin, Half(wide * 1.14), foot + 0.35, foot + 0.50, Vary(Gloom.Carved, 0.04), Carved(0.05, 0.05), mark++);
        int n = Math.Max(1, (int)Math.Round((capital - foot - 0.5) / 0.62));
        for (int k = 0; k < n; k++)
        {
            double h = (capital - foot - 0.5) / n;
            StoneMason.Block(bin, Half(wide), foot + 0.5 + h * k, foot + 0.5 + h * (k + 1) - 0.008, Vary(Gloom.Carved, 0.08), Carved(0.10, 0.018, 0.006), mark++);
        }
        StoneMason.Block(bin, Half(wide * 1.12), capital, capital + 0.10, Gloom.Carved, Carved(0.05, 0.03), mark++);
        StoneMason.Block(bin, Half(wide * 1.36), capital + 0.11, capital + 0.32, Vary(Gloom.Carved, 0.05), Carved(0.05, 0.07), mark++);
    }

    /// <summary>
    /// A pointed arch of ribs from a to b in the upright plane between them, <paramref name="rise"/> above the start in the middle. Above
    /// <paramref name="until"/> metres nothing is built: that part is never in the picture. With <paramref name="half"/> only the branch that starts at a.
    /// </summary>
    private void Rib(MeshBin bin, Vector2d a, Vector2d b, double z, double rise, double thick, double wide, Color colour, double until = 9.4, bool half = false)
    {
        var place = On(a, b, (b - a).Normalized.Perp);
        double w = (b - a).Length / 2;
        const double top = 1.30;
        Vector2d On0(double t) => new(w * (1 - Math.Cos(t)) / (1 - Math.Cos(top)), rise * Math.Sin(t) / Math.Sin(top));
        int n = Math.Max(4, (int)((w + rise) * 0.8 / 0.42));
        for (int side = 0; side < (half ? 1 : 2); side++)
            for (int k = 0; k < n; k++)
            {
                Vector2d P(double t, double off)
                {
                    var p = On0(t);
                    var d = (On0(t + 0.01) - On0(t - 0.01)).Normalized;
                    p += new Vector2d(-d.y, d.x) * off;
                    return new(side == 0 ? p.x : 2 * w - p.x, z + p.y);
                }
                double t0 = top * k / n, t1 = top * (k + 1) / n;
                if (P(t0, 0).y > until) break;
                // a round moulding between two flat ones, so that light runs along it
                foreach (var (o0, o1, deep) in new[] { (0.0, thick * 0.42, wide * 0.22), (thick * 0.30, thick * 0.74, wide * 0.38), (thick * 0.66, thick, wide * 0.5) })
                {
                    var q = side == 0 ? Poly(P(t0, o0), P(t1, o0), P(t1, o1), P(t0, o1)) : Poly(P(t1, o0), P(t0, o0), P(t0, o1), P(t1, o1));
                    StoneMason.Block(bin, q, -deep, deep, Vary(colour, 0.03), Carved(0.2, 0.03, 0.003, place), mark);
                }
                mark++;
            }
    }

    // the windows of the west wall: middle, half width, sill, spring
    private static readonly Gloom.Lancet[] westWindows = { new(6.1, 0.72, 2.05, 3.75), new(9.0, 0.60, 3.30, 4.20), new(12.6, 0.66, 2.75, 3.95), new(3.0, 0.60, 3.75, 4.40) };

    private static GeneralPolygon2d Pointed(double middle, double half, double foot, double spring)
    {
        var p = new List<Vector2d> { new(middle - half, foot), new(middle + half, foot) };
        const int n = 6;
        for (int i = 0; i <= n; i++) p.Add(new(middle - half + 2 * half * Math.Cos(Math.PI / 3 * i / n), spring + 2 * half * Math.Sin(Math.PI / 3 * i / n)));
        for (int i = n - 1; i >= 0; i--) p.Add(new(middle + half - 2 * half * Math.Cos(Math.PI / 3 * i / n), spring + 2 * half * Math.Sin(Math.PI / 3 * i / n)));
        return Poly(p.ToArray());
    }

    /// <summary>Stone tracery, two lights with a four-leaf over them, and the fog behind it.</summary>
    private void Tracery(Func<Vector3d, Vector3d> place, Gloom.Lancet w, Vector2d outward, double back)
    {
        var whole1 = Pointed(w.Middle, w.Half, w.Foot, w.Spring);
        double q = w.Half / 2, bar = 0.055;
        var lights = new List<GeneralPolygon2d> { Pointed(w.Middle - q, q - bar, w.Foot + bar, w.Spring - 0.12), Pointed(w.Middle + q, q - bar, w.Foot + bar, w.Spring - 0.12) };
        var leaf = new Vector2d(w.Middle, w.Spring + w.Half * 0.95);
        double r = w.Half * 0.20;
        for (int i = 0; i < 4; i++) lights.Add(Disc(leaf + new Vector2d(Math.Cos(i * Math.PI / 2), Math.Sin(i * Math.PI / 2)) * r * 0.9, r, 10));
        foreach (var f in Minus(new[] { whole1 }, lights)) StoneMason.Block(Of("wall-stone-plain"), f, -back - 0.10, -back + 0.06, Gloom.Carved, Carved(0.05, 0.022, 0.003, place), mark++);
        // lead across the lights
        for (double z = w.Foot + 0.4; z < w.Spring; z += 0.42)
            foreach (double s in new[] { -q, q }) Bar(Of("plain"), place(new(w.Middle + s - q + bar, z, -back - 0.02)), place(new(w.Middle + s + q - bar, z, -back - 0.02)), 0.009, new Color(0.10f, 0.11f, 0.08f));
        Pane(place, whole1, -back - 0.14, outward);
    }

    private void Pane(Func<Vector3d, Vector3d> place, GeneralPolygon2d shape, double z, Vector2d outward, float bright = 1)
    {
        var m = Triangulate(shape);
        if (m == null) return;
        foreach (var t in m.Triangles)
        {
            Vector3d P(int i) => place(new(m.Positions[i].x, m.Positions[i].y, z));
            Of("outside").Tri(P(t.a), P(t.b), P(t.c), new(outward.x, outward.y, 0), new Color(bright, bright, bright));
        }
    }

    private void HallWest()
    {
        Vector2d a = new(-0.02, 0), b = new(-0.02, BackWall), o = new(1, 0);
        var place = On(a, b, o);
        GeneralPolygon2d front = Pointed(3, 1.1, 0, 1.55), chapel = Pointed(9, 0.95, 0, 1.25);
        var open = westWindows.Select(w => Pointed(w.Middle, w.Half, w.Foot, w.Spring)).Append(front).Append(chapel).ToList();
        Skin(a, b, o, Rect(0, -0.1, BackWall, HallHigh), open, Gloom.Stone);
        foreach (var w in westWindows) Tracery(place, w, o, 0.30);
        // sills that slope into the room
        foreach (var w in westWindows) StoneMason.Block(Of("wall-stone-plain"), Rect(w.Middle - w.Half - 0.16, w.Foot - 0.16, w.Middle + w.Half + 0.16, w.Foot), -0.3, 0.16, Gloom.Carved, Carved(0.06, 0.04, 0.006, place), mark++);
        // a string course at the height of the capitals
        foreach (var (y0, y1) in new[] { (4.85, 5.2), (7.0, 7.3), (10.6, 11.7) }) StoneMason.Block(Of("wall-stone-plain"), Rect(y0, 2.62, y1, 2.76), -0.1, 0.10, Gloom.Carved, Carved(0.06, 0.04, 0.004, place), mark++);

        // the front door: two leaves pushed open, fog and the forecourt behind
        Pane(place, Rect(0.2, -0.4, 5.8, 4.2), -2.6, o, 1.15f);
        // the gate of the forecourt and a dead tree, as shapes in the fog
        var shapes = Of("outside");
        void Shape(GeneralPolygon2d s, double z, float k)
        {
            var m = Triangulate(s);
            if (m == null) return;
            foreach (var t in m.Triangles)
            {
                Vector3d P(int i) => place(new(m.Positions[i].x, m.Positions[i].y, z));
                shapes.Tri(P(t.a), P(t.b), P(t.c), new(1, 0, 0), new Color(k, k, k));
            }
        }
        foreach (double y in new[] { 1.75, 3.7 })
        {
            Shape(Rect(y - 0.17, -0.3, y + 0.17, 1.95), -2.45, 0.70f);
            Shape(Poly(new(y - 0.24, 1.95), new(y + 0.24, 1.95), new(y + 0.24, 2.05), new(y, 2.62), new(y - 0.24, 2.05)), -2.44, 0.70f);
        }
        for (double y = 1.98; y < 3.5; y += 0.13) Shape(Poly(new(y - 0.012, 0), new(y + 0.012, 0), new(y + 0.012, 1.5), new(y, 1.62), new(y - 0.012, 1.5)), -2.46, 0.80f);
        void Twig(Vector2d a, double turn, double len, double wide, int left)
        {
            var b = a + new Vector2d(Math.Cos(turn), Math.Sin(turn)) * len;
            var n = (b - a).Normalized.Perp;
            Shape(Poly(a - n * wide, b - n * wide * 0.6, b + n * wide * 0.6, a + n * wide), -2.42, 0.60f);
            for (int i = 0; i < 2 && left > 0; i++) Twig(b, turn + (i == 0 ? 0.45 : -0.55) + 0.3 * (rng.NextDouble() - 0.5), len * (0.62 + 0.16 * rng.NextDouble()), wide * 0.58, left - 1);
        }
        Twig(new(2.75, -0.2), 1.72, 1.15, 0.07, 5);
        foreach (int s in new[] { -1, 1 })
        {
            double hinge = 3 + 1.08 * s, turn = s < 0 ? -2.80 : 2.72;
            var leafPlace = new Func<Vector3d, Vector3d>(p =>
            {
                // hung at the inner edge of the frame and turned into the room
                double away = p.x - hinge, c = Math.Cos(turn), q = Math.Sin(turn) * -s;
                return place(new(hinge + away * c, p.y, 0.12 + Math.Abs(away) * Math.Abs(q) + p.z));
            });
            var half = Clip(front, new[] { s < 0 ? Rect(1.8, 0.04, 2.99, 4) : Rect(3.01, 0.04, 4.2, 4) });
            for (int i = 0; i < 5; i++)
            {
                double x0 = s < 0 ? 1.9 + i * 0.22 : 3.0 + i * 0.22;
                foreach (var plank in half.SelectMany(h => Clip(h, new[] { Rect(x0 + 0.005, 0, x0 + 0.215, 4) }))) StoneMason.Block(Of("wood-dark"), plank, -0.035, 0.035, Vary(HallWood, 0.14), Carved(0.2, 0.010, 0.004, leafPlace), mark++);
            }
            foreach (double z in new[] { 0.45, 1.75 })
            {
                foreach (var strap in half.SelectMany(h => Clip(h, new[] { Rect(s < 0 ? 1.92 : 3.12, z, s < 0 ? 2.86 : 4.08, z + 0.09) })))
                {
                    StoneMason.Block(Of("iron"), strap, 0.03, 0.055, DarkIron, Carved(0.3, 0.008, 0, leafPlace), mark++);
                    StoneMason.Block(Of("iron"), strap, -0.055, -0.03, DarkIron, Carved(0.3, 0.008, 0, leafPlace), mark++);
                }
            }
        }
        StoneMason.Block(Of("step"), Rect(-1.3, 1.95, -0.02, 4.05), -0.1, 0.05, Gloom.Slab, Carved(0.1, 0.03, 0.006), mark++);
        StoneMason.Block(Of("step"), Rect(-3.2, 0.6, -1.32, 5.4), -0.1, 0.0, Shade(Gloom.Slab, 0.9), Carved(0.1, 0.03, 0.006), mark++);

        // the chapel's gate, green glass far behind it
        Pane(place, Rect(7.9, 0.0, 10.1, 3.2), -1.7, o, 0.55f);
        Bars(chapel, place, -0.18, 0.17);
        StoneMason.Block(Of("step"), Rect(-1.8, 7.9, -0.02, 10.1), -0.1, 0.05, Shade(Gloom.Slab, 0.9), Carved(0.1, 0.03, 0.006), mark++);

        foreach (double y in new[] { 0.35, 4.75, 7.45, 10.75 }) WallPier(new(0, y), o, 0, 2.62, 0.30);
    }

    /// <summary>A gate of upright bars with spikes and two rails.</summary>
    private void Bars(GeneralPolygon2d hole, Func<Vector3d, Vector3d> place, double z, double every, double r = 0.018)
    {
        var box = hole.Bounds;
        var iron = Of("iron");
        for (double x = box.Min.x + every * 0.5; x < box.Max.x; x += every)
        {
            double top = box.Min.y;
            while (hole.Outer.Contains(new Vector2d(x, top + 0.04)) || top == box.Min.y) top += 0.04;
            Hunter3D.Ring(iron, place(new(x, box.Min.y, z)), place(new(x, top, z)), r, r, DarkIron, 6);
        }
        foreach (double k in new[] { 0.10, 0.52, 0.72 })
        {
            double y = box.Min.y + (box.Max.y - box.Min.y) * k, x0 = box.Min.x, x1 = box.Max.x;
            while (!hole.Outer.Contains(new Vector2d(x0, y)) && x0 < x1) x0 += 0.02;
            while (!hole.Outer.Contains(new Vector2d(x1, y)) && x1 > x0) x1 -= 0.02;
            Hunter3D.Ring(iron, place(new(x0, y, z)), place(new(x1, y, z)), r * 1.5, r * 1.5, DarkIron, 6);
        }
    }

    // ---------------------------------------------------------------- north: stair, gallery and what stands under it

    private void HallNorth()
    {
        const double e0 = EntranceHall.StairEast, s0 = EntranceHall.StairSouth;
        var step = Of("step");
        var carved = Of("wall-stone-plain");
        Vector2d south = new(0, -1);
        // first flight, north; the lowest step is wider
        const int first = 7;
        for (int i = 0; i < first; i++)
        {
            double y = s0 + 0.12 + i * 0.36, z = Landing * (i + 1) / first;
            for (double x = 0.02; x < e0 - 0.3; x += 1.0)
                StoneMason.Block(step, Rect(x, y, Math.Min(x + 0.99, e0 - 0.22), i == first - 1 ? BackWall : y + 0.42), z - 0.22, z, Vary(Gloom.Slab, 0.10), Carved(0.08, 0.028, 0.010), mark++);
        }
        // second flight, east along the back wall
        const int second = 13;
        double from = e0 - 0.1, to = 9.3;
        for (int i = 0; i < second; i++)
        {
            double x = from + (to - from) * i / second, z = Landing + (Gallery - Landing) * (i + 1) / second;
            StoneMason.Block(step, Rect(x, FlightFace, x + (to - from) / second + 0.06, BackWall), z - 0.2, z, Vary(Gloom.Slab, 0.10), Carved(0.10, 0.025, 0.008), mark++);
        }
        for (double x = to; x < east - 0.1; x += 1.45)
            StoneMason.Block(step, Rect(x + 0.01, FlightFace, x + 1.44, BackWall), Gallery - 0.2, Gallery, Vary(Gloom.Slab, 0.08), Carved(0.15, 0.025, 0.008), mark++);
        // a runner of dark red cloth down both flights, held by brass rods
        var cloth = Of("plain");
        Color red2 = new(0.27f, 0.07f, 0.10f), seam = new(0.40f, 0.30f, 0.17f);
        void Strip(Func<double, double, Vector3d> at, Vector3d up, double half, double to2)
        {
            foreach (var (v0, v1, c) in new[] { (-half, -half + 0.09, seam), (-half + 0.09, half - 0.09, red2), (half - 0.09, half, seam) })
            {
                Vector3d p = at(0, v0), q2 = at(0, v1), r = at(to2, v1), s3 = at(to2, v0);
                var k = Vary(c, 0.14);
                cloth.Tri(p, q2, r, up, k);
                cloth.Tri(p, r, s3, up, k);
            }
        }
        for (int i = 0; i < first; i++)
        {
            double y = s0 + 0.12 + i * 0.36, z = Landing * (i + 1) / first, x = (e0 - 0.3) / 2;
            Strip((u, v) => new(x + v, y - 0.012, z - Landing / first + u), new(0, -1, 0), 0.72, Landing / first + 0.012);
            Strip((u, v) => new(x + v, y - 0.012 + u, z + 0.012), new(0, 0, 1), 0.72, i == first - 1 ? 1.6 : 0.375);
            Hunter3D.Ring(Of("brass"), new(x - 0.78, y - 0.03, z - Landing / first + 0.03), new(x + 0.78, y - 0.03, z - Landing / first + 0.03), 0.012, 0.012, Clean, 5);
        }
        for (int i = 0; i < second; i++)
        {
            double rise = (Gallery - Landing) / second, x = from + (to - from) * i / second, z = Landing + rise * (i + 1), y = (FlightFace + BackWall) / 2;
            Strip((u, v) => new(x - 0.012, y + v, z - rise + u), new(-1, 0, 0), 0.62, rise + 0.012);
            Strip((u, v) => new(x - 0.012 + u, y + v, z + 0.012), new(0, 0, 1), 0.62, (to - from) / second + 0.012);
        }
        double Tread(double x) => x < from ? Landing : x > to ? Gallery : Landing + (Gallery - Landing) * (x - from) / (to - from);

        // the wall that carries them, its upper edge follows the stair; iron door and lift stand in it
        Vector2d a = new(0, FlightFace), b = new(east, FlightFace);
        var place = On(a, b, south);
        GeneralPolygon2d iron = Pointed(8, 0.72, 0, 1.05), shaft = Poly(new(13.55, 0), new(17.35, 0), new(17.35, 2.15), new(16.6, 2.66), new(14.3, 2.66), new(13.55, 2.15));
        var face = Poly(new(e0 - 0.25, -0.1), new(east + 0.1, -0.1), new(east + 0.1, Gallery - 0.02), new(to, Gallery - 0.02), new(from, Landing), new(e0 - 0.25, Landing));
        Skin(a, b, south, face, new[] { iron, shaft }, Gloom.Stone, 0.4);
        // the side of the first flight
        Skin(new(e0 - 0.1, FlightFace), new(e0 - 0.1, s0 + 0.1), new(1, 0), Poly(new(0, -0.1), new(FlightFace - s0 - 0.1, -0.1), new(FlightFace - s0 - 0.1, 0.3), new(0.3, Landing + 0.12), new(0, Landing + 0.12)), Array.Empty<GeneralPolygon2d>(), Gloom.Stone, blocks: 0);
        // a moulding under the gallery
        StoneMason.Block(carved, Rect(to, Gallery - 0.16, east, Gallery + 0.02), -0.1, 0.14, Gloom.Carved, Carved(0.10, 0.05, 0.004, place), mark++);

        // rails: up the first flight, up the second, along the gallery
        Rail(new(e0 - 0.10, s0 + 0.25, 0.20), new(e0 - 0.10, FlightFace - 0.05, Landing + 0.05), 0.95);
        Rail(new(e0 - 0.05, FlightFace + 0.02, Landing + 0.05), new(to, FlightFace + 0.02, Gallery), 0.95);
        Rail(new(to + 0.2, FlightFace + 0.02, Gallery), new(east - 0.2, FlightFace + 0.02, Gallery), 0.92);
        Newel(new(e0 - 0.10, s0 + 0.12), 0, 1.35);
        Newel(new(e0 - 0.08, FlightFace), Landing - 0.4, 1.62);
        Newel(new(to + 0.1, FlightFace), Gallery - 0.3, 1.45);
        // the grille at the foot of the stair
        var grille = On(new(0, s0 + 0.12), new(e0, s0 + 0.12), south);
        BuildGrille(() => Bars(Poly(new(0.10, 0.06), new(e0 - 0.32, 0.06), new(e0 - 0.32, 1.25), new((e0 - 0.2) / 2, 1.62), new(0.10, 1.25)), grille, 0, 0.19, 0.015));

        // the back wall with portraits and a red door on the gallery
        Vector2d a2 = new(0, BackWall), b2 = new(east, BackWall);
        var back = On(a2, b2, south);
        var red = Pointed(14.6, 0.62, Gallery, Gallery + 1.05);
        Skin(a2, b2, south, Rect(-0.1, 0, east + 0.1, HallHigh), new[] { red }, Gloom.Stone, 0.3);
        for (int i = 0; i < 6; i++)
            foreach (var p in Clip(Rect(13.98 + i * 0.207, Gallery, 14.18 + i * 0.207, 6), new[] { red })) StoneMason.Block(Of("wood-dark"), p, -0.2, -0.13, Vary(new Color(0.36f, 0.27f, 0.29f), 0.10), Carved(0.2, 0.012, 0.003, back), mark++);
        Portrait(back, new(4.9, 3.05), 0.50, 0.66, 1);
        Portrait(back, new(6.7, 3.75), 0.80, 1.08, 2);
        Portrait(back, new(8.6, 4.35), 0.86, 1.12, 3);
        Portrait(back, new(11.4, 4.45), 0.66, 0.86, 4);

        // the iron door; light creeps through the gap around it
        Pane(place, iron, -0.36, south, 1.7f);
        var leaf = Offset(iron, -0.045).First();
        foreach (var l in Clip(leaf, new[] { Rect(0, 0.05, 18, 4) })) StoneMason.Block(Of("iron"), l, -0.32, -0.24, new Color(0.62f, 0.60f, 0.64f), Carved(0.05, 0.02, 0.006, place), mark++);
        foreach (double x in new[] { 7.55, 7.85, 8.15, 8.45 })
            foreach (var l in Clip(leaf, new[] { Rect(x - 0.03, 0.05, x + 0.03, 4) })) StoneMason.Block(Of("iron"), l, -0.25, -0.20, DarkIron, Carved(0.3, 0.012, 0, place), mark++);
        foreach (double z in new[] { 0.45, 1.35 })
            foreach (var l in Clip(leaf, new[] { Rect(7, z, 9, z + 0.09) })) StoneMason.Block(Of("iron"), l, -0.24, -0.18, DarkIron, Carved(0.3, 0.012, 0, place), mark++);

        Lift();
        WallPier(new(12.75, FlightFace), south, 0, Gallery - 0.48, 0.24);
        WallPier(new(east - 0.25, FlightFace), south, 0, Gallery - 0.48, 0.24);
        foreach (double x in new[] { 3.4, 9.8, 16.8 }) WallPier(new(x, BackWall), south, x < 9 ? 1.1 : Gallery, 3.9, 0.24);
    }

    /// <summary>A rail of small pointed arches between two points, level or rising.</summary>
    private void Rail(Vector3d a, Vector3d b, double high)
    {
        var bin = Of("wall-stone-plain");
        double len = new Vector2d(b.x - a.x, b.y - a.y).Length, slope = (b.z - a.z) / len;
        Vector2d d = new Vector2d(b.x - a.x, b.y - a.y) / len, n = d.Perp;
        Vector3d Place(Vector3d p) => new(a.x + d.x * p.x + n.x * p.z, a.y + d.y * p.x + n.y * p.z, a.z + p.y + slope * p.x);
        int count = Math.Max(2, (int)Math.Round(len / 0.36));
        double w = len / count;
        for (int i = 0; i < count; i++)
        {
            double x = w * (i + 0.5);
            // the panel over the gap with its small arch, then a post
            foreach (var part in Minus(new[] { Rect(w * i, high - 0.42, w * (i + 1), high - 0.10) }, new[] { Pointed(x, w * 0.36, high - 0.6, high - 0.44) }))
                StoneMason.Block(bin, part, -0.035, 0.035, Vary(Gloom.Carved, 0.06), Carved(0.2, 0.008, 0, Place), mark++);
            StoneMason.Block(bin, Rect(w * i - 0.035, 0.12, w * i + 0.035, high - 0.40), -0.035, 0.035, Vary(Gloom.Carved, 0.08), Carved(0.2, 0.012, 0, Place), mark++);
        }
        StoneMason.Block(bin, Rect(0, 0, len, 0.13), -0.09, 0.09, Gloom.Carved, Carved(0.2, 0.025, 0.003, Place), mark++);
        StoneMason.Block(bin, Rect(-0.03, high - 0.11, len + 0.03, high), -0.10, 0.10, Vary(Gloom.Carved, 0.04), Carved(0.2, 0.035, 0.003, Place), mark++);
    }

    private void Newel(Vector2d at, double z, double high)
    {
        var bin = Of("wall-stone-plain");
        GeneralPolygon2d Square(double r) => Rect(at.x - r, at.y - r, at.x + r, at.y + r);
        StoneMason.Block(bin, Square(0.20), z, z + 0.22, Gloom.Carved, Carved(0.05, 0.03), mark++);
        StoneMason.Block(bin, Square(0.155), z + 0.22, z + high - 0.12, Vary(Gloom.Carved, 0.05), Carved(0.05, 0.025), mark++);
        StoneMason.Block(bin, Square(0.205), z + high - 0.12, z + high, Gloom.Carved, Carved(0.05, 0.04), mark++);
        Hunter3D.Ring(bin, new(at.x, at.y, z + high), new(at.x, at.y, z + high + 0.09), 0.05, 0.10, Gloom.Carved, 8);
        Hunter3D.Ring(bin, new(at.x, at.y, z + high + 0.09), new(at.x, at.y, z + high + 0.19), 0.10, 0.07, Gloom.Carved, 8);
        Hunter3D.Ring(bin, new(at.x, at.y, z + high + 0.19), new(at.x, at.y, z + high + 0.31), 0.07, 0.01, Gloom.Carved, 8);
    }

    /// <summary>Somebody of the family: a gilt frame, a dark ground, shoulders, a collar and a pale face, all in facets.</summary>
    private void Portrait(Func<Vector3d, Vector3d> place, Vector2d at, double w, double h, int who)
    {
        var plain = Of("plain");
        var outer = Rect(at.x - w / 2, at.y - h / 2, at.x + w / 2, at.y + h / 2);
        var inner = Rect(at.x - w * 0.37, at.y - h * 0.40, at.x + w * 0.37, at.y + h * 0.40);
        foreach (var f in Minus(new[] { outer }, new[] { inner })) StoneMason.Block(Of("brass"), f, 0.0, 0.10, Vary(new Color(0.44f, 0.44f, 0.44f), 0.06), Carved(0.01, 0.045, 0.008, place), mark++);
        void Fill(GeneralPolygon2d s, double z, Color c)
        {
            foreach (var q in Clip(s, new[] { inner }))
            {
                var m = Triangulate(q, 24, 0.012);
                if (m == null) continue;
                foreach (var t in m.Triangles)
                {
                    Vector3d P(int i) => place(new(m.Positions[i].x, m.Positions[i].y, z));
                    plain.Tri(P(t.a), P(t.b), P(t.c), place(new(0, 0, 1)) - place(Vector3d.Zero), Vary(c, 0.12));
                }
            }
        }
        Color ground = who % 2 == 0 ? new(0.36f, 0.30f, 0.25f) : new(0.28f, 0.31f, 0.27f), dress = who == 3 ? new(0.26f, 0.12f, 0.15f) : new(0.20f, 0.18f, 0.21f), skin = new(0.86f, 0.72f, 0.60f), hair = who == 1 ? new(0.46f, 0.42f, 0.38f) : new(0.16f, 0.11f, 0.09f);
        double u = h * 0.80;
        Vector2d head = at + new Vector2d(0.02 * w * (who % 3 - 1), u * 0.17);
        Fill(inner, 0.030, ground);
        Fill(Poly(at + new Vector2d(-w * 0.33, -u * 0.5), at + new Vector2d(w * 0.33, -u * 0.5), at + new Vector2d(w * 0.24, -u * 0.06), at + new Vector2d(w * 0.07, u * 0.03), at + new Vector2d(-w * 0.07, u * 0.03), at + new Vector2d(-w * 0.24, -u * 0.06)), 0.034, dress);
        Fill(Poly(at + new Vector2d(-w * 0.055, u * 0.04), at + new Vector2d(0, -u * 0.14), at + new Vector2d(w * 0.055, u * 0.04)), 0.038, new Color(0.60f, 0.57f, 0.50f));
        Fill(Disc(head + new Vector2d(0, u * 0.022), u * (who == 3 ? 0.135 : 0.115), 9), 0.040, hair);
        Fill(Poly(Enumerable.Range(0, 9).Select(i => head + new Vector2d(Math.Cos(i * Math.PI * 2 / 9 + 0.4) * u * 0.080, Math.Sin(i * Math.PI * 2 / 9 + 0.4) * u * 0.105)).ToArray()), 0.044, skin);
        if (who is 2 or 4) Fill(Poly(head + new Vector2d(-u * 0.06, -u * 0.045), head + new Vector2d(0, -u * 0.15), head + new Vector2d(u * 0.06, -u * 0.045)), 0.048, hair);
    }

    /// <summary>The lift: a cage of brass with a domed top in a dark shaft, a wheel on its gate, a steam pipe from above.</summary>
    private void Lift()
    {
        var brass = Of("brass");
        double x0 = 14.55, x1 = 16.35, y0 = FlightFace + 0.15, y1 = 15.1, cx = (x0 + x1) / 2, cy = (y0 + y1) / 2;
        StoneMason.Block(Of("iron"), Rect(x0 - 0.05, y0 - 0.05, x1 + 0.05, y1), 0.0, 0.10, DarkIron, Carved(0.3, 0.03, 0), mark++);
        foreach (double z in new[] { 0.10, 1.12, 1.72 })
            foreach (var f in Minus(new[] { Rect(x0, y0, x1, y1) }, new[] { Rect(x0 + 0.07, y0 + 0.07, x1 - 0.07, y1 - 0.07) })) StoneMason.Block(brass, f, z, z + 0.075, Clean, Carved(0.3, 0.015, 0), mark++);
        foreach (var c in new[] { new Vector2d(x0, y0), new(x1, y0), new(x0, y1), new(x1, y1), new(cx, y0) }) StoneMason.Block(brass, Disc(c, 0.045, 6), 0.05, 1.80, Clean, Carved(1, 0.01, 0), mark++);
        for (double x = x0 + 0.11; x < x1; x += 0.115)
            foreach (double y in new[] { y0, y1 }) Hunter3D.Ring(brass, new(x, y, 0.1), new(x, y, 1.78), 0.011, 0.011, Clean, 5);
        for (double y = y0 + 0.13; y < y1; y += 0.14)
            foreach (double x in new[] { x0, x1 }) Hunter3D.Ring(brass, new(x, y, 0.1), new(x, y, 1.78), 0.011, 0.011, Clean, 5);
        // lattice in the lower half
        for (int i = 0; i < 6; i++)
        {
            double a = x0 + (x1 - x0) * i / 6, b = x0 + (x1 - x0) * (i + 1) / 6;
            Hunter3D.Ring(brass, new(a, y0 - 0.02, 0.18), new(b, y0 - 0.02, 0.62), 0.009, 0.009, Clean, 4);
            Hunter3D.Ring(brass, new(b, y0 - 0.02, 0.18), new(a, y0 - 0.02, 0.62), 0.009, 0.009, Clean, 4);
        }
        // the dome
        const int n = 10;
        for (int i = 0; i < n; i++)
        {
            double t = i * Math.PI * 2 / n;
            Vector3d last = new(cx + Math.Cos(t) * 0.86, cy + Math.Sin(t) * 0.78, 1.80);
            for (int k = 1; k <= 5; k++)
            {
                double u = k * Math.PI / 10;
                var next = new Vector3d(cx + Math.Cos(t) * 0.86 * Math.Cos(u) + 0, cy + Math.Sin(t) * 0.78 * Math.Cos(u), 1.80 + 0.52 * Math.Sin(u));
                Hunter3D.Ring(brass, last, next, 0.018, 0.018, Clean, 5);
                last = next;
            }
        }
        Hunter3D.Ring(brass, new(cx, cy, 2.28), new(cx, cy, 2.44), 0.13, 0.08, Clean, 8);
        Wheel(new(cx, y0 - 0.07, 0.92), new(0, -1, 0), 0.23);
        Pipe(brass, 0.085, new(cx, cy, 2.40), new(cx, cy, 2.52), new(cx + 1.3, cy, 2.52), new(cx + 1.3, cy, 4.0));
        // the shaft behind it is dark
        foreach (var (a, b, o) in new[] { (new Vector2d(13.4, 15.2), new Vector2d(17.5, 15.2), new Vector2d(0, -1)), (new(13.5, FlightFace + 0.3), new(13.5, 15.2), new(1, 0)), (new(17.4, 15.2), new(17.4, FlightFace + 0.3), new(-1, 0)) })
            Skin(a, b, o, Rect(0, -0.1, (b - a).Length, 2.8), Array.Empty<GeneralPolygon2d>(), Shade(Gloom.Stone, 0.45), blocks: 0.1);
        StoneMason.Block(Of("step"), Rect(13.4, 13.2, 17.5, 15.2), -0.2, 0.04, Shade(Gloom.Slab, 0.6), Carved(0.3, 0.02, 0.004), mark++);
    }

    private void Wheel(Vector3d at, Vector3d axis, double r)
    {
        var brass = Of("brass");
        var u = axis.Cross(new Vector3d(0, 0, 1)).Normalized;
        var v = axis.Cross(u);
        const int n = 14;
        Vector3d P(double t, double far) => at + u * (Math.Cos(t) * far) + v * (Math.Sin(t) * far);
        for (int i = 0; i < n; i++) Hunter3D.Ring(brass, P(i * Math.PI * 2 / n, r), P((i + 1) * Math.PI * 2 / n, r), 0.021, 0.021, Clean, 5);
        for (int i = 0; i < 6; i++) Hunter3D.Ring(brass, at, P(i * Math.PI / 3, r), 0.014, 0.014, Clean, 5);
        Hunter3D.Ring(brass, at - axis * 0.03, at + axis * 0.05, 0.05, 0.04, Clean, 8);
    }

    /// <summary>A pipe along a line, with rounded corners and a flange before and behind each.</summary>
    private void Pipe(MeshBin bin, double r, params Vector3d[] way)
    {
        const int n = 10, bends = 4;
        double turn = r * 2.4;
        var last = way[0];
        Flange(way[0], (way[1] - way[0]).Normalized);
        for (int i = 1; i < way.Length; i++)
        {
            var d = (way[i] - way[i - 1]).Normalized;
            if (i == way.Length - 1) { Hunter3D.Ring(bin, last, way[i], r, r, Clean, n); Flange(way[i], d); break; }
            var e = (way[i + 1] - way[i]).Normalized;
            Vector3d a = way[i] - d * turn, b = way[i] + e * turn;
            Hunter3D.Ring(bin, last, a, r, r, Clean, n);
            Flange(a, d);
            var p = a;
            for (int k = 1; k <= bends; k++)
            {
                double t = k / (double)bends;
                var q = a * ((1 - t) * (1 - t)) + way[i] * (2 * t * (1 - t)) + b * (t * t);
                var over = (q - p).Normalized * (r * 0.18);
                Hunter3D.Ring(bin, p - over, q + over, r, r, Clean, n);
                p = q;
            }
            Flange(b, e);
            last = b;
        }
        void Flange(Vector3d at, Vector3d d)
        {
            Hunter3D.Ring(bin, at - d * 0.035, at + d * 0.035, r * 1.28, r * 1.28, new Color(0.52f, 0.50f, 0.48f), n);
        }
    }

    // ---------------------------------------------------------------- east

    private void HallEast()
    {
        Vector2d a = new(east + 0.02, BackWall), b = new(east + 0.02, 0), o = new(-1, 0);
        var place = On(a, b, o);
        double U(double y) => BackWall - y;
        GeneralPolygon2d garden = Pointed(U(2.5), 1.1, 0, 1.55), library = Pointed(U(9.5), 0.95, 0, 1.25), balcony = Pointed(U(6.1), 0.75, 2.9, 4.0);
        Skin(a, b, o, Rect(0, -0.1, BackWall, HallHigh), new[] { garden, library, balcony }, Gloom.Stone);
        // through the arch the conservatory
        Pane(place, Rect(U(5.2), -0.3, U(-0.2), 3.6), -3.0, o, 0.95f);
        StoneMason.Block(Of("step"), Rect(east + 0.02, 1.4, east + 2.6, 3.6), -0.1, 0.05, Shade(Gloom.Slab, 0.8), Carved(0.1, 0.03, 0.006), mark++);
        Pane(place, balcony, -0.5, o, 0.10f);
        Rail(new(east - 0.12, 5.2, 2.88), new(east - 0.12, 7.0, 2.88), 0.62);
        StoneMason.Block(Of("wall-stone-plain"), Rect(U(7.1), 2.68, U(5.1), 2.88), -0.1, 0.26, Gloom.Carved, Carved(0.06, 0.05, 0.004, place), mark++);
        // the library's door, bolted from the other side; later it stands open, and behind it is the library's light
        var straight = place;
        if (unbolted)
        {
            double hinge = U(9.5) + 0.95, cos = Math.Cos(1.15), sin = Math.Sin(1.15);
            place = p => straight(new(hinge + (p.x - hinge) * cos - (p.z + 0.26) * sin, p.y, -0.26 + (p.x - hinge) * sin + (p.z + 0.26) * cos));
            Pane(straight, library, -1.4, o, 0.30f);
        }
        var leaf = Offset(library, -0.02).First();
        for (int i = 0; i < 7; i++)
            foreach (var p in Clip(leaf, new[] { Rect(U(9.5) - 0.95 + i * 0.272, 0.04, U(9.5) - 0.95 + i * 0.272 + 0.265, 4) })) StoneMason.Block(Of("wood-dark"), p, -0.30, -0.22, Vary(HallWood, 0.14), Carved(0.2, 0.012, 0.004, place), mark++);
        foreach (double z in new[] { 0.42, 1.45 })
            foreach (var p in Clip(leaf, new[] { Rect(0, z, 18, z + 0.10) })) StoneMason.Block(Of("iron"), p, -0.23, -0.19, DarkIron, Carved(0.3, 0.010, 0, place), mark++);
        Hunter3D.Ring(Of("brass"), place(new(U(9.5) - 0.62, 1.0, -0.2)), place(new(U(9.5) - 0.62, 1.0, -0.12)), 0.05, 0.035, Clean, 8);
        place = straight;
        foreach (double y in new[] { 0.35, 4.45, 7.8, 11.4 }) WallPier(new(east, y), o, 0, 2.62, 0.30);
        // steam pipes from the lift down the wall
        Pipe(Of("brass"), 0.10, new(east - 0.17, 12.4, 0.35), new(east - 0.17, 11.95, 0.35), new(east - 0.17, 11.95, 6.4));
        Portrait(place, new(U(12.4), 2.0), 0.6, 0.8, 2);
    }

    // ---------------------------------------------------------------- the vault, and what lies about

    private void HallVault()
    {
        var bin = Of("rib");
        var dark = Shade(Gloom.Carved, 0.86);
        // across the room
        foreach (double y in new[] { 4.75, 7.45, 10.9 }) Rib(bin, new(0.12, y), new(east - 0.12, y), 2.94, 6.0, 0.34, 0.40, dark);
        // along the walls, over the windows and the arches
        foreach (double x in new[] { 0.10, east - 0.10 })
            foreach (var (y0, y1) in new[] { (0.35, 4.75), (4.75, 7.45), (7.45, 10.75), (10.9, BackWall) }) Rib(bin, new(x, y0), new(x, y1), 2.94, 2.75, 0.16, 0.26, dark);
        // diagonals from the piers into the vault
        foreach (var (y0, y1) in new[] { (4.75, 7.45), (7.45, 10.9), (10.9, 7.45), (7.45, 4.75) })
            foreach (int s in new[] { 0, 1 }) Rib(bin, new(s == 0 ? 0.15 : east - 0.15, y0), new(s == 0 ? 9 : 9.0, y1 + (y1 - y0) * 0.6), 2.94, 5.6, 0.22, 0.26, dark, half: true);
        // along the back wall
        Rib(bin, new(0.12, BackWall - 0.12), new(east - 0.12, BackWall - 0.12), 2.94, 6.0, 0.30, 0.34, dark);
        // the cells between them: a barrel along the room, crossed by one behind each window, wherever the picture may reach
        var cells = Of("rib");
        double[] bays = { 0.35, 4.75, 7.45, 10.75, BackWall };
        const int along = 14, up = 16;
        const double top = 1.30;
        for (int s = 0; s < 2; s++)
            for (int b = 0; b + 1 < bays.Length; b++)
            {
                double w = (bays[b + 1] - bays[b]) / 2;
                double Far(double t, double half) => half * (1 - Math.Cos(t)) / (1 - Math.Cos(top));
                Vector3d At(int i, int j)
                {
                    double t = top * j / up, x = Far(t, 9.05), u = i <= along / 2 ? top * i / (along / 2) : top * (along - i) / (along / 2), y = i <= along / 2 ? bays[b] + Far(u, w) : bays[b + 1] - Far(u, w);
                    double z = 3.05 + Math.Max(6.0 * Math.Sin(t) / Math.Sin(top), 2.75 * Math.Sin(u) / Math.Sin(top)) + 0.10;
                    return new(s == 0 ? x : east - x, y, z + 0.03 * StoneMason.Noise(x * 1.3, y * 1.3, 4));
                }
                for (int i = 0; i < along; i++)
                    for (int j = 0; j < up; j++)
                    {
                        Vector3d p = At(i, j), q = At(i + 1, j), r = At(i + 1, j + 1), v = At(i, j + 1);
                        var inward = new Vector3d(9, (bays[b] + bays[b + 1]) / 2, 2) - p;
                        var c = Vary(Shade(Gloom.Stone, 0.80), 0.08);
                        cells.Tri(p, q, r, inward, c);
                        cells.Tri(p, r, v, inward, c);
                    }
            }
    }

    private void HallThings()
    {
        var plain = Of("plain");
        var wood = Of("wood-dark");
        var brass = Of("brass");
        // luggage that nobody fetched, at the foot of the stair and by the front door
        void Case(Vector2d at, double turn, double w, double d, double z, double h, Color c)
        {
            Vector2d u = new(Math.Cos(turn), Math.Sin(turn)), v = u.Perp;
            GeneralPolygon2d Box(double a, double b) => Poly(at - u * a - v * b, at + u * a - v * b, at + u * a + v * b, at - u * a + v * b);
            StoneMason.Block(plain, Box(w / 2, d / 2), z, z + h, c, Carved(0.05, 0.02, 0.006), mark++);
            foreach (double k in new[] { -0.28, 0.28 })
            {
                var m = at + u * (w * k);
                StoneMason.Block(plain, Poly(m - u * 0.025 - v * (d / 2 + 0.012), m + u * 0.025 - v * (d / 2 + 0.012), m + u * 0.025 + v * (d / 2 + 0.012), m - u * 0.025 + v * (d / 2 + 0.012)), z - 0.002, z + h + 0.012, new Color(0.20f, 0.13f, 0.09f), Carved(1, 0.006, 0), mark++);
            }
            Hunter3D.Ring(brass, new((at - v * (d / 2 + 0.01)).x, (at - v * (d / 2 + 0.01)).y, z + h * 0.62), new((at - v * (d / 2 + 0.03)).x, (at - v * (d / 2 + 0.03)).y, z + h * 0.62), 0.03, 0.025, Clean, 6);
        }
        Color oxblood = new(0.42f, 0.16f, 0.13f), tan = new(0.52f, 0.33f, 0.19f), moss = new(0.26f, 0.27f, 0.20f);
        Case(new(4.15, 13.0), 0.05, 0.70, 0.34, 0.06, 0.42, oxblood);
        Case(new(4.95, 13.02), -0.08, 0.62, 0.32, 0.06, 0.30, tan);
        Case(new(4.92, 13.04), 0.10, 0.50, 0.28, 0.37, 0.20, moss);
        Case(new(5.65, 13.06), 0.2, 0.44, 0.24, 0.06, 0.26, tan);
        Case(new(0.28, 5.55), 1.62, 0.66, 0.30, 0.06, 0.44, oxblood);
        // coats on hooks between door and window
        var west = On(new(0, 0), new(0, BackWall), new(1, 0));
        StoneMason.Block(wood, Rect(5.45, 1.62, 6.85, 1.74), 0, 0.06, HallWood, Carved(0.2, 0.012, 0, west), mark++);
        int coat = 0;
        foreach (double y in new[] { 5.75, 6.15, 6.6 })
        {
            Hunter3D.Ring(brass, west(new(y, 1.68, 0.05)), west(new(y, 1.70, 0.15)), 0.015, 0.02, Clean, 5);
            Color c = coat switch { 0 => new(0.56f, 0.46f, 0.36f), 1 => new(0.30f, 0.32f, 0.22f), _ => new(0.20f, 0.17f, 0.22f) };
            double w = 0.13 + 0.03 * coat, low = 0.62 + 0.08 * (coat++ % 2);
            const int folds = 7;
            for (int i = 0; i < folds; i++)
            {
                double Z(int k) => 0.06 + (k % 2 == 0 ? 0.09 : 0.03);
                double X(int k, double wide) => y + wide * (2.0 * k / folds - 1);
                Vector3d t0 = west(new(X(i, w * 0.45), 1.66, 0.10)), t1 = west(new(X(i + 1, w * 0.45), 1.66, 0.10)), m0 = west(new(X(i, w), 1.35, Z(i))), m1 = west(new(X(i + 1, w), 1.35, Z(i + 1))), b0 = west(new(X(i, w * 1.15), low, Z(i))), b1 = west(new(X(i + 1, w * 1.15), low, Z(i + 1)));
                plain.Tri(t0, t1, m1, new(1, 0, 0.3), Vary(c, 0.12));
                plain.Tri(t0, m1, m0, new(1, 0, 0.3), Vary(c, 0.12));
                plain.Tri(m0, m1, b1, new(1, 0, 0), Vary(c, 0.12));
                plain.Tri(m0, b1, b0, new(1, 0, 0), Vary(c, 0.12));
            }
        }
        // an urn with a dead plant on the landing, letters and plaster on the floor
        Vector3d urn = new(0.7, 14.7, Landing);
        foreach (var (z0, z1, r0, r1) in new[] { (0.0, 0.08, 0.20, 0.20), (0.08, 0.20, 0.10, 0.12), (0.20, 0.50, 0.12, 0.25), (0.50, 0.58, 0.28, 0.28) }) Hunter3D.Ring(Of("wall-stone-plain"), urn + new Vector3d(0, 0, z0), urn + new Vector3d(0, 0, z1), r0, r1, Gloom.Carved, 9);
        for (int i = 0; i < 16; i++)
        {
            double t = i * 2.4, far = 0.12 + 0.30 * rng.NextDouble(), up = 0.55 + 0.75 * rng.NextDouble();
            Bar(plain, urn + new Vector3d(0, 0, 0.55), urn + new Vector3d(Math.Cos(t) * far, Math.Sin(t) * far, 0.5 + up), 0.008, new Color(0.17f, 0.16f, 0.10f));
        }
        const double floor = 0.068;
        var ring = sim.Level.OuterBoundary;
        double Free(Vector2d p) => Math.Min(Math.Sqrt(ring.DistanceSquared(p)), whole.Values.Min(q => Math.Sqrt(q.Outer.DistanceSquared(p))));
        bool Inside(Vector2d p) => ring.Contains(p) && !whole.Values.Any(q => q.Outer.Contains(p));
        for (int i = 0; i < 1100; i++)
        {
            var p = new Vector2d(18 * rng.NextDouble(), 13 * rng.NextDouble());
            double s = 0.02 + 0.08 * Math.Pow(rng.NextDouble(), 3);
            if (!Inside(p) || Free(p) is < 0.04 or > 0.32) continue;
            StoneMason.Block(Of("wall-stone-plain"), Disc(p, s, 5, rng.NextDouble() * 6), 0, floor + s * (0.6 + 0.7 * rng.NextDouble()), Vary(Gloom.Carved, 0.2), new StoneMason.Cut { Bevel = s * 0.3, Relief = 0, MaxArea = 1, Tilt = 0.35, AllSides = true }, mark++);
        }
        for (int i = 0; i < 70; i++)
        {
            bool letter = i % 3 == 0;
            var p = new Vector2d(0.4 + 17.2 * rng.NextDouble(), 0.4 + 12.2 * rng.NextDouble());
            if (!Inside(p) || Free(p) > 1.6) continue;
            double t = rng.NextDouble() * 7, s = letter ? 0.10 : 0.06;
            Vector2d u = new Vector2d(Math.Cos(t), Math.Sin(t)) * s, v = u.Perp * (letter ? 0.68 : 0.5);
            var c = letter ? Vary(new Color(0.60f, 0.57f, 0.48f), 0.12) : Vary(new Color(0.33f, 0.24f, 0.13f), 0.25);
            Vector3d P(Vector2d q, double z) => new(q.x, q.y, floor + 0.006 + z);
            plain.Tri(P(p - u - v, 0), P(p + u - v, letter ? 0.012 : 0.02), P(p + u + v, 0), new(0, 0, 1), c);
            plain.Tri(P(p - u - v, 0), P(p + u + v, 0), P(p - u + v, letter ? 0.004 : 0.02), new(0, 0, 1), c);
        }
        // the south side: a low kerb with a pipe on it, so that nothing covers the fight
        for (double x = -0.3; x < east + 0.3; x += 1.5) StoneMason.Block(Of("wall-stone-plain"), Rect(x + 0.006, -0.42, x + 1.494, -0.04), -0.3, 0.24, Vary(Gloom.Stone, 0.08), Carved(0.1, 0.04, 0.012), mark++);
        Pipe(brass, 0.085, new(-0.3, -0.24, 0.40), new(5.0, -0.24, 0.40), new(5.0, -0.24, -0.6));
        Pipe(brass, 0.085, new(east + 0.3, -0.24, 0.40), new(12.6, -0.24, 0.40), new(12.6, -0.24, -0.6));
    }

    private Node3D? south;
    private float southAt;

    /// <summary>
    /// The fight is seen from the south, so there is no wall there. The quiet camera that turns towards a door would look past the end of the room into
    /// nothing: only for it this wall stands, and it is gone as soon as the camera is outside (<see cref="Seen"/>).
    /// </summary>
    private void South(double at, double wide, double high, Color colour, double[] piers, bool sides = true)
    {
        var others = new Dictionary<string, MeshBin>(hall);
        hall.Clear();
        Skin(new(wide, at), new(0, at), new(0, 1), Rect(-0.4, -0.1, wide + 0.4, high), Array.Empty<GeneralPolygon2d>(), colour);
        // the side walls end at the kerb
        if (sides) Skin(new(wide + 0.02, 0), new(wide + 0.02, at - 0.05), new(-1, 0), Rect(0, -0.1, 0.05 - at, high), Array.Empty<GeneralPolygon2d>(), colour);
        if (sides) Skin(new(-0.02, at - 0.05), new(-0.02, 0), new(1, 0), Rect(0, -0.1, 0.05 - at, high), Array.Empty<GeneralPolygon2d>(), colour);
        foreach (double x in piers) WallPier(new(x, at), new(0, 1), 0, 2.62, 0.30);
        southAt = (float)at;
        AddChild(south = new Node3D { Visible = false });
        foreach (var (skin, bin) in hall) Put(bin, Surfaces.Of(skin, 0.12f), south);
        hall.Clear();
        foreach (var (skin, bin) in others) hall[skin] = bin;
    }

    /// <summary>Before every picture, with the place of the camera.</summary>
    public void Seen(Vector3 camera)
    {
        if (south != null) south.Visible = -camera.Z > southAt + 0.15f;
        loose.SetShaderParameter("figures", wall.GetShaderParameter("figures"));
    }

    /// <summary>Where the beams meet the ground the windows lie on it, the more blurred the farther they were thrown. A shader asks for every place whether the way back goes through the glass.</summary>
    private void LightOnFloor(Vector3d way)
    {
        way = way.Normalized;
        var m = new ShaderMaterial { Shader = GD.Load<Shader>("res://Room3D/windowlight.gdshader") };
        m.SetShaderParameter("windows", westWindows.Select(w => new Vector4((float)-w.Middle, (float)w.Half, (float)w.Foot, (float)w.Spring)).ToArray());
        m.SetShaderParameter("way", MeshBin.ToGodot(way));
        m.SetShaderParameter("tint", Gloom.FogBright);
        var node = new MeshInstance3D { Mesh = new QuadMesh { Size = new Vector2(12, 13) }, Position = MeshBin.ToGodot(new Vector3d(6, 6.5, 0.084)), RotationDegrees = new Vector3(-90, 0, 0), MaterialOverride = m, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        AddChild(node);
    }

    private void HallAir()
    {
        Vector3d way = new(0.80, -0.20, -0.52);
        AddChild(Gloom.Shafts(0, westWindows, way, 7.5, 0.75f));
        LightOnFloor(way);
        AddChild(Gloom.Roll(new(-0.2, 3.0, 0.1), 4.4, 1.7, 1.3f));
        AddChild(Gloom.Roll(new(-1.6, 3.0, 0.4), 2.2, 2.6, 1.4f));
        AddChild(Gloom.Dusk(new(9, -6, 7)));
        // what seeps in at the openings
        AddChild(Gloom.Seep(new(0.7, 3.0, 1.3), 1.9f, 5.0f));
        AddChild(Gloom.Seep(new(0.5, 6.1, 3.3), 1.3f, 3.2f));
        AddChild(Gloom.Seep(new(0.5, 9.0, 4.0), 1.0f, 3.0f));
        AddChild(Gloom.Seep(new(0.6, 12.6, 3.4), 1.3f, 3.4f));
        // the stair is what the eye goes to first
        AddChild(Gloom.Seep(new(1.7, 11.6, 2.6), 1.5f, 3.4f));
        AddChild(Gloom.Seep(new(8.0, 12.85, 0.35), 1.2f, 1.9f));
        AddChild(Gloom.Seep(new(17.6, 2.5, 1.2), 1.4f, 4.2f));
        // the glass house lights the floor in front of its arch, so that one sees from across the hall that it stands open
        var out1 = MeshBin.ToGodot(new Vector3d(east + 2.6, 2.5, 2.9));
        var gleam = new SpotLight3D { LightColor = Gloom.FogBright, LightEnergy = StrongLight.Runs ? 9 : 4, SpotRange = 11, SpotAngle = 34, SpotAttenuation = 0.8f, LightVolumetricFogEnergy = 1.2f, ShadowEnabled = false };
        AddChild(gleam);
        gleam.LookAtFromPosition(out1, MeshBin.ToGodot(new Vector3d(east - 3.2, 3.1, 0)), Vector3.Up);
        // dust
        AddChild(Picture.Dust(new CpuParticles3D
        {
            Amount = 160, Lifetime = 9, Preprocess = 9, Position = MeshBin.ToGodot(new Vector3d(7, 7.0, 2.2)), EmissionShape = CpuParticles3D.EmissionShapeEnum.Box, EmissionBoxExtents = new Vector3(7f, 2.0f, 6),
            Gravity = new Vector3(0.012f, -0.008f, 0), InitialVelocityMin = 0.02f, InitialVelocityMax = 0.10f, Direction = new Vector3(1, 0.3f, 0.2f), Spread = 90,
            Mesh = new QuadMesh { Size = new Vector2(0.011f, 0.011f) },
            MaterialOverride = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, AlbedoColor = new Color(0.86f, 0.90f, 0.62f, 0.35f) },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        }));
    }
}
