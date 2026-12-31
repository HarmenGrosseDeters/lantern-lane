using Godot;

namespace LanternLane.Vigil.Godot.Side2D.Clash;

/// <summary>The same guard with depth (GuardSolid): the flat figure still finds where every bone is, and the round pieces follow it.</summary>
public sealed partial class GuardFigure
{
    private CanvasItem[] flat = [];
    private readonly List<Action> follow = new();
    private bool round = true;
    private float twist;
    /// <summary>How far the body stands before the middle, so that it lies over the cloth that hangs from its belt.</summary>
    private const float Forward = 30;

    public GuardSolid Solid { get; private set; } = null!;

    /// <summary>With depth, or the flat painting on bones.</summary>
    public bool Round
    {
        get => round;
        set
        {
            round = value;
            foreach (var f in flat) f.Visible = !value;
            Solid?.Run(value);
        }
    }

    private void FillOut()
    {
        AddChild(Solid = new GuardSolid());
        Solid.Begin((Texture2D)((Polygon2D)Weapon).Texture);
        var far = FarTint;

        // legs: hip, knee, ankle, toe. Behind each other in depth
        foreach (var (side, z, tint, rest) in new[] { ("far", -28f, far, FarLeg), ("near", 4f, Colors.White, NearLeg) })
            Limb("leg", rest, [$"{side}_thigh", $"{side}_shin", $"{side}_foot"], [() => z * 0.8f, () => z, () => z * 1.1f, () => z * 1.1f], 17, tint);

        // arms: the shoulders stand wide apart, the elbows go out, both fists meet at the grip
        Limb("arm_far", Flat(Build.Far), ["far_arm", "far_fore", "far_hand"], [() => -34 - 12 * twist, () => -20, () => 46, () => 50], 18, far);
        Limb("arm_near", Flat(Build.Near), ["near_arm", "near_fore", "near_hand"], [() => 50 + 14 * twist, () => 72, () => 62, () => 60], 19, Colors.White);

        // the body turns with its shoulders
        var torso = Parts["torso"];
        foreach (var (bone, keep, turns) in new (string, Func<Vector2, bool>, float)[]
                 { ("hips", p => p.Y > -46, 0.15f), ("chest", p => p.Y < -32, 0.42f) })
        {
            int piece = Solid.Part(torso.Outline, torso.Zero, 40, 0.7f, Colors.White, keep);
            follow.Add(() => Solid.Set(piece, (p, o) => Turned(Bones[bone], p, o, turns * twist)));
        }
        var head = Parts["head"];
        int helmet = Solid.Part(head.Outline, head.Zero, 23, 1, Colors.White);
        var neck = Flat(Build.Neck);
        follow.Add(() => Solid.Set(helmet, (p, o) =>
        {
            var b = Bones["head"];
            var local = p - (b.Rest - neck);
            float c = Mathf.Cos(0.3f * twist), s = Mathf.Sin(0.3f * twist);
            var at = b.At + new Vector2(local.X * c + o * s, local.Y).Rotated(b.Turn);
            return new Vector3(at.X, at.Y, o * c - local.X * s + Forward + 8);
        }));

        // the sword keeps its place in the fists; where it looks shorter, its point comes towards the viewer or goes away
        var sword = Parts["sword"];
        int blade = Solid.Part(sword.Outline, sword.Zero, 7, 0.6f, Colors.White);
        follow.Add(() => Solid.Set(blade, (p, o) =>
        {
            var at = Weapon.Transform * p;
            float long_ = Mathf.Min(1, Mathf.Abs(Weapon.Scale.X)), deep = Mathf.Sqrt(1 - long_ * long_);
            return new Vector3(at.X, at.Y, 52 + o + deep * p.X * (Weapon.Scale.X < 0 ? -0.8f : 0.8f));
        }));

        int cloth = Solid.Hanging(skirt.Cloth, Parts["skirt"].Zero, Colors.White);
        follow.Add(() => Solid.Hang(cloth, skirt.Cloth, 27, 10));

        Round = round;
    }

    /// <summary>A part of the torso, turned about the upright line through its middle.</summary>
    private static Vector3 Turned(Joint b, Vector2 p, float outward, float by)
    {
        var local = p - b.Rest;
        float c = Mathf.Cos(by), s = Mathf.Sin(by);
        var at = b.At + new Vector2(local.X * c + outward * s, local.Y).Rotated(b.Turn);
        return new Vector3(at.X, at.Y, Forward + outward * c - local.X * s);
    }

    /// <summary>A painted arm or leg cut at its joints into three pieces that stay as they are painted. They reach a little into each other.</summary>
    private void Limb(string name, Vector2 at, string[] bones, Func<float>[] depth, float thick, Color tint)
    {
        var part = Parts[name];
        var j = part.Joints;
        for (int i = 0; i < 3; i++)
        {
            int k = i;
            int piece = Solid.Part(part.Outline, part.Zero, thick, 1, tint, p => Of(p, k));
            follow.Add(() =>
            {
                var b = Bones[bones[k]];
                var way = j[k + 1] - j[k];
                float from = depth[k](), to = depth[k + 1]();
                Solid.Set(piece, (p, o) =>
                {
                    var q = b.At + (p - j[k]).Rotated(b.Turn);
                    float along = Mathf.Clamp((p - j[k]).Dot(way) / way.LengthSquared(), -0.2f, 1.2f);
                    return new Vector3(q.X, q.Y, Mathf.Lerp(from, to, along) + o);
                });
            });
        }

        // which of the three a painted spot belongs to: cut across each middle joint, halfway between the two bones
        bool Of(Vector2 p, int piece)
        {
            const float Over = 9;
            float Beyond(int joint) => (p - j[joint]).Dot(((j[joint] - j[joint - 1]).Normalized() + (j[joint + 1] - j[joint]).Normalized()).Normalized());
            return (piece == 0 || Beyond(piece) > -Over) && (piece == 2 || Beyond(piece + 1) < Over);
        }
    }

    protected override void Posed(double[] p)
    {
        if (!round || follow.Count == 0) return;
        twist = Mathf.Clamp((float)p[(int)LanternLane.Vigil.Core.Clash.Part.Twist], -1, 1);
        foreach (var f in follow) f();
    }
}
