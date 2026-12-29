using g3;
using LanternLane.Vigil.Core.Clash;
using Xunit;

namespace LanternLane.Vigil.Core.Tests;

/// <summary>What docs/vigil/clash-trial.md promises about the duel.</summary>
public sealed class ClashFightTests
{
    private static double Wins(ClashHabit habit, int fights = 200)
    {
        int won = 0;
        Parallel.For(0, fights, i => { if (ClashBot.Play(habit, (uint)i + 1).Won) Interlocked.Increment(ref won); });
        return 100.0 * won / fights;
    }

    [Theory]
    [InlineData(ClashHabit.Good, 65, 90)]
    [InlineData(ClashHabit.Slow, 20, 50)]
    public void Varied_play_wins_often_enough_and_not_always(ClashHabit habit, double least, double most) => Assert.InRange(Wins(habit), least, most);

    [Theory]
    [InlineData(ClashHabit.OnlyStrike)]
    [InlineData(ClashHabit.OnlyHeavy)]
    [InlineData(ClashHabit.OnlyGuard)]
    [InlineData(ClashHabit.HammerGuard)]
    [InlineData(ClashHabit.HopAndStrike)]
    [InlineData(ClashHabit.HopDashInTurn)]
    [InlineData(ClashHabit.DashAndStrike)]
    [InlineData(ClashHabit.ThrustOnly)]
    public void One_thing_again_and_again_does_not_win(ClashHabit habit) => Assert.InRange(Wins(habit), 0, 40);

    /// <summary>
    /// Two fights are the same up to some step, then the keys differ. The guard must go on doing exactly the same until his eyes can have seen it.
    /// </summary>
    [Fact]
    public void The_guard_never_answers_a_key()
    {
        var others = new[]
        {
            new ClashKeys(Strike: true), new ClashKeys(Guard: true), new ClashKeys(Walk: 1, Dodge: true), new ClashKeys(Walk: -1, Dodge: true), new ClashKeys(Heal: true), new ClashKeys(Walk: -1)
        };
        int compared = 0, later = 0;
        for (uint seed = 1; seed <= 12; seed++)
            for (int at = 40; at < 900; at += 37)
            {
                var other = others[(at + seed) % others.Length];
                var (a, b) = (new ClashFight(seed), new ClashFight(seed));
                var (one, two) = (new ClashBot(ClashHabit.Good, seed), new ClashBot(ClashHabit.Good, seed));
                for (int i = 0; i < at && !a.Over; i++) { a.Pass(one.Next(a)); b.Pass(two.Next(b)); }
                if (a.Over) break;
                for (int i = 0; i < Mind.Late + 30; i++)
                {
                    a.Pass(default);
                    b.Pass(other);
                    // what touches him he feels at once, and what pushes him moves him
                    if (a.Events.Concat(b.Events).Any(Touches) || Apart(a) < ClashFight.Between + 0.02 || Apart(b) < ClashFight.Between + 0.02) break;
                    bool same = a.Guard.Clip == b.Guard.Clip && a.Guard.Side == b.Guard.Side && a.Guard.X == b.Guard.X && a.Guard.Time == b.Guard.Time;
                    if (i < Mind.Late) { Assert.True(same, $"seed {seed}, step {at}: he answered after {i} steps"); compared++; }
                    else if (!same) { later++; break; }
                }
            }
        Assert.True(compared > 1000, $"only {compared} steps were compared");
        Assert.True(later > 10, "he never answered at all, so the test shows nothing");
        static double Apart(ClashFight f) => Math.Abs(f.Hunter.X - f.Guard.X);
        static bool Touches(ClashEvent e) => e.What is not (ClashHappened.Swing or ClashHappened.HeavySwing or ClashHappened.Dodged or ClashHappened.Windup or ClashHappened.Charged or ClashHappened.Healed
            or ClashHappened.Learned or ClashHappened.Landed or ClashHappened.Riposte or ClashHappened.PropShattered or ClashHappened.WeaponSwitched);
    }

    [Fact]
    public void His_blows_can_be_seen_coming()
    {
        foreach (var blow in GuardMoves.Blows) Assert.True(blow.Clip.Active.From >= (blow == GuardMoves.Back ? 0.32 : 0.42), blow.Clip.Name);
    }

    /// <summary>He strikes at a hunter who stands still; the button goes down so many seconds before the blade is there.</summary>
    [Theory]
    [InlineData(0.08, ClashHappened.Parried)]
    [InlineData(0.35, ClashHappened.Held)]
    [InlineData(-1, ClashHappened.Hurt)]
    public void A_guard_throws_back_only_in_its_first_moment(double early, ClashHappened expected)
    {
        int seen = 0;
        for (uint seed = 1; seed <= 30; seed++)
        {
            var f = new ClashFight(seed);
            // first without any key, to learn when the first blow lands
            while (!f.Events.Any(e => e.What is ClashHappened.Hurt or ClashHappened.Rammed) && f.Clock < 20) f.Pass(default);
            if (!f.Events.Any(e => e.What == ClashHappened.Hurt)) continue;
            double lands = f.Clock;
            f = new ClashFight(seed);
            var what = new List<ClashHappened>();
            while (f.Clock < lands + 0.12 && what.Count == 0)
            {
                f.Pass(new ClashKeys(Guard: early > 0 && f.Clock > lands - early));
                what.AddRange(f.Events.Select(e => e.What).Where(w => w is ClashHappened.Parried or ClashHappened.Held or ClashHappened.Hurt));
            }
            Assert.Equal(expected, Assert.Single(what));
            seen++;
        }
        Assert.True(seen >= 10, $"only {seen} blows");
    }

    [Fact]
    public void The_same_seed_and_keys_make_the_same_fight() => Assert.Equal(ClashBot.Play(ClashHabit.Good, 7), ClashBot.Play(ClashHabit.Good, 7));

    [Fact]
    public void Feet_that_carry_do_not_slide_and_no_movement_jumps()
    {
        for (uint seed = 1; seed <= 6; seed++)
        {
            var f = new ClashFight(seed);
            var bot = new ClashBot(ClashHabit.Good, seed);
            while (!f.Over && f.Clock < 60)
            {
                var keys = bot.Next(f);
                f.Pass(keys);
                if (f.Frozen) continue;
                foreach (var who in new[] { f.Hunter, f.Guard })
                {
                    if (who.Now.Of(Part.Own) <= 0 && who.Before.Of(Part.Own) <= 0)
                        foreach (var (was, now) in new[] { (who.FeetBefore.Near, who.Feet.Near), (who.FeetBefore.Far, who.Feet.Far) })
                            if (!was.Steps && !now.Steps) Assert.Equal(was.X, now.X, 9);
                    // seen from the figure itself, so that turning round does not count
                    var (a, b) = (Body.Of(who.Before, who.Build), Body.Of(who.Now, who.Build));
                    Assert.True(a.Hand.Distance(b.Hand) < 0.45, $"seed {seed} at {f.Clock:F2}: the hand jumps {a.Hand.Distance(b.Hand):F2} m in {who.Clip.Name}");
                    Assert.True(a.Hip.Distance(b.Hip) < 0.20, $"seed {seed} at {f.Clock:F2}: the hips jump {a.Hip.Distance(b.Hip):F2} m in {who.Clip.Name}");
                    Assert.True(b.Tip.y > -0.12, $"seed {seed} at {f.Clock:F2}: the blade is {-b.Tip.y:F2} m in the ground in {who.Clip.Name}");
                }
            }
        }
    }

    [Fact]
    public void A_blade_that_passes_between_two_steps_still_hits()
    {
        var body = Body.Of(HunterMoves.Stand.At(0), Build.Hunter).At(0, 1);
        Assert.True(body.From(new Vector2d(-2, 1.2), new Vector2d(2, 1.2)) < 0);
        Assert.True(body.From(new Vector2d(0.6, 1.2), new Vector2d(2, 1.2)) > 0);
        Assert.Equal(0, Body.Apart(new(0, 0), new(1, 1), new(0, 1), new(1, 0)));
        Assert.Equal(1, Body.Apart(new(0, 0), new(1, 0), new(0, 1), new(1, 1)), 12);
    }

    [Fact]
    public void Parry_then_strike_fires_riposte_and_chain_parry_increments()
    {
        bool sawRiposte = false, sawChain = false;
        for (uint seed = 1; seed <= 40 && !(sawRiposte && sawChain); seed++)
        {
            var f = new ClashFight(seed);
            var bot = new ClashBot(ClashHabit.ParryOnly, seed);
            bool struckAfterParry = false;
            for (int i = 0; i < 60 * 35 && !f.Over; i++)
            {
                var keys = bot.Next(f);
                if (f.Hunter.Act == Act.Parry && !struckAfterParry)
                {
                    keys = keys with { Strike = true };
                    struckAfterParry = true;
                }
                else if (f.Hunter.Act != Act.Parry) struckAfterParry = false;
                f.Pass(keys);
                if (f.Events.Any(e => e.What == ClashHappened.Riposte)) sawRiposte = true;
                if (f.Events.Any(e => e.What == ClashHappened.Parried && e.Much >= 2)) sawChain = true;
            }
        }
        Assert.True(sawRiposte, "Expected at least one Parry-Riposte counter");
        Assert.True(sawChain, "Expected at least one escalating chain parry");
    }

    [Fact]
    public void Forward_dash_into_ram_triggers_deflected_counter()
    {
        bool sawDeflected = false;
        for (uint seed = 1; seed <= 60 && !sawDeflected; seed++)
        {
            var f = new ClashFight(seed);
            for (int i = 0; i < 60 * 40 && !f.Over && !sawDeflected; i++)
            {
                var g = f.Guard;
                int toward = g.X >= f.Hunter.X ? 1 : -1;
                bool ramSoon = g.Blow is { Rams: true } && g.Time >= g.Blow.Clip.Active.From - 0.14 && g.Time <= g.Blow.Clip.Active.To + 0.05;
                var keys = ramSoon
                    ? new ClashKeys(Walk: toward, Dodge: true)
                    : new ClashKeys(Walk: Math.Abs(g.X - f.Hunter.X) > 2.2 ? toward : 0, Guard: true);
                f.Pass(keys);
                if (f.Events.Any(e => e.What == ClashHappened.Deflected)) sawDeflected = true;
            }
        }
        Assert.True(sawDeflected, "Expected forward dash into Ram to trigger Deflected");
    }

    [Fact]
    public void Heavy_hit_near_boiler_triggers_wall_slam()
    {
        var f = new ClashFight(1) { Practice = true };
        f.Guard.X = ClashFight.Left + 0.6;
        f.Guard.Side = 1;
        f.Hunter.X = f.Guard.X + 1.45;
        f.Hunter.Side = -1;
        f.Guard.Begin(Act.Stand, GuardMoves.Stand);
        f.Hunter.Begin(Act.Strike, HunterMoves.Heavy.Clip, HunterMoves.Heavy);
        bool sawSlam = false;
        for (int i = 0; i < 30; i++)
        {
            f.Pass(default);
            if (f.Events.Any(e => e.What == ClashHappened.Slammed && e.Much < 0)) sawSlam = true;
        }
        Assert.True(sawSlam, "Expected heavy hit near left boiler to trigger Slammed with wallKind = -1");
    }

    [Fact]
    public void Heavy_blows_shatter_cellar_props_deterministically()
    {
        static int[] Run(uint seed)
        {
            var f = new ClashFight(seed) { Practice = true };
            f.Hunter.X = 4.0;
            f.Hunter.Side = 1;
            f.Guard.X = 5.2;
            f.Guard.Side = -1;
            f.Hunter.Begin(Act.Strike, HunterMoves.Heavy.Clip, HunterMoves.Heavy);
            for (int i = 0; i < 40; i++) f.Pass(default);
            return f.Props.Where(p => p.Broken).Select(p => p.Id).ToArray();
        }
        var a = Run(3);
        var b = Run(3);
        Assert.NotEmpty(a);
        Assert.Equal(a, b);
    }

    [Fact]
    public void Mind_reports_specific_learned_habit()
    {
        var mind = new Mind(1);
        Custom? learned = null;
        for (int i = 0; i < 12 && learned is null; i++)
        {
            mind.Next(new Seen(6, 1, 0, Act.Guard, 0.05, 0), new Own(8, -1, Act.Stand, 0, true, false, Outcome.Parried, 1, false, 4, 0));
            if (mind.JustLearned) learned = mind.LearnedHabit;
        }
        Assert.Equal(Custom.Parries, learned);
    }

    [Fact]
    public void Stolen_flame_rally_recovers_part_of_damage_on_counter_and_expires_otherwise()
    {
        // Case 1: counter hit reclaims stolen flame
        var f = new ClashFight(1) { Practice = true };
        while (f.RallyPool <= 0 && f.Clock < 20) f.Pass(default);
        Assert.True(f.RallyPool > 0, "Expected Guard hit to steal flame into RallyPool");
        double hpAfterHit = f.Hunter.Hp;
        f.Hunter.X = f.Guard.X - 1.2;
        f.Hunter.Side = 1;
        f.Guard.Begin(Act.Stand, GuardMoves.Stand);
        f.Hunter.Begin(Act.Strike, HunterMoves.Heavy.Clip, HunterMoves.Heavy);
        bool reclaimed = false;
        for (int i = 0; i < 30; i++)
        {
            f.Pass(default);
            if (f.Events.Any(e => e.What == ClashHappened.FlameReclaimed)) reclaimed = true;
        }
        Assert.True(reclaimed, "Expected counter hit to reclaim stolen flame");
        Assert.True(f.Hunter.Hp > hpAfterHit, "Expected Hunter HP to recover on rally reclaim");

        // Case 2: ignoring rally lets it expire cleanly
        var f2 = new ClashFight(1) { Practice = true };
        while (f2.RallyPool <= 0 && f2.Clock < 20) f2.Pass(default);
        Assert.True(f2.RallyPool > 0);
        f2.Hunter.X = ClashFight.Left;
        f2.Guard.X = ClashFight.Right;
        for (int i = 0; i < 60 * 4; i++) f2.Pass(new ClashKeys(Walk: -1));
        Assert.Equal(0, f2.RallyPool);
    }

    [Fact]
    public void Halberd_stance_obeys_foot_and_joint_smoothness_and_ground_clearance()
    {
        for (uint seed = 1; seed <= 6; seed++)
        {
            var f = new ClashFight(seed, weapon: WeaponKind.Halberd);
            var bot = new ClashBot(ClashHabit.Good, seed);
            while (!f.Over && f.Clock < 60)
            {
                f.Pass(bot.Next(f));
                if (f.Frozen) continue;
                var h = f.Hunter;
                if (h.Now.Of(Part.Own) <= 0 && h.Before.Of(Part.Own) <= 0)
                    foreach (var (was, now) in new[] { (h.FeetBefore.Near, h.Feet.Near), (h.FeetBefore.Far, h.Feet.Far) })
                        if (!was.Steps && !now.Steps) Assert.Equal(was.X, now.X, 9);
                var (a, b) = (Body.Of(h.Before, h.Build, h.BladeScale), Body.Of(h.Now, h.Build, h.BladeScale));
                Assert.True(a.Hand.Distance(b.Hand) < 0.45, $"halberd seed {seed}: hand jump {a.Hand.Distance(b.Hand):F2} m in {h.Clip.Name}");
                Assert.True(a.Hip.Distance(b.Hip) < 0.20, $"halberd seed {seed}: hip jump {a.Hip.Distance(b.Hip):F2} m in {h.Clip.Name}");
                Assert.True(b.Tip.y > -0.12, $"halberd seed {seed}: tip {-b.Tip.y:F2} m in ground in {h.Clip.Name}");
            }
        }
    }

    [Theory]
    [InlineData(ClashHabit.Good, 65, 90)]
    [InlineData(ClashHabit.OnlyStrike, 0, 40)]
    [InlineData(ClashHabit.OnlyHeavy, 0, 40)]
    public void Halberd_stance_is_balanced(ClashHabit habit, double least, double most)
    {
        int won = 0;
        const int fights = 200;
        Parallel.For(0, fights, i => { if (ClashBot.Play(habit, (uint)i + 1, weapon: WeaponKind.Halberd).Won) Interlocked.Increment(ref won); });
        Assert.InRange(100.0 * won / fights, least, most);
    }

    [Fact]
    public void Weapon_switch_is_deterministic_and_does_not_leak_to_guard()
    {
        var a = new ClashFight(4);
        var b = new ClashFight(4);
        for (int i = 0; i < 60; i++) { a.Pass(default); b.Pass(default); }
        a.Pass(default);
        b.Pass(new ClashKeys(SwitchWeapon: true));
        Assert.Equal(WeaponKind.Halberd, b.Weapon);
        for (int i = 0; i < Mind.Late - 1; i++)
        {
            a.Pass(default);
            b.Pass(default);
            Assert.Equal(a.Guard.Clip, b.Guard.Clip);
            Assert.Equal(a.Guard.X, b.Guard.X);
            Assert.Equal(a.Guard.Time, b.Guard.Time);
        }
    }
}
