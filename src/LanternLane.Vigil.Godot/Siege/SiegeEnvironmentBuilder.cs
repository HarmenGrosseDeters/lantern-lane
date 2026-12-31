using Godot;
using g3;
using LanternLane.Vigil.Core.Siege;

namespace LanternLane.Vigil.Godot.Siege;

/// <summary>
/// Builds the colossal 512x512 m 360-degree Attack-on-Titan concentric citadel environment:
///   - Outer alpine mountain ring (+/-256 -> +/-640 m) with snow-capped summits
///   - Monumental central High Keep (Hochburg) + 4 cardinal Trebuchet Bastions at Tier 3 (21 m)
///   - ~84 MultiMesh half-timbered town houses across the 4 outer wards and middle ring
///   - 5 glowing District Capture Flagpoles (N/E/S/W Outer Wards + Central Citadel)
///   - Dynamic watchtower roofs + ~260 alpine pines &amp; ~160 boulders scaled for 512 m vista
/// </summary>
public sealed class SiegeEnvironmentBuilder
{
    public sealed class KeepRig
    {
        public required Node3D Root;
        public required Node3D Banner;
        public required OmniLight3D BrazierLeft;
        public required OmniLight3D BrazierRight;
        public required Node3D[] TrebuchetMounts;
        public required Node3D TrophyBreaker;
        public required Node3D TrophyWarlord;
        public required Node3D TrophyTitan;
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
        bool isCmd = terrain.Mode == SiegeMode.Commander;
        int res = isCmd ? 88 : 68;
        double outerHalf = isCmd ? 1280.0 : 640.0;
        double innerHalf = terrain.WorldHalfExtent;
        double blendSpan = isCmd ? 220.0 : 120.0;
        double ridgeSpan = isCmd ? 680.0 : 360.0;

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
            double blend = Math.Clamp(dist / blendSpan, 0.0, 1.0);
            blend = blend * blend * (3.0 - 2.0 * blend);
            double ridge = Math.Clamp(dist / ridgeSpan, 0.0, 1.0);
            double waves = 0.55 * Math.Sin(x * 0.011 + 1.1) * Math.Cos(y * 0.010 - 0.7)
                         + 0.30 * Math.Sin(x * 0.025 - y * 0.019 + 0.4)
                         + 0.15 * Math.Cos(x * 0.044 + y * 0.040);
            double mountainH = Math.Max(edgeH, 16.0) + ridge * (145.0 + 75.0 * waves);
            return edgeH * (1.0 - blend) + mountainH * blend - 0.5;
        }

        Color grassLow = new(0.19f, 0.23f, 0.14f);
        Color pineSlope = new(0.14f, 0.19f, 0.14f);
        Color alpineRock = new(0.32f, 0.31f, 0.32f);
        Color snow = new(0.72f, 0.74f, 0.80f);

        var gridIdx = new int[res + 1, res + 1];
        for (int iy = 0; iy <= res; iy++)
            for (int ix = 0; ix <= res; ix++)
                gridIdx[ix, iy] = -1;

        double step = (outerHalf * 2.0) / res;
        bool InsidePlayable(double x, double y) =>
            Math.Abs(x) < innerHalf - 3.0 && Math.Abs(y) < innerHalf - 3.0;

        for (int iy = 0; iy <= res; iy++)
        {
            double y = -outerHalf + iy * step;
            for (int ix = 0; ix <= res; ix++)
            {
                double x = -outerHalf + ix * step;
                if (InsidePlayable(x, y)) continue;
                double h = SampleOuterZ(x, y);
                verts.Add(SiegeMeshBuilder.ToGodot(new Vector3d(x, y, h)));

                double hL = SampleOuterZ(x - step * 0.5, y);
                double hR = SampleOuterZ(x + step * 0.5, y);
                double hD = SampleOuterZ(x, y - step * 0.5);
                double hU = SampleOuterZ(x, y + step * 0.5);
                var n = new Vector3d(-(hR - hL) / step, -(hU - hD) / step, 1.0).Normalized;
                norms.Add(new Vector3((float)n.x, (float)n.z, (float)-n.y));

                float slope = (float)(1.0 - n.z);
                Color c = grassLow.Lerp(pineSlope, (float)Math.Clamp((h - 14.0) / 40.0, 0.0, 1.0));
                if (slope > 0.12f || h > 55.0)
                    c = c.Lerp(alpineRock, Math.Clamp(Math.Max((slope - 0.12f) * 3.0f, (float)(h - 55.0) / 45.0f), 0.0f, 0.92f));
                if (h > 92.0)
                    c = c.Lerp(snow, (float)Math.Clamp((h - 92.0) / 45.0, 0.0, 0.92));
                c.A = 0f;
                cols.Add(c);
                gridIdx[ix, iy] = verts.Count - 1;
            }
        }

        for (int iy = 0; iy < res; iy++)
        {
            for (int ix = 0; ix < res; ix++)
            {
                int a = gridIdx[ix, iy], b = gridIdx[ix + 1, iy], c = gridIdx[ix + 1, iy + 1], d = gridIdx[ix, iy + 1];
                if (a < 0 || b < 0 || c < 0 || d < 0) continue;
                indices.Add(a); indices.Add(c); indices.Add(b);
                indices.Add(a); indices.Add(d); indices.Add(c);
            }
        }

        var mesh = new ArrayMesh();
        var arrays = new global::Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = verts.ToArray();
        arrays[(int)Mesh.ArrayType.Normal] = norms.ToArray();
        arrays[(int)Mesh.ArrayType.Color] = cols.ToArray();
        arrays[(int)Mesh.ArrayType.Index] = indices.ToArray();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays, NoShapes, NoDistances);

        return new MeshInstance3D { Mesh = mesh, MaterialOverride = terrainMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
    }

    public static KeepRig BuildCastleKeep(SiegeTerrain terrain)
    {
        var keepOrigin = SiegeMeshBuilder.ToGodot(new Vector3d(0.0, 0.0, terrain.KeepBaseZ));
        float s = terrain.Mode == SiegeMode.Toybox ? 0.72f : 1.0f;
        var root = new Node3D { Name = "HighKeep", Position = keepOrigin, Scale = new Vector3(s, s, s) };

        var wallMat = new StandardMaterial3D { AlbedoColor = new Color(0.50f, 0.47f, 0.42f), Roughness = 0.88f };
        var trimMat = new StandardMaterial3D { AlbedoColor = new Color(0.38f, 0.36f, 0.33f), Roughness = 0.85f };
        var roofMat = new StandardMaterial3D { AlbedoColor = new Color(0.20f, 0.24f, 0.32f), Roughness = 0.72f };
        var goldMat = new StandardMaterial3D { AlbedoColor = new Color(0.68f, 0.55f, 0.28f), Metallic = 0.55f, Roughness = 0.35f };
        var bannerMat = new StandardMaterial3D { AlbedoColor = new Color(0.18f, 0.30f, 0.52f), Roughness = 0.70f, CullMode = BaseMaterial3D.CullModeEnum.Disabled };
        var winMat = new StandardMaterial3D { AlbedoColor = new Color(0.12f, 0.14f, 0.18f), Roughness = 0.90f };

        // Grand central stone plinth + keep body rising ~34 m above the Tier 3 plateau
        root.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(26.0f, 20.0f, 26.0f) },
            MaterialOverride = wallMat,
            Position = new Vector3(0, 10.0f, 0)
        });
        root.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(27.4f, 2.2f, 27.4f) },
            MaterialOverride = trimMat,
            Position = new Vector3(0, 20.4f, 0)
        });
        var keepRoofPkg = SiegeArchitecture.GetKeepRoofPackage();
        var keepRoofMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.20f, 0.24f, 0.32f),
            Roughness = 0.72f,
            AOEnabled = keepRoofPkg.BakeOk && keepRoofPkg.HasUvs,
            AOTexture = keepRoofPkg.BakeOk && keepRoofPkg.HasUvs ? SiegeMeshBuilder.CreateAoTexture(keepRoofPkg) : null,
            AOLightAffect = 0.65f
        };
        root.AddChild(new MeshInstance3D
        {
            Mesh = SiegeMeshBuilder.BuildTexturedMesh(keepRoofPkg.Mesh, keepRoofPkg.HasUvs),
            MaterialOverride = keepRoofMat,
            Position = new Vector3(0, 21.3f, 0)
        });

        // 4 monumental corner spires around the High Keep
        foreach (var (sx, sz) in new[] { (-11.5f, -11.5f), (11.5f, -11.5f), (11.5f, 11.5f), (-11.5f, 11.5f) })
        {
            root.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 4.2f, BottomRadius = 4.6f, Height = 28.0f, RadialSegments = 10 },
                MaterialOverride = wallMat,
                Position = new Vector3(sx, 14.0f, sz)
            });
            root.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.2f, BottomRadius = 5.2f, Height = 10.5f, RadialSegments = 10 },
                MaterialOverride = roofMat,
                Position = new Vector3(sx, 33.2f, sz)
            });
            root.AddChild(new MeshInstance3D
            {
                Mesh = new SphereMesh { Radius = 0.7f, Height = 1.4f },
                MaterialOverride = goldMat,
                Position = new Vector3(sx, 38.6f, sz)
            });
        }

        // Tall arched windows on all 4 facades so the Keep reads rich from 360 degrees
        for (int face = 0; face < 4; face++)
        {
            float yaw = face * Mathf.Pi * 0.5f;
            var dir = new Vector3(Mathf.Sin(yaw), 0, Mathf.Cos(yaw)) * 13.08f;
            foreach (float off in new[] { -5.5f, 0f, 5.5f })
            {
                var side = new Vector3(Mathf.Cos(yaw), 0, -Mathf.Sin(yaw)) * off;
                root.AddChild(new MeshInstance3D
                {
                    Mesh = new BoxMesh { Size = new Vector3(2.2f, 5.2f, 0.35f) },
                    MaterialOverride = winMat,
                    Rotation = new Vector3(0, yaw, 0),
                    Position = dir + side + new Vector3(0, 12.5f, 0)
                });
            }
        }

        // Central fluttering Royal Banner spire
        var banner = new Node3D { Position = new Vector3(0, 34.0f, 0) };
        banner.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.32f, BottomRadius = 0.40f, Height = 11.0f },
            MaterialOverride = trimMat,
            Position = new Vector3(0, 5.0f, 0)
        });
        banner.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(8.5f, 4.2f, 0.25f) },
            MaterialOverride = bannerMat,
            Position = new Vector3(4.5f, 8.6f, 0)
        });
        root.AddChild(banner);

        // 4 cardinal Trebuchet Bastions (N, E, S, W) so the fortress fires 360 degrees
        bool isCmd = terrain.Mode == SiegeMode.Commander;
        if (isCmd)
        {
            // Monumental Great Hall bailey wings & outer bastion drums filling the expanded R=46 m Sina plateau
            foreach (var (wx, wz, sx, sz) in new[]
            {
                (0f, -18.5f, 15.0f, 12.0f),
                (18.5f, 0f, 12.0f, 15.0f),
                (0f, 18.5f, 15.0f, 12.0f),
                (-18.5f, 0f, 12.0f, 15.0f)
            })
            {
                root.AddChild(new MeshInstance3D
                {
                    Mesh = new BoxMesh { Size = new Vector3(sx, 14.5f, sz) },
                    MaterialOverride = wallMat,
                    Position = new Vector3(wx, 7.25f, wz)
                });
                root.AddChild(new MeshInstance3D
                {
                    Mesh = new BoxMesh { Size = new Vector3(sx + 1.2f, 1.6f, sz + 1.2f) },
                    MaterialOverride = trimMat,
                    Position = new Vector3(wx, 14.9f, wz)
                });
            }
            foreach (var (bx, bz) in new[] { (-21.0f, -21.0f), (21.0f, -21.0f), (21.0f, 21.0f), (-21.0f, 21.0f) })
            {
                root.AddChild(new MeshInstance3D
                {
                    Mesh = new CylinderMesh { TopRadius = 3.8f, BottomRadius = 4.3f, Height = 19.0f, RadialSegments = 10 },
                    MaterialOverride = wallMat,
                    Position = new Vector3(bx, 9.5f, bz)
                });
                root.AddChild(new MeshInstance3D
                {
                    Mesh = new CylinderMesh { TopRadius = 0.2f, BottomRadius = 4.6f, Height = 7.5f, RadialSegments = 10 },
                    MaterialOverride = roofMat,
                    Position = new Vector3(bx, 22.7f, bz)
                });
            }
        }

        float mountR = isCmd ? 25.0f : 18.0f;
        float mountY = isCmd ? 23.3f : 21.8f;
        var mounts = new Node3D[4];
        Vector3[] mountPos =
        {
            new(0, mountY, -mountR), // North (core +y -> godot -z)
            new(mountR, mountY, 0),  // East
            new(0, mountY, mountR),  // South
            new(-mountR, mountY, 0)  // West
        };
        for (int i = 0; i < 4; i++)
        {
            var pad = new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = isCmd ? 5.8f : 5.0f, BottomRadius = isCmd ? 6.6f : 5.6f, Height = isCmd ? 23.3f : 2.6f, RadialSegments = 10 },
                MaterialOverride = trimMat,
                Position = isCmd ? new Vector3(mountPos[i].X, 11.65f, mountPos[i].Z) : mountPos[i] - new Vector3(0, 1.3f, 0)
            };
            root.AddChild(pad);
            var m = new Node3D { Position = mountPos[i] };
            root.AddChild(m);
            mounts[i] = m;
        }

        // Warm braziers flanking the Keep crest
        var ember = new StandardMaterial3D { AlbedoColor = new Color(1.0f, 0.65f, 0.20f), EmissionEnabled = true, Emission = new Color(1.0f, 0.55f, 0.14f), EmissionEnergyMultiplier = 3.0f };
        OmniLight3D MakeBrazier(Vector3 p)
        {
            root.AddChild(new MeshInstance3D { Mesh = new SphereMesh { Radius = 1.0f, Height = 1.6f }, MaterialOverride = ember, Position = p });
            var l = new OmniLight3D { Position = p + new Vector3(0, 1.2f, 0), LightColor = new Color(1.0f, 0.66f, 0.28f), LightEnergy = 3.5f, OmniRange = 46.0f, ShadowEnabled = false };
            root.AddChild(l);
            return l;
        }

        // Boss Relic Trophies mounted atop High Keep spire shoulders (unlocked permanently on Boss kill!)
        var trophyBreaker = new Node3D { Position = new Vector3(-11.5f, 39.8f, -11.5f), Visible = false };
        trophyBreaker.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(2.8f, 2.2f, 2.8f) }, MaterialOverride = trimMat });
        trophyBreaker.AddChild(new MeshInstance3D { Mesh = new SphereMesh { Radius = 1.1f, Height = 2.2f }, MaterialOverride = ember, Position = new Vector3(0, 2.0f, 0) });
        root.AddChild(trophyBreaker);

        var trophyWarlord = new Node3D { Position = new Vector3(11.5f, 39.8f, 11.5f), Visible = false };
        trophyWarlord.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 1.4f, BottomRadius = 0.5f, Height = 4.2f, RadialSegments = 10 }, MaterialOverride = goldMat, RotationDegrees = new Vector3(0, 0, -55) });
        root.AddChild(trophyWarlord);

        var trophyTitan = new Node3D { Position = new Vector3(0, 44.5f, 0), Visible = false };
        trophyTitan.AddChild(new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = 2.1f, Height = 4.2f },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.28f, 0.90f, 1.0f), EmissionEnabled = true, Emission = new Color(0.20f, 0.80f, 1.0f), EmissionEnergyMultiplier = 3.2f }
        });
        root.AddChild(trophyTitan);

        return new KeepRig
        {
            Root = root,
            Banner = banner,
            BrazierLeft = MakeBrazier(new Vector3(-7.0f, 21.8f, -13.0f)),
            BrazierRight = MakeBrazier(new Vector3(7.0f, 21.8f, 13.0f)),
            TrebuchetMounts = mounts,
            TrophyBreaker = trophyBreaker,
            TrophyWarlord = trophyWarlord,
            TrophyTitan = trophyTitan
        };
    }

    /// <summary>Builds signature physical landmarks inside each of the 4 specialized outer wards (plus 4 Foreland Outposts and 4 Siege Camps in Commander mode).</summary>
    public static Node3D BuildDistrictLandmarks(SiegeTerrain terrain)
    {
        var root = new Node3D { Name = "DistrictLandmarks" };
        if (terrain.Mode == SiegeMode.Toybox) return root;
        var woodMat = new StandardMaterial3D { AlbedoColor = new Color(0.42f, 0.27f, 0.14f), Roughness = 0.90f };
        var stoneMat = new StandardMaterial3D { AlbedoColor = new Color(0.48f, 0.46f, 0.42f), Roughness = 0.88f };
        var darkIron = new StandardMaterial3D { AlbedoColor = new Color(0.22f, 0.23f, 0.26f), Metallic = 0.72f, Roughness = 0.42f };
        var waterMat = new StandardMaterial3D { AlbedoColor = new Color(0.14f, 0.28f, 0.34f), Roughness = 0.25f };
        var coalGlow = new StandardMaterial3D { AlbedoColor = new Color(1.0f, 0.46f, 0.12f), EmissionEnabled = true, Emission = new Color(1.0f, 0.36f, 0.06f), EmissionEnergyMultiplier = 2.8f };
        var anvilSteel = new StandardMaterial3D { AlbedoColor = new Color(0.36f, 0.38f, 0.42f), Metallic = 0.85f, Roughness = 0.32f };
        double wr = terrain.Mode == SiegeMode.Commander ? 128.0 : 92.0;

        // I Nord: Quarry Crane + stacked cut stone blocks
        var qPos = SiegeMeshBuilder.ToGodot(new Vector2d(10.0, wr), terrain.SampleHeight(10.0, wr));
        var quarry = new Node3D { Name = "QuarryCrane", Position = qPos };
        quarry.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(1.2f, 15.0f, 1.2f) }, MaterialOverride = woodMat, Position = new Vector3(0, 7.5f, 0) });
        quarry.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(12.0f, 0.9f, 0.9f) }, MaterialOverride = woodMat, Position = new Vector3(4.0f, 14.0f, 0), RotationDegrees = new Vector3(0, 0, -14) });
        quarry.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(4.5f, 3.0f, 4.5f) }, MaterialOverride = stoneMat, Position = new Vector3(-3.8f, 1.5f, 1.5f) });
        quarry.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(3.4f, 2.4f, 3.4f) }, MaterialOverride = stoneMat, Position = new Vector3(2.8f, 1.2f, -2.5f) });
        root.AddChild(quarry);

        // II Ost: Waterworks Aqueduct Arch + Waterwheel
        var wPos = SiegeMeshBuilder.ToGodot(new Vector2d(wr, 10.0), terrain.SampleHeight(wr, 10.0));
        var waterworks = new Node3D { Name = "Waterworks", Position = wPos };
        waterworks.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(3.0f, 11.0f, 3.0f) }, MaterialOverride = stoneMat, Position = new Vector3(0, 5.5f, -5.5f) });
        waterworks.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(3.0f, 11.0f, 3.0f) }, MaterialOverride = stoneMat, Position = new Vector3(0, 5.5f, 5.5f) });
        waterworks.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(3.2f, 2.2f, 14.5f) }, MaterialOverride = stoneMat, Position = new Vector3(0, 11.2f, 0) });
        waterworks.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(1.8f, 0.8f, 13.5f) }, MaterialOverride = waterMat, Position = new Vector3(0, 12.2f, 0) });
        waterworks.AddChild(new MeshInstance3D { Mesh = new TorusMesh { InnerRadius = 3.2f, OuterRadius = 4.2f, Rings = 20, RingSegments = 6 }, MaterialOverride = woodMat, Position = new Vector3(2.2f, 5.0f, 0), RotationDegrees = new Vector3(0, 0, 90) });
        root.AddChild(waterworks);

        // III Süd: Armory Forge Pavilion + Glowing Anvil Hearth
        var aPos = SiegeMeshBuilder.ToGodot(new Vector2d(-10.0, -wr), terrain.SampleHeight(-10.0, -wr));
        var armory = new Node3D { Name = "ArmoryForge", Position = aPos };
        armory.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(8.5f, 1.2f, 6.5f) }, MaterialOverride = stoneMat, Position = new Vector3(0, 0.6f, 0) });
        foreach (var (px, pz) in new[] { (-3.4f, -2.4f), (3.4f, -2.4f), (3.4f, 2.4f), (-3.4f, 2.4f) })
            armory.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.35f, BottomRadius = 0.45f, Height = 6.5f }, MaterialOverride = darkIron, Position = new Vector3(px, 3.8f, pz) });
        armory.AddChild(new MeshInstance3D { Mesh = new PrismMesh { Size = new Vector3(10.0f, 3.6f, 8.0f) }, MaterialOverride = darkIron, Position = new Vector3(0, 8.8f, 0) });
        armory.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(2.6f, 1.5f, 1.4f) }, MaterialOverride = anvilSteel, Position = new Vector3(-1.4f, 1.9f, 0) });
        armory.AddChild(new MeshInstance3D { Mesh = new SphereMesh { Radius = 1.0f, Height = 1.2f }, MaterialOverride = coalGlow, Position = new Vector3(1.8f, 1.8f, 0) });
        root.AddChild(armory);

        // IV West: Foundry Smelter Chimney + Molten Crucible
        var fPos = SiegeMeshBuilder.ToGodot(new Vector2d(-wr, -10.0), terrain.SampleHeight(-wr, -10.0));
        var foundry = new Node3D { Name = "FoundrySmelter", Position = fPos };
        foundry.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(8.0f, 6.5f, 7.5f) }, MaterialOverride = darkIron, Position = new Vector3(0, 3.25f, 0) });
        foundry.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 1.35f, BottomRadius = 2.0f, Height = 18.0f, RadialSegments = 10 }, MaterialOverride = stoneMat, Position = new Vector3(1.2f, 10.5f, 0) });
        foundry.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 1.6f, BottomRadius = 1.2f, Height = 1.0f, RadialSegments = 10 }, MaterialOverride = coalGlow, Position = new Vector3(-2.6f, 3.2f, 2.8f) });
        foundry.AddChild(new MeshInstance3D { Mesh = new SphereMesh { Radius = 1.25f, Height = 1.6f }, MaterialOverride = coalGlow, Position = new Vector3(1.2f, 19.6f, 0) });
        root.AddChild(foundry);

        if (terrain.Mode == SiegeMode.Commander)
        {
            var slateRoof = new StandardMaterial3D { AlbedoColor = new Color(0.22f, 0.25f, 0.32f), Roughness = 0.76f };
            var lumberMat = new StandardMaterial3D { AlbedoColor = new Color(0.62f, 0.44f, 0.22f), Roughness = 0.88f };
            var tentCrimson = new StandardMaterial3D { AlbedoColor = new Color(0.56f, 0.14f, 0.12f), Roughness = 0.86f };
            var tentDark = new StandardMaterial3D { AlbedoColor = new Color(0.24f, 0.20f, 0.18f), Roughness = 0.90f };

            // VI Nord-Sägewerk: Timber Sawmill Hall + Lumber Stacks + Mill Wheel
            var ocN = terrain.ForelandOutpostCenter(FlankDir.North);
            var sawmill = new Node3D { Name = "OutpostSawmill", Position = SiegeMeshBuilder.ToGodot(ocN, terrain.SampleHeight(ocN.x, ocN.y)) };
            sawmill.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(11.0f, 5.2f, 7.6f) }, MaterialOverride = woodMat, Position = new Vector3(-4.5f, 2.6f, 3.5f) });
            sawmill.AddChild(new MeshInstance3D { Mesh = new PrismMesh { Size = new Vector3(12.2f, 3.8f, 8.6f) }, MaterialOverride = slateRoof, Position = new Vector3(-4.5f, 7.1f, 3.5f) });
            sawmill.AddChild(new MeshInstance3D { Mesh = new TorusMesh { InnerRadius = 2.6f, OuterRadius = 3.5f, Rings = 18, RingSegments = 6 }, MaterialOverride = woodMat, Position = new Vector3(-10.4f, 3.4f, 3.5f), RotationDegrees = new Vector3(0, 0, 90) });
            sawmill.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(6.8f, 2.2f, 3.2f) }, MaterialOverride = lumberMat, Position = new Vector3(5.5f, 1.1f, -3.5f) });
            sawmill.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(5.4f, 1.6f, 2.8f) }, MaterialOverride = lumberMat, Position = new Vector3(5.2f, 2.9f, -3.5f) });
            root.AddChild(sawmill);

            // VII Ost-Wehrbrücke: Stone Weir Bridgehead + Sluice Pylons + Beacon Lantern
            var ocE = terrain.ForelandOutpostCenter(FlankDir.East);
            var weir = new Node3D { Name = "OutpostWeir", Position = SiegeMeshBuilder.ToGodot(ocE, terrain.SampleHeight(ocE.x, ocE.y)) };
            weir.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(4.2f, 10.5f, 4.2f) }, MaterialOverride = stoneMat, Position = new Vector3(-4.0f, 5.25f, -5.0f) });
            weir.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(4.2f, 10.5f, 4.2f) }, MaterialOverride = stoneMat, Position = new Vector3(-4.0f, 5.25f, 5.0f) });
            weir.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(4.8f, 2.4f, 15.0f) }, MaterialOverride = stoneMat, Position = new Vector3(-4.0f, 11.2f, 0.0f) });
            weir.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.9f, 5.5f, 5.6f) }, MaterialOverride = darkIron, Position = new Vector3(-4.0f, 4.2f, 0.0f) });
            weir.AddChild(new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.9f, Height = 1.4f }, MaterialOverride = coalGlow, Position = new Vector3(-4.0f, 13.0f, 0.0f) });
            root.AddChild(weir);

            // VIII Süd-Wachturm: Tall Masonry Signal Watchtower + Timber Balcony + Signal Brazier
            var ocS = terrain.ForelandOutpostCenter(FlankDir.South);
            var beacon = new Node3D { Name = "OutpostWatchBeacon", Position = SiegeMeshBuilder.ToGodot(ocS, terrain.SampleHeight(ocS.x, ocS.y)) };
            beacon.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 3.6f, BottomRadius = 4.6f, Height = 17.5f, RadialSegments = 10 }, MaterialOverride = stoneMat, Position = new Vector3(5.0f, 8.75f, 3.0f) });
            beacon.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 4.8f, BottomRadius = 4.5f, Height = 1.6f, RadialSegments = 10 }, MaterialOverride = woodMat, Position = new Vector3(5.0f, 17.8f, 3.0f) });
            beacon.AddChild(new MeshInstance3D { Mesh = new SphereMesh { Radius = 1.5f, Height = 2.2f }, MaterialOverride = coalGlow, Position = new Vector3(5.0f, 19.6f, 3.0f) });
            root.AddChild(beacon);

            // IX West-Vorwerk: Timber Palisade Redoubt + Fortified Blockhouse
            var ocW = terrain.ForelandOutpostCenter(FlankDir.West);
            var redoubt = new Node3D { Name = "OutpostRedoubt", Position = SiegeMeshBuilder.ToGodot(ocW, terrain.SampleHeight(ocW.x, ocW.y)) };
            redoubt.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(7.5f, 6.8f, 7.5f) }, MaterialOverride = woodMat, Position = new Vector3(4.0f, 3.4f, -3.5f) });
            redoubt.AddChild(new MeshInstance3D { Mesh = new PrismMesh { Size = new Vector3(8.5f, 3.4f, 8.5f) }, MaterialOverride = slateRoof, Position = new Vector3(4.0f, 8.5f, -3.5f) });
            for (int k = 0; k < 10; k++)
            {
                if (k == 2 || k == 7) continue; // leave two sally-port gaps
                double pang = k * (Math.PI * 2.0 / 10.0);
                float px = (float)(Math.Cos(pang) * 14.0);
                float pz = (float)(Math.Sin(pang) * 14.0);
                redoubt.AddChild(new MeshInstance3D
                {
                    Mesh = new BoxMesh { Size = new Vector3(6.8f, 3.8f, 0.8f) },
                    MaterialOverride = woodMat,
                    Position = new Vector3(px, 1.9f, pz),
                    Rotation = new Vector3(0, (float)(-pang + Math.PI * 0.5), 0)
                });
            }
            root.AddChild(redoubt);

            // 4 Distant Siege Encampments flanking the outer approaches at R = 392 m
            foreach (FlankDir flank in Enum.GetValues<FlankDir>())
            {
                var u = SiegeTerrain.FlankUnit(flank);
                var t = new Vector2d(-u.y, u.x);
                foreach (double side in new[] { -44.0, 44.0 })
                {
                    var campXY = u * SiegeTerrain.CommanderCampRadius + t * side;
                    double cz = terrain.SampleHeight(campXY.x, campXY.y);
                    var camp = new Node3D { Name = $"SiegeCamp_{flank}_{(side < 0 ? "L" : "R")}", Position = SiegeMeshBuilder.ToGodot(campXY, cz) };
                    for (int ti = 0; ti < 4; ti++)
                    {
                        double tang = ti * (Math.PI * 0.5) + 0.35;
                        float tx = (float)(Math.Cos(tang) * 13.0);
                        float tz = (float)(Math.Sin(tang) * 13.0);
                        camp.AddChild(new MeshInstance3D
                        {
                            Mesh = new CylinderMesh { TopRadius = 0.25f, BottomRadius = 4.6f, Height = 5.6f, RadialSegments = 8 },
                            MaterialOverride = (ti % 2 == 0) ? tentCrimson : tentDark,
                            Position = new Vector3(tx, 2.8f, tz)
                        });
                    }
                    camp.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 1.6f, BottomRadius = 2.0f, Height = 0.6f, RadialSegments = 8 }, MaterialOverride = stoneMat, Position = new Vector3(0, 0.3f, 0) });
                    camp.AddChild(new MeshInstance3D { Mesh = new SphereMesh { Radius = 1.1f, Height = 1.5f }, MaterialOverride = coalGlow, Position = new Vector3(0, 1.1f, 0) });
                    root.AddChild(camp);
                }
            }
        }

        return root;
    }

    public static Node3D BuildDistrictTowns(SiegeTerrain terrain)
    {
        var root = new Node3D { Name = "ConcentricWalledVillages" };
        var houses = new List<(Vector3 Pos, float Yaw, Vector3 Scale, bool Terracotta)>();
        var rng = new Random(unchecked((int)(terrain.Seed * 7919u + 41)));

        if (terrain.Mode == SiegeMode.Toybox)
        {
            // Cozy courtyard cottages tucked cleanly between Keep mound and single outer ring (R in [26, 36])
            for (int i = 0; i < 12; i++)
            {
                double ang = (i + 0.35 + rng.NextDouble() * 0.25) * (Math.PI * 2.0 / 12.0);
                double x = Math.Cos(ang) * (27.5 + rng.NextDouble() * 7.5);
                double y = Math.Sin(ang) * (27.5 + rng.NextDouble() * 7.5);
                if (Math.Min(Math.Abs(x), Math.Abs(y)) < 10.0) continue;
                double z = terrain.SampleHeight(x, y);
                houses.Add((SiegeMeshBuilder.ToGodot(new Vector3d(x, y, z)),
                    (float)(-ang + Math.PI * 0.5),
                    new Vector3(0.95f + (float)rng.NextDouble() * 0.25f, 0.85f + (float)rng.NextDouble() * 0.35f, 0.90f + (float)rng.NextDouble() * 0.25f),
                    rng.NextDouble() < 0.72));
            }
        }
        else if (terrain.Mode == SiegeMode.Commander)
        {
            // Grand Outer Ring wards (R in [110, 144], avoiding cardinal avenues)
            for (int i = 0; i < 104; i++)
            {
                double ang = (i + 0.30 + rng.NextDouble() * 0.35) * (Math.PI * 2.0 / 104.0);
                double rr = 110.0 + rng.NextDouble() * 34.0;
                double x = Math.Cos(ang) * rr;
                double y = Math.Sin(ang) * rr;
                if (Math.Min(Math.Abs(x), Math.Abs(y)) < 17.5) continue;
                double z = terrain.SampleHeight(x, y);
                houses.Add((SiegeMeshBuilder.ToGodot(new Vector3d(x, y, z)),
                    (float)(-ang + Math.PI * 0.5),
                    new Vector3(1.15f + (float)rng.NextDouble() * 0.55f, 1.0f + (float)rng.NextDouble() * 0.75f, 1.05f + (float)rng.NextDouble() * 0.45f),
                    rng.NextDouble() < 0.74));
            }

            // Expanded Middle Terraced Ring (R in [57, 86])
            for (int i = 0; i < 52; i++)
            {
                double ang = (i + 0.25 + rng.NextDouble() * 0.40) * (Math.PI * 2.0 / 52.0);
                double rr = 57.0 + rng.NextDouble() * 29.0;
                double x = Math.Cos(ang) * rr;
                double y = Math.Sin(ang) * rr;
                if (Math.Min(Math.Abs(x), Math.Abs(y)) < 15.0) continue;
                double z = terrain.SampleHeight(x, y);
                houses.Add((SiegeMeshBuilder.ToGodot(new Vector3d(x, y, z)),
                    (float)(-ang + Math.PI * 0.5),
                    new Vector3(1.25f + (float)rng.NextDouble() * 0.45f, 1.2f + (float)rng.NextDouble() * 0.75f, 1.15f + (float)rng.NextDouble() * 0.45f),
                    rng.NextDouble() < 0.50));
            }

            // Countryside Foreland Hamlets & Farmsteads (R in [222, 344], clear of roads, streams, reservoirs, and outposts)
            for (int i = 0; i < 56; i++)
            {
                double ang = (i + 0.20 + rng.NextDouble() * 0.55) * (Math.PI * 2.0 / 56.0);
                double rr = 224.0 + rng.NextDouble() * 118.0;
                double x = Math.Cos(ang) * rr;
                double y = Math.Sin(ang) * rr;
                if (Math.Min(Math.Abs(x), Math.Abs(y)) < 26.0) continue;
                if (terrain.InReservoir(x, y)) continue;
                bool nearOutpost = false;
                foreach (FlankDir f in Enum.GetValues<FlankDir>())
                {
                    if ((terrain.ForelandOutpostCenter(f) - new Vector2d(x, y)).LengthSquared < 24.0 * 24.0)
                    {
                        nearOutpost = true;
                        break;
                    }
                }
                if (nearOutpost) continue;
                double z = terrain.SampleHeight(x, y);
                if (z < 2.85 || z > 11.0) continue; // skip stream channels and steep reservoir dams
                houses.Add((SiegeMeshBuilder.ToGodot(new Vector3d(x, y, z)),
                    (float)(rng.NextDouble() * Math.PI * 2.0),
                    new Vector3(1.05f + (float)rng.NextDouble() * 0.45f, 0.90f + (float)rng.NextDouble() * 0.45f, 1.0f + (float)rng.NextDouble() * 0.45f),
                    rng.NextDouble() < 0.82));
            }
        }
        else
        {
            // Outer ring half-timbered districts (R in [80, 102], avoiding the 4 cardinal road lanes!)
            for (int i = 0; i < 64; i++)
            {
                double ang = (i + 0.35 + rng.NextDouble() * 0.3) * (Math.PI * 2.0 / 64.0);
                double x = Math.Cos(ang) * (82.0 + rng.NextDouble() * 19.0);
                double y = Math.Sin(ang) * (82.0 + rng.NextDouble() * 19.0);
                if (Math.Min(Math.Abs(x), Math.Abs(y)) < 15.0) continue; // keep cardinal roads clear
                double z = terrain.SampleHeight(x, y);
                houses.Add((SiegeMeshBuilder.ToGodot(new Vector3d(x, y, z)),
                    (float)(-ang + Math.PI * 0.5),
                    new Vector3(1.1f + (float)rng.NextDouble() * 0.5f, 0.95f + (float)rng.NextDouble() * 0.7f, 1.0f + (float)rng.NextDouble() * 0.4f),
                    rng.NextDouble() < 0.74));
            }

            // Middle terraced ring town (R in [43, 57])
            for (int i = 0; i < 28; i++)
            {
                double ang = (i + 0.25 + rng.NextDouble() * 0.4) * (Math.PI * 2.0 / 28.0);
                double x = Math.Cos(ang) * (44.0 + rng.NextDouble() * 12.0);
                double y = Math.Sin(ang) * (44.0 + rng.NextDouble() * 12.0);
                if (Math.Min(Math.Abs(x), Math.Abs(y)) < 13.0) continue;
                double z = terrain.SampleHeight(x, y);
                houses.Add((SiegeMeshBuilder.ToGodot(new Vector3d(x, y, z)),
                    (float)(-ang + Math.PI * 0.5),
                    new Vector3(1.2f + (float)rng.NextDouble() * 0.4f, 1.15f + (float)rng.NextDouble() * 0.7f, 1.1f + (float)rng.NextDouble() * 0.4f),
                    rng.NextDouble() < 0.52));
            }
        }

        var archetypes = SiegeArchitecture.GetHouseArchetypes();
        var buckets = Enumerable.Range(0, archetypes.Count)
            .Select(_ => (Terra: new List<(Vector3 Pos, float Yaw, Vector3 Scale)>(), Slate: new List<(Vector3 Pos, float Yaw, Vector3 Scale)>()))
            .ToArray();

        for (int i = 0; i < houses.Count; i++)
        {
            var h = houses[i];
            int v = i % archetypes.Count;
            if (h.Terracotta) buckets[v].Terra.Add((h.Pos, h.Yaw, h.Scale));
            else buckets[v].Slate.Add((h.Pos, h.Yaw, h.Scale));
        }

        for (int v = 0; v < archetypes.Count; v++)
        {
            var arch = archetypes[v];
            var all = buckets[v].Terra.Concat(buckets[v].Slate).ToList();
            if (all.Count == 0) continue;

            var bodyMat = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.62f, 0.56f, 0.47f),
                Roughness = 0.90f,
                AOEnabled = arch.Body.BakeOk && arch.Body.HasUvs,
                AOTexture = arch.Body.BakeOk && arch.Body.HasUvs ? SiegeMeshBuilder.CreateAoTexture(arch.Body) : null,
                AOLightAffect = 0.70f
            };
            var bodyMm = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                Mesh = SiegeMeshBuilder.BuildTexturedMesh(arch.Body.Mesh, arch.Body.HasUvs),
                InstanceCount = all.Count
            };
            for (int i = 0; i < all.Count; i++)
            {
                var h = all[i];
                bodyMm.SetInstanceTransform(i, new Transform3D(Basis.Identity.Rotated(Vector3.Up, h.Yaw).Scaled(h.Scale), h.Pos));
            }
            root.AddChild(new MultiMeshInstance3D { Multimesh = bodyMm, MaterialOverride = bodyMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.On });

            var roofMesh = SiegeMeshBuilder.BuildTexturedMesh(arch.Roof.Mesh, arch.Roof.HasUvs);
            var roofAo = arch.Roof.BakeOk && arch.Roof.HasUvs ? SiegeMeshBuilder.CreateAoTexture(arch.Roof) : null;

            void AddRoofBatch(List<(Vector3 Pos, float Yaw, Vector3 Scale)> list, Color albedo, float rough)
            {
                if (list.Count == 0) return;
                var mat = new StandardMaterial3D
                {
                    AlbedoColor = albedo,
                    Roughness = rough,
                    AOEnabled = roofAo != null,
                    AOTexture = roofAo,
                    AOLightAffect = 0.65f
                };
                var mm = new MultiMesh
                {
                    TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                    Mesh = roofMesh,
                    InstanceCount = list.Count
                };
                for (int i = 0; i < list.Count; i++)
                {
                    var h = list[i];
                    mm.SetInstanceTransform(i, new Transform3D(Basis.Identity.Rotated(Vector3.Up, h.Yaw).Scaled(h.Scale), h.Pos));
                }
                root.AddChild(new MultiMeshInstance3D { Multimesh = mm, MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.On });
            }

            AddRoofBatch(buckets[v].Terra, new Color(0.45f, 0.24f, 0.17f), 0.80f);
            AddRoofBatch(buckets[v].Slate, new Color(0.24f, 0.25f, 0.30f), 0.76f);
        }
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
                Mesh = new CylinderMesh { TopRadius = 3.2f, BottomRadius = 4.0f, Height = 1.0f, RadialSegments = 12 },
                MaterialOverride = stoneMat,
                Position = new Vector3(0, 0.5f, 0)
            });
            root.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.25f, BottomRadius = 0.35f, Height = 20.0f, RadialSegments = 8 },
                MaterialOverride = poleMat,
                Position = new Vector3(0, 10.0f, 0)
            });

            var ringMat = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                AlbedoColor = new Color(0.20f, 0.62f, 1.0f, 0.65f),
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha
            };
            root.AddChild(new MeshInstance3D
            {
                Mesh = new TorusMesh { InnerRadius = (float)d.CaptureRadius - 1.2f, OuterRadius = (float)d.CaptureRadius, Rings = 40, RingSegments = 6 },
                MaterialOverride = ringMat,
                Position = new Vector3(0, 0.55f, 0)
            });

            var flagMat = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.18f, 0.56f, 0.96f),
                EmissionEnabled = true,
                Emission = new Color(0.12f, 0.42f, 0.84f),
                EmissionEnergyMultiplier = 0.55f,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled
            };
            var cloth = new MeshInstance3D
            {
                Mesh = new BoxMesh { Size = new Vector3(8.5f, 4.8f, 0.25f) },
                MaterialOverride = flagMat,
                Position = new Vector3(4.5f, 17.5f, 0)
            };
            root.AddChild(cloth);

            list.Add(new DistrictFlagRig { DistrictId = d.Id, Root = root, FlagCloth = cloth, FlagMat = flagMat, RingMat = ringMat });
        }
        return list;
    }

    public static Node3D BuildTowerRoofCap(Vector3 topWorldPos, Color roofColor)
    {
        var root = new Node3D { Position = topWorldPos };
        var capPkg = SiegeArchitecture.GetTowerRoofCapPackage();
        var roofMat = new StandardMaterial3D
        {
            AlbedoColor = roofColor,
            Roughness = 0.72f,
            AOEnabled = capPkg.BakeOk && capPkg.HasUvs,
            AOTexture = capPkg.BakeOk && capPkg.HasUvs ? SiegeMeshBuilder.CreateAoTexture(capPkg) : null,
            AOLightAffect = 0.65f
        };
        var trimMat = new StandardMaterial3D { AlbedoColor = new Color(0.68f, 0.55f, 0.28f), Metallic = 0.5f, Roughness = 0.35f };
        root.AddChild(new MeshInstance3D
        {
            Mesh = SiegeMeshBuilder.BuildTexturedMesh(capPkg.Mesh, capPkg.HasUvs),
            MaterialOverride = roofMat,
            Position = Vector3.Zero
        });
        root.AddChild(new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = 0.65f, Height = 1.3f },
            MaterialOverride = trimMat,
            Position = new Vector3(0, (float)capPkg.Mesh.CachedBounds.Height + 0.25f, 0)
        });
        return root;
    }

    /// <summary>Diagonal timber/iron cross-brace frame attached to repaired buttress patches so scars read immediately from above.</summary>
    public static Node3D BuildRepairCrossBrace(WallBlock block)
    {
        var c = block.Bounds.Center;
        double r = c.xy.Length;
        var radial = r > 0.5 ? c.xy / r : new Vector2d(0, 1);
        var outward = SiegeMeshBuilder.ToGodot(new Vector3d(radial.x, radial.y, 0.0)).Normalized();
        var root = new Node3D
        {
            Position = SiegeMeshBuilder.ToGodot(new Vector3d(c.x + radial.x * 4.05, c.y + radial.y * 4.05, c.z))
        };
        float yaw = Mathf.Atan2(outward.X, outward.Z);
        root.Rotation = new Vector3(0, yaw, 0);

        var beamMat = block.IsBasalt
            ? new StandardMaterial3D { AlbedoColor = new Color(0.56f, 0.44f, 0.22f), Metallic = 0.55f, Roughness = 0.40f }
            : new StandardMaterial3D { AlbedoColor = new Color(0.28f, 0.17f, 0.09f), Roughness = 0.88f };
        var ironMat = new StandardMaterial3D { AlbedoColor = new Color(0.16f, 0.17f, 0.20f), Metallic = 0.72f, Roughness = 0.42f };

        root.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.55f, 9.2f, 0.50f) }, MaterialOverride = beamMat, RotationDegrees = new Vector3(0, 0, 36) });
        root.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.55f, 9.2f, 0.50f) }, MaterialOverride = beamMat, RotationDegrees = new Vector3(0, 0, -36) });
        root.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(8.2f, 0.55f, 0.56f) }, MaterialOverride = ironMat, Position = new Vector3(0, 2.2f, 0.05f) });
        root.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(8.2f, 0.55f, 0.56f) }, MaterialOverride = ironMat, Position = new Vector3(0, -2.2f, 0.05f) });
        return root;
    }

    public static ScenerySet BuildScenery(SiegeTerrain terrain, SiegeWater water)
    {
        var root = new Node3D { Name = "AlpineForest" };
        var rng = new Random(unchecked((int)(terrain.Seed * 9199u + 7)));
        var trees = new List<(Vector2d, double, double, double)>();
        var rocks = new List<(Vector2d, double, double, double)>();

        bool ClearOfWater(double x, double y, double pad)
        {
            if (terrain.InReservoir(x, y)) return false;
            double r = Math.Sqrt(x * x + y * y);
            if (r >= terrain.ActiveMoatInnerR - pad && r <= terrain.ActiveMoatOuterR + pad) return false;
            return water.SampleDepth(x, y) < 0.08;
        }

        bool isCmd = terrain.Mode == SiegeMode.Commander;
        double maxCoord = isCmd ? 452.0 : terrain.Mode == SiegeMode.Toybox ? 148.0 : 238.0;
        double minTreeR = isCmd ? 204.0 : terrain.Mode == SiegeMode.Toybox ? 72.0 : 146.0;
        double roadGap = isCmd ? 30.0 : terrain.Mode == SiegeMode.Toybox ? 16.0 : 26.0;
        int targetTrees = isCmd ? 540 : terrain.Mode == SiegeMode.Toybox ? 130 : 280;
        int targetRocks = isCmd ? 260 : terrain.Mode == SiegeMode.Toybox ? 70 : 160;
        int maxTreeTries = isCmd ? 3600 : 1800;
        int maxRockTries = isCmd ? 1600 : 900;

        bool ClearOfOutpost(double x, double y, double pad)
        {
            if (!isCmd) return true;
            var pt = new Vector2d(x, y);
            foreach (FlankDir f in Enum.GetValues<FlankDir>())
            {
                if ((terrain.ForelandOutpostCenter(f) - pt).LengthSquared < pad * pad)
                    return false;
            }
            return true;
        }

        for (int tries = 0; tries < maxTreeTries && trees.Count < targetTrees; tries++)
        {
            double x = (rng.NextDouble() * 2.0 - 1.0) * maxCoord;
            double y = (rng.NextDouble() * 2.0 - 1.0) * maxCoord;
            double r = Math.Sqrt(x * x + y * y);
            if (r < minTreeR) continue;
            if (Math.Min(Math.Abs(x), Math.Abs(y)) < roadGap && r < maxCoord - 10.0) continue;
            if (!ClearOfWater(x, y, 6.0) || !ClearOfOutpost(x, y, 26.0)) continue;
            double z = terrain.SampleHeight(x, y);
            if (z < 1.8) continue;
            trees.Add((new Vector2d(x, y), z, 2.4 + rng.NextDouble() * 1.4, rng.NextDouble() * Math.PI * 2.0));
        }

        for (int tries = 0; tries < maxRockTries && rocks.Count < targetRocks; tries++)
        {
            double x = (rng.NextDouble() * 2.0 - 1.0) * maxCoord;
            double y = (rng.NextDouble() * 2.0 - 1.0) * maxCoord;
            double r = Math.Sqrt(x * x + y * y);
            if (r < minTreeR - 2.0) continue;
            if (!ClearOfWater(x, y, 4.0) || !ClearOfOutpost(x, y, 20.0)) continue;
            double z = terrain.SampleHeight(x, y);
            rocks.Add((new Vector2d(x, y), z, 2.2 + rng.NextDouble() * 2.4, rng.NextDouble() * Math.PI * 2.0));
        }

        var trunkMat = new StandardMaterial3D { AlbedoColor = new Color(0.28f, 0.19f, 0.12f), Roughness = 0.94f };
        var pineLowMat = new StandardMaterial3D { AlbedoColor = new Color(0.11f, 0.18f, 0.11f), Roughness = 0.88f };
        var pineMidMat = new StandardMaterial3D { AlbedoColor = new Color(0.14f, 0.21f, 0.13f), Roughness = 0.86f };
        var pineTopMat = new StandardMaterial3D { AlbedoColor = new Color(0.18f, 0.25f, 0.15f), Roughness = 0.84f };
        var rockMat = new StandardMaterial3D { AlbedoColor = new Color(0.42f, 0.41f, 0.39f), Roughness = 0.94f };

        MultiMeshInstance3D MakeMm(Mesh m, Material mat, int count)
        {
            var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = m, InstanceCount = count };
            var inst = new MultiMeshInstance3D { Multimesh = mm, MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.On };
            root.AddChild(inst);
            return inst;
        }

        var set = new ScenerySet
        {
            Root = root,
            Trunks = MakeMm(new CylinderMesh { TopRadius = 0.24f, BottomRadius = 0.38f, Height = 2.6f, RadialSegments = 6 }, trunkMat, trees.Count),
            FoliageLow = MakeMm(new CylinderMesh { TopRadius = 0.15f, BottomRadius = 2.15f, Height = 3.2f, RadialSegments = 7 }, pineLowMat, trees.Count),
            FoliageMid = MakeMm(new CylinderMesh { TopRadius = 0.12f, BottomRadius = 1.65f, Height = 2.8f, RadialSegments = 7 }, pineMidMat, trees.Count),
            FoliageTop = MakeMm(new CylinderMesh { TopRadius = 0.04f, BottomRadius = 1.15f, Height = 2.4f, RadialSegments = 7 }, pineTopMat, trees.Count),
            Boulders = MakeMm(new SphereMesh { Radius = 1.0f, Height = 1.6f, RadialSegments = 6, Rings = 4 }, rockMat, rocks.Count),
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
            var (pos, _, sc, yaw) = set.Trees[i];
            double z = terrain.SampleHeight(pos.x, pos.y);
            var gp = SiegeMeshBuilder.ToGodot(pos, z);
            float f = (float)sc;
            var basis = Basis.Identity.Rotated(Vector3.Up, (float)yaw).Scaled(new Vector3(f, f, f));
            set.Trunks.Multimesh.SetInstanceTransform(i, new Transform3D(basis, gp + new Vector3(0, 1.2f * f, 0)));
            set.FoliageLow.Multimesh.SetInstanceTransform(i, new Transform3D(basis, gp + new Vector3(0, 2.7f * f, 0)));
            set.FoliageMid.Multimesh.SetInstanceTransform(i, new Transform3D(basis, gp + new Vector3(0, 4.4f * f, 0)));
            set.FoliageTop.Multimesh.SetInstanceTransform(i, new Transform3D(basis, gp + new Vector3(0, 5.9f * f, 0)));
        }
        for (int i = 0; i < set.Rocks.Count; i++)
        {
            var (pos, _, sc, yaw) = set.Rocks[i];
            double z = terrain.SampleHeight(pos.x, pos.y);
            var gp = SiegeMeshBuilder.ToGodot(pos, z);
            float f = (float)sc;
            var basis = Basis.Identity.Rotated(Vector3.Up, (float)yaw).Scaled(new Vector3(f * 1.15f, f * 0.72f, f * 0.92f));
            set.Boulders.Multimesh.SetInstanceTransform(i, new Transform3D(basis, gp + new Vector3(0, 0.2f * f, 0)));
        }
    }
}
