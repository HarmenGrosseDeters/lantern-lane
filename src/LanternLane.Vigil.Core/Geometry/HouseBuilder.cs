using gs;
using g3;

namespace LanternLane.Vigil.Core.Geometry;

/// <summary>What a facet of a house is made of; the display gives each its own colour and shader.</summary>
public enum HousePart { Stone, Wall, Timber, Roof, RoofDark, Glass, Door, DarkGlass }

public readonly record struct HouseFacet(Vector3d A, Vector3d B, Vector3d C, Vector3d Outward, HousePart Part, float Shade)
{
    /// <summary>A colour of its own (0..1), such as ivy or a wood stack; without it the colour of the part serves.</summary>
    public Vector3f? Tint { get; init; }
}

/// <summary>How much of the wished roof could be built. Anything but <see cref="Full"/> is a fallback.</summary>
public enum HouseRoof { Full, Hipped, NoOverhang, Flat }

/// <summary>One block of a house: a floor plan in metres (x east, y north), outer ring counter-clockwise, holes clockwise.</summary>
public sealed record HouseBlock(Vector2d[] Outline)
{
    public Vector2d[][] Holes { get; init; } = Array.Empty<Vector2d[]>();
    public double WallHeight { get; init; } = 3.0;
    /// <summary>Roof rise per metre inwards.</summary>
    public double Slope { get; init; } = 1.0;
    public double Overhang { get; init; } = 0.35;
    /// <summary>Outer edges (edge i starts at Outline[i]) that end in a gable instead of a hip.</summary>
    public int[] Gables { get; init; } = Array.Empty<int>();
    /// <summary>Outer edge with the door, -1 for none.</summary>
    public int Door { get; init; } = -1;
    public bool Chimney { get; init; }
    public bool Windows { get; init; } = true;
    /// <summary>Share of the windows without a light, chosen by <see cref="Seed"/>.</summary>
    public double DarkWindows { get; init; }
    public bool HalfTimbered { get; init; }
    /// <summary>How far the roof has sunk in its middle, in metres.</summary>
    public double Sag { get; init; }
    public int Seed { get; init; }
    /// <summary>Stonework, timber frame, shingles, deep windows and the traces of its people; null builds the plain house.</summary>
    public HouseDetail? Detail { get; init; }
}

public sealed class BuiltBlock
{
    public List<HouseFacet> Facets { get; } = new();
    /// <summary>The walls seen from above, for rules that need them: outer ring counter-clockwise, holes clockwise. Not convex for most plans.</summary>
    public GeneralPolygon2d Footprint { get; internal set; } = null!;
    public HouseRoof Roof { get; internal set; }
    /// <summary>The closed roof solid, null for a flat roof.</summary>
    public DMesh3? RoofSolid { get; internal set; }
    public int GablesBuilt { get; internal set; }
    public double Top { get; internal set; }
    /// <summary>Where the smoke comes out.</summary>
    public Vector3d? ChimneyTop { get; internal set; }
    public string Refusal { get; internal set; } = "";
}

/// <summary>
/// Turns floor plans into houses: a bevelled stone footing, walls with windows and a door, and a hip or gable roof with an overhang
/// from the straight skeleton of the plan (<see cref="PolygonRoofGenerator"/>). A plan the roof generator refuses gets a simpler roof,
/// never a broken one.
/// </summary>
public static partial class HouseBuilder
{
    private const double Course = 0.34, Lip = 0.055, Footing = 0.45;

    public static BuiltBlock Build(HouseBlock block, StraightSkeleton2dOptions? skeleton = null)
    {
        Check(block);
        var house = new BuiltBlock { Footprint = Polygon(block.Outline, block.Holes) };
        if (block.Detail == null)
        {
            AddFooting(house, block);
            AddWalls(house, block);
            AddRoof(house, block, skeleton);
        }
        else
        {
            // eaves and gutters of a low house must not reach out at head height
            if (block.WallHeight - block.Overhang * block.Slope < HeadHeight + 0.2) block = block with { Overhang = Math.Min(block.Overhang, 0.1) };
            AddDetailedWalls(house, block, block.Detail);
            AddRoof(house, block, skeleton);
        }
        Darken(house, block);
        if (block.Sag > 0) Sag(house, block);
        else if (block.Detail != null) Sag(house, block with { Sag = 0.16 });
        return house;
    }

    private static void Check(HouseBlock b)
    {
        if (b.Outline.Length < 3 || Area(b.Outline) <= 0) throw new ArgumentException("The outline must run counter-clockwise.");
        if (b.Holes.Any(h => h.Length < 3 || Area(h) >= 0)) throw new ArgumentException("Holes must run clockwise.");
        var rings = b.Holes.Prepend(b.Outline).ToArray();
        if (!double.IsFinite(b.WallHeight) || b.WallHeight <= 0 || !double.IsFinite(b.Slope) || b.Slope <= 0 || !double.IsFinite(b.Overhang) || b.Overhang < 0)
            throw new ArgumentException("Wall height and slope must be positive, the overhang not negative.");
        if (rings.Any(r => r.Any(p => !p.IsFinite))) throw new ArgumentException("A corner is not a finite number.");
        if (b.Door >= b.Outline.Length) throw new ArgumentException("The door names a wall that does not exist.");
        var walls = rings.SelectMany((r, k) => r.Select((p, i) => (Ring: k, I: i, N: r.Length, Wall: new Segment2d(p, r[(i + 1) % r.Length])))).ToArray();
        if (walls.Any(w => w.Wall.Length < 0.01)) throw new ArgumentException("Two neighbouring corners lie in the same place.");
        for (int i = 0; i < walls.Length; i++)
            for (int j = i + 1; j < walls.Length; j++)
            {
                var (v, w) = (walls[i], walls[j]);
                bool neighbours = v.Ring == w.Ring && (w.I == v.I + 1 || v.I == 0 && w.I == w.N - 1);
                if (!neighbours && v.Wall.Intersects(w.Wall)) throw new ArgumentException("Two walls cross or touch.");
            }
        if (b.Holes.Any(h => !new Polygon2d(b.Outline).Contains(h[0]))) throw new ArgumentException("A hole lies outside the outline.");
    }

    private static double Area(Vector2d[] p)
    {
        double a = 0;
        for (int i = 0; i < p.Length; i++) a += p[i].x * p[(i + 1) % p.Length].y - p[(i + 1) % p.Length].x * p[i].y;
        return a / 2;
    }

    private static GeneralPolygon2d Polygon(Vector2d[] outer, Vector2d[][] holes)
    {
        var g = new GeneralPolygon2d(new Polygon2d(outer));
        foreach (var h in holes) g.AddHole(new Polygon2d(h), false, false);
        return g;
    }

    /// <summary>Moves a ring outwards (to the right of its direction) with mitred corners; null if the result crosses itself.</summary>
    internal static Vector2d[]? Grow(Vector2d[] ring, double by)
    {
        if (by == 0) return ring;
        int n = ring.Length;
        var res = new Vector2d[n];
        for (int i = 0; i < n; i++)
        {
            var d0 = (ring[i] - ring[(i + n - 1) % n]).Normalized;
            var d1 = (ring[(i + 1) % n] - ring[i]).Normalized;
            Vector2d n0 = new(d0.y, -d0.x), n1 = new(d1.y, -d1.x);
            double k = 1 + n0.Dot(n1);
            if (k < 0.2) return null;   // a spike: the mitre would run far away
            res[i] = ring[i] + (n0 + n1) * (by / k);
        }
        // every edge keeps its direction, and no two edges that do not touch cross
        for (int i = 0; i < n; i++)
        {
            if ((res[(i + 1) % n] - res[i]).Dot(ring[(i + 1) % n] - ring[i]) <= 0) return null;
            for (int j = i + 2; j < n; j++)
                if ((j + 1) % n != i && Cross(res[i], res[(i + 1) % n], res[j], res[(j + 1) % n])) return null;
        }
        return res;
    }

    private static bool Cross(Vector2d a, Vector2d b, Vector2d c, Vector2d d)
    {
        static double Side(Vector2d p, Vector2d q, Vector2d r) => (q - p).DotPerp(r - p);
        // the boxes too, or two edges far apart on one line would count as crossing
        static bool Meet(double p, double q, double r, double s) => Math.Max(Math.Min(p, q), Math.Min(r, s)) <= Math.Min(Math.Max(p, q), Math.Max(r, s));
        return Meet(a.x, b.x, c.x, d.x) && Meet(a.y, b.y, c.y, d.y) && Side(a, b, c) * Side(a, b, d) <= 0 && Side(c, d, a) * Side(c, d, b) <= 0;
    }

    /// <summary>All rings of the plan moved by the same distance, or null if one of them fails.</summary>
    private static (Vector2d[] Outer, Vector2d[][] Holes)? GrowAll(HouseBlock b, double by)
    {
        var outer = Grow(b.Outline, by);
        var holes = b.Holes.Select(h => Grow(h, by)).ToArray();
        if (outer == null || holes.Any(h => h == null)) return null;
        for (int h = 0; h < holes.Length; h++)
        {
            var others = holes.Where((_, i) => i > h).Append(outer);
            foreach (var other in others)
                for (int i = 0; i < holes[h]!.Length; i++)
                    for (int j = 0; j < other!.Length; j++)
                        if (Cross(holes[h]![i], holes[h]![(i + 1) % holes[h]!.Length], other[j], other[(j + 1) % other.Length])) return null;
        }
        return (outer, holes!);
    }

    private static void Tri(BuiltBlock h, Vector3d a, Vector3d b, Vector3d c, Vector3d outward, HousePart part, float shade = 1) =>
        h.Facets.Add(new HouseFacet(a, b, c, outward, part, shade));

    private static void Quad(BuiltBlock h, Vector3d a, Vector3d b, Vector3d c, Vector3d d, Vector3d outward, HousePart part, float shade = 1)
    {
        Tri(h, a, b, c, outward, part, shade);
        Tri(h, a, c, d, outward, part, shade);
    }

    private static Vector3d At(Vector2d p, double z) => new(p.x, p.y, z);

    /// <summary>A box along the line from p to q, such as a beam.</summary>
    private static void Beam(BuiltBlock h, Vector3d p, Vector3d q, double wide, double high, HousePart part)
    {
        var d = q - p;
        if (d.Length < 1e-6) return;
        d.Normalize();
        var side = Math.Abs(d.z) > 0.99 ? new Vector3d(1, 0, 0) : d.Cross(new Vector3d(0, 0, 1)).Normalized;
        var up = side.Cross(d).Normalized;
        Vector3d s = side * (wide / 2), u = up * (high / 2);
        var a = new[] { p - s - u, p + s - u, p + s + u, p - s + u };
        var b = new[] { q - s - u, q + s - u, q + s + u, q - s + u };
        var outs = new[] { -up, side, up, -side };
        for (int i = 0; i < 4; i++) Quad(h, a[i], a[(i + 1) % 4], b[(i + 1) % 4], b[i], outs[i], part);
        Quad(h, a[0], a[1], a[2], a[3], -d, part);
        Quad(h, b[0], b[1], b[2], b[3], d, part);
    }

    /// <summary>A stone footing a little wider than the walls, with a bevelled upper edge.</summary>
    private static void AddFooting(BuiltBlock h, HouseBlock b)
    {
        const double edge = 0.12;
        var wide = GrowAll(b, edge);
        if (wide == null) return;
        var rings = wide.Value.Holes.Prepend(wide.Value.Outer).ToArray();
        foreach (var ring in rings)
            Walls(h, ring, 0, Footing - edge, HousePart.Stone);
        var bevel = PolygonRoofGenerator.GenerateBevel(Polygon(wide.Value.Outer, wide.Value.Holes), edge);
        if (!bevel.Ok) return;
        var m = bevel.Mesh!;
        foreach (int t in m.TriangleIndices())
        {
            if (m.GetTriangleGroup(t) == PolygonRoofGenerator.BottomCapGroupId) continue;
            Vector3d a = default, p = default, c = default;
            m.GetTriVertices(t, ref a, ref p, ref c);
            var lift = new Vector3d(0, 0, Footing - edge);
            Tri(h, a + lift, p + lift, c + lift, m.GetTriNormal(t), HousePart.Stone, 1.15f);
        }
    }

    private static void Walls(BuiltBlock h, Vector2d[] ring, double z0, double z1, HousePart part)
    {
        for (int i = 0; i < ring.Length; i++)
        {
            Vector2d a = ring[i], c = ring[(i + 1) % ring.Length];
            var n = new Vector3d(c.y - a.y, a.x - c.x, 0).Normalized;
            Quad(h, At(a, z0), At(c, z0), At(c, z1), At(a, z1), n, part);
        }
    }

    private static void AddWalls(BuiltBlock h, HouseBlock b)
    {
        double top = b.WallHeight;
        var rings = b.Holes.Prepend(b.Outline).ToArray();
        for (int r = 0; r < rings.Length; r++)
        {
            var ring = rings[r];
            Walls(h, ring, 0, top, HousePart.Wall);
            for (int i = 0; i < ring.Length; i++)
            {
                Vector2d a = ring[i], c = ring[(i + 1) % ring.Length];
                var d = c - a;
                double len = d.Length;
                d /= len;
                var n = new Vector2d(d.y, -d.x);
                // corner post, only at real corners and not at the many steps of a round end
                var prev = (a - ring[(i + ring.Length - 1) % ring.Length]).Normalized;
                if (prev.Dot(d) < 0.85) Beam(h, At(a, Footing), At(a, top), 0.22, 0.22, HousePart.Timber);
                Beam(h, At(a + n * 0.04, top - 0.55), At(c + n * 0.04, top - 0.55), 0.1, 0.14, HousePart.Timber);
                if (b.HalfTimbered) Timbering(h, a + n * 0.03, d, len, top);

                bool door = r == 0 && i == b.Door;
                if (!b.Windows && !door) continue;
                int count = Math.Max((int)Math.Floor(len / 1.7), len >= 1.2 ? 1 : 0);
                if (door) count = Math.Max(1, count) | 1;
                for (int k = 0; k < count; k++)
                {
                    var mid = a + d * (len * (k + 0.5) / count);
                    if (door && k == count / 2)
                        Arch(h, mid, d, n, 0.05, 1.9, Math.Min(1.2, len - 0.4), HousePart.Door);
                    else if (b.Windows)
                        Arch(h, mid, d, n, 1.05, Math.Min(2.15, top - 0.75), 0.6, HousePart.Glass);
                }
            }
        }
    }

    /// <summary>Studs between the windows and a brace in every other field.</summary>
    private static void Timbering(BuiltBlock h, Vector2d a, Vector2d d, double len, double top)
    {
        int fields = Math.Max(1, (int)Math.Floor(len / 1.7));
        double rail = top - 0.55;
        for (int k = 0; k <= fields; k++)
        {
            var at = a + d * (len * k / fields);
            Beam(h, At(at, Footing), At(at, top), 0.1, 0.08, HousePart.Timber);
            if (k < fields) Beam(h, At(at, k % 2 == 0 ? rail : Footing), At(a + d * (len * (k + 0.28) / fields), k % 2 == 0 ? Footing : rail), 0.08, 0.06, HousePart.Timber);
        }
    }

    /// <summary>Puts out the light behind some windows; all panes of one window go together.</summary>
    private static void Darken(BuiltBlock h, HouseBlock b)
    {
        if (b.DarkWindows <= 0) return;
        for (int i = 0; i < h.Facets.Count; i++)
        {
            var f = h.Facets[i];
            if (f.Part != HousePart.Glass) continue;
            // the panes of one window fan out from its lower left corner
            if (Chance(b.Seed, f.A) < b.DarkWindows) h.Facets[i] = f with { Part = HousePart.DarkGlass };
        }
    }

    /// <summary>A number in [0, 1) from a seed and a place, the same in every run and on every machine (unlike HashCode).</summary>
    private static double Chance(int seed, Vector3d at)
    {
        ulong x = unchecked((ulong)seed);
        foreach (double v in new[] { at.x, at.y, at.z })
        {
            x = unchecked((x ^ (ulong)(long)Math.Round(v * 1000)) * 0x9E3779B97F4A7C15UL);
            x ^= x >> 29;
        }
        x = unchecked(x * 0xBF58476D1CE4E5B9UL);
        return (x >> 11) * (1.0 / (1UL << 53));
    }

    /// <summary>Lets the roof sink towards the middle of the house; everything up to the wall tops stays where it is.</summary>
    private static void Sag(BuiltBlock h, HouseBlock b)
    {
        var box = new AxisAlignedBox2d(b.Outline[0]);
        foreach (var p in b.Outline) box.Contain(p);
        double reach = Math.Max(box.Width, box.Height) / 2;
        Vector3d Down(Vector3d p)
        {
            double far = new Vector2d(p.x, p.y).Distance(box.Center) / reach;
            double up = Math.Clamp((p.z - b.WallHeight) / 1.2, 0, 1);
            return new Vector3d(p.x, p.y, p.z - b.Sag * up * Math.Max(0, 1 - far * far));
        }
        for (int i = 0; i < h.Facets.Count; i++)
        {
            var f = h.Facets[i];
            h.Facets[i] = f with { A = Down(f.A), B = Down(f.B), C = Down(f.C) };
        }
    }

    /// <summary>A pointed window or door, standing a little proud of the wall in a timber frame.</summary>
    private static void Arch(BuiltBlock h, Vector2d mid, Vector2d d, Vector2d n, double z0, double z1, double width, HousePart part)
    {
        if (z1 - z0 < 0.4 || width < 0.3) return;
        var normal = new Vector3d(n.x, n.y, 0);
        double half = width / 2, spring = z1 - half * 0.8;
        Vector3d P(double x, double z, double out_) => At(mid + d * x + n * out_, z);
        var shape = new (double X, double Z)[] { (-half, z0), (half, z0), (half, spring), (half * 0.55, z1 - half * 0.28), (0, z1), (-half * 0.55, z1 - half * 0.28), (-half, spring) };
        for (int i = 1; i + 1 < shape.Length; i++)
            Tri(h, P(shape[0].X, shape[0].Z, 0.03), P(shape[i].X, shape[i].Z, 0.03), P(shape[i + 1].X, shape[i + 1].Z, 0.03), normal, part);
        for (int i = 0; i < shape.Length; i++)
        {
            var (x0, y0) = shape[i];
            var (x1, y1) = shape[(i + 1) % shape.Length];
            Beam(h, P(x0, y0, 0.06), P(x1, y1, 0.06), 0.09, 0.09, HousePart.Timber);
        }
        if (part == HousePart.Glass)
        {
            Beam(h, P(0, z0, 0.05), P(0, z1, 0.05), 0.05, 0.05, HousePart.Timber);
            Beam(h, P(-half, spring - 0.15, 0.05), P(half, spring - 0.15, 0.05), 0.05, 0.05, HousePart.Timber);
        }
    }

    private static void AddRoof(BuiltBlock h, HouseBlock b, StraightSkeleton2dOptions? skeleton)
    {
        // a slightly different overhang first: the skeleton can refuse one offset of a round end and take the next
        foreach (double over in b.Overhang > 0 ? new[] { b.Overhang, b.Overhang * 1.12, b.Overhang * 0.62, 0.0 } : new[] { 0.0 })
        {
            var plan = GrowAll(b, over);
            if (plan == null) continue;
            var roof = PolygonRoofGenerator.GenerateFullRoof(Polygon(plan.Value.Outer, plan.Value.Holes), b.Slope, skeleton);
            if (!roof.Ok)
            {
                h.Refusal = roof.FailureReason;
                continue;
            }
            // the roof planes meet the walls at the wall top, so the eaves hang lower by the overhang
            double eaves = b.WallHeight - over * b.Slope;
            var mesh = new DMesh3(roof.Mesh);
            var gables = new HashSet<int>();
            foreach (int edge in b.Gables)
            {
                var moved = new DMesh3(mesh);
                if (MakeGable(moved, roof.Skeleton!, edge, b.Slope, out int group) && MeshRobustRepair.NotCleanReason(moved, true) == "")
                {
                    mesh = moved;
                    gables.Add(group);
                }
            }
            h.RoofSolid = mesh;
            h.GablesBuilt = gables.Count;
            h.Roof = over == 0 && b.Overhang > 0 ? HouseRoof.NoOverhang : gables.Count < b.Gables.Length ? HouseRoof.Hipped : HouseRoof.Full;
            h.Top = eaves + mesh.GetBounds().Max.z;
            if (b.Detail == null) Tiles(h, mesh, gables, eaves);
            else Shingles(h, mesh, gables, eaves, b.Detail);
            RidgeBeams(h, mesh, gables, eaves);
            if (b.Chimney || b.Detail != null) Chimney(h, roof.Skeleton!, b.Slope, eaves, sooty: b.Detail != null);
            if (b.Detail != null) RoofExtras(h, b, plan.Value.Outer, eaves, over, b.Detail);
            return;
        }
        Flat(h, b);
    }

    /// <summary>
    /// Turns the hip over one edge into a gable: the hip's top point slides along its ridge until it stands above the edge. The two
    /// roof faces beside it contain that ridge, so they stay flat. False if the face over the edge is not a simple hip triangle.
    /// </summary>
    private static bool MakeGable(DMesh3 mesh, StraightSkeleton2dResult skel, int edge, double slope, out int group)
    {
        group = -1;
        var face = skel.Faces.FirstOrDefault(f => f.RingIndex == -1 && f.EdgeIndex == edge);
        if (face.BoundaryNodes == null || face.BoundaryNodes.Length != 3) return false;
        var nodes = face.BoundaryNodes.Select(i => skel.Nodes[i]).ToArray();
        if (nodes.Count(v => v.IsInputVertex) != 2) return false;
        var apex = nodes.First(v => !v.IsInputVertex);
        var corners = nodes.Where(v => v.IsInputVertex).Select(v => v.Id).ToArray();
        var ridge = skel.Arcs.Where(a => a.StartNode == apex.Id || a.EndNode == apex.Id)
            .Select(a => a.StartNode == apex.Id ? a.EndNode : a.StartNode).Where(i => !corners.Contains(i)).ToArray();
        if (ridge.Length != 1) return false;
        var q = skel.Nodes[ridge[0]];
        var a0 = nodes.First(v => v.IsInputVertex).Position;
        var d = nodes.Last(v => v.IsInputVertex).Position - a0;
        var away = apex.Position - q.Position;
        double turn = away.DotPerp(d);
        if (Math.Abs(turn) < 1e-9) return false;
        double s = -(apex.Position - a0).DotPerp(d) / turn;
        var to = apex.Position + away * s;
        double z = slope * (apex.Time + s * (apex.Time - q.Time));
        if (s <= 0 || z <= 0) return false;
        var from = new Vector3d(apex.Position.x, apex.Position.y, slope * apex.Time);
        foreach (int v in mesh.VertexIndices())
            if (mesh.GetVertex(v).DistanceSquared(from) < 1e-12)
            {
                mesh.SetVertex(v, new Vector3d(to.x, to.y, z));
                group = PolygonRoofGenerator.RoofFaceGroupBase + face.InputEdgeId;
                return true;
            }
        return false;
    }

    /// <summary>The roof faces cut into courses of shingles whose lower edges stand proud; gable faces become boarded walls.</summary>
    private static void Tiles(BuiltBlock h, DMesh3 mesh, HashSet<int> gables, double eaves)
    {
        foreach (int t in mesh.TriangleIndices())
        {
            int group = mesh.GetTriangleGroup(t);
            Vector3d a = default, b = default, c = default;
            mesh.GetTriVertices(t, ref a, ref b, ref c);
            var lift = new Vector3d(0, 0, eaves);
            var n = mesh.GetTriNormal(t);
            if (group == PolygonRoofGenerator.BottomCapGroupId)
            {
                Tri(h, a + lift, b + lift, c + lift, n, HousePart.Timber);
                continue;
            }
            if (gables.Contains(group))
            {
                Tri(h, a + lift, b + lift, c + lift, n, HousePart.Wall, 0.85f);
                GableFront(h, new[] { a + lift, b + lift, c + lift }, n);
                continue;
            }
            double low = Math.Min(a.z, Math.Min(b.z, c.z)), high = Math.Max(a.z, Math.Max(b.z, c.z));
            for (int k = (int)Math.Floor(low / Course + 1e-9); k * Course < high - 1e-9; k++)
            {
                var piece = Clip(Clip(new List<Vector3d> { a, b, c }, k * Course, 1), (k + 1) * Course, -1);
                if (piece.Count < 3) continue;
                float shade = 0.86f + 0.14f * ((k * 7 + 3) % 5) / 4f;
                var proud = piece.Select(p => p + lift + n * (Lip * Math.Clamp(((k + 1) * Course - p.z) / Course, 0, 1))).ToList();
                for (int i = 1; i + 1 < proud.Count; i++) Tri(h, proud[0], proud[i], proud[i + 1], n, HousePart.Roof, shade);
                // the step under the lower edge of the course
                for (int i = 0; i < piece.Count; i++)
                {
                    int j = (i + 1) % piece.Count;
                    if (Math.Abs(piece[i].z - k * Course) < 1e-9 && Math.Abs(piece[j].z - k * Course) < 1e-9)
                        Quad(h, piece[i] + lift, piece[j] + lift, proud[j], proud[i], new Vector3d(n.x, n.y, -0.5), HousePart.RoofDark);
                }
            }
        }
    }

    /// <summary>A collar beam, a king post and, where there is room, a little window in the triangle of a gable.</summary>
    private static void GableFront(BuiltBlock h, Vector3d[] corners, Vector3d n)
    {
        var sorted = corners.OrderBy(p => p.z).ToArray();
        Vector3d a = sorted[0], b = sorted[1], top = sorted[2];
        var mid = (a + b) / 2;
        double rise = top.z - mid.z;
        var out_ = new Vector2d(n.x, n.y).Normalized;
        var along = new Vector2d(-out_.y, out_.x);
        var off = new Vector3d(out_.x, out_.y, 0) * 0.05;
        Beam(h, a + off, b + off, 0.14, 0.14, HousePart.Timber);
        if (rise < 1.5) return;
        var at = new Vector2d(mid.x, mid.y);
        Arch(h, at, along, out_, mid.z + 0.3, mid.z + Math.Min(1.2, rise * 0.5), 0.55, HousePart.Glass);
        Beam(h, new Vector3d(mid.x, mid.y, mid.z + Math.Min(1.2, rise * 0.5)) + off, top + off, 0.12, 0.12, HousePart.Timber);
    }

    /// <summary>The part of a flat polygon above (sign 1) or below (sign -1) a height.</summary>
    private static List<Vector3d> Clip(List<Vector3d> poly, double z, int sign)
    {
        var res = new List<Vector3d>();
        for (int i = 0; i < poly.Count; i++)
        {
            Vector3d p = poly[i], q = poly[(i + 1) % poly.Count];
            double dp = sign * (p.z - z), dq = sign * (q.z - z);
            if (dp >= -1e-12) res.Add(p);
            if (dp * dq < -1e-20) res.Add(p + (q - p) * (dp / (dp - dq)));
        }
        return res;
    }

    /// <summary>Beams over ridges, hips and valleys, along the eaves and up the verges of the gables.</summary>
    private static void RidgeBeams(BuiltBlock h, DMesh3 mesh, HashSet<int> gables, double eaves)
    {
        var lift = new Vector3d(0, 0, eaves + Lip);
        foreach (int e in mesh.EdgeIndices())
        {
            var tris = mesh.GetEdgeT(e);
            if (tris.b == DMesh3.InvalidID) continue;
            int g0 = mesh.GetTriangleGroup(tris.a), g1 = mesh.GetTriangleGroup(tris.b);
            if (g0 == g1) continue;
            var v = mesh.GetEdgeV(e);
            Vector3d p = mesh.GetVertex(v.a), q = mesh.GetVertex(v.b);
            bool eave = g0 == PolygonRoofGenerator.BottomCapGroupId || g1 == PolygonRoofGenerator.BottomCapGroupId;
            bool verge = gables.Contains(g0) || gables.Contains(g1);
            Beam(h, p + lift, q + lift, eave ? 0.16 : verge ? 0.2 : 0.18, eave ? 0.12 : 0.16, eave || verge ? HousePart.Timber : HousePart.RoofDark);
        }
    }

    private static void Chimney(BuiltBlock h, StraightSkeleton2dResult skel, double slope, double eaves, bool sooty)
    {
        // halfway along the longest ridge
        var best = skel.Arcs.Where(a => a.IsRidge)
            .OrderByDescending(a => skel.Nodes[a.StartNode].Position.DistanceSquared(skel.Nodes[a.EndNode].Position)).Take(1).ToList();
        if (best.Count == 0) return;
        StraightSkeleton2dNode p = skel.Nodes[best[0].StartNode], q = skel.Nodes[best[0].EndNode];
        var at = p.Position * 0.7 + q.Position * 0.3;
        double z = eaves + slope * p.Time;
        Beam(h, At(at, z - 0.7), At(at, z + 0.4), 0.55, 0.55, HousePart.Stone);
        int black = h.Facets.Count;
        Beam(h, At(at, z + 0.4), At(at, z + 0.75), 0.55, 0.55, HousePart.Stone);
        Beam(h, At(at, z + 0.75), At(at, z + 0.92), 0.72, 0.72, HousePart.Stone);
        // years of smoke have blackened the head of a lived-in chimney
        for (int i = black; sooty && i < h.Facets.Count; i++) h.Facets[i] = h.Facets[i] with { Shade = h.Facets[i].Shade * 0.45f };
        h.Top = Math.Max(h.Top, z + 0.92);
        h.ChimneyTop = At(at, z + 0.95);
    }

    /// <summary>The last resort, which needs no skeleton: a flat roof with a low parapet.</summary>
    private static void Flat(BuiltBlock h, HouseBlock b)
    {
        h.Roof = HouseRoof.Flat;
        double z = b.WallHeight;
        var gen = new TriangulatedPolygonGenerator { Polygon = Polygon(b.Outline, b.Holes) };
        var m = gen.Generate().MakeDMesh();
        foreach (int t in m.TriangleIndices())
        {
            Vector3d a = default, p = default, c = default;
            m.GetTriVertices(t, ref a, ref p, ref c);
            Tri(h, At(new(a.x, a.y), z), At(new(p.x, p.y), z), At(new(c.x, c.y), z), new Vector3d(0, 0, 1), HousePart.Roof, 0.8f);
        }
        foreach (var ring in b.Holes.Prepend(b.Outline))
            for (int i = 0; i < ring.Length; i++)
                Beam(h, At(ring[i], z + 0.15), At(ring[(i + 1) % ring.Length], z + 0.15), 0.28, 0.34, HousePart.Stone);
        h.Top = z + 0.32;
    }
}
