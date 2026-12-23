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
/// The village lane in grey: cobbled floor, houses from <see cref="HouseBuilder"/>, a kerb of 0.45 m to the south, high walls where no
/// house stands, props on the floor. Lit windows and lamps glow (unshaded); no light of theirs falls on the floor, the lantern alone
/// decides what is dark. Every rule obstacle also casts the shadow of the rules (shadow-only casters), the show pieces cast none.
/// </summary>
public sealed partial class VillageWorld : Node3D
{
    private const double WallH = 6.6;

    private readonly VillageLayout lane;
    private readonly ShaderMaterial stone, houseMat, glowMat;
    private readonly MeshBin floorBin = new(), houseBin = new(), glassBin = new(), glowBin = new(), propBin = new(), wallBin = new(), castBin = new(), groundBin = new();
    private MeshInstance3D? distance;

    public int Triangles { get; private set; }
    public IReadOnlyList<Vector2d> Lamps { get; private set; } = Array.Empty<Vector2d>();

    public VillageWorld(VillageLayout lane, ShaderMaterial stone, ShaderMaterial houseMat, ShaderMaterial glowMat)
    {
        this.lane = lane;
        this.stone = stone;
        this.houseMat = houseMat;
        this.glowMat = glowMat;
        Name = "VillageWorld";
    }

    public override void _Ready()
    {
        BuildGround();
        BuildFloor();
        BuildKerbsAndWalls();
        BuildHouses();
        BuildProps();
        BuildCasters();
        Put(groundBin, stone);
        Put(floorBin, stone);
        Put(wallBin, stone);
        Put(houseBin, houseMat);
        Put(propBin, stone);
        Put(glassBin, new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true });
        Put(glowBin, glowMat);
        var caster = castBin.Node(stone, true);
        caster.CastShadow = GeometryInstance3D.ShadowCastingSetting.ShadowsOnly;
        AddChild(caster);
        Triangles = groundBin.TriangleCount + floorBin.TriangleCount + wallBin.TriangleCount + houseBin.TriangleCount + propBin.TriangleCount + glassBin.TriangleCount + glowBin.TriangleCount;
        AddDistance();
    }

    private void Put(MeshBin bin, Material mat)
    {
        if (bin.TriangleCount == 0) return;
        var n = bin.Node(mat);
        n.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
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

    // ---------------------------------------------------------------- ground and floor

    private void BuildGround()
    {
        // the meadow around the lane, a little below the floor, and never above a kerb
        AddQuad(groundBin, -40, -40, 110, 70, -0.06, new Color(0.17f, 0.18f, 0.20f));
    }

    private static void AddQuad(MeshBin bin, double x0, double y0, double x1, double y1, double z, Color col)
        => VillaGreyWorld.AddQuad(bin, x0, y0, x1, y1, z, col);

    private void BuildFloor()
    {
        var outer = new GeneralPolygon2d(lane.Outer);
        var holes = lane.Level.Obstacles.Select(o => o.Polygon).ToList();
        var free = Clipper2Polygons.Difference(new[] { outer }, holes);
        var up = new Vector3d(0, 0, 1);
        foreach (var gp in free.Polygons)
        {
            var m = Triangulate(gp, 20, 1.1);
            if (m == null) continue;
            foreach (var t in m.Triangles)
            {
                Vector2d a = m.Positions[t.a], b = m.Positions[t.b], c = m.Positions[t.c];
                var mid = (a + b + c) / 3;
                // flagstones: the colour changes from triangle to triangle, a little along the lane, so that the floor reads as laid stone
                float k = 0.86f + 0.26f * (float)(0.5 + 0.5 * StoneMason.Noise(mid.x * 1.9, mid.y * 1.9, 0.3));
                float worn = 0.94f + 0.08f * (float)StoneMason.Noise(mid.x * 0.22, mid.y * 0.22, 4.1);
                var col = new Color(0.43f * k * worn, 0.43f * k * worn, 0.46f * k * worn);
                floorBin.Tri(new(a.x, a.y, 0), new(b.x, b.y, 0), new(c.x, c.y, 0), up, col);
            }
        }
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

        // the wall wherever the outer boundary is not a kerb and no house hides it
        var kerbSet = lane.Kerbs.ToList();
        var ring = lane.Outer;
        for (int i = 0; i < ring.VertexCount; i++)
        {
            Vector2d a = ring[i], b = ring[(i + 1) % ring.VertexCount];
            if (kerbSet.Any(k => (k.A - a).LengthSquared < 1e-9 && (k.B - b).LengthSquared < 1e-9)) continue;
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

    private void Wall(Vector2d p0, Vector2d p1, Vector2d outward, Color col)
    {
        var t = (p1 - p0).Normalized;
        var poly = new Polygon2d(new[] { p0, p1, p1 + outward * 0.7, p0 + outward * 0.7 });
        if (poly.SignedArea < 0) poly.Reverse();
        var gp = new GeneralPolygon2d(poly);
        VillaGreyWorld.AddExtrudedPoly(wallBin, gp, -0.1, WallH, col);
        // a capstone and a base course, and a buttress every four metres: the wall reads as cut stone and not as a slab
        var cap = new Polygon2d(new[] { p0 - t * 0.1 - outward * 0.1, p1 + t * 0.1 - outward * 0.1, p1 + t * 0.1 + outward * 0.8, p0 - t * 0.1 + outward * 0.8 });
        if (cap.SignedArea < 0) cap.Reverse();
        VillaGreyWorld.AddExtrudedPoly(wallBin, new GeneralPolygon2d(cap), WallH, WallH + 0.28, new Color(col.R * 0.86f, col.G * 0.86f, col.B * 0.88f));
        double len = (p1 - p0).Length;
        for (double s = 2.0; s < len - 0.8; s += 4.0)
        {
            var c = p0 + t * s;
            var b = new Polygon2d(new[] { c - t * 0.35 - outward * 0.2, c + t * 0.35 - outward * 0.2, c + t * 0.35 + outward * 0.7, c - t * 0.35 + outward * 0.7 });
            if (b.SignedArea < 0) b.Reverse();
            VillaGreyWorld.AddExtrudedPoly(wallBin, new GeneralPolygon2d(b), -0.1, WallH - 1.0, new Color(col.R * 0.92f, col.G * 0.92f, col.B * 0.94f));
        }
    }

    // ---------------------------------------------------------------- houses

    private static Color Grey(HousePart p) => p switch
    {
        HousePart.Stone => new(0.40f, 0.40f, 0.44f),
        HousePart.Wall => new(0.60f, 0.60f, 0.62f),
        HousePart.Timber => new(0.26f, 0.26f, 0.30f),
        HousePart.Roof => new(0.44f, 0.44f, 0.50f),
        HousePart.RoofDark => new(0.28f, 0.28f, 0.33f),
        HousePart.Door => new(0.30f, 0.29f, 0.32f),
        _ => new(1.0f, 0.68f, 0.28f)
    };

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
            int seed = (int)(h.At.x * 7 + h.At.y * 13);
            for (int bi = 0; bi < h.Built.Length; bi++)
            {
                var rough = new RandomNumberGenerator { Seed = (ulong)(7 + seed + bi) };
                int glassIndex = 0;
                foreach (var f in h.Built[bi].Facets)
                {
                    Vector3d A = Move(f.A, h.Turn, h.At), B = Move(f.B, h.Turn, h.At), C = Move(f.C, h.Turn, h.At);
                    var o = new Vector3d(f.Outward.x * cs - f.Outward.y * sn, f.Outward.x * sn + f.Outward.y * cs, f.Outward.z);
                    var c = Grey(f.Part);
                    if (f.Part == HousePart.Glass)
                    {
                        // every window is two facets; about one in three is dark, deterministically
                        bool lit = ((glassIndex++ / 2 * 2654435761u + (uint)seed) >> 7) % 3 != 0;
                        var gc = lit ? new Color(1.0f * f.Shade, 0.70f * f.Shade, 0.30f * f.Shade) : new Color(0.10f, 0.12f, 0.17f);
                        glassBin.Tri(A, B, C, o, gc);
                        continue;
                    }
                    float k = f.Shade * (f.Part == HousePart.Roof ? 1f : 0.94f + 0.12f * rough.Randf());
                    houseBin.Tri(A, B, C, o, new Color(c.R * k, c.G * k, c.B * k));
                }
            }
            foreach (var d in h.Doors) lamps.Add(d);
        }
        Lamps = lamps;
        // a lamp at every door, hung on the wall: an unshaded glow only
        foreach (var d in lamps) Lantern(glowBin, new Vector3d(d.x, d.y + 0.0, 2.35), 0.16);
    }

    private static void Lantern(MeshBin bin, Vector3d c, double r)
    {
        var col = new Color(1.0f, 0.72f, 0.34f);
        foreach (var (dx, dy) in new[] { (1.0, 0.0), (0.0, 1.0) })
        {
            var a = c + new Vector3d(-dx * r, -dy * r, -r * 1.3);
            var b = c + new Vector3d(dx * r, dy * r, -r * 1.3);
            var d = c + new Vector3d(-dx * r, -dy * r, r * 1.3);
            var e = c + new Vector3d(dx * r, dy * r, r * 1.3);
            bin.Tri(a, b, e, new Vector3d(dy, -dx, 0), col);
            bin.Tri(a, e, d, new Vector3d(dy, -dx, 0), col);
            bin.Tri(a, e, b, new Vector3d(-dy, dx, 0), col);
            bin.Tri(a, d, e, new Vector3d(-dy, dx, 0), col);
        }
    }

    // ---------------------------------------------------------------- props

    private void BuildProps()
    {
        foreach (var o in lane.Level.Obstacles)
        {
            if (o.Name.StartsWith("House ")) continue;
            var (col, top) = o.Name switch
            {
                "Well" => (new Color(0.50f, 0.50f, 0.53f), 1.1),
                "Cart" or "Haycart" => (new Color(0.36f, 0.33f, 0.31f), o.ExtrudeHeight),
                "Trough" or "Crates" => (new Color(0.34f, 0.32f, 0.30f), o.ExtrudeHeight),
                _ => (new Color(0.52f, 0.52f, 0.55f), o.ExtrudeHeight)
            };
            VillaGreyWorld.AddExtrudedPoly(propBin, o.Polygon, 0, top, col);
            var c = o.Center;
            if (o.Name == "Well")
            {
                // posts, a beam and a small roof over the well, all inside the ring
                var post = new Color(0.30f, 0.28f, 0.27f);
                foreach (var s in new[] { -1.0, 1.0 })
                    VillaGreyWorld.AddBeam(propBin, new Vector3d(c.x + s * 0.95, c.y, top), new Vector3d(c.x + s * 0.95, c.y, 2.8), 0.09, post);
                VillaGreyWorld.AddBeam(propBin, new Vector3d(c.x - 1.05, c.y, 2.8), new Vector3d(c.x + 1.05, c.y, 2.8), 0.08, post);
                var roof = new Color(0.30f, 0.30f, 0.35f);
                var ridge0 = new Vector3d(c.x - 1.35, c.y, 3.35); var ridge1 = new Vector3d(c.x + 1.35, c.y, 3.35);
                propBin.Tri(new(c.x - 1.35, c.y - 1.15, 2.7), new(c.x + 1.35, c.y - 1.15, 2.7), ridge1, new(0, -1, 0.7), roof);
                propBin.Tri(new(c.x - 1.35, c.y - 1.15, 2.7), ridge1, ridge0, new(0, -1, 0.7), roof);
                propBin.Tri(new(c.x - 1.35, c.y + 1.15, 2.7), ridge0, ridge1, new(0, 1, 0.7), roof);
                propBin.Tri(new(c.x - 1.35, c.y + 1.15, 2.7), ridge1, new(c.x + 1.35, c.y + 1.15, 2.7), new(0, 1, 0.7), roof);
                // water: a dark glimmer in the ring
                VillaGreyWorld.AddQuad(propBin, c.x - 0.7, c.y - 0.7, c.x + 0.7, c.y + 0.7, top - 0.12, new Color(0.10f, 0.13f, 0.20f));
            }
            else if (o.Name.StartsWith("Stone") || o.Name == "Tomb")
            {
                var cross = new Color(0.52f, 0.52f, 0.55f);
                if (o.Name != "Tomb")
                {
                    VillaGreyWorld.AddBeam(propBin, new Vector3d(c.x, c.y, top), new Vector3d(c.x, c.y, top + 0.45), 0.06, cross);
                    VillaGreyWorld.AddBeam(propBin, new Vector3d(c.x - 0.2, c.y, top + 0.28), new Vector3d(c.x + 0.2, c.y, top + 0.28), 0.05, cross);
                }
            }
        }
    }

    private void BuildCasters()
    {
        foreach (var o in lane.Level.Obstacles)
            StoneMason.ShadowCaster(castBin, o.Polygon, Math.Max(o.ExtrudeHeight, 3.6));
    }
}
