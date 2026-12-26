using Godot;
using g3;
using LanternLane.Vigil.Core.Boiler;
using static LanternLane.Vigil.Godot.Study.StudyGeometry;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// The 14 by 9 m Gothic boiler cellar (docs/vigil/concepts/gothic/02-boiler-cellar.jpg and docs/vigil/boiler-3d-trial.md):
/// wet stone slabs, vaulted walls, four stone pillars, two low curbs (0.46 m — cast shadows only when the lantern sits on the floor),
/// riveted copper boiler and pipes, angled flat brass reflector plates, floor puddle, and dynamic props (planted blade, floor lantern, dropped Küster plates).
/// </summary>
public sealed partial class BoilerPlace : Node3D
{
    private readonly BoilerFight fight;
    private readonly MeshBin dynMetal = new(), dynGlow = new(), dynPuddle = new(), hunterShadowBin = new();
    private readonly ArrayMesh dynMetalMesh = new(), dynGlowMesh = new(), dynPuddleMesh = new(), hunterShadowMesh = new();
    private readonly MeshInstance3D hunterShadowCaster;
    private readonly Random rng = new(42);
    private double puddleFlash;

    private static readonly Color Brass = new(0.86f, 0.64f, 0.28f), DarkBrass = new(0.50f, 0.35f, 0.16f);
    private static readonly Color Copper = new(0.76f, 0.44f, 0.30f), DarkIron = new(0.22f, 0.23f, 0.26f);
    private static readonly Color Steel = new(0.78f, 0.85f, 0.96f), Edge = new(0.96f, 0.98f, 1.0f);

    public BoilerPlace(BoilerFight fight)
    {
        this.fight = fight;
        BuildFloor();
        BuildWallsAndBackdrop();
        BuildPillarsAndCurbs();
        BuildCoppersAndBrassPlates();
        BuildAtmosphere();

        // Dynamic props rebuilt per frame: planted blade, placed floor lantern, dropped Küster mirror plates
        AddChild(new MeshInstance3D { Mesh = dynMetalMesh, MaterialOverride = Surfaces.Of("brass"), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        var bright = Stage.Shade("glow");
        bright.SetShaderParameter("strength", 2.0f);
        AddChild(new MeshInstance3D { Mesh = dynGlowMesh, MaterialOverride = bright, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        AddChild(new MeshInstance3D { Mesh = dynPuddleMesh, MaterialOverride = Stage.Shade("shine"), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });

        // Dynamic ShadowsOnly prism for the hunter's own moving body shadow when the lantern sits on the floor!
        hunterShadowCaster = new MeshInstance3D
        {
            Mesh = hunterShadowMesh,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.ShadowsOnly,
            Visible = false
        };
        AddChild(hunterShadowCaster);
        BuildHunterShadowCylinder();
    }

    public void FlashPuddle() => puddleFlash = 1.0;

    private Color Vary(Color c, double amount)
    {
        float k = 1f + (float)((rng.NextDouble() * 2 - 1) * amount);
        return new Color(Math.Clamp(c.R * k, 0, 1), Math.Clamp(c.G * k, 0, 1), Math.Clamp(c.B * k, 0, 1));
    }

    private void Put(MeshBin bin, Material m, GeometryInstance3D.ShadowCastingSetting shadow = GeometryInstance3D.ShadowCastingSetting.On)
    {
        var node = bin.Node(m);
        node.CastShadow = shadow;
        AddChild(node);
    }

    private void BuildFloor()
    {
        double w = BoilerFight.Width, d = BoilerFight.Depth;
        var bed = new MeshBin();
        var outer = Rect(-0.4, -0.4, w + 0.4, d + 0.4);
        var tri = Triangulate(outer, 24, 0.5)!;
        foreach (var t in tri.Triangles)
        {
            Vector2d a = tri.Positions[t.a], b = tri.Positions[t.b], c = tri.Positions[t.c];
            bed.Tri(new(a.x, a.y, -0.02), new(b.x, b.y, -0.02), new(c.x, c.y, -0.02), Vector3d.AxisZ, new Color(0.24f, 0.22f, 0.24f));
        }
        Put(bed, Surfaces.Of("floor-slabs-plain", wet: 0.35f), GeometryInstance3D.ShadowCastingSetting.Off);

        // Voronoi stone slabs across the 14x9 floor
        var slabs = new MeshBin();
        var sites = new List<Vector2d>();
        for (double y = 0.4; y < d + 0.6; y += 1.05)
            for (double x = -0.2; x < w + 0.8; x += 1.18)
                sites.Add(new Vector2d(x + ((int)(y / 1.05) % 2) * 0.55 + (rng.NextDouble() - 0.5) * 0.42, y + (rng.NextDouble() - 0.5) * 0.38));

        int seed = 10;
        foreach (var cell in Cells(Rect(0, 0, w, d), sites))
        {
            foreach (var s in Offset(cell, -0.018))
            {
                if (s.Area < 0.03) continue;
                StoneMason.Block(slabs, s, -0.03, 0.032 + 0.008 * (rng.NextDouble() - 0.5),
                    Vary(new Color(0.54f, 0.53f, 0.58f), 0.11),
                    new StoneMason.Cut { Bevel = 0.024, Relief = 0.007, Grain = 0.42, MaxArea = 0.04, Tilt = 0.010, AllSides = true }, seed++);
            }
        }
        Put(slabs, Surfaces.Of("floor-slabs-plain", wet: 0.42f), GeometryInstance3D.ShadowCastingSetting.Off);
    }

    private void BuildWallsAndBackdrop()
    {
        double w = BoilerFight.Width, d = BoilerFight.Depth;
        var walls = new MeshBin();
        var iron = new MeshBin();
        var brass = new MeshBin();
        var glow = new MeshBin();

        // North, West, East tall walls (5.4 m) and low South kerb (0.34 m) so Eye.Low never clips
        int seed = 500;
        void WallStrip(double x0, double y0, double x1, double y1, double h)
        {
            int layers = Math.Max(1, (int)Math.Round(h / 0.72));
            for (int l = 0; l < layers; l++)
            {
                double z0 = h * l / layers, z1 = h * (l + 1) / layers - 0.012;
                StoneMason.Block(walls, Rect(x0, y0, x1, y1), z0, z1, Vary(new Color(0.46f, 0.42f, 0.45f), 0.10),
                    new StoneMason.Cut { Bevel = 0.035, Relief = 0.022, Grain = 0.40, MaxArea = 0.12, AllSides = true }, seed++);
            }
        }

        WallStrip(-0.65, -0.35, w + 0.65, 0.0, 0.34);     // South kerb
        WallStrip(-0.65, d, w + 0.65, d + 0.75, 5.6);     // North wall
        WallStrip(-0.65, 0.0, 0.0, d, 5.2);               // West wall
        WallStrip(w, 0.0, w + 0.65, d, 5.2);              // East wall

        // Flanking buttress piers along north wall (kept clear of the center furnace grate at x = 7.0)
        foreach (double x in new[] { 3.0, 11.0 })
            StoneMason.Block(walls, Rect(x - 0.28, d - 0.14, x + 0.28, d + 0.32), 0, 5.4, new Color(0.42f, 0.40f, 0.46f),
                new StoneMason.Cut { Bevel = 0.03, Relief = 0.015, MaxArea = 0.12, AllSides = true }, seed++);

        // Atmospheric north-wall boiler furnace grate + interlocking brass cogwheels + overhead pipes
        var grateCenter = new Vector3d(7.0, d - 0.085, 1.35);
        for (int i = 0; i < 16; i++)
        {
            double a0 = i * Math.PI * 2 / 16, a1 = (i + 1) * Math.PI * 2 / 16;
            Vector3d p0 = grateCenter + new Vector3d(Math.Cos(a0) * 0.60, 0, Math.Sin(a0) * 0.60);
            Vector3d p1 = grateCenter + new Vector3d(Math.Cos(a1) * 0.60, 0, Math.Sin(a1) * 0.60);
            glow.Tri(grateCenter, p0, p1, new Vector3d(0, -1, 0), new Color(1.30f, 0.54f, 0.16f), new Color(0.72f, 0.22f, 0.06f), new Color(0.72f, 0.22f, 0.06f));
        }
        // Dark cast-iron backing behind the coals, protruding circular rim, and chord-fitted grate bars in front
        Hunter3D.Ring(iron, new(7.0, d - 0.07, 1.35), new(7.0, d + 0.02, 1.35), 0.70, 0.70, DarkIron, 16);
        for (int i = 0; i < 16; i++)
        {
            double a0 = i * Math.PI * 2 / 16, a1 = (i + 1) * Math.PI * 2 / 16;
            var r0 = new Vector3d(7.0 + Math.Cos(a0) * 0.65, d - 0.125, 1.35 + Math.Sin(a0) * 0.65);
            var r1 = new Vector3d(7.0 + Math.Cos(a1) * 0.65, d - 0.125, 1.35 + Math.Sin(a1) * 0.65);
            Hunter3D.Ring(iron, r0, r1, 0.055, 0.055, DarkIron, 6);
        }
        for (int i = -2; i <= 2; i++)
        {
            double dx = i * 0.21;
            double halfH = Math.Sqrt(Math.Max(0.04, 0.62 * 0.62 - dx * dx));
            Hunter3D.Ring(iron, new(7.0 + dx, d - 0.125, 1.35 - halfH), new(7.0 + dx, d - 0.125, 1.35 + halfH), 0.022, 0.022, DarkIron, 6);
        }
        Hunter3D.Ring(iron, new(6.38, d - 0.135, 1.35), new(7.62, d - 0.135, 1.35), 0.022, 0.022, DarkIron, 6);

        // Interlocking brass cogwheels mounted high on the north wall
        DrawCog(brass, new Vector3d(4.4, d - 0.10, 3.1), 0.72, 14);
        DrawCog(brass, new Vector3d(5.45, d - 0.10, 3.65), 0.46, 10);
        DrawCog(brass, new Vector3d(9.5, d - 0.10, 3.2), 0.64, 12);
        DrawCog(brass, new Vector3d(10.38, d - 0.10, 2.75), 0.38, 9);

        // Overhead brass steam pipes spanning the north wall
        Hunter3D.Ring(brass, new(0.2, d - 0.18, 2.45), new(w - 0.2, d - 0.18, 2.45), 0.085, 0.085, Brass, 10);
        Hunter3D.Ring(brass, new(0.2, d - 0.18, 4.15), new(w - 0.2, d - 0.18, 4.15), 0.070, 0.070, Copper, 10);

        Put(walls, Surfaces.Of("bricks-sooty", wet: 0.12f), GeometryInstance3D.ShadowCastingSetting.On);
        Put(iron, Surfaces.Of("iron"), GeometryInstance3D.ShadowCastingSetting.Off);
        Put(brass, Surfaces.Of("brass"), GeometryInstance3D.ShadowCastingSetting.Off);
        var grateMat = Stage.Shade("glow");
        grateMat.SetShaderParameter("strength", 1.15f);
        Put(glow, grateMat, GeometryInstance3D.ShadowCastingSetting.Off);
    }

    private static void DrawCog(MeshBin bin, Vector3d center, double radius, int teeth)
    {
        var back = new Vector3d(0, 0.10, 0);
        var norm = new Vector3d(0, -1, 0);
        for (int i = 0; i < teeth; i++)
        {
            double a0 = i * Math.PI * 2 / teeth, a1 = (i + 0.45) * Math.PI * 2 / teeth, a2 = (i + 1) * Math.PI * 2 / teeth;
            Vector3d Rim(double r, double a) => center + new Vector3d(Math.Cos(a) * r, 0, Math.Sin(a) * r);
            bin.Tri(center, Rim(radius * 0.82, a0), Rim(radius * 0.82, a2), norm, DarkBrass);
            // Tooth
            Vector3d t0 = Rim(radius * 0.80, a0), t1 = Rim(radius, a0), t2 = Rim(radius, a1), t3 = Rim(radius * 0.80, a1);
            bin.Tri(t0, t1, t2, norm, Brass);
            bin.Tri(t0, t2, t3, norm, Brass);
            bin.Tri(t1, t2, t2 + back, new Vector3d(Math.Cos((a0 + a1) * 0.5), 0, Math.Sin((a0 + a1) * 0.5)), DarkBrass);
        }
    }

    private void BuildPillarsAndCurbs()
    {
        var pillarBin = new MeshBin();
        var shadowBin = new MeshBin();
        int seed = 900;

        // 4 tall stone pillars (exact polygon shadow prisms + bevelled masonry visuals)
        foreach (var p in fight.StonePillars)
        {
            var gp = new GeneralPolygon2d(p);
            StoneMason.Block(pillarBin, gp, 0.0, 2.20, Vary(new Color(0.55f, 0.53f, 0.58f), 0.08),
                new StoneMason.Cut { Bevel = 0.04, Relief = 0.020, Grain = 0.36, MaxArea = 0.05, AllSides = true }, seed++);
            ExtrudeShadowPrism(shadowBin, p, 0.0, 3.6);
        }

        // 2 low curbs (0.46 m tall): cast shadows ONLY when the lantern is placed on the floor (0.22 m),
        // because carried chest-height light (1.15 m) shines cleanly over them!
        var curbBin = new MeshBin();
        var curbIron = new MeshBin();
        foreach (var low in fight.LowObstacles)
        {
            var gp = new GeneralPolygon2d(low.Polygon);
            StoneMason.Block(curbBin, gp, 0.0, low.Height, new Color(0.46f, 0.44f, 0.50f),
                new StoneMason.Cut { Bevel = 0.032, Relief = 0.015, Grain = 0.30, MaxArea = 0.04, AllSides = true }, seed++);
            // Brass pipe running along the top of the low curb so it visually reads as a low pipe channel
            var b = low.Polygon.Bounds;
            Hunter3D.Ring(curbIron, new(b.Min.x + 0.06, b.Center.y, low.Height + 0.02), new(b.Max.x - 0.06, b.Center.y, low.Height + 0.02), 0.045, 0.045, DarkBrass, 8);
        }

        // Visual pillars don't self-shadow; exact prisms cast crisp rule-accurate shadows
        Put(pillarBin, Surfaces.Of("wall-stone-plain", wet: 0.14f, cutaway: true), GeometryInstance3D.ShadowCastingSetting.Off);
        var shadowNode = shadowBin.Node(Stage.Shade("stone"));
        shadowNode.CastShadow = GeometryInstance3D.ShadowCastingSetting.ShadowsOnly;
        AddChild(shadowNode);

        // Low curbs cast real 3D shadows (0.46 m high!)
        Put(curbBin, Surfaces.Of("wall-stone-plain", wet: 0.22f), GeometryInstance3D.ShadowCastingSetting.On);
        Put(curbIron, Surfaces.Of("brass"), GeometryInstance3D.ShadowCastingSetting.Off);
    }

    private void BuildCoppersAndBrassPlates()
    {
        var copperBin = new MeshBin();
        var brassBin = new MeshBin();
        var shadowBin = new MeshBin();

        // 3 round copper reflectors (two vertical pipes + one riveted steam kettle)
        foreach (var (at, r) in fight.Coppers)
        {
            bool isKettle = r > 0.5;
            double h = isKettle ? 1.95 : 2.25;
            Hunter3D.Ring(copperBin, new(at.x, at.y, 0.0), new(at.x, at.y, h), r, r, Copper, 24);
            if (isKettle)
            {
                // Dome top + chimney stack + riveted brass bands
                Hunter3D.Ring(copperBin, new(at.x, at.y, h), new(at.x, at.y, h + 0.35), r, r * 0.42, Copper, 20);
                Hunter3D.Ring(copperBin, new(at.x, at.y, h + 0.35), new(at.x, at.y, 3.15), r * 0.26, r * 0.24, DarkBrass, 14);
                foreach (double z in new[] { 0.42, 1.05, 1.68 })
                    Hunter3D.Ring(brassBin, new(at.x, at.y, z - 0.032), new(at.x, at.y, z + 0.032), r + 0.025, r + 0.025, Brass, 24);
            }
            else
            {
                Hunter3D.Ring(copperBin, new(at.x, at.y, h), new(at.x, at.y, h + 0.14), r, r * 0.55, Brass, 18);
                foreach (double z in new[] { 0.32, 1.15, 1.98 })
                    Hunter3D.Ring(brassBin, new(at.x, at.y, z - 0.03), new(at.x, at.y, z + 0.03), r + 0.02, r + 0.02, Brass, 18);
            }
            ExtrudeShadowPrism(shadowBin, BoilerFight.Circle(at, r, 16), 0.0, 3.6);
        }

        // 2 flat leaning brass reflector plates against SE and NW corners (gleaming gold on both faces + top bevel)
        var brightBrass = new Color(1.0f, 0.86f, 0.46f);
        foreach (var seg in fight.BrassPlates)
        {
            var along = (seg.P1 - seg.P0).Normalized;
            var normal = new Vector2d(-along.y, along.x);
            if (normal.Dot(new Vector2d(BoilerFight.Width / 2, BoilerFight.Depth / 2) - seg.Center) < 0) normal = -normal;
            var n3 = new Vector3d(normal.x, normal.y, 0);
            var back = -n3 * 0.09;
            Vector3d a0 = new(seg.P0.x, seg.P0.y, 0.02), b0 = new(seg.P1.x, seg.P1.y, 0.02);
            Vector3d a1 = new(seg.P0.x, seg.P0.y, 1.85), b1 = new(seg.P1.x, seg.P1.y, 1.85);
            brassBin.Tri(a0, b0, b1, n3, brightBrass);
            brassBin.Tri(a0, b1, a1, n3, brightBrass);
            brassBin.Tri(a0 + back, b1 + back, b0 + back, -n3, brightBrass * 0.88f);
            brassBin.Tri(a0 + back, a1 + back, b1 + back, -n3, brightBrass * 0.88f);
            brassBin.Tri(a1, b1, b1 + back, Vector3d.AxisZ, brightBrass);
            brassBin.Tri(a1, b1 + back, a1 + back, Vector3d.AxisZ, brightBrass);
            // Frame bars
            Hunter3D.Ring(brassBin, a0, a1, 0.04, 0.04, DarkBrass, 6);
            Hunter3D.Ring(brassBin, b0, b1, 0.04, 0.04, DarkBrass, 6);
        }

        Put(copperBin, Surfaces.Of("brass", wet: 0.18f, cutaway: true), GeometryInstance3D.ShadowCastingSetting.Off);
        Put(brassBin, Surfaces.Of("brass", wet: 0.10f, cutaway: true), GeometryInstance3D.ShadowCastingSetting.Off);
        var shadowNode = shadowBin.Node(Stage.Shade("stone"));
        shadowNode.CastShadow = GeometryInstance3D.ShadowCastingSetting.ShadowsOnly;
        AddChild(shadowNode);
    }

    private void BuildAtmosphere()
    {
        AddChild(Gloom.Dusk(new Vector3d(7, -5, 8)));
        AddChild(Gloom.Seep(new Vector3d(7.0, BoilerFight.Depth - 0.3, 1.35), 1.4f, 3.6f));
        AddChild(Picture.Dust(new CpuParticles3D
        {
            Amount = 90,
            Lifetime = 8,
            Preprocess = 6,
            Position = MeshBin.ToGodot(new Vector3d(BoilerFight.Width / 2, BoilerFight.Depth / 2, 1.8)),
            EmissionShape = CpuParticles3D.EmissionShapeEnum.Box,
            EmissionBoxExtents = new Vector3(6.5f, 1.6f, 4.2f),
            Gravity = new Vector3(0.01f, -0.006f, 0),
            InitialVelocityMin = 0.02f,
            InitialVelocityMax = 0.08f,
            Direction = new Vector3(1, 0.2f, 0.2f),
            Spread = 120,
            Mesh = new QuadMesh { Size = new Vector2(0.013f, 0.013f) },
            MaterialOverride = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                AlbedoColor = new Color(Gloom.FogBright, 0.30f)
            },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        }));
    }

    private void BuildHunterShadowCylinder()
    {
        hunterShadowBin.Clear();
        ExtrudeShadowPrism(hunterShadowBin, BoilerFight.Circle(Vector2d.Zero, BoilerFight.HunterBodyShadowRadius, 14), 0.0, 1.85);
        hunterShadowBin.Commit(hunterShadowMesh);
    }

    private static void ExtrudeShadowPrism(MeshBin bin, Polygon2d poly, double z0, double z1)
    {
        for (int i = 0; i < poly.VertexCount; i++)
        {
            Vector2d a = poly[i], b = poly[(i + 1) % poly.VertexCount];
            var edge = b - a;
            var outN = new Vector3d(edge.y, -edge.x, 0).Normalized;
            bin.Tri(new(a.x, a.y, z0), new(b.x, b.y, z0), new(b.x, b.y, z1), outN, Colors.Black);
            bin.Tri(new(a.x, a.y, z0), new(b.x, b.y, z1), new(a.x, a.y, z1), outN, Colors.Black);
        }
    }

    public void UpdateProps(double dt, double clock)
    {
        puddleFlash = Math.Max(0, puddleFlash - dt * 3.8);
        dynMetal.Clear();
        dynGlow.Clear();
        dynPuddle.Clear();

        // 1. Glossy floor puddle (flashes blazing gold/cyan when SlitWets!)
        var puddleTri = Triangulate(new GeneralPolygon2d(fight.Puddle), 18, 0.3);
        if (puddleTri != null)
        {
            Color baseWet = new(0.16f, 0.24f, 0.32f, 0.42f);
            Color flashCol = new(1.3f, 1.15f, 0.72f, 0.82f);
            Color c = baseWet.Lerp(flashCol, (float)puddleFlash);
            foreach (var t in puddleTri.Triangles)
            {
                Vector2d a = puddleTri.Positions[t.a], b = puddleTri.Positions[t.b], d = puddleTri.Positions[t.c];
                dynPuddle.Tri(new(a.x, a.y, 0.056), new(b.x, b.y, 0.056), new(d.x, d.y, 0.056), Vector3d.AxisZ, c);
            }
        }

        // 2. Planted hunting sabre (mirror / shadow pin)
        if (fight.Blade is { } blade)
            DrawPlantedBlade(blade, fight.Pin != null);

        // 3. Placed brass lantern on the floor (or flying through the air!)
        if (fight.LanternPlaced)
            DrawPlacedLantern(fight.LanternPos, fight.LanternZ, fight.LanternLit, clock);

        // 4. Dropped Küster armour plates lying as live flat floor mirrors
        foreach (var dp in fight.DroppedPlates)
            DrawDroppedPlate(dp);

        // 5. Dynamic ShadowsOnly cylinder at hunter so the floor lantern casts a real 3D body shadow!
        hunterShadowCaster.Visible = fight.LanternPlaced && fight.LanternLit && fight.Hunter.Distance(fight.LanternPos) > BoilerFight.HunterBodyShadowRadius + 0.12;
        if (hunterShadowCaster.Visible)
            hunterShadowCaster.Position = MeshBin.ToGodot(fight.Hunter, 0);

        dynMetal.Commit(dynMetalMesh);
        dynGlow.Commit(dynGlowMesh);
        dynPuddle.Commit(dynPuddleMesh);
    }

    private void DrawPlantedBlade(Segment2d blade, bool pinning)
    {
        var c = blade.Center;
        var along = (blade.P1 - blade.P0).Normalized;
        var flat = along.Perp;
        var f3 = new Vector3d(flat.x, flat.y, 0);
        var a3 = new Vector3d(along.x, along.y, 0);
        double half = BoilerFight.BladeLength * 0.5;
        // Wide mirror blade driven upright into the stone floor (visually readable from Eye.Low)
        Vector3d p0 = new(c.x - along.x * half * 0.35, c.y - along.y * half * 0.35, 0.04);
        Vector3d p1 = new(c.x + along.x * half * 0.35, c.y + along.y * half * 0.35, 0.04);
        Vector3d q0 = p0 + new Vector3d(0, 0, 1.28);
        Vector3d q1 = p1 + new Vector3d(0, 0, 1.28);
        foreach (double s in new[] { 1.0, -1.0 })
        {
            var off = f3 * (0.018 * s);
            dynMetal.Tri(p0 + off, p1 + off, q1 + off, f3 * s, Edge);
            dynMetal.Tri(p0 + off, q1 + off, q0 + off, f3 * s, Steel);
        }
        // Brass crossguard and hilt on top
        Hunter3D.Ring(dynMetal, new Vector3d(c.x, c.y, 1.26) - a3 * 0.22, new Vector3d(c.x, c.y, 1.26) + a3 * 0.22, 0.025, 0.025, Brass, 6);
        Hunter3D.Ring(dynMetal, new Vector3d(c.x, c.y, 1.28), new Vector3d(c.x, c.y, 1.48), 0.022, 0.026, DarkBrass, 6);
        // Subtle gleaming glint along the full mirror width on the floor so reflection angle reads clearly
        var col = pinning ? new Color(0.75f, 0.50f, 1.4f) : new Color(0.95f, 0.90f, 0.72f);
        Hunter3D.Ring(dynGlow, new(blade.P0.x, blade.P0.y, 0.07), new(blade.P1.x, blade.P1.y, 0.07), 0.018, 0.018, col, 5);
    }

    private void DrawPlacedLantern(Vector2d at, double z, bool lit, double clock)
    {
        var c = new Vector3d(at.x, at.y, Math.Max(0.18, z));
        var up = Vector3d.AxisZ;
        Hunter3D.Ring(dynMetal, c - up * 0.14, c - up * 0.09, 0.125, 0.10, Brass, 8);
        Hunter3D.Ring(dynMetal, c + up * 0.09, c + up * 0.15, 0.115, 0.055, Brass, 8);
        Hunter3D.Ring(dynMetal, c + up * 0.15, c + up * 0.20, 0.048, 0.022, DarkBrass, 8);
        for (int i = 0; i < 4; i++)
        {
            double a = Math.PI / 4 + i * Math.PI / 2;
            var off = new Vector3d(Math.Cos(a) * 0.09, Math.Sin(a) * 0.09, 0);
            Hunter3D.Ring(dynMetal, c + off - up * 0.09, c + off + up * 0.09, 0.010, 0.010, DarkBrass, 4);
        }
        if (lit)
        {
            float pulse = 0.92f + 0.08f * (float)Math.Sin(clock * 11);
            Hunter3D.Ring(dynGlow, c - up * 0.085, c + up * 0.085, 0.078, 0.078, new Color(1.3f * pulse, 0.92f * pulse, 0.42f * pulse), 8);
        }
        else
        {
            // Snuffed: dark soot glass with a faint dying ember dot
            Hunter3D.Ring(dynMetal, c - up * 0.085, c + up * 0.085, 0.072, 0.072, DarkIron, 6);
            Hunter3D.Ring(dynGlow, c - up * 0.06, c - up * 0.02, 0.022, 0.010, new Color(0.55f, 0.18f, 0.06f), 5);
        }
    }

    private void DrawDroppedPlate(DroppedPlate dp)
    {
        var a = dp.Mirror.P0;
        var b = dp.Mirror.P1;
        var f3 = new Vector3d(dp.Facing.x, dp.Facing.y, 0);
        Vector3d a0 = new(a.x, a.y, 0.05), b0 = new(b.x, b.y, 0.05);
        Vector3d a1 = new(a.x, a.y, 0.92), b1 = new(b.x, b.y, 0.92);
        foreach (double s in new[] { 1.0, -1.0 })
        {
            var off = f3 * (0.025 * s);
            dynMetal.Tri(a0 + off, b0 + off, b1 + off, f3 * s, s > 0 ? Edge : DarkIron);
            dynMetal.Tri(a0 + off, b1 + off, a1 + off, f3 * s, s > 0 ? Steel : DarkIron);
        }
        Hunter3D.Ring(dynGlow, new(a.x, a.y, 0.07), new(b.x, b.y, 0.07), 0.016, 0.016, new Color(0.85f, 0.92f, 1.0f), 5);
    }
}
