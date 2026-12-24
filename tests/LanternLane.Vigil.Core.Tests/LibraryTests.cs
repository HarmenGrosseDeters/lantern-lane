using g3;
using LanternLane.Vigil.Core.Duel;
using LanternLane.Vigil.Core.Geometry;
using LanternLane.Vigil.Core.Villa;
using Xunit;
using Xunit.Abstractions;

namespace LanternLane.Vigil.Core.Tests;

/// <summary>The villa's library: in over the gallery, down through the broken railing, a fight that is neither a gift nor a wall, and out by the door to the hall.</summary>
public class LibraryTests(ITestOutputHelper output)
{
    private static DuelSimulation Fight(uint seed) => Library.Fight(seed);

    private static void Walk(DuelSimulation s, Vector2d to, double seconds, Func<bool>? until = null)
    {
        for (int i = 0; i < seconds * 60 && s.Hunter.Distance(to) > 0.1 && until?.Invoke() != true; i++) s.Step(new DuelInput((to - s.Hunter).Normalized, to));
    }

    [Fact]
    public void EveryDoor_StandsInAWall_AndEverythingFitsIntoTheRoom()
    {
        var room = Library.Room();
        foreach (var at in new Vector2d[] { new(0, Library.HallDoorY), new(0, Library.KitchenDoorY), new(Library.Width, Library.TerraceDoorY), Library.TrailEnd })
        {
            var wall = room.Outer.SegmentItr().MinBy(w => w.DistanceSquared(at));
            Assert.True(wall.DistanceSquared(at) < 1e-9);
            Assert.True(Math.Min(at.Distance(wall.P0), at.Distance(wall.P1)) >= Library.DoorWidth / 2, $"{at} sits in a corner");
        }
        Assert.Equal(room.Pillars.Count, room.Pillars.Select(o => o.Id).Distinct().Count());
        foreach (var o in room.Pillars)
        {
            Assert.All(o.Polygon.Outer.Vertices, v => Assert.True(room.Outer.Contains(v) || room.Outer.DistanceSquared(v) < 1e-9, $"{o.Name} at {v}"));
            foreach (var other in room.Pillars.Where(x => x.Id > o.Id))
                Assert.DoesNotContain(o.Polygon.Outer.SegmentItr(), a => other.Polygon.Outer.SegmentItr().Any(b => a.Intersects(b)));
        }
        // the clear floor of the brief holds only the two pillars
        var clear = new AxisAlignedBox2d(4.4, 3, 15.2, 14.8);
        Assert.Equal(2, room.Pillars.Count(o => o.Polygon.Outer.Bounds.Intersects(clear)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FromTheTerrace_NobodyStirsOnTheGallery_AndTheFightBeginsAtTheLanding(bool dodge)
    {
        var s = Library.Enter("terrace", 3, beaten: false);
        Assert.True(Library.OnGallery(s.Hunter));
        // along the whole gallery, against the railing, and at the door behind
        foreach (var to in new Vector2d[] { new(18, 9.5), new(16.2, 9.5), new(16.2, 1.5), new(19.3, 1.5), new(19.3, 3.5) })
        {
            Walk(s, to, 4, () => Library.Wake(s));
            Assert.All(s.Ghosts, g => Assert.True(g.Asleep));
            Assert.Null(Library.Through(s));
        }
        Assert.Equal("terrace", Library.At(s.Hunter));
        Walk(s, new(17, 7), 4);
        bool landed = false, woke = false;
        for (int i = 0; i < 90 && !woke; i++)
        {
            s.Step(new DuelInput(-Vector2d.AxisX, new(8, 7), Dodge: dodge && i == 0));
            landed |= s.Events.Any(e => e.Kind == DuelEventKind.Landed);
            woke = Library.Wake(s);
            Assert.Equal(landed, woke);
        }
        Assert.True(woke);
        Assert.False(Library.OnGallery(s.Hunter));
        Assert.False(Assert.Single(s.Ghosts).Asleep);
        Assert.True(s.Safe > 0.1);
        // no way back up, and the bolt holds as long as somebody is there
        s.Hunter = new(0.35, Library.HallDoorY);
        Assert.Equal("library", Library.At(s.Hunter));
        Assert.Null(Library.Through(s));
        s.Hunter = new(15.2, 7);
        for (int i = 0; i < 120 && !s.Lost; i++) s.Step(new DuelInput(Vector2d.AxisX, new(18, 7)));
        Assert.False(Library.OnGallery(s.Hunter));
    }

    [Fact]
    public void ALurkerFollowsTheGuard_NeverOnTheGallery_AndItReachesTheHunter()
    {
        for (uint seed = 1; seed <= 12; seed++)
        {
            var s = Fight(seed);
            Assert.True(Assert.Single(s.Ghosts).Helper);
            double came = 0;
            // the hunter keeps out of the way of the guard, close below the wall of the gallery
            for (int i = 0; i < 60 * 9.5 && s.Ghosts.Count < 2; i++)
            {
                s.Ghosts[0].Seal = new SaltSeal { Ring = new Polygon2d(Polygon2d.MakeCircle(0.8, 12).Vertices.Select(v => v + Library.GuardAt)), Life = 9, FullLife = 9 };
                s.Step(new DuelInput(Vector2d.Zero, new(8, 9)));
                came = s.Time;
            }
            Assert.InRange(came, 8.9, 9.2);
            Assert.Equal(DuelSimulation.FullHp, s.Hp);
            s.ImpactGhost(s.Ghosts[0], 9999);
            for (int i = 0; i < 60 * 60 && !s.Lost; i++)
            {
                s.Step(new DuelInput(Vector2d.Zero, new(8, 9)));
                Assert.False(Library.OnGallery(s.Ghosts[1].Position));
            }
            Assert.True(s.Lost, $"seed {seed}: it does not come to a hunter who stands below the gallery");
        }
    }

    [Fact]
    public void WhereverTheHunterStandsAndLooks_TheLurkerDoesNotComeOnTheGallery()
    {
        var wrong = new List<string>();
        // from the north and the west of the room the farthest shadow lies on the gallery
        foreach (var from in new Vector2d[] { new(11.2, 17.2), new(17.5, 18), new(4.8, 15.5), new(9.7, 14), new(2, 4), new(14, 4) })
            foreach (var aim in new Vector2d[] { new(17, 5), new(8, 9), new(2, 17), new(17.5, 13) })
            {
                var s = Library.Fight(1, null, Library.Room(from));
                s.ImpactGhost(s.Ghosts[0], 9999);
                for (int i = 0; i < 600 && s.Ghosts.Count < 2; i++) s.Step(new DuelInput(Vector2d.Zero, aim));
                Assert.Equal(2, s.Ghosts.Count);
                if (Library.OnGallery(s.Ghosts[1].Position)) wrong.Add($"from {from} looking at {aim}: {s.Ghosts[1].Position}");
            }
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    [Fact]
    public void OnceTheRoomIsQuiet_TheBoltOpens_AndTheHunterMayComeBackThroughTheHall()
    {
        var s = Fight(2);
        s.ImpactGhost(s.Ghosts[0], 9999);
        for (int i = 0; i < 600 && s.Ghosts.Count < 2; i++) s.Step(new DuelInput(Vector2d.Zero, new(8, 9)));
        Assert.False(s.Won);
        s.ImpactGhost(s.Ghosts[1], 9999);
        for (int i = 0; i < 60 && !s.Won; i++) s.Step(new DuelInput(Vector2d.Zero, new(8, 9)));
        Assert.True(s.Won);
        foreach (var to in new Vector2d[] { new(6, 4.4), new(2, Library.HallDoorY), new(-1, Library.HallDoorY) }) Walk(s, to, 5);
        Assert.Equal("library", Library.Through(s));

        var back = Library.Enter("library", 1, beaten: true);
        Assert.Empty(back.Ghosts);
        Assert.False(Library.Wake(back));
        Assert.Null(Library.Through(back));
        Walk(back, new(-1, Library.HallDoorY), 3);
        Assert.Equal("library", Library.Through(back));
    }

    [Fact]
    public void AfterADefeat_TheFightBeginsOnTheFloor()
    {
        var s = Library.Enter("terrace", 1, beaten: false, again: true);
        Assert.Equal(Library.Landing, s.Hunter);
        Assert.False(s.Ghosts[0].Asleep);
        Assert.True(s.Hunter.Distance(s.Ghosts[0].Position) > GhostAttack.Slam.Reach + 2);
    }

    [Fact]
    public void FromEveryPlaceOnTheFloor_ThereIsAWayToTheDoorOfTheHall()
    {
        var s = Fight(1);
        foreach (var from in new Vector2d[] { Library.Landing, new(17.5, 12), new(17.5, 18.5), new(13, 18.4), new(9.7, 17.6), new(4.8, 15.5), new(1.4, 18), new(1.4, 9) })
            Assert.True(s.Level.FindNavPath(from, new Vector2d(1, Library.HallDoorY)).Ok, $"from {from}");
    }

    [Fact]
    public void TheQuietCamera_StaysInTheRoom_OnTheHuntersSideOfTheGallerysWall()
    {
        var view = Library.Quiet();
        var room = Library.Room();
        int close = 0, places = 0;
        for (double x = 0.4; x < 19.2; x += 0.35)
            for (double y = 1.4; y < 19; y += 0.35)
            {
                var p = new Vector2d(x, y);
                if (!room.Outer.Contains(p) || room.Pillars.Any(o => o.Polygon.Contains(p))) continue;
                var ahead = view.HeadingAt(p);
                double back = view.Choose(p, ahead).Back;
                var eye = p - ahead * back;
                places++;
                if (back < 2.5) close++;
                Assert.True(back < 2.5 || view.Allowed(eye), $"from {p} it stands at {eye}");
                Assert.True(ahead.y > 0.8);
                if (Library.OnGallery(p)) Assert.True(eye.x > Library.GalleryWest, $"from {p} it stands at {eye}");
            }
        Assert.True(close < places * 0.15, $"{close} of {places}");
    }

    [Fact]
    public void SixtyFights_VariedPlayWins_OneRepeatedAnswerDoesNot()
    {
        const int n = 60;
        var bots = new (string Name, DuelBots.Bot Bot, int Least, int Most)[]
        {
            ("Adapting", DuelBots.Adapting, 39, 54),
            ("Idle", DuelBots.Idle, 0, 0),
            ("Mash", DuelBots.Mash, 0, 24),
            ("Chop", DuelBots.Chop, 0, 24),
            ("Cling", DuelBots.Cling(true), 0, 24),
            ("GlareAll", DuelBots.GlareAll, 0, 24),
            ("DodgeLeft", DuelBots.Always(Habit.DodgeLeft), 0, 24),
            ("DodgeRight", DuelBots.Always(Habit.DodgeRight), 0, 24),
            ("DodgeBack", DuelBots.Always(Habit.DodgeBack), 0, 24),
            ("Glare", DuelBots.Always(Habit.Glare), 0, 24)
        };
        var wrong = new List<string>();
        foreach (var (name, bot, least, most) in bots)
        {
            var all = Enumerable.Range(1, n).AsParallel().Select(i => DuelBots.Play(bot, (uint)i, 150, null, Fight)).ToArray();
            int won = all.Count(r => r.Won), open = all.Count(r => !r.Won && !r.Lost);
            output.WriteLine($"{name,-12} won {won}/{n}, open {open}, {all.Average(r => r.Time):0} s, pillars broken in {all.Count(r => r.Sim.Level.Obstacles.Any(o => !o.Active))}");
            if (won < least || won > most) wrong.Add($"{name} wins {won} of {n}");
            if (name == "Adapting" && open > 0) wrong.Add($"{open} fights never end");
        }
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }
}
