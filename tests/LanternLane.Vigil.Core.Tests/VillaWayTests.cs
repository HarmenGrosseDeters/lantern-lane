using g3;
using LanternLane.Vigil.Core.Duel;
using LanternLane.Vigil.Core.Villa;
using Xunit;

namespace LanternLane.Vigil.Core.Tests;

/// <summary>
/// The way through the villa for somebody who fights every fight to its end: from the gate to the Küster and out again, through every door, with nothing
/// but steps and blows. And the door that leads on has to be in the picture: once it was open and nobody found it.
/// </summary>
public class VillaWayTests
{
    private static readonly VillaMemory.Waits[] Nobody = { VillaMemory.Waits.Nobody };

    /// <summary>Fights until the room is won, with a new try after a defeat, as in the game. Lessons that wait for a key are over.</summary>
    private static DuelSimulation Won(Func<uint, bool, DuelSimulation> enter, Func<DuelSimulation, bool> wake, uint seed, params Vector2d[] way)
    {
        for (uint k = 0; k < 6; k++)
        {
            var s = enter(seed * 10 + k, k > 0);
            var (dice, notes, awake, leg) = (new Random((int)(seed * 10 + k)), new Dictionary<string, double>(), k > 0, 0);
            for (int i = 0; i < 60 * 200 && !s.Won && !s.Lost; i++)
            {
                if (awake) (s.Lessons as VillaTeacher)?.Stop();
                else if (leg < way.Length - 1 && s.Hunter.Distance(way[leg]) < 0.4) leg++;
                s.Step(awake ? DuelBots.Adapting(s, dice, notes) : new DuelInput((way[leg] - s.Hunter).Normalized, way[leg]));
                awake |= wake(s);
            }
            Assert.True(s.Won || s.Lost, $"try {k}: nobody wins, awake {awake}, hunter at {s.Hunter}");
            if (!s.Won) continue;
            // a breath, for whoever still runs or falls
            for (int i = 0; i < 120; i++) s.Step(new DuelInput(Vector2d.Zero, s.Hunter + Vector2d.AxisX));
            Assert.All(s.Ghosts, g => Assert.True(!g.Alive || g.Asleep && g.Mood == GhostMood.Flee, $"{g.Kind} is still there and keeps the doors shut"));
            return s;
        }
        throw new Xunit.Sdk.XunitException("six defeats");
    }

    /// <summary>Walks round whatever lies about by now until the hunter goes through a door; says which.</summary>
    private static string? Walk(DuelSimulation s, Vector2d to, Func<DuelSimulation, string?> through)
    {
        const double cell = 0.1;
        var b = s.Level.OuterBoundary.Bounds;
        int w = (int)(b.Width / cell) + 1, h = (int)(b.Height / cell) + 1;
        Vector2d At(int i) => new(b.Min.x + i % w * cell, b.Min.y + i / w * cell);
        var steps = Enumerable.Repeat(-1, w * h).ToArray();
        var next = new Queue<int>();
        bool Free(int i) => s.Level.ResolveCircleCollision(At(i), DuelSimulation.HunterRadius).Distance(At(i)) < 0.02;
        for (int i = 0; i < w * h; i++)
            if (At(i).Distance(to) < 0.55 && Free(i)) { steps[i] = 0; next.Enqueue(i); }
        while (next.TryDequeue(out int i))
            foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
            {
                int x = i % w + dx, y = i / w + dy, j = y * w + x;
                if (x < 0 || y < 0 || x >= w || y >= h || steps[j] >= 0 || !Free(j)) continue;
                steps[j] = steps[i] + 1;
                next.Enqueue(j);
            }
        for (int n = 0; n < 60 * 30; n++)
        {
            if (through(s) is { } door) return door;
            int best = -1;
            int cx = (int)((s.Hunter.x - b.Min.x) / cell), cy = (int)((s.Hunter.y - b.Min.y) / cell);
            for (int y = Math.Max(0, cy - 3); y <= Math.Min(h - 1, cy + 4); y++)
                for (int x = Math.Max(0, cx - 3); x <= Math.Min(w - 1, cx + 4); x++)
                {
                    int i = y * w + x;
                    if (steps[i] >= 0 && At(i).Distance(s.Hunter) < 0.3 && (best < 0 || steps[i] < steps[best])) best = i;
                }
            if (best < 0) return $"nowhere: shut in at {s.Hunter}";
            var goal = steps[best] == 0 ? to : At(best);
            s.Step(new DuelInput((goal - s.Hunter).Length > 1e-3 ? (goal - s.Hunter).Normalized : Vector2d.Zero, goal));
        }
        return $"nowhere: still at {s.Hunter}";
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public void FromTheGateToTheKuester_EveryDoorOnTheWayLetsTheHunterThrough(uint seed)
    {
        var memory = new VillaMemory();
        Vector2d Hall(string door) => EntranceHall.Doors.First(d => d.Name == door).At;

        // the yard: the ghost from the well, then the locked door
        var yard = new ForecourtYard();
        var s = Won((k, _) => memory.Dress(yard.Enter("arch", k, false)), sim => { yard.Wake(sim); return sim.Ghosts.All(g => !g.Asleep); }, seed, new(6.5, 5.2), Forecourt.Well);
        var front = new Vector2d(Forecourt.Width, Forecourt.FrontY);
        Assert.StartsWith("nowhere", Walk(s, front, yard.Through));
        for (int k = 0; k < 6 && !yard.DoorBroken; k++)
            for (int i = 0; i < 50; i++)
            {
                s.Step(new DuelInput(Vector2d.Zero, front + new Vector2d(-0.2, 1.1 - 2.2 * Math.Clamp((i - 4) / 16.0, 0, 1)), BladeHeld: i < 24));
                yard.Wake(s);
            }
        Assert.True(yard.DoorBroken);
        Assert.Equal("front", Walk(s, front + new Vector2d(0.3, 0), yard.Through));
        memory.YardQuiet = true;

        // the hall, first visit
        Assert.Equal(VillaMemory.Waits.Helper, memory.InHall);
        s = Won((k, again) => memory.Dress(again ? EntranceHall.FirstFight(k, new GuardTeacher()) : EntranceHall.Enter("front", k, false, new GuardTeacher(), first: true)), EntranceHall.Wake, seed, new Vector2d(9, 6));
        memory.WonInHall(VillaMemory.Waits.Helper);
        Assert.StartsWith("nowhere", Walk(s, Hall("library"), sim => EntranceHall.Through(sim.Hunter, memory.LibraryQuiet)));
        Assert.Equal("conservatory", EntranceHall.Next(memory.KusterFled, memory.LibraryQuiet));
        Assert.Equal("conservatory", Walk(s, Hall("conservatory"), sim => EntranceHall.Through(sim.Hunter, memory.LibraryQuiet)));

        // the conservatory, back and forth, then the terrace
        s = Won((k, again) => memory.Dress(Conservatory.WalkIn(k, false, again, new ShadeTeacher())), Conservatory.Wake, seed, new Vector2d(5, 10));
        memory.ConservatoryQuiet = true;
        Assert.Equal("terrace", Walk(s, new(Conservatory.Width - 0.3, Conservatory.TerraceDoorY), Conservatory.Through));
        Assert.Equal("conservatory", Walk(Conservatory.WalkIn(1, beaten: true), new(0.4, Conservatory.ConservatoryDoorY), Conservatory.Through));
        Assert.Equal(VillaMemory.Waits.Nobody, memory.InHall);

        // the library: over the gallery, down, the guard and the lurker, the bolt
        s = Won((k, again) => memory.Dress(Library.Enter("terrace", k, false, again, new DuelLessons(onlyTips: true))), Library.Wake, seed, new(17.4, 5), new(17.2, 7), new(14, 7));
        memory.LibraryQuiet = true;
        Assert.Equal("library", Walk(s, new(0.2, Library.HallDoorY), Library.Through));

        // the Küster, and what he leaves open
        Assert.Equal(VillaMemory.Waits.Kuster, memory.InHall);
        s = Won((k, again) => memory.Dress(again ? EntranceHall.Fight(k, new DuelLessons(onlyTips: true)) : EntranceHall.Enter("library", k, false, new DuelLessons(onlyTips: true))), EntranceHall.Wake, seed, new Vector2d(9, 6));
        memory.WonInHall(VillaMemory.Waits.Kuster);
        Assert.Contains(memory.InHall, Nobody);
        Assert.Equal("front", EntranceHall.Next(memory.KusterFled, memory.LibraryQuiet));
        foreach (string door in new[] { "conservatory", "library", "front" })
        {
            Assert.Equal(door, Walk(s, Hall(door), sim => EntranceHall.Through(sim.Hunter, memory.LibraryQuiet)));
            for (int i = 0; i < 40; i++) s.Step(new DuelInput((new Vector2d(9, 7) - s.Hunter).Normalized, new Vector2d(9, 7)));
        }
    }

    /// <summary>How far from the middle of the picture a place stands, in degrees, once the quiet camera has come to rest on a hunter there.</summary>
    private static double Aside(QuietView view, Vector2d hunter, Vector2d place)
    {
        Vector3d eye = default;
        for (int i = 0; i < 600; i++) (eye, _) = view.Follow(hunter, 1 / 60.0);
        var d = (place - new Vector2d(eye.x, eye.y)).Normalized;
        return Math.Abs(Math.Atan2(view.Heading.x * d.y - view.Heading.y * d.x, view.Heading.Dot(d))) * 180 / Math.PI;
    }

    // a lens of 50 degrees from top to bottom, on a wide screen, less a little at the edge
    private const double Edge = 38;

    [Theory]
    [InlineData("hall", "conservatory")]
    [InlineData("hall", "front")]
    [InlineData("library", "library")]
    public void TheDoorThatLeadsOn_IsInThePicture_WhereverTheFightEnded(string room, string next)
    {
        bool hall = room == "hall";
        var door = hall ? EntranceHall.Doors.First(d => d.Name == next).At : new Vector2d(0, Library.HallDoorY);
        int all = 0, seen = 0, before = 0;
        foreach (double x in new[] { 3, 5, 7, 9, 11, 13, 15.0 })
            foreach (double y in new[] { 2.5, 4, 6, 8, 9.8 })
            {
                var p = new Vector2d(x, y);
                all++;
                if (Aside(hall ? EntranceHall.Quiet(() => next) : Library.Quiet(() => true), p, door) < Edge) seen++;
                if (Aside(hall ? EntranceHall.Quiet() : Library.Quiet(), p, door) < Edge) before++;
            }
        Assert.True(seen >= all * 0.9, $"the door is in {seen} of {all} pictures");
        Assert.True(before < all * 0.5, $"a look to the north shows it in {before} of {all}");
    }

    [Fact]
    public void WhileSomebodyWaitsInTheHall_TheCameraLooksAtHim()
    {
        Assert.Null(EntranceHall.Next(fled: false, libraryQuiet: true));
        Assert.True((EntranceHall.Focus(new(9, 3)) - new Vector2d(9, 3)).Normalized.y > 0.99);
    }
}
