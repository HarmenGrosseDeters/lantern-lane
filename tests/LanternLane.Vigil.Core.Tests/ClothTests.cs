using g3;
using LanternLane.Vigil.Core.Bend;
using Xunit;

namespace LanternLane.Vigil.Core.Tests;

public class ClothTests
{
    private static readonly Vector2d[] Sheet = [new(0, 0), new(120, 0), new(135, 200), new(70, 185), new(-20, 210)];
    private static Cloth Hung() => new(FlatMesh.Cover(Sheet, 90), p => p.y < 8 ? 1 : 0);
    private static Vector2d Same(Vector2d p) => p;

    /// <summary>Walks a moment, so that it is cut while it swings and not as it was painted.</summary>
    private static Cloth Swinging(int steps = 40)
    {
        var c = Hung();
        for (int i = 0; i < steps; i++) c.Pass(p => p + new Vector2d(30 * Math.Sin(i * 0.2), 0), new Vector2d(-300, 0), 1000);
        return c;
    }

    [Fact]
    public void Triangles_cover_the_outline_without_a_gap()
    {
        var c = Hung();
        double area = Math.Abs(new Polygon2d(Sheet).SignedArea);
        Assert.Equal(area, c.PaintedArea(), 6);
        Assert.True(c.Triangles.Count > 200);
    }

    [Fact]
    public void Pulls_of_all_bones_make_one_and_the_nearest_is_strongest()
    {
        var mesh = FlatMesh.Cover(Sheet, 90);
        var pulls = mesh.Pulls([new(60, 0), new(60, 100), new(60, 200)]);
        for (int i = 0; i < mesh.Points.Length; i++)
        {
            Assert.Equal(1, pulls[0][i] + pulls[1][i], 9);
            if (mesh.Points[i].y < 60) Assert.True(pulls[0][i] > pulls[1][i]);
            if (mesh.Points[i].y > 140) Assert.True(pulls[1][i] > pulls[0][i]);
        }
    }

    [Theory]
    [InlineData(-200, 90, 300, 120)]
    [InlineData(-200, 40, 300, 170)]
    [InlineData(300, 60, -200, 60)]
    public void Cut_lies_on_the_line_and_loses_nothing(double ax, double ay, double bx, double by)
    {
        var c = Swinging();
        double area = c.PaintedArea();
        Vector2d a = new(ax, ay), way = new Vector2d(bx, by) - a;
        Assert.True(c.Cut(a, new Vector2d(bx, by)) > 5);
        Assert.Equal(area, c.PaintedArea(), 6);
        Assert.NotEmpty(c.CutEdges);
        foreach (var e in c.CutEdges)
            foreach (int i in new[] { e.a, e.b })
                Assert.True(Math.Abs(way.x * (c.At[i].y - a.y) - way.y * (c.At[i].x - a.x)) / way.Length < 1e-3);
        var loose = Assert.Single(c.TakeLoose(Same));
        Assert.Equal(area, c.PaintedArea() + loose.PaintedArea(), 6);
        // everything of the piece lies on one side of the line, everything that hangs on the other
        double Side(Vector2d p) => (way.x * (p.y - a.y) - way.y * (p.x - a.x)) / way.Length;
        double s = Math.Sign(loose.At.Sum(Side));
        Assert.All(loose.At, p => Assert.True(Side(p) * s > -1e-3));
        Assert.All(c.At, p => Assert.True(Side(p) * s < 1e-3));
    }

    [Fact]
    public void Line_that_ends_inside_leaves_a_slit_that_opens()
    {
        var c = Swinging();
        Assert.True(c.Cut(new Vector2d(60, 400), new Vector2d(60, 90)) > 3);
        Assert.Empty(c.TakeLoose(Same));
        int edges = c.CutEdges.Count;
        Assert.True(edges > 6);
        for (int i = 0; i < 120; i++) c.Pass(Same, new Vector2d(200 * Math.Sin(i * 0.1), 0), 1000);
        // both borders started on one line; now they are apart somewhere
        double Wide() => c.CutEdges.Max(e => c.CutEdges.Min(f => f.Equals(e) || f.a == e.a || f.b == e.b || f.a == e.b || f.b == e.a ? 1e9 : c.At[e.a].Distance(c.At[f.a])));
        Assert.True(Wide() > 1);
    }

    [Fact]
    public void Line_beside_the_cloth_does_nothing()
    {
        var c = Hung();
        int before = c.Triangles.Count, changes = c.Changes;
        Assert.Equal(0, c.Cut(new Vector2d(-500, -50), new Vector2d(500, -50)));
        Assert.Equal(0, c.Cut(new Vector2d(400, 100), new Vector2d(900, 100)));
        Assert.Equal(before, c.Triangles.Count);
        Assert.Equal(changes, c.Changes);
    }

    [Fact]
    public void Cut_through_corners_of_triangles_is_safe()
    {
        var c = Hung();
        double area = c.PaintedArea();
        // from one corner exactly through another
        for (int i = 0; i < 12; i++)
        {
            var a = c.At[i * 7 % c.At.Count];
            var b = c.At[(i * 13 + 5) % c.At.Count];
            if (a.Distance(b) < 1) continue;
            c.Cut(a + (a - b) * 20, b + (b - a) * 20);
        }
        var loose = c.TakeLoose(Same);
        Assert.Equal(area, c.PaintedArea() + loose.Sum(l => l.PaintedArea()), 5);
        for (int i = 0; i < 60; i++) { c.Pass(Same, default, 400); foreach (var l in loose) l.Pass(Same, default, 400); }
        Assert.All(loose.Append(c).SelectMany(l => l.At), p => Assert.True(double.IsFinite(p.x) && double.IsFinite(p.y)));
    }

    [Fact]
    public void Piece_falls_to_the_ground_and_lies_still()
    {
        var c = Swinging();
        c.Cut(new Vector2d(-200, 90), new Vector2d(300, 120));
        var loose = c.TakeLoose(Same).Single();
        for (int i = 0; i < 300; i++) loose.Pass(Same, default, 420);
        Assert.All(loose.At, p => Assert.True(p.y <= 420 + 1e-6));
        Assert.True(loose.At.Max(p => p.y) > 415);
        // it lies: lower than it hung, but not squeezed to a line
        double tall = loose.At.Max(p => p.y) - loose.At.Min(p => p.y);
        Assert.InRange(tall, 5, 95);
        Assert.True(loose.Fastest() < 0.6, $"{loose.Fastest()}");
    }

    [Fact]
    public void Hanging_cloth_keeps_its_length_and_the_same_run_gives_the_same_cloth()
    {
        var (c, d) = (Swinging(200), Swinging(200));
        Assert.Equal(c.At, d.At);
        for (int i = 0; i < 200; i++) c.Pass(Same, default, 1000);
        Assert.InRange(c.At.Max(p => p.y), 195, 235);
    }
}
