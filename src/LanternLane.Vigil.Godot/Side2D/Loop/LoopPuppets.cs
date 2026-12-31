using Godot;
using LanternLane.Vigil.Core.Loop;

namespace LanternLane.Vigil.Godot.Side2D.Loop;

/// <summary>Articulated painted 2D puppets for the Dining Hall regular enemies, driven directly from LoopEnemy state.</summary>
public abstract partial class LoopFoePuppet : Puppet
{
    public Vector2 Bright { get; protected set; }
    protected float Time, Walk, Stride;
    protected static readonly Color Far = new(0.60f, 0.60f, 0.68f);

    public abstract void Pose(LoopEnemy e, float dt);

    protected float StepMotion(LoopEnemy e, float dt)
    {
        Time += dt;
        float forward = (float)e.Speed * e.Side;
        bool moving = e.State == LoopEnemyState.Approach;
        Stride = Ease(Stride, moving ? Mathf.Clamp(Mathf.Abs(forward) / 2.2f, 0, 1) : 0, 12, dt);
        return forward;
    }

    protected static float Ready(LoopEnemy e) =>
        e.State == LoopEnemyState.Windup ? Mathf.Clamp((float)(e.Time / e.Windup), 0, 1) : 0;
}

public sealed partial class LoopBearerPuppet : LoopFoePuppet
{
    public override float PerMetre => 165;
    private const float Chain = 74;
    private Vector2 shoulder, hold;
    private float lean, arm, swing, swingSpeed, bob;
    public float Heat { get; private set; }
    public Vector2 CenserPos => Bright;

    public override void _Ready() => Art = new PuppetArt("bearer");

    public override void Pose(LoopEnemy e, float dt)
    {
        float forward = StepMotion(e, dt), ready = Ready(e);
        Walk += forward * dt * 3.2f;
        float goalLean = 0.02f + 0.05f * Mathf.Clamp(forward / 3, -1.5f, 1.5f), goalArm = 0.05f * Mathf.Sin(Time * 1.9f), fast = 9;
        Heat = Ease(Heat, e.State == LoopEnemyState.Windup ? 0.5f + ready * 0.9f : e.State == LoopEnemyState.Dead ? 0.05f : 0.25f, 9, dt);
        if (e.State == LoopEnemyState.Windup)
        {
            goalArm = -1.25f;
            goalLean = -0.14f;
            swingSpeed = 9 + 15 * ready;
            swing += swingSpeed * dt;
        }
        else if (e.State == LoopEnemyState.Attack)
        {
            goalArm = 0.35f;
            goalLean = 0.32f;
            fast = 28;
            swing += 10 * dt;
        }
        else if (e.State is LoopEnemyState.Staggered)
        {
            goalArm = -0.75f;
            goalLean = -0.34f + 0.05f * Mathf.Sin(Time * 11);
            swingSpeed *= 0.92f;
            swing += swingSpeed * dt;
        }
        else if (e.State == LoopEnemyState.Dead)
        {
            goalArm = -1.1f;
            goalLean = -0.95f;
            swing *= 0.9f;
        }
        else
        {
            swing = Mathf.PosMod(swing + Mathf.Pi, Mathf.Tau) - Mathf.Pi;
            swingSpeed += (-38 * Mathf.Sin(swing) - 2.4f * swingSpeed - (float)e.Speed * e.Side * 1.5f * Mathf.Sin(Walk * 2)) * dt;
            swing += swingSpeed * dt;
        }
        arm = Ease(arm, goalArm, fast, dt);
        lean = Ease(lean, goalLean, fast, dt);
        bob = e.State == LoopEnemyState.Dead ? -48 : 4 * Mathf.Abs(Mathf.Sin(Walk)) * Stride + 1.5f * Mathf.Sin(Time * 1.9f);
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

public sealed partial class LoopHoundPuppet : LoopFoePuppet
{
    public override float PerMetre => 172;
    private Vector2 Root => new(0, -138 + low - 7 * Mathf.Abs(Mathf.Sin(Walk)) * Stride);
    private float pitch, low, tail, head, stretch;

    public override void _Ready() => Art = new PuppetArt("hound");

    public override void Pose(LoopEnemy e, float dt)
    {
        float forward = StepMotion(e, dt), ready = Ready(e);
        Walk += forward * dt * 2.1f;
        float goalPitch = 0.05f * Mathf.Sin(Walk + 0.6f) * Stride, goalLow = 0, goalHead = 0.05f * Mathf.Sin(Time * 2.3f), goalStretch = 0;
        if (e.State == LoopEnemyState.Windup) (goalPitch, goalLow, goalHead) = (0.12f, 28 + 3 * Mathf.Sin(Time * 38) * ready, 0.24f);
        else if (e.State == LoopEnemyState.Attack) (goalPitch, goalStretch, goalHead) = (-0.18f, 1, -0.22f);
        else if (e.State == LoopEnemyState.Staggered) (goalPitch, goalLow, goalHead) = (-0.22f, 12, -0.45f);
        else if (e.State == LoopEnemyState.Dead) (goalLow, goalHead, goalStretch) = (64, 0.45f, -0.6f);
        float fast = e.State == LoopEnemyState.Attack ? 28 : 13;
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
