using Godot;
using LanternLane.Vigil.Core.Volley;

namespace LanternLane.Vigil.Godot.Side2D;

public abstract partial class FoePuppet : Puppet
{
    /// <summary>Where it glows before a blow, in pixels of the painting.</summary>
    public Vector2 Bright { get; protected set; }
    protected float Time, Walk, Stride;
    protected static readonly Color Far = new(0.60f, 0.60f, 0.68f);

    protected float Forward(VolleyEnemy e, float dt)
    {
        Time += dt;
        float forward = (float)e.Speed.x * e.Facing;
        bool onFoot = e.State is VolleyState.Enter or VolleyState.Move or VolleyState.Evade && !e.Airborne;
        if (e.State == VolleyState.Enter) forward = 4;
        Stride = Ease(Stride, onFoot ? Mathf.Clamp(Mathf.Abs(forward) / 2.5f, 0, 1) : 0, 12, dt);
        return forward;
    }

    /// <summary>0 at the beginning of the preparation, 1 when the blow begins.</summary>
    protected static float Prepared(VolleyEnemy e) =>
        e.State == VolleyState.Windup ? Mathf.Clamp((float)(e.Time / VolleyFight.WindupOf(e.Kind)), 0, 1) : 0;

    public abstract void Pose(VolleyEnemy e, float dt);
}

public sealed partial class GuardPuppet : FoePuppet
{
    public override float PerMetre => 166;
    private const float PoleSize = 1.25f, PoleTip = 236 * PoleSize;
    private float hip = -148, lean, turn = -0.3f, slide;

    public override void _Ready() => Art = new PuppetArt("guard");

    public override void Pose(VolleyEnemy e, float dt)
    {
        float forward = Forward(e, dt), ready = Prepared(e);
        Walk += forward * dt * 2.6f;
        bool open = e.State is VolleyState.Stagger or VolleyState.Down or VolleyState.Flying;
        float goalTurn = -0.36f + 0.03f * Mathf.Sin(Time * 1.7f), goalLean = 0.08f, goalHip = -148 + 3 * Mathf.Abs(Mathf.Sin(Walk)) * Stride + Mathf.Sin(Time * 1.7f);
        float fast = 10;
        if (e.State == VolleyState.Windup)
        {
            // up in the first half, then he holds it
            goalTurn = -(float)VolleyFight.SweepFrom + 0.03f * Mathf.Sin(Time * 40) * ready;
            goalLean = -0.20f;
            fast = 13;
        }
        else if (e.State == VolleyState.Attack)
        {
            var p = VolleyFight.Pole(e, e.Time / VolleyFight.SweepTime);
            turn = goalTurn = Mathf.Atan2((float)(p.P0.y - p.P1.y), (float)(p.P1.x - p.P0.x) * e.Facing);
            goalLean = 0.42f;
            goalHip = -132;
            fast = 26;
        }
        else if (e.State == VolleyState.Recover) (goalTurn, goalLean, goalHip) = (0.42f, 0.34f, -134);
        else if (e.State == VolleyState.Evade) (goalTurn, goalLean, goalHip) = (-1.35f, 0.25f, -124);
        else if (open) (goalTurn, goalLean, goalHip) = (0.9f, -0.32f + 0.05f * Mathf.Sin(Time * 9), -136);
        if (e.State != VolleyState.Attack) turn = Ease(turn, goalTurn, fast, dt);
        lean = Ease(lean, goalLean, fast, dt);
        hip = Ease(hip, goalHip, 14, dt);
        slide = Ease(slide, e.State is VolleyState.Attack or VolleyState.Recover ? 1 : 0, 25, dt);
        Bright = Middle + Vector2.FromAngle(turn) * (PoleTip - 60);
        QueueRedraw();
    }

    /// <summary>
    /// Where the front hand holds the pole. The grip in the rules is a quarter metre in front of him, 1.05 m high, and the tip ends
    /// where the rules say.
    /// </summary>
    private Vector2 Middle => new Vector2(0.25f, -1.05f) * PerMetre + Vector2.FromAngle(turn) * ((float)(VolleyFight.PoleReach - 0.25) * PerMetre - PoleTip);

    private Vector2 Foot(float phase, float rest) =>
        new Vector2(rest, -6).Lerp(new Vector2(40 * Mathf.Cos(phase), -6 - 18 * Mathf.Max(0, -Mathf.Sin(phase))), Stride);

    public override void _Draw()
    {
        var waist = new Vector2(0, hip);
        Vector2 On(float x, float y) => waist + Turned(new Vector2(x, y), lean);
        var along = Vector2.FromAngle(turn);
        var middle = Middle;

        Limb("thigh", "shin", waist + new Vector2(16, 0), Foot(Walk + Mathf.Pi, 54), -1, Far);
        Limb("arm_f", "fore_f", On(38, -92), middle - along * 10, -1, Far);
        Limb("thigh", "shin", waist + new Vector2(-14, 2), Foot(Walk, -42), -1);
        Piece("cloth", On(-2, -2), 0.06f * Mathf.Sin(Time * 2.1f) - Stride * 0.12f - lean * 0.4f);
        Piece("torso", waist, lean);
        Piece("head", On(10, -110), lean * 0.4f);
        Piece("pole", middle, turn, PoleSize);
        Limb("arm_n", "fore_n", On(-44, -98), middle - along * (105 - 25 * slide), 1);
    }
}

public sealed partial class BearerPuppet : FoePuppet
{
    public override float PerMetre => 165;
    private const float Chain = 74;
    private Vector2 shoulder, hold;
    private float lean, arm, swing, swingSpeed, bob;
    public float Heat { get; private set; }

    public override void _Ready() => Art = new PuppetArt("bearer");

    public override void Pose(VolleyEnemy e, float dt)
    {
        float forward = Forward(e, dt), ready = Prepared(e);
        Walk += forward * dt * 3.2f;
        float goalLean = 0.02f + 0.05f * Mathf.Clamp(forward / 3, -1.5f, 1.5f), goalArm = 0.05f * Mathf.Sin(Time * 1.9f), fast = 9;
        Heat = Ease(Heat, e.State == VolleyState.Windup ? 0.4f + ready : 0.15f, 9, dt);
        if (e.State == VolleyState.Windup)
        {
            // the censer goes round over his head, faster and faster
            goalArm = -1.25f;
            goalLean = -0.14f;
            swingSpeed = 9 + 16 * ready;
            swing += swingSpeed * dt;
        }
        else
        {
            if (e.State == VolleyState.Attack) { goalArm = 0.35f; goalLean = 0.32f; fast = 30; }
            if (e.State is VolleyState.Stagger or VolleyState.Flying or VolleyState.Down) { goalArm = -0.7f; goalLean = -0.35f; }
            swing = Mathf.PosMod(swing + Mathf.Pi, Mathf.Tau) - Mathf.Pi;
            swingSpeed += (-38 * Mathf.Sin(swing) - 2.4f * swingSpeed - (float)e.Speed.x * e.Facing * 1.5f * Mathf.Sin(Walk * 2)) * dt;
            swing += swingSpeed * dt;
        }
        arm = Ease(arm, goalArm, fast, dt);
        lean = Ease(lean, goalLean, fast, dt);
        bob = 4 * Mathf.Abs(Mathf.Sin(Walk)) * Stride + 1.5f * Mathf.Sin(Time * 1.9f);
        shoulder = new Vector2(0, -14 - bob) + Turned(new Vector2(52, -178), lean);
        hold = shoulder + Turned(new Vector2(56, 3), arm + lean);
        Bright = hold + Vector2.Down.Rotated(-swing) * (Chain + 40);
        QueueRedraw();
    }

    private Vector2 Foot(float phase, float rest) =>
        new Vector2(rest, -18).Lerp(new Vector2(30 * Mathf.Cos(phase) + rest * 0.3f, -18 - 12 * Mathf.Max(0, -Mathf.Sin(phase))), Stride);

    public override void _Draw()
    {
        var root = new Vector2(0, -14 - bob);
        Vector2 On(float x, float y) => root + Turned(new Vector2(x, y), lean);
        Piece("foot", Foot(Walk + Mathf.Pi, -44), tint: Far);
        Piece("foot", Foot(Walk, 48));
        Piece("body", root, lean);
        Piece("head", On(34, -214), lean * 0.3f + 0.04f * Mathf.Sin(Time * 1.4f));
        Piece("arm", shoulder, arm + lean);
        var down = Vector2.Down.Rotated(-swing);
        for (int i = 0; i < 9; i++)
            DrawArc(hold + down * (i + 0.5f) * Chain / 9, 3.6f, 0, Mathf.Tau, 8, i % 2 == 0 ? new Color(0.42f, 0.33f, 0.20f) : new Color(0.24f, 0.18f, 0.12f), 2);
        Piece("censer", hold + down * Chain, -swing, 0.86f);
    }
}

public sealed partial class HoundPuppet : FoePuppet
{
    public override float PerMetre => 172;
    private Vector2 Root => new(0, -138 + low - 7 * Mathf.Abs(Mathf.Sin(Walk)) * Stride);
    private float pitch, low, tail, head;
    private float stretch;

    public override void _Ready() => Art = new PuppetArt("hound");

    public override void Pose(VolleyEnemy e, float dt)
    {
        float forward = Forward(e, dt), ready = Prepared(e);
        Walk += forward * dt * 2.0f;
        float goalPitch = 0.05f * Mathf.Sin(Walk * 1.0f + 0.6f) * Stride, goalLow = 0, goalHead = 0.05f * Mathf.Sin(Time * 2.3f), goalStretch = 0;
        if (e.State == VolleyState.Windup) (goalPitch, goalLow, goalHead) = (0.10f, 26 + 3 * Mathf.Sin(Time * 38) * ready, 0.22f);
        else if (e.State == VolleyState.Attack) (goalPitch, goalStretch, goalHead) = (e.Speed.y > 0 ? -0.28f : 0.16f, 1, -0.25f);
        else if (e.State == VolleyState.Evade) (goalPitch, goalStretch) = (e.Speed.y > 0 ? -0.30f : 0.2f, 0.8f);
        else if (e.State is VolleyState.Stagger) (goalPitch, goalLow, goalHead) = (-0.18f, 8, -0.4f);
        else if (e.State is VolleyState.Flying) goalStretch = -0.7f;
        else if (e.State is VolleyState.Down) (goalLow, goalHead) = (52, 0.4f);
        float fast = e.State is VolleyState.Attack ? 28 : 13;
        pitch = Ease(pitch, goalPitch, fast, dt);
        low = Ease(low, goalLow, 14, dt);
        head = Ease(head, goalHead, fast, dt);
        stretch = Ease(stretch, goalStretch, fast, dt);
        Bright = Root + Turned(new Vector2(86, -8), pitch) + Turned(new Vector2(61, 5), head + pitch);
        tail = Ease(tail, -forward * 0.03f + 0.16f * Mathf.Sin(Time * 4), 8, dt);
        QueueRedraw();
    }

    public override void _Draw()
    {
        var root = Root;
        Vector2 On(float x, float y) => root + Turned(new Vector2(x, y), pitch);
        // the legs go in pairs, the front ones and the ones behind against each other: a gallop
        void Leg(string upper, string lower, float x, float y, float phase, float bend, Color? tint)
        {
            float a = Mathf.Sin(Walk + phase) * 0.62f * Stride - stretch * (bend > 0 ? 0.75f : -0.75f) + low * 0.010f * bend;
            float b = Mathf.Max(0, Mathf.Cos(Walk + phase)) * 0.95f * Stride * bend + stretch * 0.25f * bend - low * 0.021f * bend;
            var hip = On(x, y);
            var u = Art[upper];
            Piece(upper, hip, a, tint: tint);
            Piece(lower, hip + Turned(u.End, a), a + b, tint: tint);
        }
        Leg("rf1", "rf2", -46, 28, 2.6f, -1, Far);
        Leg("ff1", "ff2", 74, 22, 0.5f, 1, Far);
        Piece("tail", On(-96, 4), tail + pitch);
        Piece("body", root, pitch);
        Leg("rn1", "rn2", -74, 4, 3.1f, -1, null);
        Leg("fn1", "fn2", 44, -8, 0, 1, null);
        Piece("head", On(86, -8), head + pitch);
    }
}
