using Godot;
using g3;
using LanternLane.Vigil.Core.Siege;

namespace LanternLane.Vigil.Godot.Siege;

/// <summary>
/// Converts pure-C# Z-up SiegeCore data into Godot Y-up ArrayMeshes and procedural props.
/// Single coordinate mapping: ToGodot(x, y, z) = (x, z, -y), ToCore(X, Y, Z) = (X, -Z, Y).
/// </summary>
public static class SiegeMeshBuilder
{
    public static Vector3 ToGodot(Vector3d p) => new((float)p.x, (float)p.z, (float)-p.y);
    public static Vector3 ToGodot(Vector2d p, double z = 0.0) => new((float)p.x, (float)z, (float)-p.y);
    public static Vector3d ToCore(Vector3 p) => new(p.X, -p.Z, p.Y);

    private static readonly global::Godot.Collections.Array<global::Godot.Collections.Array> NoShapes = [];
    private static readonly global::Godot.Collections.Dictionary NoDistances = [];

    private static void Put(ArrayMesh mesh, global::Godot.Collections.Array arrays)
    {
        mesh.ClearSurfaces();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays, NoShapes, NoDistances);
        GC.KeepAlive(arrays);
        GC.KeepAlive(mesh);
    }

    public static void BuildTerrainMesh(SiegeTerrain terrain, SiegeWater water, ArrayMesh target)
    {
        int n = terrain.GridNodes;
        double cellSize = terrain.GridCellSize;
        bool isCommander = terrain.Mode == SiegeMode.Commander;
        var verts = new Vector3[n * n];
        var norms = new Vector3[n * n];
        var cols = new Color[n * n];

        Color grassLow = new(0.22f, 0.26f, 0.15f);
        Color grassHigh = new(0.31f, 0.33f, 0.20f);
        Color moss = new(0.18f, 0.22f, 0.14f);
        Color wheatField = new(0.42f, 0.37f, 0.19f);
        Color plowedLoam = new(0.29f, 0.23f, 0.15f);
        Color pasture = new(0.25f, 0.30f, 0.16f);
        Color road = new(0.42f, 0.34f, 0.25f);
        Color dirt = new(0.39f, 0.26f, 0.16f);
        Color sand = new(0.42f, 0.38f, 0.29f);
        Color rock = new(0.35f, 0.33f, 0.31f);
        Color mud = new(0.20f, 0.16f, 0.12f);
        Color rubbleCol = new(0.38f, 0.33f, 0.28f);
        Color plateauCol = new(0.30f, 0.29f, 0.21f);

        for (int iy = 0; iy < n; iy++)
        {
            double y = terrain.NodeCoordAt(iy);
            for (int ix = 0; ix < n; ix++)
            {
                double x = terrain.NodeCoordAt(ix);
                double h = terrain.Effective(ix, iy);
                int idx = iy * n + ix;
                verts[idx] = ToGodot(new Vector3d(x, y, h));

                double hx0 = terrain.Effective(Math.Max(0, ix - 1), iy);
                double hx1 = terrain.Effective(Math.Min(n - 1, ix + 1), iy);
                double hy0 = terrain.Effective(ix, Math.Max(0, iy - 1));
                double hy1 = terrain.Effective(ix, Math.Min(n - 1, iy + 1));
                var coreN = new Vector3d(-(hx1 - hx0) / (2.0 * cellSize), -(hy1 - hy0) / (2.0 * cellSize), 1.0).Normalized;
                norms[idx] = new Vector3((float)coreN.x, (float)coreN.z, (float)-coreN.y);

                double slope = 1.0 - coreN.z;
                double dug = Math.Max(0.0, terrain.BaseGround[ix, iy] - terrain.Ground[ix, iy]);
                double rub = terrain.Rubble[ix, iy];
                double depth = water.SampleDepth(x, y);
                float wet = (float)Math.Clamp(depth / 0.24, 0.0, 1.0);

                float macro = (float)(0.5 + 0.5 * Math.Sin(x * 0.055 + y * 0.048));
                double r = Math.Sqrt(x * x + y * y);
                Color snow = new(0.72f, 0.74f, 0.80f);
                Color c = grassLow.Lerp(grassHigh, (float)Math.Clamp((h - 2.0) / 22.0, 0.0, 1.0));
                c = c.Lerp(moss, macro * 0.25f);

                double nearAxis = Math.Min(Math.Abs(x), Math.Abs(y));

                // Cultivated countryside patchwork fields across the broad 960 m foreland
                if (isCommander && r > terrain.ActiveMoatOuterR + 14.0 && r < 372.0 && nearAxis > 20.0 && slope < 0.08 && !terrain.InReservoir(x, y))
                {
                    double wx = x + 11.0 * Math.Sin(y * 0.016);
                    double wy = y + 11.0 * Math.Cos(x * 0.015);
                    int px = (int)Math.Floor(wx / 46.0);
                    int py = (int)Math.Floor(wy / 40.0);
                    int hash = Math.Abs((px * 73856093) ^ (py * 19349663)) % 5;
                    double edgeX = Math.Abs((wx / 46.0) - Math.Floor(wx / 46.0) - 0.5);
                    double edgeY = Math.Abs((wy / 40.0) - Math.Floor(wy / 40.0) - 0.5);
                    bool hedgerow = edgeX > 0.45 || edgeY > 0.45;
                    if (hedgerow)
                    {
                        c = c.Lerp(moss, 0.45f);
                    }
                    else if (hash == 0 || hash == 3)
                    {
                        float furrow = (float)(0.5 + 0.5 * Math.Sin((hash == 0 ? x : y) * 0.85));
                        c = c.Lerp(wheatField, 0.42f + 0.14f * furrow);
                    }
                    else if (hash == 1)
                    {
                        float furrow = (float)(0.5 + 0.5 * Math.Sin((x + y) * 0.75));
                        c = c.Lerp(plowedLoam, 0.36f + 0.16f * furrow);
                    }
                    else
                    {
                        c = c.Lerp(pasture, 0.35f);
                    }
                }

                // Cobble/stone terrace shading for concentric rings
                if (r < terrain.ActiveOuterRadius + 4.0 && !terrain.InReservoir(x, y))
                    c = c.Lerp(plateauCol, 0.52f);

                // 4 cardinal dirt approach roads radiating from the siege camps to the gates
                double roadW = terrain.Mode == SiegeMode.Toybox ? 7.5 : isCommander ? 14.5 : 11.5;
                double maxRoadR = terrain.Mode == SiegeMode.Toybox ? 105.0 : isCommander ? 426.0 : 210.0;
                if (nearAxis < roadW && r < maxRoadR && !terrain.InReservoir(x, y))
                {
                    float rw = (float)Math.Clamp(1.0 - nearAxis / roadW, 0.0, 1.0);
                    c = c.Lerp(road, rw * rw * 0.78f);
                }

                // Sandy/pebbly circular moat rim
                double moatMid = 0.5 * (terrain.ActiveMoatInnerR + terrain.ActiveMoatOuterR);
                double moatHalf = 0.5 * (terrain.ActiveMoatOuterR - terrain.ActiveMoatInnerR) + 5.0;
                if (r > terrain.ActiveMoatInnerR - 6.0 && r < terrain.ActiveMoatOuterR + 8.0 && !terrain.InReservoir(x, y))
                {
                    float sw = (float)Math.Clamp(1.0 - Math.Abs(r - moatMid) / moatHalf, 0.0, 1.0);
                    c = c.Lerp(sand, sw * 0.55f);
                }

                if (slope > 0.14)
                    c = c.Lerp(rock, (float)Math.Clamp((slope - 0.14) / 0.30, 0.0, 0.92));
                double snowMinR = terrain.Mode == SiegeMode.Toybox ? 110.0 : isCommander ? 330.0 : 170.0;
                if (h > 25.0 && r > snowMinR)
                    c = c.Lerp(snow, (float)Math.Clamp((h - 25.0) / 14.0, 0.0, 0.85));
                if (dug > 0.25)
                    c = c.Lerp(dirt, (float)Math.Clamp(dug / 2.2, 0.0, 0.92));
                if (depth > 0.05 || (h < 1.8 && r > terrain.ActiveMoatInnerR - 4.0 && !terrain.InReservoir(x, y)))
                    c = c.Lerp(mud, Math.Max(wet * 0.76f, (float)Math.Clamp((1.9 - h) / 1.5, 0.0, 0.72)));
                if (rub > 0.06)
                    c = c.Lerp(rubbleCol, (float)Math.Clamp(rub / 0.55, 0.0, 0.95));

                c.A = Math.Max(wet, (float)(dug > 0.12 && depth > 0.005 ? 0.55 : 0.0));
                cols[idx] = c;
            }
        }

        int cN = terrain.GridCells;
        var indices = new int[cN * cN * 6];
        int k = 0;
        for (int iy = 0; iy < cN; iy++)
        {
            for (int ix = 0; ix < cN; ix++)
            {
                int a = iy * n + ix;
                int b = a + 1;
                int c = a + n + 1;
                int d = a + n;
                // (x,y,z)->(x,z,-y) flips handedness; CW viewed from +Y above is (a, c, b) and (a, d, c)
                indices[k++] = a; indices[k++] = c; indices[k++] = b;
                indices[k++] = a; indices[k++] = d; indices[k++] = c;
            }
        }

        var arrays = new global::Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = verts;
        arrays[(int)Mesh.ArrayType.Normal] = norms;
        arrays[(int)Mesh.ArrayType.Color] = cols;
        arrays[(int)Mesh.ArrayType.Index] = indices;
        Put(target, arrays);
    }

    /// <summary>
    /// Builds a crack-free indexed water surface sharing exact corner vertices across neighboring wet cells,
    /// eliminating seam gaps on steep dam spillways and waterfall drops.
    /// </summary>
    public static void BuildWaterMesh(SiegeTerrain terrain, SiegeWater water, ArrayMesh target)
    {
        int cells = water.GridCells;
        int nodes = terrain.GridNodes;
        double cellSize = terrain.GridCellSize;

        var surfGrid = new double[nodes, nodes];
        var depthGrid = new float[nodes, nodes];
        var speedGrid = new float[nodes, nodes];
        var wetGrid = new bool[nodes, nodes];

        for (int vy = 0; vy < nodes; vy++)
        {
            for (int vx = 0; vx < nodes; vx++)
            {
                double sumSurf = 0.0, sumD = 0.0, sumS = 0.0;
                int cnt = 0;
                for (int dy = -1; dy <= 0; dy++)
                {
                    for (int dx = -1; dx <= 0; dx++)
                    {
                        int cx = vx + dx, cy = vy + dy;
                        if (cx < 0 || cy < 0 || cx >= cells || cy >= cells) continue;
                        double d = water.Depth[cx, cy];
                        if (d > 0.015)
                        {
                            sumSurf += water.Bed(cx, cy) + d;
                            sumD += d;
                            sumS += Math.Sqrt(water.VelX[cx, cy] * water.VelX[cx, cy] + water.VelY[cx, cy] * water.VelY[cx, cy]);
                            cnt++;
                        }
                    }
                }
                if (cnt > 0)
                {
                    surfGrid[vx, vy] = sumSurf / cnt;
                    depthGrid[vx, vy] = (float)Math.Clamp((sumD / cnt) / 2.0, 0.0, 1.0);
                    speedGrid[vx, vy] = (float)Math.Clamp((sumS / cnt) / 2.1, 0.0, 1.0);
                    wetGrid[vx, vy] = true;
                }
                else
                {
                    surfGrid[vx, vy] = terrain.Effective(Math.Clamp(vx, 0, cells), Math.Clamp(vy, 0, cells)) - 0.03;
                    depthGrid[vx, vy] = 0f;
                    speedGrid[vx, vy] = 0f;
                }
            }
        }

        var vertIdx = new int[nodes, nodes];
        for (int vy = 0; vy < nodes; vy++)
            for (int vx = 0; vx < nodes; vx++)
                vertIdx[vx, vy] = -1;

        var verts = new List<Vector3>(cells * cells);
        var norms = new List<Vector3>(cells * cells);
        var cols = new List<Color>(cells * cells);
        var indices = new List<int>(cells * cells * 6);

        int EnsureVert(int vx, int vy)
        {
            int existing = vertIdx[vx, vy];
            if (existing >= 0) return existing;
            double x = terrain.NodeCoordAt(vx);
            double y = terrain.NodeCoordAt(vy);
            verts.Add(ToGodot(new Vector3d(x, y, surfGrid[vx, vy])));
            // Smooth slope-aware water normal for waterfalls down the dam
            double hx0 = surfGrid[Math.Max(0, vx - 1), vy];
            double hx1 = surfGrid[Math.Min(nodes - 1, vx + 1), vy];
            double hy0 = surfGrid[vx, Math.Max(0, vy - 1)];
            double hy1 = surfGrid[vx, Math.Min(nodes - 1, vy + 1)];
            var wn = new Vector3d(-(hx1 - hx0) / (2.0 * cellSize), -(hy1 - hy0) / (2.0 * cellSize), 1.0).Normalized;
            norms.Add(new Vector3((float)wn.x, (float)wn.z, (float)-wn.y));
            cols.Add(new Color(depthGrid[vx, vy], speedGrid[vx, vy], wetGrid[vx, vy] ? 1f : 0f, 1f));
            return vertIdx[vx, vy] = verts.Count - 1;
        }

        for (int cy = 0; cy < cells; cy++)
        {
            for (int cx = 0; cx < cells; cx++)
            {
                if (water.Depth[cx, cy] < 0.018) continue;
                int a = EnsureVert(cx, cy);
                int b = EnsureVert(cx + 1, cy);
                int c = EnsureVert(cx + 1, cy + 1);
                int d = EnsureVert(cx, cy + 1);
                // Match terrain CW winding viewed from +Y above
                indices.Add(a); indices.Add(c); indices.Add(b);
                indices.Add(a); indices.Add(d); indices.Add(c);
            }
        }

        target.ClearSurfaces();
        if (indices.Count == 0) return;

        var arrays = new global::Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = verts.ToArray();
        arrays[(int)Mesh.ArrayType.Normal] = norms.ToArray();
        arrays[(int)Mesh.ArrayType.Color] = cols.ToArray();
        arrays[(int)Mesh.ArrayType.Index] = indices.ToArray();
        Put(target, arrays);
    }

    /// <summary>
    /// Converts a Z-up stone DMesh3 into a multi-surface Godot ArrayMesh using DMesh3Buffers.ToSurfaceBuffersByGroupFloat.
    /// Each triangle group (old stone, fresh break, timber repair, basalt repair) becomes its own surface with UVs,
    /// crisp flat normals, and COLOR.a regime tags for siege_stone.gdshader.
    /// </summary>
    public static ArrayMesh BuildStoneMesh(DMesh3 solid, bool isTower = false)
    {
        var mesh = new ArrayMesh();
        if (solid.TriangleCount == 0) return mesh;

        Color oldWall = isTower ? new Color(0.39f, 0.37f, 0.34f) : new Color(0.46f, 0.43f, 0.38f);
        Color freshBreak = new Color(0.30f, 0.23f, 0.18f);
        Color timberPatch = new Color(0.38f, 0.26f, 0.16f);
        Color basaltPatch = new Color(0.18f, 0.20f, 0.26f);

        var surfaces = DMesh3Buffers.ToSurfaceBuffersByGroupFloat(solid, new MeshBufferExportOptions
        {
            FlipTriangleWinding = true,
            IncludeNormals = false,
            IncludeUVs = solid.HasVertexUVs,
            IncludeColors = false,
            IncludeFaceGroups = false
        });

        foreach (var surf in surfaces)
        {
            var buf = surf.Buffers;
            if (buf.TriangleCount == 0) continue;

            Color col = surf.GroupId switch
            {
                WallBlock.GroupFreshBreak => new Color(freshBreak, 1.00f),
                WallBlock.GroupRepairBasalt => new Color(basaltPatch, 0.65f),
                WallBlock.GroupRepairTimber => new Color(timberPatch, 0.35f),
                _ => new Color(oldWall, 0.00f)
            };

            int triCount = buf.TriangleCount;
            var verts = new Vector3[triCount * 3];
            var norms = new Vector3[triCount * 3];
            var cols = new Color[triCount * 3];
            Vector2[]? uvs = buf.UVs != null ? new Vector2[triCount * 3] : null;

            int k = 0;
            for (int t = 0; t < triCount; t++)
            {
                int i0 = buf.Indices[t * 3] * 3;
                int i1 = buf.Indices[t * 3 + 1] * 3;
                int i2 = buf.Indices[t * 3 + 2] * 3;

                // Positions are already CW-flipped for Godot; apply Z-up -> Y-up swizzle (x, z, -y)
                var p0 = new Vector3(buf.Positions[i0], buf.Positions[i0 + 2], -buf.Positions[i0 + 1]);
                var p1 = new Vector3(buf.Positions[i1], buf.Positions[i1 + 2], -buf.Positions[i1 + 1]);
                var p2 = new Vector3(buf.Positions[i2], buf.Positions[i2 + 2], -buf.Positions[i2 + 1]);

                // CW front-face normal in Godot Y-up: (p2 - p0) x (p1 - p0)
                var n = (p2 - p0).Cross(p1 - p0);
                if (n.LengthSquared() < 1e-12f) continue;
                n = n.Normalized();

                verts[k] = p0; norms[k] = n; cols[k] = col;
                verts[k + 1] = p1; norms[k + 1] = n; cols[k + 1] = col;
                verts[k + 2] = p2; norms[k + 2] = n; cols[k + 2] = col;

                if (uvs != null && buf.UVs != null)
                {
                    int u0 = buf.Indices[t * 3] * 2;
                    int u1 = buf.Indices[t * 3 + 1] * 2;
                    int u2 = buf.Indices[t * 3 + 2] * 2;
                    uvs[k] = new Vector2(buf.UVs[u0], buf.UVs[u0 + 1]);
                    uvs[k + 1] = new Vector2(buf.UVs[u1], buf.UVs[u1 + 1]);
                    uvs[k + 2] = new Vector2(buf.UVs[u2], buf.UVs[u2 + 1]);
                }
                k += 3;
            }

            if (k == 0) continue;
            if (k < verts.Length)
            {
                Array.Resize(ref verts, k);
                Array.Resize(ref norms, k);
                Array.Resize(ref cols, k);
                if (uvs != null) Array.Resize(ref uvs, k);
            }

            var arrays = new global::Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = verts;
            arrays[(int)Mesh.ArrayType.Normal] = norms;
            arrays[(int)Mesh.ArrayType.Color] = cols;
            if (uvs != null) arrays[(int)Mesh.ArrayType.TexUV] = uvs;
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays, NoShapes, NoDistances);
            GC.KeepAlive(arrays);
        }

        GC.KeepAlive(mesh);
        return mesh;
    }

    /// <summary>
    /// Converts a UV-mapped architectural DMesh3 into a Godot ArrayMesh via DMesh3Buffers.ToCompactBuffersFloat,
    /// applying the Z-up to Godot Y-up coordinate mapping, CW winding flip, and crisp flat per-face normals
    /// so straight-skeleton roof ridges, eaves, and faceted tower caps read sharply.
    /// </summary>
    public static ArrayMesh BuildTexturedMesh(DMesh3 solid, bool includeUvs = true)
    {
        var mesh = new ArrayMesh();
        if (solid.TriangleCount == 0) return mesh;

        var buf = DMesh3Buffers.ToCompactBuffersFloat(solid, new MeshBufferExportOptions
        {
            FlipTriangleWinding = true,
            IncludeNormals = false,
            IncludeUVs = includeUvs && solid.HasVertexUVs,
            IncludeColors = false,
            IncludeFaceGroups = false
        });

        int triCount = buf.TriangleCount;
        var verts = new Vector3[triCount * 3];
        var norms = new Vector3[triCount * 3];
        Vector2[]? uvs = buf.UVs != null ? new Vector2[triCount * 3] : null;

        int k = 0;
        for (int t = 0; t < triCount; t++)
        {
            int idx0 = buf.Indices[t * 3];
            int idx1 = buf.Indices[t * 3 + 1];
            int idx2 = buf.Indices[t * 3 + 2];
            int i0 = idx0 * 3, i1 = idx1 * 3, i2 = idx2 * 3;

            var p0 = new Vector3(buf.Positions[i0], buf.Positions[i0 + 2], -buf.Positions[i0 + 1]);
            var p1 = new Vector3(buf.Positions[i1], buf.Positions[i1 + 2], -buf.Positions[i1 + 1]);
            var p2 = new Vector3(buf.Positions[i2], buf.Positions[i2 + 2], -buf.Positions[i2 + 1]);

            var n = (p2 - p0).Cross(p1 - p0);
            if (n.LengthSquared() < 1e-12f) continue;
            n = n.Normalized();

            verts[k] = p0; norms[k] = n;
            verts[k + 1] = p1; norms[k + 1] = n;
            verts[k + 2] = p2; norms[k + 2] = n;

            if (uvs != null && buf.UVs != null)
            {
                uvs[k] = new Vector2(buf.UVs[idx0 * 2], buf.UVs[idx0 * 2 + 1]);
                uvs[k + 1] = new Vector2(buf.UVs[idx1 * 2], buf.UVs[idx1 * 2 + 1]);
                uvs[k + 2] = new Vector2(buf.UVs[idx2 * 2], buf.UVs[idx2 * 2 + 1]);
            }
            k += 3;
        }

        if (k == 0) return mesh;
        if (k < verts.Length)
        {
            Array.Resize(ref verts, k);
            Array.Resize(ref norms, k);
            if (uvs != null) Array.Resize(ref uvs, k);
        }

        var arrays = new global::Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = verts;
        arrays[(int)Mesh.ArrayType.Normal] = norms;
        if (uvs != null) arrays[(int)Mesh.ArrayType.TexUV] = uvs;
        Put(mesh, arrays);
        return mesh;
    }

    public static ImageTexture CreateAoTexture(BakedMeshPackage pkg)
    {
        var img = Image.CreateFromData(pkg.Width, pkg.Height, useMipmaps: false, Image.Format.Rgba8, pkg.AoRgba8);
        return ImageTexture.CreateFromImage(img);
    }

    /// <summary>Builds a simple wooden medieval catapult (returns root + pivoting arm node).</summary>
    public static (Node3D Root, Node3D ArmPivot) BuildCatapult()
    {
        var root = new Node3D { Name = "Catapult" };
        var wood = new StandardMaterial3D { AlbedoColor = new Color(0.42f, 0.27f, 0.14f), Roughness = 0.85f };
        var darkWood = new StandardMaterial3D { AlbedoColor = new Color(0.28f, 0.18f, 0.09f), Roughness = 0.90f };
        var iron = new StandardMaterial3D { AlbedoColor = new Color(0.25f, 0.27f, 0.30f), Metallic = 0.7f, Roughness = 0.45f };

        void Box(Node3D parent, Vector3 size, Vector3 pos, Material mat, Vector3 rot = default)
        {
            var m = new MeshInstance3D { Mesh = new BoxMesh { Size = size }, MaterialOverride = mat, Position = pos, Rotation = rot };
            parent.AddChild(m);
        }

        // Base runners & crossbeams
        Box(root, new(0.32f, 0.32f, 3.2f), new(-0.95f, 0.35f, 0), wood);
        Box(root, new(0.32f, 0.32f, 3.2f), new(0.95f, 0.35f, 0), wood);
        Box(root, new(2.3f, 0.26f, 0.36f), new(0, 0.35f, -1.25f), darkWood);
        Box(root, new(2.3f, 0.26f, 0.36f), new(0, 0.35f, 1.25f), darkWood);
        Box(root, new(2.2f, 0.20f, 0.28f), new(0, 0.35f, 0), darkWood);

        // Uprights & crossbar (pointing toward -Z / south / wall -> positive Z in Godot is south!)
        foreach (float sx in new[] { -0.95f, 0.95f })
        {
            Box(root, new(0.28f, 2.2f, 0.30f), new(sx, 1.45f, -0.15f), wood);
            Box(root, new(0.22f, 1.9f, 0.22f), new(sx, 1.1f, 0.65f), darkWood, new(-0.55f, 0, 0));
            // Wheels
            var wheel = new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.42f, BottomRadius = 0.42f, Height = 0.22f, RadialSegments = 12 },
                MaterialOverride = darkWood,
                Rotation = new(0, 0, Mathf.Pi * 0.5f),
                Position = new(sx * 1.18f, 0.42f, -0.95f)
            };
            root.AddChild(wheel);
            var wheel2 = (MeshInstance3D)wheel.Duplicate();
            wheel2.Position = new(sx * 1.18f, 0.42f, 0.95f);
            root.AddChild(wheel2);
        }
        Box(root, new(2.4f, 0.28f, 0.28f), new(0, 2.35f, -0.15f), iron);

        // Pivoting throwing arm
        var pivot = new Node3D { Name = "ArmPivot", Position = new(0, 1.75f, -0.15f) };
        root.AddChild(pivot);
        Box(pivot, new(0.24f, 0.24f, 3.6f), new(0, 0.0f, -0.75f), wood);
        // Throwing spoon cup at back end (-Z)
        Box(pivot, new(0.75f, 0.14f, 0.75f), new(0, 0.14f, -2.35f), darkWood);
        // Iron counterweight at front end (+Z)
        Box(pivot, new(0.78f, 0.78f, 0.65f), new(0, -0.35f, 0.95f), iron);

        return (root, pivot);
    }

    public static Node3D BuildBanner(Vector3 at, Color clothColor)
    {
        var root = new Node3D { Position = at };
        var pole = new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.05f, BottomRadius = 0.06f, Height = 3.2f, RadialSegments = 8 },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.32f, 0.22f, 0.12f), Roughness = 0.85f },
            Position = new(0, 1.6f, 0)
        };
        var flag = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new(1.35f, 0.78f, 0.05f) },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = clothColor, Roughness = 0.92f },
            Position = new(0.68f, 2.75f, 0)
        };
        var trim = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new(0.28f, 0.78f, 0.06f) },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.92f, 0.76f, 0.28f), Metallic = 0.45f, Roughness = 0.5f },
            Position = new(1.22f, 2.75f, 0)
        };
        root.AddChild(pole);
        root.AddChild(flag);
        root.AddChild(trim);
        return root;
    }
}
