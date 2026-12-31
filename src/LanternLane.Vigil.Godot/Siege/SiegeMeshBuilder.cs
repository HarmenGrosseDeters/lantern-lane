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
        const int n = SiegeTerrain.Nodes;
        var verts = new Vector3[n * n];
        var norms = new Vector3[n * n];
        var cols = new Color[n * n];

        Color grassLow = new(0.20f, 0.32f, 0.14f);
        Color grassHigh = new(0.28f, 0.39f, 0.18f);
        Color moss = new(0.16f, 0.26f, 0.13f);
        Color road = new(0.46f, 0.36f, 0.24f);
        Color dirt = new(0.39f, 0.26f, 0.16f);
        Color sand = new(0.48f, 0.42f, 0.30f);
        Color rock = new(0.35f, 0.33f, 0.31f);
        Color mud = new(0.20f, 0.16f, 0.12f);
        Color rubbleCol = new(0.50f, 0.47f, 0.42f);
        Color plateauCol = new(0.29f, 0.33f, 0.20f);

        for (int iy = 0; iy < n; iy++)
        {
            double y = SiegeTerrain.NodeCoord(iy);
            for (int ix = 0; ix < n; ix++)
            {
                double x = SiegeTerrain.NodeCoord(ix);
                double h = terrain.Effective(ix, iy);
                int idx = iy * n + ix;
                verts[idx] = ToGodot(new Vector3d(x, y, h));

                double hx0 = terrain.Effective(Math.Max(0, ix - 1), iy);
                double hx1 = terrain.Effective(Math.Min(n - 1, ix + 1), iy);
                double hy0 = terrain.Effective(ix, Math.Max(0, iy - 1));
                double hy1 = terrain.Effective(ix, Math.Min(n - 1, iy + 1));
                var coreN = new Vector3d(-(hx1 - hx0) / (2.0 * SiegeTerrain.CellSize), -(hy1 - hy0) / (2.0 * SiegeTerrain.CellSize), 1.0).Normalized;
                norms[idx] = new Vector3((float)coreN.x, (float)coreN.z, (float)-coreN.y);

                double slope = 1.0 - coreN.z;
                double dug = Math.Max(0.0, terrain.BaseGround[ix, iy] - terrain.Ground[ix, iy]);
                double rub = terrain.Rubble[ix, iy];
                double depth = water.SampleDepth(x, y);
                float wet = (float)Math.Clamp(depth / 0.24, 0.0, 1.0);

                // Subtle alpine meadow variation across the 512x512 m bowl
                float macro = (float)(0.5 + 0.5 * Math.Sin(x * 0.055 + y * 0.048));
                double r = Math.Sqrt(x * x + y * y);
                Color snow = new(0.84f, 0.88f, 0.94f);
                Color c = grassLow.Lerp(grassHigh, (float)Math.Clamp((h - 2.0) / 22.0, 0.0, 1.0));
                c = c.Lerp(moss, macro * 0.25f);

                // Cobble/stone terrace shading for concentric rings
                if (r < terrain.ActiveOuterRadius + 4.0 && !terrain.InReservoir(x, y))
                    c = c.Lerp(plateauCol, 0.52f);

                // 4 cardinal dirt approach roads radiating from the siege camps to the gates
                double nearAxis = Math.Min(Math.Abs(x), Math.Abs(y));
                if (nearAxis < (terrain.Mode == SiegeMode.Toybox ? 7.5 : 11.5) && r < (terrain.Mode == SiegeMode.Toybox ? 105.0 : 210.0) && !terrain.InReservoir(x, y))
                {
                    double roadW = terrain.Mode == SiegeMode.Toybox ? 7.5 : 11.5;
                    float rw = (float)Math.Clamp(1.0 - nearAxis / roadW, 0.0, 1.0);
                    c = c.Lerp(road, rw * rw * 0.78f);
                }

                // Sandy/pebbly circular moat rim
                double moatMid = 0.5 * (terrain.ActiveMoatInnerR + terrain.ActiveMoatOuterR);
                if (r > terrain.ActiveMoatInnerR - 6.0 && r < terrain.ActiveMoatOuterR + 8.0 && !terrain.InReservoir(x, y))
                {
                    float sw = (float)Math.Clamp(1.0 - Math.Abs(r - moatMid) / 14.0, 0.0, 1.0);
                    c = c.Lerp(sand, sw * 0.55f);
                }

                if (slope > 0.14)
                    c = c.Lerp(rock, (float)Math.Clamp((slope - 0.14) / 0.30, 0.0, 0.92));
                if (h > 25.0 && r > (terrain.Mode == SiegeMode.Toybox ? 110.0 : 170.0))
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

        const int cN = SiegeTerrain.Cells;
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
        const int cells = SiegeWater.Cells;
        const int nodes = SiegeTerrain.Nodes;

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
            double x = SiegeTerrain.NodeCoord(vx);
            double y = SiegeTerrain.NodeCoord(vy);
            verts.Add(ToGodot(new Vector3d(x, y, surfGrid[vx, vy])));
            // Smooth slope-aware water normal for waterfalls down the dam
            double hx0 = surfGrid[Math.Max(0, vx - 1), vy];
            double hx1 = surfGrid[Math.Min(nodes - 1, vx + 1), vy];
            double hy0 = surfGrid[vx, Math.Max(0, vy - 1)];
            double hy1 = surfGrid[vx, Math.Min(nodes - 1, vy + 1)];
            var wn = new Vector3d(-(hx1 - hx0) / (2.0 * SiegeTerrain.CellSize), -(hy1 - hy0) / (2.0 * SiegeTerrain.CellSize), 1.0).Normalized;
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

    public static ArrayMesh BuildStoneMesh(DMesh3 solid, bool isTower = false)
    {
        var mesh = new ArrayMesh();
        if (solid.TriangleCount == 0) return mesh;

        var verts = new Vector3[solid.TriangleCount * 3];
        var norms = new Vector3[solid.TriangleCount * 3];
        var cols = new Color[solid.TriangleCount * 3];

        Color oldWall = isTower ? new Color(0.42f, 0.39f, 0.35f) : new Color(0.48f, 0.45f, 0.39f);
        Color freshBreak = new Color(0.86f, 0.77f, 0.60f);
        Color timberPatch = new Color(0.38f, 0.26f, 0.16f);
        Color basaltPatch = new Color(0.18f, 0.20f, 0.26f);

        int k = 0;
        Vector3d a = Vector3d.Zero, b = Vector3d.Zero, c = Vector3d.Zero;
        foreach (int t in solid.TriangleIndices())
        {
            solid.GetTriVertices(t, ref a, ref b, ref c);
            var n = (b - a).Cross(c - a);
            if (n.Length < 1e-12) continue;
            n.Normalize();
            var gn = new Vector3((float)n.x, (float)n.z, (float)-n.y);
            int grp = solid.HasTriangleGroups ? solid.GetTriangleGroup(t) : WallBlock.GroupOldStone;
            Color col = grp switch
            {
                WallBlock.GroupFreshBreak => new Color(freshBreak, 1.00f),
                WallBlock.GroupRepairBasalt => new Color(basaltPatch, 0.65f),
                WallBlock.GroupRepairTimber => new Color(timberPatch, 0.35f),
                _ => new Color(oldWall, 0.00f)
            };

            // Godot CW winding: (a, c, b) for Z-up CCW outward normal
            verts[k] = ToGodot(a); norms[k] = gn; cols[k] = col; k++;
            verts[k] = ToGodot(c); norms[k] = gn; cols[k] = col; k++;
            verts[k] = ToGodot(b); norms[k] = gn; cols[k] = col; k++;
        }

        if (k == 0) return mesh;
        if (k < verts.Length)
        {
            Array.Resize(ref verts, k);
            Array.Resize(ref norms, k);
            Array.Resize(ref cols, k);
        }

        var arrays = new global::Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = verts;
        arrays[(int)Mesh.ArrayType.Normal] = norms;
        arrays[(int)Mesh.ArrayType.Color] = cols;
        Put(mesh, arrays);
        return mesh;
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
