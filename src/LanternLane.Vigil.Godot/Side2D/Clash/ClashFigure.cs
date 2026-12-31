using g3;
using Godot;
using LanternLane.Vigil.Core.Bend;
using LanternLane.Vigil.Core.Clash;
using LanternLane.Vigil.Godot.Side2D.Bend;

namespace LanternLane.Vigil.Godot.Side2D.Clash;

/// <summary>
/// A painted figure on bones (as in Side2D/Bend) that shows the pose of a Fighter. The hand and the blade are exactly where the rules have them.
/// Lengths are pixels of the painting, y runs down, (0, 0) is the ground below the middle, and the figure looks to the right.
/// </summary>
public abstract partial class ClashFigure : Puppet
{
    protected static readonly Color FarTint = new(0.64f, 0.64f, 0.70f);

    protected sealed class Joint
    {
        public required Bone2D Node;
        public Joint? Before;
        public Vector2 Rest, At;
        public float Turn;
        public Vector2 Moved(Vector2 rest) => At + (rest - Rest).Rotated(Turn);
    }

    protected sealed record Piece2(Vector2 Zero, Vector2[] Joints, Vector2d[] Outline);

    protected readonly Dictionary<string, Joint> Bones = new();
    protected readonly Dictionary<string, Piece2> Parts = new();
    private Skeleton2D skeleton = null!;
    private Texture2D sheet = null!;
    protected Node2D Weapon = null!;
    private const float Wrist = 0.95f;
    private readonly Dictionary<string, float> fists = new();

    protected abstract Build Build { get; }
    protected abstract string Sheet { get; }
    public override float PerMetre => (float)Build.PerMetre;
    protected float Px(double metres) => (float)(metres * Build.PerMetre);

    /// <summary>The hand and the point of the blade in this picture.</summary>
    public Vector2 Hand { get; private set; }
    public Vector2 Tip { get; private set; }
    public Vector2 Head => Bones["head"].At;

    protected void Read()
    {
        sheet = PuppetArt.Smooth($"res://Side2D/Clash/Art/{Sheet}.png");
        foreach (var (key, value) in ResourceLoader.Load<Json>($"res://Side2D/Clash/Art/{Sheet}.json").Data.AsGodotDictionary())
        {
            var d = value.AsGodotDictionary();
            var rect = d["rect"].AsFloat32Array();
            var pivot = d["pivot"].AsFloat32Array();
            Vector2[] Points(string name) => d[name].AsGodotArray().Select(p => p.AsFloat32Array()).Select(p => new Vector2(p[0], p[1])).ToArray();
            Parts[key.AsString()] = new Piece2(new Vector2(rect[0] + pivot[0], rect[1] + pivot[1]), Points("joints"), Points("outline").Select(p => new Vector2d(p.X, p.Y)).ToArray());
        }
        AddChild(skeleton = new Skeleton2D());
        var neck = Flat(Build.Neck);
        Bone("hips", null, Vector2.Zero);
        Bone("chest", "hips", Flat(Build.Chest));
        Bone("neck", "chest", neck);
        Chain("head", "neck", neck, "neck", "head");
        Chain("arm_near", "chest", Flat(Build.Near), "near_arm", "near_fore", "near_hand");
        Chain("arm_far", "chest", Flat(Build.Far), "far_arm", "far_fore", "far_hand");
        Chain("leg", "hips", NearLeg, "near_thigh", "near_shin", "near_foot");
        Chain("leg", "hips", FarLeg, "far_thigh", "far_shin", "far_foot");
        foreach (var b in Bones.Values) b.Node.Rest = b.Node.Transform;
    }

    protected abstract Vector2 NearLeg { get; }
    protected abstract Vector2 FarLeg { get; }
    protected Vector2 Flat(Vector2d v) => new(Px(v.x), -Px(v.y));

    private void Bone(string name, string? before, Vector2 rest)
    {
        if (Bones.ContainsKey(name)) return;
        var b = before is null ? null : Bones[before];
        var node = new Bone2D { Name = name, Position = rest - (b?.Rest ?? Vector2.Zero) };
        node.SetAutocalculateLengthAndAngle(false);
        node.SetLength(20);
        ((Node)(b?.Node ?? (Node)skeleton)).AddChild(node);
        Bones[name] = new Joint { Node = node, Before = b, Rest = rest, At = rest };
    }

    private void Chain(string part, string before, Vector2 at, params string[] names)
    {
        for (int i = 0; i < names.Length; i++) { Bone(names[i], before, at + Parts[part].Joints[i]); before = names[i]; }
    }

    protected static Vector2 V(Vector2d p) => new((float)p.x, (float)p.y);

    /// <summary>The lower arm once more, in front of the weapon. It fades in below the elbow, so no edge shows where it begins.</summary>
    protected void Grip(string name, Vector2 at, double largest, Color tint, float from, float to, params string[] pull)
    {
        var skin = Skin(name, at, largest, tint, pull);
        var j = Parts[name].Joints;
        var way = j[2] - j[1];
        skin.VertexColors = skin.Polygon.Select(p => tint with { A = Mathf.SmoothStep(from, to, (p - at - j[1]).Dot(way) / way.LengthSquared()) }).ToArray();
    }

    protected Polygon2D Skin(string name, Vector2 at, double largest, Color tint, params string[] pull)
    {
        var part = Parts[name];
        var mesh = FlatMesh.Cover(part.Outline, largest);
        var skin = new Polygon2D
        {
            Texture = sheet, Color = tint, Antialiased = false,
            Polygon = mesh.Points.Select(p => V(p) + at).ToArray(), UV = mesh.Points.Select(p => V(p) + part.Zero).ToArray(),
            Polygons = new global::Godot.Collections.Array(mesh.Triangles.Select(t => Variant.From(new[] { t.a, t.b, t.c })))
        };
        AddChild(skin);
        var pulls = mesh.Pulls(part.Joints.Select(j => new Vector2d(j.X, j.Y)).ToArray());
        skin.Skeleton = skin.GetPathTo(skeleton);
        for (int b = 0; b < pull.Length; b++) skin.AddBone(skeleton.GetPathTo(Bones[pull[b]].Node), pulls[b].Select(w => (float)w).ToArray());
        return skin;
    }

    protected Polygon2D Stiff(string name)
    {
        var part = Parts[name];
        var p = new Polygon2D { Texture = sheet, Polygon = part.Outline.Select(V).ToArray(), UV = part.Outline.Select(o => V(o) + part.Zero).ToArray() };
        AddChild(p);
        return p;
    }

    protected ClothView Hang(string name, double largest, Func<Vector2d, double> hold)
    {
        var view = new ClothView(new Cloth(FlatMesh.Cover(Parts[name].Outline, largest), hold), sheet, Parts[name].Zero);
        AddChild(view);
        return view;
    }

    // ------------------------------------------------------------------ the pose

    /// <param name="part">How far the picture is between the last two steps of the rules.</param>
    public void Show(Fighter f, double part)
    {
        var p = Pose.Between(f.Before, f.Now, part);
        double turn = Math.IEEERemainder(f.Now.Of(Part.Blade) - f.Before.Of(Part.Blade), Math.Tau);
        p[(int)Part.Blade] = f.Before.Of(Part.Blade) + turn * part;
        var body = Body.Of(p, Build, f.BladeScale);
        double x = f.BeforeX + (f.X - f.BeforeX) * part;
        float lean = (float)p.Of(Part.Lean), up = lean + (float)p.Of(Part.Bend), nod = (float)p.Of(Part.Nod);

        Turn("hips", lean, Flat(body.Hip));
        Turn("chest", up);
        Turn("neck", up * 0.55f + nod * 0.5f);
        Turn("head", up * 0.25f + nod);
        Leg("near", Between(f.FeetBefore.Near, f.Feet.Near), x, f.Side);
        Leg("far", Between(f.FeetBefore.Far, f.Feet.Far), x, f.Side);

        float blade = -(float)p.Of(Part.Blade), length = (float)p.Of(Part.Long);
        Hand = Flat(body.Hand);
        Tip = Flat(body.Tip);
        Arm("near", "arm_near", Flat(body.Near), Hand, Fist(blade, length), 1);
        Weapon.Position = Hand;
        Weapon.Rotation = blade;
        float edge = (float)p.Of(Part.Edge);
        Weapon.Scale = new Vector2(Mathf.Abs(length) < 0.12f ? 0.12f * (length < 0 ? -1 : 1) : length, Mathf.Abs(edge) < 0.25f ? 0.25f * (edge < 0 ? -1 : 1) : edge);
        Rest(p, body, blade, length);
        Posed(p);

        (Footing.Foot Foot, float Part) Between(Footing.Foot a, Footing.Foot b) =>
            (new Footing.Foot { X = a.X + (b.X - a.X) * part, Up = a.Up + (b.Up - a.Up) * part, Turn = a.Turn + (b.Turn - a.Turn) * part }, (float)part);
    }

    /// <summary>After the bones have their places.</summary>
    protected virtual void Posed(double[] p) { }

    /// <summary>What is different for each figure: the other hand, and what hangs on it.</summary>
    protected abstract void Rest(double[] p, in Body body, float blade, float length);

    /// <summary>How a fist has to turn to close around the grip: in the paintings the grip lies a little upward in it.</summary>
    protected static float Fist(float blade, float length) => (length < 0 ? blade + Mathf.Pi : blade) + 0.35f;

    protected void Turn(string name, float turn, Vector2? at = null)
    {
        var b = Bones[name];
        b.Turn = turn;
        b.At = at ?? b.Before!.Moved(b.Rest);
        b.Node.Rotation = turn - (b.Before?.Turn ?? 0);
        if (at is not null) b.Node.Position = b.Before is null ? b.At : (b.At - b.Before.At).Rotated(-b.Before.Turn);
    }

    /// <summary>Two bones from a place to a goal.</summary>
    private void Bent(string first, string second, Vector2 start, Vector2 goal, Vector2 upper, Vector2 lower, int bend)
    {
        float l1 = upper.Length(), l2 = lower.Length();
        var d = goal - start;
        float far = Mathf.Clamp(d.Length(), Mathf.Abs(l1 - l2) + 1, l1 + l2 - 0.5f);
        float corner = Mathf.Acos(Mathf.Clamp((l1 * l1 + far * far - l2 * l2) / (2 * l1 * far), -1, 1)), up = d.Angle() + bend * corner;
        var joint = start + Vector2.FromAngle(up) * l1;
        Turn(first, Mathf.AngleDifference(upper.Angle(), up), start);
        Turn(second, Mathf.AngleDifference(lower.Angle(), (start + d.Normalized() * far - joint).Angle()));
    }

    protected void Arm(string side, string part, Vector2 shoulder, Vector2 palm, float turn, int bend)
    {
        var j = Parts[part].Joints;
        // a wrist only bends so far from the lower arm, and the lower arm depends on the wrist. So the fist begins where it was in the last picture
        // and comes closer to its wish in small steps. That also keeps it from ever jumping
        float wish = turn;
        turn = fists.TryGetValue(side, out float last) ? last : Mathf.Clamp(wish, -1.7f, 1.0f);
        for (int i = 0; i < 4; i++)
        {
            Reach();
            float fore = Bones[$"{side}_fore"].Turn, bent = Mathf.Clamp(Mathf.AngleDifference(fore, wish), -Wrist, Wrist);
            turn += Mathf.Clamp(0.6f * Mathf.AngleDifference(turn, fore + bent), -0.14f, 0.14f);
        }
        fists[side] = turn;
        Reach();
        void Reach() => Bent($"{side}_arm", $"{side}_fore", shoulder, palm - (j[3] - j[2]).Rotated(turn), j[1], j[2] - j[1], bend);
        // a hand that cannot get there turns as far as it has to
        var wrist = Bones[$"{side}_fore"].Moved(Bones[$"{side}_hand"].Rest);
        var way = palm - wrist;
        if (way.Length() > 2) turn = Mathf.AngleDifference((j[3] - j[2]).Angle(), way.Angle());
        Turn($"{side}_hand", turn);
    }

    private void Leg(string side, (Footing.Foot Foot, float Part) f, double x, int look)
    {
        var j = Parts["leg"].Joints;
        float ankle = Px(Build.Ankle), flat = Px((f.Foot.X - x) * look), high = Px(f.Foot.Up), turn = (float)f.Foot.Turn;
        var start = Bones["hips"].Moved(Bones[$"{side}_thigh"].Rest);
        var goal = Rolled(turn);
        // a foot behind that the leg no longer reaches flat stands on its ball
        float most = (j[1].Length() + (j[2] - j[1]).Length()) * 0.992f;
        for (int i = 0; i < 9 && (goal - start).Length() > most && turn < 1.1f; i++) goal = Rolled(turn += 0.1f);
        Bent($"{side}_thigh", $"{side}_shin", start, goal, j[1], j[2] - j[1], -1);
        Turn($"{side}_foot", turn);

        Vector2 Rolled(float t)
        {
            var over = t < 0 ? new Vector2(-0.26f, 1) * ankle : new Vector2(1.3f, 1) * ankle;
            return new Vector2(flat, -ankle - high) + over - over.Rotated(t);
        }
    }

    /// <summary>One sixtieth of a second for everything that hangs.</summary>
    /// <param name="speed">Metres for one second, in the direction the figure looks.</param>
    public abstract void Swing(float speed);
    /// <summary>Adds a brief wind kick to cloth on turns, dashes, and parries.</summary>
    public virtual void KickCloth(float impulse) { }

    protected Func<Vector2d, Vector2d> On(string bone, Vector2 rest)
    {
        var b = Bones[bone];
        return p => { var q = b.Moved(rest + V(p)); return new Vector2d(q.X, q.Y); };
    }

    /// <summary>A knee that comes forward takes the front of the cloth along, the other one the back.</summary>
    protected Func<Vector2d, Vector2d> OverKnees(Vector2 rest, float wide, float from, float to, float much) => p =>
    {
        double side = Math.Clamp(0.5 + p.x / wide, 0, 1), deep = Math.Clamp((p.y - from) / (to - from), 0, 1);
        float a = Bones["near_thigh"].Turn, b = Bones["far_thigh"].Turn, front = Mathf.Min(a, b), back = Mathf.Max(a, b);
        float turn = (float)((front * side + back * (1 - side)) * deep) * much;
        var q = Bones["hips"].Moved(rest + V(p).Rotated(turn));
        return new Vector2d(q.X, q.Y);
    };
}

/// <summary>The night watch with sabre and lantern.</summary>
public sealed partial class HunterFigure : ClashFigure
{
    protected override Build Build => Build.Hunter;
    protected override string Sheet => "watchman";
    protected override Vector2 NearLeg => new(-8, 4);
    protected override Vector2 FarLeg => new(12, 2);
    private const float LanternDrop = 64;

    private Polygon2D lantern = null!, sabre = null!;
    private Node2D halberd = null!;
    private ClothView cape = null!, cloak = null!, skirt = null!;
    private float swing, swingSpeed, time, gust;
    private Vector2 palm, lastPalm;

    /// <summary>The middle of the glass.</summary>
    public Vector2 Glass { get; private set; }

    public override void _Ready()
    {
        Read();
        Skin("leg", FarLeg, 60, FarTint, "far_thigh", "far_shin", "far_foot");
        Skin("arm_far", Flat(Build.Far), 50, FarTint, "far_arm", "far_fore", "far_hand");
        lantern = Stiff("lantern");
        Skin("leg", NearLeg, 60, Colors.White, "near_thigh", "near_shin", "near_foot");
        skirt = Hang("skirt", 110, p => p.y < 20 ? 1 : 0.13 - 0.0007 * p.y);
        Skin("torso", Vector2.Zero, 120, Colors.White, "hips", "chest");
        cloak = Hang("cloak", 170, p => p.y < 14 ? 1 : 0.060 - 0.040 * Math.Clamp(p.y / 310, 0, 1));
        Skin("arm_near", Flat(Build.Near), 50, Colors.White, "near_arm", "near_fore", "near_hand");
        cape = Hang("cape", 70, CapeHold);
        Skin("head", Flat(Build.Neck), 70, Colors.White, "neck", "head");
        // the cape lies on the shoulder and the upper arm, but the hand with the weapon comes out in front of it
        sabre = Stiff("sabre");
        halberd = BuildHalberd();
        AddChild(halberd);
        halberd.Visible = false;
        Weapon = sabre;
        Grip("arm_near", Flat(Build.Near), 50, Colors.White, 0.05f, 0.45f, "near_arm", "near_fore", "near_hand");
    }

    private static Node2D BuildHalberd()
    {
        var n = new Node2D { Name = "halberd" };
        // exact 1.45 m * 292 px/m = 423 px from grip (0,0) to spear tip (423,0)
        n.Draw += () =>
        {
            var ink = new Color(0.05f, 0.04f, 0.05f);
            var woodDark = new Color(0.24f, 0.14f, 0.08f);
            var woodLight = new Color(0.42f, 0.25f, 0.14f);
            var brassDark = new Color(0.46f, 0.34f, 0.14f);
            var brass = new Color(0.76f, 0.58f, 0.24f);
            var steelDark = new Color(0.26f, 0.28f, 0.34f);
            var steel = new Color(0.62f, 0.66f, 0.74f);
            var edge = new Color(0.90f, 0.94f, 1.0f);

            // walnut shaft with upper bevel highlight
            n.DrawLine(new Vector2(-92, 0), new Vector2(316, 0), ink, 14, true);
            n.DrawLine(new Vector2(-90, 0), new Vector2(314, 0), woodDark, 9, true);
            n.DrawLine(new Vector2(-88, -2), new Vector2(312, -2), woodLight, 3, true);
            // brass buttcap pommel & grip wraps
            n.DrawCircle(new Vector2(-92, 0), 8.5f, ink);
            n.DrawCircle(new Vector2(-92, 0), 6, brass);
            foreach (float gx in new[] { -26f, 26f, 120f, 224f })
            {
                n.DrawLine(new Vector2(gx, -7), new Vector2(gx, 7), ink, 8);
                n.DrawLine(new Vector2(gx, -5), new Vector2(gx, 5), brassDark, 4);
            }
            // crescent axe-head hanging below shaft + rear fluke hook
            Vector2[] axe =
            [
                new(280, 4), new(328, 4), new(346, 36), new(334, 66), new(306, 78),
                new(284, 72), new(296, 48), new(288, 22)
            ];
            n.DrawColoredPolygon(axe, steelDark);
            n.DrawPolyline([.. axe, axe[0]], ink, 2.8f, true);
            n.DrawPolyline([new(328, 8), new(344, 36), new(332, 64), new(306, 76)], edge, 2.8f, true);
            Vector2[] fluke = [new(284, -4), new(294, -4), new(274, -36), new(266, -18)];
            n.DrawColoredPolygon(fluke, steelDark);
            n.DrawPolyline([.. fluke, fluke[0]], ink, 2.4f, true);
            // riveted clockwork brass gear collar
            n.DrawCircle(new Vector2(304, 0), 17, ink);
            n.DrawCircle(new Vector2(304, 0), 14, brassDark);
            for (int i = 0; i < 8; i++)
            {
                float a = i * Mathf.Tau / 8f;
                n.DrawLine(new Vector2(304, 0) + Vector2.FromAngle(a) * 10, new Vector2(304, 0) + Vector2.FromAngle(a) * 19, brass, 4.2f);
            }
            n.DrawCircle(new Vector2(304, 0), 8, steelDark);
            n.DrawCircle(new Vector2(304, 0), 4, brass);
            // long diamond spearhead reaching exactly (423, 0)
            Vector2[] tip = [new(314, -10), new(356, -13), new(423, 0), new(356, 13), new(314, 10)];
            n.DrawColoredPolygon(tip, steel);
            n.DrawColoredPolygon([new(314, 0), new(356, 13), new(423, 0)], steelDark);
            n.DrawPolyline([.. tip, tip[0]], ink, 2.6f, true);
            n.DrawLine(new Vector2(316, -2), new Vector2(418, -1), edge, 2.2f, true);
        };
        return n;
    }

    public void SetWeapon(WeaponKind kind)
    {
        bool h = kind == WeaponKind.Halberd;
        sabre.Visible = !h;
        halberd.Visible = h;
        Weapon = h ? halberd : sabre;
    }

    private static double CapeHold(Vector2d p)
    {
        double top = p.x < -20 ? -35 - (p.x + 20) * 0.75 : -35 + (p.x + 20) * 0.52, deep = p.y - top;
        return deep < 26 ? 1 : Math.Max(0.02, 0.26 * (1 - (deep - 26) / 60));
    }

    protected override void Rest(double[] p, in Body body, float blade, float length)
    {
        var goal = Flat(new Vector2d(p.Of(Part.OffX), p.Of(Part.OffY)));
        Arm("far", "arm_far", Flat(body.Far), goal, goal.Y < Flat(body.Far).Y - 20 ? -0.5f : -0.1f, 1);
        var j = Parts["arm_far"].Joints;
        palm = Bones["far_hand"].At + (j[3] - j[2]).Rotated(Bones["far_hand"].Turn);
        lantern.Position = palm;
        lantern.Rotation = swing;
        Glass = palm + new Vector2(0, LanternDrop).Rotated(swing);
    }

    public override void KickCloth(float impulse) => gust = Mathf.Clamp(gust + impulse, -1200, 1200);

    public override void Swing(float speed)
    {
        const float dt = 1 / 60f;
        time += dt;
        // a pendulum: it stays behind when the hand goes
        float pull = Mathf.Clamp((palm.X - lastPalm.X) / dt + speed * PerMetre, -2200, 2200);
        lastPalm = palm;
        float force = pull - lastPull;
        lastPull = pull;
        swingSpeed += (-62 * Mathf.Sin(swing) - 3.0f * swingSpeed) * dt + force * 0.0032f;
        swingSpeed = Mathf.Clamp(swingSpeed, -9, 9);
        swing = Mathf.Clamp(swing + swingSpeed * dt, -1.3f, 1.3f);

        var wind = new Vector2d(-speed * PerMetre + gust + 34 * Math.Sin(time * 1.3) + 20 * Math.Sin(time * 2.9 + 1), 10 * Math.Sin(time * 2.1));
        gust *= 0.86f;
        cape.Cloth.Pass(On("chest", new Vector2(-6, -182)), wind, -2);
        cloak.Cloth.Pass(On("chest", new Vector2(-40, -172)), wind, -2);
        skirt.Cloth.Pass(OverKnees(new Vector2(-2, -22), 90, 16, 96, 0.42f), wind, -2);
        foreach (var c in new[] { cape, cloak, skirt }) c.QueueRedraw();
    }

    private float lastPull;
}

/// <summary>The armoured guard with the long sword.</summary>
public sealed partial class GuardFigure : ClashFigure
{
    protected override Build Build => Build.Guard;
    protected override string Sheet => "armour";
    protected override Vector2 NearLeg => new(-12, 2);
    protected override Vector2 FarLeg => new(14, 0);

    private ClothView skirt = null!;
    private float time, gust;
    /// <summary>The slit of the helmet.</summary>
    public Vector2 Eyes { get; private set; }

    public override void _Ready()
    {
        Read();
        Skin("leg", FarLeg, 30, FarTint, "far_thigh", "far_shin", "far_foot");
        Skin("arm_far", Flat(Build.Far), 24, FarTint, "far_arm", "far_fore", "far_hand");
        Skin("leg", NearLeg, 30, Colors.White, "near_thigh", "near_shin", "near_foot");
        skirt = Hang("skirt", 60, p => p.y < 14 ? 1 : 0.10 - 0.0006 * p.y);
        Skin("torso", Vector2.Zero, 60, Colors.White, "hips", "chest");
        Skin("head", Flat(Build.Neck), 40, Colors.White, "neck", "head");
        Weapon = Stiff("sword");
        Grip("arm_far", Flat(Build.Far), 24, FarTint, 0.55f, 0.95f, "far_arm", "far_fore", "far_hand");
        Skin("arm_near", Flat(Build.Near), 24, Colors.White, "near_arm", "near_fore", "near_hand");
        flat = GetChildren().OfType<CanvasItem>().ToArray();
        FillOut();
    }

    protected override void Rest(double[] p, in Body body, float blade, float length)
    {
        // the second hand on the end of the grip, as long as the arm reaches it
        var grip = Hand - Vector2.FromAngle(blade) * (25 * length);
        var shoulder = Flat(body.Far);
        float arm = Px(Build.FarArm) * 0.97f, far = shoulder.DistanceTo(grip);
        var free = shoulder + new Vector2(0.34f, 0.26f) * PerMetre;
        var goal = far < arm ? grip : grip.Lerp(free, Mathf.Clamp((far - arm) / (0.10f * PerMetre), 0, 1));
        Arm("far", "arm_far", shoulder, goal, Fist(blade, length), 1);
        Eyes = Bones["head"].Moved(Bones["head"].Rest + new Vector2(17, -8));
    }

    public override void KickCloth(float impulse) => gust = Mathf.Clamp(gust + impulse, -900, 900);

    public override void Swing(float speed)
    {
        time += 1 / 60f;
        var wind = new Vector2d(-speed * PerMetre + gust + 16 * Math.Sin(time * 1.1), 0);
        gust *= 0.85f;
        skirt.Cloth.Pass(OverKnees(new Vector2(-2, -2), 50, 6, 60, 0.45f), wind, -2);
        skirt.QueueRedraw();
    }
}
