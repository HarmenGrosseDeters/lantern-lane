using Godot;
using g3;
using LanternLane.Vigil.Core.Armour;
using LanternLane.Vigil.Core.Exact;
using Part = LanternLane.Vigil.Core.Exact.Part;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// The hunter of the armour trial: the drawn figure put where the rules have the body. Health shows in the coat, which tears, in the cuts, which stay, and in
/// the ring of light round the lantern, which gets shorter.
/// </summary>
public sealed partial class SwiftHunter : Node3D
{
    private readonly SkinnedFigure figure = new();
    private readonly List<ShaderMaterial> skins = new();
    private readonly MeshBin bin = new(), fire = new(), light = new();
    private readonly ArrayMesh binMesh = new(), fireMesh = new(), lightMesh = new();
    private Vector2d hem;
    private double shown = 1, lost = 1, hurt;
    private int wounds = -1;

    private static readonly Color Brass = new(0.72f, 0.52f, 0.22f), DarkBrass = new(0.38f, 0.27f, 0.12f);

    public SwiftHunter()
    {
        AddChild(figure);
        // skins of its own: the hunter of the other rooms keeps a whole coat
        foreach (var part in figure.GetChildren().OfType<MeshInstance3D>())
            if (part.MaterialOverride is ShaderMaterial m)
            {
                var own = (ShaderMaterial)m.Duplicate();
                part.MaterialOverride = own;
                skins.Add(own);
            }
        Own(binMesh, Stage.Shade("stone"));
        var bright = Stage.Shade("glow");
        bright.SetShaderParameter("strength", 2.2f);
        Own(fireMesh, bright);
        Own(lightMesh, Stage.Shade("shine"));

        void Own(ArrayMesh mesh, Material material) => AddChild(new MeshInstance3D { Mesh = mesh, MaterialOverride = material, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
    }

    public void Step(double dt, ArmourFight s)
    {
        double health = s.Hp / ArmourFight.FullHp;
        if (health < shown - 1e-6) hurt = 1;
        shown = health;
        // what was lost just now stays visible for a moment and then runs out
        lost = Math.Max(shown, lost - dt * (hurt > 0.4 ? 0 : 0.5));
        hurt *= Math.Exp(-2.5 * dt);
        var pull = s.Hunter.Velocity * -0.045;
        if (pull.Length > 0.24) pull = pull.Normalized * 0.24;
        hem += (pull - hem) * (1 - Math.Exp(-11 * dt));
    }

    public void Draw(ArmourFight s, Vector3 camera)
    {
        Pose(s.Hunter);
        if (wounds != s.HunterWounds.Count) Tear(s);
        bin.Clear();
        fire.Clear();
        light.Clear();
        var body = s.Hunter.Body;
        SabreDraw.Hilt(bin, body.BladeBase - body.Along * Body.BladeFrom, body.Along);
        SabreDraw.Blade(bin, body.Blade, body.BladeSide, body.Along, body.Shape.HalfWidth, new Color(0.82f, 0.88f, 1.0f));
        Lantern(s, camera);
        bin.Commit(binMesh);
        fire.Commit(fireMesh);
        light.Commit(lightMesh);
    }

    /// <summary>The bones of the drawn figure stand where the rules have the parts; chest and arms turn with the shoulders.</summary>
    private void Pose(SwiftFighter f)
    {
        var (body, rest) = (f.Body, HunterBody.Rest);
        double chest = f.Heading + f.Pose.Twist;
        for (int p = 0; p < Body.Parts; p++)
            if (p != HunterBody.Head && p != (int)Part.HandR)
                figure.Place(p, body.Bones[p].Head, body.Bones[p].Tail, p is >= (int)Part.Chest and < (int)Part.ThighL ? chest : f.Heading, true);
        var sword = body.Bones[(int)Part.HandR];
        figure.PlaceHand((int)Part.HandR, sword.Head, sword.Tail, chest, body.Along);
        // the head keeps its own size and looks where the hunter looks
        var crown = body.Bones[HunterBody.Head];
        var neck = crown.Head - new Vector3d(0, 0, 0.02);
        var up = (crown.Tail - crown.Head).Normalized;
        figure.Place(HunterBody.Head, neck, neck + up * (rest[HunterBody.Head].Tail - rest[HunterBody.Head].Head).Length, f.Heading);
        Vector3d ahead = new(f.Facing.x, f.Facing.y, 0), right = new(f.Facing.y, -f.Facing.x, 0);
        Vector3d Hat(Vector3d r) => crown.Head + right * r.x + ahead * r.y + up * (r.z - rest[HunterBody.Head].Head.z - 0.02);
        figure.Place(HunterBody.Hat, Hat(rest[HunterBody.Hat].Head), Hat(rest[HunterBody.Hat].Tail), f.Heading);

        // the skirt of the coat: strips that hang from the hips, trail behind the way and are carried along by a leg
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
                    push = Math.Max(push, (d.Dot(way.xy) + 0.100 - far) * Math.Clamp(1.8 - Math.Abs(d.DotPerp(way.xy)) / 0.13, 0, 1));
                }
                push = Math.Min(push, 0.30);
                var at = middle + way.xy * (far + push);
                p[k] = new Vector3d(at.x, at.y, Math.Max(0.05, z + 0.40 * push * t));
            }
            figure.Place(HunterBody.CoatUpper + i, p[0], p[1], f.Heading, true);
            figure.Place(HunterBody.CoatLower + i, p[1], p[2], f.Heading, true);
        }
    }

    /// <summary>Every blow that landed leaves its cut in the cloth, and the hem frays the more the less health is left.</summary>
    private void Tear(ArmourFight s)
    {
        wounds = s.HunterWounds.Count;
        // the shader has room for ten; the last ones count
        var last = s.HunterWounds.TakeLast(10).ToArray();
        var (at, along, out_) = (new Vector4[10], new Vector3[10], new Vector3[10]);
        for (int i = 0; i < last.Length; i++)
        {
            var (head, tail) = HunterBody.Rest[(int)last[i].Part];
            // the measure of the part on the resting body, as ExactHits.Frame has it on the moving one
            var z = (tail - head).Normalized;
            var x = new Vector3d(1, 0, 0) - z * z.x;
            x.Normalize();
            var y = z.Cross(x);
            Vector3d Out(Vector3d v) => x * v.x + y * v.y + z * v.z;
            Vector3d p = head + Out(last[i].At), l = Out(last[i].Along), o = Out(new Vector3d(last[i].At.x, last[i].At.y, 0)).Normalized;
            at[i] = new Vector4((float)p.x, (float)p.y, (float)p.z, (float)(0.07 + 0.003 * last[i].Deep));
            along[i] = new Vector3((float)l.x, (float)l.y, (float)l.z);
            out_[i] = new Vector3((float)o.x, (float)o.y, (float)o.z);
        }
        foreach (var m in skins)
        {
            m.SetShaderParameter("torn", (float)Math.Clamp(1.15 * (1 - s.Hp / ArmourFight.FullHp), 0, 1));
            m.SetShaderParameter("cuts", last.Length);
            m.SetShaderParameter("cut_at", at);
            m.SetShaderParameter("cut_along", along);
            m.SetShaderParameter("cut_out", out_);
        }
    }

    /// <summary>A brass lantern whose flame is where the rules have it, and round it the ring of what health is left.</summary>
    private void Lantern(ArmourFight s, Vector3 camera)
    {
        var c = s.Lantern;
        var up = Vector3d.AxisZ;
        Vector3d f = new(s.Hunter.Facing.x, s.Hunter.Facing.y, 0), r = new(f.y, -f.x, 0);
        bool shines = s.Hunter.State == SwiftState.Glare && s.Hunter.Timer is > 0.06 and < 0.28;
        Hunter3D.Ring(fire, c - up * 0.075, c + up * 0.072, 0.058, 0.058, shines ? new Color(1.6f, 1.5f, 1.25f) : new Color(0.80f, 0.47f, 0.14f), 6);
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

        // the ring stands upright towards whoever looks; it starts at the top and gets shorter at one end
        var eye = new Vector3d(camera.X, -camera.Z, camera.Y) - c;
        eye.Normalize();
        var side = eye.Cross(up).Normalized;
        var over = side.Cross(eye);
        const int pieces = 60;
        double wide = 0.205, thick = 0.011;
        double flicker = shown < 0.3 && !s.Lost ? 0.75 + 0.25 * Math.Sin(s.Time * 9) : 1;
        var full = new Color(1.0f, 0.72f, 0.30f).Lerp(new Color(1.0f, 0.20f, 0.08f), (float)Math.Clamp((0.5 - shown) / 0.35, 0, 1)) * (float)(1.0 * flicker + 0.6 * hurt);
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
            Color near = new(full.R, full.G, full.B, 0.35f), none = new(near, 0);
            foreach (double e in new[] { 1.0, -1.0 })
            {
                Vector3d p = On(a, wide + e * t), q = On(b, wide + e * t), u = On(a, wide + e * 0.045), v = On(b, wide + e * 0.045);
                light.Tri(p, q, v, eye, near, near, none);
                light.Tri(p, v, u, eye, near, none, none);
            }
        }
    }
}
