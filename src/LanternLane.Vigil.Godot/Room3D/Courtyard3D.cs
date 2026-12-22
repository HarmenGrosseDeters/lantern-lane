using Godot;
using g3;
using LanternLane.Vigil.Core.Geometry;
using LanternLane.Vigil.Core.World;
using static LanternLane.Vigil.Godot.Study.StudyGeometry;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// The courtyard as a solid scene: the rules stay flat, this only shows them. Start:
/// godot res://Room3D/Courtyard3D.tscn -- [--walk] [--shot=file.png] [--shadowcheck] [--aimcheck] [--behind]
/// </summary>
public partial class Courtyard3D : Node3D
{
    private static readonly Vector2d ShrineAt = new(7.5, 8.0), PillarAt = new(11.4, 4.2);
    private const double ConeHalf = 0.62;

    private VigilLevelGeometry level = null!;
    private Camera3D cam = null!;
    private OmniLight3D halo = null!, ghostLight = null!;
    private SpotLight3D cone = null!;
    private ShaderMaterial stone = null!, wall = null!, spirit = null!, shine = null!, glow = null!, brightGlow = null!;
    private Hunter3D hunter = null!;
    private Ghost3D ghost = null!;
    private MeshInstance3D beam = null!;
    private readonly MeshBin beamBin = new();
    private readonly ArrayMesh beamMesh = new();
    private readonly List<(Node3D Node, double Phase)> flames = new();
    private readonly Random rng = new(5);

    private string? shot;
    private bool walk, behind;
    private double time;
    private int frame, skip;
    private double spent;
    private Vector2d at = new(7.7, 4.7), aim = new Vector2d(1, 0.06).Normalized, ghostAt = new(13.3, 6.3);

    public override void _Ready()
    {
        string? check = null;
        foreach (var a in OS.GetCmdlineUserArgs())
        {
            if (a.StartsWith("--shot=")) shot = a[7..];
            if (a == "--walk") walk = true;
            if (a.StartsWith("--from=")) skip = int.Parse(a[7..]);
            if (a == "--behind") behind = true;
            if (a.EndsWith("check")) check = a;
        }
        var plan = ChapelLayout.BuildFullChapel();
        level = new VigilLevelGeometry(plan.OuterBoundary, plan.Obstacles, 0.48);

        stone = Shade("stone");
        wall = Shade("stone");
        wall.SetShaderParameter("cutaway", true);
        spirit = Shade("spirit");
        shine = Shade("shine");
        glow = Shade("glow");
        brightGlow = Shade("glow");
        brightGlow.SetShaderParameter("strength", 2.2f);

        var clock = System.Diagnostics.Stopwatch.StartNew();
        BuildCasters();
        BuildLights();
        if (check == "--shadowcheck")
        {
            AddChild(new ShadowCheck(level, halo));
            return;
        }
        BuildFloor();
        BuildWalls();
        BuildPillar();
        BuildGate();
        BuildShrine();
        BuildRubble();
        GD.Print($"room3d: built in {clock.ElapsedMilliseconds} ms, {triangles} triangles");

        if (behind) { at = new(4.0, 17.4); aim = new Vector2d(1, 0.1).Normalized; ghostAt = new(11.4, 5.6); }
        if (walk) { at = way[0]; ghostAt = GhostWay(0); }
        hunter = new Hunter3D(stone, brightGlow, at);
        ghost = new Ghost3D(spirit, glow, ghostAt, Math.PI);
        AddChild(hunter);
        AddChild(ghost);
        beam = new MeshInstance3D { Mesh = beamMesh, MaterialOverride = shine, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        AddChild(beam);
        BuildCamera();
        for (int i = 0; i < skip; i++) Walk(); // a film can be made in several parts at once
        if (check == "--aimcheck") AimCheck();
    }

    private int triangles;

    private static ShaderMaterial Shade(string name) => new() { Shader = GD.Load<Shader>($"res://Room3D/{name}.gdshader") };

    private void Put(MeshBin bin, Material m)
    {
        triangles += bin.TriangleCount;
        AddChild(bin.Node(m));
    }

    // ---------------------------------------------------------------- light and camera

    private void BuildCamera()
    {
        cam = new Camera3D { Fov = 19, Near = 4, Far = 80 };
        AddChild(cam);
        AimCamera(behind ? new Vector2d(6.6, 15.4) : new Vector2d(10.4, 6.7));
        cam.MakeCurrent();
    }

    private void AimCamera(Vector2d target)
    {
        const double tilt = 50 * Math.PI / 180, far = 23;
        cam.Position = MeshBin.ToGodot(new Vector3d(target.x, target.y - Math.Cos(tilt) * far, Math.Sin(tilt) * far));
        cam.LookAt(MeshBin.ToGodot(target, 0.3), Vector3.Up);
    }

    /// <summary>
    /// Where the mouse points: the view ray cut with a level plane. At chest height, pointing at a figure on the screen aims at
    /// the figure; on the floor plane the aim would go past it, because the camera is tilted.
    /// </summary>
    public static Vector2d MouseAt(Camera3D cam, Vector2 screen, double height = 0.9)
    {
        var o = cam.ProjectRayOrigin(screen);
        var d = cam.ProjectRayNormal(screen);
        return MeshBin.ToGame(o - d * ((o.Y - (float)height) / d.Y));
    }

    private void BuildCasters()
    {
        var cull = new StandardMaterial3D { CullMode = BaseMaterial3D.CullModeEnum.Front };
        foreach (var o in level.Obstacles.Where(o => o.Active))
        {
            var bin = new MeshBin();
            StoneMason.ShadowCaster(bin, o.Polygon, 4);
            var node = bin.Node(cull);
            node.CastShadow = GeometryInstance3D.ShadowCastingSetting.ShadowsOnly;
            AddChild(node);
        }
    }

    private void BuildLights()
    {
        var view = GetViewport();
        view.PositionalShadowAtlasSize = 4096;
        view.PositionalShadowAtlas16Bits = false;
        view.SetPositionalShadowAtlasQuadrantSubdiv(0, Viewport.PositionalShadowAtlasQuadrantSubdiv.Subdiv1);
        view.SetPositionalShadowAtlasQuadrantSubdiv(1, Viewport.PositionalShadowAtlasQuadrantSubdiv.Subdiv1);
        view.Msaa3D = Viewport.Msaa.Msaa4X;

        var env = new global::Godot.Environment
        {
            BackgroundMode = global::Godot.Environment.BGMode.Color,
            BackgroundColor = new Color(0.006f, 0.008f, 0.016f),
            AmbientLightSource = global::Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new Color(0.52f, 0.60f, 0.78f),
            AmbientLightEnergy = 0.20f,
            TonemapMode = global::Godot.Environment.ToneMapper.Filmic,
            TonemapExposure = 1.0f,
            GlowEnabled = true,
            GlowIntensity = 0.55f,
            GlowBloom = 0.02f
        };
        AddChild(new WorldEnvironment { Environment = env });
        AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-38, -32, 0), LightColor = new Color(0.62f, 0.74f, 1f), LightEnergy = 0.20f, ShadowEnabled = false });

        var warm = new Color(1f, 0.66f, 0.34f);
        halo = new OmniLight3D { LightColor = warm, LightEnergy = 1.5f, OmniRange = 9, OmniAttenuation = 1.1f, ShadowEnabled = true, ShadowBias = 0.02f, ShadowNormalBias = 0, ShadowBlur = 0.7f };
        cone = new SpotLight3D { LightColor = warm, LightEnergy = 7f, SpotRange = 15, SpotAttenuation = 0.9f, SpotAngle = 40, SpotAngleAttenuation = 0.8f, ShadowEnabled = true, ShadowBias = 0.02f, ShadowNormalBias = 0, ShadowBlur = 0.7f };
        ghostLight = new OmniLight3D { LightColor = new Color(0.30f, 0.75f, 1f), LightEnergy = 1.5f, OmniRange = 4.5f, OmniAttenuation = 1.2f };
        AddChild(halo);
        AddChild(cone);
        AddChild(ghostLight);
        AddChild(new OmniLight3D { Position = MeshBin.ToGodot(ShrineAt, 1.5), LightColor = new Color(1f, 0.58f, 0.30f), LightEnergy = 1.5f, OmniRange = 5.5f, OmniAttenuation = 1.2f });
    }

    public override void _Process(double delta)
    {
        if (hunter == null) return;
        frame++;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        if (walk) Walk();
        else for (int i = 0; i < 2; i++) { hunter.Step(1 / 60.0, at, Vector2d.Zero, aim); ghost.Step(1 / 60.0, ghostAt, Vector2d.Zero, Math.PI + 0.1); }

        hunter.Draw();
        ghost.Draw();
        var l = hunter.Lantern;
        halo.Position = cone.Position = MeshBin.ToGodot(l);
        cone.LookAt(MeshBin.ToGodot(new Vector3d(l.x + aim.x * 5, l.y + aim.y * 5, 0.55)), Vector3.Up);
        ghostLight.Position = MeshBin.ToGodot(ghostAt, 0.9);
        wall.SetShaderParameter("figures", new[] { MeshBin.ToGodot(at, 0.8), MeshBin.ToGodot(ghostAt, 1.0), new Vector3(0, -100, 0), new Vector3(0, -100, 0) });
        DrawBeam();
        foreach (var (node, phase) in flames)
            node.Scale = new Vector3(1, 1f + 0.14f * MathF.Sin((float)(frame * 0.21 + phase)) + 0.08f * MathF.Sin((float)(frame * 0.53 + phase * 2)), 1);
        spent += clock.Elapsed.TotalMilliseconds;
        if (frame % 60 == 0) GD.Print($"room3d: {spent / frame:0.0} ms per frame for two steps of both cloths and redrawing figures and beam");

        if (shot != null && frame == 8)
        {
            GD.Print($"room3d: {RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalDrawCallsInFrame)} draw calls, {RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalPrimitivesInFrame)} primitives per frame");
            GetViewport().GetTexture().GetImage().SavePng(shot);
            GetTree().Quit();
        }
    }

    private static readonly Vector2d[] way = { new(5.0, 4.9), new(7.6, 5.0), new(9.6, 2.7), new(12.2, 2.0), new(13.9, 3.4), new(13.4, 8.4), new(9.8, 9.6) };
    private static Vector2d GhostWay(double t) => new(12.6 + 0.8 * Math.Sin(t * 0.5), 6.9 + 0.9 * Math.Sin(t * 0.37 + 0.8));

    /// <summary>For the film: the hunter walks around the pillar with the light on the ghost, so the shadow sweeps over it.</summary>
    private void Walk()
    {
        for (int i = 0; i < 2; i++)
        {
            const double dt = 1 / 60.0;
            time += dt;
            double s = Math.Clamp((time - 0.5) * 0.62, 0, way.Length - 1.001);
            int k = (int)s;
            double u = s - k;
            Vector2d W(int j) => way[Math.Clamp(j, 0, way.Length - 1)];
            var p = 0.5 * (2 * W(k) + (W(k + 1) - W(k - 1)) * u + (2 * W(k - 1) - 5 * W(k) + 4 * W(k + 1) - W(k + 2)) * (u * u) + (3 * W(k) - W(k - 1) - 3 * W(k + 1) + W(k + 2)) * (u * u * u));
            p = level.ResolveCircleCollision(p, 0.42);
            var v = (p - at) / dt;
            at = p;
            var g = GhostWay(time);
            var gv = (g - ghostAt) / dt;
            ghostAt = g;
            var want = (ghostAt - at).Normalized;
            aim = (aim + (want - aim) * 0.12).Normalized;
            hunter.Step(dt, at, v, aim);
            ghost.Step(dt, ghostAt, gv, Math.Atan2(at.y - g.y, at.x - g.x));
        }
        AimCamera(new Vector2d(10.2, 6.0) + (at - new Vector2d(9.5, 5)) * 0.22);
    }

    private void DrawBeam()
    {
        beamBin.Clear();
        var eye = new Vector2d(hunter.Lantern.x, hunter.Lantern.y);
        const int steps = 40, rings = 6;
        const double reach = 9.5, z = 0.62;
        double mid = Math.Atan2(aim.y, aim.x);
        var up = new Vector3d(0, 0, 1);
        double[] r = new double[steps + 1];
        for (int i = 0; i <= steps; i++)
        {
            double a = mid + (2.0 * i / steps - 1) * ConeHalf;
            r[i] = Math.Min(reach, level.RaycastWalls(eye, new Vector2d(Math.Cos(a), Math.Sin(a)), reach));
        }
        Vector3d P(int i, double t)
        {
            double a = mid + (2.0 * i / steps - 1) * ConeHalf;
            return new Vector3d(eye.x + Math.Cos(a) * r[i] * t, eye.y + Math.Sin(a) * r[i] * t, hunter.Lantern.z + (z - hunter.Lantern.z) * Math.Min(1, r[i] * t / 3));
        }
        Color C(int i, double t)
        {
            double u = 2.0 * i / steps - 1;
            return new Color(1f, 0.62f, 0.28f, (float)(0.085 * Math.Pow(1 - u * u, 1.4) * Math.Pow(Math.Max(0, 1 - r[i] * t / reach), 1.5)));
        }
        for (int i = 0; i < steps; i++)
            for (int k = 0; k < rings; k++)
            {
                double t0 = (double)k / rings, t1 = (k + 1.0) / rings;
                beamBin.Tri(P(i, t0), P(i, t1), P(i + 1, t1), up, C(i, t0), C(i, t1), C(i + 1, t1));
                beamBin.Tri(P(i, t0), P(i + 1, t1), P(i + 1, t0), up, C(i, t0), C(i + 1, t1), C(i + 1, t0));
            }
        beamBin.Commit(beamMesh);
    }

    /// <summary>The player points at the chest of a ghost 3 m away, in 36 directions: how far off is the aim?</summary>
    private void AimCheck()
    {
        double floor = 0, chest = 0;
        for (int i = 0; i < 36; i++)
        {
            double a = i * Math.PI / 18;
            var g = at + new Vector2d(Math.Cos(a), Math.Sin(a)) * 3;
            var s = cam.UnprojectPosition(MeshBin.ToGodot(g, 0.9));
            floor = Math.Max(floor, Off(MouseAt(cam, s, 0)));
            chest = Math.Max(chest, Off(MouseAt(cam, s)));
            double Off(Vector2d p) => Math.Abs(Math.IEEERemainder(Math.Atan2(p.y - at.y, p.x - at.x) - a, Math.PI * 2)) * 180 / Math.PI;
        }
        GD.Print($"aimcheck: largest aiming error at 3 m: {floor:0.0} degrees with the floor plane, {chest:0.000} with the plane at chest height");
        GetTree().Quit();
    }

    // ---------------------------------------------------------------- the place

    private Color Vary(Color c, double amount)
    {
        float k = 1f + (float)((rng.NextDouble() * 2 - 1) * amount), t = (float)((rng.NextDouble() * 2 - 1) * amount * 0.3);
        return new Color(c.R * k * (1 + t), c.G * k, c.B * k * (1 - t));
    }

    private void BuildFloor()
    {
        var bin = new MeshBin();
        var room = Rect(-0.05, -0.05, 21.0, 20.5);
        var solids = level.Obstacles.Where(x => x.Active && x.Kind == ObstacleKind.SolidWall).Select(x => x.Polygon).ToList();
        var earth = Triangulate(room, 28, 0.10)!;
        double E(Vector2d p) => -0.035 + 0.035 * StoneMason.Noise(p.x * 1.7, p.y * 1.7, 3);
        foreach (var t in earth.Triangles)
        {
            Vector2d a = earth.Positions[t.a], b = earth.Positions[t.b], c = earth.Positions[t.c];
            bin.Tri(new(a.x, a.y, E(a)), new(b.x, b.y, E(b)), new(c.x, c.y, E(c)), new(0, 0, 1), new Color(0.50f, 0.46f, 0.38f));
        }

        var free = Minus(new[] { room }, solids.Append(Disc(ShrineAt, 2.35, 48)));
        var sites = new List<Vector2d>();
        for (double y = 0.4; y < 21; y += 1.02)
            for (double x = -0.4; x < 22; x += 1.18)
                sites.Add(new Vector2d(x + ((int)(y / 1.02) % 2) * 0.59 + (rng.NextDouble() - 0.5) * 0.62, y + (rng.NextDouble() - 0.5) * 0.52));
        int n = 0;
        foreach (var part in free)
            foreach (var cell in Cells(part, sites))
            {
                n++;
                if (StoneMason.Noise(Centre(cell).x * 0.45, Centre(cell).y * 0.45, 9) < -0.42) continue; // a slab is missing: bare earth
                var pieces = new List<GeneralPolygon2d> { cell };
                if (rng.NextDouble() < 0.16 && cell.Area > 0.6)
                {
                    var c = Centre(cell);
                    pieces = Cells(cell, new[] { c + new Vector2d(0.3, 0.1), c + new Vector2d(-0.25, 0.28), c + new Vector2d(-0.1, -0.3) });
                }
                foreach (var piece in pieces)
                    foreach (var s in Offset(piece, -0.022))
                        if (s.Area > 0.02)
                            StoneMason.Block(bin, s, -0.03, 0.055 + 0.018 * (rng.NextDouble() - 0.5), Vary(new Color(0.66f, 0.65f, 0.66f), 0.16),
                                new StoneMason.Cut { Bevel = 0.035, Relief = 0.016, Grain = 0.42, MaxArea = 0.030, Tilt = 0.05, Wear = 0.012, AllSides = true }, n);
            }

        // the rosette around the shrine: stone rings with panes of glass let into them
        var glass = new MeshBin();
        double[] radii = { 0.95, 1.45, 2.0, 2.32 };
        int[] counts = { 8, 16, 16, 32 };
        for (int r = 0; r < 3; r++)
            for (int i = 0; i < counts[r]; i++)
            {
                double a0 = Math.PI * 2 * i / counts[r] + r * 0.2, a1 = a0 + Math.PI * 2 / counts[r];
                var pts = new List<Vector2d>();
                for (int k = 0; k <= 4; k++) pts.Add(Pol(radii[r + 1], a0 + (a1 - a0) * k / 4));
                for (int k = 4; k >= 0; k--) pts.Add(Pol(radii[r], a0 + (a1 - a0) * k / 4));
                bool pane = r == 1 && i % 2 == 0;
                foreach (var s in Offset(Poly(pts.ToArray()), -0.024))
                {
                    StoneMason.Block(bin, s, -0.03, 0.06, Vary((i + r) % 2 == 0 ? new Color(0.58f, 0.52f, 0.45f) : new Color(0.42f, 0.39f, 0.40f), 0.10),
                        new StoneMason.Cut { Bevel = 0.03, Relief = 0.007, MaxArea = 0.03, Tilt = 0.02, AllSides = true }, 900 + r * 40 + i);
                    if (pane) foreach (var g in Offset(s, -0.09)) Flat(glass, g, 0.072, GlassColour(i / 2));
                }
            }
        Put(bin, stone);
        Put(glass, glow);
        Vector2d Pol(double r, double a) => ShrineAt + new Vector2d(Math.Cos(a), Math.Sin(a)) * r;
    }

    private static Color GlassColour(int i) => (((i % 4) + 4) % 4) switch
    {
        0 => new Color(0.95f, 0.42f, 0.08f),
        1 => new Color(0.10f, 0.28f, 0.80f),
        2 => new Color(0.85f, 0.10f, 0.12f),
        _ => new Color(0.08f, 0.55f, 0.50f)
    };

    private static void Flat(MeshBin bin, GeneralPolygon2d gp, double h, Color col)
    {
        var m = Triangulate(gp);
        if (m == null) return;
        foreach (var t in m.Triangles)
        {
            Vector2d a = m.Positions[t.a], b = m.Positions[t.b], c = m.Positions[t.c];
            bin.Tri(new(a.x, a.y, h), new(b.x, b.y, h), new(c.x, c.y, h), new(0, 0, 1), col);
        }
    }

    private void BuildWalls()
    {
        var bin = new MeshBin();
        var walls = level.Obstacles.Where(x => x.Active && x.Kind == ObstacleKind.SolidWall).Select(x => (x.Polygon, x.ExtrudeHeight)).ToList();
        walls.Add((Rect(-1.4, -0.6, 0, 20.5), 2.6));
        walls.Add((Rect(0, -0.6, 21, 0), 0.45));
        var done = new List<GeneralPolygon2d>();
        int seed = 2000;
        foreach (var (gp, height) in walls)
        {
            var b = gp.Outer.Bounds;
            if (b.Min.x > 20 || b.Min.y > 18) continue;
            var own = done.Count == 0 ? new List<GeneralPolygon2d> { gp } : Minus(new[] { gp }, done);
            done.Add(gp);
            bool flat = b.Width > b.Height;
            double length = flat ? b.Width : b.Height, depth = flat ? b.Height : b.Width;
            int layers = Math.Max(1, (int)Math.Round(height / 0.62));
            for (int layer = 0; layer < layers; layer++)
                for (int row = 0; row < (depth > 1 ? 2 : 1); row++)
                {
                    int rows = depth > 1 ? 2 : 1;
                    double d0 = depth * row / rows, d1 = depth * (row + 1) / rows;
                    double s = (layer + row) % 2 == 0 ? 0 : -0.65;
                    while (s < length)
                    {
                        double e = s + 1.15 + rng.NextDouble() * 0.6;
                        if (length - e < 0.6) e = length;
                        var cell = flat
                            ? Rect(b.Min.x + Math.Max(0, s), b.Min.y + d0, b.Min.x + e, b.Min.y + d1)
                            : Rect(b.Min.x + d0, b.Min.y + Math.Max(0, s), b.Min.x + d1, b.Min.y + e);
                        s = e;
                        // the crown of the wall has weathered away in places
                        if (layer == layers - 1 && layers > 2 && rng.NextDouble() < 0.20) continue;
                        double z0 = height * layer / layers, z1 = height * (layer + 1) / layers - 0.012;
                        foreach (var piece in own.SelectMany(w => Clip(cell, new[] { w })))
                            foreach (var q in Offset(piece, -0.010))
                                if (q.Area > 0.02)
                                    StoneMason.Block(bin, q, z0, z1, Vary(new Color(0.66f, 0.67f, 0.72f), 0.13),
                                        new StoneMason.Cut { Bevel = 0.05, Relief = 0.035, Grain = 0.38, MaxArea = 0.040, Tilt = layer == layers - 1 ? 0.06 : 0, Wear = 0.02 }, seed++);
                    }
                }
        }
        Put(bin, wall);
    }

    private void BuildPillar()
    {
        var bin = new MeshBin();
        var col = new Color(0.78f, 0.71f, 0.65f);
        var cut = new StoneMason.Cut { Bevel = 0.07, Relief = 0.018, Grain = 0.30, MaxArea = 0.022, Tilt = 0 };
        const double r = 0.95;
        // every drum has the footprint of the rules, so what stops the light is what is drawn
        double[] z = { 0, 0.40, 0.92, 1.46, 1.92 };
        for (int i = 0; i < 4; i++)
            StoneMason.Block(bin, Disc(PillarAt, i == 0 ? r : r * 0.93, 8, Math.PI / 8), z[i], z[i + 1] - 0.01, Vary(col, 0.10), cut, 3000 + i);
        // the broken top: Voronoi pieces of different height
        var cap = Disc(PillarAt, r, 8, Math.PI / 8);
        var sites = new List<Vector2d> { PillarAt + new Vector2d(0.1, 0.05) };
        for (int i = 0; i < 6; i++) sites.Add(PillarAt + new Vector2d(Math.Cos(i * 1.05 + 0.4), Math.Sin(i * 1.05 + 0.4)) * r * (0.55 + 0.25 * rng.NextDouble()));
        int k = 0;
        foreach (var cell in Cells(cap, sites))
            foreach (var s in Offset(cell, -0.014))
                StoneMason.Block(bin, s, 1.92, 2.10 + 0.16 * rng.NextDouble(), Vary(col, 0.12), new StoneMason.Cut { Bevel = 0.045, Relief = 0.02, MaxArea = 0.02, Tilt = 0.22, AllSides = true }, 3100 + k++);
        Put(bin, wall);
    }

    private void BuildGate()
    {
        var bin = new MeshBin();
        var iron = new Color(0.62f, 0.42f, 0.24f);
        for (int i = 0; i < 6; i++)
        {
            var c = new Vector2d(15.6, 6.80 + i * 0.68);
            StoneMason.Block(bin, Disc(c, 0.095, 6), 0, 2.1, Vary(iron, 0.1), new StoneMason.Cut { Bevel = 0.02, Relief = 0.004, MaxArea = 0.02, AllSides = true }, 4000 + i);
            Hunter3D.Ring(bin, new(c.x, c.y, 2.08), new(c.x, c.y, 2.22), 0.05, 0.15, iron, 4);
            Hunter3D.Ring(bin, new(c.x, c.y, 2.22), new(c.x, c.y, 2.68), 0.15, 0.004, iron, 4);
        }
        foreach (double h in new[] { 0.5, 1.7 })
            StoneMason.Block(bin, Rect(15.52, 6.5, 15.68, 10.5), h, h + 0.13, iron, new StoneMason.Cut { Bevel = 0.02, Relief = 0.004, MaxArea = 0.05, AllSides = true }, 4100);
        Put(bin, wall);
    }

    private void BuildRubble()
    {
        var bin = new MeshBin();
        // pieces of a cut pillar: the same Voronoi cut the rules make, given thickness and tipped over
        var disc = Disc(Vector2d.Zero, 0.75, 8, 0.2);
        var sites = Enumerable.Range(0, 9).Select(i => new Vector2d(Math.Cos(i * 2.4), Math.Sin(i * 2.4)) * (0.62 * Math.Sqrt((i + 0.5) / 9))).ToList();
        var spots = new[] { (12.95, 3.15, 0.9), (12.55, 2.45, 0.7), (10.0, 3.0, 0.7), (13.5, 2.6, 0.6), (14.5, 11.7, 1.1), (13.9, 12.4, 0.8), (1.5, 3.2, 1.0), (0.9, 2.5, 0.7), (1.9, 13.6, 1.0) };
        int k = 0;
        foreach (var cell in Cells(disc, sites))
        {
            if (k >= spots.Length) break;
            var (x, y, scale) = spots[k];
            var c = Centre(cell);
            double a = rng.NextDouble() * 6.28, tip = 0.25 + 0.5 * rng.NextDouble(), dir = rng.NextDouble() * 6.28;
            var axis = new Vector3d(Math.Cos(dir), Math.Sin(dir), 0);
            var q = new Quaterniond(axis, tip * 180 / Math.PI) * new Quaterniond(new Vector3d(0, 0, 1), a * 180 / Math.PI);
            StoneMason.Block(bin, cell, 0, 0.34, Vary(new Color(0.60f, 0.55f, 0.52f), 0.12), new StoneMason.Cut
            {
                Bevel = 0.03, Relief = 0.02, MaxArea = 0.012, AllSides = true, Tilt = 0.1,
                Place = p => q * ((p - new Vector3d(c.x, c.y, 0.17)) * scale) + new Vector3d(x, y, 0.17 * scale)
            }, 5000 + k);
            k++;
        }
        // tufts of grass where the slabs are missing
        for (int i = 0; i < 900; i++)
        {
            var p = new Vector2d(rng.NextDouble() * 15, rng.NextDouble() * 15);
            if (StoneMason.Noise(p.x * 0.45, p.y * 0.45, 9) > -0.40) continue;
            double h = 0.10 + 0.16 * rng.NextDouble(), a = rng.NextDouble() * 6.28;
            var d = new Vector3d(Math.Cos(a), Math.Sin(a), 0);
            var tipAt = new Vector3d(p.x, p.y, h) + d * 0.08;
            var side = new Vector3d(-d.y, d.x, 0) * 0.016;
            var green = Vary(new Color(0.30f, 0.38f, 0.20f), 0.3);
            var foot = new Vector3d(p.x, p.y, -0.04);
            bin.Tri(foot - side, foot + side, tipAt, new Vector3d(0, -1, 0.3), green);
        }
        Put(bin, stone);
    }

    private void BuildShrine()
    {
        var bin = new MeshBin();
        var glass = new MeshBin();
        var cast = new MeshBin();
        var col = new Color(0.60f, 0.56f, 0.52f);
        var cut = new StoneMason.Cut { Bevel = 0.05, Relief = 0.010, MaxArea = 0.02, Tilt = 0, AllSides = true };
        StoneMason.Block(bin, Disc(ShrineAt, 0.88, 8, Math.PI / 8), 0, 0.28, col, cut, 6000);
        StoneMason.Block(bin, Disc(ShrineAt, 0.62, 8, Math.PI / 8), 0.28, 0.62, Vary(col, 0.1), cut, 6001);

        // a lantern house of leaded glass: each side is a pattern of Voronoi panes
        const double r = 0.40, z0 = 0.66, z1 = 1.62;
        var lead = new Color(0.10f, 0.09f, 0.09f);
        var lamp = new Vector3d(ShrineAt.x, ShrineAt.y, 1.22);
        var seen = level.VisibilitySolver.Compute(ShrineAt);
        var room = seen.Ok ? new[] { new GeneralPolygon2d(new Polygon2d(seen.Polygon)) } : Array.Empty<GeneralPolygon2d>();
        for (int s = 0; s < 8; s++)
        {
            double a0 = s * Math.PI / 4 + Math.PI / 8, a1 = a0 + Math.PI / 4;
            Vector2d p0 = ShrineAt + new Vector2d(Math.Cos(a0), Math.Sin(a0)) * r, p1 = ShrineAt + new Vector2d(Math.Cos(a1), Math.Sin(a1)) * r;
            var d = (p1 - p0).Normalized;
            double w = (p1 - p0).Length;
            var n = new Vector3d(d.y, -d.x, 0);
            Hunter3D.Ring(bin, new(p0.x, p0.y, z0 - 0.04), new(p0.x, p0.y, z1 + 0.04), 0.030, 0.030, lead, 5);
            Vector3d On(Vector2d q) => new(p0.x + d.x * q.x, p0.y + d.y * q.x, q.y);
            var pane = Rect(0.02, z0, w - 0.02, z1);
            var sites = Enumerable.Range(0, 9).Select(i => new Vector2d(w * ((i * 0.618 + 0.21 + s * 0.13) % 1.0), z0 + (z1 - z0) * (i + 0.5) / 9)).ToList();
            int k = 0;
            foreach (var cell in Cells(pane, sites))
            {
                var tint = Vary(GlassColour(k++ + s), 0.15);
                foreach (var q in Offset(cell, -0.011))
                {
                    var m = Triangulate(q);
                    if (m == null) continue;
                    foreach (var t in m.Triangles) glass.Tri(On(m.Positions[t.a]), On(m.Positions[t.b]), On(m.Positions[t.c]), n, tint);

                    // the same pane thrown on the floor by the lamp inside
                    if (q.Outer.Bounds.Max.y > lamp.z - 0.22) continue;
                    var thrown = Poly(q.Outer.Vertices.Select(v =>
                    {
                        var e = On(v) - lamp;
                        var f = lamp + e * (lamp.z / -e.z);
                        return new Vector2d(f.x, f.y);
                    }).ToArray());
                    foreach (var c in room.Length > 0 ? Clip(thrown, room) : new List<GeneralPolygon2d> { thrown })
                    {
                        var fm = Triangulate(c, 25, 0.05);
                        if (fm == null) continue;
                        Color F(Vector2d v)
                        {
                            double far = (v - ShrineAt).Length;
                            return new Color(tint.R, tint.G, tint.B, (float)(0.42 * Math.Exp(-(far - 0.9) * 0.62) * Math.Clamp((4.4 - far) / 1.5, 0, 1)));
                        }
                        foreach (var t in fm.Triangles)
                        {
                            Vector2d a = fm.Positions[t.a], b = fm.Positions[t.b], e = fm.Positions[t.c];
                            cast.Tri(new(a.x, a.y, 0.10), new(b.x, b.y, 0.10), new(e.x, e.y, 0.10), new(0, 0, 1), F(a), F(b), F(e));
                        }
                    }
                }
            }
        }
        Hunter3D.Ring(bin, new(ShrineAt.x, ShrineAt.y, z1 + 0.02), new(ShrineAt.x, ShrineAt.y, z1 + 0.10), 0.50, 0.46, new Color(0.34f, 0.30f, 0.30f), 8);
        Hunter3D.Ring(bin, new(ShrineAt.x, ShrineAt.y, z1 + 0.10), new(ShrineAt.x, ShrineAt.y, z1 + 0.62), 0.46, 0.02, new Color(0.30f, 0.27f, 0.30f), 8);
        for (int i = 0; i < 7; i++)
        {
            double a = i * 0.9 + 0.35, h = 0.16 + 0.10 * ((i * 5) % 3);
            Candle(bin, ShrineAt + new Vector2d(Math.Cos(a), Math.Sin(a)) * (1.12 + 0.12 * (i % 2)), h, i * 1.7);
        }
        Put(bin, stone);
        Put(glass, glow);
        Put(cast, shine);
    }

    private void Candle(MeshBin bin, Vector2d p, double h, double phase)
    {
        Hunter3D.Ring(bin, new(p.x, p.y, 0.05), new(p.x, p.y, 0.05 + h), 0.055, 0.045, new Color(0.92f, 0.84f, 0.68f), 7);
        var f = new MeshBin();
        Hunter3D.Ring(f, new(0, 0, 0.0), new(0, 0, 0.045), 0.006, 0.024, new Color(1f, 0.62f, 0.2f), 6);
        Hunter3D.Ring(f, new(0, 0, 0.045), new(0, 0, 0.14), 0.024, 0.002, new Color(1f, 0.88f, 0.55f), 6);
        var node = f.Node(brightGlow);
        node.Position = MeshBin.ToGodot(p, 0.06 + h);
        AddChild(node);
        flames.Add((node, phase));
    }
}
