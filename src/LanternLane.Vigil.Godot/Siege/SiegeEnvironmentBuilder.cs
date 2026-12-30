using Godot;
using g3;
using LanternLane.Vigil.Core.Siege;

namespace LanternLane.Vigil.Godot.Siege;

/// <summary>
/// Builds surrounding alpine mountains, the medieval Keep (Burgfried) and courtyard,
/// dynamic tower parapet roofs, cliff-wing palisades, and MultiMesh pine forest &amp; boulders.
/// </summary>
public sealed class SiegeEnvironmentBuilder
{
    public sealed class KeepRig
    {
        public required Node3D Root;
        public required Node3D Banner;
        public required OmniLight3D BrazierLeft;
        public required OmniLight3D BrazierRight;
        public required Node3D CatapultMount;
    }

    public sealed class ScenerySet
    {
        public required Node3D Root;
        public required MultiMeshInstance3D Trunks;
        public required MultiMeshInstance3D FoliageLow;
        public required MultiMeshInstance3D FoliageMid;
        public required MultiMeshInstance3D FoliageTop;
        public required MultiMeshInstance3D Boulders;
        public required List<(Vector2d Pos, double BaseZ, double Scale, double Yaw)> Trees;
        public required List<(Vector2d Pos, double BaseZ, double Scale, double Yaw)> Rocks;
    }

    private static readonly global::Godot.Collections.Array<global::Godot.Collections.Array> NoShapes = [];
    private static readonly global::Godot.Collections.Dictionary NoDistances = [];

    /// <summary>
    /// Seamless outer mountain skirt from +/-24 m out to +/-96 m stitched to the exact perimeter
    /// node heights of SiegeTerrain so the playable valley never floats in a void.
    /// </summary>
    public static MeshInstance3D BuildSurroundingMountains(SiegeTerrain terrain, Material terrainMat)
    {
        const int res = 72;
        const double outerHalf = 96.0;
        const double innerHalf = SiegeTerrain.HalfExtent;

        var verts = new List<Vector3>(res * res * 2);
        var norms = new List<Vector3>(res * res * 2);
        var cols = new List<Color>(res * res * 2);
        var indices = new List<int>(res * res * 6);

        double SampleEdgeZ(double x, double y)
        {
            double cx = Math.Clamp(x, -innerHalf, innerHalf);
            double cy = Math.Clamp(y, -innerHalf, innerHalf);
            return terrain.SampleHeight(cx, cy);
        }

        double SampleOuterZ(double x, double y)
        {
            double dx = Math.Max(0.0, Math.Abs(x) - innerHalf);
            double dy = Math.Max(0.0, Math.Abs(y) - innerHalf);
            double dist = Math.Sqrt(dx * dx + dy * dy);
            if (dist < 1e-4) return SampleEdgeZ(x, y);

            double edgeH = SampleEdgeZ(x, y);
            double blend = Math.Clamp(dist / 24.0, 0.0, 1.0);
            blend = blend * blend * (3.0 - 2.0 * blend);

            // Tall misty alpine peaks north/west/east, gentler open valley south
            double southOpen = y < -innerHalf ? Math.Clamp(1.0 - Math.Abs(x) / 38.0, 0.0, 0.85) : 0.0;
            double northBias = y > 0 ? 1.25 : 0.82;
            double ridge = Math.Clamp(dist / 62.0, 0.0, 1.0);
            double waves = 0.55 * Math.Sin(x * 0.065 + 1.1) * Math.Cos(y * 0.055 - 0.7)
                         + 0.30 * Math.Sin(x * 0.14 - y * 0.11 + 0.4)
                         + 0.15 * Math.Cos(x * 0.25 + y * 0.22);
            double mountainBase = Math.Max(edgeH, 3.0);
            double mountainH = mountainBase + ridge * (22.0 * northBias + 11.0 * waves) * (1.0 - southOpen * 0.78);
            if (southOpen > 0.2)
                mountainH = Math.Min(mountainH, 2.0 + dist * 0.08 + 2.2 * Math.Abs(waves));
            return edgeH * (1.0 - blend) + Math.Max(0.4, mountainH) * blend - 0.06;
        }

        Color grassLow = new(0.18f, 0.29f, 0.14f);
        Color pineSlope = new(0.15f, 0.24f, 0.14f);
        Color alpineRock = new(0.32f, 0.31f, 0.32f);
        Color snow = new(0.76f, 0.80f, 0.86f);

        var gridIdx = new int[res + 1, res + 1];
        for (int iy = 0; iy <= res; iy++)
            for (int ix = 0; ix <= res; ix++)
                gridIdx[ix, iy] = -1;

        double step = (outerHalf * 2.0) / res;
        bool InsidePlayable(double x, double y) =>
            Math.Abs(x) < innerHalf - 0.25 && Math.Abs(y) < innerHalf - 0.25;

        int Ensure(int ix, int iy)
        {
            if (gridIdx[ix, iy] >= 0) return gridIdx[ix, iy];
            double x = -outerHalf + ix * step;
            double y = -outerHalf + iy * step;
            double z = SampleOuterZ(x, y);
            verts.Add(SiegeMeshBuilder.ToGodot(new Vector3d(x, y, z)));

            double hx0 = SampleOuterZ(x - 1.5, y);
            double hx1 = SampleOuterZ(x + 1.5, y);
            double hy0 = SampleOuterZ(x, y - 1.5);
            double hy1 = SampleOuterZ(x, y + 1.5);
            var n = new Vector3d(-(hx1 - hx0) / 3.0, -(hy1 - hy0) / 3.0, 1.0).Normalized;
            norms.Add(new Vector3((float)n.x, (float)n.z, (float)-n.y));

            double slope = 1.0 - n.z;
            Color c = grassLow.Lerp(pineSlope, (float)Math.Clamp((z - 3.5) / 10.0, 0.0, 1.0));
            if (slope > 0.14 || z > 12.0)
                c = c.Lerp(alpineRock, (float)Math.Clamp(Math.Max((slope - 0.14) / 0.25, (z - 12.0) / 7.0), 0.0, 0.95));
            if (z > 20.0)
                c = c.Lerp(snow, (float)Math.Clamp((z - 20.0) / 8.0, 0.0, 0.88));
            c.A = 0f;
            cols.Add(c);
            return gridIdx[ix, iy] = verts.Count - 1;
        }

        for (int iy = 0; iy < res; iy++)
        {
            double yc = -outerHalf + (iy + 0.5) * step;
            for (int ix = 0; ix < res; ix++)
            {
                double xc = -outerHalf + (ix + 0.5) * step;
                if (InsidePlayable(xc, yc)) continue;
                int a = Ensure(ix, iy);
                int b = Ensure(ix + 1, iy);
                int c = Ensure(ix + 1, iy + 1);
                int d = Ensure(ix, iy + 1);
                indices.Add(a); indices.Add(c); indices.Add(b);
                indices.Add(a); indices.Add(d); indices.Add(c);
            }
        }

        var arrays = new global::Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = verts.ToArray();
        arrays[(int)Mesh.ArrayType.Normal] = norms.ToArray();
        arrays[(int)Mesh.ArrayType.Color] = cols.ToArray();
        arrays[(int)Mesh.ArrayType.Index] = indices.ToArray();

        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays, NoShapes, NoDistances);
        return new MeshInstance3D
        {
            Name = "AlpineMountains",
            Mesh = mesh,
            MaterialOverride = terrainMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
    }

    /// <summary>
    /// Builds the medieval stone Keep (Burgfried), cobbled courtyard, flank palisades,
    /// wooden wall-walk stairs, braziers, and mounted terrace for the player's defensive catapult.
    /// </summary>
    public static KeepRig BuildCastleKeep(SiegeTerrain terrain)
    {
        var root = new Node3D { Name = "CastleKeep" };
        Vector3 keepOrigin = SiegeMeshBuilder.ToGodot(new Vector3d(0, -10.5, SiegeTerrain.PlateauZ));
        root.Position = keepOrigin;

        var stone = new StandardMaterial3D { AlbedoColor = new Color(0.36f, 0.34f, 0.31f), Roughness = 0.90f };
        var darkStone = new StandardMaterial3D { AlbedoColor = new Color(0.26f, 0.24f, 0.22f), Roughness = 0.94f };
        var cobble = new StandardMaterial3D { AlbedoColor = new Color(0.34f, 0.32f, 0.29f), Roughness = 0.92f };
        var timber = new StandardMaterial3D { AlbedoColor = new Color(0.30f, 0.19f, 0.11f), Roughness = 0.88f };
        var slate = new StandardMaterial3D { AlbedoColor = new Color(0.18f, 0.22f, 0.29f), Roughness = 0.72f };
        var windowGlow = new StandardMaterial3D
        {
            AlbedoColor = new Color(1.0f, 0.72f, 0.28f),
            EmissionEnabled = true,
            Emission = new Color(1.0f, 0.62f, 0.20f),
            EmissionEnergyMultiplier = 2.4f
        };
        var iron = new StandardMaterial3D { AlbedoColor = new Color(0.18f, 0.19f, 0.22f), Metallic = 0.75f, Roughness = 0.45f };
        var ember = new StandardMaterial3D
        {
            AlbedoColor = new Color(1.0f, 0.52f, 0.12f),
            EmissionEnabled = true,
            Emission = new Color(1.0f, 0.44f, 0.08f),
            EmissionEnergyMultiplier = 3.2f
        };

        void Box(Node3D parent, Vector3 size, Vector3 pos, Material mat, Vector3 rot = default)
        {
            parent.AddChild(new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = size },
                MaterialOverride = mat,
                Position = pos,
                Rotation = rot,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.On
            });
        }

        // Cobblestone courtyard connecting the curtain wall to the Keep
        Box(root, new Vector3(23.5f, 0.18f, 10.6f), new Vector3(0, 0.05f, -3.2f), cobble);

        // Stepped Keep foundation & main stone tower
        Box(root, new Vector3(8.2f, 1.1f, 7.2f), new Vector3(0, 0.55f, 0), darkStone);
        Box(root, new Vector3(6.8f, 6.2f, 5.8f), new Vector3(0, 4.1f, 0), stone);

        // Corner buttresses
        foreach (float bx in new[] { -3.45f, 3.45f })
            foreach (float bz in new[] { -2.95f, 2.95f })
                Box(root, new Vector3(0.95f, 5.4f, 0.95f), new Vector3(bx, 2.7f, bz), darkStone);

        // Front defensive terrace & parapet supporting the player's catapult cleanly above the wall line
        Box(root, new Vector3(4.8f, 0.55f, 3.2f), new Vector3(0, 5.60f, -2.9f), darkStone);
        Box(root, new Vector3(4.8f, 0.55f, 0.35f), new Vector3(0, 6.08f, -4.35f), stone);
        var catapultMount = new Node3D { Name = "CatapultMount", Position = new Vector3(0, 5.88f, -2.85f) };
        root.AddChild(catapultMount);

        // Overhanging wooden hoarding gallery near top
        Box(root, new Vector3(7.4f, 0.95f, 6.4f), new Vector3(0, 7.45f, 0), timber);
        for (int i = -3; i <= 3; i++)
            Box(root, new Vector3(0.28f, 0.72f, 0.28f), new Vector3(i * 1.05f, 6.8f, -3.05f), timber);

        // Pitched dark slate roof
        var roof = new MeshInstance3D
        {
            Mesh = new PrismMesh { Size = new Vector3(7.8f, 3.2f, 7.0f) },
            MaterialOverride = slate,
            Position = new Vector3(0, 9.5f, 0),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        root.AddChild(roof);

        // Arched wooden Keep gate facing the curtain wall (-Z in Keep local -> +Y core north)
        Box(root, new Vector3(2.1f, 2.5f, 0.35f), new Vector3(0, 1.3f, -2.95f), timber);
        Box(root, new Vector3(2.45f, 0.35f, 0.48f), new Vector3(0, 2.65f, -2.95f), darkStone);

        // Warm-lit slit windows on front and sides
        foreach (float wx in new[] { -1.9f, 1.9f })
            Box(root, new Vector3(0.32f, 1.05f, 0.16f), new Vector3(wx, 4.1f, -2.92f), windowGlow);
        foreach (float wz in new[] { -1.1f, 1.1f })
        {
            Box(root, new Vector3(0.16f, 1.05f, 0.32f), new Vector3(-3.42f, 4.6f, wz), windowGlow);
            Box(root, new Vector3(0.16f, 1.05f, 0.32f), new Vector3(3.42f, 4.6f, wz), windowGlow);
        }

        // Tall gold-and-blue Keep banner
        var banner = SiegeMeshBuilder.BuildBanner(new Vector3(0, 11.1f, 0), new Color(0.16f, 0.38f, 0.68f));
        root.AddChild(banner);

        // Twin flickering braziers flanking the Keep gate
        OmniLight3D MakeBrazier(float x)
        {
            var bowl = new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.38f, BottomRadius = 0.18f, Height = 0.95f, RadialSegments = 8 },
                MaterialOverride = iron,
                Position = new Vector3(x, 0.55f, -3.55f)
            };
            root.AddChild(bowl);
            root.AddChild(new MeshInstance3D
            {
                Mesh = new SphereMesh { Radius = 0.24f, Height = 0.42f, RadialSegments = 8, Rings = 4 },
                MaterialOverride = ember,
                Position = new Vector3(x, 1.15f, -3.55f)
            });
            var light = new OmniLight3D
            {
                Position = new Vector3(x, 1.6f, -3.55f),
                LightColor = new Color(1.0f, 0.62f, 0.24f),
                LightEnergy = 2.4f,
                OmniRange = 9.0f,
                ShadowEnabled = false
            };
            root.AddChild(light);
            return light;
        }
        var bL = MakeBrazier(-1.85f);
        var bR = MakeBrazier(1.85f);

        // Courtyard supply crates, barrels & wooden wall-walk stairs
        Box(root, new Vector3(1.1f, 0.9f, 1.1f), new Vector3(-6.2f, 0.55f, -2.0f), timber, new Vector3(0, 0.28f, 0));
        Box(root, new Vector3(0.85f, 0.72f, 0.85f), new Vector3(-5.1f, 0.46f, -2.8f), timber, new Vector3(0, -0.4f, 0));
        Box(root, new Vector3(1.2f, 0.8f, 0.9f), new Vector3(6.0f, 0.50f, -1.8f), timber, new Vector3(0, 0.5f, 0));
        root.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.36f, BottomRadius = 0.36f, Height = 0.95f, RadialSegments = 10 },
            MaterialOverride = timber,
            Position = new Vector3(5.2f, 0.55f, -3.0f)
        });

        // Side wooden palisade wings matching SiegeNavGrid.IsFlankCliff so attackers funnel toward the wall
        foreach (float side in new[] { -1f, 1f })
        {
            for (int i = 0; i < 11; i++)
            {
                double wx = side * (13.85 + i * 0.72);
                double wy = SiegeTerrain.WallY + (i % 2) * 0.14;
                double wz = terrain.SampleHeight(wx, wy);
                var stake = new MeshInstance3D
                {
                    Mesh = new CylinderMesh { TopRadius = 0.08f, BottomRadius = 0.28f, Height = 3.2f, RadialSegments = 6 },
                    MaterialOverride = timber,
                    Position = SiegeMeshBuilder.ToGodot(new Vector3d(wx, wy, wz + 1.3)) - keepOrigin,
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.On
                };
                root.AddChild(stake);
            }
        }

        return new KeepRig
        {
            Root = root,
            Banner = banner,
            BrazierLeft = bL,
            BrazierRight = bR,
            CatapultMount = catapultMount
        };
    }

    /// <summary>Builds a pitched dark-slate timber roof cap with corner merlons for an intact top-course tower block.</summary>
    public static Node3D BuildTowerRoofCap(Vector3 localTopCenter, Color bannerColor)
    {
        var cap = new Node3D { Position = localTopCenter };
        var slate = new StandardMaterial3D { AlbedoColor = new Color(0.18f, 0.22f, 0.29f), Roughness = 0.70f };
        var timber = new StandardMaterial3D { AlbedoColor = new Color(0.30f, 0.19f, 0.11f), Roughness = 0.88f };

        cap.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(3.38f, 0.42f, 3.38f) },
            MaterialOverride = timber,
            Position = new Vector3(0, 0.20f, 0)
        });
        cap.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.12f, BottomRadius = 2.55f, Height = 2.15f, RadialSegments = 4 },
            MaterialOverride = slate,
            Position = new Vector3(0, 1.48f, 0),
            Rotation = new Vector3(0, Mathf.Pi * 0.25f, 0),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        });
        var flag = SiegeMeshBuilder.BuildBanner(new Vector3(0, 2.55f, 0), bannerColor);
        cap.AddChild(flag);
        return cap;
    }

    /// <summary>Populates ~105 alpine pine trees and ~80 granite boulders via MultiMeshInstance3D.</summary>
    public static ScenerySet BuildScenery(SiegeTerrain terrain, SiegeWater water)
    {
        var rng = new Random(unchecked((int)(terrain.Seed * 7919u + 313)));
        var root = new Node3D { Name = "Scenery" };

        var trees = new List<(Vector2d Pos, double BaseZ, double Scale, double Yaw)>();
        for (int attempt = 0; attempt < 950 && trees.Count < 105; attempt++)
        {
            double x = (rng.NextDouble() * 2.0 - 1.0) * 22.8;
            double y = (rng.NextDouble() * 2.0 - 1.0) * 22.8;
            if (water.SampleDepth(x, y) > 0.02
                || water.SampleDepth(x - 1.1, y) > 0.02 || water.SampleDepth(x + 1.1, y) > 0.02
                || water.SampleDepth(x, y - 1.1) > 0.02 || water.SampleDepth(x, y + 1.1) > 0.02) continue;
            if (y >= 9.0 && y <= 22.8 && x >= -14.0 && x <= 12.2) continue; // reservoir basin + rim
            if (terrain.InMoat((int)((x + SiegeTerrain.HalfExtent) / SiegeTerrain.CellSize), (int)((y + SiegeTerrain.HalfExtent) / SiegeTerrain.CellSize))) continue;
            if (Math.Abs(y - terrain.RiverCenterY(x)) < 3.2 && y < 8.6) continue;
            if (Math.Abs(x - terrain.RoadCenterX(y)) < 2.8 && y > -2.5 && y < 22.0) continue;
            if (y < 0.8 && y > -15.5 && Math.Abs(x) < 14.5) continue; // castle plateau & courtyard
            if (Math.Abs(y - terrain.DamSaddle.y) < 2.4 && Math.Abs(x) < 12.0) continue; // dam saddle crest
            if (new Vector2d(x, y).Distance(terrain.CatapultSpot) < 3.6) continue;
            if (new Vector2d(x, y).Distance(new Vector2d(-15.2, 8.6)) < 3.2) continue;
            // Keep lower-right foreground clear of the default camera view
            if (x > 13.0 && y > -6.0 && y < 6.0) continue;

            // Keep trees nicely spaced
            if (trees.Any(t => t.Pos.DistanceSquared(new Vector2d(x, y)) < 2.7 * 2.7)) continue;

            double z = terrain.SampleHeight(x, y);
            trees.Add((new Vector2d(x, y), z, 0.78 + rng.NextDouble() * 0.58, rng.NextDouble() * Math.PI * 2.0));
        }

        var rocks = new List<(Vector2d Pos, double BaseZ, double Scale, double Yaw)>();
        for (int attempt = 0; attempt < 600 && rocks.Count < 80; attempt++)
        {
            double x = (rng.NextDouble() * 2.0 - 1.0) * 23.0;
            double y = (rng.NextDouble() * 2.0 - 1.0) * 23.0;
            if (y < -0.2 && y > -14.5 && Math.Abs(x) < 13.2) continue;
            if (Math.Abs(x - terrain.RoadCenterX(y)) < 2.2 && y > -2.0 && y < 20.0) continue;
            if (water.SampleDepth(x, y) > 0.05) continue;
            double z = terrain.SampleHeight(x, y);
            bool nearEdge = Math.Abs(x) > 12.8 || Math.Abs(y - terrain.RiverCenterY(x)) < 3.1 || Math.Abs(y - terrain.DamSaddle.y) < 3.0;
            if (!nearEdge && rng.NextDouble() > 0.32) continue;
            rocks.Add((new Vector2d(x, y), z, 0.45 + rng.NextDouble() * 0.85, rng.NextDouble() * Math.PI * 2.0));
        }

        MultiMeshInstance3D MakeBatch(Mesh mesh, Material mat, int count, bool castShadow)
        {
            var mm = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                Mesh = mesh,
                InstanceCount = count
            };
            var inst = new MultiMeshInstance3D
            {
                Multimesh = mm,
                MaterialOverride = mat,
                CastShadow = castShadow ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off
            };
            root.AddChild(inst);
            return inst;
        }

        var bark = new StandardMaterial3D { AlbedoColor = new Color(0.24f, 0.16f, 0.10f), Roughness = 0.94f };
        var pineA = new StandardMaterial3D { AlbedoColor = new Color(0.08f, 0.19f, 0.09f), Roughness = 0.92f };
        var pineB = new StandardMaterial3D { AlbedoColor = new Color(0.10f, 0.24f, 0.11f), Roughness = 0.90f };
        var pineC = new StandardMaterial3D { AlbedoColor = new Color(0.13f, 0.28f, 0.13f), Roughness = 0.88f };
        var granite = new StandardMaterial3D { AlbedoColor = new Color(0.35f, 0.34f, 0.32f), Roughness = 0.92f };

        var set = new ScenerySet
        {
            Root = root,
            Trunks = MakeBatch(new CylinderMesh { TopRadius = 0.12f, BottomRadius = 0.20f, Height = 1.4f, RadialSegments = 6 }, bark, trees.Count, true),
            FoliageLow = MakeBatch(new CylinderMesh { TopRadius = 0.16f, BottomRadius = 1.05f, Height = 1.55f, RadialSegments = 7 }, pineA, trees.Count, true),
            FoliageMid = MakeBatch(new CylinderMesh { TopRadius = 0.12f, BottomRadius = 0.80f, Height = 1.35f, RadialSegments = 7 }, pineB, trees.Count, true),
            FoliageTop = MakeBatch(new CylinderMesh { TopRadius = 0.04f, BottomRadius = 0.54f, Height = 1.15f, RadialSegments = 7 }, pineC, trees.Count, false),
            Boulders = MakeBatch(new SphereMesh { Radius = 0.55f, Height = 0.72f, RadialSegments = 6, Rings = 4 }, granite, rocks.Count, true),
            Trees = trees,
            Rocks = rocks
        };

        RefreshScenery(set, terrain);
        return set;
    }

    /// <summary>Updates MultiMesh transforms and hides any tree/boulder blasted or dug away.</summary>
    public static void RefreshScenery(ScenerySet set, SiegeTerrain terrain)
    {
        for (int i = 0; i < set.Trees.Count; i++)
        {
            var t = set.Trees[i];
            double h = terrain.SampleHeight(t.Pos.x, t.Pos.y);
            bool alive = Math.Abs(h - t.BaseZ) < 0.75;
            float s = alive ? (float)t.Scale : 0.0001f;
            var basis = Basis.Identity.Rotated(Vector3.Up, (float)t.Yaw).Scaled(new Vector3(s, s, s));
            Vector3 p = SiegeMeshBuilder.ToGodot(new Vector3d(t.Pos.x, t.Pos.y, h));
            set.Trunks.Multimesh.SetInstanceTransform(i, new Transform3D(basis, p + new Vector3(0, 0.55f * s, 0)));
            set.FoliageLow.Multimesh.SetInstanceTransform(i, new Transform3D(basis, p + new Vector3(0, 1.55f * s, 0)));
            set.FoliageMid.Multimesh.SetInstanceTransform(i, new Transform3D(basis, p + new Vector3(0, 2.48f * s, 0)));
            set.FoliageTop.Multimesh.SetInstanceTransform(i, new Transform3D(basis, p + new Vector3(0, 3.25f * s, 0)));
        }

        for (int i = 0; i < set.Rocks.Count; i++)
        {
            var r = set.Rocks[i];
            double h = terrain.SampleHeight(r.Pos.x, r.Pos.y);
            bool intact = Math.Abs(h - r.BaseZ) < 1.1;
            float s = intact ? (float)r.Scale : 0.0001f;
            var basis = Basis.Identity.Rotated(Vector3.Up, (float)r.Yaw).Scaled(new Vector3(s * 1.15f, s * 0.72f, s * 0.92f));
            Vector3 p = SiegeMeshBuilder.ToGodot(new Vector3d(r.Pos.x, r.Pos.y, h));
            set.Boulders.Multimesh.SetInstanceTransform(i, new Transform3D(basis, p + new Vector3(0, 0.16f * s, 0)));
        }
    }
}
