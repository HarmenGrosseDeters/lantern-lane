using LanternLane.Vigil.Core.Geometry;
using g3;
using LanternLane.Vigil.Core.Duel;
using LanternLane.Vigil.Godot.Room3D;
using Xunit;

namespace LanternLane.Vigil.Core.Tests;

/// <summary>The picture of the moving hunter beside the rules: the blade is where the blow lands, the feet do not slide.</summary>
public class HunterMotionTests
{
    private sealed class Play
    {
        public readonly DuelSimulation Sim = new(null, 1);
        public readonly HunterMotion Body;
        private DuelInput last;

        public Play() => Body = new HunterMotion(Sim.Hunter);

        public void Step(Vector2d move, Vector2d aim, bool strike = false, bool dodge = false, bool cut = false, Action? check = null)
        {
            // the aim is a point on the ground
            last = new DuelInput { Move = move, Aim = Sim.Hunter + aim * 3, Strike = strike, Dodge = dodge, CutHeld = cut };
            Sim.Step(last);
            Body.Act(Sim);
            Body.Step(DuelSimulation.Dt, Sim.Hunter, Sim.HunterVelocity, Sim.Aim);
            check?.Invoke();
        }
    }

    private static double Angle(Vector2d v) => Math.Atan2(v.y, v.x);
    private static double Between(double a, double b) => Math.Abs(Math.IEEERemainder(a - b, Math.PI * 2)) * 180 / Math.PI;
    private static Vector2d Point(double degrees) => new(Math.Cos(degrees * Math.PI / 180), Math.Sin(degrees * Math.PI / 180));

    [Fact]
    public void A_blow_that_lands_does_not_snap_the_body_to_its_follow_through()
    {
        var moves = new HunterMoves();
        double dt = DuelSimulation.Dt, hips = 0, most = 0;
        // as the rules have it: a hit takes the blow from before its swing straight to the end of it
        double[] times = { 0, dt, 2 * dt, 3 * dt, 4 * dt, 5 * dt, 6 * dt, 7 * dt, 0.2, 0.2 + dt, 0.2 + 2 * dt };
        foreach (double t in times)
        {
            var pose = moves.Step(dt, new HunterAct(HunterState.Strike, t, 1, 0, 0, 0, 0));
            if (t > 0) most = Math.Max(most, Math.Abs(pose.Hips - hips));
            hips = pose.Hips;
        }
        Assert.True(most < 0.6, $"the hips turned {most:F2} in one picture");
    }

    [Fact]
    public void A_dodge_that_learns_its_way_in_the_next_picture_does_not_throw_the_body()
    {
        var moves = new HunterMoves();
        double dt = DuelSimulation.Dt;
        var first = moves.Step(dt, new HunterAct(HunterState.Dodge, 0, 1, 0, 0, 1, 0));
        var second = moves.Step(dt, new HunterAct(HunterState.Dodge, dt, 1, 0, 0, -1, 0));
        Assert.True(Math.Abs(second.LeanForward - first.LeanForward) < 0.25, $"{first.LeanForward:F2} to {second.LeanForward:F2}");
    }

    [Fact]
    public void A_foot_in_the_air_does_not_leap_when_the_body_is_thrown_back()
    {
        var gait = new Gait(Vector2d.Zero, 0, 0.13);
        Span<Vector2d> home = stackalloc Vector2d[2];
        HunterRig.Stance(HunterState.Hurt, home);
        double dt = DuelSimulation.Dt, most = 0;
        var at = Vector2d.Zero;
        for (int i = 0; i < 40; i++)
        {
            var velocity = new Vector2d(i < 20 ? 3 : -6.5, 0);
            at += velocity * dt;
            var before = new[] { gait[0].At, gait[1].At };
            gait.Step(dt, at, velocity, 0, home);
            for (int f = 0; f < 2; f++) most = Math.Max(most, (gait[f].At - before[f]).Length);
        }
        Assert.True(most < 0.27, $"a foot moved {most:F2} m in one picture");
    }

    [Fact]
    public void Stopping_from_a_run_the_knees_give_and_come_up_again()
    {
        var body = new HunterMotion(Vector2d.Zero);
        var at = Vector2d.Zero;
        double Belt() => (body.Rig.Hip(0).z + body.Rig.Hip(1).z) / 2;
        void Step(double speed)
        {
            at += new Vector2d(speed * DuelSimulation.Dt, 0);
            body.Step(DuelSimulation.Dt, at, new Vector2d(speed, 0), Vector2d.AxisX);
        }
        for (int i = 0; i < 90; i++) Step(0);
        double standing = Belt(), lowest = standing;
        for (int i = 0; i < 90; i++) Step(4.5);
        for (int i = 0; i < 90; i++) { Step(0); lowest = Math.Min(lowest, Belt()); }
        Assert.InRange(standing - lowest, 0.045, 0.12);
        Assert.InRange(Belt() - standing, -0.01, 0.01);
    }

    [Fact]
    public void Running_the_sword_is_carried_ahead_and_low_and_clear_of_the_floor()
    {
        (Recorded Walk, Recorded Run) recorded;
        using (var file = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "100style.bin"))) recorded = Motions.Read(file);
        var body = new HunterMotion(Vector2d.Zero, recorded);
        var at = Vector2d.Zero;
        double lowest = 10;
        for (int i = 0; i < 240; i++)
        {
            // stands, then runs
            double speed = i < 60 ? 0 : 4.3;
            at += new Vector2d(speed * DuelSimulation.Dt, 0);
            body.Step(DuelSimulation.Dt, at, new Vector2d(speed, 0), Vector2d.AxisX);
            var blade = body.Blade;
            Assert.True(blade.x > 0.4 && blade.z < -0.2, $"the blade points ({blade.x:F2}, {blade.y:F2}, {blade.z:F2}) after {i} pictures");
            lowest = Math.Min(lowest, (body.Rig.Hand + blade * body.Rig.BladeLength).z);
        }
        Assert.True(lowest > 0.1, $"the point came down to {lowest:F2} m");
    }

    [Fact]
    public void Stopping_after_a_run_to_the_side_the_point_stays_off_the_floor()
    {
        (Recorded Walk, Recorded Run) recorded;
        using (var file = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "100style.bin"))) recorded = Motions.Read(file);
        var body = new HunterMotion(Vector2d.Zero, recorded);
        var at = Vector2d.Zero;
        double lowest = 10;
        for (int i = 0; i < 240; i++)
        {
            double speed = i < 120 ? 4.3 : 0;
            at += new Vector2d(0, -speed * DuelSimulation.Dt);
            body.Step(DuelSimulation.Dt, at, new Vector2d(0, -speed), Vector2d.AxisX);
            lowest = Math.Min(lowest, (body.Rig.Hand + body.Blade * body.Rig.BladeLength).z);
        }
        Assert.True(lowest > 0.05, $"the point came down to {lowest:F2} m");
    }

    [Fact]
    public void At_ease_standing_walking_running_and_turning_the_arms_stay_in_a_natural_range()
    {
        (Recorded Walk, Recorded Run) recorded;
        using (var file = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "100style.bin"))) recorded = Motions.Read(file);
        var body = new HunterMotion(Vector2d.Zero, recorded);
        var at = Vector2d.Zero;
        var aim = Vector2d.AxisX;
        for (int i = 0; i < 600; i++)
        {
            // stands, walks ahead, runs to the side, walks back, stands and turns round
            var velocity = i is > 90 and <= 180 ? new Vector2d(1.5, 0) : i is > 180 and <= 270 ? new Vector2d(0, -4.3) : i is > 270 and <= 360 ? new Vector2d(-1.5, 0) : Vector2d.Zero;
            if (i > 420) aim = Point((i - 420) * 2.0);
            at += velocity * DuelSimulation.Dt;
            body.Step(DuelSimulation.Dt, at, velocity, aim);
            var rig = body.Rig;
            Vector3d right = rig.Local(1, 0, 0) - rig.Local(0, 0, 0), ahead = rig.Local(0, 1, 0) - rig.Local(0, 0, 0);
            var sword = HunterArm.Right(rig, body.Bob, rig.Hand, body.Blade);
            var upper = (sword.Elbow - sword.Shoulder).Normalized;
            double outwards = Math.Asin(Math.Clamp(upper.Dot(right), -1, 1)) * 180 / Math.PI;
            Assert.True(outwards < 25, $"the upper arm stands {outwards:F0} degrees out after {i} pictures");
            // along the trunk, which leans into a run
            var down = (rig.Body(0, 0, 0.65) - rig.Body(0, 0, 1.10)).Normalized;
            Assert.True(upper.Dot(down) > 0.5, $"the upper arm does not hang after {i} pictures: {upper.Dot(down):F2}");
            var forearm = (sword.Wrist - sword.Elbow).Normalized;
            double wrist = Math.Acos(Math.Clamp(forearm.Dot((sword.Fist - sword.Wrist).Normalized), -1, 1)) * 180 / Math.PI;
            Assert.True(wrist < 35, $"the wrist is bent {wrist:F0} degrees after {i} pictures");
            Assert.True(body.Blade.z < -0.3, $"the point is not down after {i} pictures: {body.Blade.z:F2}");
            // the lantern hangs outside the body, on the left, not above the hip
            var lantern = HunterArm.Lantern(rig, rig.Local(0, 0.45, 0.95), 0);
            double beside = -(lantern - rig.Local(0, 0, lantern.z)).Dot(right);
            Assert.True(beside > 0.25 && lantern.z < 0.75, $"the lantern is {beside:F2} to the left at height {lantern.z:F2} after {i} pictures");
        }
    }

    [Theory]
    [InlineData(90)]
    [InlineData(-90)]
    public void Running_past_the_enemy_the_hips_turn_the_way_of_the_legs_and_the_shoulders_stay(double way)
    {
        (Recorded Walk, Recorded Run) recorded;
        using (var file = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "100style.bin"))) recorded = Motions.Read(file);
        var body = new HunterMotion(Vector2d.Zero, recorded);
        var at = Vector2d.Zero;
        double hips = 0, shoulders = 0;
        for (int i = 0; i < 180; i++)
        {
            var velocity = Point(way) * 4;
            at += velocity * DuelSimulation.Dt;
            body.Step(DuelSimulation.Dt, at, velocity, Point(0));
            if (i < 60) continue;
            hips += body.Rig.Pose.Hips / 120;
            shoulders += body.Rig.Pose.Twist / 120;
        }
        Assert.InRange(hips * Math.Sign(way), 0.5, 1.0);
        Assert.InRange(shoulders, -0.2, 0.2);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(100)]
    [InlineData(-135)]
    public void In_a_strike_the_visible_blade_is_where_the_rules_have_it(double aimed)
    {
        var p = new Play();
        var sides = new HashSet<int>();
        int seen = 0;
        for (int blow = 0; blow < 2; blow++)
        {
            for (int i = 0; i < 40; i++)
            {
                // the aim comes from elsewhere just before the blow
                p.Step(Vector2d.Zero, Point(i < 39 ? aimed + 90 : aimed));
            }
            for (int i = 0; i < 30; i++)
                p.Step(Vector2d.Zero, Point(aimed), strike: i == 0, check: () =>
                {
                    var s = p.Sim;
                    if (s.Swept == null) return;
                    double u = Math.Clamp((s.StateTime - DuelSimulation.StrikeWindup) / DuelSimulation.StrikeActive, 0.15, 1);
                    double edge = Angle(s.Aim) - (60 - 120 * u) * s.SwingSide * Math.PI / 180;
                    var tip = p.Body.Rig.Hand + p.Body.Blade * HunterMoves.BladeLong;
                    var out_ = tip.xy - s.Hunter;
                    Assert.True(Between(Angle(out_), edge) < 4, $"at {s.StateTime:F3} s the point is {Between(Angle(out_), edge):F1} degrees off");
                    Assert.InRange(out_.Length, 1.0, DuelSimulation.StrikeReach);
                    sides.Add(s.SwingSide);
                    seen++;
                });
        }
        Assert.Equal(2, sides.Count);
        Assert.True(seen >= 10, $"only {seen} pictures of a blow");
    }

    [Fact]
    public void In_a_cut_the_visible_blade_runs_along_the_drawn_stroke()
    {
        var p = new Play();
        for (int i = 0; i < 20; i++) p.Step(Vector2d.Zero, Point(0));
        for (int i = 0; i < 20; i++) p.Step(Vector2d.Zero, Point(-40 + 4 * i), cut: true);
        int seen = 0;
        for (int i = 0; i < 40; i++)
            p.Step(Vector2d.Zero, Point(36), check: () =>
            {
                var s = p.Sim;
                double u = (s.StateTime - DuelSimulation.CutWindup) / DuelSimulation.CutActive;
                if (s.State != HunterState.Cut || u < 0 || u > 1) return;
                var want = s.CutFrom + (s.CutTo - s.CutFrom) * u;
                var tip = p.Body.Rig.Hand + p.Body.Blade * HunterMoves.BladeLong;
                Assert.True(Between(Angle(tip.xy - s.Hunter), Angle(want)) < 4, $"at {s.StateTime:F3} s the point is off the stroke");
                seen++;
            });
        Assert.True(seen >= 3, $"only {seen} pictures of the cut");
    }

    [Fact]
    public void A_planted_foot_stays_put_and_the_legs_reach_the_feet()
    {
        var p = new Play();
        var dice = new Random(5);
        Vector2d move = Vector2d.Zero, aim = new(1, 0);
        var before = new[] { p.Body.Gait[0], p.Body.Gait[1] };
        int planted = 0;
        double worst = 0;
        for (int i = 0; i < 3000; i++)
        {
            if (i % 45 == 0)
            {
                move = i % 180 == 0 ? Vector2d.Zero : Point(dice.Next(360));
                aim = Point(dice.Next(360));
            }
            p.Step(move, aim, strike: i % 97 == 50, dodge: i % 211 == 100, check: () =>
            {
                for (int f = 0; f < 2; f++)
                {
                    var now = p.Body.Gait[f];
                    if (now.Planted && before[f].Planted)
                    {
                        Assert.True((now.At - before[f].At).Length < 1e-9 && now.Heading == before[f].Heading, $"foot {f} slid at picture {i}");
                        planted++;
                    }
                    if (now.Planted) worst = Math.Max(worst, p.Body.Rig.Hip(f).Distance(p.Body.Foot(f)) - HunterBody.Thigh - HunterBody.Shin);
                    before[f] = now;
                }
            });
        }
        Assert.True(planted > 2000, $"planted in only {planted} pictures");
        Assert.True(worst < 0.03, $"a planted foot is {worst:F3} m out of the leg's reach");
    }

    [Fact]
    public void One_move_gives_way_to_the_next_without_a_jump()
    {
        var p = new Play();
        for (int i = 0; i < 30; i++) p.Step(Vector2d.Zero, Point(0));
        var hand = p.Body.Pose.Hand;
        double worst = 0;
        for (int i = 0; i < 600; i++)
            p.Step(Vector2d.Zero, Point(0), strike: i % 23 == 0, dodge: i % 71 == 40, check: () =>
            {
                worst = Math.Max(worst, p.Body.Pose.Hand.Distance(hand));
                hand = p.Body.Pose.Hand;
            });
        // the blow itself crosses the body in six pictures
        Assert.True(worst < 0.35, $"the hand jumped {worst:F2} m in one picture");
    }

    [Fact]
    public void Off_a_ledge_the_feet_come_up_and_the_knees_take_the_landing()
    {
        var wall = VigilLevelGeometry.CreateObstacle(1, "rail", ObstacleKind.SolidWall, new Vector2d[] { new(15.4, 1), new(16, 1), new(16, 13), new(15.4, 13) }, 2.8);
        var outer = new Polygon2d(new Vector2d[] { new(0, 0), new(20, 0), new(20, 14), new(0, 14) });
        var room = new DuelRoom(outer, new[] { wall }, new Vector2d(17, 7), new Vector2d(3, 3)) { Ledge = new Ledge(new Segment2d(new Vector2d(16, 6), new Vector2d(16, 8)), -Vector2d.AxisX, 1.6, 1.5) };
        var sim = new DuelSimulation(room, 1, Array.Empty<DuelGhost>());
        var body = new HunterMotion(sim.Hunter);
        double Belt() => (body.Rig.Hip(0).z + body.Rig.Hip(1).z) / 2;
        void Step(Vector2d move)
        {
            sim.Step(new DuelInput { Move = move, Aim = sim.Hunter - Vector2d.AxisX * 3 });
            body.Act(sim);
            body.Step(DuelSimulation.Dt, sim.Hunter, sim.HunterVelocity, sim.Aim);
        }
        double standing = Belt(), tucked = 0, lowest = 10, jump = 0, last = body.Foot(0).z;
        bool fell = false;
        for (int i = 0; i < 120 && !(fell && sim.State != HunterState.Drop); i++)
        {
            Step(-Vector2d.AxisX);
            fell |= sim.State == HunterState.Drop;
            // the feet come up and go down again, they do not jump
            if (fell) jump = Math.Max(jump, Math.Abs(body.Foot(0).z - last));
            last = body.Foot(0).z;
            if (sim.State == HunterState.Drop) tucked = Math.Max(tucked, Math.Min(body.Foot(0).z, body.Foot(1).z) - HunterRig.Ankle);
        }
        Assert.True(fell, "never went over the edge");
        for (int i = 0; i < 90; i++)
        {
            Step(Vector2d.Zero);
            if (i < 20) lowest = Math.Min(lowest, Belt());
        }
        Assert.InRange(tucked, 0.15, 0.30);
        Assert.True(jump < 0.06, $"a foot jumped {jump:F2} m in one picture");
        Assert.True(standing - lowest > 0.15, $"the belt gave only {standing - lowest:F2} m");
        Assert.InRange(Belt(), standing - 0.04, standing + 0.04);
        for (int f = 0; f < 2; f++) Assert.InRange(body.Foot(f).z, HunterRig.Ankle - 1e-9, HunterRig.Ankle + 0.005);
    }
}
