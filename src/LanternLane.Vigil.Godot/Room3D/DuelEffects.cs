using Godot;
using g3;
using LanternLane.Vigil.Core.Duel;
using LanternLane.Vigil.Core.Geometry;
using static LanternLane.Vigil.Godot.Study.StudyGeometry;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// What the player has to read: where the dark is and that its edge is a wall, the stroke being drawn, the area the blade really
/// swept, salt, the seal as a window of glass on the floor, and where a blow will fall.
/// </summary>
public sealed partial class DuelEffects : Node3D
{
    private readonly MeshBin light = new(), flames = new(), shade = new(), grains = new();
    private readonly ArrayMesh lightMesh = new(), flameMesh = new(), shadeMesh = new(), grainMesh = new(), sealMesh = new();
    private readonly MeshInstance3D sealNode;
    private readonly List<(PolygonMesh2d Area, double Age, double Life, Color Colour, double Height)> trails = new();
    private readonly List<(Vector2d A, Vector2d B, double Age)> strokes = new();
    private readonly List<(Vector3d At, Vector3d Speed, double Age, double Life, Color Colour, double Size)> sparks = new();
    private readonly List<(Vector2d At, double Age, double Reach, Color Colour)> rings = new();
    private readonly Dictionary<SoundRing, double[]> soundRays = new();
    private const int SoundRayCount = 96;
    private readonly Random rng = new(3);
    private SaltSeal? drawnSeal;
    private double clock, flashAge = 9;
    private List<PolygonMesh2d> flashed = new();
    private readonly Motes motes = new();
    private readonly CpuParticles3D specks = Motes.AroundLantern();

    public DuelEffects(Material stone)
    {
        AddChild(motes);
        AddChild(specks);
        AddChild(new MeshInstance3D { Mesh = shadeMesh, MaterialOverride = Stage.Shade("veil"), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        AddChild(sealNode = new MeshInstance3D { Mesh = sealMesh, MaterialOverride = Stage.Shade("shine"), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        AddChild(new MeshInstance3D { Mesh = lightMesh, MaterialOverride = Stage.Shade("shine"), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        // the flames of the lantern lie over the veil of a ghost behind them
        var above = Stage.Shade("shine");
        above.RenderPriority = 10;
        AddChild(new MeshInstance3D { Mesh = flameMesh, MaterialOverride = above, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        AddChild(new MeshInstance3D { Mesh = grainMesh, MaterialOverride = stone, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
    }

    private static readonly Color Glow = new(1f, 0.86f, 0.52f);
    private List<PolygonMesh2d> glare = new();
    private double glareAge = 9;
    private bool glareHit;
    private static readonly Color White = new(1f, 0.97f, 0.86f);
    private static readonly Color Steel = new(0.95f, 0.88f, 0.72f), Cold = new(0.30f, 0.75f, 1f), Ember = new(1f, 0.55f, 0.18f);
    private static readonly Color Brass = new(0.96f, 0.78f, 0.42f);
    private static readonly Color BellEcho = new(0.66f, 0.78f, 0.92f);

    /// <summary>0..1 blend driven by the camera when a living Bell-Ringer stands outside the picture.</summary>
    public double BellOffscreenAlpha { get; set; }

    /// <summary>The drawn shapes follow stairs and loft.</summary>
    public void On(Func<Vector2d, double>? ground) => light.Ground = flames.Ground = shade.Ground = grains.Ground = ground;

    public void Tell(DuelSimulation s, DuelEvent e, Vector3d poleTip)
    {
        switch (e.Kind)
        {
            case DuelEventKind.CutSwing: strokes.Add((s.Hunter + s.CutFrom, s.Hunter + s.CutTo, -DuelSimulation.CutWindup)); break;
            case DuelEventKind.Wound: Burst(e.At, 1.0, 14, Cold, 3.5, 0.45); break;
            case DuelEventKind.Clang: Burst(e.At, 0.9, 12, Ember, 4.5, 0.30); break;
            case DuelEventKind.ArmourCut: Burst(e.At, 1.1, 30, Ember, 5.5, 0.45); break;
            case DuelEventKind.StoneCut: Burst(e.At, 0.9, 20, Ember, 5, 0.35); motes.Struck(e.At, 0.8, 0.9); break;
            case DuelEventKind.FloorStruck: motes.Struck(e.At, 0.05, 1.2); break;
            case DuelEventKind.StoneLanded: motes.Struck(e.At, 0.1, 1.7); break;
            case DuelEventKind.StoneShattered: motes.Struck(e.At, 0.7, 2.6); break;
            case DuelEventKind.StoneFell: motes.Struck(e.At, 0.1, 1.1); break;
            case DuelEventKind.ChunkHit: motes.Struck(e.At, 0.8, 1.0); break;
            case DuelEventKind.Glared:
                Lift(s);
                glareHit = true;
                Burst(e.At, 1.7, 30, White, 4, 0.4);
                break;
            case DuelEventKind.HunterHurt: Burst(e.At, 0.9, 22, new Color(1f, 0.16f, 0.10f), 4, 0.5); break;
            case DuelEventKind.Landed: motes.Struck(e.At, 0.02, 0.8, splinters: false); break;
            case DuelEventKind.GrilleTorn: motes.Struck(e.At, 0.3, 1.4); break;
            case DuelEventKind.LanternCharged: rings.Add((e.At, 0, 0.9, Glow)); break;
            case DuelEventKind.LanternFlash:
                // the floor shows exactly what the flash has reached
                flashed = s.Light.LitWithin(e.At, e.Amount).Select(p => Triangulate(p)).OfType<PolygonMesh2d>().ToList();
                flashAge = 0;
                Burst(s.Eye, Hunter3D.LanternHeight, 60, Glow, 8, 0.4);
                break;
            case DuelEventKind.Dazzled: Burst(e.At, 1.5, 24, Glow, 3, 0.6); break;
            case DuelEventKind.Opened: rings.Add((e.At, 0, 1.9, new Color(1f, 0.74f, 0.22f))); break;
            case DuelEventKind.Pinned: rings.Add((e.At, 0, 1.8, Cold)); Burst(e.At, 0.6, 26, Cold, 4, 0.5); break;
            case DuelEventKind.Swallowed: rings.Add((e.At, 0, 1.3, new Color(0.25f, 0.25f, 0.9f))); break;
            case DuelEventKind.SealClosed: rings.Add((e.At, 0, 3.2, new Color(1f, 0.85f, 0.5f))); break;
            case DuelEventKind.SaltScattered: Burst(e.At, 0.1, 18, Steel, 2.5, 0.4); break;
            case DuelEventKind.LurkerCame: rings.Add((e.At, 0, 2.0, new Color(0.45f, 0.3f, 1f))); break;
            case DuelEventKind.SoundToll: motes.Struck(e.At, 0.05, 1.3); break;
            case DuelEventKind.FloorRaised: motes.Struck(e.At, 0.1, 1.0); break;
            case DuelEventKind.FloorSettled: motes.Struck(e.At, 0.05, 0.8, splinters: false); break;
            case DuelEventKind.Stumbled: rings.Add((e.At, 0, 1.9, Brass)); motes.Struck(e.At, 0.1, 1.2); break;
            case DuelEventKind.SoundBlocked: rings.Add((e.At, 0, 2.4, Glow)); Burst(e.At, 0.4, 34, Glow, 4.5, 0.55); break;
            case DuelEventKind.BackstabStun: rings.Add((e.At, 0, 2.2, Brass)); Burst(e.At, 1.1, 36, Brass, 5.0, 0.55); break;
            // who has fled is not beaten: he only goes out of sight
            case DuelEventKind.GhostGone when s.Ghosts.Any(g => g.FleesTo != null && g.FleesPast > 0 && g.Position.Distance(e.At) < 0.01): break;
            case DuelEventKind.GhostGone:
                Burst(e.At, 1.0, 40, Cold, 4, 1.3);
                motes.Dissolve(e.At, s.Ghosts.Where(g => g.Kind is GhostKind.Lurker or GhostKind.Moth).Any(g => g.Position.Distance(e.At) < 0.01) ? 0.9 : 1.8);
                for (int i = 0; i < 40; i++) sparks.Add((new(e.At.x, e.At.y, 0.3 + 1.4 * rng.NextDouble()), new(rng.NextDouble() - 0.5, rng.NextDouble() - 0.5, 1.5 + 2 * rng.NextDouble()), 0, 1.6, Cold, 0.035));
                break;
            case DuelEventKind.PoleStuck: Burst(e.At, 1.0, 26, Ember, 5, 0.35); motes.Struck(e.At, 0.9, 0.5); break;
            case DuelEventKind.PoleFree: motes.Struck(e.At, 0.9, 0.6); break;
            case DuelEventKind.PoleCut: Burst(e.At, 0.95, 30, Steel, 5, 0.45); motes.Struck(e.At, 0.9, 0.3); break;
            case DuelEventKind.MothFell: motes.Struck(e.At, 0.05, 0.7, splinters: false); break;
            case DuelEventKind.GhostStrike: if (poleTip.z < 0.6) motes.Struck(new(poleTip.x, poleTip.y), 0.05, 0.4); break;
        }
    }

    private void Burst(Vector2d at, double h, int n, Color c, double speed, double life)
    {
        for (int i = 0; i < n; i++)
        {
            double a = rng.NextDouble() * 6.283, v = speed * (0.3 + 0.7 * rng.NextDouble());
            sparks.Add((new(at.x, at.y, h), new(Math.Cos(a) * v, Math.Sin(a) * v, speed * (0.1 + 0.5 * rng.NextDouble())), 0, life * (0.5 + 0.5 * rng.NextDouble()), c, 0.014 + 0.020 * rng.NextDouble()));
        }
    }

    /// <summary>Sparks that press out of the full lantern.</summary>
    public void Leak(DuelSimulation s) => Burst(s.Eye, Hunter3D.LanternHeight, 9, Glow, 1.6, 0.7);

    /// <summary>The cone on the floor is the one the rules use, cut off by the pillars.</summary>
    private void Lift(DuelSimulation s)
    {
        glare = s.GlareCone().Select(p => Triangulate(p)).OfType<PolygonMesh2d>().ToList();
        (glareAge, glareHit) = (0, false);
    }

    public void Step(double dt, DuelSimulation s)
    {
        clock += dt;
        flashAge += dt;
        minds += ((Counts(s) ? 1 : 0) - minds) * (1 - Math.Exp(-3 * dt));
        motes.Step(dt);
        specks.Position = Stage.At(s.Hunter, 1.1);
        glareAge += dt;
        if (s.Glaring) Lift(s);
        if (s.Pause <= 0)
        {
            // each step adds what the blade has swept so far; together they fade like one stroke
            if (s.Swept is { } swept && Triangulate(new GeneralPolygon2d(new Polygon2d(swept.Polygon))) is { } m) trails.Add((m, 0, 0.16, Steel, 0.80));
            foreach (var g in s.Ghosts)
                if (g.Mood == GhostMood.Attack && g.Attack!.Shape is not (AttackShape.Leap or AttackShape.Dive or AttackShape.Throw or AttackShape.Toll or AttackShape.DoubleToll))
                    foreach (var part in s.Swing(g, g.Attack, g.Timer / g.Attack.Active))
                        if (Triangulate(part) is { } gm) trails.Add((gm, 0, 0.20, g.Kind == GhostKind.BellRinger ? Brass : Cold, 0.55));
            for (int i = 0; i < trails.Count; i++) trails[i] = trails[i] with { Age = trails[i].Age + dt };
            for (int i = 0; i < strokes.Count; i++) strokes[i] = strokes[i] with { Age = strokes[i].Age + dt };
        }
        trails.RemoveAll(t => t.Age > t.Life);
        strokes.RemoveAll(t => t.Age > 0.45);
        for (int i = 0; i < rings.Count; i++) rings[i] = rings[i] with { Age = rings[i].Age + dt };
        rings.RemoveAll(r => r.Age > 0.5);
        for (int i = 0; i < sparks.Count; i++)
        {
            var p = sparks[i];
            var v = p.Speed * (1 - 1.5 * dt) + new Vector3d(0, 0, p.Life > 1.2 ? 0 : -7 * dt);
            var at = p.At + v * dt;
            if (at.z < 0.07) { at = new(at.x, at.y, 0.07); v = new(v.x * 0.6, v.y * 0.6, -v.z * 0.3); }
            sparks[i] = p with { At = at, Speed = v, Age = p.Age + dt };
        }
        sparks.RemoveAll(p => p.Age > p.Life);
    }

    public void Draw(DuelSimulation s)
    {
        light.Clear();
        flames.Clear();
        shade.Clear();
        grains.Clear();
        motes.Draw();
        DrawDark(s);
        DrawSoundRings(s);
        DrawOffscreenBellEcho(s);
        DrawTelegraph(s);
        foreach (var f in s.Flying) DrawLanding(s, f.To, f.Flight - f.Age, true, glare: false);
        DrawOpenSides(s);
        DrawStroke(s);
        DrawSalt(s);
        DrawSeal(s);
        DrawLantern(s);
        foreach (var t in trails) Fill(light, t.Area, t.Height, Fade(t.Colour, 0.10 * (1 - t.Age / t.Life)));
        foreach (var r in rings)
        {
            double u = r.Age / 0.5;
            Band(Circle(r.At, r.Reach * (1 - (1 - u) * (1 - u))), 0.12, 0.10 * (1 - u) + 0.01, Fade(r.Colour, 0.8 * (1 - u)));
        }
        foreach (var p in sparks)
        {
            var tail = p.At - p.Speed * 0.022;
            var side = new Vector3d(p.Speed.y, -p.Speed.x, 0);
            side = side.Length > 1e-6 ? side.Normalized * p.Size : new Vector3d(p.Size, 0, 0);
            light.Tri(p.At - side, p.At + side, tail, new(0, 0, 1), Fade(p.Colour, 0.9 * (1 - p.Age / p.Life)));
            light.Tri(p.At - side, p.At + side, p.At + (p.At - tail).Normalized * p.Size * 2, new(0, 0, 1), Fade(p.Colour, 0.9 * (1 - p.Age / p.Life)));
        }
        light.Commit(lightMesh);
        flames.Commit(flameMesh);
        shade.Commit(shadeMesh);
        grains.Commit(grainMesh);
    }

    /// <summary>
    /// Calm, cool pale-silver floor ripples radiating from an off-screen Bell-Ringer into the visible room so the player
    /// can always read which side she is on. Kept flat, thin, and cool-toned so it never reads like an attack warning.
    /// </summary>
    private void DrawOffscreenBellEcho(DuelSimulation s)
    {
        if (BellOffscreenAlpha <= 0.01 || s.Won || s.Lost) return;
        var bell = s.Ghosts.FirstOrDefault(g => g.Alive && g.Kind == GhostKind.BellRinger);
        if (bell == null) return;

        const double period = 2.6;
        const double maxRadius = 23.0;
        const int segs = 96;
        var outer = s.Level.OuterBoundary;

        for (int k = 0; k < 2; k++)
        {
            double u = ((clock / period) + k * 0.5) % 1.0;
            double radius = 1.4 + u * (maxRadius - 1.4);
            double env = Math.Sin(u * Math.PI);
            double alpha = env * BellOffscreenAlpha;
            if (alpha <= 0.01) continue;

            var coreCol = Fade(BellEcho, 0.34 * alpha);
            var mistCol = Fade(BellEcho, 0.11 * alpha);

            for (int i = 0; i < segs; i++)
            {
                double a0 = Math.PI * 2.0 * i / segs;
                double a1 = Math.PI * 2.0 * (i + 1) / segs;
                var p0 = bell.Position + new Vector2d(Math.Cos(a0), Math.Sin(a0)) * radius;
                var p1 = bell.Position + new Vector2d(Math.Cos(a1), Math.Sin(a1)) * radius;
                var mid = (p0 + p1) * 0.5;
                if (!outer.Contains(mid)) continue;
                var d = p1 - p0;
                if (d.LengthSquared < 1e-8) continue;
                var perp = d.Normalized.Perp;
                Quad(light, p0, p1, perp * 0.18, 0.092, mistCol);
                Quad(light, p0, p1, perp * 0.055, 0.096, coreCol);
            }
        }
    }

    /// <summary>
    /// Renders each active Bell-Ringer sound ring clipped strictly against its Visibility2d SoundField so the expanding warm-brass
    /// ring visibly stops at pillars and the central tomb, leaving crisp quiet sound-shadow wedges behind cover.
    /// </summary>
    private void DrawSoundRings(DuelSimulation s)
    {
        if (s.SoundRings.Count == 0) { soundRays.Clear(); return; }
        foreach (var stale in soundRays.Keys.Where(k => !s.SoundRings.Contains(k)).ToList()) soundRays.Remove(stale);

        foreach (var r in s.SoundRings)
        {
            if (!soundRays.TryGetValue(r, out var maxDist))
            {
                maxDist = SoundReach(r);
                soundRays[r] = maxDist;
            }
            double life = Math.Clamp(1.0 - r.Age / Math.Max(r.Duration, 0.01), 0.0, 1.0);
            double rIn = Math.Max(0.28, r.Radius - r.Width * 0.65);
            double rOut = r.Radius + r.Width * 0.65;
            var bandCol = Fade(Brass, 0.62 * (0.35 + 0.65 * life));
            var wallCol = Fade(new Color(1.0f, 0.84f, 0.48f), 0.55 * (0.35 + 0.65 * life));

            for (int i = 0; i < SoundRayCount; i++)
            {
                int j = (i + 1) % SoundRayCount;
                double m0 = maxDist[i], m1 = maxDist[j];
                // Skip sectors fully inside the sound shadow behind a pillar/tomb
                if (m0 <= rIn + 0.04 || m1 <= rIn + 0.04) continue;
                // Avoid stretching a quad across a sharp pillar-shadow discontinuity
                if (Math.Abs(m0 - m1) > 1.35 && (m0 < rOut + 0.15 || m1 < rOut + 0.15)) continue;

                double a0 = Math.PI * 2.0 * i / SoundRayCount, a1 = Math.PI * 2.0 * j / SoundRayCount;
                Vector2d d0 = new(Math.Cos(a0), Math.Sin(a0)), d1 = new(Math.Cos(a1), Math.Sin(a1));
                double o0 = Math.Min(rOut, m0), o1 = Math.Min(rOut, m1);
                Vector2d p0 = r.Origin + d0 * rIn, p1 = r.Origin + d1 * rIn;
                Vector2d q0 = r.Origin + d0 * o0, q1 = r.Origin + d1 * o1;

                light.Tri(new(p0.x, p0.y, 0.125), new(q0.x, q0.y, 0.125), new(q1.x, q1.y, 0.125), new(0, 0, 1), bandCol);
                light.Tri(new(p0.x, p0.y, 0.125), new(q1.x, q1.y, 0.125), new(p1.x, p1.y, 0.125), new(0, 0, 1), bandCol);
                Wall(q0, q1, 0.125, 0.56, wallCol);
            }
        }
    }

    /// <summary>How far a ring gets in each of these directions, counted from east to north, before stone stops it.</summary>
    internal static double[] SoundReach(SoundRing ring, int rays = SoundRayCount)
    {
        var dists = new double[rays];
        var poly = ring.SoundField;
        if (poly == null || poly.VertexCount < 3)
        {
            Array.Fill(dists, ring.MaxRadius + 0.5);
            return dists;
        }
        int vc = poly.VertexCount;
        for (int i = 0; i < rays; i++)
        {
            double a = Math.PI * 2.0 * i / rays;
            double dx = Math.Cos(a), dy = Math.Sin(a);
            double best = ring.MaxRadius + 0.5;
            for (int e = 0; e < vc; e++)
            {
                Vector2d p = poly[e], q = poly[(e + 1) % vc];
                double sx = q.x - p.x, sy = q.y - p.y;
                double denom = dx * sy - dy * sx;
                if (Math.Abs(denom) < 1e-9) continue;
                double rx = p.x - ring.Origin.x, ry = p.y - ring.Origin.y;
                double t = (rx * sy - ry * sx) / denom;
                double u = (rx * dy - ry * dx) / denom;
                if (t > 0.02 && u >= -1e-4 && u <= 1.0001 && t < best) best = t;
            }
            dists[i] = best;
        }
        return dists;
    }

    /// <summary>
    /// The shadows of the rules show only while somebody is there for whom they count. In a quiet room, and before the drowned one, who does
    /// not care about them, the lantern's own soft shadows are enough. 0 to 1, so that they come and go gently.
    /// </summary>
    private double minds;
    private static bool Counts(DuelSimulation s) => s.Ghosts.Any(g => g is { Alive: true, Asleep: false, Kind: GhostKind.Warden or GhostKind.Lurker });

    private void DrawDark(DuelSimulation s)
    {
        if (!s.Light.Open || minds < 0.01) return;
        foreach (var d in s.Light.Dark)
            if (Triangulate(d) is { } m) Fill(shade, m, 0.092, StrongLight.Runs ? new Color(0.004f, 0.006f, 0.016f, StrongLight.Dark * (float)minds) : new Color(0.004f, 0.006f, 0.030f, 0.50f * (float)minds));
        var w = s.Ghosts.FirstOrDefault(g => g.Kind == GhostKind.Warden && g.Alive);
        foreach (var b in s.Light.Borders)
        {
            int n = Math.Max(1, (int)(b.Length / 0.25));
            Vector2d a = b.P0, step = (b.P1 - b.P0) / n, side = (b.P1 - b.P0).Normalized.Perp * 0.022;
            for (int i = 0; i < n; i++)
            {
                Vector2d p = a + step * i, q = a + step * (i + 1);
                // the edge lights up where the warden runs into it
                double near = w == null ? 0 : Math.Clamp(1.4 - ((p + q) / 2 - w.Position).Length, 0, 1);
                var c = Fade(new Color(0.42f, 0.55f, 1f), (0.07 + 0.93 * near) * minds);
                // calm it is a soft band without an edge of its own
                foreach (double wide in new[] { 6.0, 3.0 }) Quad(light, p, q, side * wide, 0.099, Fade(new Color(0.42f, 0.55f, 1f), 0.03 * (1 - near) * minds));
                Quad(light, p, q, side * (1 + 1.5 * near), 0.10, c);
                if (near > 0.05) Wall(p, q, 0.10, 0.10 + 0.9 * near, Fade(new Color(0.35f, 0.5f, 1f), 0.35 * near));
            }
        }
    }

    /// <summary>The area a blow will cover shows faintly on the floor in the second half of the wind-up; the figure says it first.</summary>
    private void DrawTelegraph(DuelSimulation s)
    {
        foreach (var g in s.Ghosts)
        {
            if (s.Shaft(g) is { } shaft)
            {
                // here the blade goes through: golden for as long as it sticks, and thinner the less time is left
                double left = 1 - g.Timer / g.StuckFor;
                var gold = new Color(1f, 0.78f, 0.30f);
                Quad(light, shaft.P0, shaft.P1, (shaft.P1 - shaft.P0).Normalized.Perp * (0.03 + 0.09 * left), 0.11, Fade(gold, 0.75));
            }
            else if (g.Mood == GhostMood.Windup && g.Attack != null && g.Timer > 0.35 * g.Attack.Windup && s.Meets(g, g.Attack, g.Position, g.AttackDir) is { } met)
            {
                var n = (g.Position - met.At).Normalized;
                Quad(light, met.At + n.Perp * 0.22 + n * 0.10, met.At - n.Perp * 0.22 + n * 0.10, n * 0.05, 0.12, Fade(new Color(1f, 0.78f, 0.30f), 0.8));
            }
            if (g.Mood != GhostMood.Windup || g.Attack == null) continue;
            if (g.Attack.Shape == AttackShape.Throw)
            {
                if (g.Carries) DrawLanding(s, g.Lands, g.Attack.Windup - g.Timer + DuelSimulation.ThrowFlight, g.Timer > g.Attack.Windup - GhostAttack.Lock, glare: true);
                continue;
            }
            DrawMoment(s, g);
            double u = g.Timer / g.Attack.Windup;
            if (u < 0.35) continue;
            double a = (u - 0.35) / 0.65 * 0.32;
            bool locked = g.Timer > g.Attack.Windup - GhostAttack.Lock;
            var baseCol = g.Kind == GhostKind.BellRinger ? Brass : Cold;
            var c = Fade(locked ? new Color(1f, 0.45f, 0.30f) : baseCol, locked ? 0.45 : a);
            if (g.Attack.Shape == AttackShape.Dive)
            {
                // the ring closes on the lantern, which is what it wants: no gold, because the glare does not stop it
                var dust = new Color(0.92f, 0.86f, 0.74f);
                double left = g.Attack.Windup - g.Timer;
                Quad(light, g.Position + g.AttackDir * 0.4, g.Position + g.AttackDir * (g.Position.Distance(s.Light.Eye) + 0.3), g.AttackDir.Perp * 0.05, 0.11, Fade(dust, a));
                Band(Circle(s.Light.Eye, 0.30 + 1.5 * left), 0.13, 0.025, Fade(dust, 0.35 + 0.6 * u));
                continue;
            }
            if (g.Attack.Shape == AttackShape.Leap)
            {
                var side = g.AttackDir.Perp * 0.10;
                Quad(light, g.Position + g.AttackDir * 0.6, g.Position + g.AttackDir * 4.6, side, 0.11, c);
                continue;
            }
            if (g.Attack.Shape is AttackShape.Toll or AttackShape.DoubleToll)
            {
                // Subtle warm-brass floor pulse near her feet so the raised/kneeling pose tells the attack first
                Band(Circle(g.Position, 0.65 + 0.55 * u), 0.11, 0.03, c);
                if (g.Attack.Shape == AttackShape.DoubleToll)
                    Band(Circle(g.Position, 0.95 + 0.55 * u), 0.11, 0.02, Fade(c, c.A * 0.75));
                continue;
            }
            foreach (var area in s.Swing(g, g.Attack, 1))
            {
                if (Triangulate(area) is { } m) Fill(light, m, 0.10, Fade(c, c.A * 0.45));
                Band(area.Outer.Vertices.ToList(), 0.11, 0.02, c);
            }
        }
    }

    /// <summary>
    /// The shadow of the block lies where it will come down. It is faint while it still follows the hunter and dark once it stands still. The ring round it
    /// closes until the block lands, golden for as long as a glare makes him drop it.
    /// </summary>
    private void DrawLanding(DuelSimulation s, Vector2d at, double left, bool still, bool glare)
    {
        double whole = GhostAttack.Throw.Windup - DuelSimulation.Heaved + DuelSimulation.ThrowFlight, u = 1 - Math.Clamp(left / whole, 0, 1);
        if (Triangulate(new GeneralPolygon2d(new Polygon2d(Circle(at, DuelSimulation.ThrowRadius)))) is { } wide) Fill(shade, wide, 0.094, new Color(0, 0, 0, (float)(still ? 0.55 : 0.22 + 0.15 * u)));
        if (Triangulate(new GeneralPolygon2d(new Polygon2d(Circle(at, 0.25 + 0.45 * u)))) is { } core) Fill(shade, core, 0.096, new Color(0, 0, 0, 0.55f));
        var edge = still ? new Color(1f, 0.45f, 0.30f) : Cold;
        Band(Circle(at, DuelSimulation.ThrowRadius), 0.115, still ? 0.035 : 0.022, Fade(edge, still ? 0.95 : 0.7));
        Band(Circle(at, DuelSimulation.ThrowRadius + 1.3 * (1 - u)), 0.12, 0.02, glare && (s.Hunter - at).Length < 3 ? new Color(1f, 0.80f, 0.30f) : Fade(Steel, 0.6));
    }

    /// <summary>
    /// A golden arc on the floor marks the sides from which a strike goes through. It rises when the hunter stands before it.
    /// </summary>
    private void DrawOpenSides(DuelSimulation s)
    {
        foreach (var g in s.Ghosts)
        {
            if (!g.Alive || g.Armour == null || !s.IsSolid(g)) continue;
            bool here = g.Bare(s.Hunter) >= 0.5 && (s.Hunter - g.Position).Length < DuelSimulation.StrikeReach + g.Radius + 0.3;
            var gold = new Color(1f, 0.74f, 0.22f);
            double half = Math.PI / 48, near = g.Radius + 0.42, wide = here ? 0.085 + 0.02 * Math.Sin(clock * 14) : 0.05;
            foreach (double a in g.OpenDirections())
            {
                Vector2d P(double t) => g.Position + new Vector2d(Math.Cos(t), Math.Sin(t)) * near;
                Vector2d p = P(a - half), q = P(a + half);
                Quad(light, p, q, (q - p).Normalized.Perp * wide, 0.115, Fade(gold, here ? 1 : 0.7));
                if (here) Wall(p, q, 0.12, 0.62, Fade(gold, 0.5));
                // while it reels, the way into the hole lies on the floor: from here every blow goes through
                if (g.ThrownTo != null) Quad(light, g.Position + (p - g.Position) * 1.05, g.Position + (p - g.Position).Normalized * (g.Radius + DuelSimulation.StrikeReach * 0.8), (q - p) * 0.5, 0.10, Fade(gold, 0.16 + 0.08 * Math.Sin(clock * 14)));
            }
        }
    }

    /// <summary>A ring closes on the hunter while a blow is coming that would hit them; it turns gold when the glare works.</summary>
    private void DrawMoment(DuelSimulation s, DuelGhost g)
    {
        if (g.Attack!.Shape is AttackShape.Leap or AttackShape.Dive or AttackShape.Toll or AttackShape.DoubleToll || !s.WouldTouch(g)) return;
        double left = g.Attack.Windup - g.Timer;
        bool now = left < DuelSimulation.GlareTime + DuelSimulation.GlareMoment - 0.03;
        Band(Circle(s.Hunter, 0.46 + 2.0 * Math.Max(0, left - 0.06)), 0.13, now ? 0.05 : 0.022, now ? new Color(1f, 0.80f, 0.30f) : Fade(Steel, Math.Clamp(1.2 - left, 0.15, 0.85)));
    }

    private void DrawStroke(DuelSimulation s)
    {
        if (s.State == HunterState.DrawCut)
        {
            Band(Circle(s.Hunter, DuelSimulation.CutReach), 0.11, 0.012, Fade(Steel, 0.35));
            Vector2d a = s.Hunter + s.CutFrom, b = s.Hunter + s.CutTo;
            var d = b - a;
            if (d.Length > 0.05) Quad(light, a, b, d.Normalized.Perp * 0.012, 0.95, Fade(Steel, 0.45));
            Band(Circle(a, 0.07), 0.95, 0.02, Steel);
            // where the blade will really go, gold and thick where it takes plate or stone off
            var (from, to) = s.Pulled(s.CutFrom, s.CutTo);
            (from, to) = (s.Hunter + from, s.Hunter + to);
            const int n = 40;
            var wide = (to - from).Normalized.Perp;
            if ((to - from).Length > 0.05)
                for (int i = 0; i < n; i++)
                {
                    Vector2d p = from + (to - from) * i / n, q = from + (to - from) * (i + 1) / n, mid = (p + q) / 2;
                    bool cuts = s.Ghosts.Any(g => g.Alive && s.IsSolid(g) && g.Armour != null && g.Armour.Contains(g.ToLocal(mid))) || s.Level.Obstacles.Any(o => o.Active && o.Kind == ObstacleKind.BrittlePillar && o.Polygon.Contains(mid));
                    // above the plate and the stone, or it would be hidden inside them
                    if (cuts) Quad(light, p, q, wide * (0.05 + 0.012 * Math.Sin(clock * 16)), 2.3, Ember);
                    Quad(light, p, q, wide * (cuts ? 0.05 : 0.022), 0.95, cuts ? Ember : Fade(Steel, 0.9));
                    Quad(light, p, q, wide * 0.05, 0.11, Fade(cuts ? Ember : Steel, 0.4));
                }
        }
        foreach (var (a, b, age) in strokes)
        {
            if (age < 0) { Quad(light, a, b, (b - a).Normalized.Perp * 0.015, 0.95, Fade(Steel, 0.8)); continue; }
            double u = Math.Clamp(age / DuelSimulation.CutActive, 0, 1), fade = 1 - age / 0.45;
            Wall(a, a + (b - a) * u, 0.12, 1.25, Fade(Steel, 0.55 * fade * fade));
            Quad(light, a, a + (b - a) * u, (b - a).Normalized.Perp * (Blade.Kerf * 0.5 + 0.03 * fade), 0.12, Fade(Ember, fade));
        }
    }

    /// <summary>The light of the glare and the flash; a dazzled ghost sees stars. The charge shows in the lantern itself.</summary>
    private void DrawLantern(DuelSimulation s)
    {
        void Mote(Vector3d at, double size, Color c)
        {
            for (int k = 0; k < 4; k++)
            {
                double a = k * Math.PI / 2 + clock * 2;
                Vector3d p = new(Math.Cos(a) * size, Math.Sin(a) * size, 0), q = new(-Math.Sin(a) * size, Math.Cos(a) * size, 0);
                flames.Tri(at + p, at + q, at + new Vector3d(0, 0, size * 2.4), new(0, 0, 1), c);
                flames.Tri(at + q, at + p, at - new Vector3d(0, 0, size * 1.2), new(0, 0, 1), c);
            }
        }
        if (flashAge < 0.6)
            foreach (var m in flashed) Fill(light, m, 0.09, Fade(Glow, 0.55 * Math.Pow(1 - flashAge / 0.6, 2)));
        double glow = glareHit ? 1.3 * Math.Max(0, 1 - glareAge / 0.45) : Math.Max(0, 1 - glareAge / 0.14);
        if (glow > 0)
            foreach (var m in glare)
            {
                // on the floor, and as a sheet of light at the height of the lantern
                Fill(light, m, 0.09, Fade(White, 0.42 * glow));
                for (int i = 0; i < 3; i++) Fill(light, m, 0.55 + 0.3 * i, Fade(White, 0.07 * glow));
            }
        foreach (var g in s.Ghosts)
            if (g.Alive && g.Dazzled && g.Mood == GhostMood.Stunned)
                for (int i = 0; i < 5; i++)
                {
                    double a = clock * 4 + i * Math.PI * 2 / 5;
                    Mote(new(g.Position.x + 0.42 * Math.Cos(a), g.Position.y + 0.42 * Math.Sin(a), g.Kind is GhostKind.Warden or GhostKind.Drowned ? 2.0 : 1.15), 0.05, Fade(Glow, 0.9 * Math.Min(1, -g.Timer * 3)));
                }
    }

    private void DrawSalt(DuelSimulation s)
    {
        var white = new Color(1.5f, 1.45f, 1.35f);
        for (int i = 0; i < s.SaltLine.Count; i++)
        {
            var (at, age) = s.SaltLine[i];
            double left = Math.Clamp((DuelSimulation.SaltLife - age) / 4, 0, 1);
            var h = new Random(i * 7919 + (int)(at.x * 100));
            for (int k = 0; k < 9; k++)
            {
                var p = at + new Vector2d(h.NextDouble() - 0.5, h.NextDouble() - 0.5) * 0.24;
                double r = (0.018 + 0.020 * h.NextDouble()) * left, a = h.NextDouble() * 6.28;
                Vector3d top = new(p.x, p.y, 0.075 + r * 1.6);
                Vector3d C(int j) => new(p.x + Math.Cos(a + j * 2.094) * r, p.y + Math.Sin(a + j * 2.094) * r, 0.07);
                for (int j = 0; j < 3; j++) grains.Tri(C(j), C(j + 1), top, new(Math.Cos(a + j * 2.094 + 1.05), Math.Sin(a + j * 2.094 + 1.05), 1), white);
            }
            if (i > 0 && (at - s.SaltLine[i - 1].At).Length < 0.75)
                Quad(light, s.SaltLine[i - 1].At, at, (at - s.SaltLine[i - 1].At).Normalized.Perp * 0.05, 0.085, Fade(Steel, 0.28 * left));
        }
        // where the line begins: come back here to close it
        if (s.SaltLine.Count > 8) Band(Circle(s.SaltLine[0].At, 0.45 + 0.05 * Math.Sin(clock * 6)), 0.10, 0.02, Fade(new Color(1f, 0.8f, 0.4f), 0.7));
    }

    private void DrawSeal(DuelSimulation s)
    {
        sealNode.Visible = s.Seal != null;
        if (s.Seal == null) { drawnSeal = null; return; }
        if (!ReferenceEquals(s.Seal, drawnSeal))
        {
            // the closed ring becomes a window: Voronoi panes with lead between them
            drawnSeal = s.Seal;
            var ring = new GeneralPolygon2d(new Polygon2d(s.Seal.Ring));
            if (ring.Outer.SignedArea < 0) ring.Outer.Reverse();
            var b = ring.Outer.Bounds;
            var dice = new Random(5);
            var sites = new List<Vector2d>();
            double gap = Math.Sqrt(ring.Area / 26);
            for (double y = b.Min.y; y < b.Max.y; y += gap)
                for (double x = b.Min.x; x < b.Max.x; x += gap)
                {
                    var p = new Vector2d(x + gap * dice.NextDouble(), y + gap * dice.NextDouble());
                    if (ring.Contains(p)) sites.Add(p);
                }
            var bin = new MeshBin { Ground = light.Ground };
            int k = 0;
            foreach (var cell in sites.Count > 1 ? Cells(ring, sites) : new List<GeneralPolygon2d> { ring })
            {
                var c = ChoirPlace.Glass(k++);
                foreach (var q in Offset(cell, -0.028))
                    if (Triangulate(q) is { } m) Fill(bin, m, 0.098, Fade(c, 0.35 + 0.45 * s.Seal.Power));
            }
            bin.Commit(sealMesh);
        }
        double left = Math.Clamp(s.Seal.Life / s.Seal.FullLife, 0, 1), flicker = s.Seal.Life < 1.2 ? 0.6 + 0.4 * Math.Sin(clock * 26) : 1;
        var r = s.Seal.Ring;
        var edge = s.Seal.HunterShield ? new Color(0.98f, 0.93f, 0.74f) : new Color(1f, 0.82f, 0.45f);
        for (int i = 0; i < r.VertexCount; i++)
            Wall(r[i], r[(i + 1) % r.VertexCount], 0.09, 0.15 + (s.Seal.HunterShield ? 0.75 : 1.1) * left, Fade(edge, 0.45 * flicker));
        Band(r.Vertices.ToList(), 0.11, 0.035, Fade(edge, 0.9 * flicker));
    }

    // ---------------------------------------------------------------- shapes

    private static Color Fade(Color c, double a) => new(c.R, c.G, c.B, (float)Math.Clamp(a, 0, 1));

    private static List<Vector2d> Circle(Vector2d c, double r) => Enumerable.Range(0, 28).Select(i => c + new Vector2d(Math.Cos(i * Math.PI / 14), Math.Sin(i * Math.PI / 14)) * r).ToList();

    private static void Fill(MeshBin bin, PolygonMesh2d m, double h, Color c)
    {
        foreach (var t in m.Triangles)
        {
            Vector2d p = m.Positions[t.a], q = m.Positions[t.b], r = m.Positions[t.c];
            bin.Tri(new(p.x, p.y, h), new(q.x, q.y, h), new(r.x, r.y, h), new(0, 0, 1), c);
        }
    }

    private static void Quad(MeshBin bin, Vector2d a, Vector2d b, Vector2d side, double h, Color c)
    {
        Vector3d V(Vector2d p) => new(p.x, p.y, h);
        bin.Tri(V(a - side), V(b - side), V(b + side), new(0, 0, 1), c);
        bin.Tri(V(a - side), V(b + side), V(a + side), new(0, 0, 1), c);
    }

    private void Band(IReadOnlyList<Vector2d> ring, double h, double half, Color c)
    {
        for (int i = 0; i < ring.Count; i++)
        {
            Vector2d a = ring[i], b = ring[(i + 1) % ring.Count];
            if ((b - a).Length > 1e-6) Quad(light, a, b, (b - a).Normalized.Perp * half, h, c);
        }
    }

    /// <summary>An upright sheet of light that fades towards the top.</summary>
    private void Wall(Vector2d a, Vector2d b, double h0, double h1, Color c)
    {
        if ((b - a).Length < 1e-6) return;
        var n = new Vector3d(b.y - a.y, a.x - b.x, 0);
        var none = new Color(c.R, c.G, c.B, 0);
        light.Tri(new(a.x, a.y, h0), new(b.x, b.y, h0), new(b.x, b.y, h1), n, c, c, none);
        light.Tri(new(a.x, a.y, h0), new(b.x, b.y, h1), new(a.x, a.y, h1), n, c, none, none);
    }
}
