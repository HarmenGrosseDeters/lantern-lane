using Godot;
using LanternLane.Vigil.Core.Volley;

namespace LanternLane.Vigil.Godot.Side2D;

public sealed partial class HunterPuppet : Puppet
{
    public override float PerMetre => 292;
    private static readonly Color Far = new(0.62f, 0.62f, 0.72f);
    private const float StaffSize = 1.16f, StaffTip = 395 * StaffSize;

    private float walk, hip = -232, lean, staffTurn = -0.35f, scarf, coat, lantern, time, spin;
    private Vector2 hand = new(0, -300), lastSpeed;
    private float stride, air;

    /// <summary>The bright end of the staff, in pixels of the painting.</summary>
    public Vector2 Tip { get; private set; }
    public Vector2 Butt { get; private set; }
    public Vector2 LanternAt { get; private set; }

    public override void _Ready() => Art = new PuppetArt("hunter");

    public void Pose(VolleyFight f, Vector2 speed, float dt)
    {
        time += dt;
        int side = f.SwingLeft > 0 ? f.SwingSide : f.Side;
        float forward = speed.X * side;                         // metres a second, to the front
        stride = Ease(stride, f.Vaulting ? 0 : Mathf.Clamp(Mathf.Abs(forward) / 5.6f, 0, 1), 12, dt);
        air = Ease(air, f.Vaulting ? 1 : 0, 20, dt);
        walk += forward * dt * 2.35f;
        float crouch = f.SwingLeft > 0 ? 14 : 0;
        hip = Ease(hip, -236 + crouch + 6 * Mathf.Abs(Mathf.Sin(walk)) * stride + 2 * Mathf.Sin(time * 2.2f), 20, dt);

        float goalLean = 0.10f + 0.16f * Mathf.Clamp(forward / 5.6f, -0.8f, 1);
        var chest = new Vector2(0, (float)-VolleyFight.ChestHeight * PerMetre);
        if (f.SwingLeft > 0)
        {
            var s = f.Staff(f.SwingProgress);
            var dir = new Vector2((float)(s.P1.x - s.P0.x) * side, (float)-(s.P1.y - s.P0.y)).Normalized();
            staffTurn = dir.Angle();
            hand = chest + dir * ((float)VolleyFight.StaffReach * PerMetre - StaffTip);
            goalLean = 0.30f - 0.25f * (float)f.SwingAim;
            spin = 0;
        }
        else if (f.ParryLeft > 0)
        {
            spin += dt * 26;
            staffTurn = spin;
            hand = Ease(hand, chest + new Vector2(95, 10) - Vector2.FromAngle(spin) * 60, 40, dt);
            goalLean = 0.02f;
        }
        else
        {
            float aim = -(float)f.AimAngle;
            float goal = f.Vaulting ? (speed.Y > 1 ? 1.15f : 0.35f) : -0.38f + aim * 0.35f + 0.04f * Mathf.Sin(time * 2.2f + 1);
            staffTurn = Mathf.LerpAngle(staffTurn, goal, 1 - Mathf.Exp(-14 * dt));
            var rest = f.Vaulting ? new Vector2(40, hip - 90) : new Vector2(-30 + 10 * stride * Mathf.Sin(walk), hip - 62);
            hand = Ease(hand, rest, 16, dt);
            spin = staffTurn;
        }
        if (f.Vaulting) goalLean = Mathf.Clamp(forward * 0.05f, -0.4f, 0.45f);
        lean = Ease(lean, goalLean, 18, dt);

        var pull = (speed - lastSpeed) * 0.02f;
        lastSpeed = speed;
        scarf = Ease(scarf, Mathf.Clamp(-forward * 0.07f + speed.Y * -0.05f, -0.7f, 0.9f) * -1 + 0.13f * Mathf.Sin(time * 5) + 0.06f * Mathf.Sin(time * 11), 9, dt);
        coat = Ease(coat, Mathf.Clamp(forward * 0.045f - speed.Y * 0.05f, -0.35f, 0.55f) + 0.04f * Mathf.Sin(time * 3), 8, dt);
        lantern = Ease(lantern, Mathf.Clamp(forward * 0.05f + pull.X, -0.6f, 0.6f) + 0.08f * Mathf.Sin(walk * 2) * stride, 7, dt);
        LanternAt = new Vector2(0, hip) + Turned(new Vector2(-24, -26), lean);
        Tip = hand + Vector2.FromAngle(staffTurn) * StaffTip;
        Butt = hand - Vector2.FromAngle(staffTurn) * 150 * StaffSize;
        QueueRedraw();
    }

    private Vector2 Foot(float phase, float rest)
    {
        // standing, running and tucked up in the air, mixed
        var stand = new Vector2(rest, -14);
        var run = new Vector2(10 + 118 * Mathf.Cos(phase), -14 - 62 * Mathf.Max(0, -Mathf.Sin(phase)));
        var tuck = new Vector2(rest * 0.7f + 30, hip + 150 + rest * 0.35f);
        return stand.Lerp(run, stride).Lerp(tuck, air);
    }

    public override void _Draw()
    {
        var waist = new Vector2(0, hip);
        Vector2 On(float x, float y) => waist + Turned(new Vector2(x, y), lean);

        Piece("coat", On(-20, -34), coat, tint: Far);
        Piece("coat2", waist + new Vector2(4, 0), coat * 0.6f + 0.1f, tint: Far);
        Limb("thigh", "shin", waist + new Vector2(14, -2), Foot(walk + Mathf.Pi, 78), -1, Far);
        Limb("thigh", "shin", waist + new Vector2(-10, 0), Foot(walk, -66), -1);
        Piece("scarf", On(-34, -182), scarf);
        Piece("head", On(6, -180), lean * 0.35f - 0.04f);

        // the staff goes between the arm in front and the one behind
        var along = Vector2.FromAngle(staffTurn);
        var (rear, front) = (hand, hand + along * 92);
        var (u, l, elbow) = Reach("arm_r", "fore_r", On(52, -146), front, -1);
        Piece("arm_r", On(52, -146), u, tint: Far);
        Piece("torso", waist, lean);
        Piece("lantern", LanternAt, lantern);
        Piece("staff", hand, staffTurn, StaffSize);
        Piece("fore_r", elbow, l);
        Limb("arm_l", "fore_l", On(-56, -148), rear, 1);
    }
}
