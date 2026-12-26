using Godot;
using g3;
using g3.Clipper2;
using LanternLane.Vigil.Core.Boiler;
using static LanternLane.Vigil.Godot.Study.StudyGeometry;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// 3D procedural actors for the boiler cellar trial:
/// - The Boiler Ghost (draped mist-cloth matching its exact live Polygon2d outline, plus second magnetic split half and smoldering torn scraps),
/// - The Stage 3 death's-head Moth (flapping dusty wings, flaring eye-spots, flattened on the floor when downed),
/// - The Stage 3 Armoured Küster (3 removable curved plates that visibly disappear instead of an HP bar, pale-blue inner light, long bell-pole that sticks in pillars and shortens when severed).
/// </summary>
public sealed partial class BoilerActors3D : Node3D
{
    private readonly MeshBin ghostCloth = new(), ghostGlow = new(), ironBin = new(), brassBin = new(), mothBin = new();
    private readonly ArrayMesh ghostClothMesh = new(), ghostGlowMesh = new(), ironMesh = new(), brassMesh = new(), mothMesh = new();
    private readonly ShaderMaterial spiritMat, glowMat;
    private readonly List<(Vector2d[] Verts, Vector2d Vel, double Age)> scraps = new();
    private double clock;

    private static readonly Color GhostPale = new(0.76f, 0.90f, 1.0f, 0.88f);
    private static readonly Color GhostDeep = new(0.28f, 0.45f, 0.72f, 0.78f);
    private static readonly Color GhostWarm = new(1.0f, 0.80f, 0.44f, 0.95f);
    private static readonly Color DarkIron = new(0.20f, 0.21f, 0.25f), BrightIron = new(0.66f, 0.72f, 0.82f);
    private static readonly Color Brass = new(0.86f, 0.64f, 0.28f), BlueGlow = new(0.38f, 0.86f, 1.0f);

    private static readonly Vector2d[] mothFore =
    {
        new(0, 0.10), new(0.22, 0.30), new(0.55, 0.46), new(0.86, 0.50), new(1.0, 0.40),
        new(0.92, 0.18), new(0.84, 0.02), new(0.62, -0.08), new(0.34, -0.10), new(0, -0.08)
    };
    private static readonly Vector2d[] mothHind =
    {
        new(0, 0.02), new(0.40, 0.0), new(0.80, -0.10), new(0.98, -0.32), new(0.86, -0.58),
        new(0.66, -0.70), new(0.50, -0.62), new(0.36, -0.74), new(0.16, -0.50), new(0, -0.22)
    };

    public BoilerActors3D()
    {
        spiritMat = Stage.Shade("spirit");
        spiritMat.SetShaderParameter("deep", new Color(0.16f, 0.28f, 0.52f));
        spiritMat.SetShaderParameter("light", new Color(0.80f, 0.94f, 1.0f));
        spiritMat.SetShaderParameter("glow", 1.45f);
        glowMat = Stage.Shade("glow");
        glowMat.SetShaderParameter("strength", 2.0f);

        var mothMat = Stage.Shade("spirit");
        mothMat.SetShaderParameter("deep", new Color(0.28f, 0.22f, 0.19f));
        mothMat.SetShaderParameter("light", new Color(0.98f, 0.92f, 0.78f));
        mothMat.SetShaderParameter("glow", 1.35f);

        AddChild(Make(ghostClothMesh, spiritMat));
        AddChild(Make(ghostGlowMesh, glowMat));
        AddChild(Make(ironMesh, Stage.Shade("iron")));
        AddChild(Make(brassMesh, Surfaces.Of("brass")));
        AddChild(Make(mothMesh, mothMat));
    }

    private static MeshInstance3D Make(ArrayMesh mesh, Material mat) =>
        new() { Mesh = mesh, MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };

    /// <summary>Spawns glowing torn scraps from the difference between before and after a slit cut.</summary>
    public void SpawnCutScraps(Polygon2d before, Polygon2d after, Vector2d ghostCenter)
    {
        foreach (var gone in Clipper2Polygons.Difference(new[] { new GeneralPolygon2d(before) }, new[] { new GeneralPolygon2d(after) }).Polygons)
        {
            if (gone.Outer.Area < 0.015) continue;
            var mid = BoilerFight.Middle(gone.Outer);
            var away = mid - ghostCenter;
            scraps.Add((gone.Outer.Vertices.ToArray(), away.Length > 0.02 ? away.Normalized * 1.4 : new Vector2d(0, 1), 0));
        }
    }

    public void ClearScraps() => scraps.Clear();

    public void Step(double dt)
    {
        clock += dt;
        for (int i = scraps.Count - 1; i >= 0; i--)
        {
            var s = scraps[i];
            s.Age += dt;
            if (s.Age > 1.15) scraps.RemoveAt(i);
            else scraps[i] = s;
        }
    }

    public void Draw(BoilerFight f)
    {
        ghostCloth.Clear();
        ghostGlow.Clear();
        ironBin.Clear();
        brassBin.Clear();
        mothBin.Clear();

        if (f.HasGhost) DrawBoilerGhost(f);
        if (f.Stage == BoilerStage.Chaos)
        {
            if (f.Moth is { Alive: true } m) DrawMoth(m, f.IsLit(m.Position));
            if (f.Kuster is { Alive: true } k) DrawKuster(k);
        }
        DrawScraps();

        ghostCloth.Commit(ghostClothMesh);
        ghostGlow.Commit(ghostGlowMesh);
        ironBin.Commit(ironMesh);
        brassBin.Commit(brassMesh);
        mothBin.Commit(mothMesh);
    }

    private void DrawBoilerGhost(BoilerFight f)
    {
        double fade = f.GhostState == BoilerGhostState.Dead ? Math.Max(0, 1 - f.GhostStateTime / 0.9) : 1.0;
        if (fade <= 0.01) return;

        bool hotAlert = f.GhostState is BoilerGhostState.Gather or BoilerGhostState.Lunge or BoilerGhostState.Inhale or BoilerGhostState.Hurl;
        Color bodyCol = (hotAlert ? GhostWarm : GhostPale) * (float)fade;
        Color hemCol = GhostDeep * (float)fade;

        DrawGhostBlob3D(f.Ghost, f.GhostBody, f.Hunter, bodyCol, hemCol, f.GhostState == BoilerGhostState.Reel, drawEyes: true, fade);

        // Second magnetic half when cleanly split!
        if (f.SplitHalf is { } half)
        {
            DrawGhostBlob3D(half.Position, half.Body, f.Hunter, GhostPale * 0.92f, GhostDeep * 0.85f, half.Snagged, drawEyes: false, 1.0);
            // Luminous magnetic filaments stretching between the two halves!
            Vector3d a = new(f.Ghost.x, f.Ghost.y, 0.95);
            Vector3d b = new(half.Position.x, half.Position.y, 0.95);
            var mid = (a + b) * 0.5 + new Vector3d(0, 0, 0.16 * Math.Sin(clock * 14));
            Color thread = half.Snagged ? new Color(1.3f, 0.75f, 0.35f) : new Color(0.55f, 0.90f, 1.25f);
            Hunter3D.Ring(ghostGlow, a, mid, 0.024, 0.016, thread, 5);
            Hunter3D.Ring(ghostGlow, mid, b, 0.016, 0.024, thread, 5);
        }
    }

    private void DrawGhostBlob3D(Vector2d pos, Polygon2d localBody, Vector2d hunter, Color topCol, Color hemCol, bool reeling, bool drawEyes, double fade)
    {
        double hover = 0.22 + 0.08 * Math.Sin(clock * 2.7 + pos.x) - (reeling ? 0.12 : 0);
        double height = Math.Clamp(1.05 + Math.Sqrt(Math.Max(0.1, localBody.Area)) * 0.45, 0.85, 1.75);
        var crown = new Vector3d(pos.x, pos.y, hover + height);
        int n = localBody.VertexCount;
        if (n < 3) return;

        for (int i = 0; i < n; i++)
        {
            Vector2d v0 = localBody[i], v1 = localBody[(i + 1) % n];
            double wave0 = 0.06 * Math.Sin(clock * 4.5 + i * 0.9);
            double wave1 = 0.06 * Math.Sin(clock * 4.5 + (i + 1) * 0.9);
            Vector3d b0 = new(pos.x + v0.x, pos.y + v0.y, Math.Max(0.08, hover + wave0));
            Vector3d b1 = new(pos.x + v1.x, pos.y + v1.y, Math.Max(0.08, hover + wave1));
            Vector3d m0 = new(pos.x + v0.x * 0.72, pos.y + v0.y * 0.72, hover + height * 0.62);
            Vector3d m1 = new(pos.x + v1.x * 0.72, pos.y + v1.y * 0.72, hover + height * 0.62);
            var outN = new Vector3d((v0.x + v1.x) * 0.5, (v0.y + v1.y) * 0.5, 0.25).Normalized;
            ghostCloth.Tri(b0, b1, m1, outN, hemCol, hemCol, topCol);
            ghostCloth.Tri(b0, m1, m0, outN, hemCol, topCol, topCol);
            ghostCloth.Tri(m0, m1, crown, outN + Vector3d.AxisZ * 0.6, topCol, topCol, topCol * 1.15f);
        }

        if (drawEyes && fade > 0.25)
        {
            var look = hunter - pos;
            var dir = look.Length > 1e-4 ? look.Normalized : new Vector2d(-1, 0);
            var side = dir.Perp;
            double r = Math.Sqrt(Math.Max(0.1, localBody.Area) / Math.PI) * 0.55;
            var face = new Vector3d(pos.x + dir.x * r, pos.y + dir.y * r, hover + height * 0.72);
            var eyeCol = reeling ? new Color(1.2f, 0.65f, 0.25f) : new Color(0.95f, 0.98f, 1.35f);
            foreach (double s in new[] { -0.14, 0.14 })
            {
                var ec = face + new Vector3d(side.x * s, side.y * s, 0);
                Hunter3D.Ring(ghostGlow, ec - new Vector3d(0, 0, 0.04), ec + new Vector3d(0, 0, 0.04), 0.048, 0.025, eyeCol, 6);
            }
        }
    }

    private void DrawScraps()
    {
        foreach (var (verts, vel, age) in scraps)
        {
            if (verts.Length < 3) continue;
            float alpha = (float)Math.Clamp(1 - age / 1.15, 0, 1);
            var shift = vel * age;
            double z = Math.Max(0.08, 0.95 - 0.65 * age);
            var col = new Color(1.3f * alpha, 0.88f * alpha, 0.42f * alpha, alpha);
            Vector3d c = new(verts[0].x + shift.x, verts[0].y + shift.y, z);
            for (int i = 1; i + 1 < verts.Length; i++)
            {
                Vector3d a = new(verts[i].x + shift.x, verts[i].y + shift.y, z);
                Vector3d b = new(verts[i + 1].x + shift.x, verts[i + 1].y + shift.y, z);
                ghostGlow.Tri(c, a, b, Vector3d.AxisZ, col);
            }
        }
    }

    private void DrawMoth(BoilerMoth m, bool lit)
    {
        double h, flap, sweep;
        switch (m.State)
        {
            case BoilerMothState.Windup: (h, flap, sweep) = (1.50, 1.15 + 0.08 * Math.Sin(clock * 55), 0.05); break;
            case BoilerMothState.Dive: (h, flap, sweep) = (1.05, 0.30, 0.78); break;
            case BoilerMothState.Stunned: (h, flap, sweep) = (0.12, 0.05 + 0.08 * Math.Abs(Math.Sin(clock * 18)), 0.05); break;
            default: (h, flap, sweep) = (1.32 + 0.12 * Math.Sin(clock * 3.1), 0.25 + 0.82 * Math.Sin(clock * 18), 0.0); break;
        }
        double ch = Math.Cos(m.Heading), sh = Math.Sin(m.Heading);
        Vector3d Way(double f, double l, double z) => new(ch * f - sh * l, sh * f + ch * l, z);
        var mid = new Vector3d(m.Position.x, m.Position.y, h);
        float vis = lit || m.State == BoilerMothState.Stunned ? 1.0f : 0.42f;
        Color pale = new(0.96f, 0.90f, 0.78f, vis), hem = new(0.42f, 0.34f, 0.30f, vis), fur = new(0.58f, 0.48f, 0.42f, vis);

        foreach (int side in new[] { -1, 1 })
        {
            DrawWing(mothFore, 0.64, 0.04, flap, sweep * 0.85);
            DrawWing(mothHind, 0.44, -0.05, flap * 0.85 - 0.05, sweep * 0.45);

            void DrawWing(Vector2d[] pts, double len, double root, double up, double back)
            {
                double cu = Math.Cos(up), su = Math.Sin(up), cb = Math.Cos(back), sb = Math.Sin(back);
                Vector3d On(Vector2d p)
                {
                    double o = (p.x * cb + p.y * sb * 0.4) * len, f = (p.y * cb - p.x * sb) * len;
                    return mid + Way(root + f, side * (0.04 + o * cu), o * su + 0.02);
                }
                var top = Way(0, -side * su, cu);
                var heart = On(new Vector2d(0.40, 0.0));
                for (int i = 0; i < pts.Length; i++)
                    mothBin.Tri(heart, On(pts[i]), On(pts[(i + 1) % pts.Length]), top, pale, hem, hem);
            }
        }
        Hunter3D.Ring(mothBin, mid + Way(-0.24, 0, 0), mid + Way(0.16, 0, 0.04), 0.06, 0.085, fur, 8);
        // Glowing moth eye-spots on windup/dive
        if (m.State is BoilerMothState.Windup or BoilerMothState.Dive)
        {
            var glowCol = new Color(1.4f, 1.15f, 0.62f);
            Hunter3D.Ring(ghostGlow, mid + Way(0.15, -0.05, 0.06), mid + Way(0.20, -0.05, 0.06), 0.035, 0.02, glowCol, 5);
            Hunter3D.Ring(ghostGlow, mid + Way(0.15, 0.05, 0.06), mid + Way(0.20, 0.05, 0.06), 0.035, 0.02, glowCol, 5);
        }
    }

    private void DrawKuster(BoilerKuster k)
    {
        double ch = Math.Cos(k.Heading), sh = Math.Sin(k.Heading);
        Vector3d At(double fwd, double left, double z) =>
            new(k.Position.x + ch * fwd - sh * left, k.Position.y + sh * fwd + ch * left, z);

        double reel = k.State == BoilerKusterState.Stunned ? -0.18 : 0;
        double lean = k.State == BoilerKusterState.Windup ? -0.18 : k.State == BoilerKusterState.Swing ? 0.24 : 0;

        // Inner spirit core — glows brighter as plates are stripped, fades as InnerLight drops!
        float glowScale = (float)(Math.Max(0.15, k.InnerLight) * (0.45 + 0.28 * (3 - k.Plates) + 0.8 * k.Flash));
        Color coreCol = BlueGlow * glowScale;
        Hunter3D.Ring(ghostGlow, At(0, 0, 0.68), At(lean * 0.4, 0, 1.62 + reel), 0.24, 0.20, coreCol, 10);

        // Dark robe & armoured legs
        Hunter3D.Ring(ironBin, At(-0.05, -0.18, 0.04), At(0, -0.16, 0.92), 0.10, 0.13, DarkIron, 8);
        Hunter3D.Ring(ironBin, At(-0.05, 0.18, 0.04), At(0, 0.16, 0.92), 0.10, 0.13, DarkIron, 8);
        // Hooded helm + flaring hood glow on windup
        Hunter3D.Ring(ironBin, At(lean * 0.4, 0, 1.68 + reel), At(lean * 0.5, 0, 2.08 + reel), 0.24, 0.14, DarkIron, 10);
        if (k.HoodGlow > 0.05 || k.Plates == 0)
        {
            float hg = (float)Math.Max(k.HoodGlow * 1.4, k.Plates == 0 ? k.InnerLight * 0.9 : 0);
            Hunter3D.Ring(ghostGlow, At(0.14 + lean * 0.4, 0, 1.74 + reel), At(0.18 + lean * 0.4, 0, 1.94 + reel), 0.11, 0.09, new Color(0.75f * hg, 0.98f * hg, 1.5f * hg), 8);
        }

        // Three removable reflective armour plates (health display — zero HUD bar!)
        // Plate 1: right shoulder/pauldron, Plate 2: left shoulder/pauldron, Plate 3: gleaming front breastplate
        if (k.Plates >= 1)
            DrawCurvedPlate(k.Position, k.Heading, 0.36, 0.92 + reel, 1.56 + reel, 0.54, BrightIron);
        if (k.Plates >= 2)
            DrawCurvedPlate(k.Position, k.Heading + 0.72, 0.42, 1.18 + reel, 1.66 + reel, 0.34, BrightIron);
        if (k.Plates >= 3)
            DrawCurvedPlate(k.Position, k.Heading - 0.72, 0.42, 1.18 + reel, 1.66 + reel, 0.34, BrightIron);

        // Long bell-pole (sticks in stone when PoleStuck; permanently shortened when PoleCut!)
        Vector3d grip = At(0.28 + lean, -0.32, 1.12 + reel);
        Vector3d tip;
        if (k.State == BoilerKusterState.PoleStuck && k.StuckAt is { } stuck)
        {
            tip = new Vector3d(stuck.x, stuck.y, 1.05);
        }
        else
        {
            double ang = k.Heading + (k.State == BoilerKusterState.Windup ? -1.1 : k.State == BoilerKusterState.Swing ? 0.9 : -0.35);
            tip = grip + new Vector3d(Math.Cos(ang), Math.Sin(ang), -0.08) * (k.PoleReach - 0.35);
        }
        Hunter3D.Ring(ironBin, grip, tip, 0.032, 0.026, DarkIron, 6);
        // Smoking brass snuffer bell at the tip (gone if pole was cut!)
        if (!k.PoleCut)
        {
            var pDir = (tip - grip).Normalized;
            Hunter3D.Ring(brassBin, tip - pDir * 0.04, tip + pDir * 0.24, 0.07, 0.17, Brass, 12);
        }
    }

    private void DrawCurvedPlate(Vector2d center, double angle, double radius, double z0, double z1, double halfArc, Color col)
    {
        const int segs = 5;
        for (int i = 0; i < segs; i++)
        {
            double a0 = angle - halfArc + 2 * halfArc * i / segs;
            double a1 = angle - halfArc + 2 * halfArc * (i + 1) / segs;
            Vector3d p0 = new(center.x + Math.Cos(a0) * radius, center.y + Math.Sin(a0) * radius, z0);
            Vector3d p1 = new(center.x + Math.Cos(a1) * radius, center.y + Math.Sin(a1) * radius, z0);
            Vector3d q0 = new(p0.x, p0.y, z1);
            Vector3d q1 = new(p1.x, p1.y, z1);
            var outN = new Vector3d(Math.Cos((a0 + a1) * 0.5), Math.Sin((a0 + a1) * 0.5), 0);
            ironBin.Tri(p0, p1, q1, outN, col);
            ironBin.Tri(p0, q1, q0, outN, col);
        }
    }
}
