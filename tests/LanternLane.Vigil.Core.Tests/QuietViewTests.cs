using g3;
using LanternLane.Vigil.Core;
using Xunit;

namespace LanternLane.Vigil.Core.Tests;

public class QuietViewTests
{
    private static QuietView East(Func<Vector3d, Vector3d, bool>? blocked = null) =>
        new() { Focus = _ => new Vector2d(100, 0), Blocked = blocked ?? ((_, _) => false) };

    /// <summary>A wall across the room at x, hiding whatever it stands between.</summary>
    private static Func<Vector3d, Vector3d, bool> Wall(double x) => (from, to) => (from.x - x) * (to.x - x) < 0;

    [Fact]
    public void TheCameraStandsBehindTheHunterAndAboveAndLooksPast()
    {
        var (eye, target) = East().Follow(new Vector2d(0, 0), 1.0 / 60);
        Assert.Equal(-QuietView.Places[0].Back, eye.x, 6);
        Assert.Equal(0, eye.y, 6);
        Assert.Equal(QuietView.Places[0].Height, eye.z, 6);
        Assert.True(target.x > 0);
    }

    [Fact]
    public void ForwardIsWhereItLooksAndRightIsToTheRight()
    {
        var view = East();
        view.Follow(Vector2d.Zero, 0);
        // looking east, north is on the left
        Assert.Equal(0, view.Wish(new Vector2d(0, 1)).Distance(new Vector2d(1, 0)), 6);
        Assert.Equal(0, view.Wish(new Vector2d(1, 0)).Distance(new Vector2d(0, -1)), 6);
        Assert.Equal(0, view.Wish(Vector2d.Zero).Length, 9);
    }

    [Fact]
    public void WithSomethingBehindTheHunterItComesCloser()
    {
        // a wall 3 m behind
        var view = East(Wall(-3));
        var (eye, _) = view.Follow(Vector2d.Zero, 0);
        Assert.InRange(eye.x, -3, -0.5);
        // and goes back softly once the way is free
        bool wall = true;
        var freed = East((from, to) => wall && Wall(-3)(from, to));
        freed.Follow(Vector2d.Zero, 0);
        double near = freed.Back;
        wall = false;
        freed.Follow(Vector2d.Zero, 1.0 / 60);
        Assert.InRange(freed.Back, near + 0.001, near + 0.2);
    }

    [Fact]
    public void ItTurnsSlowlyAndNeverFasterThanItsLimit()
    {
        var focus = new Vector2d(100, 0);
        var view = new QuietView { Focus = _ => focus };
        view.Follow(Vector2d.Zero, 0);
        focus = new Vector2d(0, 100);
        view.Follow(Vector2d.Zero, 1.0 / 60);
        Assert.InRange(view.Heading.y, 0.001, Math.Sin(40.0 / 60 * Math.PI / 180) + 1e-9);
        for (int i = 0; i < 90; i++) view.Follow(Vector2d.Zero, 1.0 / 60);
        // a second and a half is not enough for a quarter turn
        Assert.InRange(view.Heading.y, 0.3, 0.9);
        for (int i = 0; i < 900; i++) view.Follow(Vector2d.Zero, 1.0 / 60);
        Assert.Equal(0, view.Heading.Distance(Vector2d.AxisY), 3);
    }

    [Fact]
    public void ItFollowsAQuickStepWithADelay()
    {
        var view = East();
        var (before, _) = view.Follow(Vector2d.Zero, 0);
        var (after, _) = view.Follow(new Vector2d(1, 0), 1.0 / 60);
        Assert.InRange(after.x - before.x, 0.01, 0.2);
    }

    [Fact]
    public void ComingCloserKeepsTheAngleAndTheFeetInThePicture()
    {
        double line = Math.Atan2(QuietView.Places[0].Height - 1, QuietView.Places[0].Back);
        foreach (double wall in new[] { -100.0, -3, -2.1 })
        {
            var (eye, target) = East(Wall(wall)).Follow(Vector2d.Zero, 0);
            Assert.Equal(line, Math.Atan2(eye.z - 1, -eye.x), 6);
            var look = (target - eye).Normalized;
            double down = -Math.Asin(look.z), feet = Math.Atan2(eye.z, -eye.x);
            Assert.Equal(23, (feet - down) * 180 / Math.PI, 6);
            Assert.InRange(down * 180 / Math.PI, -3, 15);
        }
    }

    [Fact]
    public void SomethingRightInFrontOfTheLensCountsThoughTheHunterShows()
    {
        // a beam beside the first place: it hides nobody, but it would fill the picture
        var first = new Vector3d(-QuietView.Places[0].Back, 0, QuietView.Places[0].Height);
        var view = East((from, to) => from.Distance(first) < 0.01 && to.Distance(first) < 1);
        view.Follow(Vector2d.Zero, 0);
        Assert.True(view.Back < QuietView.Places[0].Back);
    }

    [Fact]
    public void WhenNothingIsFreeItStandsCloseThoughFartherAwayLessIsHidden()
    {
        var far = QuietView.Places[0];
        // from the furthest place two points are hidden, from every nearer one all of them
        int asked = 0;
        var view = East((from, to) => to.Distance(new Vector3d(-far.Back, 0, far.Height)) < 1e-9 ? from.z < 1.05 : Math.Abs(to.x) > 0.7 && ++asked > 0);
        view.Follow(Vector2d.Zero, 0);
        Assert.Equal(QuietView.Places[^1].Back, view.Back);
    }
}
