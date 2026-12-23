using g3;
using LanternLane.Vigil.Core.Duel;
using LanternLane.Vigil.Godot.Room3D;
using Xunit;

namespace LanternLane.Vigil.Core.Tests;

/// <summary>The armoured verger's body beside a real fight: planted feet do not slide, the legs reach, the weight comes late.</summary>
public class KusterMotionTests
{
    private static DuelGhost Verger() => new() { Id = 1, Kind = GhostKind.Warden, Radius = 0.7, MaxHp = 100 };

    [Fact]
    public void Through_a_fight_the_feet_stay_put_and_the_body_does_not_jump()
    {
        var room = DuelRooms.All.Count - 1;
        var sim = DuelRooms.All[room].Enter(3);
        var ghost = sim.Ghosts.First(g => g.Kind == GhostKind.Warden);
        var body = new KusterMotion(ghost);
        var dice = new Random(5);
        var notes = new Dictionary<string, double>();
        var before = new[] { body.Gait[0], body.Gait[1] };
        var shoulder = body.Shoulder(0);
        int planted = 0, attacks = 0;
        double out_ = 0, jump = 0;
        for (int i = 0; i < 3600 && !sim.Lost && !sim.Won; i++)
        {
            sim.Step(DuelBots.Adapting(sim, dice, notes));
            body.Step(DuelSimulation.Dt, ghost);
            if (ghost.Mood == GhostMood.Attack) attacks++;
            for (int f = 0; f < 2; f++)
            {
                var now = body.Gait[f];
                if (now.Planted && before[f].Planted)
                {
                    Assert.True((now.At - before[f].At).Length < 1e-9, $"foot {f} slid at picture {i}");
                    planted++;
                }
                if (now.Planted) out_ = Math.Max(out_, body.Hip(f).Distance(body.Foot(f)) - KusterMotion.Thigh - KusterMotion.Shin);
                before[f] = now;
            }
            jump = Math.Max(jump, body.Shoulder(0).Distance(shoulder));
            shoulder = body.Shoulder(0);
        }
        Assert.True(planted > 500, $"planted in only {planted} pictures");
        Assert.True(attacks > 0, "he never struck");
        Assert.True(out_ < 0.08, $"a planted foot is {out_:F3} m out of the leg's reach");
        Assert.True(jump < 0.30, $"a shoulder jumped {jump:F2} m in one picture");
    }

    [Fact]
    public void The_weight_comes_after_the_wind_up_and_swings_past()
    {
        var g = Verger();
        var body = new KusterMotion(g);
        g.Attack = GhostAttack.Sweep;
        g.Mood = GhostMood.Windup;
        double Step(double seconds)
        {
            for (double t = 0; t < seconds; t += DuelSimulation.Dt)
            {
                g.Timer += DuelSimulation.Dt;
                body.Step(DuelSimulation.Dt, g);
            }
            return body.Pose.Twist;
        }
        double early = Step(0.10), full = Step(GhostAttack.Sweep.Windup - 0.10);
        // he has hardly begun after a tenth of a second, and is wound against the blow when it falls
        Assert.True(Math.Abs(early) < 0.08, $"wound {early:F2} at once");
        Assert.True(full < -0.55, $"wound only {full:F2}");
        g.Mood = GhostMood.Attack;
        g.Timer = 0;
        double just = Step(DuelSimulation.Dt * 2);
        Assert.True(just < 0, "the shoulders turned at once, without weight");
        g.Mood = GhostMood.Recover;
        double peak = 0;
        for (int i = 0; i < 60; i++) peak = Math.Max(peak, Step(DuelSimulation.Dt));
        Assert.True(peak > KusterMotion.Wanted(g, 0).Twist + 0.02, "nothing swings past");
    }

    [Fact]
    public void Running_up_a_stair_every_planted_foot_stands_on_its_step()
    {
        // steps 18 cm high and 30 cm deep, climbed northwards with his back to the camera
        static double Stair(Vector2d p) => Math.Clamp(Math.Floor(p.y / 0.30), 0, 20) * 0.18;
        var g = Verger();
        g.Heading = Math.PI / 2;
        var body = new KusterMotion(g);
        int planted = 0;
        double out_ = 0;
        for (int i = 0; i < 240; i++)
        {
            g.Position = new Vector2d(0, -1 + 2.0 * i * DuelSimulation.Dt);
            body.Step(DuelSimulation.Dt, g, Stair);
            for (int f = 0; f < 2; f++)
                if (body.Gait[f].Planted && i > 30)
                {
                    Assert.Equal(Stair(body.Gait[f].At) + 0.10, body.Foot(f).z, 6);
                    out_ = Math.Max(out_, body.Hip(f).Distance(body.Foot(f)) - KusterMotion.Thigh - KusterMotion.Shin);
                    planted++;
                }
        }
        Assert.True(planted > 50, $"planted in only {planted} pictures");
        Assert.True(out_ < 0.12, $"a planted foot is {out_:F3} m out of the leg's reach");
        Assert.True(body.Head.z > 3, $"his head is only {body.Head.z:F2} m up");
    }

    [Theory]
    [InlineData(1.0, 1)]
    [InlineData(2.0, 1)]
    [InlineData(4.0, 1)]
    [InlineData(1.0, -1)]
    [InlineData(2.0, -1)]
    [InlineData(4.0, -1)]
    public void On_a_stair_the_body_does_not_jerk_and_no_foot_goes_through_a_step(double speed, int up)
    {
        static double Stair(Vector2d p) => Math.Clamp(Math.Floor(p.y / 0.30), 0, 20) * 0.18;
        var g = Verger();
        g.Heading = up * Math.PI / 2;
        double start = up > 0 ? -1 : 7;
        g.Position = new Vector2d(0, start);
        var body = new KusterMotion(g);
        var shoulder = body.Shoulder(0);
        double jerk = 0, into = 0;
        for (int i = 0; i * speed * DuelSimulation.Dt < 8; i++)
        {
            g.Position = new Vector2d(0, start + up * speed * i * DuelSimulation.Dt);
            body.Step(DuelSimulation.Dt, g, Stair);
            if (i > 30)
            {
                jerk = Math.Max(jerk, Math.Abs(body.Shoulder(0).z - shoulder.z));
                for (int f = 0; f < 2; f++) into = Math.Max(into, Stair(body.Gait[f].At) + 0.10 - body.Foot(f).z);
            }
            shoulder = body.Shoulder(0);
        }
        // the stair itself takes him 4 cm up or down per picture at the fastest
        Assert.True(jerk < 0.10, $"the shoulders jumped {jerk:F2} m in one picture");
        Assert.True(into < 0.01, $"a foot was {into:F2} m inside a step");
    }
}
