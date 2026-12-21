using System.Diagnostics;
using g3;

namespace LanternLane.Poly.Core;

public sealed record DeformSpikeReport(
    string Solver,
    int VertexCount,
    int TriangleCount,
    double SolveMs,
    double MaxZDrift,
    int FlippedTriangles,
    double TranslationCanaryErr,
    bool Passed);

/// <summary>
/// Tier A (analytic squash/stretch/shear with Jacobian flip guard),
/// Tier B (Verlet soft body with CDT edge springs and area-pressure conservation),
/// and Tier C (Spike S3 probe of geometry3Sharp LaplacianMeshDeformer &amp; ArapMeshDeformer on a flat z=0 DMesh3).
/// </summary>
public static class DeformEngine
{
    /// <summary>Tier A analytic transform. Rejects step if any triangle flips (signed area &lt;= 0).</summary>
    public static bool ApplyTierA(PolyMesh2d mesh, Vector2d center, double scaleX, double scaleY, double shearX, double wobbleAmp = 0.0, double wobblePhase = 0.0)
    {
        var next = new Vector2d[mesh.RestPositions.Length];
        for (int i = 0; i < next.Length; i++)
        {
            var r = mesh.RestPositions[i];
            double wob = wobbleAmp != 0.0 ? Math.Sin(wobblePhase + r.y * 2.5) * wobbleAmp : 0.0;
            double x = r.x * scaleX + r.y * shearX + wob;
            double y = r.y * scaleY;
            next[i] = new Vector2d(center.x + x, center.y + y);
        }
        // Flip oracle guard
        for (int i = 0; i < mesh.Triangles.Length; i++)
        {
            var t = mesh.Triangles[i];
            if (PolyMesh2d.TriSignedArea(next[t.a], next[t.b], next[t.c]) <= 0.0)
                return false;
        }
        Array.Copy(next, mesh.Positions, next.Length);
        return true;
    }

    /// <summary>Tier B Verlet soft body for ectoplasm blobs and Dustwick's wobbling lantern ring.</summary>
    public sealed class SoftBlobBody
    {
        public PolyMesh2d Mesh { get; }
        public Vector2d[] PrevPos { get; }
        public (int A, int B, double RestLen)[] Springs { get; }
        public double RestArea { get; }
        public double AreaDriftPct { get; private set; }
        public double WorldScale { get; }

        public SoftBlobBody(PolyMesh2d mesh, double worldScale = 1.0)
        {
            Mesh = mesh;
            WorldScale = worldScale;
            PrevPos = (Vector2d[])mesh.Positions.Clone();
            RestArea = Math.Abs(mesh.RestSignedArea());

            var edges = new HashSet<(int, int)>();
            var spr = new List<(int, int, double)>();
            foreach (var t in mesh.Triangles)
            {
                void Add(int a, int b)
                {
                    var key = a < b ? (a, b) : (b, a);
                    if (edges.Add(key)) spr.Add((key.Item1, key.Item2, (mesh.RestPositions[key.Item1] - mesh.RestPositions[key.Item2]).Length));
                }
                Add(t.a, t.b); Add(t.b, t.c); Add(t.c, t.a);
            }
            Springs = spr.ToArray();
        }

        public void Impulse(Vector2d vel)
        {
            for (int i = 0; i < Mesh.Positions.Length; i++)
                PrevPos[i] = Mesh.Positions[i] - vel;
        }

        public void Step(double dt, double floorY, double minX, double maxX, double gravity, int iterations = 6)
        {
            double s = WorldScale;
            var backupPos = (Vector2d[])Mesh.Positions.Clone();
            var backupPrev = (Vector2d[])PrevPos.Clone();
            double damp = 0.985;
            for (int i = 0; i < Mesh.Positions.Length; i++)
            {
                var p = Mesh.Positions[i];
                var v = (p - PrevPos[i]) * damp;
                PrevPos[i] = p;
                Mesh.Positions[i] = new Vector2d(p.x + v.x, p.y + v.y - gravity * s * dt * dt);
            }

            // Spring + pressure relaxation + floor/wall constraints
            for (int it = 0; it < iterations; it++)
            {
                for (int k = 0; k < Springs.Length; k++)
                {
                    var (a, b, restLen) = Springs[k];
                    var d = Mesh.Positions[b] - Mesh.Positions[a];
                    double len = d.Length;
                    if (len < 1e-9) continue;
                    var corr = d * ((len - restLen) / len * 0.45);
                    Mesh.Positions[a] += corr;
                    Mesh.Positions[b] -= corr;
                }

                // Gentle area-pressure restoration outward along boundary normals
                double curArea = Math.Abs(Mesh.SignedArea());
                if (RestArea > 1e-9 && curArea > 1e-9)
                {
                    double err = (RestArea - curArea) / RestArea;
                    double push = Math.Clamp(err * 0.25, -0.04, 0.04) * s;
                    for (int i = 0; i < Mesh.BoundaryEdges.Length; i++)
                    {
                        var be = Mesh.BoundaryEdges[i];
                        var e = Mesh.Positions[be.B] - Mesh.Positions[be.A];
                        var n = new Vector2d(e.y, -e.x);
                        double nl = n.Length;
                        if (nl > 1e-9) n /= nl;
                        Mesh.Positions[be.A] += n * push;
                        Mesh.Positions[be.B] += n * push;
                    }
                }

                for (int i = 0; i < Mesh.Positions.Length; i++)
                {
                    var p = Mesh.Positions[i];
                    if (p.y < floorY) p.y = floorY;
                    if (p.x < minX) p.x = minX;
                    if (p.x > maxX) p.x = maxX;
                    Mesh.Positions[i] = p;
                }
            }

            // Flip oracle rollback guard: keep mesh strictly non-inverted on big floor impacts!
            if (Mesh.CountFlippedTriangles() > 0)
            {
                Array.Copy(backupPos, Mesh.Positions, backupPos.Length);
                Array.Copy(backupPrev, PrevPos, backupPrev.Length);
            }

            double finalArea = Math.Abs(Mesh.SignedArea());
            AreaDriftPct = RestArea > 1e-12 ? Math.Abs(finalArea - RestArea) / RestArea * 100.0 : 0.0;
        }
    }

    /// <summary>
    /// Spike S3 probe: Runs LaplacianMeshDeformer &amp; ArapMeshDeformer on a ~300-vertex flat z=0 DMesh3.
    /// Reports solve ms, out-of-plane |z| drift, flipped triangles, and exact-translation canary error.
    /// </summary>
    public static (DeformSpikeReport Laplacian, DeformSpikeReport Arap) RunSpikeS3(int cols = 17, int rows = 16)
    {
        var grid = BuildFlatDMesh3(cols, rows, 3.0, 3.0, out List<int> leftIds, out List<int> rightIds);
        return (ProbeLaplacian(grid, leftIds, rightIds), ProbeArap(grid, leftIds, rightIds));
    }

    private static DMesh3 BuildFlatDMesh3(int cols, int rows, double w, double h, out List<int> leftIds, out List<int> rightIds)
    {
        var dm = new DMesh3();
        leftIds = new List<int>();
        rightIds = new List<int>();
        int vx = cols + 1, vy = rows + 1;
        var ids = new int[vx * vy];
        for (int j = 0; j < vy; j++)
        {
            double y = ((double)j / rows - 0.5) * h;
            for (int i = 0; i < vx; i++)
            {
                double x = ((double)i / cols - 0.5) * w;
                int id = dm.AppendVertex(new Vector3d(x, y, 0.0));
                ids[j * vx + i] = id;
                if (i == 0) leftIds.Add(id);
                if (i == cols) rightIds.Add(id);
            }
        }
        for (int j = 0; j < rows; j++)
        {
            for (int i = 0; i < cols; i++)
            {
                int a = ids[j * vx + i], b = ids[j * vx + i + 1], c = ids[(j + 1) * vx + i], d = ids[(j + 1) * vx + i + 1];
                dm.AppendTriangle(a, b, d);
                dm.AppendTriangle(a, d, c);
            }
        }
        return dm;
    }

    private static (double MaxZ, int Flipped) CheckFlatMesh(DMesh3 dm)
    {
        double maxZ = 0.0;
        foreach (int vid in dm.VertexIndices()) maxZ = Math.Max(maxZ, Math.Abs(dm.GetVertex(vid).z));
        int flipped = 0;
        foreach (int tid in dm.TriangleIndices())
        {
            var t = dm.GetTriangle(tid);
            var a = dm.GetVertex(t.a); var b = dm.GetVertex(t.b); var c = dm.GetVertex(t.c);
            double area = 0.5 * ((b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x));
            if (area <= 0.0) flipped++;
        }
        return (maxZ, flipped);
    }

    private static DeformSpikeReport ProbeLaplacian(DMesh3 source, List<int> leftIds, List<int> rightIds)
    {
        // 1. Translation canary (exact shift by +0.25, +0.10, 0)
        var cMesh = new DMesh3(source);
        var cDef = new LaplacianMeshDeformer(cMesh);
        var shift = new Vector3d(0.25, 0.10, 0.0);
        foreach (int id in leftIds) cDef.SetConstraint(id, cMesh.GetVertex(id) + shift, 100.0, true);
        foreach (int id in rightIds) cDef.SetConstraint(id, cMesh.GetVertex(id) + shift, 100.0, true);
        cDef.Initialize();
        cDef.SolveAndUpdateMesh();
        double canaryErr = 0.0;
        foreach (int vid in source.VertexIndices())
            canaryErr = Math.Max(canaryErr, (cMesh.GetVertex(vid) - (source.GetVertex(vid) + shift)).Length);

        // 2. Real handle bend (move right edge by +0.3 * size = 0.9m up)
        var dm = new DMesh3(source);
        var def = new LaplacianMeshDeformer(dm);
        foreach (int id in leftIds) def.SetConstraint(id, dm.GetVertex(id), 100.0, true);
        foreach (int id in rightIds) def.SetConstraint(id, dm.GetVertex(id) + new Vector3d(0.0, 0.9, 0.0), 100.0, true);
        def.Initialize();
        var sw = Stopwatch.StartNew();
        def.SolveAndUpdateMesh();
        sw.Stop();
        var (maxZ, flipped) = CheckFlatMesh(dm);
        bool pass = sw.Elapsed.TotalMilliseconds <= 3.0 && maxZ <= 1e-9 && flipped == 0 && canaryErr <= 1e-5;
        return new DeformSpikeReport("LaplacianMeshDeformer", dm.VertexCount, dm.TriangleCount,
            Math.Round(sw.Elapsed.TotalMilliseconds, 3), maxZ, flipped, canaryErr, pass);
    }

    private static DeformSpikeReport ProbeArap(DMesh3 source, List<int> leftIds, List<int> rightIds)
    {
        var handles = new Dictionary<int, Vector3d>();
        var shift = new Vector3d(0.25, 0.10, 0.0);
        foreach (int id in leftIds) handles[id] = source.GetVertex(id) + shift;
        foreach (int id in rightIds) handles[id] = source.GetVertex(id) + shift;
        var arap = new ArapMeshDeformer(source);
        var cRes = arap.Compute(handles);
        double canaryErr = 0.0;
        if (cRes.Mesh != null)
            foreach (int vid in source.VertexIndices())
                canaryErr = Math.Max(canaryErr, (cRes.Mesh.GetVertex(vid) - (source.GetVertex(vid) + shift)).Length);

        var bend = new Dictionary<int, Vector3d>();
        foreach (int id in leftIds) bend[id] = source.GetVertex(id);
        foreach (int id in rightIds) bend[id] = source.GetVertex(id) + new Vector3d(0.0, 0.9, 0.0);
        var sw = Stopwatch.StartNew();
        var bRes = arap.Compute(bend);
        sw.Stop();
        var (maxZ, flipped) = bRes.Mesh != null ? CheckFlatMesh(bRes.Mesh) : (double.NaN, -1);
        bool pass = bRes.Mesh != null && sw.Elapsed.TotalMilliseconds <= 3.0 && maxZ <= 1e-9 && flipped == 0 && canaryErr <= 1e-5;
        return new DeformSpikeReport("ArapMeshDeformer", source.VertexCount, source.TriangleCount,
            Math.Round(sw.Elapsed.TotalMilliseconds, 3), maxZ, flipped, canaryErr, pass);
    }
}
