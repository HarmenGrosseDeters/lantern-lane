using Godot;
using g3;
using LanternLane.Vigil.Core.AlpineSiege;
using LanternLane.Vigil.Core.Siege;
using LanternLane.Vigil.Godot.Siege;

namespace LanternLane.Vigil.Godot.AlpineSiege;

/// <summary>
/// Builds rich 200 m vertical amphitheater meshes reusing geometry3Sharp-backed SiegeMeshBuilder
/// and SiegeArchitecture assets (PolygonRoofGenerator roofs + baked AO, crisp flat normals).
/// </summary>
public static class AlpineMeshBuilder
{
    public static Vector3 ToGodot(Vector3d v) => new((float)v.x, (float)v.z, -(float)v.y);

    public static Vector3 ToGodot(Vector2d xy, double z) => new((float)xy.x, (float)z, -(float)xy.y);

    public static void BuildTerrainMesh(AlpineTerrain terrain, AlpineFluids fluids, ArrayMesh mesh)
    {
        mesh.ClearSurfaces();
        int n = AlpineTerrain.Nodes;
        var verts = new Vector3[n * n];
        var norms = new Vector3[n * n];
        var cols = new Color[n * n];

        for (int iy = 0; iy < n; iy++)
        {
            double y = AlpineTerrain.NodeCoord(iy);
            for (int ix = 0; ix < n; ix++)
            {
                double x = AlpineTerrain.NodeCoord(ix);
                double z = terrain.Effective(ix, iy);
                int idx = iy * n + ix;
                verts[idx] = new Vector3((float)x, (float)z, -(float)y);

                double hx0 = terrain.Effective(Math.Max(0, ix - 1), iy);
                double hx1 = terrain.Effective(Math.Min(n - 1, ix + 1), iy);
                double hy0 = terrain.Effective(ix, Math.Max(0, iy - 1));
                double hy1 = terrain.Effective(ix, Math.Min(n - 1, iy + 1));
                double stepX = (ix == 0 || ix == n - 1) ? AlpineTerrain.CellSize : AlpineTerrain.CellSize * 2.0;
                double stepY = (iy == 0 || iy == n - 1) ? AlpineTerrain.CellSize : AlpineTerrain.CellSize * 2.0;
                var gn = new Vector3(-(float)((hx1 - hx0) / stepX), 1.0f, (float)((hy1 - hy0) / stepY)).Normalized();
                norms[idx] = gn;

                float slope = 1.0f - Math.Clamp(gn.Y, 0.0f, 1.0f);
                Color col = AlpineElevationColor(z, slope, terrain.RoadMask[ix, iy], terrain.Rubble[ix, iy]);

                int cx = Math.Clamp(ix, 0, AlpineFluids.GridSize - 1);
                int cy = Math.Clamp(iy, 0, AlpineFluids.GridSize - 1);
                double ice = fluids.IceTimer[cx, cy];
                if (ice > 0.1)
                {
                    float iceT = (float)Math.Clamp(ice / 8.0, 0.25, 0.78);
                    col = col.Lerp(new Color(0.62f, 0.86f, 0.98f), iceT);
                }

                float wet = (float)Math.Clamp(fluids.WaterDepth[cx, cy] * 0.9 + (ice > 0.1 ? 0.5 : 0.0), 0.0, 1.0);
                col.A = wet;
                cols[idx] = col;
            }
        }

        int cells = n - 1;
        var indices = new int[cells * cells * 6];
        int p = 0;
        for (int iy = 0; iy < cells; iy++)
        {
            for (int ix = 0; ix < cells; ix++)
            {
                int a = iy * n + ix;
                int b = a + 1;
                int c = a + n;
                int d = c + 1;
                // (x,y,z)->(x,z,-y) flips handedness; CW viewed from +Y above is (a, d, b) and (a, c, d)
                indices[p++] = a; indices[p++] = d; indices[p++] = b;
                indices[p++] = a; indices[p++] = c; indices[p++] = d;
            }
        }

        var arrays = new global::Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = verts;
        arrays[(int)Mesh.ArrayType.Normal] = norms;
        arrays[(int)Mesh.ArrayType.Color] = cols;
        arrays[(int)Mesh.ArrayType.Index] = indices;
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
    }

    private static Color AlpineElevationColor(double z, float slope, bool isRoad, double rubble)
    {
        Color col;
        if (z < -6.0) col = new Color(0.16f, 0.18f, 0.20f);           // Deep chasm slate
        else if (z < 24.0) col = new Color(0.24f, 0.34f, 0.21f);      // Spruce valley floor
        else if (z < 46.0) col = new Color(0.32f, 0.38f, 0.25f);      // Terrace 1 meadow
        else if (z < 118.0) col = new Color(0.42f, 0.41f, 0.39f);     // Alpine granite
        else if (z < 166.0) col = new Color(0.50f, 0.49f, 0.47f);     // High scree & bastion rock
        else if (z < 186.0) col = new Color(0.66f, 0.70f, 0.74f);     // Frost line
        else col = new Color(0.90f, 0.94f, 0.98f);                    // Snow & glacial peaks

        // Steep cliff faces show dramatic warm-cool granite rock strata
        if (slope > 0.22f)
        {
            float st = Math.Clamp((slope - 0.22f) / 0.35f, 0.0f, 1.0f);
            Color rock = z > 170.0 ? new Color(0.56f, 0.62f, 0.68f) : new Color(0.35f, 0.34f, 0.33f);
            col = col.Lerp(rock, st * 0.85f);
        }

        if (isRoad)
            col = col.Lerp(new Color(0.52f, 0.44f, 0.34f), 0.72f);

        if (rubble > 0.15)
            col = col.Lerp(new Color(0.48f, 0.44f, 0.39f), (float)Math.Clamp(rubble * 0.45, 0.0, 0.85));

        return col;
    }

    public static void BuildWaterMesh(AlpineTerrain terrain, AlpineFluids fluids, ArrayMesh mesh)
    {
        mesh.ClearSurfaces();
        int g = AlpineFluids.GridSize;
        var verts = new List<Vector3>(2048);
        var norms = new List<Vector3>(2048);
        var cols = new List<Color>(2048);

        for (int iy = 0; iy < g; iy++)
        {
            double y0 = -AlpineTerrain.HalfExtent + iy * AlpineTerrain.CellSize;
            double y1 = y0 + AlpineTerrain.CellSize;
            for (int ix = 0; ix < g; ix++)
            {
                double d = fluids.WaterDepth[ix, iy];
                if (d < 0.05) continue;

                double x0 = -AlpineTerrain.HalfExtent + ix * AlpineTerrain.CellSize;
                double x1 = x0 + AlpineTerrain.CellSize;
                double z00 = terrain.Effective(ix, iy) + d;
                double z10 = terrain.Effective(ix + 1, iy) + d;
                double z01 = terrain.Effective(ix, iy + 1) + d;
                double z11 = terrain.Effective(ix + 1, iy + 1) + d;

                float depthNorm = (float)Math.Clamp(d / 4.5, 0.0, 1.0);
                double spd = Math.Sqrt(fluids.VelX[ix, iy] * fluids.VelX[ix, iy] + fluids.VelY[ix, iy] * fluids.VelY[ix, iy]);
                float spdNorm = (float)Math.Clamp(spd / 16.0, 0.0, 1.0);
                float burn = fluids.OilOnWaterfallEnabled && fluids.FireTimer[ix, iy] > 0.1 ? 1.0f : 0.0f;
                var c = burn > 0.5f
                    ? new Color(1.0f, 0.45f, 0.08f, 1.0f)
                    : new Color(depthNorm, spdNorm, 0.0f, 1.0f);

                var p00 = new Vector3((float)x0, (float)z00, -(float)y0);
                var p10 = new Vector3((float)x1, (float)z10, -(float)y0);
                var p01 = new Vector3((float)x0, (float)z01, -(float)y1);
                var p11 = new Vector3((float)x1, (float)z11, -(float)y1);
                var n = (p11 - p00).Cross(p10 - p00);
                n = n.LengthSquared() > 1e-6f ? n.Normalized() : Vector3.Up;

                verts.Add(p00); verts.Add(p11); verts.Add(p10);
                verts.Add(p00); verts.Add(p01); verts.Add(p11);
                for (int k = 0; k < 6; k++) { norms.Add(n); cols.Add(c); }
            }
        }

        if (verts.Count == 0) return;
        var arrays = new global::Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = verts.ToArray();
        arrays[(int)Mesh.ArrayType.Normal] = norms.ToArray();
        arrays[(int)Mesh.ArrayType.Color] = cols.ToArray();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
    }

    public static void BuildPitchFireMesh(AlpineTerrain terrain, AlpineFluids fluids, ArrayMesh mesh)
    {
        mesh.ClearSurfaces();
        int g = AlpineFluids.GridSize;
        var verts = new List<Vector3>(1024);
        var norms = new List<Vector3>(1024);
        var cols = new List<Color>(1024);

        for (int iy = 0; iy < g; iy++)
        {
            double y0 = -AlpineTerrain.HalfExtent + iy * AlpineTerrain.CellSize;
            double y1 = y0 + AlpineTerrain.CellSize;
            for (int ix = 0; ix < g; ix++)
            {
                double dp = fluids.PitchDepth[ix, iy];
                double ft = fluids.FireTimer[ix, iy];
                if (dp < 0.04 && ft < 0.1) continue;

                double x0 = -AlpineTerrain.HalfExtent + ix * AlpineTerrain.CellSize;
                double x1 = x0 + AlpineTerrain.CellSize;
                double lift = Math.Max(0.28, dp * 0.55);
                double z00 = terrain.Effective(ix, iy) + lift;
                double z10 = terrain.Effective(ix + 1, iy) + lift;
                double z01 = terrain.Effective(ix, iy + 1) + lift;
                double z11 = terrain.Effective(ix + 1, iy + 1) + lift;

                bool burning = ft > 0.1;
                var c = burning
                    ? new Color(1.0f, 0.42f + (float)Math.Min(0.35, ft * 0.03), 0.08f, 0.92f)
                    : new Color(0.08f, 0.07f, 0.07f, 0.88f);

                var p00 = new Vector3((float)x0, (float)z00, -(float)y0);
                var p10 = new Vector3((float)x1, (float)z10, -(float)y0);
                var p01 = new Vector3((float)x0, (float)z01, -(float)y1);
                var p11 = new Vector3((float)x1, (float)z11, -(float)y1);
                var n = Vector3.Up;

                verts.Add(p00); verts.Add(p11); verts.Add(p10);
                verts.Add(p00); verts.Add(p01); verts.Add(p11);
                for (int k = 0; k < 6; k++) { norms.Add(n); cols.Add(c); }
            }
        }

        if (verts.Count == 0) return;
        var arrays = new global::Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = verts.ToArray();
        arrays[(int)Mesh.ArrayType.Normal] = norms.ToArray();
        arrays[(int)Mesh.ArrayType.Color] = cols.ToArray();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
    }

    public static Node3D BuildHighAlpineKeep(AlpineTerrain terrain)
    {
        var root = new Node3D { Name = "AlpineKeep" };
        Vector3 basePos = ToGodot(terrain.KeepPos);
        root.Position = basePos;

        var wallMat = new StandardMaterial3D { AlbedoColor = new Color(0.68f, 0.66f, 0.62f), Roughness = 0.86f };
        var body = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(34f, 34f, 28f) },
            MaterialOverride = wallMat,
            Position = new Vector3(0f, 17f, 0f)
        };
        root.AddChild(body);

        // Reuse geometry3Sharp PolygonRoofGenerator + baked AO Keep roof!
        var keepRoofPkg = SiegeArchitecture.GetKeepRoofPackage();
        var roofMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.18f, 0.25f, 0.36f),
            Roughness = 0.72f
        };
        if (keepRoofPkg.BakeOk && keepRoofPkg.HasUvs)
        {
            roofMat.AOEnabled = true;
            roofMat.AOTexture = SiegeMeshBuilder.CreateAoTexture(keepRoofPkg);
            roofMat.AOLightAffect = 0.85f;
        }
        var roofInst = new MeshInstance3D
        {
            Mesh = SiegeMeshBuilder.BuildTexturedMesh(keepRoofPkg.Mesh, keepRoofPkg.HasUvs),
            MaterialOverride = roofMat,
            Position = new Vector3(0f, 34f, 0f),
            Scale = new Vector3(1.15f, 1.15f, 1.15f)
        };
        root.AddChild(roofInst);

        // Corner keep spires with baked octagonal tower caps
        var capPkg = SiegeArchitecture.GetTowerRoofCapPackage();
        var capMat = new StandardMaterial3D { AlbedoColor = new Color(0.20f, 0.27f, 0.38f), Roughness = 0.74f };
        if (capPkg.BakeOk && capPkg.HasUvs)
        {
            capMat.AOEnabled = true;
            capMat.AOTexture = SiegeMeshBuilder.CreateAoTexture(capPkg);
            capMat.AOLightAffect = 0.85f;
        }
        var capMesh = SiegeMeshBuilder.BuildTexturedMesh(capPkg.Mesh, capPkg.HasUvs);

        Vector3[] offsets = { new(-18, 0, -15), new(18, 0, -15), new(-18, 0, 15), new(18, 0, 15) };
        foreach (var off in offsets)
        {
            root.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 4.5f, BottomRadius = 5.4f, Height = 39f, RadialSegments = 8 },
                MaterialOverride = wallMat,
                Position = off + new Vector3(0f, 19.5f, 0f)
            });
            root.AddChild(new MeshInstance3D
            {
                Mesh = capMesh,
                MaterialOverride = capMat,
                Position = off + new Vector3(0f, 39f, 0f),
                Scale = new Vector3(1.22f, 1.22f, 1.22f)
            });
        }

        // Tall fortress banner
        var pole = new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.3f, BottomRadius = 0.35f, Height = 16f },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.24f, 0.20f, 0.16f) },
            Position = new Vector3(0f, 52f, 0f)
        };
        root.AddChild(pole);
        root.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(9.5f, 5.2f, 0.4f) },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.18f, 0.48f, 0.88f) },
            Position = new Vector3(5.0f, 57.5f, 0f)
        });

        return root;
    }

    public static (Node3D Root, List<MeshInstance3D> BreachSegments) BuildAlpineDamWall(AlpineTerrain terrain)
    {
        var root = new Node3D { Name = "GlacialDam" };
        var breachSegments = new List<MeshInstance3D>();
        var mat = new StandardMaterial3D { AlbedoColor = new Color(0.46f, 0.47f, 0.50f), Roughness = 0.88f };
        // Massive curved concrete/ashlar alpine dam wall holding the 194 m glacial lake
        for (int i = -5; i <= 5; i++)
        {
            double x = i * 20.0;
            double y = 224.0 - 0.0005 * x * x;
            var seg = new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(22f, 32f, 10f) },
                MaterialOverride = mat,
                Position = ToGodot(new Vector2d(x, y), AlpineTerrain.DamCrestZ - 14.0),
                Rotation = new Vector3(0f, (float)(-0.001 * x), 0f)
            };
            root.AddChild(seg);
            if (Math.Abs(i) <= 1)
                breachSegments.Add(seg);
        }
        return (root, breachSegments);
    }

    public static Node3D BuildTerracedVillage(AlpineTerrain terrain)
    {
        var root = new Node3D { Name = "AlpineHouses" };
        var archetypes = SiegeArchitecture.GetHouseArchetypes();
        var bodyMat = new StandardMaterial3D { AlbedoColor = new Color(0.76f, 0.72f, 0.64f), Roughness = 0.86f };
        var roofMat = new StandardMaterial3D { AlbedoColor = new Color(0.50f, 0.24f, 0.18f), Roughness = 0.76f };

        (double x, double y, double z, float yaw, int v)[] spots =
        {
            (-32, -74, AlpineTerrain.Tier1Z, 0.2f, 0),
            ( 32, -74, AlpineTerrain.Tier1Z, -0.3f, 1),
            (-16, -68, AlpineTerrain.Tier1Z, 0.0f, 2),
            ( 18, -68, AlpineTerrain.Tier1Z, 0.1f, 3),
            (-42,  40, AlpineTerrain.Tier2Z, 0.4f, 3),
            ( 42,  40, AlpineTerrain.Tier2Z, -0.4f, 1),
            (-26,  66, AlpineTerrain.Tier2Z, 0.2f, 0),
            ( 26,  66, AlpineTerrain.Tier2Z, -0.2f, 2),
            (-32, 164, AlpineTerrain.Tier3Z, 0.1f, 0),
            ( 32, 164, AlpineTerrain.Tier3Z, -0.1f, 1)
        };

        foreach (var (x, y, z, yaw, v) in spots)
        {
            var arch = archetypes[v % archetypes.Count];
            var house = new Node3D
            {
                Position = ToGodot(new Vector2d(x, y), z),
                Rotation = new Vector3(0f, yaw, 0f),
                Scale = new Vector3(0.9f, 0.9f, 0.9f)
            };
            house.AddChild(new MeshInstance3D { Mesh = SiegeMeshBuilder.BuildTexturedMesh(arch.Body.Mesh, arch.Body.HasUvs), MaterialOverride = bodyMat });
            house.AddChild(new MeshInstance3D { Mesh = SiegeMeshBuilder.BuildTexturedMesh(arch.Roof.Mesh, arch.Roof.HasUvs), MaterialOverride = roofMat, Position = new Vector3(0f, (float)arch.WallHeight, 0f) });
            root.AddChild(house);
        }
        return root;
    }

    public static Node3D BuildPines(AlpineTerrain terrain)
    {
        var root = new Node3D { Name = "AlpinePines" };
        var trunkMat = new StandardMaterial3D { AlbedoColor = new Color(0.28f, 0.20f, 0.14f), Roughness = 0.95f };
        var foliageMat = new StandardMaterial3D { AlbedoColor = new Color(0.14f, 0.27f, 0.17f), Roughness = 0.92f };
        var trunkMesh = new CylinderMesh { TopRadius = 0.5f, BottomRadius = 0.8f, Height = 5f, RadialSegments = 6 };
        var coneMesh = new CylinderMesh { TopRadius = 0.15f, BottomRadius = 4.2f, Height = 12f, RadialSegments = 7 };

        var rng = new Random((int)terrain.Seed + 901);
        for (int i = 0; i < 85; i++)
        {
            double x = (rng.NextDouble() * 2.0 - 1.0) * 265.0;
            double y = -280.0 + rng.NextDouble() * 440.0;
            if (Math.Abs(x) < 115.0 && y > -185.0 && y < 195.0) continue;
            if (terrain.IsOnRoad(x, y)) continue;
            double z = terrain.SampleHeight(x, y);
            if (z < -4.0 || z > 152.0) continue;

            var tree = new Node3D { Position = ToGodot(new Vector2d(x, y), z) };
            float sc = 0.8f + (float)rng.NextDouble() * 0.7f;
            tree.Scale = new Vector3(sc, sc, sc);
            tree.AddChild(new MeshInstance3D { Mesh = trunkMesh, MaterialOverride = trunkMat, Position = new Vector3(0f, 2.5f, 0f) });
            tree.AddChild(new MeshInstance3D { Mesh = coneMesh, MaterialOverride = foliageMat, Position = new Vector3(0f, 9.5f, 0f) });
            root.AddChild(tree);
        }
        return root;
    }

    public static Node3D BuildTrapRig(AlpineTrapAnchor anchor, Color color, Vector3 size)
    {
        var root = new Node3D { Position = ToGodot(anchor.Position) };
        var mat = new StandardMaterial3D { AlbedoColor = color, Roughness = 0.80f };
        root.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = size }, MaterialOverride = mat, Position = new Vector3(0f, size.Y * 0.5f, 0f) });
        return root;
    }

    public static (Node3D Pivot, MeshInstance3D Deck) BuildCollapsibleBridge(AlpineBridgeSpec spec)
    {
        // Pivot sits at north abutment so dropping hinges cleanly downward into the 44 m chasm!
        var pivot = new Node3D { Position = ToGodot(new Vector2d(spec.CenterX, spec.NorthY), spec.DeckZ) };
        float len = (float)(spec.NorthY - spec.SouthY);
        var deck = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3((float)spec.HalfWidth * 2.0f, 2.2f, len) },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.46f, 0.34f, 0.22f), Roughness = 0.88f },
            Position = new Vector3(0f, -1.1f, len * 0.5f)
        };
        pivot.AddChild(deck);
        return (pivot, deck);
    }
}
