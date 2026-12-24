using g3;
using LanternLane.Vigil.Core.Duel;
using Xunit;
using Xunit.Abstractions;

namespace LanternLane.Vigil.Core.Tests;

public class HoleRoomTests(ITestOutputHelper output)
{
    private static List<Vector2d> Rect(double x0, double y0, double x1, double y1) => new() { new(x0, y0), new(x1, y0), new(x1, y1), new(x0, y1) };
    private const double Half = DuelSimulation.HunterRadius;

    [Fact]
    public void WhatFallsOutFitsTheHole_AndNothingIsLost()
    {
        var wall = new CutWall(9, 2.7);
        var falls = wall.Cut(HoleBot.Arch.Select(p => p + new Vector2d(4.5, 0)).ToList());
        Assert.Single(falls);
        Assert.Equal(9 * 2.7, falls.Sum(f => f.Area) + wall.Stands.Sum(p => p.Area), 5);
        Assert.InRange(falls[0].Area, 2.0, 2.7);
        Assert.True(wall.Passes(4.5, Half));
        Assert.False(wall.Passes(3.0, Half));
    }

    [Theory]
    [InlineData(4, 0, 5, 1.2, false)]      // too low for the head
    [InlineData(4, 0.6, 5, 2.4, false)]    // too high a sill
    [InlineData(4.2, 0, 4.8, 2.2, false)]  // too narrow
    [InlineData(4, 0.25, 5, 1.8, true)]
    public void AHoleLetsThroughOnlyWhoFits(double x0, double y0, double x1, double y1, bool fits)
    {
        var wall = new CutWall(9, 2.7);
        Assert.NotEmpty(wall.Cut(Rect(x0, y0, x1, y1)));
        Assert.Equal(fits, wall.Passes(4.5, Half));
    }

    [Fact]
    public void AScratchCutsNothing_AndTheFrameStays()
    {
        var wall = new CutWall(9, 2.7);
        Assert.Empty(wall.Cut(Rect(4, 1, 4.2, 1.2)));
        Assert.Empty(wall.Cut(new[] { new Vector2d(4, 1), new(5, 1) }));
        Assert.Equal(0, wall.Version);
        wall.Cut(Rect(-1, -1, 10, 4));
        Assert.Equal(0, wall.Stands.Min(p => p.Outer.Bounds.Min.x), 6);
        Assert.Equal(2.7, wall.Stands.Max(p => p.Outer.Bounds.Max.y), 6);
        Assert.InRange(wall.Stands.Sum(p => p.Area), 1.0, 3);
    }

    [Fact]
    public void WhatLosesItsHoldFallsToo_AndAHandMayCrossItsOwnLine()
    {
        var wall = new CutWall(9, 2.7);
        // two holes leave a strip that hangs on a thread, the third one cuts the thread
        wall.Cut(Rect(3, 0, 4, 2));
        wall.Cut(Rect(5, 0, 6, 2));
        double before = wall.Stands.Sum(p => p.Area);
        var falls = wall.Cut(Rect(3.5, -0.05, 5.5, 0.3).Concat(Rect(3.5, 0.3, 5.5, 0.31)).ToList());
        Assert.NotEmpty(falls);
        falls = wall.Cut(Rect(3.5, 1.8, 5.5, 2.1));
        Assert.Contains(falls, f => f.Outer.Bounds.Height > 1.3);
        Assert.InRange(wall.Stands.Sum(p => p.Area), 1, before - 1.8);
        var eight = new CutWall(9, 2.7).Cut(new Vector2d[] { new(4, 0.5), new(5, 1.5), new(4, 1.5), new(5, 0.5) });
        Assert.Equal(2, eight.Count);
    }

    [Fact]
    public void AShieldBearsBlowsOnlyWhereItIsStone_AndBreaksInTheEnd()
    {
        var p = new WallPiece { Id = 1, Shape = CutWall.Box(-0.6, -1, 0.6, 1) };
        Assert.True(p.Covers(0));
        Assert.False(p.Covers(0.9));
        int blows = 0;
        double area = p.Area;
        double Aside(int k) => 0.3 * Math.Sin(k * 2.0);
        while (p.Covers(Aside(blows)) && p.Bite(Aside(blows), blows)) { blows++; Assert.True(p.Area < area - 0.02, $"blow {blows} takes nothing"); area = p.Area; }
        Assert.InRange(blows, 2, 8);
        var ring = CutWall.Box(-0.6, -1, 0.6, 1);
        ring.AddHole(new Polygon2d(new Vector2d[] { new(-0.4, -0.6), new(-0.4, 0.6), new(0.4, 0.6), new(0.4, -0.6) }), false, false);
        Assert.False(new WallPiece { Id = 2, Shape = ring }.Covers(0));
    }

    private static (HoleRoom Room, DuelSimulation Sim) Play(uint seed, int blows, int steps = 60 * 60, Action<HoleRoom, DuelSimulation>? watch = null)
    {
        var room = new HoleRoom();
        var s = room.Enter(seed);
        var bot = new HoleBot { Bears = blows };
        for (int i = 0; i < steps && !HoleRoom.Out(s) && !s.Lost; i++)
        {
            var (input, wall) = bot.Next(room, s);
            s.Step(room.Before(s, input, wall));
            room.After(s);
            watch?.Invoke(room, s);
        }
        return (room, s);
    }

    [Fact]
    public void OneGetsThroughTheWallAndOverTheGap_OnlyWithThePiece()
    {
        int done = 0, borne = 0;
        for (uint seed = 1; seed <= 20; seed++)
        {
            bool over = false;
            var (room, s) = Play(seed, 1, watch: (r, sim) =>
            {
                borne += r.News.Count(n => n.What is "borne" or "shattered");
                if (sim.Hunter.y is > HoleRoom.GapSouth + 0.05 and < HoleRoom.GapNorth - 0.05)
                {
                    over = true;
                    Assert.True(r.Bridge != null && r.Bridge.OnFloor().Outer.Bounds.Contains(sim.Hunter), $"seed {seed} walks on air at {sim.Hunter}");
                }
                if (r.Wall.Version == 0) Assert.True(sim.Hunter.y < HoleRoom.WallY);
            });
            output.WriteLine($"{seed}: out {HoleRoom.Out(s)}, {s.Time:0.0} s, hp {s.Hp:0}, at {s.Hunter}, piece {room.Pieces.FirstOrDefault()?.Area:0.00} bridge {room.Bridge != null}");
            if (HoleRoom.Out(s)) { done++; Assert.True(over); }
        }
        Assert.True(borne >= 10, $"{borne} blows borne");
        Assert.InRange(done, 14, 20);
    }

    [Fact]
    public void WithoutAHoleOrABridgeNobodyGetsOn()
    {
        var room = new HoleRoom();
        var s = room.Enter(1);
        void Walk(double seconds, bool dodge = false) { for (int i = 0; i < seconds * 60; i++) { s.Step(room.Before(s, new DuelInput(new Vector2d(0, 1), s.Hunter + new Vector2d(0, 3), Dodge: dodge && i % 40 == 0), null)); room.After(s); } }
        Walk(4, dodge: true);
        Assert.True(s.Hunter.y < HoleRoom.WallY);
        Assert.True(s.Ghosts[0].Asleep);
        s.Hunter = new Vector2d(2, 8);
        s.Ghosts.Clear();
        room.After(s);
        Walk(5, dodge: true);
        Assert.InRange(s.Hunter.y, 8.4, HoleRoom.GapSouth);
    }

    [Fact]
    public void APieceThatIsTooShortFallsIntoTheGap()
    {
        foreach (var (high, holds) in new[] { (1.3, false), (2.0, true) })
        {
            var room = new HoleRoom();
            var s = room.Enter(1);
            s.Ghosts.Clear();
            s.Hunter = new Vector2d(4.5, 8.2);
            room.After(s);
            room.Pieces.Add(new WallPiece { Id = 9, Shape = CutWall.Box(-0.4, -high / 2, 0.4, high / 2), At = new Vector2d(4.5, 7.9) });
            void Do(bool grip) { s.Step(room.Before(s, new DuelInput(Vector2d.Zero, s.Hunter + new Vector2d(0, 3), SaltHeld: grip), null)); room.After(s); }
            for (int i = 0; i < 30; i++) Do(false);
            Do(true);
            Assert.NotNull(room.Carried);
            Do(false);
            Do(true);
            Assert.Equal(holds, room.Bridge != null);
            Assert.Equal(!holds, room.Pieces[0].Gone);
        }
    }

    [Fact]
    public void TheSameGameTwiceIsTheSame()
    {
        var (a, x) = Play(5, 1);
        var (b, y) = Play(5, 1);
        Assert.Equal((x.Time, x.Hunter, x.Hp), (y.Time, y.Hunter, y.Hp));
        Assert.Equal(a.Pieces[0].Shape.Outer.Vertices, b.Pieces[0].Shape.Outer.Vertices);
    }
}
