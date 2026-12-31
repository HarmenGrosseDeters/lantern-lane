using Godot;
using LanternLane.Vigil.Core.Lure;

namespace LanternLane.Vigil.Godot.Side2D.Lure;

/// <summary>The Küster: iron in front, cloth behind, and a long pole with a snuffer.</summary>
public sealed partial class KeeperPuppet : Puppet
{
    public override float PerMetre => 154;
    private const float PoleSize = 1.36f, PoleTip = 262 * PoleSize;

    private float time, sway, hip = -168, lean = 0.06f, turn = -1.2f, head, cloak, kneel, flat = 1;
    private Vector2 grip = new(50, -190);

    public Vector2 Eyes { get; private set; }
    public Vector2 Tip { get; private set; }

    public override void _Ready() => Art = new PuppetArt("keeper");

    public void Pose(LureGame g, float dt)
    {
        time += dt;
        float forward = (float)g.KeeperSpeedNow * g.KeeperSide, t = (float)g.StateTime;
        sway += forward * dt * 2.6f;
        float goalLean = 0.07f + 0.03f * forward, goalTurn = -1.22f + 0.04f * Mathf.Sin(sway * 2), goalHead = 0.04f * Mathf.Sin(time * 0.9f), fast = 7, goalKneel = 0;
        var goalGrip = new Vector2(62, -196 + 3 * Mathf.Sin(sway * 2));
        flat = 1;
        switch (g.State)
        {
            case KeeperState.Notice: goalHead = -0.16f; goalLean = -0.05f; break;
            case KeeperState.Look: goalHead = 0.22f * Mathf.Sin(time * 2.2f); break;
            case KeeperState.Snuff when g.Seen is { } light:
            {
                // the snuffer comes down on the flame from above, and just before the end it is over it
                float k = Mathf.Clamp(t / (float)LureGame.SnuffTime, 0, 1);
                var goal = new Vector2((float)(light.x - g.Keeper) * g.KeeperSide, -(float)light.y) * PerMetre;
                var from = goal + new Vector2(-20, -100 * (1 - Mathf.Max(0, k - 0.55f) / 0.45f));
                var shoulder = new Vector2(-30, -196);
                goalTurn = (from - shoulder).Angle();
                goalGrip = from - Vector2.FromAngle(goalTurn) * PoleTip;
                goalLean = light.y < 1 ? 0.34f : 0.12f;
                goalHead = light.y < 1 ? 0.25f : 0;
                break;
            }
            case KeeperState.Aim:
                // back, and he holds it there
                goalTurn = -0.03f + 0.012f * Mathf.Sin(time * 38);
                goalGrip = new Vector2(-118, -196);
                goalLean = -0.20f;
                fast = 11;
                break;
            case KeeperState.Thrust:
                goalTurn = 0.02f;
                goalGrip = new Vector2((float)LureGame.ThrustReach * PerMetre - PoleTip, -188);
                goalLean = 0.44f;
                fast = 38;
                break;
            case KeeperState.Recover:
                goalTurn = 0.20f;
                goalGrip = new Vector2(34, -168);
                goalLean = 0.40f + 0.02f * Mathf.Sin(time * 5);
                goalHead = 0.2f;
                fast = 9;
                break;
            case KeeperState.Kneel:
                goalKneel = 1;
                goalTurn = -1.50f;
                goalGrip = new Vector2(82, -120);
                goalLean = 0.34f + 0.015f * Mathf.Sin(time * 30);
                goalHead = 0.42f;
                fast = 12;
                break;
            case KeeperState.Coil:
                goalTurn = -Mathf.Pi + 0.12f;
                goalGrip = new Vector2(70, -178);
                goalLean = 0.24f;
                goalHead = -0.1f;
                fast = 12;
                break;
            case KeeperState.Whirl:
            {
                float round = Mathf.Clamp(t / (float)LureGame.WhirlTime, 0, 1) * Mathf.Tau;
                flat = Mathf.Cos(round);
                (turn, goalTurn) = (0.02f, 0.02f);
                grip = goalGrip = new Vector2(30, -176);
                goalLean = 0.05f;
                break;
            }
            case KeeperState.Retreat: goalLean = -0.10f; break;
            case KeeperState.Beaten: goalKneel = 0.8f; goalHead = 0.5f; goalLean = 0.3f; break;
        }
        turn = Mathf.LerpAngle(turn, goalTurn, 1 - Mathf.Exp(-fast * dt));
        grip = Ease(grip, goalGrip, fast, dt);
        lean = Ease(lean, goalLean, fast, dt);
        head = Ease(head, goalHead, 6, dt);
        kneel = Ease(kneel, goalKneel, 13, dt);
        hip = -168 + 66 * kneel - 2.5f * Mathf.Abs(Mathf.Sin(sway)) + 1.5f * Mathf.Sin(time * 1.3f);
        cloak = Ease(cloak, Mathf.Clamp(forward * 0.09f, -0.1f, 0.3f) + 0.03f * Mathf.Sin(time * 1.7f), 5, dt);
        Eyes = On(16, -124) + Turned(new Vector2(19, -17) * 1.08f, lean * 0.4f + head);
        Tip = grip + new Vector2(Mathf.Cos(turn) * flat, Mathf.Sin(turn)) * PoleTip;
        QueueRedraw();
    }

    private Vector2 On(float x, float y) => new Vector2(0, hip) + Turned(new Vector2(x, y), lean);

    private void Pole()
    {
        var p = Art["pole"];
        DrawSetTransform(grip, flat < 0 ? -turn : turn, new Vector2(PoleSize * flat, PoleSize));
        DrawTextureRectRegion(Art.Sheet, new Rect2(-p.Pivot, p.Rect.Size), p.Rect);
        DrawSetTransform(Vector2.Zero);
    }

    public override void _Draw()
    {
        var waist = new Vector2(0, hip);
        var along = new Vector2(Mathf.Cos(turn) * flat, Mathf.Sin(turn));
        var dark = new Color(0.62f, 0.60f, 0.70f);
        Limb("arm_f", "fore_f", On(34, -104), grip + along * 58, -1, dark);
        Piece("cloak", On(-34, -118), cloak + lean * 0.4f, 1, null, 1 - 0.30f * kneel);
        Piece("robe", waist + new Vector2(4, -2), 0.02f * Mathf.Sin(sway * 2) + cloak * 0.15f, 0.98f, null, 1 - 0.40f * kneel);
        Piece("torso", waist + new Vector2(2, 4), lean, 1.06f);
        Piece("head", On(16, -124), lean * 0.4f + head, 1.08f);
        Pole();
        Limb("arm_n", "fore_n", On(-40, -106), grip - along * 30, 1);
    }
}
