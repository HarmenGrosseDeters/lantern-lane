using g3;
using LanternLane.Vigil.Core.Exact;
using Xunit;

namespace LanternLane.Vigil.Core.Tests;

/// <summary>Where a blade went in stays on the body, and the lantern's light on the edge.</summary>
public class DuelCutTests
{
    private static (ExactDuel Duel, ExactEvent Hit) Strike(BlowKind blow, double apart, bool kindle = false)
    {
        var d = new ExactDuel(apart);
        d.Step(new Intent(Kindle: kindle), new());
        for (int i = 0; i < 120; i++)
        {
            d.Step(new Intent(Blow: i == 0 ? blow : BlowKind.None), new());
            foreach (var e in d.Events)
                if (e.Kind == ExactEventKind.Hit) return (d, e);
        }
        throw new InvalidOperationException("no hit");
    }

    [Theory]
    [InlineData(BlowKind.High, 1.3)]
    [InlineData(BlowKind.Low, 1.3)]
    [InlineData(BlowKind.Chop, 1.3)]
    [InlineData(BlowKind.Thrust, 1.6)]
    public void A_cut_lies_on_the_surface_of_the_part_that_was_hit(BlowKind blow, double apart)
    {
        var (d, hit) = Strike(blow, apart);
        var cut = Assert.Single(d.Fighters[1].Cuts);
        Assert.Equal(hit.Part, cut.Part);
        var (head, tail) = d.Fighters[1].Body.Bones[(int)cut.Part];
        double widest = Math.Max(Body.Radius[(int)cut.Part].From, Body.Radius[(int)cut.Part].To);
        Assert.All(cut.On(d.Fighters[1].Body), p =>
            Assert.InRange(Math.Sqrt(new Segment3d(head, tail).DistanceSquared(p)), 0, widest * 1.05));
        // a sweep draws a line, not a dot
        if (blow != BlowKind.Thrust) Assert.True(cut.Line.Length > 1, $"{cut.Line.Length} points");
    }

    [Fact]
    public void A_cut_goes_with_the_body_and_is_gone_after_a_while()
    {
        var (d, _) = Strike(BlowKind.High, 1.3);
        var cut = d.Fighters[1].Cuts[0];
        var before = cut.On(d.Fighters[1].Body)[0];
        double x = d.Fighters[1].X;
        for (int i = 0; i < 120; i++) d.Step(new(), new Intent(Walk: -1));
        var after = d.Fighters[1].Cuts[0].On(d.Fighters[1].Body)[0];
        Assert.InRange(after.x - before.x - (d.Fighters[1].X - x), -0.2, 0.2);
        Assert.True(after.x - before.x > 0.8);
        for (int i = 0; i < 60 * 20; i++) d.Step(new(), new());
        Assert.Empty(d.Fighters[1].Cuts);
    }

    [Fact]
    public void The_lantern_lights_three_blows_and_their_cuts()
    {
        Assert.False(Strike(BlowKind.High, 1.3).Duel.Fighters[1].Cuts[0].Bright);
        Assert.True(Strike(BlowKind.High, 1.3, kindle: true).Duel.Fighters[1].Cuts[0].Bright);
        var d = new ExactDuel(3);
        d.Step(new Intent(Kindle: true), new());
        var bright = new List<bool>();
        for (int blow = 0; blow < 5; blow++)
        {
            d.Step(new Intent(Blow: BlowKind.High), new());
            bright.Add(d.Fighters[0].Bright);
            for (int i = 0; i < 100; i++) d.Step(new(), new());
        }
        Assert.Equal(new[] { true, true, true, false, false }, bright.ToArray());
    }

    // a blow that ends deep in a ducked head still leaves its mark on the skin, not inside
    [Fact]
    public void A_cut_is_never_inside_the_part()
    {
        var d = new ExactDuel(1.79);
        for (int i = 0; i < 120 && d.Fighters[1].Cuts.Count == 0; i++) d.Step(new Intent(Blow: i == 0 ? BlowKind.Chop : BlowKind.None), new Intent(Duck: true));
        var cut = Assert.Single(d.Fighters[1].Cuts);
        var (head, tail) = d.Fighters[1].Body.Bones[(int)cut.Part];
        Assert.All(cut.On(d.Fighters[1].Body), p => Assert.True(Math.Sqrt(new Segment3d(head, tail).DistanceSquared(p)) > 0.5 * Body.Radius[(int)cut.Part].To));
    }

    [Fact]
    public void A_press_of_the_lantern_just_before_one_is_free_counts()
    {
        var d = new ExactDuel(3);
        d.Step(new Intent(Blow: BlowKind.High), new());
        for (int i = 0; i < 75; i++) d.Step(new(), new());
        d.Step(new Intent(Kindle: true), new());
        for (int i = 0; i < 30; i++) d.Step(new(), new());
        Assert.Equal(ExactDuel.LitBlows, d.Fighters[0].Lit);
    }
}
