using g3;

namespace LanternLane.Vigil.Core.Vigil25DNext;

/// <summary>
/// Per-triangle solid geometry record belonging to a closed, oriented 2-manifold architectural solid block.
/// Designed to map cleanly into <see cref="DMesh3"/> and graduate directly into geometry3Sharp.
/// </summary>
public readonly struct SolidTriangle
{
    public Vector3d A { get; }
    public Vector3d B { get; }
    public Vector3d C { get; }
    public Vector3d NormalA { get; }
    public Vector3d NormalB { get; }
    public Vector3d NormalC { get; }
    public Vector2d UvA { get; }
    public Vector2d UvB { get; }
    public Vector2d UvC { get; }
    public int MaterialId { get; }
    public int SolidId { get; }

    public SolidTriangle(
        Vector3d a,
        Vector3d b,
        Vector3d c,
        Vector3d normalA,
        Vector3d normalB,
        Vector3d normalC,
        Vector2d uvA,
        Vector2d uvB,
        Vector2d uvC,
        int materialId,
        int solidId)
    {
        A = a;
        B = b;
        C = c;
        NormalA = normalA;
        NormalB = normalB;
        NormalC = normalC;
        UvA = uvA;
        UvB = uvB;
        UvC = uvC;
        MaterialId = materialId;
        SolidId = solidId;
    }

    /// <summary>
    /// Computes the unit geometric face normal for counter-clockwise outward winding.
    /// Returns <see cref="Vector3d.AxisY"/> if the triangle is degenerate.
    /// </summary>
    public Vector3d ComputeGeometricNormal()
    {
        Vector3d n = (B - A).Cross(C - A);
        double len = n.Length;
        return len > 1e-14 ? n / len : Vector3d.AxisY;
    }

    /// <summary>
    /// Computes the non-negative surface area of the triangle.
    /// </summary>
    public double ComputeArea()
    {
        return 0.5 * (B - A).Cross(C - A).Length;
    }

    /// <summary>
    /// Computes this triangle's contribution to the divergence-theorem signed volume of a closed solid.
    /// </summary>
    public double ComputeSignedVolumeContribution()
    {
        return A.Dot(B.Cross(C)) / 6.0;
    }
}

/// <summary>
/// A single closed, oriented 2-manifold architectural solid block (wall, buttress, slab, vault rib, or roof leaf)
/// within a <see cref="SolidArchitectureShell"/>.
/// </summary>
public sealed class SolidArchitectureBlock
{
    private readonly List<SolidTriangle> _triangles = new();
    private AxisAlignedBox3d _bounds = AxisAlignedBox3d.Empty;

    public int SolidId { get; }
    public string Name { get; }
    public AxisAlignedBox3d Bounds => _bounds;
    public IReadOnlyList<SolidTriangle> Triangles => _triangles;
    public int TriangleCount => _triangles.Count;

    internal SolidArchitectureBlock(int solidId, string name)
    {
        SolidId = solidId;
        Name = name;
    }

    internal void AddTriangleInternal(SolidTriangle tri)
    {
        _triangles.Add(tri);
        _bounds.Contain(tri.A);
        _bounds.Contain(tri.B);
        _bounds.Contain(tri.C);
    }

    internal void RebuildBounds()
    {
        _bounds = AxisAlignedBox3d.Empty;
        for (int i = 0; i < _triangles.Count; i++)
        {
            SolidTriangle tri = _triangles[i];
            _bounds.Contain(tri.A);
            _bounds.Contain(tri.B);
            _bounds.Contain(tri.C);
        }
    }

    /// <summary>
    /// Computes the signed enclosed volume of this solid block (positive for outward counter-clockwise winding).
    /// </summary>
    public double ComputeSignedVolume()
    {
        double sum = 0.0;
        for (int i = 0; i < _triangles.Count; i++)
            sum += _triangles[i].ComputeSignedVolumeContribution();
        return sum;
    }

    /// <summary>
    /// Verifies that every vertex is finite, every triangle has positive area, every undirected edge is shared
    /// by exactly two oppositely oriented half-edges (closed oriented 2-manifold), and signed volume is positive.
    /// </summary>
    public bool IsWatertight(double positionTolerance = 1e-5)
    {
        if (_triangles.Count < 4)
            return false;

        double tol = Math.Max(positionTolerance, 1e-9);
        var weldPool = new LiveCrossSection3d.QuantizedVertexPool3d(tol);
        var directedEdges = new Dictionary<LiveCrossSection3d.EdgeKey, int>();

        for (int i = 0; i < _triangles.Count; i++)
        {
            SolidTriangle t = _triangles[i];
            if (!t.A.IsFinite || !t.B.IsFinite || !t.C.IsFinite)
                return false;
            if (!t.NormalA.IsFinite || !t.NormalB.IsFinite || !t.NormalC.IsFinite)
                return false;
            if (!t.UvA.IsFinite || !t.UvB.IsFinite || !t.UvC.IsFinite)
                return false;
            if (t.ComputeArea() <= 1e-10)
                return false;

            int ia = weldPool.GetOrAdd(t.A);
            int ib = weldPool.GetOrAdd(t.B);
            int ic = weldPool.GetOrAdd(t.C);
            if (ia == ib || ib == ic || ic == ia)
                return false;

            if (!RegisterDirectedEdge(directedEdges, ia, ib)) return false;
            if (!RegisterDirectedEdge(directedEdges, ib, ic)) return false;
            if (!RegisterDirectedEdge(directedEdges, ic, ia)) return false;
        }

        // Every directed edge (u, v) must have exactly one opposite directed edge (v, u).
        foreach (KeyValuePair<LiveCrossSection3d.EdgeKey, int> kv in directedEdges)
        {
            if (kv.Value != 1)
                return false;
            var opposite = new LiveCrossSection3d.EdgeKey(kv.Key.B, kv.Key.A);
            if (!directedEdges.TryGetValue(opposite, out int oppCount) || oppCount != 1)
                return false;
        }

        return ComputeSignedVolume() > 1e-7;
    }

    private static bool RegisterDirectedEdge(Dictionary<LiveCrossSection3d.EdgeKey, int> map, int a, int b)
    {
        var key = new LiveCrossSection3d.EdgeKey(a, b);
        if (map.TryGetValue(key, out int count))
        {
            if (count >= 1)
                return false; // Duplicate same-direction half-edge -> non-manifold or flipped face.
            map[key] = count + 1;
        }
        else
        {
            map[key] = 1;
        }
        return true;
    }
}

/// <summary>
/// Collection of closed watertight 3D solid blocks representing an architectural structure.
/// Stores clean triangle soup grouped by solid block ID with per-face material tags and
/// supports lossless conversion to <see cref="DMesh3"/>.
/// </summary>
public sealed class SolidArchitectureShell
{
    public const int MaterialExteriorStone = 0;
    public const int MaterialRoofSlate = 1;
    public const int MaterialInteriorVaulted = 2;
    public const int MaterialCutCap = 3;

    private readonly List<SolidArchitectureBlock> _blocks = new();
    private readonly List<SolidTriangle> _triangles = new();
    private AxisAlignedBox3d _bounds = AxisAlignedBox3d.Empty;

    public IReadOnlyList<SolidArchitectureBlock> Blocks => _blocks;
    public IReadOnlyList<SolidTriangle> Triangles => _triangles;
    public AxisAlignedBox3d Bounds => _bounds;
    public int BlockCount => _blocks.Count;
    public int TriangleCount => _triangles.Count;

    /// <summary>
    /// Creates and registers a new solid block, returning its zero-based <c>solidId</c>.
    /// </summary>
    public int BeginBlock(string name)
    {
        int id = _blocks.Count;
        _blocks.Add(new SolidArchitectureBlock(id, name ?? $"block_{id}"));
        return id;
    }

    /// <summary>
    /// Appends a triangle with flat geometric normals derived from counter-clockwise outward winding.
    /// </summary>
    public void AddTriangle(
        int solidId,
        Vector3d a,
        Vector3d b,
        Vector3d c,
        Vector2d uvA,
        Vector2d uvB,
        Vector2d uvC,
        int materialId)
    {
        Vector3d n = (b - a).Cross(c - a);
        double len = n.Length;
        Vector3d unitN = len > 1e-14 ? n / len : Vector3d.AxisY;
        AddTriangle(solidId, a, b, c, unitN, unitN, unitN, uvA, uvB, uvC, materialId);
    }

    /// <summary>
    /// Appends a triangle with explicit per-vertex normals and UVs.
    /// </summary>
    public void AddTriangle(
        int solidId,
        Vector3d a,
        Vector3d b,
        Vector3d c,
        Vector3d nA,
        Vector3d nB,
        Vector3d nC,
        Vector2d uvA,
        Vector2d uvB,
        Vector2d uvC,
        int materialId)
    {
        if (solidId < 0 || solidId >= _blocks.Count)
            throw new ArgumentOutOfRangeException(nameof(solidId));

        if (!a.IsFinite || !b.IsFinite || !c.IsFinite)
            return;
        if (0.5 * (b - a).Cross(c - a).Length <= 1e-12)
            return;

        Vector3d fallback = (b - a).Cross(c - a).Normalized;
        if (fallback.LengthSquared < 0.5)
            fallback = Vector3d.AxisY;

        Vector3d na = SafeNormalize(nA, fallback);
        Vector3d nb = SafeNormalize(nB, fallback);
        Vector3d nc = SafeNormalize(nC, fallback);

        var tri = new SolidTriangle(a, b, c, na, nb, nc, uvA, uvB, uvC, materialId, solidId);
        _blocks[solidId].AddTriangleInternal(tri);
        _triangles.Add(tri);
        _bounds.Contain(a);
        _bounds.Contain(b);
        _bounds.Contain(c);
    }

    /// <summary>
    /// Appends a planar counter-clockwise quad as two triangles with world-space planar UVs.
    /// </summary>
    public void AddQuad(
        int solidId,
        Vector3d a,
        Vector3d b,
        Vector3d c,
        Vector3d d,
        int materialId,
        double uvScale = 0.25)
    {
        Vector3d n = (b - a).Cross(c - a);
        if (n.LengthSquared <= 1e-24)
            n = (c - a).Cross(d - a);
        Vector3d unitN = SafeNormalize(n, Vector3d.AxisY);

        Vector2d uvA = ProjectPlanarUv(a, unitN, uvScale);
        Vector2d uvB = ProjectPlanarUv(b, unitN, uvScale);
        Vector2d uvC = ProjectPlanarUv(c, unitN, uvScale);
        Vector2d uvD = ProjectPlanarUv(d, unitN, uvScale);

        AddTriangle(solidId, a, b, c, unitN, unitN, unitN, uvA, uvB, uvC, materialId);
        AddTriangle(solidId, a, c, d, unitN, unitN, unitN, uvA, uvC, uvD, materialId);
    }

    /// <summary>
    /// Appends a closed outward-oriented axis-aligned box with a single material ID on all six faces.
    /// </summary>
    public void AddBox(
        int solidId,
        double minX,
        double maxX,
        double minY,
        double maxY,
        double minZ,
        double maxZ,
        int materialId,
        double uvScale = 0.25)
    {
        AddBox(solidId, minX, maxX, minY, maxY, minZ, maxZ,
            materialId, materialId, materialId, materialId, materialId, materialId, uvScale);
    }

    /// <summary>
    /// Appends a closed outward-oriented axis-aligned box with per-face material IDs.
    /// </summary>
    public void AddBox(
        int solidId,
        double minX,
        double maxX,
        double minY,
        double maxY,
        double minZ,
        double maxZ,
        int matNegX,
        int matPosX,
        int matNegY,
        int matPosY,
        int matNegZ,
        int matPosZ,
        double uvScale = 0.25)
    {
        if (maxX <= minX || maxY <= minY || maxZ <= minZ)
            return;

        Vector3d p000 = new(minX, minY, minZ);
        Vector3d p100 = new(maxX, minY, minZ);
        Vector3d p110 = new(maxX, maxY, minZ);
        Vector3d p010 = new(minX, maxY, minZ);
        Vector3d p001 = new(minX, minY, maxZ);
        Vector3d p101 = new(maxX, minY, maxZ);
        Vector3d p111 = new(maxX, maxY, maxZ);
        Vector3d p011 = new(minX, maxY, maxZ);

        AddQuad(solidId, p001, p101, p111, p011, matPosZ, uvScale); // +Z front
        AddQuad(solidId, p100, p000, p010, p110, matNegZ, uvScale); // -Z back
        AddQuad(solidId, p101, p100, p110, p111, matPosX, uvScale); // +X right
        AddQuad(solidId, p000, p001, p011, p010, matNegX, uvScale); // -X left
        AddQuad(solidId, p011, p111, p110, p010, matPosY, uvScale); // +Y top
        AddQuad(solidId, p000, p100, p101, p001, matNegY, uvScale); // -Y bottom
    }

    /// <summary>
    /// Recomputes per-block and overall world-space axis-aligned bounding boxes.
    /// </summary>
    public void FinalizeBounds()
    {
        _bounds = AxisAlignedBox3d.Empty;
        for (int i = 0; i < _blocks.Count; i++)
        {
            _blocks[i].RebuildBounds();
            if (_blocks[i].TriangleCount > 0)
                _bounds.Contain(_blocks[i].Bounds);
        }
    }

    /// <summary>
    /// Computes the total signed volume summed over all solid blocks.
    /// </summary>
    public double ComputeTotalSignedVolume()
    {
        double sum = 0.0;
        for (int i = 0; i < _blocks.Count; i++)
            sum += _blocks[i].ComputeSignedVolume();
        return sum;
    }

    /// <summary>
    /// Returns true if the shell contains at least one block and every solid block is a closed,
    /// watertight, positively oriented 2-manifold solid.
    /// </summary>
    public bool IsWatertight(double positionTolerance = 1e-5)
    {
        if (_blocks.Count == 0)
            return false;

        for (int i = 0; i < _blocks.Count; i++)
        {
            if (!_blocks[i].IsWatertight(positionTolerance))
                return false;
        }
        return true;
    }

    /// <summary>
    /// Exports this shell to a <see cref="DMesh3"/> carrying normals, UVs, and material IDs as face groups.
    /// When <paramref name="weldPerBlock"/> is true, coincident vertices within each solid block are welded
    /// so every block remains a closed manifold component.
    /// </summary>
    public DMesh3 ToDMesh3(bool weldPerBlock = true, double weldTolerance = 1e-5)
    {
        var mesh = new DMesh3(MeshComponents.VertexNormals | MeshComponents.VertexUVs | MeshComponents.FaceGroups);
        double tol = Math.Max(weldTolerance, 1e-9);

        for (int b = 0; b < _blocks.Count; b++)
        {
            SolidArchitectureBlock block = _blocks[b];
            LiveCrossSection3d.QuantizedVertexPool3d? pool = weldPerBlock ? new LiveCrossSection3d.QuantizedVertexPool3d(tol) : null;
            var localToMesh = weldPerBlock ? new List<int>() : null;

            for (int t = 0; t < block.Triangles.Count; t++)
            {
                SolidTriangle tri = block.Triangles[t];
                int va = AddOrGetMeshVertex(mesh, pool, localToMesh, tri.A, tri.NormalA, tri.UvA);
                int vb = AddOrGetMeshVertex(mesh, pool, localToMesh, tri.B, tri.NormalB, tri.UvB);
                int vc = AddOrGetMeshVertex(mesh, pool, localToMesh, tri.C, tri.NormalC, tri.UvC);
                if (va == vb || vb == vc || vc == va)
                    continue;

                mesh.AppendTriangle(new Index3i(va, vb, vc), tri.MaterialId);
            }
        }

        return mesh;
    }

    private static int AddOrGetMeshVertex(
        DMesh3 mesh,
        LiveCrossSection3d.QuantizedVertexPool3d? pool,
        List<int>? localToMesh,
        Vector3d pos,
        Vector3d normal,
        Vector2d uv)
    {
        if (pool != null && localToMesh != null)
        {
            int lid = pool.GetOrAdd(pos);
            if (lid < localToMesh.Count)
                return localToMesh[lid];

            var info = new NewVertexInfo(pos, new Vector3f((float)normal.x, (float)normal.y, (float)normal.z),
                Vector3f.One, new Vector2f((float)uv.x, (float)uv.y));
            int vid = mesh.AppendVertex(ref info);
            localToMesh.Add(vid);
            return vid;
        }
        else
        {
            var info = new NewVertexInfo(pos, new Vector3f((float)normal.x, (float)normal.y, (float)normal.z),
                Vector3f.One, new Vector2f((float)uv.x, (float)uv.y));
            return mesh.AppendVertex(ref info);
        }
    }

    internal static Vector3d SafeNormalize(Vector3d v, Vector3d fallback)
    {
        double len = v.Length;
        if (double.IsFinite(len) && len > 1e-12)
            return v / len;
        return fallback;
    }

    internal static Vector2d ProjectPlanarUv(Vector3d p, Vector3d unitNormal, double uvScale)
    {
        double ax = Math.Abs(unitNormal.x);
        double ay = Math.Abs(unitNormal.y);
        double az = Math.Abs(unitNormal.z);

        if (ay >= ax && ay >= az)
            return new Vector2d(p.x * uvScale, p.z * uvScale);
        if (ax >= az)
            return new Vector2d(p.z * uvScale, p.y * uvScale);
        return new Vector2d(p.x * uvScale, p.y * uvScale);
    }
}

/// <summary>
/// Deterministic real-time 3D cutaway architectural slicer and capped cross-section generator.
/// Supports both infinite half-space plane slicing (<see cref="SliceWithPlane"/>) and moving
/// windowed dollhouse cutaway boxes (<see cref="SliceWithCutawayBox"/>) with UV-mapped,
/// bevel-darkened masonry end-caps.
/// Designed to graduate directly into geometry3Sharp.
/// </summary>
public static class LiveCrossSection3d
{
    public const double DefaultWallThickness = 0.85;
    public const double DefaultCutUvScale = 0.35;
    public const double DefaultBevelDepth = 0.40;

    private const double PlaneEps = 1e-7;
    private const double AreaEps = 1e-10;
    private const double MergeTol2D = 5e-5;
    private const float CutBevelMin = 0.32f;

    /// <summary>
    /// Builds a multi-story watertight solid 3D Gothic Villa wing composed of non-overlapping closed solids:
    /// cellar foundation slab and walls (<c>y = floorY - 2.2 .. floorY</c>), cellar transverse vault ribs,
    /// grand hall floor deck and thick <c>0.85 m</c> outer stone walls (<c>y = floorY .. floorY + wallHeight</c>),
    /// 3 arched Gothic lancet windows pierced cleanly through the back wall, 4 stepped front exterior buttress piers,
    /// interior pointed vault ribs with wall pilasters, attic floor deck, gable end walls, pitched Gothic slate roof
    /// (<c>y = floorY + wallHeight .. floorY + wallHeight + 3.8</c> at default height), and thick attic rafters.
    /// </summary>
    public static SolidArchitectureShell BuildGothicVillaWing(
        double x0,
        double x1,
        double floorY = 0.0,
        double wallHeight = 7.4,
        double zBack = -6.8,
        double zFront = 2.4)
    {
        if (!double.IsFinite(x0) || !double.IsFinite(x1) || !double.IsFinite(floorY) ||
            !double.IsFinite(wallHeight) || !double.IsFinite(zBack) || !double.IsFinite(zFront))
        {
            throw new ArgumentException("Gothic Villa wing dimensions must be finite.");
        }
        if (x1 <= x0)
            throw new ArgumentException("x1 must be strictly greater than x0.", nameof(x1));
        if (wallHeight <= 0.5)
            throw new ArgumentException("wallHeight must be strictly greater than 0.5.", nameof(wallHeight));
        if (zFront <= zBack + 0.5)
            throw new ArgumentException("zFront must exceed zBack by more than 0.5.", nameof(zFront));

        const int matExt = SolidArchitectureShell.MaterialExteriorStone;
        const int matRoof = SolidArchitectureShell.MaterialRoofSlate;
        const int matInt = SolidArchitectureShell.MaterialInteriorVaulted;

        var shell = new SolidArchitectureShell();

        double width = x1 - x0;
        double depth = zFront - zBack;
        double wallT = Math.Min(DefaultWallThickness, Math.Min(width * 0.12, depth * 0.18));
        double innerX0 = x0 + wallT;
        double innerX1 = x1 - wallT;
        double innerW = innerX1 - innerX0;
        double innerZ0 = zBack + wallT;
        double innerZ1 = zFront - wallT;
        double innerD = innerZ1 - innerZ0;
        double zMid = 0.5 * (zBack + zFront);
        double halfD = 0.5 * depth;

        double topWallY = floorY + wallHeight;
        double cellarH = Math.Min(2.2, Math.Max(1.2, wallHeight * 0.30));
        if (Math.Abs(wallHeight - 7.4) < 1e-9)
            cellarH = 2.2;
        double cellarFloorY = floorY - cellarH;
        double footingThick = 0.56;
        double slabThick = Math.Min(0.42, Math.Min(cellarH * 0.25, wallHeight * 0.12));

        double roofHeight = Math.Abs(wallHeight - 7.4) < 1e-9 ? 3.8 : Math.Max(1.6, wallHeight * (3.8 / 7.4));
        double ridgeY = topWallY + roofHeight;
        double roofThick = Math.Min(0.48, roofHeight * 0.22);
        double overhangZ = Math.Min(0.55, depth * 0.08);
        double roofSlope = (ridgeY - (topWallY + roofThick)) / halfD;

        // 1. Cellar masonry foundation slab & thick enclosing foundation walls.
        int cellarSlab = shell.BeginBlock("cellar_foundation_slab");
        shell.AddBox(cellarSlab, x0, x1, cellarFloorY - footingThick, cellarFloorY, zBack, zFront,
            matExt, matExt, matExt, matInt, matExt, matExt);

        int cellarBack = shell.BeginBlock("cellar_back_wall");
        shell.AddBox(cellarBack, x0, x1, cellarFloorY, floorY, zBack, innerZ0,
            matExt, matExt, matExt, matExt, matExt, matInt);

        int cellarFront = shell.BeginBlock("cellar_front_wall");
        shell.AddBox(cellarFront, x0, x1, cellarFloorY, floorY, innerZ1, zFront,
            matExt, matExt, matExt, matExt, matInt, matExt);

        int cellarLeft = shell.BeginBlock("cellar_left_wall");
        shell.AddBox(cellarLeft, x0, innerX0, cellarFloorY, floorY, innerZ0, innerZ1,
            matExt, matInt, matExt, matExt, matExt, matExt);

        int cellarRight = shell.BeginBlock("cellar_right_wall");
        shell.AddBox(cellarRight, innerX1, x1, cellarFloorY, floorY, innerZ0, innerZ1,
            matInt, matExt, matExt, matExt, matExt, matExt);

        // 2. Grand hall floor deck & attic floor deck (strictly inside outer walls).
        int hallDeck = shell.BeginBlock("grand_hall_floor_deck");
        shell.AddBox(hallDeck, innerX0, innerX1, floorY - slabThick, floorY, innerZ0, innerZ1, matInt);

        int atticDeck = shell.BeginBlock("attic_floor_deck");
        shell.AddBox(atticDeck, innerX0, innerX1, topWallY - slabThick, topWallY, innerZ0, innerZ1, matInt);

        // 3. Cellar transverse stone vault ribs aligned to the 3 grand bays.
        double bayW = innerW / 3.0;
        double ribThickX = Math.Min(0.50, innerW * 0.06);
        double cellarRibTop = floorY - slabThick;
        double cellarRibSpring = cellarFloorY + Math.Min(0.85, (cellarRibTop - cellarFloorY) * 0.45);
        double cellarRibCrownBottom = cellarRibTop - Math.Min(0.36, (cellarRibTop - cellarRibSpring) * 0.42);
        var cellarRibProfile = BuildPointedArchRibProfileZY(innerZ0, innerZ1, cellarRibSpring, cellarRibCrownBottom, cellarRibTop, 5);
        for (int i = 1; i <= 2; i++)
        {
            double rx = innerX0 + bayW * i;
            int id = shell.BeginBlock($"cellar_vault_rib_{i - 1}");
            AddExtrudedPolygonX(shell, id, rx - 0.5 * ribThickX, rx + 0.5 * ribThickX, cellarRibProfile, matInt, matInt, matInt);
        }

        // 4. Grand hall back wall with 3 true pointed Gothic lancet window openings.
        BuildPiercedLancetBackWall(shell, x0, x1, innerX0, innerX1, floorY, topWallY, zBack, innerZ0, wallHeight, matExt, matInt);

        // Exterior projecting stone window sills on the back wall (non-overlapping with wall face zBack).
        double sillProtrude = Math.Min(0.20, depth * 0.04);
        double sillThickY = Math.Min(0.18, wallHeight * 0.035);
        double winW = Math.Min(2.4, bayW * 0.38);
        double winSillY = floorY + wallHeight * 0.22;
        for (int i = 0; i < 3; i++)
        {
            double cx = innerX0 + bayW * (i + 0.5);
            double sx0 = cx - 0.5 * winW - 0.14;
            double sx1 = cx + 0.5 * winW + 0.14;
            int sillId = shell.BeginBlock($"back_window_sill_{i}");
            shell.AddBox(sillId, Math.Max(x0, sx0), Math.Min(x1, sx1),
                winSillY - sillThickY, winSillY, zBack - sillProtrude, zBack, matExt);
        }

        // 5. Thick solid grand hall front facade wall + recessed Gothic blind-lancet exterior surrounds.
        int frontWall = shell.BeginBlock("grand_hall_front_wall");
        shell.AddBox(frontWall, x0, x1, floorY, topWallY, innerZ1, zFront,
            matExt, matExt, matExt, matExt, matInt, matExt);

        double trimDepth = Math.Min(0.16, depth * 0.03);
        double trimW = Math.Min(0.24, bayW * 0.06);
        double winTopY = floorY + wallHeight * 0.80;
        for (int i = 0; i < 3; i++)
        {
            double cx = innerX0 + bayW * (i + 0.5);
            double fx0 = cx - 0.5 * winW;
            double fx1 = cx + 0.5 * winW;

            int sId = shell.BeginBlock($"front_bay_sill_{i}");
            shell.AddBox(sId, fx0 - trimW, fx1 + trimW, winSillY - sillThickY, winSillY, zFront, zFront + trimDepth * 1.25, matExt);

            int lId = shell.BeginBlock($"front_bay_jamb_l_{i}");
            shell.AddBox(lId, fx0 - trimW, fx0, winSillY, winTopY, zFront, zFront + trimDepth, matExt);

            int rId = shell.BeginBlock($"front_bay_jamb_r_{i}");
            shell.AddBox(rId, fx1, fx1 + trimW, winSillY, winTopY, zFront, zFront + trimDepth, matExt);

            int hId = shell.BeginBlock($"front_bay_lintel_{i}");
            shell.AddBox(hId, fx0 - trimW, fx1 + trimW, winTopY, winTopY + sillThickY, zFront, zFront + trimDepth * 1.15, matExt);
        }

        // 6. Grand hall left & right solid end walls.
        int hallLeft = shell.BeginBlock("grand_hall_left_wall");
        shell.AddBox(hallLeft, x0, innerX0, floorY, topWallY, innerZ0, innerZ1,
            matExt, matInt, matExt, matExt, matExt, matExt);

        int hallRight = shell.BeginBlock("grand_hall_right_wall");
        shell.AddBox(hallRight, innerX1, x1, floorY, topWallY, innerZ0, innerZ1,
            matInt, matExt, matExt, matExt, matExt, matExt);

        // 7. Four stepped exterior Gothic buttress piers on the front facade.
        double buttW = Math.Min(0.76, Math.Max(0.32, width * 0.032));
        double buttD1 = Math.Min(1.12, depth * 0.14);
        double buttD2 = buttD1 * 0.68;
        double buttD3 = buttD1 * 0.30;
        double buttY1 = floorY + Math.Min(0.95, wallHeight * 0.18);
        double buttY2 = buttY1 + Math.Min(0.45, wallHeight * 0.08);
        double buttY3 = topWallY - Math.Min(1.25, wallHeight * 0.22);
        double buttY4 = topWallY - Math.Min(0.55, wallHeight * 0.10);

        var buttressProfile = new List<Vector2d>
        {
            new(zFront, cellarFloorY),
            new(zFront + buttD1, cellarFloorY),
            new(zFront + buttD1, buttY1),
            new(zFront + buttD2, buttY2),
            new(zFront + buttD2, buttY3),
            new(zFront + buttD3, buttY4),
            new(zFront, buttY4)
        };

        double[] buttressCenters =
        {
            x0 + 0.5 * buttW,
            innerX0 + bayW,
            innerX0 + 2.0 * bayW,
            x1 - 0.5 * buttW
        };
        for (int i = 0; i < buttressCenters.Length; i++)
        {
            double bx = buttressCenters[i];
            int bId = shell.BeginBlock($"front_buttress_{i}");
            AddExtrudedPolygonX(shell, bId, bx - 0.5 * buttW, bx + 0.5 * buttW, buttressProfile, matExt, matExt, matExt);
        }

        // 8. Interior vaulted grand hall ceiling ribs & supporting wall pilasters.
        double ribTop = topWallY - slabThick;
        double ribSpring = topWallY - Math.Min(2.9, wallHeight * 0.40);
        double ribCrownBottom = ribTop - Math.Min(0.44, (ribTop - ribSpring) * 0.25);
        double pilasterDepth = Math.Min(0.40, innerD * 0.08);
        var hallRibProfile = BuildPointedArchRibProfileZY(innerZ0, innerZ1, ribSpring, ribCrownBottom, ribTop, 6);

        double[] ribRangesX0 = { innerX0, innerX0 + bayW - 0.5 * ribThickX, innerX0 + 2.0 * bayW - 0.5 * ribThickX, innerX1 - 0.8 * ribThickX };
        double[] ribRangesX1 = { innerX0 + 0.8 * ribThickX, innerX0 + bayW + 0.5 * ribThickX, innerX0 + 2.0 * bayW + 0.5 * ribThickX, innerX1 };
        for (int i = 0; i < 4; i++)
        {
            double rx0 = ribRangesX0[i];
            double rx1 = ribRangesX1[i];
            int rId = shell.BeginBlock($"hall_vault_rib_{i}");
            AddExtrudedPolygonX(shell, rId, rx0, rx1, hallRibProfile, matInt, matInt, matInt);

            int pbId = shell.BeginBlock($"hall_pilaster_back_{i}");
            shell.AddBox(pbId, rx0, rx1, floorY, ribSpring, innerZ0, innerZ0 + pilasterDepth, matInt);

            int pfId = shell.BeginBlock($"hall_pilaster_front_{i}");
            shell.AddBox(pfId, rx0, rx1, floorY, ribSpring, innerZ1 - pilasterDepth, innerZ1, matInt);
        }

        // 9. Left & right triangular attic gable end walls tucked strictly below inner roof soffit.
        double innerRidgeY = ridgeY - roofThick;
        var gableProfile = new List<Vector2d>
        {
            new(zBack, topWallY),
            new(zFront, topWallY),
            new(zMid, innerRidgeY)
        };
        int gableL = shell.BeginBlock("gable_end_left");
        AddExtrudedPolygonX(shell, gableL, x0, innerX0, gableProfile, matExt, matInt, matExt);

        int gableR = shell.BeginBlock("gable_end_right");
        AddExtrudedPolygonX(shell, gableR, innerX1, x1, gableProfile, matInt, matExt, matExt);

        // 10. Thick pitched Gothic slate roof shells overhanging eaves cleanly in Z.
        double eaveZBack = zBack - overhangZ;
        double eaveZFront = zFront + overhangZ;
        double eaveInnerY = topWallY - overhangZ * roofSlope;
        double eaveOuterY = eaveInnerY + roofThick;

        var backRoofProfile = new List<Vector2d>
        {
            new(eaveZBack, eaveInnerY),
            new(zMid, innerRidgeY),
            new(zMid, ridgeY),
            new(eaveZBack, eaveOuterY)
        };
        int roofBack = shell.BeginBlock("roof_slate_back");
        AddExtrudedPolygonX(shell, roofBack, x0, x1, backRoofProfile, matRoof, matRoof, matRoof, matInt, edgeIdxInner: 0);

        var frontRoofProfile = new List<Vector2d>
        {
            new(zMid, innerRidgeY),
            new(eaveZFront, eaveInnerY),
            new(eaveZFront, eaveOuterY),
            new(zMid, ridgeY)
        };
        int roofFront = shell.BeginBlock("roof_slate_front");
        AddExtrudedPolygonX(shell, roofFront, x0, x1, frontRoofProfile, matRoof, matRoof, matRoof, matInt, edgeIdxInner: 0);

        // 11. Four pairs of thick attic rafters strictly beneath the inner roof soffit and above attic floor.
        double rafterW = Math.Min(0.36, innerW * 0.04);
        double rafterDepth = Math.Min(0.40, roofHeight * 0.22);
        double ridgeGap = 0.02;
        double rzBackIn = innerZ0;
        double rzBackOut = zMid - ridgeGap;
        double rzFrontIn = zMid + ridgeGap;
        double rzFrontOut = innerZ1;

        var backRafterProfile = new List<Vector2d>
        {
            new(rzBackIn, Math.Max(topWallY, InnerRoofY(rzBackIn) - rafterDepth)),
            new(rzBackOut, Math.Max(topWallY, InnerRoofY(rzBackOut) - rafterDepth)),
            new(rzBackOut, InnerRoofY(rzBackOut)),
            new(rzBackIn, InnerRoofY(rzBackIn))
        };
        var frontRafterProfile = new List<Vector2d>
        {
            new(rzFrontIn, Math.Max(topWallY, InnerRoofY(rzFrontIn) - rafterDepth)),
            new(rzFrontOut, Math.Max(topWallY, InnerRoofY(rzFrontOut) - rafterDepth)),
            new(rzFrontOut, InnerRoofY(rzFrontOut)),
            new(rzFrontIn, InnerRoofY(rzFrontIn))
        };

        double[] rafterCenters =
        {
            innerX0 + 0.5 * rafterW + 0.15,
            innerX0 + bayW,
            innerX0 + 2.0 * bayW,
            innerX1 - 0.5 * rafterW - 0.15
        };
        for (int i = 0; i < rafterCenters.Length; i++)
        {
            double rc = rafterCenters[i];
            int rbId = shell.BeginBlock($"attic_rafter_back_{i}");
            AddExtrudedPolygonX(shell, rbId, rc - 0.5 * rafterW, rc + 0.5 * rafterW, backRafterProfile, matInt, matInt, matInt);

            int rfId = shell.BeginBlock($"attic_rafter_front_{i}");
            AddExtrudedPolygonX(shell, rfId, rc - 0.5 * rafterW, rc + 0.5 * rafterW, frontRafterProfile, matInt, matInt, matInt);
        }

        shell.FinalizeBounds();
        return shell;

        double InnerRoofY(double z) => topWallY + (halfD - Math.Abs(z - zMid)) * roofSlope;
    }

    /// <summary>
    /// Deterministically clips <paramref name="shell"/> against an infinite half-space plane, keeping geometry where
    /// <c>Dot(p - planeOrigin, planeNormal) &gt;= 0</c>. Generates UV-mapped masonry cross-section end-caps in
    /// <paramref name="cutCaps"/> with outward normal <c>-planeNormal.Normalized</c>, interior distance bevel darkening
    /// in <c>COLOR.r</c>, and cut-seam highlight <c>COLOR.g = 1.0f</c>.
    /// </summary>
    public static void SliceWithPlane(
        SolidArchitectureShell shell,
        Vector3d planeOrigin,
        Vector3d planeNormal,
        out NextGenMeshBuffer exteriorAndInterior,
        out NextGenMeshBuffer cutCaps)
    {
        exteriorAndInterior = new NextGenMeshBuffer();
        cutCaps = new NextGenMeshBuffer();

        if (shell == null || shell.BlockCount == 0 || shell.TriangleCount == 0)
            return;
        if (!planeOrigin.IsFinite || !planeNormal.IsFinite)
            return;

        double nLen = planeNormal.Length;
        if (nLen <= 1e-12)
            return;

        Vector3d unitN = planeNormal / nLen;
        Vector3d capNormal = -unitN;
        BuildCapBasis(capNormal, out Vector3d basisU, out Vector3d basisV);

        var cutSegments = new List<CutSegment2d>(64);
        var clippedTris = new List<SolidTriangle>(64);

        for (int b = 0; b < shell.Blocks.Count; b++)
        {
            SolidArchitectureBlock block = shell.Blocks[b];
            if (block.TriangleCount == 0)
                continue;

            int side = ClassifyBoxAgainstPlane(block.Bounds, planeOrigin, unitN);
            if (side < 0)
            {
                continue; // Entire solid block is on the removed side.
            }
            if (side > 0)
            {
                for (int t = 0; t < block.Triangles.Count; t++)
                    EmitShellTriangle(exteriorAndInterior, block.Triangles[t]);
                continue;
            }

            // Block overlaps plane; verify exact vertex straddle before emitting cut caps.
            cutSegments.Clear();
            clippedTris.Clear();
            bool hasPos = false;
            bool hasNeg = false;
            for (int t = 0; t < block.Triangles.Count; t++)
            {
                SolidTriangle tri = block.Triangles[t];
                double dA = (tri.A - planeOrigin).Dot(unitN);
                double dB = (tri.B - planeOrigin).Dot(unitN);
                double dC = (tri.C - planeOrigin).Dot(unitN);
                if (dA > PlaneEps || dB > PlaneEps || dC > PlaneEps) hasPos = true;
                if (dA < -PlaneEps || dB < -PlaneEps || dC < -PlaneEps) hasNeg = true;
                if (hasPos && hasNeg) break;
            }

            if (!hasNeg)
            {
                for (int t = 0; t < block.Triangles.Count; t++)
                    EmitShellTriangle(exteriorAndInterior, block.Triangles[t]);
                continue;
            }
            if (!hasPos)
            {
                continue;
            }

            for (int t = 0; t < block.Triangles.Count; t++)
                ClipTriangleWithPlane(block.Triangles[t], planeOrigin, unitN, basisU, basisV, clippedTris, cutSegments);

            for (int i = 0; i < clippedTris.Count; i++)
                EmitShellTriangle(exteriorAndInterior, clippedTris[i]);

            if (cutSegments.Count >= 3)
                EmitCapFromSegments(cutCaps, cutSegments, planeOrigin, capNormal, basisU, basisV, null);
        }
    }

    /// <summary>
    /// Peels open only the front cutaway prism <c>x in (minX, maxX), y in (minY, maxY), z &gt; cutZ</c>,
    /// preserving the intact outer Gothic stone facade and pitched roof outside the window while generating
    /// real capped masonry cross-section walls along all active vertical, horizontal, and rear cut faces.
    /// </summary>
    public static void SliceWithCutawayBox(
        SolidArchitectureShell shell,
        double minX,
        double maxX,
        double minY,
        double maxY,
        double cutZ,
        out NextGenMeshBuffer visibleShell,
        out NextGenMeshBuffer cutCaps)
    {
        visibleShell = new NextGenMeshBuffer();
        cutCaps = new NextGenMeshBuffer();

        if (shell == null || shell.BlockCount == 0 || shell.TriangleCount == 0)
            return;
        if (!double.IsFinite(minX) || !double.IsFinite(maxX) ||
            !double.IsFinite(minY) || !double.IsFinite(maxY) || !double.IsFinite(cutZ))
        {
            EmitEntireShell(shell, visibleShell);
            return;
        }

        // Closed or empty cutaway box leaves the entire structure intact with zero caps.
        if (maxX <= minX + 1e-6 || maxY <= minY + 1e-6 || cutZ >= shell.Bounds.Max.z - 1e-6 ||
            maxX <= shell.Bounds.Min.x + 1e-6 || minX >= shell.Bounds.Max.x - 1e-6 ||
            maxY <= shell.Bounds.Min.y + 1e-6 || minY >= shell.Bounds.Max.y - 1e-6)
        {
            EmitEntireShell(shell, visibleShell);
            return;
        }

        // Five cutting planes bounding the removed region R = (minX, maxX) x (minY, maxY) x (cutZ, +inf).
        Vector3d oBack = new(0.0, 0.0, cutZ);
        Vector3d nBack = new(0.0, 0.0, -1.0); // kept z <= cutZ; cap normal +Z
        Vector3d nFront = new(0.0, 0.0, 1.0); // front remainder z >= cutZ

        Vector3d oLeft = new(minX, 0.0, 0.0);
        Vector3d nLeft = new(-1.0, 0.0, 0.0); // kept x <= minX; cap normal +X
        Vector3d nLeftIn = new(1.0, 0.0, 0.0);

        Vector3d oRight = new(maxX, 0.0, 0.0);
        Vector3d nRight = new(1.0, 0.0, 0.0); // kept x >= maxX; cap normal -X
        Vector3d nRightIn = new(-1.0, 0.0, 0.0);

        Vector3d oBottom = new(0.0, minY, 0.0);
        Vector3d nBottom = new(0.0, -1.0, 0.0); // kept y <= minY; cap normal +Y

        Vector3d oTop = new(0.0, maxY, 0.0);
        Vector3d nTop = new(0.0, 1.0, 0.0); // kept y >= maxY; cap normal -Y

        var clipBack = new CapClipWindow(minX, maxX, minY, maxY, double.NegativeInfinity, double.PositiveInfinity,
            useMinX: true, useMaxX: true, useMinY: true, useMaxY: true, useMinZ: false);
        var clipSideX = new CapClipWindow(double.NegativeInfinity, double.PositiveInfinity, minY, maxY, cutZ, double.PositiveInfinity,
            useMinX: false, useMaxX: false, useMinY: true, useMaxY: true, useMinZ: true);
        var clipSideY = new CapClipWindow(minX, maxX, double.NegativeInfinity, double.PositiveInfinity, cutZ, double.PositiveInfinity,
            useMinX: true, useMaxX: true, useMinY: false, useMaxY: false, useMinZ: true);

        var workA = new List<SolidTriangle>(64);
        var workB = new List<SolidTriangle>(64);
        var workC = new List<SolidTriangle>(64);
        var workD = new List<SolidTriangle>(64);
        var workE = new List<SolidTriangle>(64);
        var cutSegments = new List<CutSegment2d>(64);

        for (int b = 0; b < shell.Blocks.Count; b++)
        {
            SolidArchitectureBlock block = shell.Blocks[b];
            if (block.TriangleCount == 0)
                continue;

            AxisAlignedBox3d bb = block.Bounds;
            // Completely outside the open cutaway box R -> emit block intact.
            if (bb.Max.x <= minX + PlaneEps || bb.Min.x >= maxX - PlaneEps ||
                bb.Max.y <= minY + PlaneEps || bb.Min.y >= maxY - PlaneEps ||
                bb.Max.z <= cutZ + PlaneEps)
            {
                for (int t = 0; t < block.Triangles.Count; t++)
                    EmitShellTriangle(visibleShell, block.Triangles[t]);
                continue;
            }

            // Completely inside the open cutaway box R -> discard entire block.
            if (bb.Min.x >= minX - PlaneEps && bb.Max.x <= maxX + PlaneEps &&
                bb.Min.y >= minY - PlaneEps && bb.Max.y <= maxY + PlaneEps &&
                bb.Min.z >= cutZ - PlaneEps)
            {
                continue;
            }

            // Partition block into the 5 disjoint kept cells around R:
            // Cell 0: z <= cutZ
            workA.Clear();
            ClipBlockTrianglesOnly(block.Triangles, oBack, nBack, workA, keepCoplanarNegative: false);
            for (int i = 0; i < workA.Count; i++)
                EmitShellTriangle(visibleShell, workA[i]);

            // Front remainder F: z >= cutZ
            workB.Clear();
            ClipBlockTrianglesOnly(block.Triangles, oBack, nFront, workB, keepCoplanarNegative: true);
            if (workB.Count > 0)
            {
                // Cell 1: F & (x <= minX)
                workC.Clear();
                ClipBlockTrianglesOnly(workB, oLeft, nLeft, workC, keepCoplanarNegative: false);
                for (int i = 0; i < workC.Count; i++)
                    EmitShellTriangle(visibleShell, workC[i]);

                // Cell 2: F & (x >= maxX)
                workC.Clear();
                ClipBlockTrianglesOnly(workB, oRight, nRight, workC, keepCoplanarNegative: false);
                for (int i = 0; i < workC.Count; i++)
                    EmitShellTriangle(visibleShell, workC[i]);

                // Mid-X remainder M: F & (minX <= x <= maxX)
                workC.Clear();
                ClipBlockTrianglesOnly(workB, oLeft, nLeftIn, workC, keepCoplanarNegative: true);
                workD.Clear();
                ClipBlockTrianglesOnly(workC, oRight, nRightIn, workD, keepCoplanarNegative: true);
                if (workD.Count > 0)
                {
                    // Cell 3: M & (y <= minY)
                    workE.Clear();
                    ClipBlockTrianglesOnly(workD, oBottom, nBottom, workE, keepCoplanarNegative: false);
                    for (int i = 0; i < workE.Count; i++)
                        EmitShellTriangle(visibleShell, workE[i]);

                    // Cell 4: M & (y >= maxY)
                    workE.Clear();
                    ClipBlockTrianglesOnly(workD, oTop, nTop, workE, keepCoplanarNegative: false);
                    for (int i = 0; i < workE.Count; i++)
                        EmitShellTriangle(visibleShell, workE[i]);
                }
            }

            // Generate exact capped cross-section walls on each of the 5 box faces that strictly cut this block.
            EmitBlockCutawayCapOnPlane(block, oBack, nBack, clipBack, cutCaps, cutSegments);
            EmitBlockCutawayCapOnPlane(block, oLeft, nLeft, clipSideX, cutCaps, cutSegments);
            EmitBlockCutawayCapOnPlane(block, oRight, nRight, clipSideX, cutCaps, cutSegments);
            EmitBlockCutawayCapOnPlane(block, oBottom, nBottom, clipSideY, cutCaps, cutSegments);
            EmitBlockCutawayCapOnPlane(block, oTop, nTop, clipSideY, cutCaps, cutSegments);
        }
    }

    private static void EmitEntireShell(SolidArchitectureShell shell, NextGenMeshBuffer dest)
    {
        for (int b = 0; b < shell.Blocks.Count; b++)
        {
            SolidArchitectureBlock block = shell.Blocks[b];
            for (int t = 0; t < block.Triangles.Count; t++)
                EmitShellTriangle(dest, block.Triangles[t]);
        }
    }

    private static void EmitBlockCutawayCapOnPlane(
        SolidArchitectureBlock block,
        Vector3d planeOrigin,
        Vector3d unitN,
        CapClipWindow clipWindow,
        NextGenMeshBuffer cutCaps,
        List<CutSegment2d> cutSegments)
    {
        if (ClassifyBoxAgainstPlane(block.Bounds, planeOrigin, unitN) != 0)
            return;

        bool hasPos = false;
        bool hasNeg = false;
        for (int t = 0; t < block.Triangles.Count; t++)
        {
            SolidTriangle tri = block.Triangles[t];
            double dA = (tri.A - planeOrigin).Dot(unitN);
            double dB = (tri.B - planeOrigin).Dot(unitN);
            double dC = (tri.C - planeOrigin).Dot(unitN);
            if (dA > PlaneEps || dB > PlaneEps || dC > PlaneEps) hasPos = true;
            if (dA < -PlaneEps || dB < -PlaneEps || dC < -PlaneEps) hasNeg = true;
            if (hasPos && hasNeg) break;
        }
        if (!hasPos || !hasNeg)
            return;

        Vector3d capNormal = -unitN;
        BuildCapBasis(capNormal, out Vector3d basisU, out Vector3d basisV);

        cutSegments.Clear();
        for (int t = 0; t < block.Triangles.Count; t++)
            CollectCutSegmentOnly(block.Triangles[t], planeOrigin, unitN, basisU, basisV, cutSegments);

        if (cutSegments.Count >= 3)
            EmitCapFromSegments(cutCaps, cutSegments, planeOrigin, capNormal, basisU, basisV, clipWindow);
    }

    private static void EmitShellTriangle(NextGenMeshBuffer buf, SolidTriangle tri)
    {
        float matNorm = Math.Clamp(tri.MaterialId / 3.0f, 0.0f, 1.0f);
        float ao = tri.MaterialId == SolidArchitectureShell.MaterialInteriorVaulted ? 0.80f : 1.0f;

        Vector4f cA = new(ao, (float)Math.Clamp(tri.NormalA.y * 0.5 + 0.5, 0.0, 1.0), matNorm, 1.0f);
        Vector4f cB = new(ao, (float)Math.Clamp(tri.NormalB.y * 0.5 + 0.5, 0.0, 1.0), matNorm, 1.0f);
        Vector4f cC = new(ao, (float)Math.Clamp(tri.NormalC.y * 0.5 + 0.5, 0.0, 1.0), matNorm, 1.0f);

        int ia = buf.AddVertex(tri.A, tri.NormalA, tri.UvA, cA);
        int ib = buf.AddVertex(tri.B, tri.NormalB, tri.UvB, cB);
        int ic = buf.AddVertex(tri.C, tri.NormalC, tri.UvC, cC);
        buf.AddTriangle(ia, ib, ic);
    }

    private static int ClassifyBoxAgainstPlane(AxisAlignedBox3d box, Vector3d origin, Vector3d unitN)
    {
        if (box.Max.x < box.Min.x)
            return -1;

        Vector3d pMin = new(
            unitN.x >= 0.0 ? box.Min.x : box.Max.x,
            unitN.y >= 0.0 ? box.Min.y : box.Max.y,
            unitN.z >= 0.0 ? box.Min.z : box.Max.z);
        Vector3d pMax = new(
            unitN.x >= 0.0 ? box.Max.x : box.Min.x,
            unitN.y >= 0.0 ? box.Max.y : box.Min.y,
            unitN.z >= 0.0 ? box.Max.z : box.Min.z);

        double dMin = (pMin - origin).Dot(unitN);
        double dMax = (pMax - origin).Dot(unitN);

        if (dMax < -PlaneEps) return -1;
        if (dMin > PlaneEps) return 1;
        return 0;
    }

    private static void BuildCapBasis(Vector3d capNormal, out Vector3d u, out Vector3d v)
    {
        if (Math.Abs(capNormal.y) < 0.9)
            u = Vector3d.AxisY.Cross(capNormal).Normalized;
        else
            u = capNormal.Cross(Vector3d.AxisZ).Normalized;

        v = capNormal.Cross(u).Normalized;
    }

    private static void ClipBlockTrianglesOnly(
        IReadOnlyList<SolidTriangle> input,
        Vector3d origin,
        Vector3d unitN,
        List<SolidTriangle> output,
        bool keepCoplanarNegative)
    {
        for (int i = 0; i < input.Count; i++)
        {
            SolidTriangle tri = input[i];
            double dA = (tri.A - origin).Dot(unitN);
            double dB = (tri.B - origin).Dot(unitN);
            double dC = (tri.C - origin).Dot(unitN);

            int sA = dA > PlaneEps ? 1 : (dA < -PlaneEps ? -1 : 0);
            int sB = dB > PlaneEps ? 1 : (dB < -PlaneEps ? -1 : 0);
            int sC = dC > PlaneEps ? 1 : (dC < -PlaneEps ? -1 : 0);

            if (sA == 0 && sB == 0 && sC == 0)
            {
                if (keepCoplanarNegative)
                {
                    Vector3d fn = (tri.B - tri.A).Cross(tri.C - tri.A);
                    if (fn.Dot(unitN) < 0.0)
                        output.Add(tri);
                }
                continue;
            }

            if (sA >= 0 && sB >= 0 && sC >= 0)
            {
                output.Add(tri);
                continue;
            }
            if (sA <= 0 && sB <= 0 && sC <= 0)
            {
                continue;
            }

            ClipStraddlingTriangle(tri, dA, dB, dC, sA, sB, sC, output, null, Vector3d.Zero, Vector3d.Zero, Vector3d.Zero);
        }
    }

    private static void ClipTriangleWithPlane(
        SolidTriangle tri,
        Vector3d origin,
        Vector3d unitN,
        Vector3d basisU,
        Vector3d basisV,
        List<SolidTriangle> outputTris,
        List<CutSegment2d> cutSegments)
    {
        double dA = (tri.A - origin).Dot(unitN);
        double dB = (tri.B - origin).Dot(unitN);
        double dC = (tri.C - origin).Dot(unitN);

        int sA = dA > PlaneEps ? 1 : (dA < -PlaneEps ? -1 : 0);
        int sB = dB > PlaneEps ? 1 : (dB < -PlaneEps ? -1 : 0);
        int sC = dC > PlaneEps ? 1 : (dC < -PlaneEps ? -1 : 0);

        if (sA == 0 && sB == 0 && sC == 0)
        {
            // Coplanar face inside a strictly straddling solid is replaced by the merged cut cap.
            return;
        }

        if (sA >= 0 && sB >= 0 && sC >= 0)
        {
            outputTris.Add(tri);
            int zeroCount = (sA == 0 ? 1 : 0) + (sB == 0 ? 1 : 0) + (sC == 0 ? 1 : 0);
            if (zeroCount == 2)
            {
                if (sA == 0 && sB == 0)
                    AddCutSegment(cutSegments, tri.B, tri.A, origin, basisU, basisV);
                else if (sB == 0 && sC == 0)
                    AddCutSegment(cutSegments, tri.C, tri.B, origin, basisU, basisV);
                else
                    AddCutSegment(cutSegments, tri.A, tri.C, origin, basisU, basisV);
            }
            return;
        }

        if (sA <= 0 && sB <= 0 && sC <= 0)
            return;

        ClipStraddlingTriangle(tri, dA, dB, dC, sA, sB, sC, outputTris, cutSegments, origin, basisU, basisV);
    }

    private static void CollectCutSegmentOnly(
        SolidTriangle tri,
        Vector3d origin,
        Vector3d unitN,
        Vector3d basisU,
        Vector3d basisV,
        List<CutSegment2d> cutSegments)
    {
        double dA = (tri.A - origin).Dot(unitN);
        double dB = (tri.B - origin).Dot(unitN);
        double dC = (tri.C - origin).Dot(unitN);

        int sA = dA > PlaneEps ? 1 : (dA < -PlaneEps ? -1 : 0);
        int sB = dB > PlaneEps ? 1 : (dB < -PlaneEps ? -1 : 0);
        int sC = dC > PlaneEps ? 1 : (dC < -PlaneEps ? -1 : 0);

        if (sA == 0 && sB == 0 && sC == 0)
            return;

        if (sA >= 0 && sB >= 0 && sC >= 0)
        {
            int zeroCount = (sA == 0 ? 1 : 0) + (sB == 0 ? 1 : 0) + (sC == 0 ? 1 : 0);
            if (zeroCount == 2)
            {
                if (sA == 0 && sB == 0)
                    AddCutSegment(cutSegments, tri.B, tri.A, origin, basisU, basisV);
                else if (sB == 0 && sC == 0)
                    AddCutSegment(cutSegments, tri.C, tri.B, origin, basisU, basisV);
                else
                    AddCutSegment(cutSegments, tri.A, tri.C, origin, basisU, basisV);
            }
            return;
        }

        if (sA <= 0 && sB <= 0 && sC <= 0)
            return;

        ClipStraddlingTriangle(tri, dA, dB, dC, sA, sB, sC, null, cutSegments, origin, basisU, basisV);
    }

    private static void ClipStraddlingTriangle(
        SolidTriangle tri,
        double dA,
        double dB,
        double dC,
        int sA,
        int sB,
        int sC,
        List<SolidTriangle>? outputTris,
        List<CutSegment2d>? cutSegments,
        Vector3d origin,
        Vector3d basisU,
        Vector3d basisV)
    {
        // Rotate triangle so we handle only canonical sign patterns without duplication.
        ClipVertex v0 = new(tri.A, tri.NormalA, tri.UvA, dA, sA);
        ClipVertex v1 = new(tri.B, tri.NormalB, tri.UvB, dB, sB);
        ClipVertex v2 = new(tri.C, tri.NormalC, tri.UvC, dC, sC);

        int posCount = (sA > 0 ? 1 : 0) + (sB > 0 ? 1 : 0) + (sC > 0 ? 1 : 0);
        int negCount = (sA < 0 ? 1 : 0) + (sB < 0 ? 1 : 0) + (sC < 0 ? 1 : 0);

        if (posCount == 1 && negCount == 1)
        {
            // Exactly one vertex on plane (rotate it to v0).
            if (v1.Sign == 0) RotateLeft(ref v0, ref v1, ref v2);
            else if (v2.Sign == 0) RotateRight(ref v0, ref v1, ref v2);

            ClipVertex mid = Interpolate(v1, v2);
            if (v1.Sign > 0)
            {
                // Kept triangle: (v0, v1, mid); kept plane edge: mid -> v0; cap edge: v0 -> mid.
                if (outputTris != null) AddClippedTri(outputTris, v0, v1, mid, tri.MaterialId, tri.SolidId);
                if (cutSegments != null) AddCutSegment(cutSegments, v0.Pos, mid.Pos, origin, basisU, basisV);
            }
            else
            {
                // Kept triangle: (v0, mid, v2); kept plane edge: v0 -> mid; cap edge: mid -> v0.
                if (outputTris != null) AddClippedTri(outputTris, v0, mid, v2, tri.MaterialId, tri.SolidId);
                if (cutSegments != null) AddCutSegment(cutSegments, mid.Pos, v0.Pos, origin, basisU, basisV);
            }
            return;
        }

        if (posCount == 1 && negCount == 2)
        {
            // Rotate the single kept vertex to v0.
            if (v1.Sign > 0) RotateLeft(ref v0, ref v1, ref v2);
            else if (v2.Sign > 0) RotateRight(ref v0, ref v1, ref v2);

            ClipVertex p01 = Interpolate(v0, v1);
            ClipVertex p20 = Interpolate(v2, v0);
            if (outputTris != null) AddClippedTri(outputTris, v0, p01, p20, tri.MaterialId, tri.SolidId);
            if (cutSegments != null) AddCutSegment(cutSegments, p20.Pos, p01.Pos, origin, basisU, basisV);
            return;
        }

        if (posCount == 2 && negCount == 1)
        {
            // Rotate the single discarded vertex to v2.
            if (v0.Sign < 0) RotateLeft(ref v0, ref v1, ref v2);
            else if (v1.Sign < 0) RotateRight(ref v0, ref v1, ref v2);

            ClipVertex p12 = Interpolate(v1, v2);
            ClipVertex p20 = Interpolate(v2, v0);
            if (outputTris != null)
            {
                AddClippedTri(outputTris, v0, v1, p12, tri.MaterialId, tri.SolidId);
                AddClippedTri(outputTris, v0, p12, p20, tri.MaterialId, tri.SolidId);
            }
            if (cutSegments != null) AddCutSegment(cutSegments, p20.Pos, p12.Pos, origin, basisU, basisV);
        }
    }

    private static void RotateLeft(ref ClipVertex v0, ref ClipVertex v1, ref ClipVertex v2)
    {
        ClipVertex tmp = v0;
        v0 = v1;
        v1 = v2;
        v2 = tmp;
    }

    private static void RotateRight(ref ClipVertex v0, ref ClipVertex v1, ref ClipVertex v2)
    {
        ClipVertex tmp = v2;
        v2 = v1;
        v1 = v0;
        v0 = tmp;
    }

    private static ClipVertex Interpolate(ClipVertex a, ClipVertex b)
    {
        double denom = a.Dist - b.Dist;
        double t = Math.Abs(denom) > 1e-18 ? Math.Clamp(a.Dist / denom, 0.0, 1.0) : 0.5;
        Vector3d pos = a.Pos + (b.Pos - a.Pos) * t;
        Vector3d n = a.Normal + (b.Normal - a.Normal) * t;
        n = SolidArchitectureShell.SafeNormalize(n, a.Normal);
        Vector2d uv = a.Uv + (b.Uv - a.Uv) * t;
        return new ClipVertex(pos, n, uv, 0.0, 0);
    }

    private static void AddClippedTri(
        List<SolidTriangle> output,
        ClipVertex a,
        ClipVertex b,
        ClipVertex c,
        int materialId,
        int solidId)
    {
        Vector3d faceN = (b.Pos - a.Pos).Cross(c.Pos - a.Pos);
        if (0.5 * faceN.Length <= AreaEps)
            return;

        Vector3d fallback = faceN.Normalized;
        output.Add(new SolidTriangle(
            a.Pos, b.Pos, c.Pos,
            SolidArchitectureShell.SafeNormalize(a.Normal, fallback),
            SolidArchitectureShell.SafeNormalize(b.Normal, fallback),
            SolidArchitectureShell.SafeNormalize(c.Normal, fallback),
            a.Uv, b.Uv, c.Uv,
            materialId, solidId));
    }

    private static void AddCutSegment(
        List<CutSegment2d> segments,
        Vector3d a3,
        Vector3d b3,
        Vector3d origin,
        Vector3d basisU,
        Vector3d basisV)
    {
        Vector3d da = a3 - origin;
        Vector3d db = b3 - origin;
        Vector2d a2 = new(da.Dot(basisU), da.Dot(basisV));
        Vector2d b2 = new(db.Dot(basisU), db.Dot(basisV));
        if ((b2 - a2).LengthSquared > 1e-12)
            segments.Add(new CutSegment2d(a2, b2));
    }

    private static void EmitCapFromSegments(
        NextGenMeshBuffer cutCaps,
        List<CutSegment2d> rawSegments,
        Vector3d planeOrigin,
        Vector3d capNormal,
        Vector3d basisU,
        Vector3d basisV,
        CapClipWindow? clipWindow)
    {
        List<List<Vector2d>> loops = ChainSegmentsIntoLoops(rawSegments);
        if (loops.Count == 0)
            return;

        // Classify outer (CCW, area > 0) and hole (CW, area < 0) loops deterministically.
        var outers = new List<LoopEntry>();
        var holes = new List<LoopEntry>();
        for (int i = 0; i < loops.Count; i++)
        {
            List<Vector2d> simplified = SimplifyCollinearLoop(loops[i]);
            if (simplified.Count < 3)
                continue;

            double area = SignedArea2D(simplified);
            if (Math.Abs(area) <= 1e-8)
                continue;

            if (area > 0.0)
                outers.Add(new LoopEntry(simplified, area));
            else
                holes.Add(new LoopEntry(simplified, area));
        }

        if (outers.Count == 0)
            return;

        // Attach each hole to the smallest-area outer loop that strictly contains it.
        var outerHoles = new List<List<Vector2d>>[outers.Count];
        for (int i = 0; i < outers.Count; i++)
            outerHoles[i] = new List<List<Vector2d>>();

        for (int h = 0; h < holes.Count; h++)
        {
            Vector2d probe = holes[h].Points[0];
            int bestOuter = -1;
            double bestArea = double.MaxValue;
            for (int o = 0; o < outers.Count; o++)
            {
                if (outers[o].AbsArea > Math.Abs(holes[h].Area) && outers[o].AbsArea < bestArea)
                {
                    if (PointInPolygon2D(probe, outers[o].Points))
                    {
                        bestArea = outers[o].AbsArea;
                        bestOuter = o;
                    }
                }
            }

            if (bestOuter >= 0)
                outerHoles[bestOuter].Add(holes[h].Points);
        }

        // Pre-collect active boundary segments for bevel distance darkening on this solid's cap.
        var boundaryLoops = new List<List<Vector2d>>(outers.Count + holes.Count);
        for (int i = 0; i < outers.Count; i++) boundaryLoops.Add(outers[i].Points);
        for (int i = 0; i < holes.Count; i++) boundaryLoops.Add(holes[i].Points);

        var triPolyBuffer = new List<Vector3d>(16);
        var clippedPolyBuffer = new List<Vector3d>(16);

        for (int o = 0; o < outers.Count; o++)
        {
            List<Vector2d> merged = MergeHolesIntoOuter(outers[o].Points, outerHoles[o]);
            List<(Vector2d A, Vector2d B, Vector2d C)> tris2d = EarClipPolygon2D(merged);

            for (int t = 0; t < tris2d.Count; t++)
            {
                Vector3d pA = planeOrigin + basisU * tris2d[t].A.x + basisV * tris2d[t].A.y;
                Vector3d pB = planeOrigin + basisU * tris2d[t].B.x + basisV * tris2d[t].B.y;
                Vector3d pC = planeOrigin + basisU * tris2d[t].C.x + basisV * tris2d[t].C.y;

                if (clipWindow == null)
                {
                    EmitSubdividedCapTriangle(cutCaps, pA, pB, pC, planeOrigin, capNormal, basisU, basisV, boundaryLoops, null);
                }
                else
                {
                    triPolyBuffer.Clear();
                    triPolyBuffer.Add(pA);
                    triPolyBuffer.Add(pB);
                    triPolyBuffer.Add(pC);
                    clipWindow.ClipPolygon3D(triPolyBuffer, clippedPolyBuffer);
                    for (int k = 1; k + 1 < clippedPolyBuffer.Count; k++)
                    {
                        EmitSubdividedCapTriangle(
                            cutCaps,
                            clippedPolyBuffer[0],
                            clippedPolyBuffer[k],
                            clippedPolyBuffer[k + 1],
                            planeOrigin,
                            capNormal,
                            basisU,
                            basisV,
                            boundaryLoops,
                            clipWindow);
                    }
                }
            }
        }
    }

    private static void EmitSubdividedCapTriangle(
        NextGenMeshBuffer cutCaps,
        Vector3d a,
        Vector3d b,
        Vector3d c,
        Vector3d planeOrigin,
        Vector3d capNormal,
        Vector3d basisU,
        Vector3d basisV,
        List<List<Vector2d>> boundaryLoops,
        CapClipWindow? clipWindow)
    {
        double area = 0.5 * (b - a).Cross(c - a).Length;
        if (area <= AreaEps)
            return;

        // One conformal 6-triangle barycentric fan places interior sample vertices along the centerline
        // of every cut wall/rib so COLOR.r shows crisp edge-to-core masonry bevel darkening.
        Vector3d g = (a + b + c) / 3.0;
        Vector3d mAB = 0.5 * (a + b);
        Vector3d mBC = 0.5 * (b + c);
        Vector3d mCA = 0.5 * (c + a);

        double dA = DistanceToCapBoundary(a, planeOrigin, basisU, basisV, boundaryLoops, clipWindow);
        double dB = DistanceToCapBoundary(b, planeOrigin, basisU, basisV, boundaryLoops, clipWindow);
        double dC = DistanceToCapBoundary(c, planeOrigin, basisU, basisV, boundaryLoops, clipWindow);
        double dG = DistanceToCapBoundary(g, planeOrigin, basisU, basisV, boundaryLoops, clipWindow);
        double dMAB = DistanceToCapBoundary(mAB, planeOrigin, basisU, basisV, boundaryLoops, clipWindow);
        double dMBC = DistanceToCapBoundary(mBC, planeOrigin, basisU, basisV, boundaryLoops, clipWindow);
        double dMCA = DistanceToCapBoundary(mCA, planeOrigin, basisU, basisV, boundaryLoops, clipWindow);

        double maxInteriorDist = Math.Max(dG, Math.Max(dMAB, Math.Max(dMBC, dMCA)));
        if (maxInteriorDist <= 0.03)
        {
            int ia = AddCapVertex(cutCaps, a, planeOrigin, capNormal, basisU, basisV, dA);
            int ib = AddCapVertex(cutCaps, b, planeOrigin, capNormal, basisU, basisV, dB);
            int ic = AddCapVertex(cutCaps, c, planeOrigin, capNormal, basisU, basisV, dC);
            cutCaps.AddTriangle(ia, ib, ic);
            return;
        }

        int va = AddCapVertex(cutCaps, a, planeOrigin, capNormal, basisU, basisV, dA);
        int vb = AddCapVertex(cutCaps, b, planeOrigin, capNormal, basisU, basisV, dB);
        int vc = AddCapVertex(cutCaps, c, planeOrigin, capNormal, basisU, basisV, dC);
        int vg = AddCapVertex(cutCaps, g, planeOrigin, capNormal, basisU, basisV, dG);
        int vmAB = AddCapVertex(cutCaps, mAB, planeOrigin, capNormal, basisU, basisV, dMAB);
        int vmBC = AddCapVertex(cutCaps, mBC, planeOrigin, capNormal, basisU, basisV, dMBC);
        int vmCA = AddCapVertex(cutCaps, mCA, planeOrigin, capNormal, basisU, basisV, dMCA);

        cutCaps.AddTriangle(va, vmAB, vg);
        cutCaps.AddTriangle(vmAB, vb, vg);
        cutCaps.AddTriangle(vb, vmBC, vg);
        cutCaps.AddTriangle(vmBC, vc, vg);
        cutCaps.AddTriangle(vc, vmCA, vg);
        cutCaps.AddTriangle(vmCA, va, vg);
    }

    private static int AddCapVertex(
        NextGenMeshBuffer cutCaps,
        Vector3d pos,
        Vector3d planeOrigin,
        Vector3d capNormal,
        Vector3d basisU,
        Vector3d basisV,
        double distToEdge)
    {
        Vector3d rel = pos - planeOrigin;
        double u = rel.Dot(basisU);
        double v = rel.Dot(basisV);
        Vector2d uv = new(u * DefaultCutUvScale, v * DefaultCutUvScale);

        float t = (float)Math.Clamp(distToEdge / DefaultBevelDepth, 0.0, 1.0);
        float bevel = 1.0f - (1.0f - CutBevelMin) * (t * (2.0f - t));
        Vector4f color = new(bevel, 1.0f, 1.0f, 1.0f);
        return cutCaps.AddVertex(pos, capNormal, uv, color);
    }

    private static double DistanceToCapBoundary(
        Vector3d p3,
        Vector3d planeOrigin,
        Vector3d basisU,
        Vector3d basisV,
        List<List<Vector2d>> loops,
        CapClipWindow? clipWindow)
    {
        Vector3d rel = p3 - planeOrigin;
        Vector2d p2 = new(rel.Dot(basisU), rel.Dot(basisV));
        double minDistSq = double.MaxValue;

        for (int l = 0; l < loops.Count; l++)
        {
            List<Vector2d> loop = loops[l];
            for (int i = 0; i < loop.Count; i++)
            {
                Vector2d a = loop[i];
                Vector2d b = loop[(i + 1) % loop.Count];
                double dSq = PointToSegmentDistSq2D(p2, a, b);
                if (dSq < minDistSq)
                    minDistSq = dSq;
            }
        }

        double minDist = Math.Sqrt(minDistSq);
        if (clipWindow != null)
        {
            double wDist = clipWindow.DistanceToActiveBoundary(p3);
            if (wDist < minDist)
                minDist = wDist;
        }
        return minDist;
    }

    private static double PointToSegmentDistSq2D(Vector2d p, Vector2d a, Vector2d b)
    {
        Vector2d ab = b - a;
        double lenSq = ab.LengthSquared;
        if (lenSq <= 1e-18)
            return p.DistanceSquared(a);
        double t = Math.Clamp((p - a).Dot(ab) / lenSq, 0.0, 1.0);
        Vector2d proj = a + ab * t;
        return p.DistanceSquared(proj);
    }

    private static List<List<Vector2d>> ChainSegmentsIntoLoops(List<CutSegment2d> rawSegments)
    {
        var pool = new QuantizedVertexPool2d(MergeTol2D);
        var edgeCounts = new Dictionary<EdgeKey, int>();
        var edgeOrder = new List<EdgeKey>(rawSegments.Count);

        for (int i = 0; i < rawSegments.Count; i++)
        {
            int ia = pool.GetOrAdd(rawSegments[i].A);
            int ib = pool.GetOrAdd(rawSegments[i].B);
            if (ia == ib)
                continue;

            var opp = new EdgeKey(ib, ia);
            if (edgeCounts.TryGetValue(opp, out int oppCount) && oppCount > 0)
            {
                if (oppCount == 1) edgeCounts.Remove(opp);
                else edgeCounts[opp] = oppCount - 1;
                continue;
            }

            var key = new EdgeKey(ia, ib);
            if (edgeCounts.TryGetValue(key, out int count))
            {
                edgeCounts[key] = count + 1;
            }
            else
            {
                edgeCounts[key] = 1;
                edgeOrder.Add(key);
            }
        }

        var edges = new List<DirectedEdge>(edgeOrder.Count);
        var outgoing = new List<List<int>>(pool.Count);
        for (int i = 0; i < pool.Count; i++)
            outgoing.Add(new List<int>(2));

        for (int i = 0; i < edgeOrder.Count; i++)
        {
            EdgeKey key = edgeOrder[i];
            if (!edgeCounts.TryGetValue(key, out int count))
                continue;

            for (int k = 0; k < count; k++)
            {
                int eIdx = edges.Count;
                edges.Add(new DirectedEdge(key.A, key.B));
                outgoing[key.A].Add(eIdx);
            }
        }

        // Deterministic sort of outgoing lists by target vertex ID.
        for (int i = 0; i < outgoing.Count; i++)
        {
            if (outgoing[i].Count > 1)
                outgoing[i].Sort((a, b) => edges[a].To.CompareTo(edges[b].To));
        }

        var used = new bool[edges.Count];
        var loops = new List<List<Vector2d>>();

        for (int startEdge = 0; startEdge < edges.Count; startEdge++)
        {
            if (used[startEdge])
                continue;

            var loop = new List<Vector2d>();
            int currentEdge = startEdge;
            int startVertex = edges[startEdge].From;
            int safety = 0;

            while (safety++ <= edges.Count + 2)
            {
                used[currentEdge] = true;
                int u = edges[currentEdge].From;
                int v = edges[currentEdge].To;
                loop.Add(pool.Points[u]);

                if (v == startVertex)
                    break;

                List<int> outs = outgoing[v];
                int nextEdge = -1;
                if (outs.Count == 1)
                {
                    if (!used[outs[0]])
                        nextEdge = outs[0];
                }
                else if (outs.Count > 1)
                {
                    // At pinch vertices, pick the sharpest left turn to keep outer/hole loops untangled.
                    Vector2d inDir = (pool.Points[u] - pool.Points[v]).Normalized;
                    double bestAngle = double.MaxValue;
                    for (int k = 0; k < outs.Count; k++)
                    {
                        int cand = outs[k];
                        if (used[cand])
                            continue;
                        Vector2d outDir = (pool.Points[edges[cand].To] - pool.Points[v]).Normalized;
                        double angle = Math.Atan2(inDir.Cross(outDir), inDir.Dot(outDir));
                        if (angle <= 0.0)
                            angle += 2.0 * Math.PI;
                        if (angle < bestAngle)
                        {
                            bestAngle = angle;
                            nextEdge = cand;
                        }
                    }
                }

                if (nextEdge < 0)
                    break;
                currentEdge = nextEdge;
            }

            if (loop.Count >= 3 && edges[currentEdge].To == startVertex)
                loops.Add(loop);
        }

        return loops;
    }

    private static List<Vector2d> SimplifyCollinearLoop(List<Vector2d> raw)
    {
        if (raw.Count <= 3)
            return raw;

        var curr = new List<Vector2d>(raw);
        bool changed = true;
        while (changed && curr.Count > 3)
        {
            changed = false;
            var next = new List<Vector2d>(curr.Count);
            int n = curr.Count;
            for (int i = 0; i < n; i++)
            {
                Vector2d prev = curr[(i + n - 1) % n];
                Vector2d p = curr[i];
                Vector2d nxt = curr[(i + 1) % n];
                Vector2d d1 = p - prev;
                Vector2d d2 = nxt - p;
                double l1 = d1.Length;
                double l2 = d2.Length;
                if (l1 <= 1e-8 || l2 <= 1e-8)
                {
                    changed = true;
                    continue;
                }
                double cross = Math.Abs(d1.Cross(d2));
                if (cross <= 1e-8 * l1 * l2 && d1.Dot(d2) > 0.0)
                {
                    changed = true;
                    continue;
                }
                next.Add(p);
            }
            curr = next;
        }
        return curr;
    }

    private static List<Vector2d> MergeHolesIntoOuter(List<Vector2d> outerLoop, List<List<Vector2d>> holes)
    {
        var outer = new List<Vector2d>(outerLoop);
        if (holes.Count == 0)
            return outer;

        // Sort holes by descending maximum X (tie-break by smallest Y at max X) per Eberly's algorithm.
        var holeInfos = new List<(List<Vector2d> Hole, int MaxIdx, Vector2d MaxPt)>(holes.Count);
        for (int i = 0; i < holes.Count; i++)
        {
            List<Vector2d> h = holes[i];
            int mIdx = 0;
            Vector2d mPt = h[0];
            for (int k = 1; k < h.Count; k++)
            {
                if (h[k].x > mPt.x + 1e-12 || (Math.Abs(h[k].x - mPt.x) <= 1e-12 && h[k].y < mPt.y))
                {
                    mPt = h[k];
                    mIdx = k;
                }
            }
            holeInfos.Add((h, mIdx, mPt));
        }
        holeInfos.Sort((a, b) =>
        {
            int cmp = b.MaxPt.x.CompareTo(a.MaxPt.x);
            return cmp != 0 ? cmp : a.MaxPt.y.CompareTo(b.MaxPt.y);
        });

        for (int hi = 0; hi < holeInfos.Count; hi++)
        {
            List<Vector2d> hole = holeInfos[hi].Hole;
            int mIdx = holeInfos[hi].MaxIdx;
            Vector2d mPt = holeInfos[hi].MaxPt;

            int bridgeIdx = FindVisibleOuterVertex(outer, mPt);
            if (bridgeIdx < 0)
                continue;

            var merged = new List<Vector2d>(outer.Count + hole.Count + 2);
            for (int i = 0; i <= bridgeIdx; i++)
                merged.Add(outer[i]);
            for (int i = 0; i <= hole.Count; i++)
                merged.Add(hole[(mIdx + i) % hole.Count]);
            for (int i = bridgeIdx; i < outer.Count; i++)
                merged.Add(outer[i]);
            outer = merged;
        }

        return outer;
    }

    private static int FindVisibleOuterVertex(List<Vector2d> outer, Vector2d mPt)
    {
        int n = outer.Count;
        double bestHitX = double.MaxValue;
        int hitEdgeStart = -1;
        bool hitIsVertex = false;
        int hitVertexIdx = -1;

        for (int i = 0; i < n; i++)
        {
            Vector2d a = outer[i];
            Vector2d b = outer[(i + 1) % n];

            // For a ray +X entering outer solid from a hole, target edge runs upward (a.y < b.y).
            if (b.y <= a.y + 1e-12)
                continue;
            if (mPt.y < a.y - 1e-12 || mPt.y > b.y + 1e-12)
                continue;

            double t = Math.Clamp((mPt.y - a.y) / (b.y - a.y), 0.0, 1.0);
            double xHit = a.x + t * (b.x - a.x);
            if (xHit < mPt.x - 1e-10)
                continue;

            if (xHit < bestHitX - 1e-10)
            {
                bestHitX = xHit;
                hitEdgeStart = i;
                if (Math.Abs(mPt.y - a.y) <= 1e-10)
                {
                    hitIsVertex = true;
                    hitVertexIdx = i;
                }
                else if (Math.Abs(mPt.y - b.y) <= 1e-10)
                {
                    hitIsVertex = true;
                    hitVertexIdx = (i + 1) % n;
                }
                else
                {
                    hitIsVertex = false;
                }
            }
        }

        if (hitEdgeStart < 0)
        {
            // Fallback: pick nearest vertex to the right (or globally nearest).
            int fallback = 0;
            double bestDist = double.MaxValue;
            for (int i = 0; i < n; i++)
            {
                double d = outer[i].DistanceSquared(mPt);
                if (d < bestDist) { bestDist = d; fallback = i; }
            }
            return fallback;
        }

        if (hitIsVertex)
            return hitVertexIdx;

        int iA = hitEdgeStart;
        int iB = (hitEdgeStart + 1) % n;
        int pIdx = outer[iA].x >= outer[iB].x ? iA : iB;
        Vector2d pPt = outer[pIdx];
        Vector2d iPt = new(bestHitX, mPt.y);

        // Check for any reflex vertex inside triangle (mPt, iPt, pPt) that blocks visibility.
        double bestTan = double.MaxValue;
        double bestDistSq = double.MaxValue;
        int blockerIdx = pIdx;

        for (int i = 0; i < n; i++)
        {
            if (i == pIdx)
                continue;

            Vector2d prev = outer[(i + n - 1) % n];
            Vector2d r = outer[i];
            Vector2d next = outer[(i + 1) % n];

            // Skip vertices coinciding with M or P.
            if (r.DistanceSquared(mPt) <= 1e-14 || r.DistanceSquared(pPt) <= 1e-14)
                continue;
            // Reflex check on CCW polygon.
            if ((r - prev).Cross(next - r) > 1e-12)
                continue;

            if (!PointInTriangleInclusive2D(r, mPt, iPt, pPt))
                continue;

            double dx = Math.Max(r.x - mPt.x, 1e-15);
            double tanAngle = Math.Abs(r.y - mPt.y) / dx;
            double dSq = r.DistanceSquared(mPt);
            if (tanAngle < bestTan - 1e-12 || (Math.Abs(tanAngle - bestTan) <= 1e-12 && dSq < bestDistSq))
            {
                bestTan = tanAngle;
                bestDistSq = dSq;
                blockerIdx = i;
            }
        }

        return blockerIdx;
    }

    private static List<(Vector2d A, Vector2d B, Vector2d C)> EarClipPolygon2D(List<Vector2d> input)
    {
        var result = new List<(Vector2d, Vector2d, Vector2d)>(Math.Max(1, input.Count - 2));
        if (input.Count < 3)
            return result;

        var poly = new List<Vector2d>(input);
        if (SignedArea2D(poly) < 0.0)
            poly.Reverse();

        int guard = poly.Count * poly.Count + 16;
        while (poly.Count > 3 && guard-- > 0)
        {
            int n = poly.Count;
            int bestEar = -1;
            double bestScore = double.NegativeInfinity;

            for (int i = 0; i < n; i++)
            {
                int iPrev = (i + n - 1) % n;
                int iNext = (i + 1) % n;
                Vector2d a = poly[iPrev];
                Vector2d b = poly[i];
                Vector2d c = poly[iNext];

                double cross = (b - a).Cross(c - a);
                if (cross <= 1e-12)
                    continue;

                if (!IsValidEar(poly, iPrev, i, iNext, a, b, c))
                    continue;

                // Prefer well-shaped ears (area normalized by perimeter squared) deterministically.
                double p2 = a.DistanceSquared(b) + b.DistanceSquared(c) + c.DistanceSquared(a);
                double score = p2 > 1e-18 ? cross / p2 : 0.0;
                if (score > bestScore)
                {
                    bestScore = score;
                    bestEar = i;
                }
            }

            if (bestEar < 0)
            {
                // Fallback: remove any collinear/degenerate spike or relaxed-convex ear to guarantee termination.
                bool removed = false;
                for (int i = 0; i < n; i++)
                {
                    int iPrev = (i + n - 1) % n;
                    int iNext = (i + 1) % n;
                    Vector2d a = poly[iPrev];
                    Vector2d b = poly[i];
                    Vector2d c = poly[iNext];
                    double cross = (b - a).Cross(c - a);
                    if (Math.Abs(cross) <= 1e-11 || a.DistanceSquared(c) <= 1e-14)
                    {
                        poly.RemoveAt(i);
                        removed = true;
                        break;
                    }
                    if (cross > 0.0 && !ContainsStrictlyInteriorVertex(poly, iPrev, i, iNext, a, b, c))
                    {
                        result.Add((a, b, c));
                        poly.RemoveAt(i);
                        removed = true;
                        break;
                    }
                }
                if (!removed)
                    break;
                continue;
            }

            {
                int iPrev = (bestEar + n - 1) % n;
                int iNext = (bestEar + 1) % n;
                result.Add((poly[iPrev], poly[bestEar], poly[iNext]));
                poly.RemoveAt(bestEar);
            }
        }

        if (poly.Count == 3)
        {
            double cross = (poly[1] - poly[0]).Cross(poly[2] - poly[0]);
            if (cross > 1e-12)
                result.Add((poly[0], poly[1], poly[2]));
        }

        return result;
    }

    private static bool IsValidEar(
        List<Vector2d> poly,
        int iPrev,
        int iCurr,
        int iNext,
        Vector2d a,
        Vector2d b,
        Vector2d c)
    {
        int n = poly.Count;
        for (int k = 0; k < n; k++)
        {
            if (k == iPrev || k == iCurr || k == iNext)
                continue;

            Vector2d p = poly[k];
            if (p.DistanceSquared(a) <= 1e-14 ||
                p.DistanceSquared(b) <= 1e-14 ||
                p.DistanceSquared(c) <= 1e-14)
            {
                continue;
            }

            if (PointInTriangleInclusive2D(p, a, b, c))
                return false;
        }

        // Guard against diagonal a-c crossing an edge incident on a duplicate bridge vertex.
        for (int k = 0; k < n; k++)
        {
            int kNext = (k + 1) % n;
            if (k == iPrev || k == iCurr || k == iNext || kNext == iPrev || kNext == iCurr || kNext == iNext)
                continue;
            if (SegmentsProperlyIntersect2D(a, c, poly[k], poly[kNext]))
                return false;
        }

        return true;
    }

    private static bool ContainsStrictlyInteriorVertex(
        List<Vector2d> poly,
        int iPrev,
        int iCurr,
        int iNext,
        Vector2d a,
        Vector2d b,
        Vector2d c)
    {
        int n = poly.Count;
        for (int k = 0; k < n; k++)
        {
            if (k == iPrev || k == iCurr || k == iNext)
                continue;
            Vector2d p = poly[k];
            if (p.DistanceSquared(a) <= 1e-14 ||
                p.DistanceSquared(b) <= 1e-14 ||
                p.DistanceSquared(c) <= 1e-14)
            {
                continue;
            }
            double c1 = (b - a).Cross(p - a);
            double c2 = (c - b).Cross(p - b);
            double c3 = (a - c).Cross(p - c);
            if (c1 > 1e-11 && c2 > 1e-11 && c3 > 1e-11)
                return true;
        }
        return false;
    }

    private static bool PointInTriangleInclusive2D(Vector2d p, Vector2d a, Vector2d b, Vector2d c)
    {
        double areaSign = (b - a).Cross(c - a) >= 0.0 ? 1.0 : -1.0;
        double c1 = (b - a).Cross(p - a) * areaSign;
        double c2 = (c - b).Cross(p - b) * areaSign;
        double c3 = (a - c).Cross(p - c) * areaSign;
        return c1 >= -1e-10 && c2 >= -1e-10 && c3 >= -1e-10;
    }

    private static bool SegmentsProperlyIntersect2D(Vector2d a, Vector2d b, Vector2d c, Vector2d d)
    {
        double o1 = (b - a).Cross(c - a);
        double o2 = (b - a).Cross(d - a);
        double o3 = (d - c).Cross(a - c);
        double o4 = (d - c).Cross(b - c);
        return ((o1 > 1e-11 && o2 < -1e-11) || (o1 < -1e-11 && o2 > 1e-11)) &&
               ((o3 > 1e-11 && o4 < -1e-11) || (o3 < -1e-11 && o4 > 1e-11));
    }

    private static bool PointInPolygon2D(Vector2d pt, List<Vector2d> poly)
    {
        bool inside = false;
        int n = poly.Count;
        for (int i = 0, j = n - 1; i < n; j = i++)
        {
            Vector2d pi = poly[i];
            Vector2d pj = poly[j];
            if ((pi.y > pt.y) != (pj.y > pt.y))
            {
                double xInt = (pj.x - pi.x) * (pt.y - pi.y) / (pj.y - pi.y) + pi.x;
                if (pt.x < xInt)
                    inside = !inside;
            }
        }
        return inside;
    }

    private static double SignedArea2D(List<Vector2d> poly)
    {
        double sum = 0.0;
        int n = poly.Count;
        for (int i = 0; i < n; i++)
        {
            Vector2d a = poly[i];
            Vector2d b = poly[(i + 1) % n];
            sum += a.x * b.y - b.x * a.y;
        }
        return 0.5 * sum;
    }

    // --- Parametric Gothic Solid Builders ---

    private static void BuildPiercedLancetBackWall(
        SolidArchitectureShell shell,
        double x0,
        double x1,
        double innerX0,
        double innerX1,
        double floorY,
        double topWallY,
        double zBack,
        double innerZ0,
        double wallHeight,
        int matExt,
        int matInt)
    {
        int wallId = shell.BeginBlock("grand_hall_back_wall");
        double innerW = innerX1 - innerX0;
        double bayW = innerW / 3.0;
        double winW = Math.Min(2.4, bayW * 0.38);
        double winSillY = floorY + wallHeight * 0.22;
        double winSpringY = floorY + wallHeight * 0.62;
        double winApexY = floorY + wallHeight * 0.84;
        const int halfSegs = 6;
        const double uvScale = 0.25;

        // Guarantee pointed lancet proportions (arch height >= half width * 1.1) even for custom short wings.
        double hw = Math.Min(0.5 * winW, Math.Max(0.25, (winApexY - winSpringY) * 0.88));

        var bayX0 = new double[3];
        var bayX1 = new double[3];
        var archPts = new Vector2d[3][];

        for (int b = 0; b < 3; b++)
        {
            double cx = innerX0 + bayW * (b + 0.5);
            bayX0[b] = cx - hw;
            bayX1[b] = cx + hw;
            archPts[b] = BuildGothicLancetArch(cx, hw, winSpringY, winApexY, halfSegs);
        }

        // Helper emitters guaranteeing exact matching vertices with zero T-junctions on front (+Z), back (-Z), top, bottom, and reveals.
        void EmitPier(double px0, double px1)
        {
            EmitVerticalWallQuad(px0, px1, floorY, winSillY);
            EmitVerticalWallQuad(px0, px1, winSillY, winSpringY);
            EmitVerticalWallQuad(px0, px1, winSpringY, topWallY);

            // Top & bottom edge faces.
            shell.AddQuad(wallId,
                new Vector3d(px0, topWallY, innerZ0), new Vector3d(px1, topWallY, innerZ0),
                new Vector3d(px1, topWallY, zBack), new Vector3d(px0, topWallY, zBack), matExt, uvScale);
            shell.AddQuad(wallId,
                new Vector3d(px0, floorY, zBack), new Vector3d(px1, floorY, zBack),
                new Vector3d(px1, floorY, innerZ0), new Vector3d(px0, floorY, innerZ0), matExt, uvScale);
        }

        void EmitVerticalWallQuad(double px0, double px1, double py0, double py1)
        {
            // Interior face (+Z)
            shell.AddQuad(wallId,
                new Vector3d(px0, py0, innerZ0), new Vector3d(px1, py0, innerZ0),
                new Vector3d(px1, py1, innerZ0), new Vector3d(px0, py1, innerZ0), matInt, uvScale);
            // Exterior face (-Z)
            shell.AddQuad(wallId,
                new Vector3d(px1, py0, zBack), new Vector3d(px0, py0, zBack),
                new Vector3d(px0, py1, zBack), new Vector3d(px1, py1, zBack), matExt, uvScale);
        }

        // Four vertical solid piers flanking the 3 lancet window bays.
        EmitPier(x0, bayX0[0]);
        EmitPier(bayX1[0], bayX0[1]);
        EmitPier(bayX1[1], bayX0[2]);
        EmitPier(bayX1[2], x1);

        // Left & right end caps of the back wall matching the 3 pier height tiers.
        double[] yTiers = { floorY, winSillY, winSpringY, topWallY };
        for (int i = 0; i < 3; i++)
        {
            double y0 = yTiers[i];
            double y1 = yTiers[i + 1];
            shell.AddQuad(wallId,
                new Vector3d(x0, y0, zBack), new Vector3d(x0, y0, innerZ0),
                new Vector3d(x0, y1, innerZ0), new Vector3d(x0, y1, zBack), matExt, uvScale);
            shell.AddQuad(wallId,
                new Vector3d(x1, y0, innerZ0), new Vector3d(x1, y0, zBack),
                new Vector3d(x1, y1, zBack), new Vector3d(x1, y1, innerZ0), matExt, uvScale);
        }

        // Three pierced Gothic lancet window bays.
        for (int b = 0; b < 3; b++)
        {
            double wx0 = bayX0[b];
            double wx1 = bayX1[b];
            Vector2d[] arch = archPts[b];

            // Sill solid panel below window.
            EmitVerticalWallQuad(wx0, wx1, floorY, winSillY);
            shell.AddQuad(wallId,
                new Vector3d(wx0, floorY, zBack), new Vector3d(wx1, floorY, zBack),
                new Vector3d(wx1, floorY, innerZ0), new Vector3d(wx0, floorY, innerZ0), matExt, uvScale);

            // Window sill inner reveal (+Y normal pointing into opening).
            shell.AddQuad(wallId,
                new Vector3d(wx0, winSillY, innerZ0), new Vector3d(wx1, winSillY, innerZ0),
                new Vector3d(wx1, winSillY, zBack), new Vector3d(wx0, winSillY, zBack), matExt, uvScale);

            // Left jamb inner reveal (+X normal pointing into opening).
            shell.AddQuad(wallId,
                new Vector3d(wx0, winSillY, innerZ0), new Vector3d(wx0, winSillY, zBack),
                new Vector3d(wx0, winSpringY, zBack), new Vector3d(wx0, winSpringY, innerZ0), matExt, uvScale);

            // Right jamb inner reveal (-X normal pointing into opening).
            shell.AddQuad(wallId,
                new Vector3d(wx1, winSillY, zBack), new Vector3d(wx1, winSillY, innerZ0),
                new Vector3d(wx1, winSpringY, innerZ0), new Vector3d(wx1, winSpringY, zBack), matExt, uvScale);

            // Spandrel strips above the pointed lancet arch + arch soffit reveals + split wall top edge.
            for (int i = 0; i < arch.Length - 1; i++)
            {
                Vector2d p0 = arch[i];
                Vector2d p1 = arch[i + 1];

                // Interior spandrel (+Z)
                shell.AddQuad(wallId,
                    new Vector3d(p0.x, p0.y, innerZ0), new Vector3d(p1.x, p1.y, innerZ0),
                    new Vector3d(p1.x, topWallY, innerZ0), new Vector3d(p0.x, topWallY, innerZ0), matInt, uvScale);
                // Exterior spandrel (-Z)
                shell.AddQuad(wallId,
                    new Vector3d(p1.x, p1.y, zBack), new Vector3d(p0.x, p0.y, zBack),
                    new Vector3d(p0.x, topWallY, zBack), new Vector3d(p1.x, topWallY, zBack), matExt, uvScale);
                // Top wall edge (+Y) matching the spandrel strip vertices.
                shell.AddQuad(wallId,
                    new Vector3d(p0.x, topWallY, innerZ0), new Vector3d(p1.x, topWallY, innerZ0),
                    new Vector3d(p1.x, topWallY, zBack), new Vector3d(p0.x, topWallY, zBack), matExt, uvScale);
                // Lancet arch soffit reveal facing inward into the window opening.
                shell.AddQuad(wallId,
                    new Vector3d(p0.x, p0.y, innerZ0), new Vector3d(p0.x, p0.y, zBack),
                    new Vector3d(p1.x, p1.y, zBack), new Vector3d(p1.x, p1.y, innerZ0), matExt, uvScale);
            }
        }
    }

    private static Vector2d[] BuildGothicLancetArch(
        double centerX,
        double halfWidth,
        double springY,
        double apexY,
        int halfSegs)
    {
        double ah = apexY - springY;
        double radius = (halfWidth * halfWidth + ah * ah) / (2.0 * halfWidth);
        double leftCircleCx = centerX - halfWidth + radius;
        double thetaApex = Math.Atan2(ah, halfWidth - radius);

        var pts = new Vector2d[halfSegs * 2 + 1];
        for (int i = 0; i <= halfSegs; i++)
        {
            double t = (double)i / halfSegs;
            double theta = Math.PI + t * (thetaApex - Math.PI);
            double x = leftCircleCx + radius * Math.Cos(theta);
            double y = springY + radius * Math.Sin(theta);
            if (i == 0) { x = centerX - halfWidth; y = springY; }
            else if (i == halfSegs) { x = centerX; y = apexY; }
            pts[i] = new Vector2d(x, y);
        }

        for (int i = 1; i <= halfSegs; i++)
        {
            Vector2d mirror = pts[halfSegs - i];
            pts[halfSegs + i] = new Vector2d(2.0 * centerX - mirror.x, mirror.y);
        }

        return pts;
    }

    private static List<Vector2d> BuildPointedArchRibProfileZY(
        double z0,
        double z1,
        double springY,
        double crownBottomY,
        double topY,
        int halfSegs)
    {
        double zMid = 0.5 * (z0 + z1);
        double hw = 0.5 * (z1 - z0);
        double ah = Math.Max(0.25, crownBottomY - springY);

        var pts = new List<Vector2d>(halfSegs * 2 + 3);
        for (int i = 0; i <= halfSegs; i++)
        {
            double t = (double)i / halfSegs;
            // Pointed Gothic ogive curve smoothly blending vertical springing to crisp apex.
            double u = 1.0 - Math.Pow(1.0 - t, 1.35);
            double z = z0 + hw * u;
            double y = springY + ah * Math.Sqrt(Math.Max(0.0, 1.0 - (1.0 - t) * (1.0 - t)));
            if (i == 0) { z = z0; y = springY; }
            else if (i == halfSegs) { z = zMid; y = crownBottomY; }
            pts.Add(new Vector2d(z, y));
        }
        for (int i = 1; i <= halfSegs; i++)
        {
            Vector2d left = pts[halfSegs - i];
            pts.Add(new Vector2d(2.0 * zMid - left.x, left.y));
        }
        pts.Add(new Vector2d(z1, topY));
        pts.Add(new Vector2d(z0, topY));
        return pts;
    }

    /// <summary>
    /// Extrudes a closed 2D profile in <c>(z, y)</c> along <c>x in [xMin, xMax]</c> as a watertight solid block.
    /// Automatically ensures counter-clockwise winding in <c>(z, y)</c> so all normals point outward.
    /// </summary>
    private static void AddExtrudedPolygonX(
        SolidArchitectureShell shell,
        int solidId,
        double xMin,
        double xMax,
        List<Vector2d> profileZY,
        int matNegX,
        int matPosX,
        int matSideDefault,
        int matSideOverride = -1,
        int edgeIdxInner = -1,
        double uvScale = 0.25)
    {
        if (xMax <= xMin || profileZY.Count < 3)
            return;

        var poly = new List<Vector2d>(profileZY);
        if (SignedArea2D(poly) < 0.0)
            poly.Reverse();

        List<(Vector2d A, Vector2d B, Vector2d C)> capTris = EarClipPolygon2D(poly);
        for (int i = 0; i < capTris.Count; i++)
        {
            var t = capTris[i];
            // At x = xMin, CCW in (z, y) yields outward normal -X.
            Vector3d a0 = new(xMin, t.A.y, t.A.x);
            Vector3d b0 = new(xMin, t.B.y, t.B.x);
            Vector3d c0 = new(xMin, t.C.y, t.C.x);
            shell.AddTriangle(solidId, a0, b0, c0,
                new Vector2d(t.A.x * uvScale, t.A.y * uvScale),
                new Vector2d(t.B.x * uvScale, t.B.y * uvScale),
                new Vector2d(t.C.x * uvScale, t.C.y * uvScale),
                matNegX);

            // At x = xMax, reversed order yields outward normal +X.
            Vector3d a1 = new(xMax, t.A.y, t.A.x);
            Vector3d b1 = new(xMax, t.B.y, t.B.x);
            Vector3d c1 = new(xMax, t.C.y, t.C.x);
            shell.AddTriangle(solidId, a1, c1, b1,
                new Vector2d(t.A.x * uvScale, t.A.y * uvScale),
                new Vector2d(t.C.x * uvScale, t.C.y * uvScale),
                new Vector2d(t.B.x * uvScale, t.B.y * uvScale),
                matPosX);
        }

        int n = poly.Count;
        for (int i = 0; i < n; i++)
        {
            Vector2d p0 = poly[i];
            Vector2d p1 = poly[(i + 1) % n];
            int mat = (matSideOverride >= 0 && i == edgeIdxInner) ? matSideOverride : matSideDefault;
            shell.AddQuad(solidId,
                new Vector3d(xMin, p0.y, p0.x),
                new Vector3d(xMax, p0.y, p0.x),
                new Vector3d(xMax, p1.y, p1.x),
                new Vector3d(xMin, p1.y, p1.x),
                mat, uvScale);
        }
    }

    // --- Internal Structs & Spatial Quantization Pools ---

    private readonly struct ClipVertex
    {
        public readonly Vector3d Pos;
        public readonly Vector3d Normal;
        public readonly Vector2d Uv;
        public readonly double Dist;
        public readonly int Sign;

        public ClipVertex(Vector3d pos, Vector3d normal, Vector2d uv, double dist, int sign)
        {
            Pos = pos;
            Normal = normal;
            Uv = uv;
            Dist = dist;
            Sign = sign;
        }
    }

    private readonly struct CutSegment2d
    {
        public readonly Vector2d A;
        public readonly Vector2d B;

        public CutSegment2d(Vector2d a, Vector2d b)
        {
            A = a;
            B = b;
        }
    }

    private readonly struct DirectedEdge
    {
        public readonly int From;
        public readonly int To;

        public DirectedEdge(int from, int to)
        {
            From = from;
            To = to;
        }
    }

    internal readonly struct EdgeKey : IEquatable<EdgeKey>
    {
        public readonly int A;
        public readonly int B;

        public EdgeKey(int a, int b)
        {
            A = a;
            B = b;
        }

        public bool Equals(EdgeKey other) => A == other.A && B == other.B;
        public override bool Equals(object? obj) => obj is EdgeKey other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(A, B);
    }

    private readonly struct GridKey2i : IEquatable<GridKey2i>
    {
        public readonly long X;
        public readonly long Y;

        public GridKey2i(long x, long y) { X = x; Y = y; }
        public bool Equals(GridKey2i other) => X == other.X && Y == other.Y;
        public override bool Equals(object? obj) => obj is GridKey2i other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(X, Y);
    }

    private readonly struct GridKey3i : IEquatable<GridKey3i>
    {
        public readonly long X;
        public readonly long Y;
        public readonly long Z;

        public GridKey3i(long x, long y, long z) { X = x; Y = y; Z = z; }
        public bool Equals(GridKey3i other) => X == other.X && Y == other.Y && Z == other.Z;
        public override bool Equals(object? obj) => obj is GridKey3i other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(X, Y, Z);
    }

    private sealed class LoopEntry
    {
        public readonly List<Vector2d> Points;
        public readonly double Area;
        public readonly double AbsArea;

        public LoopEntry(List<Vector2d> points, double area)
        {
            Points = points;
            Area = area;
            AbsArea = Math.Abs(area);
        }
    }

    private sealed class QuantizedVertexPool2d
    {
        private readonly double _tol;
        private readonly double _tolSq;
        private readonly double _invCell;
        private readonly Dictionary<GridKey2i, List<int>> _cells = new();
        public List<Vector2d> Points { get; } = new();
        public int Count => Points.Count;

        public QuantizedVertexPool2d(double tolerance)
        {
            _tol = Math.Max(tolerance, 1e-9);
            _tolSq = _tol * _tol;
            _invCell = 1.0 / (_tol * 2.0);
        }

        public int GetOrAdd(Vector2d p)
        {
            long cx = (long)Math.Floor(p.x * _invCell);
            long cy = (long)Math.Floor(p.y * _invCell);

            int bestId = -1;
            double bestDistSq = _tolSq;
            for (long dy = -1; dy <= 1; dy++)
            {
                for (long dx = -1; dx <= 1; dx++)
                {
                    if (!_cells.TryGetValue(new GridKey2i(cx + dx, cy + dy), out List<int>? list))
                        continue;
                    for (int i = 0; i < list.Count; i++)
                    {
                        int id = list[i];
                        double dSq = Points[id].DistanceSquared(p);
                        if (dSq <= bestDistSq && (dSq < bestDistSq || bestId < 0 || id < bestId))
                        {
                            bestDistSq = dSq;
                            bestId = id;
                        }
                    }
                }
            }

            if (bestId >= 0)
                return bestId;

            int newId = Points.Count;
            Points.Add(p);
            var key = new GridKey2i(cx, cy);
            if (!_cells.TryGetValue(key, out List<int>? bucket))
            {
                bucket = new List<int>(2);
                _cells[key] = bucket;
            }
            bucket.Add(newId);
            return newId;
        }
    }

    internal sealed class QuantizedVertexPool3d
    {
        private readonly double _tol;
        private readonly double _tolSq;
        private readonly double _invCell;
        private readonly Dictionary<GridKey3i, List<int>> _cells = new();
        private readonly List<Vector3d> _points = new();

        public QuantizedVertexPool3d(double tolerance)
        {
            _tol = Math.Max(tolerance, 1e-9);
            _tolSq = _tol * _tol;
            _invCell = 1.0 / (_tol * 2.0);
        }

        public int GetOrAdd(Vector3d p)
        {
            long cx = (long)Math.Floor(p.x * _invCell);
            long cy = (long)Math.Floor(p.y * _invCell);
            long cz = (long)Math.Floor(p.z * _invCell);

            int bestId = -1;
            double bestDistSq = _tolSq;
            for (long dz = -1; dz <= 1; dz++)
            {
                for (long dy = -1; dy <= 1; dy++)
                {
                    for (long dx = -1; dx <= 1; dx++)
                    {
                        if (!_cells.TryGetValue(new GridKey3i(cx + dx, cy + dy, cz + dz), out List<int>? list))
                            continue;
                        for (int i = 0; i < list.Count; i++)
                        {
                            int id = list[i];
                            double dSq = _points[id].DistanceSquared(p);
                            if (dSq <= bestDistSq && (dSq < bestDistSq || bestId < 0 || id < bestId))
                            {
                                bestDistSq = dSq;
                                bestId = id;
                            }
                        }
                    }
                }
            }

            if (bestId >= 0)
                return bestId;

            int newId = _points.Count;
            _points.Add(p);
            var key = new GridKey3i(cx, cy, cz);
            if (!_cells.TryGetValue(key, out List<int>? bucket))
            {
                bucket = new List<int>(2);
                _cells[key] = bucket;
            }
            bucket.Add(newId);
            return newId;
        }
    }

    private sealed class CapClipWindow
    {
        private readonly double _minX, _maxX, _minY, _maxY, _minZ;
        private readonly bool _useMinX, _useMaxX, _useMinY, _useMaxY, _useMinZ;
        private readonly List<Vector3d> _scratch = new(16);

        public CapClipWindow(
            double minX, double maxX, double minY, double maxY, double minZ, double maxZ,
            bool useMinX, bool useMaxX, bool useMinY, bool useMaxY, bool useMinZ)
        {
            _ = maxZ;
            _minX = minX;
            _maxX = maxX;
            _minY = minY;
            _maxY = maxY;
            _minZ = minZ;
            _useMinX = useMinX;
            _useMaxX = useMaxX;
            _useMinY = useMinY;
            _useMaxY = useMaxY;
            _useMinZ = useMinZ;
        }

        public void ClipPolygon3D(List<Vector3d> input, List<Vector3d> output)
        {
            output.Clear();
            for (int i = 0; i < input.Count; i++)
                output.Add(input[i]);

            if (_useMinX && output.Count > 0) ClipAgainstAxis(output, _scratch, 0, _minX, keepGreater: true);
            if (_useMaxX && output.Count > 0) ClipAgainstAxis(output, _scratch, 0, _maxX, keepGreater: false);
            if (_useMinY && output.Count > 0) ClipAgainstAxis(output, _scratch, 1, _minY, keepGreater: true);
            if (_useMaxY && output.Count > 0) ClipAgainstAxis(output, _scratch, 1, _maxY, keepGreater: false);
            if (_useMinZ && output.Count > 0) ClipAgainstAxis(output, _scratch, 2, _minZ, keepGreater: true);
        }

        public double DistanceToActiveBoundary(Vector3d p)
        {
            double d = double.MaxValue;
            if (_useMinX) d = Math.Min(d, Math.Abs(p.x - _minX));
            if (_useMaxX) d = Math.Min(d, Math.Abs(_maxX - p.x));
            if (_useMinY) d = Math.Min(d, Math.Abs(p.y - _minY));
            if (_useMaxY) d = Math.Min(d, Math.Abs(_maxY - p.y));
            if (_useMinZ) d = Math.Min(d, Math.Abs(p.z - _minZ));
            return d;
        }

        private static void ClipAgainstAxis(List<Vector3d> poly, List<Vector3d> scratch, int axis, double bound, bool keepGreater)
        {
            scratch.Clear();
            int n = poly.Count;
            if (n == 0)
                return;

            double sign = keepGreater ? 1.0 : -1.0;
            Vector3d prev = poly[n - 1];
            double dPrev = (prev[axis] - bound) * sign;

            for (int i = 0; i < n; i++)
            {
                Vector3d curr = poly[i];
                double dCurr = (curr[axis] - bound) * sign;

                bool currIn = dCurr >= -1e-9;
                bool prevIn = dPrev >= -1e-9;

                if (currIn)
                {
                    if (!prevIn)
                    {
                        double t = Math.Clamp(dPrev / (dPrev - dCurr), 0.0, 1.0);
                        scratch.Add(prev + (curr - prev) * t);
                    }
                    scratch.Add(curr);
                }
                else if (prevIn)
                {
                    double t = Math.Clamp(dPrev / (dPrev - dCurr), 0.0, 1.0);
                    scratch.Add(prev + (curr - prev) * t);
                }

                prev = curr;
                dPrev = dCurr;
            }

            poly.Clear();
            for (int i = 0; i < scratch.Count; i++)
                poly.Add(scratch[i]);
        }
    }
}
