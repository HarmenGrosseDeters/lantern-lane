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
    public void TheHeadingTurnsSoftly()
    {
        var focus = new Vector2d(100, 0);
        var view = new QuietView { Focus = _ => focus };
        view.Follow(Vector2d.Zero, 0);
        focus = new Vector2d(0, 100);
        view.Follow(Vector2d.Zero, 1.0 / 60);
        Assert.InRange(view.Heading.y, 0.01, 0.15);
        for (int i = 0; i < 300; i++) view.Follow(Vector2d.Zero, 1.0 / 60);
        Assert.Equal(0, view.Heading.Distance(Vector2d.AxisY), 3);
    }

    [Fact]
    public void ItNeverStandsWhereTheRoomForbids()
    {
        var view = new QuietView { Focus = _ => new Vector2d(100, 0), Allowed = p => p.x > -2 };
        var (eye, _) = view.Follow(Vector2d.Zero, 0);
        Assert.InRange(eye.x, -2, -0.5);
    }

    [Fact]
    public void UpCloseTheHunterStaysInTheLowerPartOfThePicture()
    {
        foreach (double wall in new[] { -100.0, -3, -1.3 })
        {
            var (eye, target) = East(Wall(wall)).Follow(Vector2d.Zero, 0);
            var look = (target - eye).Normalized;
            var chest = (new Vector3d(0, 0, 1.0) - eye).Normalized;
            double below = Math.Asin(look.z) - Math.Asin(chest.z);
            Assert.Equal(12, below * 180 / Math.PI, 6);
        }
    }

    [Fact]
    public void SomethingRightInFrontOfTheLensCountsThoughTheHunterShows()
    {
        // a beam beside the first place: it hides nobody, but it would fill the picture
        var first = new Vector3d(-QuietView.Places[0].Back, 0, QuietView.Places[0].Height);
        var view = East((from, to) => from.Distance(first) < 0.01 && to.Distance(first) < 1);
        view.Follow(Vector2d.Zero, 0);
        Assert.NotEqual(QuietView.Places[0].Height, view.Height);
    }
}
