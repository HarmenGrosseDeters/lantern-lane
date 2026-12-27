using g3;
using Godot;
using LanternLane.Vigil.Core.Bend;

namespace LanternLane.Vigil.Godot.Side2D.Bend;

/// <summary>
/// The night watch as a painting that bends: every part is covered with triangles by geometry3Sharp and hangs on the bones of a Skeleton2D.
/// Lengths are pixels of the painting, y runs down, and (0, 0) is the ground below the hips. The figure looks to the right.
/// </summary>
public sealed partial class BendWatch : Puppet
{
    public override float PerMetre => (float)Cloth.PerMetre;
    private static readonly Color Far = new(0.64f, 0.64f, 0.70f);
    private const float Hips = -248, LanternDrop = 82;

    /// <summary>One bone, and where the pose has put it. Turn is counted from the painting, not from the bone before.</summary>
    private sealed class Joint
    {
        public required Bone2D Node;
        public Joint? Before;
        public Vector2 Rest, At;
        public float Turn;
        public Vector2 Moved(Vector2 rest) => At + (rest - Rest).Rotated(Turn);
    }

    private sealed record Part(Vector2 Zero, Vector2[] Joints, Vector2d[] Outline);

    private readonly Dictionary<string, Joint> bones = new();
    private readonly Dictionary<string, Part> parts = new();
    private readonly List<Polygon2D> skins = new();
    private Skeleton2D skeleton = null!;
    private Texture2D sheet = null!;
    private Polygon2D staff = null!, lantern = null!;
    private ClothView cape = null!, cloak = null!, skirt = null!;
    private MeshLines lines = null!;

    private readonly Gait gait = new();
    private float time, stride, lift, lean, belly, nod, staffTurn = -1.42f, swing, swingSpeed, hipX, hipY = Hips, lunge, strikeTime = 99, frontKnee, backKnee;
    private Vector2 hand = new(-78, -262), front = new(60, -250);
    private bool bare;
    private int farBend = -1;

    /// <summary>The middle of the glass, in pixels of the painting.</summary>
    public Vector2 Glass { get; private set; }
    private (Vector2 Hand, float Turn) staffBefore;
    /// <summary>A place on the staff, so many pixels from the hand, between the last picture (0) and this one (1).</summary>
    public Vector2 OnStaff(float along, float part = 1) =>
        staffBefore.Hand.Lerp(hand, part) + new Vector2(along, 0).Rotated(Mathf.LerpAngle(staffBefore.Turn, staffTurn, part));
    public bool Striking => strikeTime < StrikeEnd;
    /// <summary>The blow itself, while the staff comes down.</summary>
    public bool Falling => strikeTime is > 0.17f and < 0.27f;
    public IEnumerable<ClothView> Cloths => [cloak, cape];
    public int CornerCount => skins.Sum(s => s.Polygon.Length) + cape.Cloth.At.Count + cloak.Cloth.At.Count + skirt.Cloth.At.Count;

    /// <summary>Shows the triangles and the bones.</summary>
    public bool Bare
    {
        get => bare;
        set { bare = value; foreach (var c in new[] { cape, cloak, skirt }) c.Bare = value; lines.Visible = value; }
    }

    public override void _Ready()
    {
        sheet = PuppetArt.Smooth("res://Side2D/Bend/Art/watch_bend.png");
        foreach (var (key, value) in ResourceLoader.Load<Json>("res://Side2D/Bend/Art/watch_bend.json").Data.AsGodotDictionary())
        {
            var d = value.AsGodotDictionary();
            var rect = d["rect"].AsFloat32Array();
            var pivot = d["pivot"].AsFloat32Array();
            Vector2[] Points(string name) => d[name].AsGodotArray().Select(p => p.AsFloat32Array()).Select(p => new Vector2(p[0], p[1])).ToArray();
            parts[key.AsString()] = new Part(new Vector2(rect[0] + pivot[0], rect[1] + pivot[1]), Points("joints"), Points("outline").Select(p => new Vector2d(p.X, p.Y)).ToArray());
        }

        // the bones, at rest where the parts were painted, counted from the hips
        AddChild(skeleton = new Skeleton2D());
        Bone("hips", null, Vector2.Zero);
        Bone("chest", "hips", new Vector2(0, -74));
        Bone("neck", "chest", new Vector2(4, -176));
        Chain("head", "neck", new Vector2(4, -176), "neck", "head");
        Chain("arm_near", "chest", new Vector2(-52, -140), "near_arm", "near_fore", "near_hand");
        Chain("arm_far", "chest", new Vector2(44, -146), "far_arm", "far_fore", "far_hand");
        Chain("leg", "hips", new Vector2(-8, 4), "near_thigh", "near_shin", "near_foot");
        Chain("leg", "hips", new Vector2(12, 2), "far_thigh", "far_shin", "far_foot");
        foreach (var b in bones.Values) b.Node.Rest = b.Node.Transform;

        // from the back to the front
        Skin("leg", new Vector2(12, 2), 60, Far, "far_thigh", "far_shin", "far_foot");
        Skin("arm_far", new Vector2(44, -146), 40, Far, "far_arm", "far_fore", "far_hand");
        lantern = Stiff("lantern");
        Skin("leg", new Vector2(-8, 4), 60, Colors.White, "near_thigh", "near_shin", "near_foot");
        skirt = Hang("skirt", 110, p => p.y < 20 ? 1 : 0.10 - 0.0006 * p.y);
        Skin("torso", Vector2.Zero, 120, Colors.White, "hips", "chest");
        cloak = Hang("cloak", 170, CloakHold);
        staff = Stiff("staff");
        Skin("arm_near", new Vector2(-52, -140), 40, Colors.White, "near_arm", "near_fore", "near_hand");
        cape = Hang("cape", 70, CapeHold);
        Skin("head", new Vector2(4, -176), 70, Colors.White, "neck", "head");
        AddChild(lines = new MeshLines { Of = this, Visible = false });
    }

    private void Bone(string name, string? before, Vector2 rest)
    {
        if (bones.ContainsKey(name)) return;
        var b = before is null ? null : bones[before];
        var node = new Bone2D { Name = name, Position = rest - (b?.Rest ?? Vector2.Zero) };
        // the length is only for the editor; without it Godot complains about the last bone of a chain
        node.SetAutocalculateLengthAndAngle(false);
        node.SetLength(20);
        ((Node)(b?.Node ?? (Node)skeleton)).AddChild(node);
        bones[name] = new Joint { Node = node, Before = b, Rest = rest, At = rest };
    }

    private void Chain(string part, string before, Vector2 at, params string[] names)
    {
        for (int i = 0; i < names.Length; i++) { Bone(names[i], before, at + parts[part].Joints[i]); before = names[i]; }
    }

    private static Vector2 V(Vector2d p) => new((float)p.x, (float)p.y);

    /// <summary>A part that bends: its triangles, and how much each bone pulls each corner.</summary>
    private void Skin(string name, Vector2 at, double largest, Color tint, params string[] pull)
    {
        var part = parts[name];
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
        for (int b = 0; b < pull.Length; b++) skin.AddBone(skeleton.GetPathTo(bones[pull[b]].Node), pulls[b].Select(w => (float)w).ToArray());
        skins.Add(skin);
        skin.SetMeta("bones", pull);
    }

    private Polygon2D Stiff(string name)
    {
        var part = parts[name];
        var p = new Polygon2D { Texture = sheet, Polygon = part.Outline.Select(V).ToArray(), UV = part.Outline.Select(o => V(o) + part.Zero).ToArray() };
        AddChild(p);
        return p;
    }

    private ClothView Hang(string name, double largest, Func<Vector2d, double> hold)
    {
        var view = new ClothView(new Cloth(FlatMesh.Cover(parts[name].Outline, largest), hold), sheet, parts[name].Zero);
        AddChild(view);
        return view;
    }

    /// <summary>A cloak without a cut.</summary>
    public void Mend()
    {
        ClothView Again(ClothView old, ClothView fresh)
        {
            MoveChild(fresh, old.GetIndex());
            old.QueueFree();
            return fresh;
        }
        cloak = Again(cloak, Hang("cloak", 170, CloakHold));
        cape = Again(cape, Hang("cape", 70, CapeHold));
        Bare = bare;
        for (int i = 0; i < 30; i++) MoveCloth(0);
    }

    private static double CloakHold(Vector2d p) => p.y < 14 ? 1 : 0.055 - 0.034 * Math.Clamp(p.y / 310, 0, 1);

    /// <summary>Sewn along the shoulders, which are higher at the neck than in front.</summary>
    private static double CapeHold(Vector2d p)
    {
        double top = p.x < -20 ? -35 - (p.x + 20) * 0.75 : -35 + (p.x + 20) * 0.52, deep = p.y - top;
        return deep < 26 ? 1 : Math.Max(0.012, 0.24 * (1 - (deep - 26) / 60));
    }

    // ------------------------------------------------------------------ movements

    public const float StrikeEnd = 0.74f;
    public void Strike() { if (strikeTime > 0.50f) strikeTime = 0; }

    /// <summary>A pose of the blow: when, the hand from the shoulder down, the staff, lean of hips and chest, the head, and how far the weight is in front.</summary>
    private readonly record struct Key(float When, Vector2 Hand, float Staff, float Lean, float Belly, float Nod, float Weight, float Down, float Lunge);

    private static readonly Key[] Blow =
    [
        new(0.00f, new(-78, -262), -1.42f, 0.03f, 0.03f, 0.00f, 0, 0, 0),
        new(0.13f, new(-84, -404), -2.45f, -0.10f, -0.16f, 0.10f, -20, 8, 0),       // back and up, the weight on the back foot
        new(0.18f, new(-80, -412), -2.66f, -0.12f, -0.20f, 0.14f, -22, 10, 0.3f),   // a moment longer than expected
        new(0.245f, new(52, -312), 0.10f, 0.16f, 0.26f, -0.10f, 44, 30, 1),         // down, much faster than up
        new(0.31f, new(58, -270), 0.42f, 0.22f, 0.34f, -0.06f, 52, 38, 1),          // it goes on a little
        new(0.44f, new(48, -282), 0.30f, 0.18f, 0.26f, -0.04f, 46, 32, 1),
        new(StrikeEnd, new(-78, -262), -1.42f, 0.03f, 0.03f, 0.00f, 0, 0, 0)
    ];

    private static Key At(float t)
    {
        int i = 0;
        while (i < Blow.Length - 2 && t > Blow[i + 1].When) i++;
        var (a, b) = (Blow[i], Blow[i + 1]);
        float k = Mathf.Clamp((t - a.When) / (b.When - a.When), 0, 1);
        k = i == 2 ? k * k * (2 - k) : k * k * (3 - 2 * k);     // the blow starts slowly and ends at full speed
        float L(float x, float y) => Mathf.Lerp(x, y, k);
        return new Key(t, a.Hand.Lerp(b.Hand, k), L(a.Staff, b.Staff), L(a.Lean, b.Lean), L(a.Belly, b.Belly), L(a.Nod, b.Nod), L(a.Weight, b.Weight), L(a.Down, b.Down), L(a.Lunge, b.Lunge));
    }

    /// <param name="forward">Metres for one second, in the direction the figure looks.</param>
    public void Pose(float forward, bool lifts, float dt)
    {
        time += dt;
        strikeTime += dt;
        staffBefore = (hand, staffTurn);
        float speed = Mathf.Max(0, forward) * PerMetre;
        gait.Pass(speed, dt);
        stride = Ease(stride, Mathf.Clamp(forward / 0.8f, 0, 1), 11, dt);
        lift = Mathf.MoveToward(lift, lifts ? 1 : 0, dt * (lifts ? 3.0f : 2.4f));
        float up = lift * lift * (3 - 2 * lift), round = (float)gait.Phase * Mathf.Tau;
        // lowest just after a heel has come down, highest over the standing leg
        float bob = -7 * Mathf.Cos(round * 2 - 0.9f) * stride, breath = Mathf.Sin(time * 1.7f) * (1 - stride);

        var k = Striking ? At(strikeTime) : Blow[0];
        float hit = Striking ? Mathf.Clamp(Mathf.Min(strikeTime / 0.06f, (StrikeEnd - strikeTime) / 0.16f), 0, 1) : 0;
        float goalLean = 0.03f + 0.07f * stride - 0.05f * up, goalBelly = 0.02f + 0.03f * stride + 0.012f * breath - 0.09f * up + 0.025f * Mathf.Sin(round * 2) * stride;
        lean = Mathf.Lerp(Ease(lean, goalLean, 9, dt), k.Lean, hit);
        belly = Mathf.Lerp(Ease(belly, goalBelly, 9, dt), k.Belly, hit);
        nod = Mathf.Lerp(Ease(nod, -0.10f * up - 0.03f * Mathf.Sin(round * 2 - 0.6f) * stride, 8, dt), k.Nod, hit);
        lunge = hit > 0 ? k.Lunge : Ease(lunge, 0, 12, dt);
        hipX = Mathf.Lerp(Ease(hipX, 0, 12, dt), k.Weight, hit);
        hipY = Mathf.Lerp(Ease(hipY, Hips + 8 * stride + 1.5f * breath, 14, dt), Hips + k.Down, hit);

        Turn("hips", lean, new Vector2(hipX, hipY + bob));
        Turn("chest", lean + belly + 0.03f * Mathf.Sin(round) * stride);
        Turn("neck", (lean + belly) * 0.55f + nod * 0.5f);
        Turn("head", (lean + belly) * 0.25f + nod);
        frontKnee = Leg("far", 0.5, 46 + 62 * lunge);
        backKnee = Leg("near", 0, -44 - 14 * lunge);

        // the staff goes along like a walking stick: against the near leg, and its end stays on the ground for a while
        var walkHand = new Vector2(-70 + 26 * Mathf.Sin(round + 0.5f) * stride + hipX, -262 + bob * 0.6f - 7 * Mathf.Max(0, Mathf.Cos(round + 0.5f)) * stride + breath);
        float walkStaff = -1.44f - 0.12f * Mathf.Sin(round + 0.9f) * stride;
        hand = Ease(hand, walkHand, 18, dt).Lerp(k.Hand, hit);
        staffTurn = Mathf.LerpAngle(Mathf.LerpAngle(staffTurn, walkStaff, 1 - Mathf.Exp(-18 * dt)), k.Staff, hit);
        Arm("near", "arm_near", hand, (staffTurn + 0.35f) * 0.62f, 1);

        // low beside the hip, or high in front of the face
        var low = new Vector2(98 + 16 * Mathf.Sin(round + 0.4f) * stride + hipX + 26 * lunge, -262 + bob * 0.5f + 1.5f * breath);
        var high = new Vector2(128 + hipX * 0.6f, -438 + bob * 0.7f + 2 * breath);
        var past = new Vector2(300, -350);      // in a bow, with the arm stretched out on the way
        front = Ease(front, low.Lerp(past, up).Lerp(past.Lerp(high, up), up), 20, dt);
        // down the elbow is behind, up it is below. It may only change sides while the arm is straight, or it would jump.
        var arm = parts["arm_far"].Joints;
        float handTurn = -0.10f - 0.25f * up;
        var shoulder = bones["far_arm"].Before!.Moved(bones["far_arm"].Rest);
        if ((front - (arm[3] - arm[2]).Rotated(handTurn) - shoulder).Length() > 0.985f * (arm[1].Length() + (arm[2] - arm[1]).Length())) farBend = up > 0.5f ? 1 : -1;
        Arm("far", "arm_far", front, handTurn, farBend);

        // the lantern is a pendulum below the hand
        var from = Palm("far", "arm_far");
        float pull = Mathf.Clamp((from.X - lastHand.X) / Mathf.Max(dt, 1e-3f), -900, 900);
        lastHand = from;
        swingSpeed += (-46 * swing - 3.4f * swingSpeed + (pull - lastPull) * 0.16f) * dt * (dt > 0 ? 1 : 0);
        swingSpeed += 1.3f * Mathf.Sin(round * 2) * stride * dt * 8;
        lastPull = pull;
        swing = Mathf.Clamp(swing + swingSpeed * dt, -0.9f, 0.9f);
        lantern.Position = from;
        lantern.Rotation = swing + 0.04f * stride;
        Glass = from + new Vector2(0, LanternDrop).Rotated(lantern.Rotation);
        staff.Position = Palm("near", "arm_near");
        staff.Rotation = staffTurn;
        lines.QueueRedraw();
    }

    private Vector2 lastHand;
    private float lastPull;

    /// <summary>One sixtieth of a second for the cloths. The bones must be in place.</summary>
    public void MoveCloth(float forward)
    {
        var (chest, hips) = (bones["chest"], bones["hips"]);
        var wind = new Vector2d(-forward * PerMetre + 34 * Math.Sin(time * 1.3) + 20 * Math.Sin(time * 2.9 + 1), 10 * Math.Sin(time * 2.1));
        Func<Vector2d, Vector2d> On(Joint b, Vector2 rest) => p => { var q = b.Moved(rest + V(p)); return new Vector2d(q.X, q.Y); };
        cape.Cloth.Pass(On(chest, new Vector2(-6, -182)), wind, -2);
        cloak.Cloth.Pass(On(chest, new Vector2(-40, -172)), wind, -2);
        // a knee that comes forward takes the front of the skirt along, the other one the back
        skirt.Cloth.Pass(p =>
        {
            double side = Math.Clamp(0.5 + p.x / 90, 0, 1), deep = Math.Clamp((p.y - 16) / 80, 0, 1);
            float turn = (float)((frontKnee * side + backKnee * (1 - side)) * deep * 0.42);
            var q = hips.Moved(new Vector2(-2, -22) + V(p).Rotated(turn));
            return new Vector2d(q.X, q.Y);
        }, wind, -2);
        foreach (var c in new[] { cape, cloak, skirt }) c.QueueRedraw();
    }

    private void Turn(string name, float turn, Vector2? at = null)
    {
        var b = bones[name];
        b.Turn = turn;
        b.At = at ?? b.Before!.Moved(b.Rest);
        b.Node.Rotation = turn - (b.Before?.Turn ?? 0);
        if (at is not null) b.Node.Position = b.At;
    }

    /// <summary>Two bones from the root of a chain to a goal. Returns how far the first one turned.</summary>
    private float Bent(string first, string second, Vector2 goal, Vector2 upper, Vector2 lower, int bend)
    {
        var start = bones[first].Before!.Moved(bones[first].Rest);
        float l1 = upper.Length(), l2 = lower.Length();
        var d = goal - start;
        float far = Mathf.Clamp(d.Length(), Mathf.Abs(l1 - l2) + 1, l1 + l2 - 0.5f);
        float corner = Mathf.Acos(Mathf.Clamp((l1 * l1 + far * far - l2 * l2) / (2 * l1 * far), -1, 1)), up = d.Angle() + bend * corner;
        var joint = start + Vector2.FromAngle(up) * l1;
        float turn = Mathf.AngleDifference(upper.Angle(), up);
        Turn(first, turn);
        Turn(second, Mathf.AngleDifference(lower.Angle(), (start + d.Normalized() * far - joint).Angle()));
        return turn;
    }

    private float Leg(string side, double offset, float stand)
    {
        var j = parts["leg"].Joints;
        var foot = gait.At(offset);
        var walking = V(foot.Ankle) + new Vector2(hipX, 0);
        // whoever stands lifts no foot; whoever lunges puts one in front
        var goal = new Vector2(stand - 6, -(float)Gait.Ankle).Lerp(walking, stride);
        float turn = Bent($"{side}_thigh", $"{side}_shin", goal, j[1], j[2] - j[1], -1);
        Turn($"{side}_foot", (float)foot.Turn * stride);
        return turn;
    }

    private void Arm(string side, string part, Vector2 palm, float turn, int bend)
    {
        var j = parts[part].Joints;
        Bent($"{side}_arm", $"{side}_fore", palm - (j[3] - j[2]).Rotated(turn), j[1], j[2] - j[1], bend);
        Turn($"{side}_hand", turn);
    }

    private Vector2 Palm(string side, string part)
    {
        var b = bones[$"{side}_hand"];
        return b.At + (parts[part].Joints[3] - parts[part].Joints[2]).Rotated(b.Turn);
    }

    /// <summary>The bones and triangles, for whoever wants to see how it is made.</summary>
    private sealed partial class MeshLines : Node2D
    {
        public required BendWatch Of { get; init; }

        public override void _Draw()
        {
            foreach (var skin in Of.skins)
            {
                // the same sum that the graphics card makes
                var names = skin.GetMeta("bones").AsStringArray();
                var weights = Enumerable.Range(0, names.Length).Select(skin.GetBoneWeights).ToArray();
                var rest = skin.Polygon;
                var now = new Vector2[rest.Length];
                for (int b = 0; b < names.Length; b++)
                    for (int i = 0; i < rest.Length; i++) now[i] += Of.bones[names[b]].Moved(rest[i]) * weights[b][i];
                foreach (var t in skin.Polygons)
                {
                    var c = t.AsInt32Array();
                    DrawPolyline([now[c[0]], now[c[1]], now[c[2]], now[c[0]]], new Color(0.75f, 1, 0.6f, 0.5f), 0.8f, true);
                }
            }
            foreach (var b in Of.bones.Values)
            {
                if (b.Before is not null) DrawLine(b.Before.At, b.At, new Color(1, 0.75f, 0.2f), 3.5f, true);
                DrawCircle(b.At, 5, new Color(1, 0.9f, 0.5f));
            }
        }
    }
}
