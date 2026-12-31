using g3;

namespace LanternLane.Vigil.Core.Siege;

public sealed record BakedMeshPackage(
    DMesh3 Mesh,
    int Width,
    int Height,
    byte[] AoRgba8,
    bool HasUvs,
    bool HasTangents,
    bool BakeOk);

public sealed record HouseArchetype(
    int Variant,
    string Name,
    BakedMeshPackage Body,
    BakedMeshPackage Roof,
    double WallHeight);

/// <summary>
/// Procedural Z-up medieval architecture powered by geometry3Sharp:
///   - PolygonRoofGenerator (StraightSkeleton2d hipped/courtyard roofs over arbitrary polygons)
///   - ConstrainedDelaunayMesh2 (exact extrusion caps including courtyard holes)
///   - UVAtlasGenerator (packed non-overlapping UV atlases)
///   - MeshTangents (tangent frame verification for PBR baking)
///   - MeshAttributeBaker (baked ambient occlusion + curvature maps)
/// </summary>
public static class SiegeArchitecture
{
    private static readonly object CacheLock = new();
    private static HouseArchetype[]? cachedHouses;
    private static BakedMeshPackage? cachedKeepRoof;
    private static BakedMeshPackage? cachedTowerCap;

    public static IReadOnlyList<HouseArchetype> GetHouseArchetypes()
    {
        lock (CacheLock)
        {
            if (cachedHouses != null) return cachedHouses;
            cachedHouses = new[]
            {
                BuildHouseArchetype(0),
                BuildHouseArchetype(1),
                BuildHouseArchetype(2),
                BuildHouseArchetype(3)
            };
            return cachedHouses;
        }
    }

    public static BakedMeshPackage GetKeepRoofPackage()
    {
        lock (CacheLock)
        {
            cachedKeepRoof ??= BuildKeepRoofPackage();
            return cachedKeepRoof;
        }
    }

    public static BakedMeshPackage GetTowerRoofCapPackage()
    {
        lock (CacheLock)
        {
            cachedTowerCap ??= BuildTowerRoofCapPackage();
            return cachedTowerCap;
        }
    }

    public static DMesh3? BuildPolygonRoof(
        GeneralPolygon2d footprint,
        double slope = 0.85,
        PolygonRoofMode mode = PolygonRoofMode.FullRoof,
        double bevelWidth = 0.0,
        double baseZ = 0.0)
    {
        var gen = new PolygonRoofGenerator(footprint)
        {
            Mode = mode,
            Slope = slope,
            BevelWidth = bevelWidth
        };
        var res = gen.Compute();
        if (!res.Ok || res.Mesh == null || res.Mesh.TriangleCount < 4)
            return null;

        var mesh = res.Mesh;
        if (Math.Abs(baseZ) > 1e-9)
        {
            foreach (int vid in mesh.VertexIndices())
            {
                var v = mesh.GetVertex(vid);
                mesh.SetVertex(vid, new Vector3d(v.x, v.y, v.z + baseZ));
            }
        }
        if (MeshMeasurements.VolumeArea(mesh, mesh.TriangleIndices(), mesh.GetVertex).x < 0)
            mesh.ReverseOrientation();
        mesh.CompactInPlace();
        return mesh;
    }

    public static DMesh3? BuildPolygonRoof(
        Polygon2d footprint,
        double slope = 0.85,
        PolygonRoofMode mode = PolygonRoofMode.FullRoof,
        double bevelWidth = 0.0,
        double baseZ = 0.0)
    {
        var outer = new Polygon2d(footprint);
        if (outer.IsClockwise) outer.Reverse();
        return BuildPolygonRoof(new GeneralPolygon2d(outer), slope, mode, bevelWidth, baseZ);
    }

    /// <summary>Extrudes a closed GeneralPolygon2d (supporting courtyard holes) along +Z from z0 to z1.</summary>
    public static DMesh3 BuildExtrudedFootprint(GeneralPolygon2d footprint, double z0, double z1)
    {
        var outer = new Polygon2d(footprint.Outer);
        if (outer.IsClockwise) outer.Reverse();

        var input = new ConstrainedMesh2Input();
        var outerIds = new int[outer.VertexCount];
        for (int i = 0; i < outer.VertexCount; i++)
        {
            outerIds[i] = input.Points.Count;
            input.Points.Add(outer[i]);
        }
        input.Rings.Add(new Mesh2Ring(outerIds, false));

        var holeRings = new List<Polygon2d>();
        foreach (var rawHole in footprint.Holes)
        {
            var hole = new Polygon2d(rawHole);
            if (!hole.IsClockwise) hole.Reverse();
            holeRings.Add(hole);
            var hIds = new int[hole.VertexCount];
            for (int i = 0; i < hole.VertexCount; i++)
            {
                hIds[i] = input.Points.Count;
                input.Points.Add(hole[i]);
            }
            input.Rings.Add(new Mesh2Ring(hIds, true));
        }

        var triRes = new ConstrainedDelaunayMesh2().Compute(input);
        var capVerts = new Dictionary<(long, long, int), int>();
        var welded = new DMesh3();
        welded.EnableTriangleGroups(0);
        int GetV(double x, double y, int isTop)
        {
            long kx = (long)Math.Round(x * 1e5);
            long ky = (long)Math.Round(y * 1e5);
            var key = (kx, ky, isTop);
            if (capVerts.TryGetValue(key, out int id)) return id;
            id = welded.AppendVertex(new Vector3d(x, y, isTop == 1 ? z1 : z0));
            capVerts[key] = id;
            return id;
        }

        if (triRes.Status == Triangulation2Status.Success && triRes.Mesh != null)
        {
            var cm = triRes.Mesh;
            foreach (var tri in cm.Triangles)
            {
                var pa = cm.Vertices[tri.a];
                var pb = cm.Vertices[tri.b];
                var pc = cm.Vertices[tri.c];
                welded.AppendTriangle(GetV(pa.x, pa.y, 1), GetV(pb.x, pb.y, 1), GetV(pc.x, pc.y, 1), 1);
                welded.AppendTriangle(GetV(pa.x, pa.y, 0), GetV(pc.x, pc.y, 0), GetV(pb.x, pb.y, 0), 0);
            }
        }

        void AddWeldedWalls(Polygon2d ring, int groupId)
        {
            int count = ring.VertexCount;
            for (int i = 0; i < count; i++)
            {
                var a = ring[i];
                var b = ring[(i + 1) % count];
                int ba = GetV(a.x, a.y, 0);
                int bb = GetV(b.x, b.y, 0);
                int tb = GetV(b.x, b.y, 1);
                int ta = GetV(a.x, a.y, 1);
                welded.AppendTriangle(ba, bb, tb, groupId);
                welded.AppendTriangle(ba, tb, ta, groupId);
            }
        }

        AddWeldedWalls(outer, 2);
        foreach (var h in holeRings) AddWeldedWalls(h, 3);

        if (welded.TriangleCount >= 4 && MeshMeasurements.VolumeArea(welded, welded.TriangleIndices(), welded.GetVertex).x < 0)
            welded.ReverseOrientation();
        welded.CompactInPlace();
        return welded;
    }

    public static HouseArchetype BuildHouseArchetype(int variant)
    {
        var (name, bodyFp, roofFp, wallH, slope) = (variant % 4) switch
        {
            0 => (
                "HippedCottage",
                new GeneralPolygon2d(MakeRect(-2.8, -2.5, 2.8, 2.5)),
                new GeneralPolygon2d(MakeRect(-3.15, -2.85, 3.15, 2.85)),
                4.8,
                1.05),
            1 => (
                "LShapeTownhouse",
                new GeneralPolygon2d(MakePoly(
                    (-3.2, -2.6), (3.0, -2.6), (3.0, 0.2),
                    (0.2, 0.2), (0.2, 3.0), (-3.2, 3.0))),
                new GeneralPolygon2d(MakePoly(
                    (-3.55, -2.95), (3.35, -2.95), (3.35, 0.55),
                    (0.55, 0.55), (0.55, 3.35), (-3.55, 3.35))),
                5.4,
                0.98),
            2 => (
                "TShapeHall",
                new GeneralPolygon2d(MakePoly(
                    (-3.6, -2.2), (3.6, -2.2), (3.6, 0.4),
                    (1.5, 0.4), (1.5, 3.2), (-1.5, 3.2),
                    (-1.5, 0.4), (-3.6, 0.4))),
                new GeneralPolygon2d(MakePoly(
                    (-3.95, -2.55), (3.95, -2.55), (3.95, 0.75),
                    (1.85, 0.75), (1.85, 3.55), (-1.85, 3.55),
                    (-1.85, 0.75), (-3.95, 0.75))),
                5.2,
                0.92),
            _ => (
                "CourtyardGuild",
                MakeCourtyard(4.0, 3.6, 1.45, 1.25),
                MakeCourtyard(4.35, 3.95, 1.15, 0.95),
                5.0,
                1.00)
        };

        var bodyMesh = BuildExtrudedFootprint(bodyFp, 0.0, wallH);
        var roofMesh = BuildPolygonRoof(roofFp, slope: slope, baseZ: wallH - 0.1)
                       ?? BuildExtrudedFootprint(roofFp, wallH - 0.1, wallH + 2.8);

        var bodyPkg = BakeUvAndAo(bodyMesh, resolution: 128, aoSamples: 16);
        var roofPkg = BakeUvAndAo(roofMesh, resolution: 128, aoSamples: 16);
        return new HouseArchetype(variant % 4, name, bodyPkg, roofPkg, wallH);
    }

    public static BakedMeshPackage BuildKeepRoofPackage()
    {
        var fp = MakeRect(-13.8, -13.8, 13.8, 13.8);
        var roof = BuildPolygonRoof(fp, slope: 0.90, mode: PolygonRoofMode.Bevel, bevelWidth: 10.5, baseZ: 0.0)
                   ?? BuildPolygonRoof(fp, slope: 0.90, baseZ: 0.0)!;
        return BakeUvAndAo(roof, resolution: 128, aoSamples: 16);
    }

    public static BakedMeshPackage BuildTowerRoofCapPackage()
    {
        var octagon = new Polygon2d();
        const int sides = 8;
        const double r = 6.2;
        for (int i = 0; i < sides; i++)
        {
            double ang = (i + 0.5) * (Math.PI * 2.0 / sides);
            octagon.AppendVertex(new Vector2d(Math.Cos(ang) * r, Math.Sin(ang) * r));
        }
        var roof = BuildPolygonRoof(octagon, slope: 1.45, mode: PolygonRoofMode.FullRoof, baseZ: 0.0)!;
        return BakeUvAndAo(roof, resolution: 128, aoSamples: 16);
    }

    /// <summary>
    /// Computes packed UVs via UVAtlasGenerator, tangent frames via MeshTangents, and bakes
    /// ambient occlusion + subtle curvature shading via MeshAttributeBaker.
    /// </summary>
    public static BakedMeshPackage BakeUvAndAo(DMesh3 source, int resolution = 128, int aoSamples = 16)
    {
        var clean = new DMesh3(source);
        clean.CompactInPlace();
        MeshNormals.QuickCompute(clean);

        DMesh3 target = clean;
        bool hasUvs = false;
        try
        {
            var uvGen = new UVAtlasGenerator(clean)
            {
                Padding = 0.02,
                Pack = true
            };
            if (uvGen.Compute() && uvGen.AtlasMesh != null && uvGen.AtlasMesh.HasVertexUVs)
            {
                target = uvGen.AtlasMesh;
                target.CompactInPlace();
                MeshNormals.QuickCompute(target);
                hasUvs = true;
            }
        }
        catch
        {
            hasUvs = false;
        }

        if (!hasUvs)
        {
            ApplyBoxProjectedUVs(target, uvScale: 0.25);
            hasUvs = target.HasVertexUVs;
        }

        bool hasTangents = false;
        if (hasUvs)
        {
            try
            {
                var tangents = new MeshTangents(target) { UvOrigin = UvOrigin.TopLeft };
                hasTangents = tangents.Compute();
            }
            catch
            {
                hasTangents = false;
            }
        }

        byte[] aoBytes;
        bool bakeOk = false;
        try
        {
            var baker = new MeshAttributeBaker(clean, target)
            {
                Width = resolution,
                Height = resolution,
                SuperSampling = 1,
                AoSampleCount = aoSamples,
                DilationPixels = 4,
                Channels = BakeChannels.AmbientOcclusion | BakeChannels.Curvature,
                UvOrigin = UvOrigin.TopLeft,
                Parallel = true
            };
            if (baker.Compute() && baker.Status == MeshAttributeBakerStatus.Success)
            {
                aoBytes = baker.EncodeAoRgba8();
                // Blend subtle curvature crease shading into AO texture so roof hips and eaves pop cleanly
                if (baker.Curvature.Length == resolution * resolution)
                {
                    for (int i = 0; i < resolution * resolution; i++)
                    {
                        float ao = baker.AmbientOcclusion[i];
                        if (!float.IsFinite(ao)) ao = 1.0f;
                        float curv = baker.Curvature[i];
                        if (!float.IsFinite(curv)) curv = 0.0f;
                        float combined = Math.Clamp(ao * (1.0f - Math.Clamp(curv * 0.12f, -0.10f, 0.18f)), 0.25f, 1.0f);
                        byte b = (byte)Math.Round(combined * 255.0f);
                        int p = i * 4;
                        aoBytes[p] = b;
                        aoBytes[p + 1] = b;
                        aoBytes[p + 2] = b;
                        aoBytes[p + 3] = 255;
                    }
                }
                bakeOk = true;
            }
            else
            {
                aoBytes = MakeWhiteRgba8(resolution, resolution);
            }
        }
        catch
        {
            aoBytes = MakeWhiteRgba8(resolution, resolution);
        }

        return new BakedMeshPackage(target, resolution, resolution, aoBytes, hasUvs, hasTangents, bakeOk);
    }

    /// <summary>Assigns simple deterministic box-projected vertex UVs scaled in world meters.</summary>
    public static void ApplyBoxProjectedUVs(DMesh3 mesh, double uvScale = 0.125)
    {
        if (!mesh.HasVertexNormals) MeshNormals.QuickCompute(mesh);
        mesh.EnableVertexUVs(Vector2f.Zero);
        foreach (int vid in mesh.VertexIndices())
        {
            var v = mesh.GetVertex(vid);
            var n = mesh.GetVertexNormal(vid);
            double ax = Math.Abs(n.x), ay = Math.Abs(n.y), az = Math.Abs(n.z);
            Vector2f uv = (az >= ax && az >= ay)
                ? new Vector2f((float)(v.x * uvScale), (float)(v.y * uvScale))
                : (ax >= ay)
                    ? new Vector2f((float)(v.y * uvScale), (float)(v.z * uvScale))
                    : new Vector2f((float)(v.x * uvScale), (float)(v.z * uvScale));
            mesh.SetVertexUV(vid, uv);
        }
    }

    private static byte[] MakeWhiteRgba8(int w, int h)
    {
        var data = new byte[w * h * 4];
        Array.Fill(data, (byte)255);
        return data;
    }

    private static Polygon2d MakeRect(double x0, double y0, double x1, double y1) =>
        new(new[] { new Vector2d(x0, y0), new Vector2d(x1, y0), new Vector2d(x1, y1), new Vector2d(x0, y1) });

    private static Polygon2d MakePoly(params (double x, double y)[] pts)
    {
        var poly = new Polygon2d();
        foreach (var (x, y) in pts) poly.AppendVertex(new Vector2d(x, y));
        if (poly.IsClockwise) poly.Reverse();
        return poly;
    }

    private static GeneralPolygon2d MakeCourtyard(double halfW, double halfD, double holeW, double holeD)
    {
        var gp = new GeneralPolygon2d(MakeRect(-halfW, -halfD, halfW, halfD));
        var hole = MakeRect(-holeW, -holeD, holeW, holeD);
        hole.Reverse(); // CW hole
        gp.AddHole(hole);
        return gp;
    }
}
