using System.Globalization;
using System.Text;
using g3;
using Xunit;
using LanternLane.Vigil.Godot.Room3D;

namespace LanternLane.Vigil.Core.Tests;

public class RecordedMotionTests
{
    /// <summary>
    /// A made walk: legs swing about the hips, the body goes forward (+Z) so that a foot near its lowest hardly moves, channel order as
    /// BVH files have it. No recording is needed for it.
    /// </summary>
    private static Bvh Walk(double unit, int frames = 181)
    {
        var text = new StringBuilder("HIERARCHY\n");
        void Open(string kind, string name, double x, double y, double z)
        {
            text.Append(CultureInfo.InvariantCulture, $"{kind} {name}\n{{\nOFFSET {x * unit} {y * unit} {z * unit}\n");
            if (kind == "ROOT") text.Append("CHANNELS 6 Xposition Yposition Zposition Zrotation Yrotation Xrotation\n");
            else if (kind == "JOINT") text.Append("CHANNELS 3 Zrotation Yrotation Xrotation\n");
        }
        void End(double x, double y, double z) => text.Append(CultureInfo.InvariantCulture, $"End Site\n{{\nOFFSET {x * unit} {y * unit} {z * unit}\n}}\n");
        void Close(int n) { for (int i = 0; i < n; i++) text.Append("}\n"); }
        Open("ROOT", "Hips", 0, 0, 0);
        Open("JOINT", "Chest2", 0, 0.2, 0);
        Open("JOINT", "Chest4", 0, 0.2, 0);
        Open("JOINT", "Neck", 0, 0.2, 0);
        Open("JOINT", "Head", 0, 0.1, 0);
        End(0, 0.2, 0);
        Close(2);
        foreach (var (side, x) in new[] { ("Left", 1.0), ("Right", -1.0) })
        {
            Open("JOINT", side + "Shoulder", 0.2 * x, 0, 0);
            Open("JOINT", side + "Elbow", 0, -0.3, 0);
            Open("JOINT", side + "Wrist", 0, -0.28, 0);
            End(0, -0.1, 0);
            Close(3);
        }
        Close(2);
        foreach (var (side, x) in new[] { ("Left", 1.0), ("Right", -1.0) })
        {
            Open("JOINT", side + "Hip", 0.1 * x, 0, 0);
            Open("JOINT", side + "Knee", 0, -0.45, 0);
            Open("JOINT", side + "Ankle", 0, -0.45, 0);
            Open("JOINT", side + "Toe", 0, -0.05, 0.15);
            End(0, 0, 0.05);
            Close(4);
        }
        Close(1);
        text.Append(CultureInfo.InvariantCulture, $"MOTION\nFrames: {frames}\nFrame Time: {1 / 60.0}\n");
        int joints = text.ToString().Split("JOINT ").Length - 1;
        double travelled = 0, stride = 1.25;
        for (int f = 0; f < frames; f++)
        {
            // one stride a second
            double phase = f / 60.0;
            // forward at the speed of the foot that stands
            travelled += stride / 60.0;
            var row = new List<double> { 0, 0.98 * unit, travelled * unit, 0, 0, 0 };
            var angles = new double[joints * 3];
            // joints in the order of the file: Chest2 Chest4 Neck Head, two arms of three, two legs of four
            for (int leg = 0; leg < 2; leg++)
            {
                double p = (phase + 0.5 * leg) % 1;
                // back while it stands (six tenths), forward through the air
                double swing = p < 0.6 ? 26 - p / 0.6 * 52 : -26 + (p - 0.6) / 0.4 * 52;
                double bend = p < 0.6 ? 2 : 2 + 60 * Math.Sin(Math.PI * (p - 0.6) / 0.4);
                int first = 10 + 4 * leg;
                angles[first * 3 + 2] = -swing;
                angles[(first + 1) * 3 + 2] = bend;
                angles[(first + 2) * 3 + 2] = swing - bend;
            }
            row.AddRange(angles);
            text.AppendLine(string.Join(' ', row.Select(v => v.ToString(CultureInfo.InvariantCulture))));
        }
        return Bvh.Parse(new StringReader(text.ToString()));
    }

    /// <summary>A figure of other proportions: short legs, long body.</summary>
    internal static (Vector3d, Vector3d)[] Figure()
    {
        var b = new (Vector3d, Vector3d)[Recorded.Count];
        void Set(HumanBone bone, Vector3d head, Vector3d tail) => b[(int)bone] = (head, tail);
        Set(HumanBone.Hips, new(0, 0, 0.62), new(0, 0, 0.80));
        Set(HumanBone.Spine, new(0, 0, 0.80), new(0, 0, 0.98));
        Set(HumanBone.Chest, new(0, 0, 0.98), new(0, 0, 1.20));
        Set(HumanBone.Neck, new(0, 0, 1.20), new(0, 0, 1.28));
        Set(HumanBone.Head, new(0, 0, 1.28), new(0, 0, 1.50));
        foreach (var (upper, thigh, s) in new[] { (HumanBone.LeftUpperArm, HumanBone.LeftThigh, -1.0), (HumanBone.RightUpperArm, HumanBone.RightThigh, 1.0) })
        {
            Set(upper, new(0.19 * s, 0, 1.14), new(0.19 * s, 0, 0.88));
            Set(upper + 1, new(0.19 * s, 0, 0.88), new(0.19 * s, 0, 0.65));
            Set(upper + 2, new(0.19 * s, 0, 0.65), new(0.19 * s, 0, 0.55));
            Set(thigh, new(0.09 * s, 0, 0.62), new(0.09 * s, 0, 0.35));
            Set(thigh + 1, new(0.09 * s, 0, 0.35), new(0.09 * s, 0, 0.08));
            Set(thigh + 2, new(0.09 * s, 0, 0.08), new(0.09 * s, 0.12, 0.03));
        }
        return b;
    }

    [Fact]
    public void A_recording_is_read_with_the_left_on_the_left_and_up_up()
    {
        var bvh = Walk(100);
        var p = bvh.Positions(0);
        Assert.True(p[bvh.Index("LeftHip")].x < 0 && p[bvh.Index("RightHip")].x > 0);
        Assert.True(p[bvh.Index("Head")].z > p[bvh.Index("Hips")].z);
        Assert.True(p[bvh.Index("LeftToe")].y > p[bvh.Index("LeftAnkle")].y);
    }

    [Fact]
    public void Bones_keep_the_figures_lengths_and_the_units_of_the_file_do_not_matter()
    {
        var rest = Figure();
        var small = Recorded.Stride(Walk(1));
        var large = Recorded.Stride(Walk(100));
        for (double t = 0; t < 1; t += 0.13)
        {
            var a = small.Sample(t, rest).Bones;
            var b = large.Sample(t, rest).Bones;
            for (int i = 0; i < Recorded.Count; i++)
            {
                Assert.Equal(rest[i].Item1.Distance(rest[i].Item2), a[i].Head.Distance(a[i].Tail), 9);
                Assert.True(a[i].Head.Distance(b[i].Head) < 1e-6 && a[i].Tail.Distance(b[i].Tail) < 1e-6, $"{(HumanBone)i} at {t}");
            }
        }
    }

    [Fact]
    public void A_stride_runs_from_one_left_step_to_the_next_and_closes()
    {
        var stride = Recorded.Stride(Walk(1));
        Assert.InRange(stride.Seconds, 0.9, 1.1);
        Assert.InRange(stride.Length, 1.25 / 0.9 - 0.1, 1.25 / 0.9 + 0.1);
        var rest = Figure();
        var first = stride.Sample(0, rest).Bones;
        var last = stride.Sample(0.9999, rest).Bones;
        for (int i = 0; i < Recorded.Count; i++) Assert.True(first[i].Tail.Distance(last[i].Tail) < 0.01, $"{(HumanBone)i} jumps {first[i].Tail.Distance(last[i].Tail)} m");
    }

    [Fact]
    public void Each_foot_stands_about_half_of_a_stride_and_near_the_floor()
    {
        var stride = Recorded.Stride(Walk(1));
        var rest = Figure();
        int left = 0, right = 0, n = 100;
        for (int i = 0; i < n; i++)
        {
            var pose = stride.Sample(i / (double)n, rest);
            if (pose.LeftDown) { left++; Assert.InRange(pose.Bones[(int)HumanBone.LeftShin].Tail.z, 0.0, 0.17); }
            if (pose.RightDown) { right++; Assert.InRange(pose.Bones[(int)HumanBone.RightShin].Tail.z, 0.0, 0.17); }
        }
        Assert.InRange(left, 30, 75);
        Assert.InRange(right, 30, 75);
    }

    private static (Recorded Walk, Recorded Run) Kept()
    {
        using var file = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "100style.bin"));
        return Motions.Read(file);
    }

    [Theory]
    [InlineData(1.6, 0)]
    [InlineData(2.4, 0)]
    [InlineData(4.3, 0)]
    [InlineData(2.4, 180)]
    [InlineData(4.3, 90)]
    public void A_foot_that_stands_stays_where_it_is_whatever_the_speed(double speed, double degrees)
    {
        var (walk, run) = Kept();
        var striding = new Striding(walk, run, HunterRig.Bones);
        var gait = new Gait(Vector2d.Zero, 0, 0.13);
        var way = new Vector2d(Math.Cos(degrees * Math.PI / 180), Math.Sin(degrees * Math.PI / 180));
        const double dt = 1.0 / 60;
        var before = new (Vector2d At, double Lift)[2];
        int stood = 0, lifted = 0;
        double slid = 0;
        for (int f = 0; f < 600; f++)
        {
            var at = way * (speed * dt * f);
            striding.Step(dt, at, way * speed, 0, gait);
            for (int i = 0; i < 2; i++)
            {
                if (gait[i].Lift > 0.05) lifted++;
                if (f > 60 && gait[i].Lift == 0 && before[i].Lift == 0)
                {
                    stood++;
                    slid += gait[i].At.Distance(before[i].At);
                }
                Assert.True(gait[i].At.Distance(at) < 0.9, $"a foot {gait[i].At.Distance(at):F2} m from the hips");
                before[i] = (gait[i].At, gait[i].Lift);
            }
        }
        Assert.True(stood > 150, $"the feet stood in {stood} pictures only");
        Assert.True(lifted > 100, $"the feet were in the air in {lifted} pictures only");
        // a slide of at most a tenth of the way the body went while the foot stood
        Assert.True(slid / stood < 0.1 * speed * dt, $"a standing foot slides {slid / stood / dt:F2} m/s at {speed} m/s");
    }

    [Theory]
    [InlineData(1.6, 108)]
    [InlineData(4.3, 108)]
    [InlineData(4.3, -108)]
    [InlineData(4.3, 0)]
    public void No_foot_leaps_when_the_stride_takes_over_or_the_aim_sways(double speed, double degrees)
    {
        var (walk, run) = Kept();
        var striding = new Striding(walk, run, HunterRig.Bones);
        var gait = new Gait(Vector2d.Zero, 0, 0.13);
        const double dt = 1.0 / 60;
        var before = new[] { gait[0].At, gait[1].At };
        double worst = 0, turned = 0;
        var heading = new[] { gait[0].Heading, gait[1].Heading };
        for (int f = 0; f < 300; f++)
        {
            double a = (degrees + 2 * Math.Sin(f * 0.7)) * Math.PI / 180;
            var way = new Vector2d(Math.Cos(a), Math.Sin(a));
            // walks straight on while the aim sways about the angle
            var straight = new Vector2d(Math.Cos(degrees * Math.PI / 180), Math.Sin(degrees * Math.PI / 180));
            double aim = Math.Atan2(straight.y, straight.x) - a;
            striding.Step(dt, straight * (speed * dt * f), straight * speed, aim, gait);
            for (int i = 0; i < 2; i++)
            {
                worst = Math.Max(worst, gait[i].At.Distance(before[i]));
                turned = Math.Max(turned, Math.Abs(Math.IEEERemainder(gait[i].Heading - heading[i], Math.PI * 2)));
                before[i] = gait[i].At;
                heading[i] = gait[i].Heading;
            }
        }
        Assert.True(worst < speed * dt + 0.18, $"a foot moves {worst:F2} m in one picture");
        Assert.True(turned < 0.3, $"a foot turns {turned:F2} rad in one picture");
    }

    [Theory]
    [InlineData(1.6)]
    [InlineData(2.4)]
    [InlineData(4.3)]
    public void Each_foot_stands_on_its_own_side_and_the_strides_close(double speed)
    {
        var (walk, run) = Kept();
        foreach (var stride in new[] { walk, run })
            for (int side = 0; side < 2; side++)
            {
                var shin = (int)(side == 0 ? HumanBone.LeftShin : HumanBone.RightShin);
                double open = stride.Sample(0.899, HunterRig.Bones, loop: false).Bones[shin].Tail.x;
                double start = stride.Sample(0, HunterRig.Bones, loop: false).Bones[shin].Tail.x;
                double end = stride.Sample(1, HunterRig.Bones, loop: false).Bones[shin].Tail.x;
                Assert.True(Math.Abs(end - start) < 0.08, $"the stride ends {end - start:F2} m beside where it began ({open:F2} at nine tenths)");
            }
        var striding = new Striding(walk, run, HunterRig.Bones);
        var gait = new Gait(Vector2d.Zero, Math.PI / 2, 0.13);
        var sum = new double[2];
        var stood = new int[2];
        for (int f = 0; f < 600; f++)
        {
            // walking north, looking north: the figure's right is east
            var at = new Vector2d(0, speed / 60 * f);
            striding.Step(1 / 60.0, at, new Vector2d(0, speed), Math.PI / 2, gait);
            for (int i = 0; i < 2; i++)
                if (f > 60 && gait[i].Lift == 0) { sum[i] += gait[i].At.x; stood[i]++; }
        }
        Assert.True(sum[0] / stood[0] < -0.02, $"the left foot stands {sum[0] / stood[0]:F3} m to the right of the middle");
        Assert.True(sum[1] / stood[1] > 0.02, $"the right foot stands {sum[1] / stood[1]:F3} m to the right of the middle");
    }
}
