using Godot;
using g3;
using LanternLane.Vigil.Core.Siege;

namespace LanternLane.Vigil.Godot.Siege;

/// <summary>
/// Builds the towering Attack-on-Titan-style citadel environment:
///   - Seamless outer alpine mountain range (+/-48 -> +/-190 m)
///   - Grand High Keep (Hochburg) + twin flanking Trebuchet Bastions at Tier 3 (15 m elevation)
///   - ~38 MultiMesh half-timbered medieval houses lining Districts 1 &amp; 2
///   - 3 animated District Capture Flagpoles with glowing ground rings
///   - Dynamic tower parapet roofs + ~180 pine trees &amp; ~120 granite boulders strictly clear of water
/// </summary>
public sealed class SiegeEnvironmentBuilder
{
    public sealed class KeepRig
    {
        public required Node3D Root;
        public required Node3D Banner;
        public required OmniLight3D BrazierLeft;
        public required OmniLight3D BrazierRight;
        public required Node3D LeftTrebuchetMount;
        public required Node3D RightTrebuchetMount;
    }

    public sealed class DistrictFlagRig
    {
        public required int DistrictId;
        public required Node3D Root;
        public required MeshInstance3D FlagCloth;
        public required StandardMaterial3D FlagMat;
        public required StandardMaterial3D RingMat;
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

    public static MeshInstance3D BuildSurroundingMountains(SiegeTerrain terrain, Material terrainMat)
    {
        const int res = 76;
        const double outerHalf = 190.0;
        const double innerHalf = SiegeTerrain.HalfExtent;

        var verts = new List<Vector3>(res * res * 2);
        var norms = new List<Vector3>(res * res * 2);
        var cols = new List<Color>(res * res * 2);
        var indices = new List<int>(res * res * 6);

        double SampleEdgeZ(double x, double y) =>
            terrain.SampleHeight(Math.Clamp(x, -innerHalf, innerHalf), Math.Clamp(y, -innerHalf, innerHalf));

        double SampleOuterZ(double x, double y)
        {
            double dx = Math.Max(0.0, Math.Abs(x) - innerHalf);
            double dy = Math.Max(0.0, Math.Abs(y) - innerHalf);
            double dist = Math.Sqrt(dx * dx + dy * dy);
            if (dist < 1e-4) return SampleEdgeZ(x, y);

            double edgeH = SampleEdgeZ(x, y);
            double blend = Math.Clamp(dist / 36.0, 0.0, 1.0);
            blend = blend * blend * (3.0 - 2.0 * blend);

            double northOpen = y > innerHalf ? Math.Clamp(1.0 - Math.Abs(x) / 60.0, 0.0, 0.72) : 0.0;
            double southBias = y < 0 ? 1.35 : 0.90;
            double ridge = Math.Clamp(dist / 110.0, 0.0, 1.0);
            double waves = 0.55 * Math.Sin(x * 0.032 + 1.1) * Math.Cos(y * 0.028 - 0.7)
                         + 0.30 * Math.Sin(x * 0.075 - y * 0.055 + 0.4)
                         + 0.15 * Math.Cos(x * 0.13 + y * 0.12);
            double mountainBase = Math.Max(edgeH, 4.0);
            double mountainH = mountainBase + ridge * (44.0 * southBias + 22.0 * waves) * (1.0 - northOpen * 0.65);
            return edgeH * (1.0 - blend) + Math.Max(2.0, mountainH) * blend - 0.12;
        }

        Color grassLow = new(0.17f, 0.28f, 0.13f);
        Color pineSlope = new(0.14f, 0.23f, 0.13f);
        Color alpineRock = new(0.32f, 0.31f, 0.32f);
        Color snow = new(0.80f, 0.84f, 0.90f);

        var gridIdx = new int[res + 1, res + 1];
        for (int iy = 0; iy <= res; iy++)
            for (int ix = 0; ix <= res; ix++)
                gridIdx[ix, iy] = -1;

        double step = (outerHalf * 2.0) / res;
        bool InsidePlayable(double x, double y) =>
            Math.Abs(x) < innerHalf - 0.5 && Math.Abs(y) < innerHalf - 0.5;

        int Ensure(int ix, int iy)
        {
            if (gridIdx[ix, iy] >= 0) return gridIdx[ix, iy];
            double x = -outerHalf + ix * step;
            double y = -outerHalf + iy * step;
            double z = SampleOuterZ(x, y);
            verts.Add(SiegeMeshBuilder.ToGodot(new Vector3d(x, y, z)));

            double hx0 = SampleOuterZ(x - 2.5, y);
            double hx1 = SampleOuterZ(x + 2.5, y);
            double hy0 = SampleOuterZ(x, y - 2.5);
            double hy1 = SampleOuterZ(x, y + 2.5);
            var n = new Vector3d(-(hx1 - hx0) / 5.0, -(hy1 - hy0) / 5.0, 1.0).Normalized;
            norms.Add(new Vector3((float)n.x, (float)n.z, (float)-n.y));

            double slope = 1.0 - n.z;
            Color c = grassLow.Lerp(pineSlope, (float)Math.Clamp((z - 6.0) / 14.0, 0.0, 1.0));
            if (slope > 0.14 || z > 21.0)
                c = c.Lerp(alpineRock, (float)Math.Clamp(Math.Max((slope - 0.14) / 0.25, (z - 21.0) / 10.0), 0.0, 0.94));
            if (z > 32.0)
                c = c.Lerp(snow, (float)Math.Clamp((z - 32.0) / 12.0, 0.0, 0.90));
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

    public static KeepRig BuildCastleKeep(SiegeTerrain terrain)
    {
        var root = new Node3D { Name = "HighCitadelKeep" };
        Vector3 keepOrigin = SiegeMeshBuilder.ToGodot(new Vector3d(0, -35.5, SiegeTerrain.Tier3Z));
        root.Position = keepOrigin;

        var stone = new StandardMaterial3D { AlbedoColor = new Color(0.37f, 0.35f, 0.32f), Roughness = 0.90f };
        var darkStone = new StandardMaterial3D { AlbedoColor = new Color(0.25f, 0.24f, 0.22f), Roughness = 0.94f };
        var cobble = new StandardMaterial3D { AlbedoColor = new Color(0.33f, 0.31f, 0.29f), Roughness = 0.92f };
        var timber = new StandardMaterial3D { AlbedoColor = new Color(0.29f, 0.18f, 0.11f), Roughness = 0.88f };
        var slate = new StandardMaterial3D { AlbedoColor = new Color(0.17f, 0.22f, 0.30f), Roughness = 0.70f };
        var windowGlow = new StandardMaterial3D
        {
            AlbedoColor = new Color(1.0f, 0.74f, 0.30f),
            EmissionEnabled = true,
            Emission = new Color(1.0f, 0.62f, 0.20f),
            EmissionEnergyMultiplier = 2.6f
        };
        var ember = new StandardMaterial3D
        {
            AlbedoColor = new Color(1.0f, 0.52f, 0.12f),
            EmissionEnabled = true,
            Emission = new Color(1.0f, 0.44f, 0.08f),
            EmissionEnergyMultiplier = 3.2f
        };
        var iron = new StandardMaterial3D { AlbedoColor = new Color(0.18f, 0.19f, 0.22f), Metallic = 0.75f, Roughness = 0.45f };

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

        // Stone Inner Citadel courtyard
        Box(root, new Vector3(28.0f, 0.22f, 15.0f), new Vector3(0, 0.06f, -3.5f), cobble);

        // Towering main Donjon (11 x 9 x 12 m + pitched slate roof spire reaching z ~ 32 m!)
        Box(root, new Vector3(13.2f, 1.8f, 10.6f), new Vector3(0, 0.9f, 0), darkStone);
        Box(root, new Vector3(11.0f, 10.5f, 8.8f), new Vector3(0, 6.2f, 0), stone);
        foreach (float bx in new[] { -5.6f, 5.6f })
            foreach (float bz in new[] { -4.5f, 4.5f })
                Box(root, new Vector3(1.5f, 9.6f, 1.5f), new Vector3(bx, 4.8f, bz), darkStone);

        // Overhanging wooden hoarding & grand slate spire
        Box(root, new Vector3(12.2f, 1.4f, 9.8f), new Vector3(0, 11.8f, 0), timber);
        root.AddChild(new MeshInstance3D
        {
            Mesh = new PrismMesh { Size = new Vector3(12.8f, 5.6f, 10.6f) },
            MaterialOverride = slate,
            Position = new Vector3(0, 15.2f, 0),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        });

        // Twin side corner turrets on the Donjon
        foreach (float tx in new[] { -6.0f, 6.0f })
        {
            Box(root, new Vector3(3.4f, 12.8f, 3.4f), new Vector3(tx, 6.4f, -3.6f), darkStone);
            root.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.14f, BottomRadius = 2.8f, Height = 3.8f, RadialSegments = 6 },
                MaterialOverride = slate,
                Position = new Vector3(tx, 14.6f, -3.6f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.On
            });
        }

        // Arched wooden citadel gate & warm glowing windows
        Box(root, new Vector3(3.2f, 3.8f, 0.45f), new Vector3(0, 2.0f, -4.45f), timber);
        foreach (float wx in new[] { -3.0f, 0.0f, 3.0f })
            Box(root, new Vector3(0.55f, 1.55f, 0.2f), new Vector3(wx, 6.8f, -4.42f), windowGlow);
        foreach (float wx in new[] { -3.0f, 3.0f })
            Box(root, new Vector3(0.55f, 1.55f, 0.2f), new Vector3(wx, 9.6f, -4.42f), windowGlow);

        // Twin elevated Trebuchet Bastions at (+/-10.5, -31.0, Tier3Z + 6.5) -> local (+/-10.5, 6.5, -4.5)
        Node3D MakeBastion(float x, string name)
        {
            Box(root, new Vector3(5.6f, 6.2f, 5.6f), new Vector3(x, 3.1f, -4.5f), darkStone);
            Box(root, new Vector3(6.2f, 0.45f, 6.2f), new Vector3(x, 6.25f, -4.5f), stone);
            var mount = new Node3D { Name = name, Position = new Vector3(x, 6.48f, -4.5f) };
            root.AddChild(mount);
            return mount;
        }
        var mountL = MakeBastion(-10.5f, "LeftTrebuchetMount");
        var mountR = MakeBastion(10.5f, "RightTrebuchetMount");

        // Tall gold-and-blue Keep banner
        var banner = SiegeMeshBuilder.BuildBanner(new Vector3(0, 18.0f, 0), new Color(0.14f, 0.40f, 0.78f));
        banner.Scale = new Vector3(1.55f, 1.55f, 1.55f);
        root.AddChild(banner);

        OmniLight3D MakeBrazier(float x)
        {
            root.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.55f, BottomRadius = 0.28f, Height = 1.4f, RadialSegments = 8 },
                MaterialOverride = iron,
                Position = new Vector3(x, 0.7f, -5.8f)
            });
            root.AddChild(new MeshInstance3D
            {
                Mesh = new SphereMesh { Radius = 0.34f, Height = 0.56f, RadialSegments = 8, Rings = 4 },
                MaterialOverride = ember,
                Position = new Vector3(x, 1.55f, -5.8f)
            });
            var light = new OmniLight3D
            {
                Position = new Vector3(x, 2.2f, -5.8f),
                LightColor = new Color(1.0f, 0.62f, 0.24f),
                LightEnergy = 2.8f,
                OmniRange = 14.0f,
                ShadowEnabled = false
            };
            root.AddChild(light);
            return light;
        }

        // Cobblestone road pads with solid stone skirts for District 1 & 2 plazas so edges never float
        var plazaMat = new StandardMaterial3D { AlbedoColor = new Color(0.38f, 0.35f, 0.31f), Roughness = 0.94f };
        root.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(36.0f, 1.40f, 10.0f) },
            MaterialOverride = plazaMat,
            Position = SiegeMeshBuilder.ToGodot(new Vector3d(0, 9.6, SiegeTerrain.Tier1Z - 0.64)) - keepOrigin
        });
        root.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(28.0f, 1.40f, 10.5f) },
            MaterialOverride = plazaMat,
            Position = SiegeMeshBuilder.ToGodot(new Vector3d(0, -11.2, SiegeTerrain.Tier2Z - 0.64)) - keepOrigin
        });

        return new KeepRig
        {
            Root = root,
            Banner = banner,
            BrazierLeft = MakeBrazier(-2.9f),
            BrazierRight = MakeBrazier(2.9f),
            LeftTrebuchetMount = mountL,
            RightTrebuchetMount = mountR
        };
    }

    /// <summary>
    /// Builds ~38 Attack-on-Titan-style half-timbered medieval town houses via MultiMeshInstance3D
    /// lining the flanks of District 1 (Tal-Bezirk) and District 2 (Terrassenstadt).
    /// </summary>
    public static Node3D BuildDistrictTowns(SiegeTerrain terrain)
    {
        var root = new Node3D { Name = "WalledTownHouses" };
        var houses = new List<(Vector3 Pos, float Yaw, Vector3 Scale, bool Terracotta)>();
        var rng = new Random(unchecked((int)(terrain.Seed * 3571u + 91)));

        // District 1 flanks (|x| in [10.8, 20.5], y in [5.5, 13.0])
        foreach (double side in new[] { -1.0, 1.0 })
        {
            for (int r = 0; r < 2; r++)
            {
                double y = 6.2 + r * 4.8;
                for (int c = 0; c < 3; c++)
                {
                    double x = side * (11.2 + c * 3.8 + (rng.NextDouble() - 0.5) * 0.6);
                    double z = terrain.SampleHeight(x, y);
                    houses.Add((SiegeMeshBuilder.ToGodot(new Vector3d(x, y, z)),
                        (float)((rng.NextDouble() - 0.5) * 0.22 + (side > 0 ? Math.PI : 0)),
                        new Vector3(0.95f + (float)rng.NextDouble() * 0.35f, 0.85f + (float)rng.NextDouble() * 0.55f, 0.95f + (float)rng.NextDouble() * 0.3f),
                        rng.NextDouble() < 0.72));
                }
            }
        }

        // District 2 flanks (|x| in [9.8, 16.8], y in [-16.0, -7.2])
        foreach (double side in new[] { -1.0, 1.0 })
        {
            for (int r = 0; r < 2; r++)
            {
                double y = -15.2 + r * 5.2;
                for (int c = 0; c < 2; c++)
                {
                    double x = side * (10.5 + c * 3.9 + (rng.NextDouble() - 0.5) * 0.5);
                    double z = terrain.SampleHeight(x, y);
                    houses.Add((SiegeMeshBuilder.ToGodot(new Vector3d(x, y, z)),
                        (float)((rng.NextDouble() - 0.5) * 0.20),
                        new Vector3(1.0f + (float)rng.NextDouble() * 0.3f, 1.0f + (float)rng.NextDouble() * 0.5f, 0.95f + (float)rng.NextDouble() * 0.3f),
                        rng.NextDouble() < 0.55));
                }
            }
        }

        var wallMat = new StandardMaterial3D { AlbedoColor = new Color(0.76f, 0.71f, 0.62f), Roughness = 0.90f };
        var roofTerra = new StandardMaterial3D { AlbedoColor = new Color(0.60f, 0.25f, 0.16f), Roughness = 0.82f };
        var roofSlate = new StandardMaterial3D { AlbedoColor = new Color(0.24f, 0.28f, 0.35f), Roughness = 0.76f };

        var bodyMm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = new BoxMesh { Size = new Vector3(2.4f, 2.5f, 2.2f) }, InstanceCount = houses.Count };
        var terraList = houses.Where(h => h.Terracotta).ToList();
        var slateList = houses.Where(h => !h.Terracotta).ToList();
        var terraMm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = new PrismMesh { Size = new Vector3(2.8f, 1.85f, 2.65f) }, InstanceCount = terraList.Count };
        var slateMm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = new PrismMesh { Size = new Vector3(2.8f, 1.85f, 2.65f) }, InstanceCount = slateList.Count };

        for (int i = 0; i < houses.Count; i++)
        {
            var h = houses[i];
            var b = Basis.Identity.Rotated(Vector3.Up, h.Yaw).Scaled(h.Scale);
            bodyMm.SetInstanceTransform(i, new Transform3D(b, h.Pos + new Vector3(0, 1.15f * h.Scale.Y, 0)));
        }
        for (int i = 0; i < terraList.Count; i++)
        {
            var h = terraList[i];
            var b = Basis.Identity.Rotated(Vector3.Up, h.Yaw).Scaled(h.Scale);
            terraMm.SetInstanceTransform(i, new Transform3D(b, h.Pos + new Vector3(0, 3.25f * h.Scale.Y, 0)));
        }
        for (int i = 0; i < slateList.Count; i++)
        {
            var h = slateList[i];
            var b = Basis.Identity.Rotated(Vector3.Up, h.Yaw).Scaled(h.Scale);
            slateMm.SetInstanceTransform(i, new Transform3D(b, h.Pos + new Vector3(0, 3.25f * h.Scale.Y, 0)));
        }

        root.AddChild(new MultiMeshInstance3D { Multimesh = bodyMm, MaterialOverride = wallMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.On });
        if (terraList.Count > 0) root.AddChild(new MultiMeshInstance3D { Multimesh = terraMm, MaterialOverride = roofTerra, CastShadow = GeometryInstance3D.ShadowCastingSetting.On });
        if (slateList.Count > 0) root.AddChild(new MultiMeshInstance3D { Multimesh = slateMm, MaterialOverride = roofSlate, CastShadow = GeometryInstance3D.ShadowCastingSetting.On });
        return root;
    }

    public static List<DistrictFlagRig> BuildDistrictFlags(IEnumerable<SiegeDistrict> districts)
    {
        var list = new List<DistrictFlagRig>();
        var stoneMat = new StandardMaterial3D { AlbedoColor = new Color(0.32f, 0.31f, 0.29f), Roughness = 0.90f };
        var poleMat = new StandardMaterial3D { AlbedoColor = new Color(0.24f, 0.16f, 0.10f), Roughness = 0.85f };

        foreach (var d in districts)
        {
            var root = new Node3D { Position = SiegeMeshBuilder.ToGodot(d.Center) };
            root.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 1.4f, BottomRadius = 1.8f, Height = 0.45f, RadialSegments = 12 },
                MaterialOverride = stoneMat,
                Position = new Vector3(0, 0.22f, 0)
            });
            root.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.10f, BottomRadius = 0.14f, Height = 7.4f, RadialSegments = 8 },
                MaterialOverride = poleMat,
                Position = new Vector3(0, 3.8f, 0)
            });

            var ringMat = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                AlbedoColor = new Color(0.20f, 0.62f, 1.0f, 0.62f),
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha
            };
            root.AddChild(new MeshInstance3D
            {
                Mesh = new TorusMesh { InnerRadius = (float)d.CaptureRadius - 0.35f, OuterRadius = (float)d.CaptureRadius, Rings = 32, RingSegments = 6 },
                MaterialOverride = ringMat,
                Position = new Vector3(0, 0.24f, 0)
            });

            var flagMat = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.16f, 0.45f, 0.88f),
                CullMode = BaseMaterial3D.CullModeEnum.Disabled,
                Roughness = 0.65f
            };
            var cloth = new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(2.8f, 1.5f, 0.12f) },
                MaterialOverride = flagMat,
                Position = new Vector3(1.45f, 6.4f, 0)
            };
            root.AddChild(cloth);

            list.Add(new DistrictFlagRig { DistrictId = d.Id, Root = root, FlagCloth = cloth, FlagMat = flagMat, RingMat = ringMat });
        }
        return list;
    }

    public static Node3D BuildTowerRoofCap(Vector3 localTopCenter, Color bannerColor)
    {
        var cap = new Node3D { Position = localTopCenter };
        var slate = new StandardMaterial3D { AlbedoColor = new Color(0.17f, 0.22f, 0.30f), Roughness = 0.70f };
        var timber = new StandardMaterial3D { AlbedoColor = new Color(0.29f, 0.18f, 0.11f), Roughness = 0.88f };

        cap.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(4.85f, 0.58f, 4.85f) },
            MaterialOverride = timber,
            Position = new Vector3(0, 0.28f, 0)
        });
        cap.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.18f, BottomRadius = 3.65f, Height = 3.1f, RadialSegments = 4 },
            MaterialOverride = slate,
            Position = new Vector3(0, 2.05f, 0),
            Rotation = new Vector3(0, Mathf.Pi * 0.25f, 0),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        });
        var flag = SiegeMeshBuilder.BuildBanner(new Vector3(0, 3.6f, 0), bannerColor);
        cap.AddChild(flag);
        return cap;
    }

    public static ScenerySet BuildScenery(SiegeTerrain terrain, SiegeWater water)
    {
        var rng = new Random(unchecked((int)(terrain.Seed * 7919u + 313)));
        var root = new Node3D { Name = "Scenery" };

        var trees = new List<(Vector2d Pos, double BaseZ, double Scale, double Yaw)>();
        for (int attempt = 0; attempt < 2200 && trees.Count < 180; attempt++)
        {
            double x = (rng.NextDouble() * 2.0 - 1.0) * 45.5;
            double y = (rng.NextDouble() * 2.0 - 1.0) * 45.5;
            if (water.SampleDepth(x, y) > 0.02
                || water.SampleDepth(x - 1.6, y) > 0.02 || water.SampleDepth(x + 1.6, y) > 0.02
                || water.SampleDepth(x, y - 1.6) > 0.02 || water.SampleDepth(x, y + 1.6) > 0.02) continue;
            if (terrain.InReservoir(x, y)) continue;
            if (y < 24.5 && y > -41.0 && Math.Abs(x) < (y < -20 ? 17.5 : y < 2 ? 21.5 : 25.5)) continue; // keep inside of fortress clean
            if (Math.Abs(y - terrain.RiverCenterY(x)) < 4.5 && x > -22.0) continue;
            if (Math.Abs(x - terrain.RoadCenterX(y)) < 4.0 && y > 16.0) continue;
            if (new Vector2d(x, y).Distance(terrain.CatapultSpot) < 5.5) continue;
            if (new Vector2d(x, y).Distance(terrain.WestCatapultSpot) < 5.5) continue;
            if (trees.Any(t => t.Pos.DistanceSquared(new Vector2d(x, y)) < 3.4 * 3.4)) continue;

            trees.Add((new Vector2d(x, y), terrain.SampleHeight(x, y), 0.95 + rng.NextDouble() * 0.72, rng.NextDouble() * Math.PI * 2.0));
        }

        var rocks = new List<(Vector2d Pos, double BaseZ, double Scale, double Yaw)>();
        for (int attempt = 0; attempt < 900 && rocks.Count < 120; attempt++)
        {
            double x = (rng.NextDouble() * 2.0 - 1.0) * 46.0;
            double y = (rng.NextDouble() * 2.0 - 1.0) * 46.0;
            if (water.SampleDepth(x, y) > 0.05) continue;
            if (y < 24.0 && y > -40.0 && Math.Abs(x) < 22.0) continue;
            rocks.Add((new Vector2d(x, y), terrain.SampleHeight(x, y), 0.65 + rng.NextDouble() * 1.15, rng.NextDouble() * Math.PI * 2.0));
        }

        MultiMeshInstance3D MakeBatch(Mesh mesh, Material mat, int count, bool castShadow)
        {
            var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = mesh, InstanceCount = count };
            var inst = new MultiMeshInstance3D { Multimesh = mm, MaterialOverride = mat, CastShadow = castShadow ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off };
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
            Trunks = MakeBatch(new CylinderMesh { TopRadius = 0.14f, BottomRadius = 0.24f, Height = 1.6f, RadialSegments = 6 }, bark, trees.Count, true),
            FoliageLow = MakeBatch(new CylinderMesh { TopRadius = 0.18f, BottomRadius = 1.2f, Height = 1.8f, RadialSegments = 7 }, pineA, trees.Count, true),
            FoliageMid = MakeBatch(new CylinderMesh { TopRadius = 0.14f, BottomRadius = 0.92f, Height = 1.55f, RadialSegments = 7 }, pineB, trees.Count, false),
            FoliageTop = MakeBatch(new CylinderMesh { TopRadius = 0.05f, BottomRadius = 0.62f, Height = 1.35f, RadialSegments = 7 }, pineC, trees.Count, false),
            Boulders = MakeBatch(new SphereMesh { Radius = 0.65f, Height = 0.85f, RadialSegments = 6, Rings = 4 }, granite, rocks.Count, true),
            Trees = trees,
            Rocks = rocks
        };
        RefreshScenery(set, terrain);
        return set;
    }

    public static void RefreshScenery(ScenerySet set, SiegeTerrain terrain)
    {
        for (int i = 0; i < set.Trees.Count; i++)
        {
            var t = set.Trees[i];
            double h = terrain.SampleHeight(t.Pos.x, t.Pos.y);
            float s = Math.Abs(h - t.BaseZ) < 1.2 ? (float)t.Scale : 0.0001f;
            var basis = Basis.Identity.Rotated(Vector3.Up, (float)t.Yaw).Scaled(new Vector3(s, s, s));
            Vector3 p = SiegeMeshBuilder.ToGodot(new Vector3d(t.Pos.x, t.Pos.y, h));
            set.Trunks.Multimesh.SetInstanceTransform(i, new Transform3D(basis, p + new Vector3(0, 0.7f * s, 0)));
            set.FoliageLow.Multimesh.SetInstanceTransform(i, new Transform3D(basis, p + new Vector3(0, 1.85f * s, 0)));
            set.FoliageMid.Multimesh.SetInstanceTransform(i, new Transform3D(basis, p + new Vector3(0, 2.95f * s, 0)));
            set.FoliageTop.Multimesh.SetInstanceTransform(i, new Transform3D(basis, p + new Vector3(0, 3.85f * s, 0)));
        }

        for (int i = 0; i < set.Rocks.Count; i++)
        {
            var r = set.Rocks[i];
            double h = terrain.SampleHeight(r.Pos.x, r.Pos.y);
            float s = Math.Abs(h - r.BaseZ) < 1.5 ? (float)r.Scale : 0.0001f;
            var basis = Basis.Identity.Rotated(Vector3.Up, (float)r.Yaw).Scaled(new Vector3(s * 1.15f, s * 0.72f, s * 0.92f));
            Vector3 p = SiegeMeshBuilder.ToGodot(new Vector3d(r.Pos.x, r.Pos.y, h));
            set.Boulders.Multimesh.SetInstanceTransform(i, new Transform3D(basis, p + new Vector3(0, 0.22f * s, 0)));
        }
    }
}
