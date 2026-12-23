using Godot;
using g3;
using LanternLane.Vigil.Core.Combat;
using LanternLane.Vigil.Core.Geometry;
using LanternLane.Vigil.Core.World;
using static LanternLane.Vigil.Godot.Study.StudyGeometry;

namespace LanternLane.Vigil.Godot.Study;

/// <summary>
/// One scene of the chapel courtyard in three looks: today's renderer, faceted stone, stained glass.
/// Everything is made from polygons at run time. Start: godot res://Study/StyleStudy.tscn -- --style=facet|glass|today
/// (optional --shot=file.png, --swing to swing the lantern).
/// </summary>
public partial class StyleStudy : Node2D
{
    private static readonly Vector2d HunterAt = new(7.7, 4.7);
    private static readonly Vector2d GhostAt = new(13.3, 6.2);
    private static readonly Vector2d ShrineAt = new(7.5, 8.0);
    private static readonly Vector2d PillarAt = new(11.4, 4.2);
    private const int LightSamples = 14;

    private string style = "facet";
    private string? shot;
    private bool swing;
    private bool Glass => style == "glass";
    private double time;
    private int frame;
    private double spent;

    private VigilSimulation sim = null!;
    private VigilPolygonRenderer? today;
    private Camera2D cam = null!;
    private SubViewport maskView = null!;
    private StudyObject maskLights = null!;
    private ShaderMaterial lit = null!;
    private Material[] mats = null!;
    private StudyObject hunter = null!, ghostNode = null!, air = null!;
    private Vector2d aim = new(1, 0);
    private Vector2d lanternAt;

    public override void _Ready()
    {
        foreach (var a in OS.GetCmdlineUserArgs())
        {
            if (a.StartsWith("--style=")) style = a[8..];
            if (a.StartsWith("--shot=")) shot = a[7..];
            if (a == "--swing") swing = true;
        }

        sim = new VigilSimulation(ChapelLayout.BuildFullChapel());
        sim.Player.Position = HunterAt;
        cam = new Camera2D { Position = VigilPolygonRenderer.WorldToPx(new Vector2d(10.6, 6.7)), Zoom = new Vector2(1.3f, 1.3f) };
        AddChild(cam);
        cam.MakeCurrent();
        SetAim();
        for (int i = 0; i < 50; i++) StepSim();

        if (style == "today")
        {
            today = new VigilPolygonRenderer { Sim = sim };
            AddChild(today);
            var fx = new CanvasLayer { Layer = 8 };
            var rect = new ColorRect { Material = new ShaderMaterial { Shader = GD.Load<Shader>("res://Shaders/fog_vignette.gdshader") } };
            rect.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            fx.AddChild(rect);
            AddChild(fx);
            return;
        }

        RenderingServer.SetDefaultClearColor(Glass ? new Color(0.012f, 0.012f, 0.018f) : new Color(0.012f, 0.016f, 0.03f));
        maskView = new SubViewport { Size = new Vector2I(1280, 720), RenderTargetUpdateMode = SubViewport.UpdateMode.Always, Disable3D = true };
        AddChild(maskView);
        var black = new ColorRect { Color = Colors.Black, Size = new Vector2(1280, 720) };
        var under = new CanvasLayer { Layer = -1 };
        under.AddChild(black);
        maskView.AddChild(under);
        var add = new ShaderMaterial { Shader = GD.Load<Shader>("res://Study/study_add.gdshader") };
        maskLights = new StudyObject(new Material[] { add, add, add });
        maskView.AddChild(maskLights);

        lit = new ShaderMaterial { Shader = GD.Load<Shader>("res://Study/study_lit.gdshader") };
        lit.SetShaderParameter("mask", maskView.GetTexture());
        lit.SetShaderParameter("glass", Glass);
        lit.SetShaderParameter("shrine", VigilPolygonRenderer.WorldToPx(ShrineAt));
        lit.SetShaderParameter("uv_per_px", new Vector2(cam.Zoom.X / 1280f, cam.Zoom.Y / 720f));
        mats = new Material[] { lit, new ShaderMaterial { Shader = GD.Load<Shader>("res://Study/study_plain.gdshader") }, add };

        BuildFloor();
        BuildStone();
        BuildShrine();
        hunter = Object(HunterAt.y);
        ghostNode = Object(GhostAt.y - 0.3);
        air = Object(-100);
        Refresh();
    }

    private void SetAim()
    {
        double a = swing ? 0.10 + 0.62 * Math.Sin(time * 1.15) : 0.10;
        aim = new Vector2d(Math.Cos(a), Math.Sin(a));
        lanternAt = HunterAt + new Vector2d(0.62, 0.10) + aim * 0.12;
    }

    private void StepSim()
    {
        sim.Player.Position = HunterAt;
        sim.Step(new VigilInput(Vector2d.Zero, aim));
        var g = sim.Ghosts[0];
        g.Position = GhostAt;
        g.Velocity = Vector2d.Zero;
        g.State = GhostAiState.Patrol;
        g.FacingDir = new Vector2d(-1, -0.1).Normalized;
        g.ForceManifest(2);
        g.UpdateAnimation(1.0 / 60.0);
        for (int i = 1; i < sim.Ghosts.Count; i++) sim.Ghosts[i].State = GhostAiState.Banished;
    }

    public override void _Process(double delta)
    {
        frame++;
        time += swing ? 1.0 / 30.0 : 0.0;
        SetAim();
        if (style == "today")
        {
            StepSim();
            StepSim();
            today!.SyncDynamicNodes();
            today.QueueRedraw();
        }
        else
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            Refresh();
            spent += clock.Elapsed.TotalMilliseconds;
            if (frame % 60 == 0) GD.Print($"study: {spent / frame:0.0} ms per frame for light and figures");
        }

        if (shot != null && frame == 8)
        {
            GetViewport().GetTexture().GetImage().SavePng(shot);
            GetTree().Quit();
        }
    }

    // ---------------------------------------------------------------- light

    private void Refresh()
    {
        maskView.CanvasTransform = GetViewport().GetCanvasTransform();
        lit.SetShaderParameter("lantern", VigilPolygonRenderer.WorldToPx(lanternAt));
        lit.SetShaderParameter("aim", new Vector2((float)aim.x, -(float)aim.y));
        lit.SetShaderParameter("ghost", VigilPolygonRenderer.WorldToPx(GhostAt));

        maskLights.Begin();
        AreaLight(lanternAt, 0.17, new Color(1f / LightSamples, 0, 0));
        AreaLight(GhostAt, 0.35, new Color(0, 1f / LightSamples, 0));
        AreaLight(ShrineAt, 0.25, new Color(0, 0, 1f / LightSamples));
        maskLights.End();

        BuildHunter();
        BuildGhost();
        BuildAir();
    }

    /// <summary>Soft shadows: the visibility polygons of several points of one lamp, added up.</summary>
    private void AreaLight(Vector2d at, double size, Color share)
    {
        for (int i = 0; i < LightSamples; i++)
        {
            double r = size * Math.Sqrt((i + 0.5) / LightSamples), a = i * 2.39996;
            var eye = at + new Vector2d(Math.Cos(a), Math.Sin(a)) * r;
            var vis = sim.Level.VisibilitySolver.Compute(eye);
            if (!vis.Ok) continue;
            var c = maskLights.Px(eye, 0);
            int n = vis.Polygon.VertexCount;
            for (int k = 0; k < n; k++)
                maskLights.Tri(StudyLayer.Add, c, maskLights.Px(vis.Polygon[k], 0), maskLights.Px(vis.Polygon[(k + 1) % n], 0), Vector2.Zero, share, share, share);
        }
    }

    private void BuildAir()
    {
        air.Begin();
        var vis = sim.Level.VisibilitySolver.Compute(lanternAt);
        if (vis.Ok)
        {
            // the beam itself, cut by the walls, fading towards its sides and its end
            const int steps = 26;
            double half = 0.60, reach = 9.5;
            double mid = Math.Atan2(aim.y, aim.x);
            var o = air.Px(lanternAt, 0.5);
            for (int i = 0; i < steps; i++)
            {
                double u0 = -1 + 2.0 * i / steps, u1 = -1 + 2.0 * (i + 1) / steps;
                double Reach(double u)
                {
                    var d = new Vector2d(Math.Cos(mid + u * half), Math.Sin(mid + u * half));
                    return Math.Min(reach, sim.Level.RaycastWalls(lanternAt, d, reach));
                }
                Vector2 P(double u, double r) => air.Px(lanternAt + new Vector2d(Math.Cos(mid + u * half), Math.Sin(mid + u * half)) * r, 0.5);
                Color C(double u, double r) => new(1f, 0.70f, 0.34f, (float)(0.20 * Math.Pow(1 - u * u, 1.4) * Math.Pow(1 - r / reach, 1.5)));
                double r0 = Reach(u0), r1 = Reach(u1);
                const int rings = 5;
                for (int k = 0; k < rings; k++)
                {
                    double a0 = r0 * k / rings, a1 = r1 * k / rings, b0 = r0 * (k + 1) / rings, b1 = r1 * (k + 1) / rings;
                    air.Tri(StudyLayer.Add, P(u0, a0), P(u0, b0), P(u1, b1), Vector2.Zero, C(u0, a0), C(u0, b0), C(u1, b1));
                    air.Tri(StudyLayer.Add, P(u0, a0), P(u1, b1), P(u1, a1), Vector2.Zero, C(u0, a0), C(u1, b1), C(u1, a1));
                }
            }
            var rng = new Random(11);
            for (int i = 0; i < 70; i++)
            {
                double u = rng.NextDouble() * 2 - 1, r = 0.8 + rng.NextDouble() * 7.2;
                var d = new Vector2d(Math.Cos(mid + u * half), Math.Sin(mid + u * half));
                if (r > Reach2(d)) continue;
                double wob = time * (0.4 + rng.NextDouble()) + i;
                var p = air.Px(lanternAt + d * r, 0.5 + 0.5 * Math.Sin(wob));
                float s = 1.0f + (float)rng.NextDouble() * 1.3f;
                var c = new Color(1f, 0.84f, 0.55f, (float)(0.55 * (1 - r / 9)));
                air.Tri(StudyLayer.Add, p + new Vector2(-s, 0), p + new Vector2(0, -s), p + new Vector2(s, 0), Vector2.Zero, c, c, c);
                air.Tri(StudyLayer.Add, p + new Vector2(-s, 0), p + new Vector2(s, 0), p + new Vector2(0, s), Vector2.Zero, c, c, c);
            }
            double Reach2(Vector2d d) => sim.Level.RaycastWalls(lanternAt, d, 9.5);
        }
        air.End();
    }

    // ---------------------------------------------------------------- building blocks

    private StudyObject Object(double southY)
    {
        var o = new StudyObject(mats) { ZIndex = (int)Math.Clamp((34 - southY) * 25, 0, 4000) };
        AddChild(o);
        return o;
    }

    private static Color Vary(Color c, Random rng, double amount)
    {
        float k = 1f + (float)((rng.NextDouble() * 2 - 1) * amount);
        float t = (float)((rng.NextDouble() * 2 - 1) * amount * 0.35);
        return new Color(c.R * k + t * c.R, c.G * k, c.B * k - t * c.B);
    }

    private static Vector3d At(Vector2d p, double z) => new(p.x, p.y, z);

    /// <summary>A cut stone: front faces, a mitred bevel and a slightly tilted, faceted top. In glass: a leaded pane.</summary>
    private void Stone(StudyObject o, GeneralPolygon2d gp, double h0, double h1, double bevel, Color col, Random rng,
        double tilt = 0.05, double rough = 0.03, double? facetArea = null)
    {
        var ring = gp.Outer;
        if (h1 - h0 > 0.02)
        {
            for (int i = 0; i < ring.VertexCount; i++)
            {
                var a = ring[i];
                var b = ring[(i + 1) % ring.VertexCount];
                var n = new Vector2d(b.y - a.y, a.x - b.x);
                if (n.y >= -1e-6) continue; // only faces that look south can be seen
                n.Normalize();
                if (Glass)
                {
                    double g = 0.035;
                    var d = (b - a).Normalized;
                    Quad(o, a, b, h0, h1, n, new Color(0.02f, 0.02f, 0.025f), true);
                    Quad(o, a + d * g, b - d * g, h0 + g * 2, h1 - g * 2, n, new Color(col.R * 0.62f, col.G * 0.62f, col.B * 0.62f), false);
                }
                else Quad(o, a, b, h0, h1 - bevel, n, col, false);
            }
        }

        if (Glass)
        {
            o.Fill(StudyLayer.Plain, gp, h1, new Color(0.02f, 0.02f, 0.025f));
            foreach (var pane in Offset(gp, -0.04)) Pane(o, pane, h1, col);
            return;
        }

        var bev = Bevel(gp, bevel);
        if (bev == null)
        {
            o.Fill(StudyLayer.Lit, gp, h1, col);
            return;
        }
        var top = bev.Value.Inner;
        var tiltN = new Vector2d(rng.NextDouble() * 2 - 1, rng.NextDouble() * 2 - 1) * tilt;
        var c0 = Centre(gp);
        double Top(Vector2d p) => h1 + (p - c0).Dot(tiltN);
        var m = bev.Value.Ring;
        bool Inside(Vector2d p) => gp.Outer.DistanceSquared(p) > bevel * bevel * 0.25;
        foreach (var t in m.Triangles)
        {
            Vector3d V(int i) { var p = m.Positions[i]; return At(p, Inside(p) ? Top(p) : h1 - bevel); }
            o.Facet(V(t.a), V(t.b), V(t.c), col);
        }
        foreach (var inner in top)
        {
            var tm = Triangulate(inner, facetArea.HasValue ? 20 : 0, facetArea);
            if (tm == null) continue;
            var z = new double[tm.VertexCount];
            for (int i = 0; i < z.Length; i++)
                z[i] = Top(tm.Positions[i]) + (tm.EdgeDistance[i] > 0 ? (rng.NextDouble() * 2 - 1) * rough : 0);
            foreach (var t in tm.Triangles)
                o.Facet(At(tm.Positions[t.a], z[t.a]), At(tm.Positions[t.b], z[t.b]), At(tm.Positions[t.c], z[t.c]), col);
        }
    }

    private void Quad(StudyObject o, Vector2d a, Vector2d b, double h0, double h1, Vector2d n, Color col, bool plain)
    {
        var pa = o.Px(a, h0); var pb = o.Px(b, h0); var pc = o.Px(b, h1); var pd = o.Px(a, h1);
        if (plain)
        {
            o.Tri(StudyLayer.Plain, pa, pb, pc, Vector2.Zero, col, col, col);
            o.Tri(StudyLayer.Plain, pa, pc, pd, Vector2.Zero, col, col, col);
            return;
        }
        if (Glass)
        {
            var uv = (pa + pb + pc + pd) / 4;
            var lo = StudyObject.Height(col, h0); var hi = StudyObject.Height(col, h1);
            o.Tri(StudyLayer.Lit, pa, pb, pc, uv, lo, lo, hi);
            o.Tri(StudyLayer.Lit, pa, pc, pd, uv, lo, hi, hi);
            return;
        }
        var n3 = new Vector3d(n.x * 0.96, n.y * 0.96, 0.28);
        o.FacetN(At(a, h0), At(b, h0), At(b, h1), n3, col);
        o.FacetN(At(a, h0), At(b, h1), At(a, h1), n3, col);
    }

    private void Pane(StudyObject o, GeneralPolygon2d pane, double h, Color col)
    {
        if (pane.Area < 0.0015) return;
        o.Fill(StudyLayer.Lit, pane, h, col, o.Px(Centre(pane), h));
    }

    // ---------------------------------------------------------------- the scene

    private void BuildFloor()
    {
        var o = Object(40);
        var rng = new Random(5);
        var room = Rect(-0.05, 1.0, 21.5, 15.3);
        var solids = sim.Level.Obstacles.Where(x => x.Active && x.Kind == ObstacleKind.SolidWall).Select(x => x.Polygon).ToList();
        var rosette = Disc(ShrineAt, 2.35, 48);

        if (!Glass)
        {
            o.Fill(StudyLayer.Lit, room, 0, new Color(0.10f, 0.10f, 0.12f));
            var free = Minus(new[] { room }, solids.Concat(new[] { rosette }));
            var sites = new List<Vector2d>();
            for (double y = 0.6; y < 16; y += 1.02)
                for (double x = -0.4; x < 22; x += 1.18)
                    sites.Add(new Vector2d(x + ((int)(y / 1.02) % 2) * 0.59 + (rng.NextDouble() - 0.5) * 0.62, y + (rng.NextDouble() - 0.5) * 0.52));
            foreach (var part in free)
                foreach (var cell in Cells(part, sites))
                    foreach (var s in Offset(cell, -0.025))
                        if (s.Area > 0.03) Stone(o, s, 0, 0.05, 0.055, Vary(FloorColour(Centre(s)), rng, 0.20), rng, tilt: 0.055, rough: 0.0);
            Rosette(o, rng);
        }
        else
        {
            o.Fill(StudyLayer.Plain, room, 0, new Color(0.018f, 0.018f, 0.024f));
            var border = 0.42;
            var free = Minus(new[] { room }, solids.Concat(new[] { rosette }));
            foreach (var part in free)
            {
                var inner = Offset(part, -border);
                // diamond quarries inside, a run of small panes along the walls
                for (int i = -16; i < 40; i++)
                    for (int j = -2; j < 26; j++)
                    {
                        var c = new Vector2d(i * 0.94 + (j % 2) * 0.47, j * 0.68);
                        var d = Poly(c + new Vector2d(0.47, 0), c + new Vector2d(0, 0.68), c + new Vector2d(-0.47, 0), c + new Vector2d(0, -0.68));
                        foreach (var q in Clip(d, inner))
                            foreach (var p in Offset(q, -0.028)) Pane(o, p, 0, GlassFloor(Centre(p), rng));
                    }
                var strip = Minus(new[] { part }, inner);
                foreach (var st in strip)
                {
                    var sites = new List<Vector2d>();
                    for (int i = 0; i < 90; i++)
                    {
                        var ring = st.Outer;
                        double len = ring.ArcLength, want = len * i / 90, run = 0;
                        for (int k = 0; k < ring.VertexCount; k++)
                        {
                            var a = ring[k]; var b = ring[(k + 1) % ring.VertexCount];
                            double l = (b - a).Length;
                            if (run + l >= want) { sites.Add(a + (b - a) * ((want - run) / l)); break; }
                            run += l;
                        }
                    }
                    foreach (var cell in Cells(st, sites))
                        foreach (var p in Offset(cell, -0.028)) Pane(o, p, 0, Vary(new Color(0.16f, 0.16f, 0.46f), rng, 0.35));
                }
            }
            Rosette(o, rng);
        }

        // soft dark where stone meets the floor
        foreach (var gp in sim.Level.Obstacles.Where(x => x.Active && x.Kind != ObstacleKind.ShortcutGate).Select(x => x.Polygon))
            for (int k = 0; k < 18; k++)
                foreach (var r in Offset(gp, 0.02 + 0.028 * k)) o.Fill(StudyLayer.Plain, r, 0, new Color(0, 0, 0.01f, 0.048f));
        o.End();
    }

    private static Color FloorColour(Vector2d p) => p.x > 16 ? new Color(0.50f, 0.40f, 0.44f) : new Color(0.46f, 0.47f, 0.50f);

    private static Color GlassFloor(Vector2d p, Random rng)
    {
        var a = p.x > 16 ? new Color(0.36f, 0.14f, 0.44f) : new Color(0.10f, 0.27f, 0.52f);
        var b = p.x > 16 ? new Color(0.22f, 0.12f, 0.46f) : new Color(0.10f, 0.42f, 0.46f);
        return Vary(a.Lerp(b, (float)rng.NextDouble()), rng, 0.30);
    }

    private void Rosette(StudyObject o, Random rng)
    {
        double[] radii = { 0.95, 1.45, 2.0, 2.32 };
        int[] counts = { 8, 16, 16, 32 };
        for (int r = 0; r < radii.Length - 1; r++)
        {
            int n = counts[r];
            for (int i = 0; i < n; i++)
            {
                double a0 = Math.PI * 2 * i / n + r * 0.2, a1 = Math.PI * 2 * (i + 1) / n + r * 0.2;
                var pts = new List<Vector2d>();
                for (int k = 0; k <= 4; k++) pts.Add(Pol(radii[r + 1], a0 + (a1 - a0) * k / 4));
                for (int k = 4; k >= 0; k--) pts.Add(Pol(radii[r], a0 + (a1 - a0) * k / 4));
                foreach (var s in Offset(Poly(pts.ToArray()), -0.028))
                {
                    bool odd = (i + r) % 2 == 0;
                    if (Glass) Pane(o, s, 0, Vary(r == 1 ? (odd ? new Color(0.85f, 0.52f, 0.12f) : new Color(0.16f, 0.24f, 0.62f)) : (odd ? new Color(0.14f, 0.30f, 0.62f) : new Color(0.80f, 0.66f, 0.30f)), rng, 0.18));
                    else Stone(o, s, 0, 0.06, 0.05, Vary(odd ? new Color(0.56f, 0.50f, 0.42f) : new Color(0.40f, 0.36f, 0.36f), rng, 0.10), rng, tilt: 0.03, rough: 0);
                }
            }
        }
        Vector2d Pol(double r, double a) => ShrineAt + new Vector2d(Math.Cos(a), Math.Sin(a)) * r;
    }

    private void BuildStone()
    {
        var rng = new Random(9);
        var done = new List<GeneralPolygon2d>();
        var walls = sim.Level.Obstacles.Where(x => x.Active && x.Kind == ObstacleKind.SolidWall).Select(x => (x.Polygon, x.ExtrudeHeight)).ToList();
        walls.Add((Rect(-1.6, 0, 0, 16.8), 2.6));
        foreach (var (gp, height) in walls)
        {
            var b = gp.Outer.Bounds;
            if (b.Min.x > 24 || b.Min.y > 17) continue;
            var own = done.Count == 0 ? new List<GeneralPolygon2d> { gp } : Minus(new[] { gp }, done);
            done.Add(gp);
            bool flat = b.Width > b.Height;
            double length = flat ? b.Width : b.Height, depth = flat ? b.Height : b.Width;
            for (int course = 0; course < 2; course++)
            {
                double d0 = depth * course / 2, d1 = depth * (course + 1) / 2;
                double s = course == 0 ? 0 : -0.75;
                while (s < length)
                {
                    double e = s + 1.25 + rng.NextDouble() * 0.65;
                    if (length - e < 0.6) e = length;
                    var cell = flat
                        ? Rect(b.Min.x + Math.Max(0, s), b.Min.y + d0, b.Min.x + e, b.Min.y + d1)
                        : Rect(b.Min.x + d0, b.Min.y + Math.Max(0, s), b.Min.x + d1, b.Min.y + e);
                    s = e;
                    foreach (var piece in own.SelectMany(w => Clip(cell, new[] { w })))
                    {
                        if (piece.Area < 0.02) continue;
                        var south = piece.Outer.Bounds.Min.y;
                        var o = Object(south);
                        var baseCol = Glass ? new Color(0.24f, 0.24f, 0.42f) : new Color(0.44f, 0.47f, 0.56f);
                        double top = height + (rng.NextDouble() - 0.5) * 0.12;
                        foreach (var q in Offset(piece, -0.012))
                        {
                            Stone(o, q, 0, height * 0.5, 0.05, Vary(baseCol, rng, 0.16), rng);
                            Stone(o, q, height * 0.5, top, 0.13, Vary(baseCol, rng, 0.16), rng, tilt: 0.05, rough: 0.05, facetArea: 0.28);
                        }
                        o.End();
                    }
                }
            }
        }
        Column(PillarAt, 0.95, rng);
        Gate(rng);
        Rubble(rng);
    }

    private void Column(Vector2d c, double r, Random rng)
    {
        var o = Object(c.y - r);
        var stone = Glass ? new Color(0.34f, 0.30f, 0.50f) : new Color(0.62f, 0.55f, 0.50f);
        Stone(o, Disc(c, r, 8, Math.PI / 8), 0, 0.42, 0.10, stone, rng, tilt: 0);
        Stone(o, Disc(c, r * 0.76, 8, Math.PI / 8), 0.42, 1.75, 0.04, Vary(stone, rng, 0.1), rng, tilt: 0);
        var cap = Disc(c, r * 0.98, 8, Math.PI / 8);
        Stone(o, cap, 1.75, 2.10, 0.12, stone, rng, tilt: 0);

        // brittle: the top is already cracked where the Voronoi shards will break, with embers in the gaps
        var top = Offset(cap, -0.13)[0];
        var sites = new List<Vector2d> { c + new Vector2d(0.1, 0.05) };
        for (int i = 0; i < 6; i++) sites.Add(c + new Vector2d(Math.Cos(i * 1.05 + 0.4), Math.Sin(i * 1.05 + 0.4)) * r * (0.55 + 0.25 * rng.NextDouble()));
        o.Fill(StudyLayer.Plain, top, 2.10, new Color(0.95f, 0.42f, 0.10f));
        int k = 0;
        foreach (var cell in Cells(top, sites))
            foreach (var s in Offset(cell, -0.030))
            {
                if (Glass) Pane(o, s, 2.12, Vary(k++ % 2 == 0 ? new Color(0.80f, 0.16f, 0.14f) : new Color(0.90f, 0.56f, 0.14f), rng, 0.2));
                else Stone(o, s, 2.10, 2.17, 0.05, Vary(stone, rng, 0.14), rng, tilt: 0.10);
            }
        o.End();
    }

    private void Gate(Random rng)
    {
        var iron = Glass ? new Color(0.90f, 0.58f, 0.16f) : new Color(0.86f, 0.58f, 0.30f);
        for (int i = 0; i < 6; i++)
        {
            double y = 6.80 + i * 0.68;
            var c = new Vector2d(15.58, y);
            var o = Object(y - 0.1);
            Stone(o, Disc(c, 0.17, 6), 0, 2.15, 0.04, Vary(iron, rng, 0.12), rng, tilt: 0);
            // spear head
            var a = At(c + new Vector2d(-0.25, 0), 2.2); var b = At(c + new Vector2d(0.25, 0), 2.2);
            var tip = At(c, 3.05); var low = At(c, 1.98);
            if (Glass)
            {
                var uv = o.Px(c, 2.4);
                o.Tri(StudyLayer.Plain, o.Px(c + new Vector2d(-0.30, 0), 2.2), o.Px(c, 3.2), o.Px(c + new Vector2d(0.30, 0), 2.2), uv, new Color(0.02f, 0.02f, 0.025f), new Color(0.02f, 0.02f, 0.025f), new Color(0.02f, 0.02f, 0.025f));
                o.Tri(StudyLayer.Lit, o.Px(c + new Vector2d(-0.22, 0), 2.24), o.Px(c, 2.95), o.Px(c + new Vector2d(0.22, 0), 2.24), uv, StudyObject.Height(iron, 2.2), StudyObject.Height(iron, 2.9), StudyObject.Height(iron, 2.2));
            }
            else
            {
                o.FacetN(a, tip, At(c, 2.2), new Vector3d(-0.70, -0.55, 0.45).Normalized, iron);
                o.FacetN(At(c, 2.2), tip, b, new Vector3d(0.70, -0.55, 0.45).Normalized, iron);
                o.FacetN(a, At(c, 2.2), low, new Vector3d(-0.6, -0.75, -0.1).Normalized, iron);
                o.FacetN(At(c, 2.2), b, low, new Vector3d(0.6, -0.75, -0.1).Normalized, iron);
            }
            o.End();
        }
        foreach (double h in new[] { 0.55, 1.75 })
        {
            var o = Object(6.6);
            o.ZIndex = (int)((34 - 6.55) * 25);
            Stone(o, Rect(15.52, 6.5, 15.70, 10.5), h, h + 0.12, 0.03, iron, rng, tilt: 0);
            o.End();
        }
    }

    private void Rubble(Random rng)
    {
        var o = Object(13);
        foreach (var (cx, cy, s) in new[] { (12.75, 3.35, 0.34), (12.3, 2.75, 0.22), (10.1, 3.1, 0.26), (13.4, 2.7, 0.16), (14.6, 11.6, 0.4), (14.0, 12.2, 0.24), (2.2, 3.4, 0.34), (1.6, 2.8, 0.2), (19.2, 4.9, 0.36), (19.9, 5.4, 0.2) })
        {
            var pts = new List<Vector2d>();
            for (int i = 0; i < 7; i++) pts.Add(new Vector2d(cx, cy) + new Vector2d(Math.Cos(i * 0.9 + s * 9), Math.Sin(i * 0.9 + s * 9)) * s * (0.7 + 0.5 * rng.NextDouble()));
            var hull = Poly(pts.ToArray());
            foreach (var r in Offset(hull, 0.07)) o.Fill(StudyLayer.Plain, r, 0, new Color(0, 0, 0.01f, 0.4f));
            Stone(o, hull, 0, s * 0.9, s * 0.35, Vary(Glass ? new Color(0.30f, 0.26f, 0.46f) : new Color(0.52f, 0.50f, 0.52f), rng, 0.15), rng, tilt: 0.25);
        }
        o.End();
    }

    private void BuildShrine()
    {
        var o = Object(ShrineAt.y - 0.8);
        var rng = new Random(3);
        var stone = Glass ? new Color(0.30f, 0.30f, 0.56f) : new Color(0.60f, 0.56f, 0.52f);
        Stone(o, Disc(ShrineAt, 0.88, 8, Math.PI / 8), 0, 0.30, 0.09, stone, rng, tilt: 0);
        Stone(o, Disc(ShrineAt, 0.58, 8, Math.PI / 8), 0.30, 0.72, 0.09, stone, rng, tilt: 0);
        var c = o.Px(ShrineAt, 1.35);
        o.Fan(StudyLayer.Add, c, 92, 92, new Color(1f, 0.58f, 0.20f, 0.42f), new Color(1f, 0.45f, 0.10f, 0f));
        Gem(o, c, 13, 27, new Color(1.0f, 0.86f, 0.50f), new Color(1.0f, 0.52f, 0.14f));
        for (int i = 0; i < 6; i++)
        {
            double a = i * Math.PI / 3 + 0.5;
            Candle(o, ShrineAt + new Vector2d(Math.Cos(a) * 1.18, Math.Sin(a) * 1.18), 0.22 + 0.12 * ((i * 5) % 3), rng);
        }
        o.End();
    }

    private void Candle(StudyObject o, Vector2d p, double h, Random rng)
    {
        Stone(o, Disc(p, 0.085, 6), 0, h, 0.02, new Color(0.90f, 0.82f, 0.66f), rng, tilt: 0);
        var f = o.Px(p, h) - new Vector2(0, 7);
        o.Fan(StudyLayer.Add, f, 20, 20, new Color(1f, 0.6f, 0.2f, 0.45f), new Color(1f, 0.5f, 0.1f, 0f), 14);
        Gem(o, f, 2.6f, 6.5f, new Color(1f, 0.95f, 0.75f), new Color(1f, 0.62f, 0.2f));
    }

    private static void Gem(StudyObject o, Vector2 c, float w, float h, Color light, Color dark)
    {
        var top = c + new Vector2(0, -h); var bottom = c + new Vector2(0, h * 0.7f);
        var l = c + new Vector2(-w, 0); var r = c + new Vector2(w, 0); var m = c + new Vector2(-w * 0.15f, h * 0.05f);
        void T(Vector2 a, Vector2 b, Vector2 d, float k) { var q = dark.Lerp(light, k); o.Tri(StudyLayer.Plain, a, b, d, Vector2.Zero, q, q, q); }
        T(top, l, m, 0.75f); T(top, m, r, 1.0f); T(bottom, l, m, 0.15f); T(bottom, m, r, 0.45f);
    }

    // ---------------------------------------------------------------- figures

    /// <summary>
    /// One polygon of a figure that stands upright. Coordinates are figure units (x to the right, y up from the feet).
    /// Faceted: quality triangles over a cushion. Glass: Voronoi panes in lead.
    /// </summary>
    private void Shape(StudyObject o, Vector2 foot, float scale, Vector2d[] pts, Color col, double dome, double area, int panes, Random rng,
        double glow = 0, float alpha = 1)
    {
        var gp = Poly(pts);
        Vector2 P(Vector2d p) => foot + new Vector2((float)p.x, -(float)p.y) * scale;
        float hScale = scale / o.Lift;
        Color C(Color c, Vector2d p) => StudyObject.Height(c, p.y * hScale);
        if (Glass)
        {
            var lead = new Color(0.02f, 0.02f, 0.025f);
            foreach (var outer in Offset(gp, 0.022))
            {
                var m0 = Triangulate(outer);
                if (m0 != null) foreach (var t in m0.Triangles) o.Tri(StudyLayer.Plain, P(m0.Positions[t.a]), P(m0.Positions[t.b]), P(m0.Positions[t.c]), Vector2.Zero, lead, lead, lead);
            }
            var b = gp.Outer.Bounds;
            var sites = new List<Vector2d>();
            for (int i = 0; i < panes; i++) sites.Add(new Vector2d(b.Min.x + b.Width * ((i * 0.618 + 0.3) % 1.0), b.Min.y + b.Height * (i + 0.5) / panes));
            foreach (var cell in panes > 1 ? Cells(gp, sites) : new List<GeneralPolygon2d> { gp })
                foreach (var pane in Offset(cell, -0.014))
                {
                    var m = Triangulate(pane);
                    if (m == null || pane.Area < 0.0004) continue;
                    var c = Vary(col, rng, 0.28);
                    var centre = P(Centre(pane));
                    foreach (var t in m.Triangles)
                    {
                        if (glow > 0)
                        {
                            var g = new Color(c.R, c.G, c.B, 1);
                            o.Tri(StudyLayer.Plain, P(m.Positions[t.a]), P(m.Positions[t.b]), P(m.Positions[t.c]), Vector2.Zero, g, g, g);
                        }
                        else o.Tri(StudyLayer.Lit, P(m.Positions[t.a]), P(m.Positions[t.b]), P(m.Positions[t.c]), centre, C(c, m.Positions[t.a]), C(c, m.Positions[t.b]), C(c, m.Positions[t.c]));
                    }
                }
            return;
        }

        var mesh = Triangulate(gp, 22, area);
        if (mesh == null) return;
        var z = new double[mesh.VertexCount];
        for (int i = 0; i < z.Length; i++) z[i] = dome * Math.Sqrt(mesh.EdgeDistance[i]) * (0.85 + 0.3 * rng.NextDouble());
        foreach (var t in mesh.Triangles)
        {
            Vector2d a = mesh.Positions[t.a], b = mesh.Positions[t.b], c = mesh.Positions[t.c];
            var n = (new Vector3d(b.x - a.x, b.y - a.y, z[t.b] - z[t.a])).Cross(new Vector3d(c.x - a.x, c.y - a.y, z[t.c] - z[t.a]));
            n.Normalize();
            if (n.z < 0) n = -n;
            if (glow > 0)
            {
                // spirit stuff shines by itself: rims and facets that turn away glow, the heart stays deep
                double rim = 1 - n.z;
                double facing = 0.5 + 0.5 * (n.x * -0.8 + n.y * 0.5);
                float k = (float)Math.Clamp(rim * 1.1 + 0.30 * facing, 0, 1);
                k = k * k * (3 - 2 * k);
                var q = new Color(col.R * 0.16f, col.G * 0.30f, col.B * 0.52f).Lerp(new Color(0.72f, 1.0f, 1.0f), k * (float)glow);
                q.A = alpha;
                o.Tri(StudyLayer.Plain, P(a), P(b), P(c), Vector2.Zero, q, q, q);
            }
            else
            {
                // the figure leans towards the viewer: part of its facet normal points south instead of up
                var world = new Vector3d(n.x, n.y * 0.75 - n.z * 0.42, n.z * 0.80);
                world.Normalize();
                o.Tri(StudyLayer.Lit, P(a), P(b), P(c), new Vector2(3f + (float)world.x, -(float)world.y), C(col, a), C(col, b), C(col, c));
            }
        }
    }

    private static Vector2d[] V(params double[] xy)
    {
        var r = new Vector2d[xy.Length / 2];
        for (int i = 0; i < r.Length; i++) r[i] = new Vector2d(xy[2 * i], xy[2 * i + 1]);
        return r;
    }

    private void BuildHunter()
    {
        var o = hunter;
        o.Begin();
        var rng = new Random(21);
        var foot = o.Px(HunterAt, 0) + new Vector2(0, 6);
        const float s = 62;
        o.Fan(StudyLayer.Plain, foot, 30, 13, new Color(0, 0, 0, 0.62f), new Color(0, 0, 0, 0));
        double sway = Math.Sin(time * 2.1) * 0.03;
        var cloth = Glass ? new Color(0.78f, 0.10f, 0.14f) : new Color(0.66f, 0.13f, 0.12f);
        var dark = Glass ? new Color(0.36f, 0.05f, 0.12f) : new Color(0.32f, 0.08f, 0.10f);
        var leather = Glass ? new Color(0.50f, 0.32f, 0.16f) : new Color(0.36f, 0.26f, 0.20f);
        var steel = Glass ? new Color(0.72f, 0.86f, 0.95f) : new Color(0.85f, 0.90f, 1.0f);

        // cloak behind, boots, coat, blade arm, hood, lantern arm
        Shape(o, foot, s, V(-0.16, 1.02, 0.10, 1.05, 0.20, 0.60, 0.14, 0.16, -0.02, 0.10, -0.14, 0.18, -0.26, 0.05, -0.40 + sway, 0.14, -0.56 + sway * 2, 0.03, -0.62 + sway * 2, 0.20, -0.44 + sway, 0.62), dark, 0.16, 0.012, 7, rng);
        Shape(o, foot, s, V(-0.14, 0.26, 0.00, 0.26, 0.02, 0.06, 0.10, 0.00, -0.14, 0.00), leather, 0.06, 0.006, 1, rng);
        Shape(o, foot, s, V(0.06, 0.26, 0.20, 0.26, 0.22, 0.04, 0.31, -0.03, 0.06, -0.03), leather, 0.06, 0.006, 1, rng);
        Shape(o, foot, s, V(-0.20, 0.98, 0.18, 0.98, 0.26, 0.62, 0.32, 0.22, 0.18, 0.15, 0.06, 0.24, -0.06, 0.14, -0.22, 0.24, -0.27, 0.60), cloth, 0.17, 0.010, 8, rng);
        Shape(o, foot, s, V(-0.22, 0.60, 0.26, 0.60, 0.27, 0.53, -0.23, 0.53), leather, 0.05, 0.006, 1, rng);

        // blade held low behind: two long facets along a ridge
        var hand = new Vector2d(-0.36, 0.46); var tip = new Vector2d(-1.18, 0.86 + sway);
        var dir = (tip - hand).Normalized; var side = new Vector2d(-dir.y, dir.x) * 0.062;
        if (Glass) Shape(o, foot, s, new[] { hand + side, tip, hand - side }, steel, 0, 1, 3, rng);
        else
        {
            Vector2 P(Vector2d p) => foot + new Vector2((float)p.x, -(float)p.y) * s;
            var ca = StudyObject.Height(steel, 1.2);
            o.Tri(StudyLayer.Lit, P(hand + side), P(tip), P(hand), new Vector2(3.45f, -0.72f), ca, ca, ca);
            o.Tri(StudyLayer.Lit, P(hand - side), P(tip), P(hand), new Vector2(3.62f, 0.30f), ca, ca, ca);
        }
        Shape(o, foot, s, V(-0.42, 0.56, -0.28, 0.34, -0.24, 0.37, -0.38, 0.59), new Color(0.80f, 0.60f, 0.26f), 0.03, 0.006, 1, rng);
        Shape(o, foot, s, V(-0.20, 0.95, -0.08, 0.88, -0.30, 0.42, -0.42, 0.46), cloth, 0.07, 0.008, 2, rng);

        // mantle and pointed hood with a dark opening
        Shape(o, foot, s, V(-0.30, 0.86, -0.24, 1.00, -0.08, 1.08, 0.12, 1.08, 0.26, 0.98, 0.30, 0.84, 0.14, 0.78, 0.00, 0.83, -0.14, 0.77), cloth, 0.12, 0.008, 4, rng);
        Shape(o, foot, s, V(-0.19, 1.00, 0.16, 0.99, 0.23, 1.16, 0.20, 1.32, 0.06, 1.46, -0.12, 1.50, -0.34, 1.44, -0.22, 1.36, -0.24, 1.16), cloth, 0.16, 0.008, 5, rng);
        Shape(o, foot, s, V(0.02, 1.05, 0.15, 1.05, 0.20, 1.17, 0.16, 1.30, 0.05, 1.32, -0.02, 1.20), new Color(0.05f, 0.04f, 0.05f), 0.02, 0.01, 1, rng);
        var eye = foot + new Vector2(0.095f, -1.19f) * s;
        o.Fan(StudyLayer.Plain, eye, 1.7f, 1.3f, new Color(1f, 0.88f, 0.6f), new Color(1f, 0.8f, 0.4f), 8);
        o.Fan(StudyLayer.Plain, eye + new Vector2(4.6f, 0), 1.5f, 1.2f, new Color(1f, 0.88f, 0.6f), new Color(1f, 0.8f, 0.4f), 8);

        // arm and lantern: iron cage around a burning pane
        double lift = aim.y * 0.16;
        Shape(o, foot, s, V(0.10, 0.94, 0.22, 0.98, 0.56, 0.86 + lift, 0.54, 0.77 + lift), cloth, 0.07, 0.008, 2, rng);
        var l = foot + new Vector2(0.60f, -(0.60f + (float)lift)) * s;
        var ironC = new Color(0.10f, 0.08f, 0.07f);
        o.Tri(StudyLayer.Plain, l + new Vector2(-9, -9), l + new Vector2(0, -19), l + new Vector2(9, -9), Vector2.Zero, ironC, ironC, ironC);
        Gem(o, l, 8.5f, 12f, new Color(1f, 0.97f, 0.80f), new Color(1f, 0.70f, 0.28f));
        o.Tri(StudyLayer.Plain, l + new Vector2(-7, 9), l + new Vector2(7, 9), l + new Vector2(0, 14), Vector2.Zero, ironC, ironC, ironC);
        o.Fan(StudyLayer.Add, l, 30, 30, new Color(1f, 0.80f, 0.45f, 0.70f), new Color(1f, 0.6f, 0.2f, 0f));
        o.Fan(StudyLayer.Add, l, 120, 120, new Color(1f, 0.62f, 0.24f, 0.34f), new Color(1f, 0.5f, 0.15f, 0f));
        o.End();
    }

    private void BuildGhost()
    {
        var o = ghostNode;
        o.Begin();
        var rng = new Random(4);
        double t = time * 1.7;
        var foot = o.Px(GhostAt, 0.30 + 0.10 * Math.Sin(t)) + new Vector2(0, 8);
        const float s = 74;
        o.Fan(StudyLayer.Add, o.Px(GhostAt, 0.9), 130, 130, new Color(0.20f, 0.62f, 0.90f, 0.30f), new Color(0.1f, 0.4f, 0.8f, 0f));
        double w(double y, double k) => Math.Sin(t * 1.3 + y * 5 + k) * 0.05 * (1.2 - y);

        Vector2d[] Veil(double grow, double k)
        {
            var left = V(-0.10, 1.52, -0.26, 1.40, -0.30, 1.20, -0.24, 1.04, -0.42, 0.90, -0.70, 0.76, -0.80, 0.60, -0.62, 0.64, -0.40, 0.66, -0.34, 0.44, -0.42, 0.18, -0.50, -0.02);
            var tail = V(-0.30, 0.12, -0.20, -0.16, -0.06, 0.10, 0.08, -0.22, 0.20, 0.08, 0.38, -0.14, 0.42, 0.12, 0.62, 0.00);
            var right = V(0.46, 0.40, 0.40, 0.66, 0.54, 0.74, 0.60, 0.62, 0.68, 0.80, 0.50, 0.96, 0.28, 1.04, 0.32, 1.20, 0.24, 1.42, 0.08, 1.54);
            return left.Concat(tail).Concat(right).Select(p => new Vector2d(p.x * grow + w(p.y, k), (p.y - 0.7) * grow + 0.7)).ToArray();
        }

        var body = Glass ? new Color(0.80f, 0.90f, 1.0f) : new Color(0.22f, 0.52f, 0.78f);
        if (Glass) Shape(o, foot, s, Veil(1.0, 0), body, 0, 1, 26, rng, glow: 1);
        else
        {
            Shape(o, foot, s, Veil(1.16, 1.4), body, 0.10, 0.05, 1, rng, glow: 0.55, alpha: 0.26f);
            Shape(o, foot, s, Veil(1.0, 0), body, 0.26, 0.016, 1, rng, glow: 1.0, alpha: 0.96f);
        }

        // hollow eyes and mouth, looking at the hunter
        var hole = new Color(0.01f, 0.03f, 0.08f);
        foreach (var (x, y, rx, ry) in new[] { (-0.17, 1.24, 0.062, 0.095), (0.05, 1.24, 0.070, 0.105), (-0.07, 1.00, 0.070, 0.135) })
        {
            var c = foot + new Vector2((float)(x + w(y, 0)), -(float)y) * s;
            o.Fan(StudyLayer.Plain, c, (float)rx * s, (float)ry * s, hole, hole, 10);
            if (y > 1.1) o.Fan(StudyLayer.Plain, c + new Vector2(-1, 1), 1.9f, 2.3f, new Color(0.9f, 1f, 1f), new Color(0.5f, 0.9f, 1f), 6);
        }
        o.End();
    }
}
