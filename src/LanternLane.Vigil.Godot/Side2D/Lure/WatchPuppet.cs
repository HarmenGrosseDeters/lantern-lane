using Godot;
using LanternLane.Vigil.Core.Lure;

namespace LanternLane.Vigil.Godot.Side2D.Lure;

/// <summary>What the night watch is doing, so that the figure can be shown without the game it was made for.</summary>
public readonly record struct WatchActs(int Side, double StrikeLeft, bool Carried, bool Open, bool Hurt = false, bool Step = false, bool Pushes = false, bool Rings = false);

/// <summary>The hunter as a night watch: a hood, a short cape of loden, a plain staff and a large lantern.</summary>
public sealed partial class WatchPuppet : Puppet
{
    public override float PerMetre => 292;
    private static readonly Color Far = new(0.64f, 0.64f, 0.70f);
    private const float LanternDrop = 82;

    private float walk, hip = -232, lean, staffTurn = -1.42f, cape, skirt, swing, time, stride, duck;
    private Vector2 hand = new(-60, -260), front = new(60, -300);
    private bool carried = true;

    /// <summary>The middle of the glass, in pixels of the painting.</summary>
    public Vector2 Glass { get; private set; }

    public override void _Ready() => Art = new PuppetArt("watch");

    public void Pose(LureGame g, float speed, float dt) =>
        Pose(new WatchActs(g.Side, g.StrikeLeft, g.Carried, g.Open, g.Staggered > 0, g.StepLeft > 0, g.Held is not null, g.Use == LureUse.Ring), speed, dt);

    public void Pose(in WatchActs g, float speed, float dt)
    {
        time += dt;
        float forward = speed * g.Side;
        bool hurt = g.Hurt, step = g.Step;
        stride = Ease(stride, hurt || step ? 0 : Mathf.Clamp(Mathf.Abs(forward) / 3.0f, 0, 1), 12, dt);
        duck = Ease(duck, step ? 1 : 0, 24, dt);
        walk += Mathf.Clamp(forward, -4, 4) * dt * 3.0f;
        hip = Ease(hip, -234 + 34 * duck + 5 * Mathf.Abs(Mathf.Sin(walk)) * stride + 2 * Mathf.Sin(time * 1.9f), 20, dt);
        float goalLean = hurt ? -0.38f : 0.06f + 0.05f * Mathf.Clamp(forward / 3, -1, 1) + 0.34f * duck * Mathf.Sign(forward == 0 ? 1 : forward);
        if (g.Pushes) goalLean = 0.16f;

        // the staff goes along like a walking stick, and comes down from above when it strikes
        float goalTurn = -1.46f + 0.05f * Mathf.Sin(walk * 1.0f) * stride;
        var rest = new Vector2(-92 + 16 * Mathf.Sin(walk) * stride, hip - 42);
        float fast = 16;
        if (g.StrikeLeft > 0)
        {
            float t = 1 - (float)(g.StrikeLeft / LureGame.StrikeTime), hit = (float)(LureGame.StrikeHit / LureGame.StrikeTime);
            float down = Mathf.Clamp((t - hit * 0.45f) / (hit * 0.75f), 0, 1);
            goalTurn = Mathf.Lerp(-2.5f, 0.16f, down * down * (3 - 2 * down));
            rest = new Vector2(Mathf.Lerp(-70, 40, down), -Mathf.Lerp(420, 330, down));
            goalLean = Mathf.Lerp(-0.12f, 0.34f, down);
            fast = 45;
        }
        staffTurn = Mathf.LerpAngle(staffTurn, goalTurn, 1 - Mathf.Exp(-fast * dt));
        hand = Ease(hand, rest, fast, dt);
        lean = Ease(lean, goalLean, 14, dt);

        carried = g.Carried;
        // open it is held up in front, closed it hangs low
        var goalFront = !carried ? g.Pushes ? new Vector2(112, -330) : g.Rings ? new Vector2(70, -400) : new Vector2(46, hip - 26)
            : new Vector2(0.42f * PerMetre, g.Open ? -(float)LureGame.CarryHeight * PerMetre - LanternDrop : -(float)LureGame.CarryHeight * PerMetre + 24);
        if (carried && g.Pushes) goalFront = new Vector2(112, -310);
        front = Ease(front, goalFront + new Vector2(0, 4 * Mathf.Sin(walk * 2) * stride), 15, dt);
        swing = Ease(swing, Mathf.Clamp(-forward * 0.05f, -0.4f, 0.4f) + 0.07f * Mathf.Sin(walk * 2) * stride + 0.02f * Mathf.Sin(time * 1.6f), 7, dt);
        Glass = front + Turned(new Vector2(0, LanternDrop), swing);
        cape = Ease(cape, Mathf.Clamp(-forward * 0.020f, -0.12f, 0.12f) + 0.015f * Mathf.Sin(time * 2.4f), 8, dt);
        skirt = Ease(skirt, Mathf.Clamp(forward * 0.035f, -0.2f, 0.25f) + 0.05f * Mathf.Sin(walk * 2) * stride, 8, dt);
        QueueRedraw();
    }

    private Vector2 Foot(float phase, float rest)
    {
        var stand = new Vector2(rest, -14);
        var go = new Vector2(6 + 84 * Mathf.Cos(phase), -14 - 38 * Mathf.Max(0, -Mathf.Sin(phase)));
        var low = new Vector2(rest * 1.9f, -14);
        return stand.Lerp(go, stride).Lerp(low, duck);
    }

    public override void _Draw()
    {
        var waist = new Vector2(0, hip);
        Vector2 On(float x, float y) => waist + Turned(new Vector2(x, y), lean);

        Limb("thigh", "shin", waist + new Vector2(12, 2), Foot(walk + Mathf.Pi, 50), -1, Far);
        Limb("arm_r", "fore_r", On(44, -146), front, -1, Far);
        if (carried) Piece("lantern", front, swing);
        Limb("thigh", "shin", waist + new Vector2(-8, 4), Foot(walk, -40), -1);
        Piece("skirt", waist + new Vector2(-2, -22), skirt + lean * 0.3f);
        Piece("torso", waist, lean);
        Piece("staff", hand, staffTurn, 1.0f);
        Limb("arm_l", "fore_l", On(-52, -140), hand, 1);
        Piece("cape", On(-6, -182), lean + cape);
        Piece("head", On(4, -176), lean * 0.4f);
    }
}

/// <summary>The lantern by itself, when it stands on the floor.</summary>
public sealed partial class LanternPuppet : Puppet
{
    public override float PerMetre => 292;
    public override void _Ready() => Art = new PuppetArt("watch");
    public override void _Draw() => Piece("lantern", new Vector2(0, -162));
}
