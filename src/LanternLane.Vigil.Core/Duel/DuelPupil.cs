using g3;

namespace LanternLane.Vigil.Core.Duel;

/// <summary>
/// The practice player for the small rooms. It knows what the earlier rooms have taught and learns the rest from the card on the screen,
/// after reading it. It sees a blow 0.25 s late, misses its moment by up to 0.09 s, overlooks one in seven, and draws and walks crookedly.
/// Without the card it plays with what it knows already. With a clumsy hand it is later still, draws short, fast and slanted strokes that
/// begin or end on the ghost, and works salt and lantern with single presses that come late.
/// </summary>
public sealed class DuelPupil
{
    private readonly HashSet<Lesson> knows = new();
    private readonly bool reads, clumsy;
    private readonly DuelGrip grip = new();
    private int lateSalt, lateLight;
    private readonly Random r;
    private string card = "";
    private int reading, busy, wait, attack = -1, tick;
    private double miss;
    private bool overlooks;
    private Vector2d from, to, spot;
    private List<Vector2d> path = new();

    /// <param name="room">Its number in <see cref="DuelRooms.All"/>.</param>
    public DuelPupil(int room, uint seed, bool reads = true, bool clumsy = false)
    {
        this.clumsy = clumsy;
        r = new Random((int)seed * 131 + room);
        this.reads = reads;
        foreach (var e in DuelRooms.All.Take(room)) knows.Add(e.Teaches);
        if (room > 0) knows.Add(Lesson.Strike);
    }

    public static DuelBots.Result Play(int room, uint seed, bool reads = true, double limit = 120, Action<DuelSimulation, DuelInput>? watch = null, bool clumsy = false)
    {
        var pupil = new DuelPupil(room, seed, reads, clumsy);
        return DuelBots.Play((s, _, _) => pupil.Next(s), seed, limit, watch, DuelRooms.All[room].Enter);
    }

    private static Vector2d Left(Vector2d v) => new(-v.y, v.x);

    private double highest, drawn = 18;
    private int still;

    /// <summary>Whether it has come no farther north for a second.</summary>
    private bool Stuck(DuelSimulation s)
    {
        if (s.Hunter.y > highest + 0.1) (highest, still) = (s.Hunter.y, 0);
        return ++still > 60;
    }

    private static bool Clear(DuelSimulation s, Vector2d goal)
    {
        var side = Left((goal - s.Hunter).Normalized) * 0.4;
        return s.Level.HasLineOfSight(s.Hunter + side, goal + side) && s.Level.HasLineOfSight(s.Hunter - side, goal - side);
    }

    /// <summary>The way round the pillars, as anybody sees it, a little crooked.</summary>
    private Vector2d Way(DuelSimulation s, Vector2d goal)
    {
        if (tick % 20 == 1 || path.Count == 0)
        {
            var found = Clear(s, goal) ? null : s.Level.FindNavPath(s.Hunter, s.DoorOpen ? goal - new Vector2d(0, 1.2) : goal);
            path = found is { Ok: true } ? found.Path.ToList() : new List<Vector2d> { goal };
        }
        while (path.Count > 1 && (path[0] - s.Hunter).Length < 0.35) path.RemoveAt(0);
        var d = path[0] - s.Hunter;
        return d.Length < 0.15 ? Vector2d.Zero : (d.Normalized + Left(d.Normalized) * 0.25 * Math.Sin(tick * 0.06)).Normalized;
    }

    public DuelInput Next(DuelSimulation s)
    {
        var want = Want(s);
        if (!clumsy) return want;
        // it only has keys: it presses one when it notices that salt or light are not as it wants them
        bool Late(ref int since, bool wrong) { since = wrong ? since + 1 : 0; return since is > 12 and < 17; }
        bool flash = busy < 0;
        grip.Step(Late(ref lateSalt, want.SaltHeld != grip.Salt), flash ? busy < -1 : Late(ref lateLight, want.ShutterHeld != grip.Shut), false, s);
        return want with { SaltHeld = grip.Salt, ShutterHeld = grip.Shut };
    }

    private DuelInput Want(DuelSimulation s)
    {
        tick++;
        var teaches = s.Lessons!.Current;
        var shown = reads ? s.Lessons.Shown(s) : null;
        if (shown != null)
        {
            if (shown.Value.Text != card) (card, reading) = (shown.Value.Text, 0);
            if (++reading == 80)
            {
                if (teaches != Lesson.None) knows.Add(teaches);
                if (shown.Value.Key == "{blade}") knows.Add(Lesson.Strike);
            }
        }
        // an open door is seen without reading
        if (s.DoorOpen) return new(Way(s, s.Door!.Value), s.Door.Value);

        var g = s.Ghosts.Where(o => o.Alive).MinBy(o => (o.Position - s.Hunter).Length);
        if (g == null) return new(Vector2d.Zero, s.Hunter + new Vector2d(0, 1));
        var d = g.Position - s.Hunter;
        double dist = d.Length;
        var u = d.Normalized;

        if (s.Lessons.Waiting)
        {
            // stands still: after a while the asked key is found, a wrong one first
            wait++;
            bool found = wait > 50 && wait % 13 == 0 && shown != null;
            return new(found ? Left(u) : Vector2d.Zero, g.Position, Parry: found && teaches == Lesson.Parry, Dodge: found && teaches == Lesson.Dodge, BladeHeld: wait % 17 == 0);
        }
        wait = 0;

        var answer = Answer(s, teaches);
        if (answer != null) return answer.Value;
        if (busy > 0) return Stroke(s, g);
        if (knows.Contains(teaches))
            switch (teaches)
            {
                case Lesson.Cut:
                    var pillar = s.Level.Obstacles.Where(o => o.Active).MinBy(o => (o.Center - s.Hunter).Length);
                    if (pillar != null && s.Hunter.y < 5.6 && Stuck(s))
                    {
                        var at = new Vector2d(pillar.Center.x, pillar.Center.y - 1.5);
                        if ((at - s.Hunter).Length > 0.35) return new((at - s.Hunter).Normalized, pillar.Center);
                        still = 0;
                        double x = pillar.Center.x + (r.Next(2) * 2 - 1) * (0.15 + 0.35 * r.NextDouble()), lean = 0.5 * (r.NextDouble() - 0.5);
                        return Draw(new(x - lean, s.Hunter.y + 0.3), new(x + lean, s.Hunter.y + 2.6));
                    }
                    if (dist < 1.9 && !g.Busy && g.Bare(s.Hunter) < 0.5 && s.IsSolid(g))
                    {
                        var side = Left(u) * (0.7 + 0.5 * r.NextDouble()) + u * 0.6 * (r.NextDouble() - 0.5);
                        return Draw(g.Position + side, g.Position - side);
                    }
                    break;
                case Lesson.Shadow:
                    // to the other side of the nearest pillar
                    var hide = s.Level.Obstacles.Where(o => o.Active).MinBy(o => (o.Center - s.Hunter).Length + (o.Center - g.Position).Length)!;
                    if (tick % 15 == 1 || spot == default) spot = hide.Center + (hide.Center - g.Position).Normalized * 1.7;
                    return new((spot - s.Hunter).Length < 0.25 ? Vector2d.Zero : Way(s, spot), g.Position);
                case Lesson.Salt when g.Seal == null:
                    bool drawing = s.SaltLine.Count > 0 && s.SaltLine[^1].Age < 0.4;
                    if (!drawing && (dist > 2.6 || s.Salt < 14)) return new(dist > 2 ? u : dist < 1.7 ? -1 * u : Vector2d.Zero, g.Position);
                    double wide = 1.8 + 0.4 * Math.Sin(tick * 0.05);
                    var go = (Left(u) + u * Math.Clamp((dist - wide) * 1.5, -1, 1)).Normalized;
                    if (s.SaltLine.Count > 24 && (s.SaltLine[0].At - s.Hunter).Length < 3) go = (s.SaltLine[0].At - s.Hunter).Normalized;
                    return new(go, g.Position, SaltHeld: true);
                case Lesson.Sneak:
                    bool release = shown is { Key: "{lantern}{release}" } && reading > 12;
                    if (s.ClosedFor <= 0 && s.Time < g.StartledUntil) return new(dist < 3 ? -1 * u : Vector2d.Zero, g.Position);
                    return new(dist > 2.4 ? Way(s, g.Position) : Vector2d.Zero, g.Position, ShutterHeld: !release);
                case Lesson.Flash when s.Charge >= DuelSimulation.FullCharge:
                    bool both = s.Ghosts.Count(o => o.Alive && s.Light.IsLit(o.Position) && (o.Position - s.Hunter).Length < 5) == 2;
                    if (both && reading > 60 && r.NextDouble() < 0.06) { busy = -6; }
                    if (busy < 0) { busy++; return new(Vector2d.Zero, g.Position, ShutterHeld: true); }
                    return new(dist < 3 ? -1 * u : Vector2d.Zero, g.Position);
            }
        bool open = g.Bare(s.Hunter) >= 0.5;
        var step = !s.IsSolid(g) || dist > 1.35 ? Way(s, g.Position) : Vector2d.Zero;
        // whoever does not know the left button yet tries it now and then
        bool strikes = dist < 2 && s.IsSolid(g) && (knows.Contains(Lesson.Strike) ? open || r.NextDouble() < 0.02 : r.NextDouble() < 0.002);
        return new(step, g.Position, BladeHeld: strikes && tick % 16 < 5);
    }

    private DuelInput? Answer(DuelSimulation s, Lesson teaches)
    {
        var o = s.Ghosts.FirstOrDefault(o => o.Alive && o.Mood == GhostMood.Windup && o.Timer > 0.25 && s.WouldTouch(o));
        if (o == null || !s.Light.Open) return null;
        if (attack != s.Attacks)
        {
            attack = s.Attacks;
            miss = (r.NextDouble() - 0.5) * (clumsy ? 0.26 : 0.18);
            overlooks = r.Next(7) == 0;
        }
        bool dodges = knows.Contains(Lesson.Dodge), parries = knows.Contains(Lesson.Parry);
        if (overlooks || !dodges && !parries) return null;
        bool parry = parries && (teaches is Lesson.Parry or Lesson.Flash || !dodges || r.Next(3) == 0 && o.Attack!.Shape != AttackShape.Slam);
        double left = o.Attack!.Windup - o.Timer;
        if (left > 0.10 + miss) return new(Vector2d.Zero, o.Position);
        overlooks = true; // one answer to each blow
        return new(Left((s.Hunter - o.Position).Normalized) * (r.Next(2) * 2 - 1), o.Position, Parry: parry, Dodge: !parry);
    }

    private DuelInput Draw(Vector2d a, Vector2d b)
    {
        if (clumsy)
        {
            // begins or ends too early and slanted
            Vector2d way = b - a, off = Left(way.Normalized) * (r.NextDouble() - 0.5) * 0.9;
            (a, b) = (a + way * (0.45 * r.NextDouble()) + off, b - way * (0.35 * r.NextDouble()) - off * 0.5);
        }
        (from, to, busy, drawn) = (a, b, clumsy ? 8 + r.Next(14) : 24, clumsy ? 3 : 18);
        return new(Vector2d.Zero, a);
    }

    private DuelInput Stroke(DuelSimulation s, DuelGhost g)
    {
        busy--;
        double t = Math.Clamp(1 - (busy - 4) / drawn, 0, 1);
        return new(Vector2d.Zero, from + (to - from) * t, BladeHeld: busy > 0);
    }
}

/// <summary>
/// Somebody who has not understood anything: walks about near the ghosts and presses and drags everything by turns. What it gets through
/// can be passed without having learnt it.
/// </summary>
public static class DuelFumbler
{
    public static DuelBots.Result Play(int room, uint seed, double limit = 120)
    {
        var grip = new DuelGrip();
        Vector2d goal = default, aim = default;
        double turn = 1;
        int blade = 0;
        return DuelBots.Play((s, r, m) =>
        {
            m["t"] = m.TryGetValue("t", out double t) ? t + 1 : 0;
            var g = s.Ghosts.Where(o => o.Alive).MinBy(o => (o.Position - s.Hunter).Length);
            var to = g != null ? g.Position : s.Hunter + new Vector2d(0, 1);
            if (s.DoorOpen) to = s.Door!.Value;
            if (t % 45 == 0)
            {
                double pick = r.NextDouble();
                turn = r.Next(2) * 2 - 1;
                goal = pick < 0.5 ? to : s.Hunter + new Vector2d(r.NextDouble() - 0.5, r.NextDouble() - 0.5) * 6;
            }
            var way = goal - s.Hunter;
            if (way.Length < 1.4) way = new Vector2d(-way.y, way.x) * turn;
            if (blade <= 0 && r.NextDouble() < 0.03) { blade = r.NextDouble() < 0.7 ? 5 : 30; aim = new Vector2d(r.NextDouble() - 0.5, r.NextDouble() - 0.5) * 0.05; }
            blade--;
            grip.Step(r.NextDouble() < 0.004, r.NextDouble() < 0.004, false, s);
            return new DuelInput(way.Length > 0.1 ? way.Normalized : Vector2d.Zero, to + aim * Math.Max(0, blade), Dodge: r.NextDouble() < 0.012, Parry: r.NextDouble() < 0.012,
                SaltHeld: grip.Salt, ShutterHeld: grip.Shut, BladeHeld: blade > 0);
        }, seed, limit, null, DuelRooms.All[room].Enter);
    }
}
