using g3;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// Walking and running from recordings, for a figure whose feet are otherwise set by <see cref="Gait"/>. The stride is played by the way
/// covered, not by the clock, and is stretched to the step the speed asks for; a foot that stands stays where it was set down. The feet
/// are put into the gait, so that it takes over from where they are when the figure stops.
/// </summary>
public sealed class Striding
{
    /// <summary>What the body does over the feet: how far the hips are above their mean height, and the turn of hips and shoulders.</summary>
    public readonly record struct Sway(double Bob, double Hips, double Shoulders);

    private readonly Recorded walk, run;
    private readonly (Vector3d Head, Vector3d Tail)[] rest;
    private readonly double leg;
    private double phase;
    private bool going, backwards;
    private readonly Vector2d?[] locked = new Vector2d?[2];
    private readonly Vector2d[] slip = new Vector2d[2];

    public Striding(Recorded walk, Recorded run, (Vector3d Head, Vector3d Tail)[] rest)
    {
        (this.walk, this.run, this.rest) = (walk, run, rest);
        double Long(HumanBone b) => rest[(int)b].Head.Distance(rest[(int)b].Tail);
        leg = Long(HumanBone.LeftThigh) + Long(HumanBone.LeftShin);
    }

    /// <summary>Forget where the feet stood; after the gait has had them.</summary>
    public void Release() => going = false;

    public Sway Step(double dt, Vector2d hips, Vector2d velocity, double heading, Gait gait)
    {
        double speed = velocity.Length;
        // the way the legs go: along the movement, or against it when stepping backwards
        double way = Math.IEEERemainder(Math.Atan2(velocity.y, velocity.x) - heading, Math.PI * 2);
        // two limits, so that a swaying aim does not change the way the legs step every few pictures
        bool back = Math.Abs(way) > Math.PI * (going && backwards ? 0.55 : going ? 0.65 : 0.6);
        // taking over, or turning about: the feet go on from where they are and slide into the recording
        bool fresh = !going || back != backwards;
        (going, backwards) = (true, back);
        double play = back ? -1 : 1;
        if (back) way -= Math.Sign(way) * Math.PI;
        double running = Math.Clamp((speed - 2.6) / 1.0, 0, 1);
        // how much ground two steps cover at this speed, as the gait has it, and never less than the recording's own
        double own = (walk.Length + (run.Length - walk.Length) * running) * leg;
        double cycle = Math.Max(own, Math.Clamp(0.75 + 0.2 * speed, 0.9, 1.65));
        phase = (phase + play * speed * dt / cycle + 1) % 1;

        var a = walk.Sample(phase, rest);
        var b = run.Sample(phase, rest);
        var recorded = running < 0.5 ? a : b;
        double turn = heading + way;
        Vector2d forward = new(Math.Cos(turn), Math.Sin(turn)), right = new(forward.y, -forward.x);
        double stretch = cycle / own;
        for (int i = 0; i < 2; i++)
        {
            int shin = (int)(i == 0 ? HumanBone.LeftShin : HumanBone.RightShin);
            var ankle = Vector3d.Lerp(a.Bones[shin].Tail, b.Bones[shin].Tail, running);
            var free = hips + right * (ankle.x * 0.9) + forward * (ankle.y * stretch);
            bool down = i == 0 ? recorded.LeftDown : recorded.RightDown;
            if (fresh) (locked[i], slip[i]) = (null, gait[i].At - free);
            if (down)
            {
                locked[i] ??= free + slip[i];
                // a leg cannot be left further behind than it reaches: the foot is drawn after the body
                var off = locked[i]!.Value - free;
                if (off.Length > 0.45 * leg) locked[i] = free + off * Math.Exp(-12 * dt);
                slip[i] = locked[i]!.Value - free;
            }
            else
            {
                locked[i] = null;
                slip[i] *= Math.Exp(-12 * dt);
            }
            double lift = down ? 0 : Math.Max(0, ankle.z - rest[shin].Tail.z);
            // the toes come round, they do not flip
            double toes = gait[i].Heading + Math.Clamp(Math.IEEERemainder(turn - gait[i].Heading, Math.PI * 2), -12 * dt, 12 * dt);
            gait.Put(i, free + slip[i], toes, lift);
        }

        int hip = (int)HumanBone.Hips;
        double bob = Mean(a.Bones[hip].Head.z - rest[hip].Head.z, b.Bones[hip].Head.z - rest[hip].Head.z, running);
        // the hip line turns with the leading leg, the shoulders against it
        double Line(Recorded.Pose p, HumanBone left, HumanBone rightSide) =>
            Math.Atan2(p.Bones[(int)rightSide].Head.y - p.Bones[(int)left].Head.y, p.Bones[(int)rightSide].Head.x - p.Bones[(int)left].Head.x);
        return new Sway(bob,
            Mean(Line(a, HumanBone.LeftThigh, HumanBone.RightThigh), Line(b, HumanBone.LeftThigh, HumanBone.RightThigh), running),
            Mean(Line(a, HumanBone.LeftUpperArm, HumanBone.RightUpperArm), Line(b, HumanBone.LeftUpperArm, HumanBone.RightUpperArm), running));
    }

    private static double Mean(double a, double b, double t) => a + (b - a) * t;
}
