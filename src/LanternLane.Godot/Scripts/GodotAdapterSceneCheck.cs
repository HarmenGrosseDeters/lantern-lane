using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using g3;
using Godot;
using gs;

namespace LanternLane.Godot;

/// <summary>
/// Real Godot 4.8 3D scene verification for geometry3Sharp.Godot (PR #4272 backed by PR #4264 DMesh3Buffers):
/// verifies winding, normals, UVs, colors, face groups as ArrayMesh surfaces, UTM origin offset,
/// ConcavePolygonShape3D / ConvexPolygonShape3D attachment, and 1,000 repeated updates of the same mesh
/// (measuring wall time per update, managed allocations, GC heap, Godot static memory, object/resource counts, and RSS).
/// </summary>
public partial class GodotAdapterSceneCheck : Node3D
{
    private MeshInstance3D meshHolder = null!;
    private CollisionShape3D concaveShapeNode = null!;
    private CollisionShape3D convexShapeNode = null!;
    private bool ranChecks;
    private bool renderSetupDone;
    private int renderFramesWaited;
    private string renderOutPath = "";
    private int checkExitCode;

    public override void _Ready()
    {
        meshHolder = GetNode<MeshInstance3D>("MeshHolder");
        concaveShapeNode = GetNode<CollisionShape3D>("CollisionBody/ConcaveShape");
        convexShapeNode = GetNode<CollisionShape3D>("CollisionBody/ConvexShape");
        renderOutPath = OS.GetEnvironment("GODOT_RENDER_OUT")?.Trim() ?? "";
    }

    public override void _Process(double delta)
    {
        if (!ranChecks)
        {
            ranChecks = true;
            try
            {
                RunAllChecks(skipBench: !string.IsNullOrEmpty(renderOutPath) && OS.GetEnvironment("GODOT_RENDER_ONLY") == "1");
                GD.Print("GODOT_ADAPTER_CHECK: ALL_PASSED");
                if (!string.IsNullOrEmpty(renderOutPath))
                {
                    SetupVisualRenderShowcase();
                    renderSetupDone = true;
                    return;
                }
            }
            catch (Exception ex)
            {
                GD.PrintErr($"GODOT_ADAPTER_CHECK: FAILED: {ex}");
                checkExitCode = 1;
            }

            GetTree().Quit(checkExitCode);
            return;
        }

        if (renderSetupDone)
        {
            renderFramesWaited++;
            if (renderFramesWaited < 5)
                return;

            try
            {
                CaptureAndVerifyRender(renderOutPath);
                GD.Print("GODOT_ADAPTER_RENDER: SAVED_OK");
            }
            catch (Exception ex)
            {
                GD.PrintErr($"GODOT_ADAPTER_RENDER: FAILED: {ex}");
                checkExitCode = 1;
            }
            finally
            {
                GetTree().Quit(checkExitCode);
            }
        }
    }

    private void RunAllChecks(bool skipBench)
    {
        GD.Print($"Godot version: {Engine.GetVersionInfo()["string"]}");
        GD.Print($"Runtime: {RuntimeInformation.FrameworkDescription}");
        GD.Print($"Renderer: {RenderingServer.GetVideoAdapterName()} ({RenderingServer.GetVideoAdapterVendor()})");

        VerifyWindingNormalsUvsColorsAndFaceGroups();
        VerifyMissingNormalsDoesNotMutateInput();
        VerifyUtmOriginOffsetAndCollisions();
        if (!skipBench)
            Benchmark1000MeshUpdates();
    }

    private void VerifyWindingNormalsUvsColorsAndFaceGroups()
    {
        DMesh3 src = MakeAttributedCube(Vector3d.Zero, 2.0, multiGroup: true);
        // Introduce sparse IDs and an unused dangling vertex.
        int dangling = src.AppendVertex(new Vector3d(999, 999, 999));
        DMesh3 temp = MakeAttributedCube(new Vector3d(20, 0, 0), 1.0, multiGroup: true);
        new MeshEditor(src).AppendMesh(temp);
        foreach (int tid in src.TriangleIndices().ToList())
        {
            Index3i t = src.GetTriangle(tid);
            if (src.GetVertex(t.a).x > 10.0)
                src.RemoveTriangle(tid, bRemoveIsolatedVertices: false);
        }
        Require(!src.IsCompact && src.IsVertex(dangling), "Source mesh should be fragmented with an unused vertex.");

        var exportOpts = new GodotMeshExportOptions
        {
            FlipWinding = true,
            FlipV = true,
            SplitByFaceGroups = true,
            IncludeNormals = true,
            IncludeUVs = true,
            IncludeColors = true
        };

        ArrayMesh arrayMesh = src.ToArrayMesh(exportOpts);
        meshHolder.Mesh = arrayMesh;

        // 1. Face groups as separate surfaces in ascending group ID order [7, 42, 100].
        int surfCount = arrayMesh.GetSurfaceCount();
        Require(surfCount == 3, $"Expected 3 surfaces for 3 face groups, got {surfCount}.");

        // Assign distinct StandardMaterial3D per surface and verify read-back.
        Color[] matColors = { new Color(0.9f, 0.2f, 0.2f), new Color(0.2f, 0.85f, 0.3f), new Color(0.2f, 0.45f, 0.95f) };
        for (int si = 0; si < surfCount; ++si)
        {
            var mat = new StandardMaterial3D
            {
                AlbedoColor = matColors[si],
                VertexColorUseAsAlbedo = true
            };
            arrayMesh.SurfaceSetMaterial(si, mat);
            Material readMat = arrayMesh.SurfaceGetMaterial(si);
            Require(readMat is StandardMaterial3D sm && sm.AlbedoColor == matColors[si], $"Surface {si} material mismatch.");
        }

        // 2. Inspect native Godot SurfaceGetArrays: winding (CW), normals, UVs (FlipV), colors.
        double cwSignedVolume = 0.0;
        int totalTris = 0;
        int[] surfaceTriCounts = new int[surfCount];
        int checkedWindingTris = 0;
        int checkedVertAttrs = 0;
        float maxPosErr = 0f, maxNormalErr = 0f, maxUvErr = 0f, maxColorErr = 0f;

        // Expected source vertex lookup by exact position.
        var srcByPos = new Dictionary<(float, float, float), int>();
        foreach (int vid in src.VertexIndices())
        {
            Vector3d p = src.GetVertex(vid);
            if (p.x < 5.0)
                srcByPos[((float)p.x, (float)p.y, (float)p.z)] = vid;
        }

        for (int si = 0; si < surfCount; ++si)
        {
            Require(arrayMesh.SurfaceGetPrimitiveType(si) == Mesh.PrimitiveType.Triangles, $"Surface {si} primitive type must be Triangles.");
            using global::Godot.Collections.Array arrays = arrayMesh.SurfaceGetArrays(si);

            Vector3[] verts = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            Vector3[] normals = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
            Vector2[] uvs = arrays[(int)Mesh.ArrayType.TexUV].AsVector2Array();
            Color[] colors = arrays[(int)Mesh.ArrayType.Color].AsColorArray();
            int[] indices = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();

            Require(verts.Length > 0 && normals.Length == verts.Length && uvs.Length == verts.Length && colors.Length == verts.Length,
                $"Surface {si} attribute lengths mismatch.");
            Require(indices.Length > 0 && indices.Length % 3 == 0, $"Surface {si} index count invalid.");

            surfaceTriCounts[si] = indices.Length / 3;
            totalTris += surfaceTriCounts[si];

            for (int vi = 0; vi < verts.Length; ++vi)
            {
                Vector3 v = verts[vi];
                Require(v.X < 5.0f, $"Unused/deleted vertex leaked into surface {si}: {v}");
                Require(srcByPos.TryGetValue((v.X, v.Y, v.Z), out int srcVid), $"Unknown vertex position {v}.");
                Vector3d sp = src.GetVertex(srcVid);
                maxPosErr = MathF.Max(maxPosErr, MathF.Max(MathF.Abs(v.X - (float)sp.x), MathF.Max(MathF.Abs(v.Y - (float)sp.y), MathF.Abs(v.Z - (float)sp.z))));

                // Normals: Godot 4 ArrayMesh packs normals with 32-bit octahedral compression (~1e-5 max component delta).
                Vector3f expN = src.GetVertexNormal(srcVid);
                float nErr = MathF.Max(MathF.Abs(normals[vi].X - expN.x), MathF.Max(MathF.Abs(normals[vi].Y - expN.y), MathF.Abs(normals[vi].Z - expN.z)));
                maxNormalErr = MathF.Max(maxNormalErr, nErr);
                Require(nErr < 2e-4f, $"Normal mismatch at surface {si} vert {vi}: expected {expN}, got {normals[vi]} (err={nErr}).");
                Vector3 outDir = v - new Vector3(1, 1, 1);
                Require(outDir.Dot(normals[vi]) > 0.0f, $"Normal does not point outward at {v}.");

                // UVs match with FlipV = true (v' = 1 - v).
                Vector2f expUv = src.GetVertexUV(srcVid);
                float expV = 1.0f - expUv.y;
                float uErr = MathF.Max(MathF.Abs(uvs[vi].X - expUv.x), MathF.Abs(uvs[vi].Y - expV));
                maxUvErr = MathF.Max(maxUvErr, uErr);
                Require(uErr < 1e-5f, $"UV FlipV mismatch at surface {si} vert {vi}: expected ({expUv.x}, {expV}), got {uvs[vi]} (err={uErr}).");

                // Colors: Godot 4 ArrayMesh packs vertex colors as RGBA8 (step 1/255 ~= 0.00392) by default.
                Vector3f expC = src.GetVertexColor(srcVid);
                float cErr = MathF.Max(
                    MathF.Max(MathF.Abs(colors[vi].R - expC.x), MathF.Abs(colors[vi].G - expC.y)),
                    MathF.Max(MathF.Abs(colors[vi].B - expC.z), MathF.Abs(colors[vi].A - 1.0f)));
                maxColorErr = MathF.Max(maxColorErr, cErr);
                Require(cErr < 0.005f, $"Color mismatch at surface {si} vert {vi}: expected ({expC.x},{expC.y},{expC.z},1), got {colors[vi]} (err={cErr}).");

                checkedVertAttrs++;
            }

            for (int ti = 0; ti < indices.Length; ti += 3)
            {
                Vector3 a = verts[indices[ti]];
                Vector3 b = verts[indices[ti + 1]];
                Vector3 c = verts[indices[ti + 2]];

                // Raw index cross product in CW Godot convention has negative signed volume.
                Vector3d ad = a.ToG3d(), bd = b.ToG3d(), cd = c.ToG3d();
                cwSignedVolume += ad.Dot(bd.Cross(cd)) / 6.0;

                // In Godot CW convention, outward face normal is -(b - a).Cross(c - a) == (c - a).Cross(b - a).
                Vector3 cwFaceNormal = (c - a).Cross(b - a).Normalized();
                Vector3 avgVertNormal = (normals[indices[ti]] + normals[indices[ti + 1]] + normals[indices[ti + 2]]).Normalized();
                Require(cwFaceNormal.Dot(avgVertNormal) > 0.5f,
                    $"CW face normal {cwFaceNormal} disagrees with outward vertex normal {avgVertNormal} on surface {si} tri {ti / 3}.");
                checkedWindingTris++;
            }
        }

        Require(totalTris == 12 && surfaceTriCounts[0] == 4 && surfaceTriCounts[1] == 4 && surfaceTriCounts[2] == 4,
            $"Unexpected surface triangle counts: [{string.Join(", ", surfaceTriCounts)}].");
        Require(Math.Abs(cwSignedVolume - (-8.0)) < 1e-5, $"Expected Godot CW signed volume -8.0, got {cwSignedVolume}.");

        // 3. Round-trip back from live Godot ArrayMesh -> DMesh3 with exact seam welding.
        DMesh3 back = arrayMesh.ToDMesh3(new GodotMeshImportOptions
        {
            FlipWinding = true,
            FlipV = true,
            WeldVertices = true,
            WeldTolerance = 0.0,
            PreserveFaceGroups = true
        });
        double backVol = MeshMeasurements.VolumeArea(back, back.TriangleIndices(), vid => back.GetVertex(vid)).x;
        string cleanReason = MeshRobustRepair.NotCleanReason(back, checkSelfIntersections: true);
        Require(cleanReason == "", $"Round-tripped DMesh3 not clean: {cleanReason}");
        Require(back.VertexCount == 8 && back.TriangleCount == 12 && Math.Abs(backVol - 8.0) < 1e-12,
            $"Round-trip mismatch: V={back.VertexCount}, T={back.TriangleCount}, vol={backVol}.");

        // Verify UV/color/normal round-trip back to DMesh3 within Godot's ArrayMesh storage quantization.
        foreach (int bid in back.VertexIndices())
        {
            Vector3d bp = back.GetVertex(bid);
            int srcVid = srcByPos[((float)bp.x, (float)bp.y, (float)bp.z)];
            Vector3f nDiff = back.GetVertexNormal(bid) - src.GetVertexNormal(srcVid);
            Require(MathF.Max(MathF.Abs(nDiff.x), MathF.Max(MathF.Abs(nDiff.y), MathF.Abs(nDiff.z))) < 2e-4f, "Round-trip normal mismatch.");
            Vector3f cDiff = back.GetVertexColor(bid) - src.GetVertexColor(srcVid);
            Require(MathF.Max(MathF.Abs(cDiff.x), MathF.Max(MathF.Abs(cDiff.y), MathF.Abs(cDiff.z))) < 0.005f, "Round-trip color mismatch.");
            Vector2f uvDiff = back.GetVertexUV(bid) - src.GetVertexUV(srcVid);
            Require(MathF.Abs(uvDiff.x) < 1e-5f && MathF.Abs(uvDiff.y) < 1e-5f, "Round-trip UV mismatch.");
        }

        // 4. Verify FlipWinding = false flips raw winding, and SplitByFaceGroups = false produces 1 surface.
        ArrayMesh unflipped = src.ToArrayMesh(new GodotMeshExportOptions { FlipWinding = false, SplitByFaceGroups = false });
        Require(unflipped.GetSurfaceCount() == 1, $"SplitByFaceGroups=false expected 1 surface, got {unflipped.GetSurfaceCount()}.");
        double ccwVol = SignedVolumeOfArrayMesh(unflipped);
        Require(Math.Abs(ccwVol - 8.0) < 1e-5, $"FlipWinding=false expected +8.0 signed volume, got {ccwVol}.");

        // Verify FlipV = false keeps raw V.
        ArrayMesh rawUvMesh = src.ToArrayMesh(new GodotMeshExportOptions { FlipV = false, SplitByFaceGroups = false });
        using (global::Godot.Collections.Array rawArr = rawUvMesh.SurfaceGetArrays(0))
        {
            Vector3[] rv = rawArr[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            Vector2[] ru = rawArr[(int)Mesh.ArrayType.TexUV].AsVector2Array();
            for (int i = 0; i < rv.Length; ++i)
            {
                int srcVid = srcByPos[(rv[i].X, rv[i].Y, rv[i].Z)];
                Vector2f exp = src.GetVertexUV(srcVid);
                Require(MathF.Abs(ru[i].X - exp.x) < 1e-5f && MathF.Abs(ru[i].Y - exp.y) < 1e-5f, $"FlipV=false UV mismatch at vert {i}.");
            }
        }

        GD.Print($"CHECK_ATTRS_OK: surfaces={surfCount} surfaceTris=[{string.Join(",", surfaceTriCounts)}] cwVol={cwSignedVolume:F6} ccwVol={ccwVol:F6} backVol={backVol:F6} clean=true checkedTris={checkedWindingTris} checkedVerts={checkedVertAttrs} maxPosErr={maxPosErr:E2} maxNormalErr={maxNormalErr:E2} maxUvErr={maxUvErr:E2} maxColorErr={maxColorErr:E2}");
    }

    private void VerifyMissingNormalsDoesNotMutateInput()
    {
        DMesh3 bare = new DMesh3(false, false, false, false);
        DMesh3 cube = MakeAttributedCube(Vector3d.Zero, 1.0, multiGroup: false);
        foreach (int vid in cube.VertexIndices()) bare.AppendVertex(cube.GetVertex(vid));
        foreach (int tid in cube.TriangleIndices()) bare.AppendTriangle(cube.GetTriangle(tid));
        Require(!bare.HasVertexNormals, "Bare mesh must start without normals.");

        ArrayMesh m = bare.ToArrayMesh(new GodotMeshExportOptions { ComputeNormalsIfMissing = true });
        Require(!bare.HasVertexNormals, "Export must not mutate input DMesh3.");
        using global::Godot.Collections.Array arrays = m.SurfaceGetArrays(0);
        Vector3[] verts = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        Vector3[] normals = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
        Require(normals.Length == verts.Length && normals.Length == 8, "Computed normals missing from ArrayMesh.");
        for (int i = 0; i < verts.Length; ++i)
        {
            Require(MathF.Abs(normals[i].Length() - 1.0f) < 1e-3f, $"Computed normal not unit length: {normals[i].Length()}");
            Require((verts[i] - new Vector3(0.5f, 0.5f, 0.5f)).Dot(normals[i]) > 0.0f, "Computed normal points inward.");
        }
        GD.Print("CHECK_COMPUTED_NORMALS_OK: mutatedInput=false count=8");
    }

    private void VerifyUtmOriginOffsetAndCollisions()
    {
        var utmOffset = new Vector3d(500_000.0, 5_600_000.0, 120.0);
        DMesh3 utmCube = MakeAttributedCube(utmOffset, 2.0, multiGroup: false);

        ArrayMesh utmArray = utmCube.ToArrayMesh(new GodotMeshExportOptions { OriginOffset = utmOffset });
        double cwVol = SignedVolumeOfArrayMesh(utmArray);
        Require(Math.Abs(cwVol - (-8.0)) < 1e-5, $"UTM ArrayMesh CW volume expected -8.0, got {cwVol}.");

        DMesh3 back = utmArray.ToDMesh3(new GodotMeshImportOptions { OriginOffset = utmOffset });
        double backVol = MeshMeasurements.VolumeArea(back, back.TriangleIndices(), vid => back.GetVertex(vid) - utmOffset).x;
        Require(Math.Abs(backVol - 8.0) < 1e-12 && MeshRobustRepair.NotCleanReason(back, checkSelfIntersections: true) == "",
            $"UTM round-trip failed: vol={backVol}.");

        // ConcavePolygonShape3D attached to live CollisionShape3D node.
        ConcavePolygonShape3D concave = utmCube.ToConcavePolygonShape(flipWinding: true, originOffset: utmOffset);
        concaveShapeNode.Shape = concave;
        Vector3[] faces = concave.GetFaces();
        Require(faces.Length == 36, $"ConcavePolygonShape3D expected 36 face vertices, got {faces.Length}.");

        // ConvexPolygonShape3D attached to live CollisionShape3D node.
        var hull = new ConvexHull3(utmCube) { BuildMesh = false };
        Require(hull.Compute(), "ConvexHull3 failed.");
        ConvexPolygonShape3D convex = GodotCollisionData.FromConvexHull(hull, utmOffset).ToConvexPolygonShape();
        convexShapeNode.Shape = convex;
        Require(convex.Points.Length == 8, $"ConvexPolygonShape3D expected 8 hull points, got {convex.Points.Length}.");

        GD.Print($"CHECK_UTM_AND_COLLISION_OK: utmCwVol={cwVol:F6} utmBackVol={backVol:F6} concaveFaces={faces.Length} convexPts={convex.Points.Length}");
    }

    private void Benchmark1000MeshUpdates()
    {
        // Build a realistic dynamic procedural mesh: 1,538 vertices, 3,072 triangles, normals, UVs, colors, 3 face groups.
        var gen = new Sphere3Generator_NormalizedCube { Radius = 2.0, EdgeVertices = 16 };
        DMesh3 baseMesh = gen.Generate().MakeDMesh();
        baseMesh.EnableVertexNormals(Vector3f.AxisY);
        baseMesh.EnableVertexUVs(Vector2f.Zero);
        baseMesh.EnableVertexColors(Vector3f.One);
        baseMesh.EnableTriangleGroups(0);

        int nv = baseMesh.VertexCount;
        int nt = baseMesh.TriangleCount;
        var basePositions = new Vector3d[baseMesh.MaxVertexID];
        foreach (int vid in baseMesh.VertexIndices())
        {
            Vector3d p = baseMesh.GetVertex(vid);
            basePositions[vid] = p;
            Vector3d n = p.Normalized;
            baseMesh.SetVertexNormal(vid, (Vector3f)n);
            baseMesh.SetVertexUV(vid, new Vector2f((float)(0.5 + Math.Atan2(n.z, n.x) / (2.0 * Math.PI)), (float)(0.5 - Math.Asin(Math.Clamp(n.y, -1.0, 1.0)) / Math.PI)));
            baseMesh.SetVertexColor(vid, new Vector3f((float)(0.5 * (n.x + 1.0)), (float)(0.5 * (n.y + 1.0)), (float)(0.5 * (n.z + 1.0))));
        }
        foreach (int tid in baseMesh.TriangleIndices())
        {
            Vector3d c = baseMesh.GetTriCentroid(tid);
            int gid = c.y < -0.6 ? 10 : (c.y > 0.6 ? 30 : 20);
            baseMesh.SetTriangleGroup(tid, gid);
        }

        const int Warmup = 20;
        const int Updates = 1000;

        // Mode A (Round 1 + Round 2): 1,000 in-place updates on the SAME ArrayMesh (3 surfaces, normals + UVs + colors).
        // Running two consecutive 1,000-update rounds distinguishes one-time GC/allocator arena growth from any steady-state leak.
        RunUpdateBench(
            label: "ModeA1_UpdateArrayMesh_3Surfaces",
            mesh: baseMesh,
            basePositions: basePositions,
            warmup: Warmup,
            updates: Updates,
            multiSurface: true,
            reuseArrayMesh: true);

        RunUpdateBench(
            label: "ModeA2_UpdateArrayMesh_3Surfaces_SteadyState",
            mesh: baseMesh,
            basePositions: basePositions,
            warmup: 0,
            updates: Updates,
            multiSurface: true,
            reuseArrayMesh: true);

        // Mode B: 1,000 in-place updates on the SAME ArrayMesh (1 surface, normals + UVs + colors).
        RunUpdateBench(
            label: "ModeB_UpdateArrayMesh_1Surface",
            mesh: baseMesh,
            basePositions: basePositions,
            warmup: Warmup,
            updates: Updates,
            multiSurface: false,
            reuseArrayMesh: true);

        // Mode C: 1,000 updates replacing MeshInstance3D.Mesh = ToArrayMesh(...) (verifies RefCounted cleanup).
        RunUpdateBench(
            label: "ModeC_ReplaceArrayMesh_1Surface",
            mesh: baseMesh,
            basePositions: basePositions,
            warmup: Warmup,
            updates: Updates,
            multiSurface: false,
            reuseArrayMesh: false);

        GD.Print($"BENCH_MESH_INFO: vertices={nv} triangles={nt} updates={Updates} warmup={Warmup}");
    }

    private void RunUpdateBench(
        string label,
        DMesh3 mesh,
        Vector3d[] basePositions,
        int warmup,
        int updates,
        bool multiSurface,
        bool reuseArrayMesh)
    {
        var opts = new GodotMeshExportOptions
        {
            FlipWinding = true,
            FlipV = false,
            SplitByFaceGroups = multiSurface,
            IncludeNormals = true,
            IncludeUVs = true,
            IncludeColors = true
        };

        ArrayMesh shared = mesh.ToArrayMesh(opts);
        meshHolder.Mesh = shared;

        for (int i = 0; i < warmup; ++i)
        {
            DeformMesh(mesh, basePositions, i);
            if (reuseArrayMesh)
                shared.UpdateArrayMesh(mesh, opts);
            else
                meshHolder.Mesh = mesh.ToArrayMesh(opts);
        }

        ForceFullGc();
        long gcHeapBefore = GC.GetTotalMemory(forceFullCollection: true);
        long gcCommitBefore = GC.GetGCMemoryInfo().TotalCommittedBytes;
        ulong godotStaticBefore = OS.GetStaticMemoryUsage();
        double objsBefore = Performance.GetMonitor(Performance.Monitor.ObjectCount);
        double resBefore = Performance.GetMonitor(Performance.Monitor.ObjectResourceCount);
        double orphansBefore = Performance.GetMonitor(Performance.Monitor.ObjectOrphanNodeCount);
        long rssBeforeKb = ReadVmRssKb();

        double[] sampleMs = new double[updates];
        long allocBefore = GC.GetAllocatedBytesForCurrentThread();
        var totalSw = Stopwatch.StartNew();
        var iterSw = new Stopwatch();

        for (int i = 0; i < updates; ++i)
        {
            DeformMesh(mesh, basePositions, warmup + i);
            iterSw.Restart();
            if (reuseArrayMesh)
                shared.UpdateArrayMesh(mesh, opts);
            else
                meshHolder.Mesh = mesh.ToArrayMesh(opts);
            iterSw.Stop();
            sampleMs[i] = iterSw.Elapsed.TotalMilliseconds;
        }

        totalSw.Stop();
        long allocAfter = GC.GetAllocatedBytesForCurrentThread();
        ulong godotStaticImmediate = OS.GetStaticMemoryUsage();
        ulong godotPeak = OS.GetStaticMemoryPeakUsage();

        // Check live mesh after the 1,000th update.
        ArrayMesh finalMesh = (ArrayMesh)meshHolder.Mesh;
        int expectedSurfaces = multiSurface ? 3 : 1;
        Require(finalMesh.GetSurfaceCount() == expectedSurfaces, $"{label}: expected {expectedSurfaces} surfaces after 1,000 updates, got {finalMesh.GetSurfaceCount()}.");
        double finalCwVol = SignedVolumeOfArrayMesh(finalMesh);
        Require(finalCwVol < -25.0, $"{label}: unexpected final CW volume {finalCwVol}.");

        ForceFullGc();
        long gcHeapAfter = GC.GetTotalMemory(forceFullCollection: true);
        long gcCommitAfter = GC.GetGCMemoryInfo().TotalCommittedBytes;
        ulong godotStaticAfter = OS.GetStaticMemoryUsage();
        double objsAfter = Performance.GetMonitor(Performance.Monitor.ObjectCount);
        double resAfter = Performance.GetMonitor(Performance.Monitor.ObjectResourceCount);
        double orphansAfter = Performance.GetMonitor(Performance.Monitor.ObjectOrphanNodeCount);
        long rssAfterKb = ReadVmRssKb();

        Array.Sort(sampleMs);
        double meanMs = sampleMs.Average();
        double p50Ms = sampleMs[updates / 2];
        double p95Ms = sampleMs[(int)(updates * 0.95)];
        double maxMs = sampleMs[updates - 1];
        double allocPerUpdateKb = (allocAfter - allocBefore) / (double)updates / 1024.0;
        long gcHeapDeltaKb = (gcHeapAfter - gcHeapBefore) / 1024;
        long gcCommitDeltaKb = (gcCommitAfter - gcCommitBefore) / 1024;
        long godotStaticDeltaKb = ((long)godotStaticAfter - (long)godotStaticBefore) / 1024;
        long rssDeltaKb = rssAfterKb - rssBeforeKb;

        GD.Print(string.Format(
            CultureInfo.InvariantCulture,
            "BENCH {0}: wallMs={1:F2} meanMs={2:F4} p50Ms={3:F4} p95Ms={4:F4} maxMs={5:F4} allocPerUpdateKB={6:F2} gcHeapKB={7}->{8}({9:+#;-#;0}) gcCommitKB={10}->{11}({12:+#;-#;0}) godotStaticKB={13}->imm:{14}->{15}({16:+#;-#;0}) peakKB={17} objs={18}->{19} res={20}->{21} orphans={22}->{23} rssKB={24}->{25}({26:+#;-#;0}) finalCwVol={27:F3}",
            label,
            totalSw.Elapsed.TotalMilliseconds,
            meanMs, p50Ms, p95Ms, maxMs,
            allocPerUpdateKb,
            gcHeapBefore / 1024, gcHeapAfter / 1024, gcHeapDeltaKb,
            gcCommitBefore / 1024, gcCommitAfter / 1024, gcCommitDeltaKb,
            godotStaticBefore / 1024, godotStaticImmediate / 1024, godotStaticAfter / 1024, godotStaticDeltaKb,
            godotPeak / 1024,
            (long)objsBefore, (long)objsAfter,
            (long)resBefore, (long)resAfter,
            (long)orphansBefore, (long)orphansAfter,
            rssBeforeKb, rssAfterKb, rssDeltaKb,
            finalCwVol));
    }

    private static void DeformMesh(DMesh3 mesh, Vector3d[] basePositions, int step)
    {
        double phase = step * 0.05;
        double scale = 1.0 + 0.05 * Math.Sin(phase);
        int maxVid = mesh.MaxVertexID;
        for (int vid = 0; vid < maxVid; ++vid)
        {
            if (!mesh.IsVertex(vid))
                continue;
            Vector3d bp = basePositions[vid];
            mesh.SetVertex(vid, bp * scale);
        }
    }

    private static void ForceFullGc()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
    }

    private static long ReadVmRssKb()
    {
        try
        {
            foreach (string line in File.ReadLines("/proc/self/status"))
            {
                if (line.StartsWith("VmRSS:", StringComparison.Ordinal))
                {
                    string[] parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length >= 2 && long.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out long kb))
                        return kb;
                }
            }
        }
        catch
        {
        }
        return -1;
    }

    private static double SignedVolumeOfArrayMesh(ArrayMesh mesh)
    {
        double sum = 0.0;
        int n = mesh.GetSurfaceCount();
        for (int si = 0; si < n; ++si)
        {
            using global::Godot.Collections.Array arrays = mesh.SurfaceGetArrays(si);
            Vector3[] verts = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            int[] idx = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
            for (int i = 0; i < idx.Length; i += 3)
            {
                Vector3d a = verts[idx[i]].ToG3d();
                Vector3d b = verts[idx[i + 1]].ToG3d();
                Vector3d c = verts[idx[i + 2]].ToG3d();
                sum += a.Dot(b.Cross(c));
            }
        }
        return sum / 6.0;
    }

    private static DMesh3 MakeAttributedCube(Vector3d origin, double size, bool multiGroup)
    {
        var mesh = new DMesh3(bWantNormals: true, bWantColors: true, bWantUVs: true, bWantTriGroups: multiGroup);
        Vector3d[] p =
        {
            origin + new Vector3d(0, 0, 0),
            origin + new Vector3d(size, 0, 0),
            origin + new Vector3d(size, size, 0),
            origin + new Vector3d(0, size, 0),
            origin + new Vector3d(0, 0, size),
            origin + new Vector3d(size, 0, size),
            origin + new Vector3d(size, size, size),
            origin + new Vector3d(0, size, size),
        };
        for (int i = 0; i < 8; ++i)
        {
            mesh.AppendVertex(new NewVertexInfo(p[i])
            {
                bHaveN = true,
                n = new Vector3f(0, 1, 0),
                bHaveC = true,
                c = new Vector3f(i / 8.0f, (i % 4) / 4.0f, 0.5f),
                bHaveUV = true,
                uv = new Vector2f(i / 8.0f, (i % 2) * 0.25f + 0.125f)
            });
        }
        int[][] tris =
        {
            new[] { 0, 2, 1, 42 }, new[] { 0, 3, 2, 42 },
            new[] { 4, 5, 6, 7  }, new[] { 4, 6, 7, 7  },
            new[] { 0, 1, 5, 100 }, new[] { 0, 5, 4, 100 },
            new[] { 3, 6, 2, 7  }, new[] { 3, 7, 6, 7  },
            new[] { 0, 4, 7, 42 }, new[] { 0, 7, 3, 42 },
            new[] { 1, 2, 6, 100 }, new[] { 1, 6, 5, 100 },
        };
        foreach (int[] t in tris)
            mesh.AppendTriangle(t[0], t[1], t[2], multiGroup ? t[3] : -1);

        MeshNormals.QuickCompute(mesh);
        return mesh;
    }

    private void SetupVisualRenderShowcase()
    {
        // Configure clean studio environment and key+fill lighting so outward normals shade brightly
        // and any inverted or inside-out faces would be culled (CullMode.Back) or visibly dark.
        var env = new global::Godot.Environment
        {
            BackgroundMode = global::Godot.Environment.BGMode.Color,
            BackgroundColor = new Color(0.14f, 0.16f, 0.20f),
            AmbientLightSource = global::Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new Color(0.45f, 0.48f, 0.54f),
            AmbientLightEnergy = 1.0f
        };
        AddChild(new WorldEnvironment { Environment = env });

        DirectionalLight3D keyLight = GetNode<DirectionalLight3D>("DirectionalLight3D");
        keyLight.LightEnergy = 1.35f;
        keyLight.LookAtFromPosition(new Vector3(4.0f, 5.5f, 6.0f), Vector3.Zero, Vector3.Up);

        var fillLight = new DirectionalLight3D { LightEnergy = 0.55f };
        AddChild(fillLight);
        fillLight.LookAtFromPosition(new Vector3(-5.0f, 2.0f, 4.5f), Vector3.Zero, Vector3.Up);

        Camera3D cam = GetNode<Camera3D>("Camera3D");
        cam.Fov = 40.0f;
        cam.LookAtFromPosition(new Vector3(0.0f, 2.35f, 6.8f), new Vector3(0.0f, 0.0f, 0.0f), Vector3.Up);

        // Build procedural directional textures for the 3 face groups so UV orientation (FlipV = true -> yellow bar at top, arrow up) is unmistakable.
        ImageTexture texGroup0 = MakeProceduralGroupTexture(0); // Red checkerboard + yellow top bar + upward arrow
        ImageTexture texGroup1 = MakeProceduralGroupTexture(1); // Green diagonal stripes + yellow top bar + upward arrow
        ImageTexture texGroup2 = MakeProceduralGroupTexture(2); // Blue dot-grid + yellow top bar + upward arrow

        StandardMaterial3D[] cubeMats =
        {
            new StandardMaterial3D { AlbedoColor = new Color(1.0f, 0.85f, 0.85f), AlbedoTexture = texGroup0, Roughness = 0.55f, CullMode = BaseMaterial3D.CullModeEnum.Back },
            new StandardMaterial3D { AlbedoColor = new Color(0.85f, 1.0f, 0.88f), AlbedoTexture = texGroup1, Roughness = 0.55f, CullMode = BaseMaterial3D.CullModeEnum.Back },
            new StandardMaterial3D { AlbedoColor = new Color(0.85f, 0.90f, 1.0f), AlbedoTexture = texGroup2, Roughness = 0.55f, CullMode = BaseMaterial3D.CullModeEnum.Back },
        };

        // 3-group cube (Group 7 = +/-Z Red, Group 42 = +/-Y Green, Group 100 = +/-X Blue) exported via geometry3Sharp.Godot.
        DMesh3 cubeG3 = MakeThreeGroupTexturedCube(1.6);
        ArrayMesh cubeMesh = cubeG3.ToArrayMesh(new GodotMeshExportOptions
        {
            FlipWinding = true,
            FlipV = true,
            SplitByFaceGroups = true,
            IncludeNormals = true,
            IncludeUVs = true,
            IncludeColors = false
        });
        Require(cubeMesh.GetSurfaceCount() == 3, $"Showcase cube expected 3 surfaces, got {cubeMesh.GetSurfaceCount()}.");
        for (int si = 0; si < 3; ++si)
            cubeMesh.SurfaceSetMaterial(si, cubeMats[si]);

        // Left: front/top/right faces (+Z Red, +Y Green, +X Blue).
        meshHolder.Mesh = cubeMesh;
        meshHolder.Transform = new Transform3D(
            new Basis(Vector3.Up, -Mathf.DegToRad(38.0f)),
            new Vector3(-2.55f, 0.0f, 0.0f));

        // Center: back/bottom/left faces (-Z Red, -Y Green, -X Blue) so all 6 faces are visible simultaneously.
        var backCubeNode = new MeshInstance3D
        {
            Name = "BackCubeShowcase",
            Mesh = cubeMesh,
            Transform = new Transform3D(
                new Basis(Vector3.Up, Mathf.DegToRad(38.0f)) * new Basis(Vector3.Right, Mathf.Pi),
                new Vector3(0.0f, 0.0f, 0.0f))
        };
        AddChild(backCubeNode);

        // Right: 3-group smooth sphere (Group 10 bottom Red textured, Group 20 equator smooth vertex-color albedo, Group 30 top Blue textured).
        var gen = new Sphere3Generator_NormalizedCube { Radius = 1.05, EdgeVertices = 16 };
        DMesh3 sphereG3 = gen.Generate().MakeDMesh();
        sphereG3.EnableVertexNormals(Vector3f.AxisY);
        sphereG3.EnableVertexUVs(Vector2f.Zero);
        sphereG3.EnableVertexColors(Vector3f.One);
        sphereG3.EnableTriangleGroups(0);
        foreach (int vid in sphereG3.VertexIndices())
        {
            Vector3d p = sphereG3.GetVertex(vid);
            Vector3d n = p.Normalized;
            sphereG3.SetVertexNormal(vid, (Vector3f)n);
            sphereG3.SetVertexUV(vid, new Vector2f((float)(0.5 + Math.Atan2(n.z, n.x) / (2.0 * Math.PI)), (float)(0.5 + Math.Asin(Math.Clamp(n.y, -1.0, 1.0)) / Math.PI)));
            // Bright saturated vertex color gradient across the equator (green-cyan-yellow).
            sphereG3.SetVertexColor(vid, new Vector3f(
                (float)(0.25 + 0.70 * (0.5 * (n.x + 1.0))),
                (float)(0.75 + 0.25 * (0.5 * (n.z + 1.0))),
                (float)(0.20 + 0.70 * (0.5 * (-n.x + 1.0)))));
        }
        foreach (int tid in sphereG3.TriangleIndices())
        {
            Vector3d c = sphereG3.GetTriCentroid(tid);
            int gid = c.y < -0.35 ? 10 : (c.y > 0.35 ? 30 : 20);
            sphereG3.SetTriangleGroup(tid, gid);
        }

        ArrayMesh sphereMesh = sphereG3.ToArrayMesh(new GodotMeshExportOptions
        {
            FlipWinding = true,
            FlipV = true,
            SplitByFaceGroups = true,
            IncludeNormals = true,
            IncludeUVs = true,
            IncludeColors = true
        });
        Require(sphereMesh.GetSurfaceCount() == 3, $"Showcase sphere expected 3 surfaces, got {sphereMesh.GetSurfaceCount()}.");
        sphereMesh.SurfaceSetMaterial(0, cubeMats[0]); // Bottom cap: Red textured
        sphereMesh.SurfaceSetMaterial(1, new StandardMaterial3D
        {
            AlbedoColor = Colors.White,
            VertexColorUseAsAlbedo = true,
            Roughness = 0.45f,
            CullMode = BaseMaterial3D.CullModeEnum.Back
        }); // Equator band: pure vertex colors
        sphereMesh.SurfaceSetMaterial(2, cubeMats[2]); // Top cap: Blue textured

        var sphereNode = new MeshInstance3D
        {
            Name = "SphereShowcase",
            Mesh = sphereMesh,
            Transform = new Transform3D(Basis.Identity, new Vector3(2.55f, 0.0f, 0.0f))
        };
        AddChild(sphereNode);
    }

    private void CaptureAndVerifyRender(string outputPath)
    {
        Image? img = GetViewport().GetTexture().GetImage();
        Require(img != null && !img.IsEmpty(), "Captured viewport image is empty.");
        string? dir = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);
        Error err = img!.SavePng(outputPath);
        Require(err == Error.Ok, $"SavePng failed with {err}.");

        int w = img.GetWidth(), h = img.GetHeight();
        int redDom = 0, greenDom = 0, blueDom = 0, nearBlack = 0, nonBg = 0;
        for (int y = 0; y < h; y += 2)
        {
            for (int x = 0; x < w; x += 2)
            {
                Color c = img.GetPixel(x, y);
                bool isBg = MathF.Abs(c.R - 0.14f) < 0.04f && MathF.Abs(c.G - 0.16f) < 0.04f && MathF.Abs(c.B - 0.20f) < 0.04f;
                if (isBg)
                    continue;
                nonBg++;
                if (c.R < 0.03f && c.G < 0.03f && c.B < 0.03f)
                    nearBlack++;
                if (c.R > c.G + 0.12f && c.R > c.B + 0.12f)
                    redDom++;
                else if (c.G > c.R + 0.08f && c.G > c.B + 0.08f)
                    greenDom++;
                else if (c.B > c.R + 0.12f && c.B > c.G + 0.06f)
                    blueDom++;
            }
        }
        GD.Print($"RENDER_STATS: size={w}x{h} sampledNonBg={nonBg} redDom={redDom} greenDom={greenDom} blueDom={blueDom} nearBlack={nearBlack}");
        Require(nonBg > 5000, $"Too few rendered object pixels ({nonBg}).");
        Require(redDom > 500 && greenDom > 500 && blueDom > 500,
            $"Expected strong red/green/blue presence for all 3 face groups; got R={redDom} G={greenDom} B={blueDom}.");
        Require(nearBlack == 0, $"Found {nearBlack} near-black object pixels (possible inverted normals/faces).");
    }

    private static DMesh3 MakeThreeGroupTexturedCube(double size)
    {
        double h = size * 0.5;
        var mesh = new DMesh3(bWantNormals: true, bWantColors: false, bWantUVs: true, bWantTriGroups: true);

        void AddFace(Vector3d bl, Vector3d br, Vector3d tr, Vector3d tl, Vector3f normal, int groupId)
        {
            int v0 = mesh.AppendVertex(new NewVertexInfo(bl) { bHaveN = true, n = normal, bHaveUV = true, uv = new Vector2f(0f, 0f) });
            int v1 = mesh.AppendVertex(new NewVertexInfo(br) { bHaveN = true, n = normal, bHaveUV = true, uv = new Vector2f(1f, 0f) });
            int v2 = mesh.AppendVertex(new NewVertexInfo(tr) { bHaveN = true, n = normal, bHaveUV = true, uv = new Vector2f(1f, 1f) });
            int v3 = mesh.AppendVertex(new NewVertexInfo(tl) { bHaveN = true, n = normal, bHaveUV = true, uv = new Vector2f(0f, 1f) });
            // CCW outward in g3 right-handed Y-up convention:
            mesh.AppendTriangle(v0, v1, v2, groupId);
            mesh.AppendTriangle(v0, v2, v3, groupId);
        }

        // Group 7: +Z (front) and -Z (back) -> Red
        AddFace(new Vector3d(-h, -h,  h), new Vector3d( h, -h,  h), new Vector3d( h,  h,  h), new Vector3d(-h,  h,  h), new Vector3f(0, 0, 1), 7);
        AddFace(new Vector3d( h, -h, -h), new Vector3d(-h, -h, -h), new Vector3d(-h,  h, -h), new Vector3d( h,  h, -h), new Vector3f(0, 0, -1), 7);

        // Group 42: +Y (top) and -Y (bottom) -> Green
        AddFace(new Vector3d(-h,  h,  h), new Vector3d( h,  h,  h), new Vector3d( h,  h, -h), new Vector3d(-h,  h, -h), new Vector3f(0, 1, 0), 42);
        AddFace(new Vector3d(-h, -h, -h), new Vector3d( h, -h, -h), new Vector3d( h, -h,  h), new Vector3d(-h, -h,  h), new Vector3f(0, -1, 0), 42);

        // Group 100: +X (right) and -X (left) -> Blue
        AddFace(new Vector3d( h, -h,  h), new Vector3d( h, -h, -h), new Vector3d( h,  h, -h), new Vector3d( h,  h,  h), new Vector3f(1, 0, 0), 100);
        AddFace(new Vector3d(-h, -h, -h), new Vector3d(-h, -h,  h), new Vector3d(-h,  h,  h), new Vector3d(-h,  h, -h), new Vector3f(-1, 0, 0), 100);

        return mesh;
    }

    private static ImageTexture MakeProceduralGroupTexture(int patternIndex)
    {
        const int Size = 128;
        Image img = Image.CreateEmpty(Size, Size, false, Image.Format.Rgba8);

        Color baseA, baseB;
        if (patternIndex == 0)
        {
            baseA = new Color(0.88f, 0.22f, 0.20f);
            baseB = new Color(0.55f, 0.12f, 0.12f);
        }
        else if (patternIndex == 1)
        {
            baseA = new Color(0.20f, 0.82f, 0.32f);
            baseB = new Color(0.11f, 0.48f, 0.18f);
        }
        else
        {
            baseA = new Color(0.22f, 0.48f, 0.94f);
            baseB = new Color(0.12f, 0.26f, 0.62f);
        }

        for (int y = 0; y < Size; ++y)
        {
            for (int x = 0; x < Size; ++x)
            {
                bool alt;
                if (patternIndex == 0)
                    alt = (((x / 16) + (y / 16)) & 1) == 0; // Checkerboard
                else if (patternIndex == 1)
                    alt = (((x + y) / 14) & 1) == 0;        // Diagonal stripes
                else
                    alt = (x % 16 < 3) || (y % 16 < 3);     // Grid lines

                Color c = alt ? baseA : baseB;

                // Crisp yellow top border (y in [0, 10)) verifies FlipV=true places V=1 at top of face.
                if (y < 10)
                    c = new Color(0.98f, 0.90f, 0.22f);

                // Crisp white upward-pointing arrow in center verifies orientation and UV continuity.
                int dx = Math.Abs(x - Size / 2);
                bool inShaft = dx <= 7 && y >= 50 && y <= 104;
                bool inHead = y >= 22 && y < 56 && dx <= (y - 22);
                if (inShaft || inHead)
                    c = new Color(0.97f, 0.97f, 0.97f);

                img.SetPixel(x, y, c);
            }
        }
        return ImageTexture.CreateFromImage(img);
    }

    private static void Require(bool cond, string message)
    {
        if (!cond)
            throw new InvalidOperationException(message);
    }
}
