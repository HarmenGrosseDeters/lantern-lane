using Godot;
using g3;
using g3.Clipper2;
using LanternLane.Vigil.Core.Geometry;
using LanternLane.Vigil.Core.Village;
using LanternLane.Vigil.Godot.Room3D;
using LanternLane.Vigil.Godot.Villa;
using LanternLane.Vigil.Godot.Village.Props;
using static LanternLane.Vigil.Godot.Study.StudyGeometry;

namespace LanternLane.Vigil.Godot.Village;

/// <summary>
/// The village lane in grey: a cobbled floor from the kit in <see cref="Paving"/>, low houses from <see cref="HouseBuilder"/>, a kerb
/// of 0.45 m to the south, low walls with iron railings above the slope where no house stands, props on the floor, and below it all
/// the village on its terraces (<see cref="VillageSlope"/>). Lit windows and lamps glow (unshaded); their light falls only on the
/// surroundings (visual layer 2), never on the floor, so the lantern alone decides what is dark there. Every rule obstacle also casts
/// the shadow of the rules (shadow-only casters), the show pieces cast none on the floor.
/// </summary>
public sealed partial class VillageWorld : Node3D
{
    /// <summary>The low wall above the slope, and the iron railing on it.</summary>
    public const double WallH = 0.95, RailH = 1.8;

    private readonly VillageLayout lane;
    private readonly ShaderMaterial stone, houseMat, glowMat;
    private readonly bool withProps;
    private readonly MeshBin[] houseBins = Enumerable.Range(0, 3).Select(_ => new MeshBin()).ToArray();
    private readonly MeshBin glassBin = new(), glowBin = new(), propBin = new(), woodBin = new(), wallBin = new(), castBin = new(), ironBin = new(), waterBin = new();
    private readonly List<(Vector3d Pos, float Energy, float Range)> propLights = new();
    private ShaderMaterial waterMat = null!;
    private MeshInstance3D? distance;

    public int Triangles { get; private set; }
    public IReadOnlyList<Vector2d> Lamps { get; private set; } = Array.Empty<Vector2d>();
    public Paving.Laid Floor { get; private set; } = null!;
    public VillageSlope Slope { get; private set; } = null!;

    public VillageWorld(VillageLayout lane, ShaderMaterial stone, ShaderMaterial houseMat, ShaderMaterial glowMat, bool withProps = true)
    {
        this.lane = lane;
        this.stone = stone;
        this.houseMat = houseMat;
        this.glowMat = glowMat;
        this.withProps = withProps;
        Name = "VillageWorld";
    }

    public override void _Ready()
    {
        waterMat = Stage.Shade("stone");
        waterMat.SetShaderParameter("gloss", 0.96f);
        waterMat.SetShaderParameter("rough", 0.04f);
        var puddleMat = Stage.Shade("stone");
        puddleMat.SetShaderParameter("gloss", 0.52f);
        puddleMat.SetShaderParameter("rough", 0.28f);

        BuildFloor();
        BuildKerbsAndWalls();
        BuildHouses();
        BuildProps();
        BuildCasters();

        foreach (var strip in Floor.Strips) Put(strip, stone, 1u);
        Put(Floor.Puddles, puddleMat, 1u);
        Put(wallBin, stone, VillageSlope.Surroundings);
        foreach (var hb in houseBins) Put(hb, houseMat, VillageSlope.Surroundings);
        Put(propBin, stone, VillageSlope.Surroundings);
        Put(woodBin, stone, VillageSlope.Surroundings);
        Put(ironBin, houseMat, VillageSlope.Surroundings);
        Put(waterBin, waterMat, VillageSlope.Surroundings);
        Put(glassBin, new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true }, VillageSlope.Surroundings);
        Put(glowBin, glowMat, VillageSlope.Surroundings);

        foreach (var (at, energy, range) in propLights)
            AddChild(new OmniLight3D
            {
                Position = MeshBin.ToGodot(at),
                LightColor = new Color(1.0f, 0.68f, 0.36f),
                LightEnergy = energy,
                OmniRange = range,
                OmniAttenuation = 1.4f,
                ShadowEnabled = false,
                LightCullMask = VillageSlope.Surroundings
            });

        var caster = castBin.Node(stone, true);
        caster.CastShadow = GeometryInstance3D.ShadowCastingSetting.ShadowsOnly;
        AddChild(caster);
        Slope = new VillageSlope(lane, stone, houseMat, glowMat);
        AddChild(Slope);

        if (withProps)
        {
            // Step 7: movement around the well (swaying washing/sign/lamps, drifting leaves, fleeing cat, perched crows)
            var wellObs = lane.Level.Obstacles.First(o => o.Name == "Well");
            var wellPerch = new Vector3d(wellObs.Center.x + 0.56, wellObs.Center.y, 2.89);
            Life = new VillageLife(
                stone, glowMat,
                wellGroups?.SwayingCloth ?? Enumerable.Empty<(Node3D, double, double)>(),
                wellGroups?.SwayingLamps ?? Enumerable.Empty<(Node3D, double, double)>(),
                wellEdges?.SwayingSigns ?? Enumerable.Empty<(Node3D, double, double)>(),
                wellEdges?.TreeCrowPerch ?? new Vector3d(-0.9, 13.0, 3.2),
                wellEdges?.WallCrowPerch ?? new Vector3d(-0.28, 7.2, 1.6),
                wellPerch);
            AddChild(Life);
            extraTriangles += Life.ExtraTriangles;
        }

        int houseTris = houseBins.Sum(b => b.TriangleCount) + glassBin.TriangleCount;
        Triangles = Floor.Triangles + wallBin.TriangleCount + houseTris + propBin.TriangleCount + woodBin.TriangleCount
                    + ironBin.TriangleCount + waterBin.TriangleCount + glowBin.TriangleCount + Slope.Triangles + extraTriangles;
        GD.Print($"village houses: {houseTris} triangles in {houseBins.Length} strips; props: {propLights.Count} accent lights, {Slope.ShowHouses} plain slope houses, extra {extraTriangles} triangles");
        AddDistance();
    }

    public VillageLife? Life { get; private set; }

    public void StartleCrows() => Life?.StartleCrows();

    private void Put(MeshBin bin, Material mat, uint layers)
    {
        if (bin.TriangleCount == 0) return;
        var n = bin.Node(mat);
        // nothing up here casts a shadow of its own: on the floor only the casters of the rules may, so its darkness stays exact
        n.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        n.Layers = layers;
        AddChild(n);
    }

    /// <summary>The painted night behind the north and the sides, moving with the camera.</summary>
    private void AddDistance()
    {
        var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        const int n = 48;
        const float r = 70f;
        float low = -0.22f * r, high = 0.55f * r;
        for (int i = 0; i < n; i++)
        {
            void P(int k, bool up)
            {
                float u = (float)k / n, a = Mathf.Pi * (1.25f - 1.5f * u);
                tool.SetUV(new Vector2(u * 0.5f, (up ? high : low) / r));
                tool.AddVertex(new Vector3(r * Mathf.Cos(a), up ? high : low, -r * Mathf.Sin(a)));
            }
            P(i, false); P(i, true); P(i + 1, true);
            P(i, false); P(i + 1, true); P(i + 1, false);
        }
        distance = new MeshInstance3D { Mesh = tool.Commit(), MaterialOverride = Stage.Shade("distance"), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        AddChild(distance);
    }

    public void Follow(Vector2d at)
    {
        if (distance != null) distance.Position = MeshBin.ToGodot(at, 0);
    }

    public void Step(double delta, Vector2d hunterPos) => Life?.Step(delta, hunterPos);

    // ---------------------------------------------------------------- floor

    private void BuildFloor()
    {
        var outer = new GeneralPolygon2d(lane.Outer);
        var holes = lane.Level.Obstacles.Select(o => o.Polygon).ToList();
        var free = Clipper2Polygons.Difference(new[] { outer }, holes);
        var well = lane.Level.Obstacles.First(o => o.Name == "Well");
        double r = well.Polygon.Outer.Vertices.Max(v => (v - well.Center).Length);
        var puddles = new Paving.PuddleDef[]
        {
            // well square: puddles in wheel ruts, beside the well slabs, near the alley drain and under the cart spill
            new(new(5.6, 5.1), 1.05, 0.52, 0.18),
            new(new(11.3, 6.2), 0.78, 0.45, -0.24),
            new(new(13.6, 13.7), 0.95, 0.48, 0.12),
            new(new(3.8, 10.2), 0.72, 0.40, -0.35),
            new(new(13.3, 4.3), 0.65, 0.42, 0.30),
            // yard and churchyard puddles
            new(new(37.4, 11.4), 0.90, 0.48, 0.10),
            new(new(63.4, 5.6), 0.85, 0.46, -0.15)
        };
        Floor = Paving.Lay(free.Polygons, new[] { new Paving.Ring(well.Center, r + 0.02, r + 1.35) }, puddles);
        GD.Print($"village floor: {Floor.Cobbles} cobbles, {Floor.Slabs} slabs, {Floor.PuddleCount} puddles, {Floor.Triangles} triangles in {Floor.Strips.Count} strips, longest edge {Floor.LongestEdge:0.000} m, highest {Floor.HighestPoint:0.000} m");
    }

    // ---------------------------------------------------------------- kerb and walls

    private bool InsideAHouse(Vector2d p, double inset)
    {
        foreach (var h in lane.Houses)
            foreach (var f in h.Footprints)
            {
                var poly = new Polygon2d(f);
                if (!poly.Contains(p)) continue;
                // inside by at least the inset from every edge
                double edge = double.MaxValue;
                for (int i = 0; i < f.Length; i++) edge = Math.Min(edge, DistSeg(p, f[i], f[(i + 1) % f.Length]));
                if (edge >= inset) return true;
            }
        return false;
    }

    private static double DistSeg(Vector2d p, Vector2d a, Vector2d b)
    {
        var d = b - a;
        double t = Math.Clamp((p - a).Dot(d) / Math.Max(1e-9, d.LengthSquared), 0, 1);
        return (p - (a + d * t)).Length;
    }

    private void BuildKerbsAndWalls()
    {
        var kerbCol = new Color(0.34f, 0.34f, 0.37f);
        var wallCol = new Color(0.50f, 0.50f, 0.53f);
        foreach (var (a, b) in lane.Kerbs)
        {
            var d = b - a;
            if (d.Length < 1e-6) continue;
            // outwards is to the right of the counter-clockwise outer ring
            var outward = new Vector2d(d.y, -d.x).Normalized;
            var poly = new Polygon2d(new[] { a - d.Normalized * 0.05, b + d.Normalized * 0.05, b + d.Normalized * 0.05 + outward * 0.55, a - d.Normalized * 0.05 + outward * 0.55 });
            if (poly.SignedArea < 0) poly.Reverse();
            VillaGreyWorld.AddExtrudedPoly(wallBin, new GeneralPolygon2d(poly), -0.1, VillageLayout.KerbHeight, kerbCol);
        }

        // a low wall with a railing wherever the outer boundary is not a kerb, no house hides it and no alley leaves the lane
        var kerbSet = lane.Kerbs.ToList();
        var ring = lane.Outer;
        for (int i = 0; i < ring.VertexCount; i++)
        {
            Vector2d a = ring[i], b = ring[(i + 1) % ring.VertexCount];
            if (kerbSet.Any(k => (k.A - a).LengthSquared < 1e-9 && (k.B - b).LengthSquared < 1e-9)) continue;
            if (lane.Alleys.Any(m => ((m.A - a).LengthSquared < 1e-9 && (m.B - b).LengthSquared < 1e-9) || ((m.A - b).LengthSquared < 1e-9 && (m.B - a).LengthSquared < 1e-9))) continue;
            var d = b - a;
            double len = d.Length;
            int steps = Math.Max(1, (int)Math.Ceiling(len / 0.5));
            var outward = new Vector2d(d.y, -d.x).Normalized;
            int run = -1;
            for (int s = 0; s <= steps; s++)
            {
                bool open = s < steps && !InsideAHouse(a + d * ((s + 0.5) / steps), 0.15);
                if (open && run < 0) run = s;
                if ((!open || s == steps) && run >= 0)
                {
                    Vector2d p0 = a + d * ((double)run / steps), p1 = a + d * ((double)s / steps);
                    Wall(p0, p1, outward, wallCol);
                    run = -1;
                }
            }
        }
    }

    /// <summary>
    /// A low wall just outside the floor, 0.5 m thick, with a capstone, piers about every 2.6 m and an iron railing between them: the
    /// slope and the village below show over it, and no straight stretch of it stays empty for more than 3 m.
    /// </summary>
    private void Wall(Vector2d p0, Vector2d p1, Vector2d outward, Color col)
    {
        var t = (p1 - p0).Normalized;
        double len = (p1 - p0).Length;
        if (len < 0.05) return;
        GeneralPolygon2d Strip(double s0, double s1, double o0, double o1)
        {
            var poly = new Polygon2d(new[] { p0 + t * s0 + outward * o0, p0 + t * s1 + outward * o0, p0 + t * s1 + outward * o1, p0 + t * s0 + outward * o1 });
            if (poly.SignedArea < 0) poly.Reverse();
            return new GeneralPolygon2d(poly);
        }
        VillaGreyWorld.AddExtrudedPoly(wallBin, Strip(0, len, 0.02, 0.52), -0.1, WallH, col);
        VillaGreyWorld.AddExtrudedPoly(wallBin, Strip(-0.04, len + 0.04, 0.0, 0.58), WallH, WallH + 0.1, new Color(col.R * 0.86f, col.G * 0.86f, col.B * 0.88f));
        int bays = Math.Max(1, (int)Math.Round(len / 2.6));
        var iron = new Color(0.12f, 0.12f, 0.14f);
        for (int k = 0; k <= bays; k++)
        {
            double s = len * k / bays;
            VillaGreyWorld.AddExtrudedPoly(wallBin, Strip(s - 0.2, s + 0.2, 0.0, 0.56), WallH + 0.1, WallH + 0.55, new Color(col.R * 0.95f, col.G * 0.95f, col.B * 0.97f));
            VillaGreyWorld.AddExtrudedPoly(wallBin, Strip(s - 0.25, s + 0.25, -0.03, 0.59), WallH + 0.55, WallH + 0.65, new Color(col.R * 0.84f, col.G * 0.84f, col.B * 0.86f));
        }
        Vector3d R(double s, double z) { var q = p0 + t * s + outward * 0.28; return new Vector3d(q.x, q.y, z); }
        VillaGreyWorld.AddBeam(ironBin, R(0, RailH - 0.06), R(len, RailH - 0.06), 0.022, iron);
        VillaGreyWorld.AddBeam(ironBin, R(0, WallH + 0.26), R(len, WallH + 0.26), 0.016, iron);
        for (double s = 0.14; s < len - 0.1; s += 0.14)
        {
            if (Enumerable.Range(0, bays + 1).Any(k => Math.Abs(s - len * k / bays) < 0.26)) continue;
            VillaGreyWorld.AddBeam(ironBin, R(s, WallH + 0.1), R(s, RailH + 0.1), 0.009, iron);
            // spear tips
            VillaGreyWorld.AddBeam(ironBin, R(s, RailH + 0.1), R(s, RailH + 0.17), 0.018, iron);
        }
    }

    // ---------------------------------------------------------------- houses

    private static Vector3d Move(Vector3d p, double deg, Vector2d at)
    {
        var q = TurnPoint(new Vector2d(p.x, p.y), deg, at);
        return new Vector3d(q.x, q.y, p.z);
    }

    private static Vector2d TurnPoint(Vector2d p, double deg, Vector2d at)
    {
        double a = deg * Math.PI / 180, c = Math.Cos(a), s = Math.Sin(a);
        return new Vector2d(p.x * c - p.y * s + at.x, p.x * s + p.y * c + at.y);
    }

    private void BuildHouses()
    {
        var lamps = new List<Vector2d>();
        foreach (var h in lane.Houses)
        {
            double rot = h.Turn * Math.PI / 180;
            double cs = Math.Cos(rot), sn = Math.Sin(rot);
            var bin = houseBins[Math.Clamp((int)(h.At.x / 25.0), 0, houseBins.Length - 1)];
            var palette = h.RustRoof ? HousePalette.Rust : HousePalette.Slate;
            for (int bi = 0; bi < h.Built.Length; bi++)
            {
                HouseView.Add(
                    bin, glassBin, h.Built[bi].Facets,
                    p => Move(p, h.Turn, h.At),
                    o => new Vector3d(o.x * cs - o.y * sn, o.x * sn + o.y * cs, o.z),
                    seed: h.DetailSeed + bi,
                    palette: palette);
            }
            // warm light from HouseBuilder's own hung door lanterns and lit windows, on the moon layer only
            foreach (var d in h.Doors)
            {
                lamps.Add(d);
                AddChild(new OmniLight3D
                {
                    Position = MeshBin.ToGodot(d, 1.9),
                    LightColor = new Color(1f, 0.66f, 0.34f),
                    LightEnergy = 1.25f,
                    OmniRange = 5.2f,
                    OmniAttenuation = 1.3f,
                    ShadowEnabled = false,
                    LightCullMask = VillageSlope.Surroundings
                });
            }
        }
        Lamps = lamps;
    }

    // ---------------------------------------------------------------- props

    private int extraTriangles;

    private void BuildProps()
    {
        // yard (archway, hay cart, trough, log pile) and churchyard (sunken tomb, leaning crosses, open grave)
        YardProps.Build(lane, propBin, woodBin, ironBin, waterBin, glowBin, propLights);
        ChurchyardProps.Build(lane, propBin, woodBin, ironBin);

        if (!withProps)
        {
            // step-3 view: keep only the plain stone well block so the detailed houses can be judged on their own
            var well = lane.Level.Obstacles.First(o => o.Name == "Well");
            VillaGreyWorld.AddExtrudedPoly(propBin, well.Polygon, 0, 1.1, new Color(0.50f, 0.50f, 0.53f));
            return;
        }

        // Step 1 ground detail: fallen leaves drifted into corners of the well square (z <= 1.8 cm, MultiMesh)
        BuildCornerLeaves();

        // Step 2: the well as the centre of the square
        WellProp.Build(lane, propBin, woodBin, ironBin, waterBin, glowBin, propLights);

        // Step 3: three story groups around the well square (market stall, broken-wheel cart, front door + bench + toy + washing)
        wellGroups = WellGroups.Build(this, lane, stone, houseMat, glowMat, propBin, woodBin, ironBin, glowBin, propLights);
        extraTriangles += wellGroups.ExtraTriangles;

        // Steps 4 & 5: edges (bare tree, wayside shrine, MultiMesh picket fence, garden beds, wood stacks, swinging sign) and lower-corner dark shapes <= 0.48 m
        wellEdges = WellEdges.Build(this, lane, stone, houseMat, propBin, woodBin, ironBin, glowBin, propLights);
        extraTriangles += wellEdges.ExtraTriangles;
    }

    private WellGroups.Built? wellGroups;
    private WellEdges.Built? wellEdges;

    private void BuildCornerLeaves()
    {
        var leafProto = new MeshBin();
        var up = new Vector3d(0, 0, 1);
        var w = new Color(1, 1, 1);
        leafProto.Tri(new(-0.07, 0, 0), new(0, -0.045, 0.004), new(0.08, 0, 0.002), up, w);
        leafProto.Tri(new(-0.07, 0, 0), new(0.08, 0, 0.002), new(0, 0.045, 0.004), up, w);

        // clusters blown into corners against the west wall, farm plinth, well steps, alley mouth and cart
        var drifts = new (Vector2d Center, double Rx, double Ry, int Count)[]
        {
            (new(0.45, 3.2), 0.40, 1.8, 36),
            (new(0.45, 8.4), 0.42, 1.9, 38),
            (new(1.0, 14.2), 0.85, 0.70, 32),
            (new(4.2, 14.6), 1.1, 0.38, 28),
            (new(12.2, 14.8), 0.95, 0.42, 34),
            (new(16.6, 14.3), 1.1, 0.38, 28),
            (new(10.3, 8.7), 0.75, 0.55, 24),
            (new(13.6, 2.5), 1.1, 0.65, 24)
        };
        var rng = new RandomNumberGenerator { Seed = 8841 };
        var insts = new List<(Transform3D, Color)>();
        var palette = new Color[]
        {
            new(0.46f, 0.28f, 0.14f),
            new(0.54f, 0.38f, 0.16f),
            new(0.38f, 0.24f, 0.13f),
            new(0.50f, 0.22f, 0.12f)
        };
        foreach (var d in drifts)
        {
            for (int i = 0; i < d.Count; i++)
            {
                double a = rng.Randf() * Math.PI * 2;
                double rad = Math.Sqrt(rng.Randf());
                var p = d.Center + new Vector2d(Math.Cos(a) * d.Rx * rad, Math.Sin(a) * d.Ry * rad);
                if (!lane.Outer.Contains(p)) continue;
                var c = palette[rng.RandiRange(0, palette.Length - 1)];
                double z = 0.013 + 0.005 * rng.Randf(); // strictly < 2 cm
                insts.Add((PropKit.GameTransform(new(p.x, p.y, z), rng.Randf() * 6.28, (rng.Randf() - 0.5) * 0.15, (rng.Randf() - 0.5) * 0.15, 0.75 + 0.55 * rng.Randf()), c));
            }
        }
        PropKit.AddMultiMesh(this, "CornerLeaves", leafProto, insts, stone, 1u);
        extraTriangles += leafProto.TriangleCount * insts.Count;
    }

    private void BuildCasters()
    {
        foreach (var o in lane.Level.Obstacles)
            StoneMason.ShadowCaster(castBin, o.Polygon, Math.Max(o.ExtrudeHeight, 3.6));
    }
}
