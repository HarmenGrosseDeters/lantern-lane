using Godot;
using g3;
using LanternLane.Vigil.Core.Dance;
using LanternLane.Vigil.Core.Exact;
using Part = LanternLane.Vigil.Core.Exact.Part;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// The hunter of the 3D Geometric Sword Dance: reuses SkinnedFigure, SabreDraw, and the brass lantern.
/// No coat tearing — instead the lantern ring burns hotter gold with Tempo (0..3) and flashes during FlowCounter.
/// </summary>
public sealed partial class DanceHunter : Node3D
{
    private readonly SkinnedFigure figure = new();
    private readonly MeshBin bin = new(), fire = new(), light = new();
    private readonly ArrayMesh binMesh = new(), fireMesh = new(), lightMesh = new();
    private Vector2d hem;
    private double shown = 1, lost = 1, hurt;

    private static readonly Color Brass = new(0.72f, 0.52f, 0.22f), DarkBrass = new(0.38f, 0.27f, 0.12f);

    public DanceHunter()
    {
        AddChild(figure);
        Own(binMesh, Stage.Shade("stone"));
        var bright = Stage.Shade("glow");
        bright.SetShaderParameter("strength", 2.4f);
        Own(fireMesh, bright);
        Own(lightMesh, Stage.Shade("shine"));

        void Own(ArrayMesh mesh, Material material) => AddChild(new MeshInstance3D { Mesh = mesh, MaterialOverride = material, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
    }

    public void Step(double dt, DanceFight s)
    {
        double health = s.Hunter.Hp / DanceFight.HunterMaxHp;
        if (health < shown - 1e-6) hurt = 1;
        shown = health;
        lost = Math.Max(shown, lost - dt * (hurt > 0.4 ? 0 : 0.5));
        hurt *= Math.Exp(-3.0 * dt);
        var pull = s.Hunter.Velocity * -0.05;
        if (pull.Length > 0.28) pull = pull.Normalized * 0.28;
        hem += (pull - hem) * (1 - Math.Exp(-12 * dt));
    }

    public void Draw(DanceFight s, Vector3 camera)
    {
        Pose(s.Hunter);
        bin.Clear();
        fire.Clear();
        light.Clear();
        var body = s.Hunter.Body;
        SabreDraw.Hilt(bin, body.BladeBase - body.Along * Body.BladeFrom, body.Along);
        var bladeTint = s.CounterWindow > 0
            ? new Color(1.0f, 0.90f, 0.56f)
            : new Color(0.84f, 0.90f, 1.0f).Lerp(new Color(1.0f, 0.92f, 0.72f), s.Tempo / 3.0f);
        SabreDraw.Blade(bin, body.Blade, body.BladeSide, body.Along, body.Shape.HalfWidth, bladeTint);
        Lantern(s, camera);
        bin.Commit(binMesh);
        fire.Commit(fireMesh);
        light.Commit(lightMesh);
    }

    private void Pose(DanceFighter f)
    {
        var (body, rest) = (f.Body, HunterBody.Rest);
        double chest = f.Heading + f.Pose.Twist;
        for (int p = 0; p < Body.Parts; p++)
            if (p != HunterBody.Head && p != (int)Part.HandR)
                figure.Place(p, body.Bones[p].Head, body.Bones[p].Tail, p is >= (int)Part.Chest and < (int)Part.ThighL ? chest : f.Heading, true);
        var sword = body.Bones[(int)Part.HandR];
        figure.PlaceHand((int)Part.HandR, sword.Head, sword.Tail, chest, body.Along);

        var crown = body.Bones[HunterBody.Head];
        var neck = crown.Head - new Vector3d(0, 0, 0.02);
        var up = (crown.Tail - crown.Head).Normalized;
        figure.Place(HunterBody.Head, neck, neck + up * (rest[HunterBody.Head].Tail - rest[HunterBody.Head].Head).Length, f.Heading);
        Vector3d ahead = new(f.Facing.x, f.Facing.y, 0), right = new(f.Facing.y, -f.Facing.x, 0);
        Vector3d Hat(Vector3d r) => crown.Head + right * r.x + ahead * r.y + up * (r.z - rest[HunterBody.Head].Head.z - 0.02);
        figure.Place(HunterBody.Hat, Hat(rest[HunterBody.Hat].Head), Hat(rest[HunterBody.Hat].Tail), f.Heading);

        // Coat skirt follows momentum and lifts cleanly for kicks/hops
        var hips = body.Bones[(int)Part.Pelvis].Head;
        var legs = new[] { (int)Part.ThighL, (int)Part.ThighR }.Select(l => (Hip: body.Bones[l].Head, Knee: body.Bones[l].Tail, Foot: body.Bones[l + 1].Tail)).ToArray();
        for (int i = 0; i < HunterBody.Strips.Length; i++)
        {
            var p = new Vector3d[3];
            for (int k = 0; k < 3; k++)
            {
                double t = k / 2.0;
                var r = k == 0 ? rest[HunterBody.CoatUpper + i].Head : k == 1 ? rest[HunterBody.CoatUpper + i].Tail : rest[HunterBody.CoatLower + i].Tail;
                var way = right * r.x + ahead * r.y;
                double far = way.Length, z = hips.z + r.z - rest[HunterBody.Pelvis].Head.z, push = 0;
                way.Normalize();
                var middle = hips.xy + hem * (t * t * 2);
                foreach (var (hip, knee, foot) in legs)
                {
                    var q = z > knee.z ? knee + (hip - knee) * Math.Clamp((z - knee.z) / Math.Max(0.05, hip.z - knee.z), 0, 1) : foot + (knee - foot) * Math.Clamp((z - foot.z) / Math.Max(0.05, knee.z - foot.z), 0, 1);
                    var d = q.xy - middle;
                    push = Math.Max(push, (d.Dot(way.xy) + 0.105 - far) * Math.Clamp(1.8 - Math.Abs(d.DotPerp(way.xy)) / 0.14, 0, 1));
                }
                push = Math.Min(push, 0.34);
                var at = middle + way.xy * (far + push);
                p[k] = new Vector3d(at.x, at.y, Math.Max(0.05, z + 0.42 * push * t));
            }
            figure.Place(HunterBody.CoatUpper + i, p[0], p[1], f.Heading, true);
            figure.Place(HunterBody.CoatLower + i, p[1], p[2], f.Heading, true);
        }
    }

    private void Lantern(DanceFight s, Vector3 camera)
    {
        var c = s.Lantern;
        var up = Vector3d.AxisZ;
        Vector3d f = new(s.Hunter.Facing.x, s.Hunter.Facing.y, 0), r = new(f.y, -f.x, 0);
        bool flow = s.CounterWindow > 0;
        double tempoHeat = s.Tempo / 3.0;
        var flameColor = flow
            ? new Color(1.55f, 1.38f, 0.72f)
            : new Color(0.85f, 0.50f, 0.16f).Lerp(new Color(1.30f, 0.92f, 0.32f), (float)tempoHeat);
        Hunter3D.Ring(fire, c - up * 0.075, c + up * 0.072, 0.058, 0.058, flameColor, 6);

        void Tube(double from, double to, double ra, double rb, Color colour) => Hunter3D.Ring(bin, c + up * from, c + up * to, ra, rb, colour, 8);
        Tube(-0.150, -0.120, 0.098, 0.098, Brass);
        Tube(-0.120, -0.085, 0.092, 0.066, DarkBrass);
        Tube(0.080, 0.095, 0.090, 0.098, DarkBrass);
        Tube(0.095, 0.130, 0.098, 0.048, Brass);
        Tube(0.130, 0.165, 0.040, 0.040, DarkBrass);
        Tube(0.165, 0.185, 0.052, 0.014, Brass);
        for (int i = 0; i < 4; i++)
        {
            double a = Math.PI / 4 + i * Math.PI / 2;
            var q = (f * Math.Cos(a) + r * Math.Sin(a)) * 0.078;
            Hunter3D.Ring(bin, c + q - up * 0.09, c + q + up * 0.09, 0.007, 0.007, Brass, 4);
        }
        var hand = s.Hunter.Body.Bones[(int)Part.HandL].Tail;
        Hunter3D.Ring(bin, c + up * 0.18, hand, 0.006, 0.006, Brass, 4);

        var eye = new Vector3d(camera.X, -camera.Z, camera.Y) - c;
        eye.Normalize();
        var side = eye.Cross(up).Normalized;
        var over = side.Cross(eye);
        const int pieces = 60;
        double wide = 0.205 + 0.014 * tempoHeat, thick = flow ? 0.016 : 0.011 + 0.003 * tempoHeat;
        double flicker = shown < 0.3 && !s.Lost ? 0.75 + 0.25 * Math.Sin(s.Time * 9) : 1;
        var baseRing = new Color(1.0f, 0.72f, 0.30f).Lerp(new Color(1.0f, 0.90f, 0.42f), (float)tempoHeat);
        if (flow) baseRing = new Color(1.45f, 1.25f, 0.55f);
        var full = baseRing.Lerp(new Color(1.0f, 0.20f, 0.08f), (float)Math.Clamp((0.45 - shown) / 0.30, 0, 1)) * (float)(1.0 * flicker + 0.6 * hurt);
        for (int i = 0; i < pieces; i++)
        {
            double a = Math.PI * 2 * i / pieces, b = Math.PI * 2 * (i + 1) / pieces, share = (i + 0.5) / pieces;
            Vector3d On(double turn, double r_) => c + (over * Math.Cos(turn) + side * Math.Sin(turn)) * r_;
            var colour = share < shown ? full : share < lost ? new Color(1.6f, 0.9f, 0.6f) : new Color(0.10f, 0.08f, 0.08f);
            double t = share < lost ? thick : thick * 0.35;
            colour.A = 1;
            fire.Tri(On(a, wide - t), On(b, wide - t), On(b, wide + t), eye, colour);
            fire.Tri(On(a, wide - t), On(b, wide + t), On(a, wide + t), eye, colour);
            if (share >= shown) continue;
            Color near = new(full.R, full.G, full.B, flow ? 0.52f : 0.35f + (float)(0.12 * tempoHeat)), none = new(near, 0);
            foreach (double e in new[] { 1.0, -1.0 })
            {
                Vector3d p = On(a, wide + e * t), q = On(b, wide + e * t), u = On(a, wide + e * (flow ? 0.070 : 0.048)), v = On(b, wide + e * (flow ? 0.070 : 0.048));
                light.Tri(p, q, v, eye, near, near, none);
                light.Tri(p, v, u, eye, near, none, none);
            }
        }
    }
}
