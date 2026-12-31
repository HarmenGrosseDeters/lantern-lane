using g3;
using LanternLane.Vigil.Core.Duel;
using Xunit;

namespace LanternLane.Vigil.Core.Tests;

/// <summary>The small rooms before the verger. Each can be passed with its card and what the rooms before have taught, and with nothing else.</summary>
public class DuelRoomTests
{
    public static TheoryData<int> Rooms => new(Enumerable.Range(0, DuelRooms.All.Count));

    [Theory, MemberData(nameof(Rooms))]
    public void WhoeverReadsTheCardGetsThrough(int room)
    {
        var played = Enumerable.Range(1, 20).AsParallel().Select(i => DuelPupil.Play(room, (uint)i)).ToList();
        Assert.True(played.Count(r => r.Won) >= 19, $"{DuelRooms.All[room].Name}: {played.Count(r => r.Won)} of 20");
        Assert.All(played, r => Assert.False(r.Lost));
        Assert.True(played.Where(r => r.Won).Average(r => r.Time) < 40);
    }

    [Theory, MemberData(nameof(Rooms))]
    public void TheEarlierRoomsAloneAreNotEnough(int room)
    {
        // the first room is light itself: whoever walks about long enough lights a ghost by chance
        if (room == 0) return;
        var played = Enumerable.Range(1, 20).AsParallel().Select(i => DuelPupil.Play(room, (uint)i, reads: false)).ToList();
        Assert.True(played.Count(r => r.Won) <= 1, $"{DuelRooms.All[room].Name}: {played.Count(r => r.Won)} of 20 without the card");
        Assert.All(played, r => Assert.False(r.Lost));
    }

    [Theory, MemberData(nameof(Rooms))]
    public void StandingStillOpensNoDoorAndNobodyDies(int room)
    {
        var s = DuelRooms.All[room].Enter(3);
        for (int i = 0; i < 60 * 60; i++) s.Step(new DuelInput(Vector2d.Zero, s.Hunter + new Vector2d(0, 1)));
        Assert.False(s.DoorOpen);
        Assert.False(s.Lost);
        Assert.All(s.Level.Obstacles, o => Assert.True(o.Active));
    }

    [Theory, MemberData(nameof(Rooms))]
    public void TheClosedDoorLeadsNowhere(int room)
    {
        var s = DuelRooms.All[room].Enter(3);
        s.Hunter = s.Door!.Value - new Vector2d(0, 0.5);
        s.Step(new DuelInput(Vector2d.Zero, s.Door.Value));
        Assert.False(s.Won);
    }

    [Fact]
    public void ThePillarsOfTheScreenCloseTheWay()
    {
        int at = Enumerable.Range(0, DuelRooms.All.Count).Single(i => DuelRooms.All[i].Teaches == Lesson.Cut);
        var s = DuelRooms.All[at].Enter(1);
        // press against every gap, at the walls as well
        for (double x = 0.4; x < s.Level.OuterBoundary.Bounds.Max.x - 0.3; x += 0.1)
        {
            s.Hunter = new Vector2d(x, 3.6);
            for (int i = 0; i < 90; i++) s.Step(new DuelInput(new Vector2d(0, 1), s.Hunter + new Vector2d(0, 1)));
            Assert.True(s.Hunter.y < 4.6, $"through at {x:0.0}");
        }
        // and nobody is struck through a gap before the first stone is cut
        Assert.Equal(0, s.HitsTaken);
    }

    [Theory, MemberData(nameof(Rooms))]
    public void TheDoorWaitsForAllThatItAsksFor(int room)
    {
        // a hit takes one back, so it may have been done more often
        int of = DuelRooms.All[room].Enter(5).Lessons!.Progress?.Of ?? 1, learnt = 0, back = 0, atDoor = -1;
        (int Done, int Of)? was = null;
        DuelPupil.Play(room, 5, watch: (s, _) =>
        {
            learnt += s.Events.Count(e => e.Kind == DuelEventKind.Learned);
            if (was is { } w && s.Lessons!.Progress is { } now && now.Done < w.Done) back++;
            was = s.Lessons!.Progress;
            if (s.DoorOpen && atDoor < 0) atDoor = learnt - back;
        });
        Assert.Equal(of, atDoor);
    }

    [Fact]
    public void OnlyADodgeOutOfABlowCounts()
    {
        int at = Enumerable.Range(0, DuelRooms.All.Count).Single(i => DuelRooms.All[i].Teaches == Lesson.Dodge), dodges = 0;
        var s = DuelRooms.All[at].Enter(2);
        int seen = -1;
        for (int i = 0; i < 60 * 60; i++)
        {
            // waits for each blow close by, is far away when it falls and dodges only there
            var g = s.Ghosts[0];
            bool far = g.Mood == GhostMood.Windup && g.Timer > 0.3 && s.Attacks != seen;
            if (far)
            {
                seen = s.Attacks;
                s.Hunter = new Vector2d(g.Position.x > 5 ? 1.6 : 8.4, g.Position.y > 4.5 ? 1.6 : 7.4);
                Assert.False(s.WouldTouch(g));
                dodges++;
            }
            s.Step(new DuelInput(g.Busy ? Vector2d.Zero : g.Position - s.Hunter, g.Position, Dodge: far));
        }
        Assert.True(dodges > 5, $"only {dodges}");
        Assert.Equal(0, s.Lessons!.Progress?.Done);
    }

    [Fact]
    public void TheRoomsPlayTheSameEveryTime()
    {
        for (int k = 0; k < DuelRooms.All.Count; k++)
        {
            var (a, b) = (DuelPupil.Play(k, 7), DuelPupil.Play(k, 7));
            Assert.Equal((a.Time, a.Hp, a.Sim.Hunter), (b.Time, b.Hp, b.Sim.Hunter));
        }
    }

    [Fact]
    public void EveryRoomTeachesSomethingElseAndEveryHintNamesAKeyOfTheProfile()
    {
        Assert.Equal(DuelRooms.All.Count, DuelRooms.All.Select(r => r.Teaches).Distinct().Count());
        var hints = new HashSet<string>();
        for (int k = 0; k < DuelRooms.All.Count; k++)
            DuelPupil.Play(k, 2, watch: (s, _) => { if (s.Lessons!.Shown(s) is { } c) hints.Add(c.Key); });
        DuelBots.Play(DuelBots.Newcomer, 4, 60, (s, _) => { if (s.Lessons?.Shown(s) is { } c) hints.Add(c.Key); }, seed => new DuelSimulation(null, seed, lessons: new DuelLessons()));
        Assert.True(hints.Count >= 8);
        var keys = new DuelKeys();
        foreach (var (a, _, _) in DuelKeys.Defaults) Assert.True(keys.Set(a, "F" + ((int)a + 1)));
        foreach (string h in hints.Where(h => h != "Tipp"))
        {
            Assert.StartsWith("{", h);
            string shown = keys.Fill(h, k => "<" + k + ">");
            Assert.DoesNotContain("{", shown);
            Assert.Contains("<F", shown);
        }
    }
}
