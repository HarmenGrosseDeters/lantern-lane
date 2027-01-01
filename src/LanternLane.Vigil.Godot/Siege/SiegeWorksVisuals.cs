using Godot;
using g3;
using LanternLane.Vigil.Core.Siege;

namespace LanternLane.Vigil.Godot.Siege;

/// <summary>
/// 3D world presentation for <see cref="SiegeMode.SiegeWorks"/>:
///   - trench-head stakes/beacons and boss-engine markers,
///   - glowing ground Herald intent arrows pointing toward active gates,
///   - enemy camp Resolve signs (banners, active campfires, deserters — no raw numbers),
///   - 10 fixed Build Spot structures reflecting Path A / Path B upgrades.
/// </summary>
public sealed class SiegeWorksVisuals
{
    private readonly Node3D root = new() { Name = "SiegeWorksOverlay" };
    private readonly List<MeshInstance3D> dynamicNodes = new();
    private readonly List<Node3D> campBannerPoles = new();
    private readonly List<MeshInstance3D> campFires = new();
    private readonly List<Node3D> campDeserters = new();
    private readonly List<Node3D> buildSpotMarkers = new();
    private readonly List<BuildSpotPath> lastSpotPaths = new();
    private double lastResolveBanner = -1.0;
    private int lastFires = -1;
    private int lastDeserters = -1;
    private int lastDynamicHash;
    private bool initialized;

    private readonly StandardMaterial3D stakeAmber = new() { AlbedoColor = new Color(0.96f, 0.68f, 0.22f), EmissionEnabled = true, Emission = new Color(0.95f, 0.56f, 0.14f), EmissionEnergyMultiplier = 1.8f };
    private readonly StandardMaterial3D stakeBlue = new() { AlbedoColor = new Color(0.24f, 0.72f, 0.98f), EmissionEnabled = true, Emission = new Color(0.20f, 0.62f, 0.96f), EmissionEnergyMultiplier = 1.6f };
    private readonly StandardMaterial3D stakeDark = new() { AlbedoColor = new Color(0.36f, 0.30f, 0.24f), Roughness = 0.92f };
    private readonly StandardMaterial3D bossRed = new() { AlbedoColor = new Color(0.98f, 0.20f, 0.16f), EmissionEnabled = true, Emission = new Color(1.0f, 0.22f, 0.14f), EmissionEnergyMultiplier = 2.8f };
    private readonly StandardMaterial3D arrowGlow = new() { AlbedoColor = new Color(1.0f, 0.78f, 0.26f, 0.85f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };
    private readonly StandardMaterial3D campBannerMat = new() { AlbedoColor = new Color(0.76f, 0.14f, 0.12f), Roughness = 0.80f };
    private readonly StandardMaterial3D campPoleMat = new() { AlbedoColor = new Color(0.28f, 0.20f, 0.14f), Roughness = 0.90f };
    private readonly StandardMaterial3D fireMat = new() { AlbedoColor = new Color(1.0f, 0.52f, 0.12f), EmissionEnabled = true, Emission = new Color(1.0f, 0.42f, 0.08f), EmissionEnergyMultiplier = 3.0f };
    private readonly StandardMaterial3D deserterMat = new() { AlbedoColor = new Color(0.45f, 0.40f, 0.38f), Roughness = 0.85f };
    private readonly StandardMaterial3D spotEmptyMat = new() { AlbedoColor = new Color(0.68f, 0.66f, 0.60f), Roughness = 0.85f };
    private readonly StandardMaterial3D spotAMat = new() { AlbedoColor = new Color(0.24f, 0.68f, 0.96f), EmissionEnabled = true, Emission = new Color(0.18f, 0.52f, 0.88f), EmissionEnergyMultiplier = 0.9f };
    private readonly StandardMaterial3D spotBMat = new() { AlbedoColor = new Color(0.96f, 0.58f, 0.18f), EmissionEnabled = true, Emission = new Color(0.95f, 0.42f, 0.10f), EmissionEnergyMultiplier = 1.1f };

    public Node3D Root => root;

    public void Clear()
    {
        foreach (var child in root.GetChildren())
            child.QueueFree();
        dynamicNodes.Clear();
        campBannerPoles.Clear();
        campFires.Clear();
        campDeserters.Clear();
        buildSpotMarkers.Clear();
        lastSpotPaths.Clear();
        lastResolveBanner = -1.0;
        lastFires = -1;
        lastDeserters = -1;
        lastDynamicHash = 0;
        initialized = false;
    }

    public void Sync(SiegeSimulation sim, SiegeEnvironmentBuilder.KeepRig? keepRig)
    {
        var works = sim.Works;
        if (works == null) return;

        if (!initialized)
        {
            BuildStaticCampAndSpots(sim, works);
            initialized = true;
        }

        // Update Enemy Camp Resolve signs (banner heights, active campfires, deserter markers)
        var camp = works.GetCampVisualState();
        if (Math.Abs(camp.BannerFraction - lastResolveBanner) > 0.01)
        {
            lastResolveBanner = camp.BannerFraction;
            float s = (float)Math.Clamp(0.2 + camp.BannerFraction * 0.9, 0.2, 1.1);
            foreach (var pole in campBannerPoles)
                pole.Scale = new Vector3(1f, s, 1f);
        }
        if (camp.ActiveFires != lastFires)
        {
            lastFires = camp.ActiveFires;
            for (int i = 0; i < campFires.Count; i++)
                campFires[i].Visible = (i % 6) < camp.ActiveFires;
        }
        if (camp.DeserterCount != lastDeserters)
        {
            lastDeserters = camp.DeserterCount;
            for (int i = 0; i < campDeserters.Count; i++)
                campDeserters[i].Visible = (i % 8) < camp.DeserterCount;
        }

        // Update Keep Morale banner tint & gentle scale
        if (keepRig?.Banner != null)
        {
            float mf = (float)Math.Clamp(works.GarrisonMorale / 100.0, 0.0, 1.0);
            Color mCol = mf > 0.55f ? new Color(0.22f, 0.56f, 0.94f)
                : mf > 0.30f ? new Color(0.92f, 0.66f, 0.18f)
                : new Color(0.76f, 0.18f, 0.16f);
            foreach (var ch in keepRig.Banner.GetChildren())
                if (ch is MeshInstance3D mi && mi.Name == "BannerCloth" && mi.MaterialOverride is StandardMaterial3D bm && bm.AlbedoColor != mCol)
                    bm.AlbedoColor = mCol;
            keepRig.Banner.Scale = new Vector3(1f, 0.55f + mf * 0.55f, 1f);
        }

        // Update 10 Build Spot structures when upgraded
        for (int i = 0; i < works.BuildSpots.Count && i < buildSpotMarkers.Count; i++)
        {
            var curPath = works.BuildSpots[i].ChosenPath;
            if (lastSpotPaths[i] == curPath) continue;
            lastSpotPaths[i] = curPath;
            RebuildSpotMesh(buildSpotMarkers[i], curPath);
        }

        // Rebuild dynamic trench-head beacons, boss markers, and Herald intent arrows when state changes
        int hash = works.Trenches.Count * 397;
        foreach (var tr in works.Trenches)
        {
            hash = HashCode.Combine(
                hash,
                tr.Id,
                tr.CompletedSegments,
                tr.Active,
                tr.Flooded,
                tr.Collapsed,
                HashCode.Combine(tr.BossKind, tr.BossDestroyed),
                HashCode.Combine((int)Math.Round(tr.HeadXY.x * 0.5), (int)Math.Round(tr.HeadXY.y * 0.5)));
        }
        if (hash != lastDynamicHash)
        {
            lastDynamicHash = hash;
            RebuildTrenchMarkers(sim, works);
        }
    }

    private void BuildStaticCampAndSpots(SiegeSimulation sim, SiegeWorksState works)
    {
        // Enemy camp banners, campfires, and deserter figures on 4 flanks (R = 352 m)
        foreach (FlankDir f in Enum.GetValues<FlankDir>())
        {
            var u = SiegeTerrain.FlankUnit(f);
            var t = new Vector2d(-u.y, u.x);
            var centerXY = u * 352.0;
            double cz = sim.Terrain.SampleHeight(centerXY.x, centerXY.y);

            // Tall crimson banner pole
            var pole = new Node3D { Position = SiegeMeshBuilder.ToGodot(centerXY, cz) };
            pole.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.45f, BottomRadius = 0.65f, Height = 26f, RadialSegments = 6 }, MaterialOverride = campPoleMat, Position = new Vector3(0, 13f, 0) });
            pole.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(9.5f, 5.2f, 0.5f) }, MaterialOverride = campBannerMat, Position = new Vector3(4.8f, 22.5f, 0) });
            root.AddChild(pole);
            campBannerPoles.Add(pole);

            // 6 campfires around the camp
            for (int i = 0; i < 6; i++)
            {
                var fxy = centerXY + t * ((i - 2.5) * 14.0) - u * 12.0;
                double fz = sim.Terrain.SampleHeight(fxy.x, fxy.y);
                var fire = new MeshInstance3D
                {
                    Mesh = new SphereMesh { Radius = 1.6f, Height = 2.6f, RadialSegments = 8, Rings = 5 },
                    MaterialOverride = fireMat,
                    Position = SiegeMeshBuilder.ToGodot(fxy, fz + 1.2)
                };
                root.AddChild(fire);
                campFires.Add(fire);
            }

            // Up to 8 deserter markers trailing outward from camp as Resolve falls
            for (int i = 0; i < 8; i++)
            {
                var dxy = centerXY + u * (18.0 + i * 7.5) + t * ((i % 2 == 0 ? 1 : -1) * 9.0);
                double dz = sim.Terrain.SampleHeight(dxy.x, dxy.y);
                var dNode = new Node3D { Position = SiegeMeshBuilder.ToGodot(dxy, dz), Visible = false };
                dNode.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.6f, BottomRadius = 0.9f, Height = 3.2f, RadialSegments = 6 }, MaterialOverride = deserterMat, Position = new Vector3(0, 1.6f, 0) });
                root.AddChild(dNode);
                campDeserters.Add(dNode);
            }
        }

        // 10 Fixed Build Spot markers
        foreach (var spot in works.BuildSpots)
        {
            double sz = sim.Terrain.SampleHeight(spot.PosXY.x, spot.PosXY.y);
            var marker = new Node3D { Name = $"BuildSpot_{spot.Index}", Position = SiegeMeshBuilder.ToGodot(spot.PosXY, sz) };
            RebuildSpotMesh(marker, spot.ChosenPath);
            root.AddChild(marker);
            buildSpotMarkers.Add(marker);
            lastSpotPaths.Add(spot.ChosenPath);
        }
    }

    private void RebuildSpotMesh(Node3D marker, BuildSpotPath path)
    {
        foreach (var ch in marker.GetChildren())
            ch.QueueFree();

        if (path == BuildSpotPath.None)
        {
            marker.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 5.5f, BottomRadius = 6.2f, Height = 1.2f, RadialSegments = 8 }, MaterialOverride = spotEmptyMat, Position = new Vector3(0, 0.6f, 0) });
            return;
        }

        var mat = path == BuildSpotPath.PathA ? spotAMat : spotBMat;
        marker.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 6.2f, BottomRadius = 7.2f, Height = 2.6f, RadialSegments = 8 }, MaterialOverride = mat, Position = new Vector3(0, 1.3f, 0) });
        marker.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(5.0f, 8.5f, 5.0f) }, MaterialOverride = mat, Position = new Vector3(0, 5.8f, 0) });
        marker.AddChild(new MeshInstance3D { Mesh = new PrismMesh { Size = new Vector3(6.4f, 4.0f, 6.4f) }, MaterialOverride = mat, Position = new Vector3(0, 12.0f, 0) });
    }

    private void RebuildTrenchMarkers(SiegeSimulation sim, SiegeWorksState works)
    {
        foreach (var n in dynamicNodes)
            n.QueueFree();
        dynamicNodes.Clear();

        foreach (var tr in works.Trenches)
        {
            double hz = sim.Terrain.SampleHeight(tr.HeadXY.x, tr.HeadXY.y);
            var mat = tr.Flooded ? stakeBlue : tr.Collapsed ? stakeDark : stakeAmber;
            var beacon = new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 1.4f, BottomRadius = 2.6f, Height = tr.Active ? 9.5f : 4.5f, RadialSegments = 8 },
                MaterialOverride = mat,
                Position = SiegeMeshBuilder.ToGodot(tr.HeadXY, hz + (tr.Active ? 4.75 : 2.25))
            };
            root.AddChild(beacon);
            dynamicNodes.Add(beacon);

            // Boss siege engine marker above lead trench head
            if (tr.BossKind != TrenchBossKind.None && !tr.BossDestroyed)
            {
                var bossOrb = new MeshInstance3D
                {
                    Mesh = new SphereMesh { Radius = 3.8f, Height = 7.6f, RadialSegments = 10, Rings = 6 },
                    MaterialOverride = bossRed,
                    Position = SiegeMeshBuilder.ToGodot(tr.HeadXY, hz + 14.5)
                };
                root.AddChild(bossOrb);
                dynamicNodes.Add(bossOrb);
            }

            // Glowing ground Herald intent arrows along remaining sap segments
            if (tr.Active && tr.Segments.Count >= 2)
            {
                int startSeg = Math.Clamp(tr.CompletedSegments, 0, tr.Segments.Count - 2);
                for (int s = startSeg; s < tr.Segments.Count - 1; s++)
                {
                    var a = s == startSeg ? tr.HeadXY : tr.Segments[s];
                    var b = tr.Segments[s + 1];
                    var mid = Vector2d.Lerp(a, b, 0.5);
                    double len = a.Distance(b);
                    if (len < 1.0) continue;
                    double mz = sim.Terrain.SampleHeight(mid.x, mid.y) + 1.1;
                    var dir = b - a;
                    float yaw = (float)Math.Atan2(dir.x, -dir.y);
                    var arrow = new MeshInstance3D
                    {
                        Mesh = new BoxMesh { Size = new Vector3(2.2f, 0.45f, (float)Math.Max(2.0, len * 0.78)) },
                        MaterialOverride = arrowGlow,
                        Position = SiegeMeshBuilder.ToGodot(mid, mz),
                        Rotation = new Vector3(0f, yaw, 0f)
                    };
                    root.AddChild(arrow);
                    dynamicNodes.Add(arrow);
                }
            }
        }
    }
}
