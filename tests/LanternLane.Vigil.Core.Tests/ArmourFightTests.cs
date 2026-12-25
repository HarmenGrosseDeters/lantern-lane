using g3;
using LanternLane.Vigil.Core.Armour;
using Xunit;

namespace LanternLane.Vigil.Core.Tests;

/// <summary>The fast fight in which armour is the health display (docs/vigil/armour-trial.md).</summary>
public class ArmourFightTests
{
    private static double Look(ArmourFight s) => Math.Atan2(s.Guard.Position.y - s.Hunter.Position.y, s.Guard.Position.x - s.Hunter.Position.x);

    private static int Wins(int fights, Func<uint, ArmourBots> player) =>
        Enumerable.Range(1, fights).AsParallel().Count(i => ArmourBots.Play((uint)i, player).Won);

    [Fact]
    public void The_same_seed_plays_the_same_fight()
    {
        ArmourFight a = ArmourBots.Play(7, ArmourBots.Varied), b = ArmourBots.Play(7, ArmourBots.Varied);
        Assert.Equal((a.Time, a.Hp, a.Gone, a.Attacks), (b.Time, b.Hp, b.Gone, b.Attacks));
        Assert.True(a.Over);
    }

    [Fact]
    public void A_used_player_wins_most_fights_and_a_slow_one_more_than_a_third()
    {
        // bands wide enough for the number of fights; the measured shares are in the document
        Assert.InRange(Wins(60, ArmourBots.Varied), 39, 58);
        Assert.InRange(Wins(60, ArmourBots.Slow), 22, 48);
    }

    [Theory]
    [InlineData(SwiftHabit.Left)]
    [InlineData(SwiftHabit.Right)]
    [InlineData(SwiftHabit.Back)]
    [InlineData(SwiftHabit.Glare)]
    public void One_answer_again_and_again_loses(SwiftHabit habit) => Assert.InRange(Wins(100, s => ArmourBots.Always(s, habit)), 0, 40);

    [Theory]
    [InlineData(1.40)]
    [InlineData(0.50)]
    public void Hammering_one_place_loses(double height) => Assert.InRange(Wins(30, s => ArmourBots.Hammer(s, height)), 0, 6);

    [Theory]
    [InlineData(1.40)]
    [InlineData(1.72)]
    [InlineData(0.50)]
    public void Striking_one_place_loses_however_well_one_answers(double height) =>
        Assert.InRange(Enumerable.Range(1, 24).AsParallel().Count(i => ArmourBots.Play((uint)i, s => ArmourBots.SamePlace(s, height), limit: 120).Won), 0, 9);

    [Theory]
    [InlineData(SwiftHabit.Left)]
    [InlineData(SwiftHabit.Right)]
    [InlineData(SwiftHabit.Back)]
    [InlineData(SwiftHabit.Glare)]
    public void He_does_not_attack_more_often_once_he_has_learned(SwiftHabit habit)
    {
        // the time from the beginning of one attack to the next, where he knew the same all the while; the moment of understanding would only slow him
        List<double> before = new(), after = new();
        // what he does not know yet he shows best against a player who varies
        foreach (var player in new Func<uint, ArmourBots>[] { ArmourBots.Varied, s => ArmourBots.Always(s, habit) })
        for (uint seed = 1; seed <= 40; seed++)
        {
            double from = -1;
            bool knew = false;
            ArmourBots.Play(seed, player, watch: s =>
            {
                bool knows = s.Habits.Expects != SwiftHabit.None;
                if (knows != knew) (from, knew) = (-1, knows);
                // light in his eyes costs him time that he gets back by covering them: only his own pace is compared
                if (s.Events.Any(e => e.Kind == SwiftEventKind.Dazzled)) from = -1;
                if (!s.Events.Any(e => e.Kind == SwiftEventKind.Windup && e.Who == 1)) return;
                if (from >= 0) (knows ? after : before).Add(s.Time - from);
                from = s.Time;
            });
        }
        Assert.True(before.Count > 40 && after.Count > 40, $"{before.Count} and {after.Count} attacks");
        double Mean(List<double> l) => l.Sum() / l.Count;
        Assert.True(Mean(after) > 0.93 * Mean(before), $"{Mean(before):0.00} s before, {Mean(after):0.00} s after");
    }

    [Fact]
    public void Every_seed_plays()
    {
        // the one seed whose number came out as nothing
        Assert.True(ArmourBots.Play(4050964655, ArmourBots.Varied).Attacks > 0);
    }

    [Fact]
    public void His_attacks_never_change_their_time_whatever_he_has_learned()
    {
        var before = new Dictionary<SwiftBlow, HashSet<int>>();
        var after = new Dictionary<SwiftBlow, HashSet<int>>();
        for (uint seed = 1; seed <= 12; seed++)
        {
            int since = 0;
            ArmourBots.Play(seed, s => ArmourBots.Always(s, SwiftHabit.Left), watch: s =>
            {
                if (s.Hold == 0) since++;
                foreach (var e in s.Events)
                {
                    if (e.Kind == SwiftEventKind.Windup && e.Who == 1) since = 0;
                    if (e.Kind != SwiftEventKind.Swing || e.Who != 1) continue;
                    var into = s.Habits.Expects == SwiftHabit.None ? before : after;
                    if (!into.TryGetValue(s.Guard.Blow, out var times)) into[s.Guard.Blow] = times = new();
                    times.Add(since);
                }
            });
        }
        Assert.Equal(4, after.Count);
        foreach (var (blow, times) in after)
        {
            // one step more or less where a hit has held both still for a moment
            Assert.InRange(times.Max() - times.Min(), 0, 1);
            Assert.InRange(times.Max(), before[blow].Min() - 1, before[blow].Max() + 1);
        }
    }

    [Fact]
    public void He_learns_after_three_answers_alike_and_forgets_when_the_hunter_varies()
    {
        var h = new SwiftHabits();
        h.Answered(SwiftHabit.Left);
        h.Answered(SwiftHabit.Left);
        Assert.Null(h.New);
        h.Answered(SwiftHabit.Left);
        Assert.Equal(SwiftHabit.Left, h.New!.Value.Habit);
        h.Take();
        Assert.False(h.Forgets());
        h.Answered(SwiftHabit.Right);
        h.Answered(SwiftHabit.Back);
        Assert.False(h.Forgets());
        h.Answered(SwiftHabit.Right);
        Assert.True(h.Forgets());
        Assert.Equal(SwiftHabit.None, h.Expects);
    }

    [Fact]
    public void Every_hit_on_him_leaves_something_to_see()
    {
        int hits = 0, taken = 0;
        for (uint seed = 1; seed <= 6; seed++)
        {
            var (dents, light, off) = (0, 0.0, 0);
            ArmourBots.Play(seed, ArmourBots.Varied, watch: s =>
            {
                var now = (Dents: s.Plates.Sum(p => p.Dents.Count), Light: s.Gone, Off: s.Plates.Count(p => p.Off));
                foreach (var e in s.Events)
                {
                    if (e.Kind == SwiftEventKind.PlateOff) taken++;
                    if (e.Kind is not (SwiftEventKind.Dent or SwiftEventKind.Torn or SwiftEventKind.PlateOff or SwiftEventKind.Wound)) continue;
                    hits++;
                    Assert.True(now.Dents > dents || now.Light > light || now.Off > off, $"{e.Kind} on {e.Part} changed nothing");
                }
                (dents, light, off) = now;
            });
        }
        Assert.True(hits > 60);
        Assert.True(taken > 12);
    }

    [Fact]
    public void A_plate_is_dented_then_torn_then_taken_off_by_the_heavy_cut()
    {
        var kinds = new List<SwiftEventKind>();
        for (uint seed = 1; seed <= 4; seed++)
        {
            var plates = new Dictionary<Plate, List<SwiftEventKind>>();
            ArmourBots.Play(seed, ArmourBots.Varied, watch: s =>
            {
                foreach (var e in s.Events)
                {
                    if (e.Kind is not (SwiftEventKind.Dent or SwiftEventKind.Torn or SwiftEventKind.PlateOff or SwiftEventKind.Wound)) continue;
                    var plate = PlateShapes.On(e.Part);
                    if (!plates.TryGetValue(plate, out var list)) plates[plate] = list = new();
                    list.Add(e.Kind);
                }
            });
            foreach (var list in plates.Values)
            {
                int torn = list.IndexOf(SwiftEventKind.Torn), off = list.IndexOf(SwiftEventKind.PlateOff), wound = list.IndexOf(SwiftEventKind.Wound);
                if (off >= 0) Assert.InRange(torn, 0, off - 1);
                if (wound >= 0) Assert.InRange(off, 0, wound - 1);
            }
            kinds.AddRange(plates.Values.SelectMany(l => l));
        }
        Assert.Contains(SwiftEventKind.PlateOff, kinds);
        Assert.Contains(SwiftEventKind.Wound, kinds);
    }

    [Fact]
    public void A_dodge_protects_only_because_the_blade_passes_by()
    {
        // whoever dodges too early or the wrong way is hit in the middle of it
        int hurt = 0;
        bool dodging = false;
        for (uint seed = 1; seed <= 30; seed++)
            ArmourBots.Play(seed, ArmourBots.Slow, watch: s =>
            {
                if (dodging && s.Events.Any(e => e.Kind == SwiftEventKind.HunterHurt)) hurt++;
                dodging = s.Hunter.State == SwiftState.Dodge;
            });
        Assert.True(hurt > 0);
    }

    [Fact]
    public void No_light_is_taken_twice_and_a_sword_arm_without_light_drops_the_sword()
    {
        bool lost = false;
        for (uint seed = 1; seed <= 60 && !lost; seed++)
        {
            var dark = new HashSet<Plate>();
            ArmourBots.Play(seed, ArmourBots.Varied, watch: s =>
            {
                foreach (var e in s.Events)
                {
                    // a blade goes through a part that is open and has no light left
                    if (e.Kind == SwiftEventKind.Wound) Assert.DoesNotContain(PlateShapes.On(e.Part), dark);
                    if (e.Kind != SwiftEventKind.WeaponLost) continue;
                    lost = true;
                    Assert.True(s[Plate.ArmR].Dark);
                    Assert.False(s.Armed);
                }
                dark = Enum.GetValues<Plate>().Where(p => s[p] is { Off: true, Dark: true }).ToHashSet();
            });
        }
        Assert.True(lost);
    }

    [Fact]
    public void Nobody_leaves_the_floor_or_stands_in_a_pillar()
    {
        for (uint seed = 1; seed <= 8; seed++)
            ArmourBots.Play(seed, ArmourBots.Slow, watch: s =>
            {
                foreach (var f in new[] { s.Hunter, s.Guard })
                {
                    Assert.True(s.Room.Outer.Contains(f.Position));
                    Assert.DoesNotContain(s.Room.Pillars, p => p.Contains(f.Position));
                }
            });
    }

    [Fact]
    public void The_light_dazzles_only_just_before_the_blow_and_only_when_it_points_at_his_eyes()
    {
        Assert.True(Dazzled(late: true, off: 0));
        Assert.False(Dazzled(late: false, off: 0));
        Assert.False(Dazzled(late: true, off: 0.6));

        static bool Dazzled(bool late, double off)
        {
            var s = new ArmourFight(3);
            bool pressed = false;
            for (int i = 0; i < 1200; i++)
            {
                var g = s.Guard;
                // his slowest blow: of a quick one the whole wind-up is late enough
                bool now = !pressed && g.State == SwiftState.Windup && g.Blow == SwiftBlow.Chop && (late ? g.Data!.Windup - g.Timer < 0.30 : g.Timer < 0.03);
                s.Step(new SwiftInput(Vector2d.Zero, Look(s) + off, 1.6, Glare: now));
                pressed |= now;
                if (s.Events.Any(e => e.Kind == SwiftEventKind.Dazzled)) return true;
                if (pressed && s.Events.Any(e => e.Kind == SwiftEventKind.Swing && e.Who == 1)) return false;
            }
            return false;
        }
    }
}
