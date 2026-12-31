using Godot;
using g3;
using g3.Clipper2;
using LanternLane.Vigil.Core.Geometry;
using LanternLane.Vigil.Core.Village;
using LanternLane.Vigil.Godot.Room3D;
using LanternLane.Vigil.Godot.Villa;
using static LanternLane.Vigil.Godot.Study.StudyGeometry;

namespace LanternLane.Vigil.Godot.Village;

/// <summary>
/// The village below the lane. The flat camera sees nothing above about 5.2 m and no sky, so the depth of the picture lies downwards:
/// behind the lane the ground drops in terraces held by coursed stone walls (to <see cref="T1"/>, <see cref="T2"/> and the valley at
/// <see cref="Valley"/>), with lower houses on them, lit windows, chimney smoke, a stream with a footbridge and mist in the valley.
/// An alley leaves the well between two houses and goes down a stair to the first terrace.
/// None of this is part of the rules. All of it is on visual layer 2, which the cool moon of the surroundings and the warm lamps light;
/// the fighting floor is on layer 1, where only the lantern (and the faint moon of the room) decide what is dark.
/// </summary>
public sealed partial class VillageSlope : Node3D
{
    public const double Ground = -0.06, T1 = -2.6, T2 = -5.0, Valley = -7.8;
    public const double Band1 = 4.0, Band2 = 10.0;
    /// <summary>The visual layer of everything around the fighting floor.</summary>
    public const uint Surroundings = 2;

    private readonly VillageLayout lane;
    private readonly ShaderMaterial stone, houseMat, glowMat;
    private readonly MeshBin terrainBin = new(), wallBin = new(), glassBin = new(), glowBin = new(), ironBin = new(), woodBin = new(), waterBin = new(), treeBin = new();
    private readonly MeshBin[] houseBins = Enumerable.Range(0, 4).Select(_ => new MeshBin()).ToArray();
    private readonly List<GeneralPolygon2d> feet;
    private List<GeneralPolygon2d> level0 = null!, out1 = null!, out2 = null!;
    private readonly List<(Vector3d At, float Energy, float Range)> lamps = new();
    private readonly List<Vector3d> chimneys = new();
    private readonly List<Vector2d> stream = new();

    public int Triangles { get; private set; }
    public int ShowHouses { get; private set; }
    public int WarmLights => lamps.Count;

    public VillageSlope(VillageLayout lane, ShaderMaterial stone, ShaderMaterial houseMat, ShaderMaterial glowMat)
    {
        this.lane = lane;
        this.stone = stone;
        this.houseMat = houseMat;
        this.glowMat = glowMat;
        feet = lane.Houses.SelectMany(h => h.Footprints).Select(f => Poly(f)).ToList();
        Name = "VillageSlope";
    }

    private MeshBin HouseBinAt(double x) => houseBins[Math.Clamp((int)((x + 60.0) / 50.0), 0, houseBins.Length - 1)];

    public override void _Ready()
    {
        BuildLevels();
        BuildTerrain();
        BuildRetainingWalls();
        BuildAlleys();
        BuildStream();
        BuildShowHouses();
        BuildYews();
        Put(terrainBin, stone);
        Put(wallBin, stone);
        foreach (var hb in houseBins) Put(hb, houseMat, shadows: true);
        Put(woodBin, stone);
        Put(ironBin, houseMat);
        Put(treeBin, stone, shadows: true);
        var water = Stage.Shade("stone");
        water.SetShaderParameter("gloss", 0.95f);
        water.SetShaderParameter("rough", 0.0f);
        Put(waterBin, water);
        Put(glassBin, new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true });
        Put(glowBin, glowMat);
        Triangles = terrainBin.TriangleCount + wallBin.TriangleCount + houseBins.Sum(b => b.TriangleCount) + woodBin.TriangleCount + ironBin.TriangleCount
                    + treeBin.TriangleCount + waterBin.TriangleCount + glassBin.TriangleCount + glowBin.TriangleCount;
        AddLamps();
        AddSmoke();
        AddMist();
    }

    private void Put(MeshBin bin, Material mat, bool shadows = false)
    {
        if (bin.TriangleCount == 0) return;
        var n = bin.Node(mat, shadows);
        n.Layers = Surroundings;
        AddChild(n);
    }

    /// <summary>The height of the ground at a point outside the fighting floor.</summary>
    public double LevelAt(Vector2d p)
    {
        if (level0.Any(g => g.Contains(p))) return Ground;
        if (out1.Any(g => g.Contains(p))) return T1;
        if (out2.Any(g => g.Contains(p))) return T2;
        return Valley;
    }

    // ---------------------------------------------------------------- the levels

    /// <summary>An alley or archway corridor behind its mouth, from <paramref name="from"/> metres in.</summary>
    private List<GeneralPolygon2d> Corridor(int idx, double from, double to, out Vector2d mid, out Vector2d along, out Vector2d across)
    {
        var (a, b) = lane.Alleys[idx];
        mid = (a + b) / 2;
        across = (a - b).Normalized;
        along = new Vector2d(-across.y, across.x);
        if (along.y < 0) along = -along;
        var quad = Poly(b - across * 0.6 + along * from, a + across * 0.6 + along * from, a + across * 0.6 + along * to, b - across * 0.6 + along * to);
        return Minus(new[] { quad }, feet);
    }

    private void BuildLevels()
    {
        // the ledge the lane stands on: the lane itself, a hand's width beyond its walls, and a strip around every house
        var plateau = Clipper2Polygons.Union(new[] { Rect(-0.8, -60, 70.4, 19.2) }.Concat(Offset(feet, 1.2))).Polygons;
        var cuts = new List<GeneralPolygon2d>();
        for (int i = 0; i < lane.Alleys.Count; i++)
        {
            // the manor archway runs 5 m deep before stepping down the slope; the well alley steps down after 1.6 m
            double start = i == 0 ? 1.6 : 4.8;
            cuts.AddRange(Corridor(i, start, 18, out _, out _, out _));
        }
        level0 = Minus(plateau, cuts);
        out1 = Offset(level0, Band1);
        out2 = Offset(level0, Band2);
    }

    private static readonly GeneralPolygon2d Seen = Rect(-60, -24, 135, 105);

    private void BuildTerrain()
    {
        var floor = new GeneralPolygon2d(lane.Outer);
        var ledge = Minus(level0.SelectMany(g => Clip(Seen, new[] { g })), new[] { floor });
        Top(ledge, Ground, 1.4, new Color(0.23f, 0.24f, 0.25f));
        Top(Minus(out1, level0).SelectMany(g => Clip(Seen, new[] { g })), T1, 2.4, new Color(0.21f, 0.24f, 0.23f));
        Top(Minus(out2, out1).SelectMany(g => Clip(Seen, new[] { g })), T2, 4.0, new Color(0.19f, 0.22f, 0.22f));
        Top(Minus(new[] { Seen }, out2), Valley, 9.0, new Color(0.17f, 0.20f, 0.21f));
    }

    private void Top(IEnumerable<GeneralPolygon2d> parts, double z, double maxArea, Color col)
    {
        foreach (var gp in parts)
        {
            var m = Triangulate(gp, 25, maxArea);
            if (m == null) continue;
            Color At(Vector2d p)
            {
                float k = 0.78f + 0.3f * (float)(0.5 + 0.5 * StoneMason.Noise(p.x * 0.18, p.y * 0.18, z));
                return new Color(col.R * k, col.G * k, col.B * k);
            }
            foreach (var t in m.Triangles)
            {
                Vector2d a = m.Positions[t.a], b = m.Positions[t.b], c = m.Positions[t.c];
                terrainBin.Tri(new(a.x, a.y, z), new(b.x, b.y, z), new(c.x, c.y, z), new(0, 0, 1), At(a), At(b), At(c));
            }
        }
    }

    // ---------------------------------------------------------------- retaining walls

    private void BuildRetainingWalls()
    {
        int seed = 1;
        foreach (var (set, top, bottom) in new[] { (level0, Ground, T1), (out1, T1, T2), (out2, T2, Valley) })
            foreach (var gp in set)
            {
                var rings = new List<Polygon2d> { gp.Outer };
                rings.AddRange(gp.Holes);
                foreach (var ring in rings)
                    for (int i = 0; i < ring.VertexCount; i++)
                    {
                        Vector2d a = ring[i], b = ring[(i + 1) % ring.VertexCount];
                        if (!Seen.Contains(a) && !Seen.Contains(b)) continue;
                        if (Math.Max(a.y, b.y) < -6) continue;
                        Courses(a, b, top, bottom, seed++);
                    }
            }
    }

    /// <summary>A stone retaining wall face from <paramref name="a"/> to <paramref name="b"/>; near visible faces are coursed.</summary>
    private void Courses(Vector2d a, Vector2d b, double top, double bottom, int seed)
    {
        var d = b - a;
        double len = d.Length;
        if (len < 0.05) return;
        var t = d / len;
        var o = new Vector2d(t.y, -t.x);
        var n3 = new Vector3d(o.x, o.y, 0);
        var mid = (a + b) * 0.5;
        bool detail = mid.x > -24 && mid.x < 84 && mid.y > -6 && mid.y < 32 && o.y < 0.55;
        var baseCol = detail ? new Color(0.16f, 0.16f, 0.18f) : new Color(0.32f, 0.33f, 0.36f);
        Vector3d P(double s, double z, double off) { var q = a + t * s + o * off; return new Vector3d(q.x, q.y, z); }
        wallBin.Tri(P(0, bottom, 0), P(len, bottom, 0), P(len, top, 0), n3, baseCol);
        wallBin.Tri(P(0, bottom, 0), P(len, top, 0), P(0, top, 0), n3, baseCol);
        if (!detail) return;
        var rng = new RandomNumberGenerator { Seed = (ulong)(seed * 7919 + 13) };
        const double course = 0.48, joint = 0.025, proud = 0.03, chamfer = 0.035;
        for (double zt = top; zt > bottom + 0.06; zt -= course)
        {
            double zb = Math.Max(bottom, zt - course);
            double s = -rng.Randf() * 0.5;
            while (s < len)
            {
                double l = 0.65 + 0.50 * rng.Randf();
                double s0 = Math.Max(0, s) + joint, s1 = Math.Min(len, s + l) - joint;
                s += l;
                if (s1 - s0 < 0.12) continue;
                float k = 0.80f + 0.34f * rng.Randf();
                var col = new Color(0.40f * k, 0.40f * k, 0.43f * k);
                double z0 = zb + joint, z1 = zt - joint;
                wallBin.Tri(P(s0, z0, proud), P(s1, z0, proud), P(s1, z1 - chamfer, proud), n3, col);
                wallBin.Tri(P(s0, z0, proud), P(s1, z1 - chamfer, proud), P(s0, z1 - chamfer, proud), n3, col);
                var up = new Vector3d(o.x, o.y, 1.2);
                var light = new Color(col.R * 1.12f, col.G * 1.12f, col.B * 1.12f);
                wallBin.Tri(P(s0, z1 - chamfer, proud), P(s1, z1 - chamfer, proud), P(s1, z1, proud - chamfer), up, light);
                wallBin.Tri(P(s0, z1 - chamfer, proud), P(s1, z1, proud - chamfer), P(s0, z1, proud - chamfer), up, light);
            }
        }
    }

    // ---------------------------------------------------------------- the alleys, their gates and stairs

    private void BuildAlleys()
    {
        for (int idx = 0; idx < lane.Alleys.Count; idx++)
        {
            bool isArch = idx == 1;
            double start = isArch ? 4.8 : 1.6;
            var corridor = Corridor(idx, start, 18, out var mid, out var along, out var across);
            var (a, b) = lane.Alleys[idx];
            const int steps = 15;
            double rise = (Ground - T1) / steps, run = 0.34;
            var stepCol = new Color(0.44f, 0.44f, 0.47f);
            for (int i = 0; i < steps; i++)
            {
                double s0 = start + i * run, s1 = s0 + run + 0.02;
                var strip = Poly(mid - across * 6 + along * s0, mid + across * 6 + along * s0, mid + across * 6 + along * s1, mid - across * 6 + along * s1);
                double z = Ground - (i + 1) * rise;
                foreach (var part in Clipper2Polygons.Intersection(new[] { strip }, corridor).Polygons)
                {
                    float k = 0.9f + 0.2f * (float)StoneMason.Noise(i * 0.7, 0.3, 2.0 + idx);
                    VillaGreyWorld.AddExtrudedPoly(wallBin, part, T1 - 0.05, z, new Color(stepCol.R * k, stepCol.G * k, stepCol.B * k));
                }
            }

            if (!isArch)
            {
                // the well alley gate: two piers just beyond the mouth, both leaves standing open into the alley
                var pierCol = new Color(0.46f, 0.46f, 0.49f);
                foreach (var (p, side) in new[] { (b, 1.0), (a, -1.0) })
                {
                    var c = p + across * (0.22 * side) + along * 0.24;
                    var pier = Poly(c - across * 0.21 - along * 0.21, c + across * 0.21 - along * 0.21, c + across * 0.21 + along * 0.21, c - across * 0.21 + along * 0.21);
                    VillaGreyWorld.AddExtrudedPoly(wallBin, pier, Ground, 1.65, pierCol);
                    var cap = Offset(pier, 0.06);
                    foreach (var g in cap) VillaGreyWorld.AddExtrudedPoly(wallBin, g, 1.65, 1.8, new Color(0.40f, 0.40f, 0.43f));
                    double open = side > 0 ? 72 : 66;
                    double ang = open * Math.PI / 180;
                    var dir = across * (Math.Cos(ang) * side) + along * Math.Sin(ang);
                    var hinge = c + across * (0.24 * side) + along * 0.05;
                    double width = ((a - b).Length - 0.9) / 2;
                    Leaf(hinge, dir, width);
                }
                var gateLamp = a + across * -0.22 + along * 0.24;
                Lantern(new Vector3d(gateLamp.x, gateLamp.y, 2.05), 0.13);
                lamps.Add((new Vector3d(gateLamp.x, gateLamp.y, 2.1), 1.1f, 5.0f));
            }
            else
            {
                // manor archway: paved stone floor strip running straight through the 5 m vault to the steps
                var floorStrip = Poly(b + across * 0.05, a - across * 0.05, a - across * 0.05 + along * start, b + across * 0.05 + along * start);
                VillaGreyWorld.AddExtrudedPoly(wallBin, floorStrip, Ground - 0.12, Ground + 0.02, new Color(0.38f, 0.39f, 0.42f));
                // open wrought-iron arch gate leaves folded against the archway jambs
                foreach (var (p, side) in new[] { (b, 1.0), (a, -1.0) })
                {
                    double open = 82 * Math.PI / 180;
                    var dir = across * (Math.Cos(open) * side) + along * Math.Sin(open);
                    Leaf(p + across * (0.14 * side) + along * 0.22, dir, ((a - b).Length - 0.6) * 0.48);
                }
            }

            // a warm lamp post at the foot of the stair, so the way down is lit in the distance
            var foot = mid + along * (start + steps * run + 1.0) + across * (isArch ? 0.55 : 0.75);
            VillaGreyWorld.AddBeam(woodBin, new Vector3d(foot.x, foot.y, T1), new Vector3d(foot.x, foot.y, T1 + 2.3), 0.05, new Color(0.18f, 0.18f, 0.2f));
            Lantern(new Vector3d(foot.x, foot.y, T1 + 2.45), 0.16);
            lamps.Add((new Vector3d(foot.x, foot.y, T1 + 2.5), 1.8f, 8.5f));
        }
    }

    private void Leaf(Vector2d hinge, Vector2d dir, double width)
    {
        var iron = new Color(0.13f, 0.13f, 0.15f);
        Vector3d P(double s, double z) { var q = hinge + dir * s; return new Vector3d(q.x, q.y, z); }
        VillaGreyWorld.AddBeam(ironBin, P(0, 0.12), P(width, 0.12), 0.022, iron);
        VillaGreyWorld.AddBeam(ironBin, P(0, 1.3), P(width, 1.3), 0.022, iron);
        VillaGreyWorld.AddBeam(ironBin, P(0, 0.05), P(0, 1.42), 0.026, iron);
        for (double s = 0.12; s <= width + 1e-6; s += 0.12)
            VillaGreyWorld.AddBeam(ironBin, P(s, 0.08), P(s, 1.42 - 0.12 * Math.Abs(Math.Sin(s / width * Math.PI))), 0.011, iron);
    }

    private void Lantern(Vector3d c, double r)
    {
        var col = new Color(1.0f, 0.72f, 0.34f);
        foreach (var (dx, dy) in new[] { (1.0, 0.0), (0.0, 1.0) })
        {
            var a = c + new Vector3d(-dx * r, -dy * r, -r * 1.3);
            var b = c + new Vector3d(dx * r, dy * r, -r * 1.3);
            var d = c + new Vector3d(-dx * r, -dy * r, r * 1.3);
            var e = c + new Vector3d(dx * r, dy * r, r * 1.3);
            glowBin.Tri(a, b, e, new Vector3d(dy, -dx, 0), col);
            glowBin.Tri(a, e, d, new Vector3d(dy, -dx, 0), col);
            glowBin.Tri(a, e, b, new Vector3d(-dy, dx, 0), col);
            glowBin.Tri(a, d, e, new Vector3d(-dy, dx, 0), col);
        }
        VillaGreyWorld.AddBeam(ironBin, c + new Vector3d(0, 0, r * 1.3), c + new Vector3d(0, 0, r * 1.3 + 0.06), r * 1.1, new Color(0.12f, 0.12f, 0.14f));
    }

    // ---------------------------------------------------------------- the stream and the footbridge

    private void BuildStream()
    {
        stream.AddRange(new Vector2d[] { new(-60, 18), new(-38, 26), new(-18, 38), new(-12, 39.8), new(4, 44.5), new(22, 41.5), new(44, 47), new(72, 44), new(100, 38), new(135, 33) });
        var line = new PolyLine2d(stream);
        var bed = Clipper2Polygons.OffsetPolyLines(new[] { line }, 1.3, new Clipper2Options { JoinType = JoinType.Round }).Polygons;
        var valley = Minus(new[] { Seen }, out2);
        var water = Clipper2Polygons.Intersection(bed, valley).Polygons;
        foreach (var gp in water)
        {
            var m = Triangulate(gp, 25, 3.0);
            if (m == null) continue;
            foreach (var t in m.Triangles)
            {
                Vector2d a = m.Positions[t.a], b = m.Positions[t.b], c = m.Positions[t.c];
                waterBin.Tri(new(a.x, a.y, Valley + 0.04), new(b.x, b.y, Valley + 0.04), new(c.x, c.y, Valley + 0.04), new(0, 0, 1), new Color(0.06f, 0.08f, 0.12f));
            }
        }
        // banks of loose stones along the water
        var rng = new RandomNumberGenerator { Seed = 4242 };
        for (int i = 0; i + 1 < stream.Count; i++)
        {
            var p0 = stream[i]; var p1 = stream[i + 1];
            var t = (p1 - p0).Normalized; var o = new Vector2d(-t.y, t.x);
            for (double s = 0; s < (p1 - p0).Length; s += 1.1)
                foreach (var side in new[] { -1.0, 1.0 })
                {
                    var c = p0 + t * s + o * side * (1.35 + 0.3 * rng.Randf());
                    if (LevelAt(c) != Valley) continue;
                    double r = 0.18 + 0.2 * rng.Randf();
                    VillaGreyWorld.AddExtrudedPoly(wallBin, Disc(c, r, 5, rng.Randf() * 3), Valley, Valley + 0.12 + 0.15 * rng.Randf(), new Color(0.36f, 0.36f, 0.39f));
                }
        }

        // footbridges: one where the alley looks down on the stream, one in the gap west of the farm
        foreach (var target in Bridges)
            if (LevelAt(target) == Valley) Footbridge(target);
    }

    /// <summary>Stream points with a footbridge; each is also a vertex of the stream.</summary>
    private static readonly Vector2d[] Bridges = { new(-12, 39.8), new(22, 41.5) };

    private void Footbridge(Vector2d target)
    {
        int k = stream.FindIndex(p => (p - target).Length < 0.01);
        var flow = (stream[k + 1] - stream[k - 1]).Normalized;
        var acrossB = new Vector2d(-flow.y, flow.x);
        var wood = new Color(0.30f, 0.28f, 0.27f);
        const double half = 2.6, width = 0.6;
        Vector3d Deck(double s, double w, double dz = 0) { var q = target + acrossB * s + flow * w; return new Vector3d(q.x, q.y, Valley + 0.35 + 0.55 * (1 - s * s / (half * half)) + dz); }
        for (double s = -half; s < half - 1e-6; s += 0.26)
        {
            double s1 = s + 0.22;
            woodBin.Tri(Deck(s, -width), Deck(s1, -width), Deck(s1, width), new(0, 0, 1), wood);
            woodBin.Tri(Deck(s, -width), Deck(s1, width), Deck(s, width), new(0, 0, 1), wood);
        }
        foreach (var w in new[] { -width, width })
        {
            for (double s = -half; s <= half + 1e-6; s += half / 2)
                VillaGreyWorld.AddBeam(woodBin, Deck(s, w), Deck(s, w, 0.9), 0.04, wood);
            for (double s = -half; s < half - 1e-6; s += half / 4)
                VillaGreyWorld.AddBeam(woodBin, Deck(s, w, 0.9), Deck(s + half / 4, w, 0.9), 0.03, wood);
        }
        var post = Deck(half, width, 0.9);
        Lantern(post + new Vector3d(0, 0, 0.25), 0.12);
        lamps.Add((post + new Vector3d(0, 0, 0.3), 1.5f, 8.0f));
    }

    // ---------------------------------------------------------------- houses further down

    /// <summary>Spots seen from the lane: through the west gap, the well alley, and the manor archway.</summary>
    private static readonly Vector2d[] Seen1 =
    {
        new(-7, 30), new(-5, 24), new(-15, 50), new(-8, 56), new(-22, 44), new(-26, 53), new(-3, 50),
        new(15, 29), new(18, 37), new(20, 52), new(27, 49),
        new(39, 34), new(38, 43), new(42, 52)
    };

    private void BuildShowHouses()
    {
        var plans = new[] { "cottage", "farmhouse", "cottage", "hall", "cottage" }
            .Select(n => HousePlans.All.First(h => h.Name == n).Blocks[0]).ToArray();
        var placed = new List<(Vector2d C, double R)>();
        var alleys = new List<GeneralPolygon2d>();
        for (int i = 0; i < lane.Alleys.Count; i++) alleys.AddRange(Corridor(i, 0, 18, out _, out _, out _));
        var bed = Clipper2Polygons.OffsetPolyLines(new[] { new PolyLine2d(stream) }, 2.6, new Clipper2Options { JoinType = JoinType.Round }).Polygons;
        var zones = new[]
        {
            (Area: Offset(Minus(out1, level0), -0.35), Z: T1, Max: 14, Scale: 0.62),
            (Area: Offset(Minus(out2, out1), -0.35), Z: T2, Max: 22, Scale: 0.72),
            (Area: Offset(Minus(new[] { Seen }, out2), -0.35), Z: Valley, Max: 28, Scale: 0.8)
        };
        var rng = new RandomNumberGenerator { Seed = 909 };
        int smokeEvery = 0;
        foreach (var zone in zones)
        {
            int count = 0;
            for (int attempt = 0; attempt < 4000 && count < zone.Max; attempt++)
            {
                // the spots the gaps of the lane look at come first, then anywhere
                var c = attempt < Seen1.Length ? Seen1[attempt] : new Vector2d(-42 + 155 * rng.Randf(), -12 + 100 * rng.Randf());
                // north of the lane, or beside it to the west and east
                if (c.y < 12 && c.x > -2 && c.x < 72) continue;
                var plan = plans[rng.RandiRange(0, plans.Length - 1)];
                double s = zone.Scale * (0.9 + 0.2 * rng.Randf());
                double turn = (rng.Randf() - 0.5) * 50 + (rng.Randf() < 0.3 ? 90 : 0);
                var outline = plan.Outline.Select(p => Turn(p * s, turn, c)).ToArray();
                double r = outline.Max(p => (p - c).Length);
                if (placed.Any(q => (q.C - c).Length < q.R + r + 0.8)) continue;
                if (!outline.All(p => zone.Area.Any(g => g.Contains(p)))) continue;
                if (outline.Any(p => bed.Any(g => g.Contains(p)) || alleys.Any(g => g.Contains(p)))) continue;
                placed.Add((c, r));
                count++;
                var block = plan with { Outline = plan.Outline.Select(p => p * s).ToArray(), Gables = plan.Gables, Door = plan.Door };
                var (_, built) = VillageLayout.Low(block, 2.2, 4.1);
                bool smoke = block.Chimney && smokeEvery++ % 3 == 0;
                House(built, turn, c, zone.Z, (int)(c.x * 31 + c.y * 17), smoke);
                var plinth = Poly(outline);
                VillaGreyWorld.AddExtrudedPoly(wallBin, plinth, zone.Z - 0.8, zone.Z + 0.12, new Color(0.34f, 0.34f, 0.37f));
            }
        }
        ShowHouses = placed.Count;
        // the lane's own houses smoke as well
        foreach (var h in lane.Houses)
            for (int i = 0; i < h.Built.Length; i++)
                if (h.Blocks[i].Chimney) chimneys.Add(ChimneyTop(h.Built[i], h.Turn, h.At, 0));
    }

    private static Vector2d Turn(Vector2d p, double deg, Vector2d at)
    {
        double a = deg * Math.PI / 180, c = Math.Cos(a), s = Math.Sin(a);
        return new Vector2d(p.x * c - p.y * s + at.x, p.x * s + p.y * c + at.y);
    }

    private static Vector3d Move(Vector3d p, double deg, Vector2d at, double z)
    {
        var q = Turn(new Vector2d(p.x, p.y), deg, at);
        return new Vector3d(q.x, q.y, p.z + z);
    }

    private static Vector3d ChimneyTop(BuiltBlock b, double turn, Vector2d at, double z)
    {
        var best = new Vector3d(0, 0, double.MinValue);
        foreach (var f in b.Facets)
        {
            if (f.Part is HousePart.Roof or HousePart.RoofDark or HousePart.Glass) continue;
            foreach (var p in new[] { f.A, f.B, f.C }) if (p.z > best.z) best = p;
        }
        return Move(best, turn, at, z);
    }

    private static Color Grey(HousePart p) => p switch
    {
        HousePart.Stone => new(0.38f, 0.38f, 0.42f),
        HousePart.Wall => new(0.56f, 0.56f, 0.59f),
        HousePart.Timber => new(0.24f, 0.24f, 0.28f),
        HousePart.Roof => new(0.42f, 0.42f, 0.48f),
        HousePart.RoofDark => new(0.27f, 0.27f, 0.32f),
        HousePart.Door => new(0.28f, 0.27f, 0.30f),
        _ => new(1.0f, 0.68f, 0.28f)
    };

    private void House(BuiltBlock built, double turn, Vector2d at, double z, int seed, bool smoke)
    {
        double rot = turn * Math.PI / 180, cs = Math.Cos(rot), sn = Math.Sin(rot);
        var bin = HouseBinAt(at.x);
        int glass = 0;
        foreach (var f in built.Facets)
        {
            Vector3d A = Move(f.A, turn, at, z), B = Move(f.B, turn, at, z), C = Move(f.C, turn, at, z);
            var o = new Vector3d(f.Outward.x * cs - f.Outward.y * sn, f.Outward.x * sn + f.Outward.y * cs, f.Outward.z);
            if (f.Part == HousePart.Glass)
            {
                // more windows are lit down in the village than up in the lane: the valley is where people still live
                bool lit = ((glass++ / 2 * 2654435761u + (uint)seed) >> 9) % 5 < 3;
                glassBin.Tri(A, B, C, o, lit ? new Color(1.0f * f.Shade, 0.72f * f.Shade, 0.34f * f.Shade) : new Color(0.08f, 0.1f, 0.15f));
                continue;
            }
            var c = Grey(f.Part);
            float k = f.Shade;
            bin.Tri(A, B, C, o, new Color(c.R * k, c.G * k, c.B * k));
        }
        if (smoke) chimneys.Add(ChimneyTop(built, turn, at, z));
    }

    // ---------------------------------------------------------------- the churchyard's yews

    private void BuildYews()
    {
        var spots = new Vector2d[] { new(58.6, 21.4), new(61.2, 22.6), new(72.4, 2.8), new(72.8, 8.6), new(72.2, 14.6), new(70.6, 23.4) };
        var dark = new Color(0.15f, 0.19f, 0.17f);
        foreach (var p in spots)
        {
            if (feet.Any(f => f.Contains(p)) || Offset(feet, 0.8).Any(f => f.Contains(p))) continue;
            double z = LevelAt(p), h = z > -1 ? 3.2 : 4.6;
            double r = 0.9;
            for (int tier = 0; tier < 3; tier++)
            {
                double z0 = z + 0.4 + tier * h * 0.28, z1 = z0 + h * 0.42, r0 = r * (1 - tier * 0.22), r1 = r0 * 0.35;
                Frustum(treeBin, p, z0, z1, r0, r1, 7, new Color(dark.R * (1 + tier * 0.08f), dark.G * (1 + tier * 0.08f), dark.B * (1 + tier * 0.08f)));
            }
            VillaGreyWorld.AddBeam(woodBin, new Vector3d(p.x, p.y, z), new Vector3d(p.x, p.y, z + 0.6), 0.1, new Color(0.2f, 0.18f, 0.17f));
        }
    }

    private static void Frustum(MeshBin bin, Vector2d c, double z0, double z1, double r0, double r1, int n, Color col)
    {
        for (int i = 0; i < n; i++)
        {
            double a0 = 2 * Math.PI * i / n, a1 = 2 * Math.PI * (i + 1) / n, am = (a0 + a1) / 2;
            Vector3d P(double a, double r, double z) => new(c.x + Math.Cos(a) * r, c.y + Math.Sin(a) * r, z);
            var o = new Vector3d(Math.Cos(am), Math.Sin(am), (r0 - r1) / (z1 - z0));
            bin.Tri(P(a0, r0, z0), P(a1, r0, z0), P(a1, r1, z1), o, col);
            bin.Tri(P(a0, r0, z0), P(a1, r1, z1), P(a0, r1, z1), o, col);
            bin.Tri(P(a0, r1, z1), P(a1, r1, z1), new Vector3d(c.x, c.y, z1 + r1 * 0.6), new Vector3d(Math.Cos(am), Math.Sin(am), 1.5), col);
        }
    }

    // ---------------------------------------------------------------- light, smoke and mist

    private void AddLamps()
    {
        foreach (var (at, energy, range) in lamps)
            AddChild(new OmniLight3D
            {
                Position = MeshBin.ToGodot(at),
                LightColor = new Color(1f, 0.68f, 0.36f),
                LightEnergy = energy,
                OmniRange = range,
                OmniAttenuation = 1.4f,
                ShadowEnabled = false,
                LightCullMask = Surroundings
            });
    }

    private void AddSmoke()
    {
        var puff = new GradientTexture2D
        {
            Width = 64, Height = 64, Fill = GradientTexture2D.FillEnum.Radial, FillFrom = new Vector2(0.5f, 0.5f), FillTo = new Vector2(0.5f, 0f),
            Gradient = new Gradient { Colors = new[] { new Color(1, 1, 1, 1), new Color(1, 1, 1, 0) }, Offsets = new[] { 0f, 1f } }
        };
        var mat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles,
            VertexColorUseAsAlbedo = true,
            AlbedoTexture = puff,
            DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled
        };
        var ramp = new Gradient { Colors = new[] { new Color(0.55f, 0.6f, 0.7f, 0f), new Color(0.55f, 0.6f, 0.72f, 0.22f), new Color(0.5f, 0.56f, 0.68f, 0f) }, Offsets = new[] { 0f, 0.2f, 1f } };
        foreach (var c in chimneys)
        {
            var p = new CpuParticles3D
            {
                Position = MeshBin.ToGodot(c + new Vector3d(0, 0, 0.1)),
                Amount = 12,
                Lifetime = 6,
                Preprocess = 6,
                Mesh = new QuadMesh { Size = new Vector2(0.9f, 0.9f), Material = mat },
                Direction = new Vector3(0.25f, 1, 0),
                Spread = 8,
                InitialVelocityMin = 0.25f,
                InitialVelocityMax = 0.45f,
                Gravity = new Vector3(0.12f, 0.03f, -0.05f),
                ScaleAmountMin = 0.6f,
                ScaleAmountMax = 1.0f,
                ScaleAmountCurve = new Curve { },
                ColorRamp = ramp,
                Layers = Surroundings
            };
            p.ScaleAmountCurve.AddPoint(new Vector2(0, 0.5f));
            p.ScaleAmountCurve.AddPoint(new Vector2(1, 2.4f));
            AddChild(p);
        }
    }

    private void AddMist()
    {
        var mist = Stage.Shade("mist");
        mist.SetShaderParameter("tint", new Color(0.36f, 0.46f, 0.64f, 0.34f));
        var spots = new (double X, double Y, double W, double D, double Z)[]
        {
            (-18, 40, 34, 20, Valley + 1.1), (10, 48, 30, 16, Valley + 1.3), (34, 46, 30, 18, Valley + 1.0), (62, 48, 34, 18, Valley + 1.2),
            (92, 40, 34, 20, Valley + 1.1), (-24, 14, 22, 26, Valley + 1.4), (-7, 24, 12, 10, T2 + 0.7), (80, 12, 16, 22, T2 + 0.8)
        };
        foreach (var (x, y, w, d, z) in spots)
        {
            var tool = new SurfaceTool();
            tool.Begin(Mesh.PrimitiveType.Triangles);
            void V(double u, double v)
            {
                tool.SetUV(new Vector2((float)u, (float)v));
                tool.AddVertex(MeshBin.ToGodot(new Vector3d(x + (u - 0.5) * w, y + (v - 0.5) * d, z)));
            }
            V(0, 0); V(1, 0); V(1, 1);
            V(0, 0); V(1, 1); V(0, 1);
            AddChild(new MeshInstance3D { Mesh = tool.Commit(), MaterialOverride = mist, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Layers = Surroundings });
        }
    }
}
