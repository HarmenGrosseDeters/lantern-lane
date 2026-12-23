using Godot;
using g3;
using LanternLane.Vigil.Core.Villa;
using LanternLane.Vigil.Godot.Room3D;
using LanternLane.Vigil.Godot.Villa.Furnish;

namespace LanternLane.Vigil.Godot.Villa;

/// <summary>
/// The furnished Library: the plan of <see cref="LibraryFurnisher"/> turned into one mesh per material, plus what moves:
/// curtains that sway, the pendulum of the clock, the fire, dust in the moonlight, loose pages that lift when somebody
/// dodges past, and four weak warm lamps. Everything runs on the clock of the rules (<see cref="Step"/>), so the same fight
/// moment looks the same every time.
/// </summary>
public sealed partial class LibraryFurnishing : Node3D
{
    private sealed class Sink : IFurnishSink
    {
        public readonly Dictionary<(FurnishLayer Layer, int Bound), MeshBin> Bins = new();
        private readonly Dictionary<FurnishLayer, Vector3d> pivots = new();
        private int bound = -1;

        public void Pivot(FurnishLayer layer, Vector3d origin) => pivots[layer] = origin;
        public void Bind(int obstacleId) => bound = obstacleId;

        private MeshBin Bin(FurnishLayer layer)
        {
            if (!Bins.TryGetValue((layer, bound), out var bin)) Bins[(layer, bound)] = bin = new MeshBin();
            return bin;
        }

        private Vector3d Rel(FurnishLayer layer, Vector3d p) => pivots.TryGetValue(layer, out var o) ? p - o : p;
        private static Color Col(Tint t) => new(t.R, t.G, t.B, t.A);

        public void Tri(FurnishLayer layer, Vector3d a, Vector3d b, Vector3d c, Vector3d outward, Tint ca, Tint cb, Tint cc, string tag)
        {
            if (layer == FurnishLayer.Page) return;
            Bin(layer).Tri(Rel(layer, a), Rel(layer, b), Rel(layer, c), outward, Col(ca), Col(cb), Col(cc));
        }

        public void Prism(FurnishLayer layer, IReadOnlyList<Vector2d> ring, double z0, double z1, Tint col, string tag, bool bottom = false)
        {
            if (layer == FurnishLayer.Page) return;
            var bin = Bin(layer);
            var c = Col(col);
            var top = c.Lightened(0.06f);
            int n = ring.Count;
            double sign = Ring.Area(ring) >= 0 ? 1 : -1;
            Vector3d P(int i, double z) => Rel(layer, new Vector3d(ring[i].x, ring[i].y, z));
            for (int i = 1; i < n - 1; i++)
            {
                bin.Tri(P(0, z1), P(i, z1), P(i + 1, z1), new Vector3d(0, 0, 1), top);
                if (bottom) bin.Tri(P(0, z0), P(i, z0), P(i + 1, z0), new Vector3d(0, 0, -1), c);
            }
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                var e = ring[j] - ring[i];
                var outward = new Vector3d(e.y * sign, -e.x * sign, 0);
                bin.Tri(P(i, z0), P(j, z0), P(j, z1), outward, c);
                bin.Tri(P(i, z0), P(j, z1), P(i, z1), outward, c);
            }
        }

        public void Beam(FurnishLayer layer, Vector3d a, Vector3d b, double half, Tint col, string tag)
        {
            var d = b - a;
            if (d.Length < 1e-6) return;
            d = d.Normalized;
            var reference = Math.Abs(d.z) < 0.9 ? new Vector3d(0, 0, 1) : new Vector3d(1, 0, 0);
            var p1 = d.Cross(reference).Normalized * half;
            var p2 = d.Cross(p1).Normalized * half;
            var c = Col(col);
            var bin = Bin(layer);
            Vector3d[] q = { (-p1 - p2), (p1 - p2), (p1 + p2), (-p1 + p2) };
            for (int i = 0; i < 4; i++)
            {
                int j = (i + 1) % 4;
                var outward = q[i] + q[j];
                var a0 = Rel(layer, a + q[i]); var a1 = Rel(layer, a + q[j]); var b0 = Rel(layer, b + q[i]); var b1 = Rel(layer, b + q[j]);
                bin.Tri(a0, a1, b1, outward, c);
                bin.Tri(a0, b1, b0, outward, c);
            }
        }
    }

    private sealed class PageState
    {
        public Vector2d Home, Offset, Drift;
        public double Yaw, Spin, Lift, Rise, Tilt, Width, Length;
        public Color Col;
        public bool Moving;
    }

    private readonly VillaSimulation sim;
    private readonly FurnishFeatures features;
    private readonly ShaderMaterial clothMat, glassMat, dustMat;
    private readonly Dictionary<int, Node3D> boundNodes = new();
    private readonly List<(FurnishFeatures.Lamp Lamp, OmniLight3D Light)> lamps = new();
    private readonly List<PageState> pages = new();
    private readonly MeshBin pageBin = new();
    private readonly ArrayMesh pageMesh = new();
    private readonly MeshInstance3D? dustNode;
    private Node3D? pendulumNode, flameNode;
    private double clock;
    private bool pagesDirty = true;

    public int Triangles { get; private set; }

    /// <summary>How far the pendulum swings to either side, and how long one swing there and back takes.</summary>
    private const double SwingAngle = 8.0 * Math.PI / 180.0, SwingPeriod = 2.0;

    public LibraryFurnishing(VillaSimulation sim, Material floorMat, Material wallMat, Material glowMat, Material shineMat)
    {
        this.sim = sim;
        Name = "LibraryFurnishing";

        clothMat = new ShaderMaterial { Shader = GD.Load<Shader>("res://Villa/Library/libcloth.gdshader") };
        glassMat = new ShaderMaterial { Shader = GD.Load<Shader>("res://Villa/Library/libglass.gdshader") };
        dustMat = new ShaderMaterial { Shader = GD.Load<Shader>("res://Villa/Library/libdust.gdshader") };

        // the floor of the library is wood and carpet, not stone: less pitting, a little more sheen
        Material woodMat = floorMat;
        if (floorMat is ShaderMaterial fm && fm.Duplicate() is ShaderMaterial wood)
        {
            wood.SetShaderParameter("rough", 0.3f);
            wood.SetShaderParameter("gloss", 0.42f);
            woodMat = wood;
        }

        var sink = new Sink();
        features = LibraryFurnisher.Build(sim.Layout, sink);

        foreach (var (key, bin) in sink.Bins.OrderBy(k => k.Key.Layer).ThenBy(k => k.Key.Bound))
        {
            if (bin.TriangleCount == 0) continue;
            Material mat = key.Layer switch
            {
                FurnishLayer.Floor => woodMat,
                FurnishLayer.Glow or FurnishLayer.Flame => glowMat,
                FurnishLayer.Shine => shineMat,
                FurnishLayer.Glass => glassMat,
                FurnishLayer.Curtain => clothMat,
                _ => wallMat
            };
            var node = bin.Node(mat, castsShadow: false);
            node.Name = $"{key.Layer}{(key.Bound >= 0 ? "_" + key.Bound : "")}";
            Triangles += bin.TriangleCount;
            if (key.Layer == FurnishLayer.Pendulum)
            {
                pendulumNode = new Node3D { Name = "Pendulum", Position = MeshBin.ToGodot(features.PendulumPivot) };
                AddChild(pendulumNode);
                pendulumNode.AddChild(node);
            }
            else if (key.Layer == FurnishLayer.Flame)
            {
                flameNode = new Node3D { Name = "Flames", Position = MeshBin.ToGodot(features.FirePivot) };
                AddChild(flameNode);
                flameNode.AddChild(node);
            }
            else if (key.Bound >= 0)
            {
                if (!boundNodes.TryGetValue(key.Bound, out var holder))
                {
                    holder = new Node3D { Name = "Bound_" + key.Bound };
                    AddChild(holder);
                    boundNodes[key.Bound] = holder;
                }
                holder.AddChild(node);
            }
            else AddChild(node);
        }

        BuildShadowCasters();
        BuildLamps();
        BuildPages();
        dustNode = BuildDust();
        if (dustNode != null) AddChild(dustNode);
        AddChild(new MeshInstance3D { Name = "Pages", Mesh = pageMesh, MaterialOverride = clothMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
    }

    // ---------------------------------------------------------------- build

    private void BuildShadowCasters()
    {
        // only the polygons of the rules throw shadows, as before: shelves and desks, and each pillar with the pillar
        var shadowOnly = new StandardMaterial3D { CullMode = BaseMaterial3D.CullModeEnum.Front };
        var cast = new MeshBin();
        foreach (var obs in sim.Geometry.Obstacles.Where(o => o.Def.Room == VillaRoomId.Library))
        {
            if (obs.Def.PropKind == VillaPropKind.Bookshelf) StoneMason.ShadowCaster(cast, obs.Geometry.Polygon, Math.Max(obs.Def.Height, 3.6));
            else if (obs.Def.PropKind == VillaPropKind.ReadingDesk) StoneMason.ShadowCaster(cast, obs.Geometry.Polygon, 1.5);
            else if (obs.Def.PropKind == VillaPropKind.Pillar)
            {
                var pillarCast = new MeshBin();
                StoneMason.ShadowCaster(pillarCast, obs.Geometry.Polygon, 3.8);
                var node = pillarCast.Node(shadowOnly);
                node.CastShadow = GeometryInstance3D.ShadowCastingSetting.ShadowsOnly;
                if (!boundNodes.TryGetValue(obs.Def.Id, out var holder))
                {
                    holder = new Node3D { Name = "Bound_" + obs.Def.Id };
                    AddChild(holder);
                    boundNodes[obs.Def.Id] = holder;
                }
                holder.AddChild(node);
            }
        }
        if (cast.TriangleCount > 0)
        {
            var node = cast.Node(shadowOnly);
            node.CastShadow = GeometryInstance3D.ShadowCastingSetting.ShadowsOnly;
            AddChild(node);
        }
    }

    private void BuildLamps()
    {
        foreach (var lamp in features.Lamps)
        {
            var light = new OmniLight3D
            {
                Name = "Lamp_" + lamp.Name,
                Position = MeshBin.ToGodot(lamp.At),
                LightColor = new Color(1.0f, 0.72f, 0.36f),
                LightEnergy = (float)lamp.Energy,
                OmniRange = (float)lamp.Range,
                OmniAttenuation = 1.3f,
                ShadowEnabled = false
            };
            AddChild(light);
            lamps.Add((lamp, light));
        }
    }

    private void BuildPages()
    {
        foreach (var p in features.Pages)
            pages.Add(new PageState { Home = p.At, Yaw = p.Yaw, Width = p.Width, Length = p.Length, Col = new Color(p.Col.R, p.Col.G, p.Col.B, 0f) });
        Triangles += pages.Count * 2;
        RebuildPages();
    }

    private static double Hash01(int i, int salt)
    {
        unchecked
        {
            uint h = (uint)(i * 73856093) ^ (uint)(salt * 19349663);
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return h / 4294967296.0;
        }
    }

    private MeshInstance3D? BuildDust()
    {
        if (features.DustVolumes.Count == 0) return null;
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        int count = 0;
        var corners = new[] { new Vector2(-1, -1), new Vector2(1, -1), new Vector2(1, 1), new Vector2(-1, 1) };
        int[] order = { 0, 1, 2, 0, 2, 3 };
        int id = 0;
        foreach (var v in features.DustVolumes)
        {
            for (int k = 0; k < 150; k++, id++)
            {
                // denser near the middle of the volume, where the moon shaft runs
                double fx = Hash01(id, 1), fy = Hash01(id, 2), fz = Hash01(id, 3);
                double x = v.X0 + (v.X1 - v.X0) * (0.5 + (fx - 0.5) * (0.4 + 0.6 * fy));
                double y = v.Y0 + (v.Y1 - v.Y0) * fy;
                double z = v.Z0 + (v.Z1 - v.Z0) * fz;
                var centre = MeshBin.ToGodot(new Vector3d(x, y, z));
                float size = 0.018f + 0.026f * (float)Hash01(id, 4);
                float phase = (float)Hash01(id, 5);
                var col = new Color(0.72f, 0.82f, 1.0f, 0.35f + 0.45f * (float)Hash01(id, 6));
                foreach (int o in order)
                {
                    st.SetColor(col);
                    st.SetUV(corners[o]);
                    st.SetUV2(new Vector2(phase, size));
                    st.AddVertex(centre);
                }
                count += 2;
            }
        }
        Triangles += count;
        return new MeshInstance3D { Name = "Dust", Mesh = st.Commit(), MaterialOverride = dustMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
    }

    // ---------------------------------------------------------------- motion

    /// <summary>Somebody dodged at <paramref name="at"/>: pages near them lift and drift away.</summary>
    public void Dodged(Vector2d at)
    {
        const double reach = 2.4;
        for (int i = 0; i < pages.Count; i++)
        {
            var p = pages[i];
            var pos = p.Home + p.Offset;
            double d = (pos - at).Length;
            if (d >= reach) continue;
            double strength = 1.0 - d / reach;
            p.Rise = 1.1 + 1.6 * strength * (0.6 + 0.4 * Hash01(i, 11));
            var away = d < 1e-6 ? new Vector2d(1, 0) : (pos - at) / d;
            p.Drift = away * (0.5 * strength + 0.15);
            p.Spin = (Hash01(i, 12) - 0.5) * 6.0;
            p.Moving = true;
            pagesDirty = true;
        }
    }

    /// <summary>Advances the motion by <paramref name="dt"/> seconds of game time.</summary>
    public void Step(double dt)
    {
        clock += dt;
        for (int i = 0; i < pages.Count; i++)
        {
            var p = pages[i];
            if (!p.Moving) continue;
            p.Lift += p.Rise * dt;
            p.Rise -= 4.5 * dt;
            p.Rise *= 1 - Math.Min(1.0, 1.2 * dt);
            p.Offset += p.Drift * dt;
            p.Drift *= 1 - Math.Min(1.0, 1.8 * dt);
            p.Yaw += p.Spin * dt;
            p.Spin *= 1 - Math.Min(1.0, 1.5 * dt);
            p.Tilt = Math.Clamp(p.Lift * 3.0, 0, 0.7) * (Hash01(i, 13) < 0.5 ? -1 : 1);
            if (p.Lift <= 0 && p.Rise < 0)
            {
                p.Lift = 0; p.Rise = 0; p.Tilt = 0; p.Drift = Vector2d.Zero; p.Spin = 0; p.Moving = false;
            }
            pagesDirty = true;
        }
    }

    /// <summary>Pushes the current state to the engine objects.</summary>
    public void Sync()
    {
        bool inLibrary = sim.CurrentRoom == VillaRoomId.Library;
        clothMat.SetShaderParameter("clock", (float)clock);
        dustMat.SetShaderParameter("clock", (float)clock);
        if (dustNode != null) dustNode.Visible = inLibrary;

        if (pendulumNode != null)
            pendulumNode.Rotation = new Vector3(0, 0, (float)(SwingAngle * Math.Sin(Math.PI * 2 * clock / SwingPeriod)));
        if (flameNode != null)
        {
            double flick = 0.5 + 0.5 * Math.Sin(clock * 11.0) * Math.Sin(clock * 7.3 + 1.0);
            flameNode.Scale = new Vector3(1f + 0.10f * (float)Math.Sin(clock * 9.1), 0.82f + 0.36f * (float)flick, 1f);
        }

        foreach (var obs in sim.Geometry.Obstacles)
            if (boundNodes.TryGetValue(obs.Def.Id, out var node)) node.Visible = obs.Active;

        foreach (var (lamp, light) in lamps)
        {
            bool on = lamp.LightId < 0 || sim.IsLightOn(lamp.LightId);
            light.Visible = inLibrary && on;
            if (lamp.LightId < 0)
                light.LightEnergy = (float)(lamp.Energy * (0.85 + 0.15 * Math.Sin(clock * 13.0) * Math.Sin(clock * 5.7)));
        }

        if (pagesDirty) RebuildPages();
    }

    private void RebuildPages()
    {
        pagesDirty = false;
        pageBin.Clear();
        var up = new Vector3d(0, 0, 1);
        for (int i = 0; i < pages.Count; i++)
        {
            var p = pages[i];
            double c = Math.Cos(p.Yaw), s = Math.Sin(p.Yaw);
            Vector3d Corner(double u, double v)
            {
                // a lifted page is bent: one long edge rides higher than the other
                double z = 0.017 + p.Lift + p.Tilt * v * 0.5 + p.Tilt * Math.Abs(u) * 0.1;
                return new Vector3d(p.Home.x + p.Offset.x + u * c - v * s, p.Home.y + p.Offset.y + u * s + v * c, Math.Max(0.017, z));
            }
            double hw = p.Width / 2, hl = p.Length / 2;
            var a = Corner(-hw, -hl); var b = Corner(hw, -hl); var d = Corner(hw, hl); var e = Corner(-hw, hl);
            pageBin.Tri(a, b, d, up, p.Col);
            pageBin.Tri(a, d, e, up, p.Col);
        }
        pageBin.Commit(pageMesh);
    }
}
