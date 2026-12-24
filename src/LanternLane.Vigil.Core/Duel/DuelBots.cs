using g3;
using LanternLane.Vigil.Core.Geometry;

namespace LanternLane.Vigil.Core.Duel;

/// <summary>
/// Players made of rules. They see an attack 0.2 s after it starts and miss their moment by up to 0.05 s. The simple ones repeat one
/// tactic; <see cref="Adapting"/> uses everything the room offers and changes its answers.
/// </summary>
public static class DuelBots
{
    public delegate DuelInput Bot(DuelSimulation s, Random r, Dictionary<string, double> m);

    public sealed record Result(bool Won, bool Lost, double Time, double Hp, int Hits, int Attacks, DuelSimulation Sim);

    /// <summary>The fight as somebody meets it who starts the game for the first time.</summary>
    public static DuelSimulation FirstFight(uint seed) => new(null, seed, lessons: new DuelLessons());

    public static Result Play(Bot bot, uint seed, double limit = 120, Action<DuelSimulation, DuelInput>? watch = null, Func<uint, DuelSimulation>? fight = null)
    {
        var s = fight?.Invoke(seed) ?? new DuelSimulation(null, seed);
        var r = new Random((int)seed * 77 + 5);
        var m = new Dictionary<string, double>();
        for (int steps = 0; !s.Won && !s.Lost && s.Time < limit && steps < 120 * limit; steps++)
        {
            var i = bot(s, r, m);
            s.Step(i);
            watch?.Invoke(s, i);
        }
        return new Result(s.Won, s.Lost, s.Time, s.Hp, s.HitsTaken, s.Attacks, s);
    }

    private static double Get(this Dictionary<string, double> m, string k, double d = 0) => m.TryGetValue(k, out var v) ? v : d;
    private static Vector2d Left(Vector2d v) => new(-v.y, v.x);

    private static DuelGhost? Target(DuelSimulation s) => s.Ghosts.Where(g => g.Alive && !g.Asleep).OrderBy(g => (g.Position - s.Hunter).Length + (s.IsSolid(g) ? 0 : 3)).FirstOrDefault();

    /// <summary>
    /// The attack that will land within reach soon, once the bot has had time to see it. By heart: it goes by the usual time of a sweep
    /// and does not notice that this one is held back.
    /// </summary>
    private static DuelGhost? Threat(DuelSimulation s, Random r, Dictionary<string, double> m, double before, bool byHeart = false)
    {
        foreach (var g in s.Ghosts)
        {
            if (!g.Alive) continue;
            if (Landing(s, g) != null)
            {
                // the block comes down some time after it has left the hands
                if (Landing(s, g) is not { } left || !s.WouldTouch(g)) continue;
                string late = "jitter" + g.Id;
                if (m.Get("throw" + g.Id) != g.NextThrow + (g.Fetches == null ? 0 : 1000)) { m["throw" + g.Id] = g.NextThrow + (g.Fetches == null ? 0 : 1000); m[late] = (r.NextDouble() - 0.5) * 0.10; }
                if (left <= before + m[late]) return g;
                continue;
            }
            if (g.Mood != GhostMood.Windup || g.Timer < 0.2) continue;
            if ((g.Position - s.Hunter).Length > (g.Kind == GhostKind.Lurker ? 6 : g.Attack!.Reach + 0.9)) continue;
            string key = "jitter" + g.Id;
            if (m.Get("atk" + g.Id) != s.Attacks + 1) { m["atk" + g.Id] = s.Attacks + 1; m[key] = (r.NextDouble() - 0.5) * 0.10; }
            double flight = g.Kind == GhostKind.Lurker ? Math.Max(0, (g.Position - s.Hunter).Length - 0.9) / 12 : 0.02;
            double windup = byHeart && g.Attack!.Shape == AttackShape.LateSweep ? GhostAttack.Sweep.Windup : g.Attack!.Windup;
            if (windup + flight - g.Timer <= before + m[key]) return g;
        }
        return null;
    }

    /// <summary>Time until the block of this ghost comes down, or null when it has none.</summary>
    private static double? Landing(DuelSimulation s, DuelGhost g) =>
        g is { Mood: GhostMood.Windup, Attack.Shape: AttackShape.Throw } ? g.Attack!.Windup - g.Timer + DuelSimulation.ThrowFlight
        : s.Flying.FirstOrDefault(f => f.By == g) is { } fly ? fly.Flight - fly.Age : null;

    /// <summary>The ghost that has held a block over its head for 0.2 s, near enough for the glare.</summary>
    private static DuelGhost? Lifting(DuelSimulation s) => s.Ghosts.FirstOrDefault(g => g is { Alive: true, Carries: true, Mood: GhostMood.Windup } &&
        g.Timer > DuelSimulation.Heaved + 0.2 && (g.Position - s.Hunter).Length < DuelSimulation.GlareReach - 0.4);

    public static DuelInput Idle(DuelSimulation s, Random r, Dictionary<string, double> m) => new(Vector2d.Zero, s.Hunter + new Vector2d(0, 1));

    public static DuelInput Mash(DuelSimulation s, Random r, Dictionary<string, double> m)
    {
        var g = Target(s);
        if (g == null) return Idle(s, r, m);
        var d = g.Position - s.Hunter;
        return new(d.Length > 1.3 ? d.Normalized : Vector2d.Zero, g.Position, Strike: d.Length < 2.1);
    }

    /// <summary>Only chops, straight ahead.</summary>
    public static DuelInput Chop(DuelSimulation s, Random r, Dictionary<string, double> m)
    {
        var g = Target(s);
        if (g == null) return Idle(s, r, m);
        var d = g.Position - s.Hunter;
        bool held = d.Length < 2.4 && s.State != HunterState.DrawCut;
        return new(d.Length > 1.7 ? d.Normalized : Vector2d.Zero, g.Position, CutHeld: held);
    }

    /// <summary>
    /// Clings to the ghost and cuts through it. With <paramref name="walk"/> it steps aside from blows it has seen for 0.2 s, but never
    /// dodges or glares.
    /// </summary>
    public static Bot Cling(bool walk) => (s, r, m) =>
    {
        var g = s.Ghosts.FirstOrDefault(o => o.Alive && o.Kind == GhostKind.Warden) ?? Target(s);
        if (g == null) return Idle(s, r, m);
        var threat = s.Ghosts.FirstOrDefault(o => o.Alive && o.Mood == GhostMood.Windup && o.Timer > 0.2);
        if (walk && threat != null && (threat.Kind == GhostKind.Lurker || threat.Attack!.Shape is AttackShape.Slam or AttackShape.HookLeft or AttackShape.HookRight))
        {
            var side = Left(threat.AttackDir) * (threat.Attack!.Shape == AttackShape.HookLeft ? -1 : 1);
            return new((side - threat.AttackDir * (threat.Kind == GhostKind.Lurker ? 0 : 1)).Normalized, g.Position);
        }
        var d = g.Position - s.Hunter;
        var to = d * 8;
        bool drawing = s.State == HunterState.DrawCut;
        var across = d.Length > 0.3 ? d + Left(d.Normalized) * (drawing ? 0.9 : -0.9) : g.Facing.Perp * (drawing ? 1 : -1);
        return new(to.Length > 1 ? to.Normalized : to, s.Hunter + across, CutHeld: d.Length < 1.4 && !(drawing && s.StateTime > 0.05));
    };

    /// <summary>
    /// Knows about the pole: as long as it is whole it plays beside a pillar, so that the swing has to pass the stone first, and cuts the shaft when it
    /// sticks. Otherwise it plays <paramref name="other"/>; without one it does nothing else at all.
    /// </summary>
    public static Bot ForThePole(Bot? other, double sees = 0.2) => (s, r, m) =>
    {
        var g = s.Ghosts.FirstOrDefault(o => o is { Alive: true, Asleep: false, Sticks: true });
        var plays = other?.Invoke(s, r, m) ?? new DuelInput(Vector2d.Zero, g?.Position ?? s.Hunter + Vector2d.AxisY);
        if (g == null) return plays;
        if (s.Shaft(g) is { } shaft && g.Timer > sees && g.Pole >= DuelSimulation.WholePole)
        {
            var at = shaft.P0 + (shaft.P1 - shaft.P0) * 0.35;
            var d = at - s.Hunter;
            // across the shaft, not along it
            var side = (shaft.P1 - shaft.P0).Normalized.Perp;
            if (side.Dot(s.Hunter - at) < 0) side = -side;
            var stand = at + side * 1.2;
            if (d.Length > 1.7 || Math.Abs(d.Normalized.Dot(side)) < 0.6) return new((stand - s.Hunter).Normalized, at);
            return new(Vector2d.Zero, at, CutHeld: s.State != HunterState.DrawCut);
        }
        // with the short pole he cannot reach whoever strikes from the end of the blade
        if (g.Pole < DuelSimulation.WholePole && !plays.Dodge && !plays.Glare && (g.Position - s.Hunter) is var off && off.Length < 1.85)
            return plays with { Move = -1 * off.Normalized };
        if (g.Pole < DuelSimulation.WholePole || plays.Dodge || plays.Glare || plays.CutHeld || s.State != HunterState.Free) return plays;
        var c = s.Level.Obstacles.Where(o => o.Active && o.Kind == ObstacleKind.BrittlePillar).Select(o => o.Center).OrderBy(p => p.DistanceSquared(s.Hunter)).Cast<Vector2d?>().FirstOrDefault();
        if (c is not { } pillar) return plays;
        // before the stone and a little to its side: he comes no nearer to it than the pole is long, and the swing has to pass it first
        var u = (pillar - g.Position).Normalized;
        var goal = pillar + (Left(u) - u).Normalized * 1.35;
        var go = goal - s.Hunter;
        return go.Length < 0.25 ? plays with { Move = Vector2d.Zero } : plays with { Move = go.Normalized };
    };

    /// <summary>One answer to everything, and strikes and chops in between.</summary>
    public static Bot Always(Habit answer, bool chop = true) => (s, r, m) =>
    {
        var g = Target(s);
        if (g == null) return Idle(s, r, m);
        if (answer == Habit.Glare && Lifting(s) is { } lifts) return new(Vector2d.Zero, lifts.Position, Glare: true);
        var t = Threat(s, r, m, answer == Habit.Glare ? 0.09 : 0.10, byHeart: true);
        if (t != null)
        {
            var line = (s.Hunter - t.Position).Normalized;
            var move = answer switch { Habit.DodgeLeft => Left(line), Habit.DodgeRight => -1 * Left(line), _ => line };
            return new(move, t.Position, Dodge: answer != Habit.Glare, Glare: answer == Habit.Glare);
        }
        return Fight(s, g, m, flank: false, chop);
    };

    /// <summary>Lifts the lantern again and again without looking what comes, and strikes in between.</summary>
    public static DuelInput GlareAll(DuelSimulation s, Random r, Dictionary<string, double> m) => Mash(s, r, m) with { Glare = true };

    private static DuelInput Fight(DuelSimulation s, DuelGhost g, Dictionary<string, double> m, bool flank, bool chop)
    {
        var d = g.Position - s.Hunter;
        double dist = d.Length;
        if (!s.IsSolid(g))
        {
            // walk round until light falls on it
            var way = Left(d.Normalized) * (m.Get("turn", 1) > 0 ? 1 : -1);
            return new((way + (dist > 4 ? d.Normalized * 0.5 : dist < 2.5 ? d.Normalized * -0.6 : Vector2d.Zero)).Normalized, g.Position);
        }
        if (s.State == HunterState.DrawCut)
        {
            var side = Left(d.Normalized) * 0.75;
            var end = m.Get("cutside", 1) > 0 ? side : -1 * side;
            return new(dist > 1.5 ? d.Normalized : Vector2d.Zero, g.Position - d.Normalized * 0.25 + end, CutHeld: s.StateTime < 0.12);
        }
        bool bare = g.Bare(s.Hunter) >= 0.5;
        if (bare && dist < 1.95) return new(dist > 1.2 ? d.Normalized : Vector2d.Zero, g.Position, Strike: true);
        if (chop && dist < 2.1 && !g.Busy && s.State == HunterState.Free)
        {
            m["cutside"] = -m.Get("cutside", 1);
            var side = Left(d.Normalized) * -0.75;
            return new(Vector2d.Zero, g.Position - d.Normalized * 0.25 + (m["cutside"] > 0 ? side : -1 * side), CutHeld: true);
        }
        var go = d.Normalized;
        if (flank && dist < 3) go = (Left(d.Normalized) * (m.Get("turn", 1) > 0 ? 1 : -1) + d.Normalized * (dist > 1.7 ? 0.5 : -0.2)).Normalized;
        else if (dist < 1.4) go = Vector2d.Zero;
        return new(go, g.Position);
    }

    /// <summary>Varies its answers, goes for bare sides, rings a ghost with salt when it can, and stays away from the dark.</summary>
    public static DuelInput Adapting(DuelSimulation s, Random r, Dictionary<string, double> m)
    {
        var g = Target(s);
        if (g == null) return Idle(s, r, m);
        if (Lifting(s) is { } lifts && lifts.Expects != Habit.Glare)
        {
            if (m.Get("lifted") != s.Attacks + 1) (m["lifted"], m["dares"]) = (s.Attacks + 1, r.NextDouble());
            if (m["dares"] < 0.5) return new(Vector2d.Zero, lifts.Position, Glare: true);
        }
        var t = Threat(s, r, m, 0.10);
        if (t != null)
        {
            if (m.Get("answered") != s.Attacks + 1)
            {
                m["answered"] = s.Attacks + 1;
                double pick = r.NextDouble();
                // a hook comes from one side: go to the other
                m["answer"] = (t.Attack?.Shape ?? AttackShape.Throw) switch
                {
                    AttackShape.HookLeft => 2, AttackShape.HookRight => 1,
                    AttackShape.Slam or AttackShape.Leap or AttackShape.Throw => pick < 0.5 ? 1 : 2,
                    _ => (m.Get("answer") + 1 + (pick < 0.5 ? 1 : 0)) % 4
                };
                m["turn"] = pick < 0.5 ? 1 : -1;
            }
            var line = (s.Hunter - t.Position).Normalized;
            int a = (int)m["answer"];
            // sides are seen from the ghost, as the hooks are
            var move = a switch { 1 => Left(line), 2 => -1 * Left(line), _ => line };
            return new(move, t.Position, Dodge: a != 3, Glare: a == 3);
        }
        return Fight(s, g, m, flank: true, chop: true);
    }

    /// <summary>Blinds whatever strikes and dodges only the heavy blow and whoever expects the glare.</summary>
    public static DuelInput Glaring(DuelSimulation s, Random r, Dictionary<string, double> m)
    {
        var g = Target(s);
        if (g == null) return Idle(s, r, m);
        if (Lifting(s) is { } lifts && lifts.Expects != Habit.Glare) return new(Vector2d.Zero, lifts.Position, Glare: true);
        var t = Threat(s, r, m, 0.09);
        if (t == null) return Fight(s, g, m, flank: true, chop: true);
        var line = (s.Hunter - t.Position).Normalized;
        bool glare = t.Expects != Habit.Glare && t.Attack?.Shape is not (AttackShape.Slam or AttackShape.Throw or null);
        return new(Left(line) * (r.Next(2) * 2 - 1), t.Position, Dodge: !glare, Glare: glare);
    }

    /// <summary>Plays <paramref name="other"/> and lets the flash out when it is charged: into a heavy blow or when two ghosts stand in the light.</summary>
    public static Bot Flashing(Bot other) => (s, r, m) =>
    {
        var input = other(s, r, m);
        var lit = s.Ghosts.Where(g => g.Alive && s.Light.IsLit(g.Position) && (g.Position - s.Hunter).Length < DuelSimulation.FlashReach - 1).ToList();
        if (m.Get("blink") <= 0 && s.Charge >= DuelSimulation.FullCharge && !s.ShutterClosed &&
            (lit.Count > 1 || lit.Any(g => g.Mood == GhostMood.Windup && g.Timer > 0.25 && g.Attack!.Windup > 0.7))) m["blink"] = 5;
        if (m.Get("blink") <= 0) return input;
        m["blink"]--;
        return input with { ShutterHeld = true };
    };

    /// <summary>Plays <paramref name="other"/> and closes the lantern before a moth that is about to dive, for a moment, after having had the time to see it.</summary>
    public static Bot Dimming(Bot other, double sees = 0.45) => (s, r, m) =>
    {
        var input = other(s, r, m);
        if (m.Get("dim") <= 0 && !s.ShutterClosed && s.Ghosts.Any(g => g is { Alive: true, Kind: GhostKind.Moth, Mood: GhostMood.Windup } && g.Timer > sees + 0.25 * m.Get("dimlate")))
            (m["dim"], m["dimlate"]) = (r.NextDouble() < 1 / 7.0 ? 0 : 14, r.NextDouble());
        if (m.Get("dim") <= 0) return input;
        m["dim"]--;
        return input with { ShutterHeld = true, Dodge = false, Glare = false };
    };

    /// <summary>Goes up to the loft, stays there and lets everything come; answers attacks like the other. How far back: 0 at the upper step, 1 at the far wall.</summary>
    public static Bot UpThere(Bot other, double back = 0.5) => (s, r, m) =>
    {
        var i = other(s, r, m);
        if (s.Loft == null || i.Dodge || i.Glare || s.State != HunterState.Free) return i;
        Vector2d h = s.Hunter, place = new(s.Loft.Floor.Bounds.Center.x, s.Loft.Floor.Bounds.Min.y + back * s.Loft.Floor.Bounds.Height), foot = new(place.x, s.Loft.Stairs.Bounds.Min.y - 1.3);
        double inside = s.Loft.Floor.Bounds.Min.x;
        var goal = h.x > inside + 0.1 ? place : Math.Abs(h.y - foot.y) > 0.8 ? new Vector2d(Math.Min(h.x, inside - 1.7), foot.y) : foot;
        var to = goal - h;
        double near = s.Ghosts.Where(g => g.Alive).Select(g => (g.Position - h).Length).DefaultIfEmpty(9).Min();
        if (to.Length < 0.35) return i with { Move = Vector2d.Zero };
        return near < 2.2 && to.Length < 1.2 ? i : i with { Move = to.Normalized };
    };

    /// <summary>
    /// Closes the lantern, slips aside, opens it beside the searching warden and strikes. <paramref name="other"/> plays the rest of the time.
    /// </summary>
    public static Bot Sneaking(Bot other) => (s, r, m) =>
    {
        var g = s.Ghosts[0];
        var input = other(s, r, m);
        if (!g.Alive || g.Kind != GhostKind.Warden) return input;
        var d = g.Position - s.Hunter;
        bool ready = s.Time >= g.StartledUntil && g.Mood == GhostMood.Hunt && g.Seal == null && d.Length is > 2 and < 5;
        if (!s.ShutterClosed && !(ready && r.NextDouble() < 0.05)) return input;
        if (s.ClosedFor > 4 || s.ClosedFor > 1.1 && d.Length < 2.6 && g.Mood == GhostMood.Search) return input with { ShutterHeld = false };
        return new((Left(d.Normalized) - d.Normalized * (d.Length < 1.9 ? 0.8 : 0)).Normalized, g.Position, ShutterHeld: true);
    };

    /// <summary>Runs rings of salt around the warden and strikes it only while it is held.</summary>
    public static DuelInput Salter(DuelSimulation s, Random r, Dictionary<string, double> m)
    {
        var g = Target(s);
        if (g == null) return Idle(s, r, m);
        var t = Threat(s, r, m, 0.10);
        if (t != null) return Adapting(s, r, m) with { SaltHeld = s.SaltLine.Count > 0 && g.Seal == null };
        bool drawing = s.SaltLine.Count > 0 && s.SaltLine[^1].Age < 0.3;
        if (g.Seal != null || g.Kind == GhostKind.Lurker || !drawing && (s.Salt < 14 || g.Busy)) return Adapting(s, r, m);
        var d = g.Position - s.Hunter;
        double dist = d.Length;
        if (!drawing && dist > 2.6) return new(d.Normalized, g.Position);
        // round it, and at the end back to where the line began
        var go = (Left(d.Normalized) + d.Normalized * Math.Clamp((dist - 1.7) * 1.5, -1, 1)).Normalized;
        if (s.SaltLine.Count > 22)
        {
            var home = s.SaltLine[0].At - s.Hunter;
            if (home.Length < 4) go = home.Normalized;
        }
        return new(go, g.Position, SaltHeld: true);
    }

    /// <summary>
    /// Somebody who has never played. It goes only by what the screen shows: the text of the lesson, the marked areas, the golden arc over
    /// an open side, and where everybody stands. It uses a key only after the screen has named it for longer than it takes to read,
    /// reacts after 0.25 s, misses its moment by up to 0.09 s, overlooks one blow in seven and draws its strokes crookedly. Without
    /// lessons it knows walking and the left button.
    /// </summary>
    public static DuelInput Newcomer(DuelSimulation s, Random r, Dictionary<string, double> m)
    {
        var lessons = s.Lessons;
        var shown = lessons?.Shown(s);
        bool slow = m.Get("late") > 0;
        m["steps"] = m.Get("steps") + 1;
        if (m.Get("lesson", -1) != (int)(lessons?.Current ?? Lesson.None)) { m["lesson"] = (int)(lessons?.Current ?? Lesson.None); m["read"] = 0; }
        if (shown != null)
        {
            m["read"] = m.Get("read") + 1;
            if (m["read"] > 60 + 6 * m.Get("slow", m["slow"] = r.Next(0, 10))) m["knows" + (int)lessons!.Current] = 1;
        }
        bool Knows(Lesson l) => m.Get("knows" + (int)l) > 0;

        if (lessons is { Waiting: true })
        {
            // everything stands still; after a while the asked key is found, now and then a wrong one first
            m["wait"] = m.Get("wait") + 1;
            bool found = m["wait"] > 50 && m["wait"] % 13 == 0, wrong = m["wait"] < 40 && m["wait"] % 17 == 0;
            var away = (s.Hunter - s.Ghosts[0].Position).Normalized;
            return new(found && r.NextDouble() < 0.7 ? Left(away) : Vector2d.Zero, s.Ghosts[0].Position, BladeHeld: wrong,
                Glare: found && lessons.Current == Lesson.Glare, Dodge: found && lessons.Current == Lesson.Dodge);
        }
        m["wait"] = 0;

        var g = Target(s);
        if (g == null) return Idle(s, r, m);
        var d = g.Position - s.Hunter;
        double dist = d.Length;

        foreach (var o in s.Ghosts)
        {
            if (!o.Alive || o.Mood != GhostMood.Windup || o.Timer < (slow ? 0.40 : 0.25) || !(s.WouldTouch(o) || o.Kind == GhostKind.Lurker)) continue;
            if (m.Get("blow" + o.Id) != s.Attacks + 1)
            {
                m["blow" + o.Id] = s.Attacks + 1;
                m["miss"] = (r.NextDouble() - 0.5) * (slow ? 0.34 : 0.18);
                bool glare = Knows(Lesson.Glare), dodge = Knows(Lesson.Dodge);
                // hooks and the blow down invite a step aside, the rest either answer
                m["reply"] = r.NextDouble() < (slow ? 1 / 4.0 : 1 / 7.0) || !glare && !dodge ? 0 : glare && (!dodge || r.NextDouble() < 0.5) ? 1 : r.NextDouble() < 0.5 ? 2 : 3;
            }
            double left = o.Attack!.Shape == AttackShape.Throw ? Landing(s, o)!.Value : o.Attack!.Windup + (o.Kind == GhostKind.Lurker ? Math.Max(0, (o.Position - s.Hunter).Length - 0.9) / 12 : 0.02) - o.Timer;
            int reply = (int)m["reply"];
            if (reply == 0) break;
            var line = (s.Hunter - o.Position).Normalized;
            if (left > 0.10 + m["miss"]) return new(Vector2d.Zero, o.Position); // waits for the moment
            return new(reply == 2 ? Left(line) : -1 * Left(line), o.Position, Glare: reply == 1, Dodge: reply > 1);
        }

        if (lessons?.Current == Lesson.Salt && Knows(Lesson.Salt) && g.Seal == null)
        {
            // round it, unevenly, and back to the mark at the beginning of the line
            bool drawing = s.SaltLine.Count > 0 && s.SaltLine[^1].Age < 0.3;
            double wide = 1.8 + 0.5 * Math.Sin(m["steps"] * 0.05);
            if (!drawing && (dist > 2.6 || s.Salt < 14)) return new(dist > 2 ? d.Normalized : Vector2d.Zero, g.Position);
            var go = (Left(d.Normalized) + d.Normalized * Math.Clamp((dist - wide) * 1.5, -1, 1)).Normalized;
            if (s.SaltLine.Count > 24 && (s.SaltLine[0].At - s.Hunter).Length < 3) go = (s.SaltLine[0].At - s.Hunter).Normalized;
            return new(go, g.Position, SaltHeld: true);
        }

        var near = dist > 1.35 ? d.Normalized : Vector2d.Zero;
        if (shown is { Key: "{lantern} antippen" })
        {
            // reads the tip, then taps the key once in a while
            m["flash"] = m.Get("flash") + 1;
            if (m["flash"] > 120 && m["flash"] % 40 < 6) return new(Vector2d.Zero, g.Position, ShutterHeld: true);
        }
        if (!s.IsSolid(g)) return new((Left(d.Normalized) + d.Normalized * (dist > 3 ? 0.5 : -0.3)).Normalized, g.Position);
        bool openHere = g.Bare(s.Hunter) >= 0.5;
        bool cuts = Knows(Lesson.Cut);
        bool drawingCut = m.Get("cut") > 0;
        if (drawingCut)
        {
            m["cut"]--;
            double u = 1 - m["cut"] / 20;
            var a = new Vector2d(m["ax"], m["ay"]);
            return new(near * 0.5, s.Hunter + d + a * (1 - 2 * u), BladeHeld: m["cut"] > 0);
        }
        if (cuts && !openHere && dist < 2.0 && !g.Busy && s.State == HunterState.Free)
        {
            m["cut"] = 21;
            double tilt = Math.Atan2(d.y, d.x) + Math.PI / 2 + (r.NextDouble() - 0.5) * 1.6, half = 0.6 + 0.5 * r.NextDouble();
            (m["ax"], m["ay"]) = (Math.Cos(tilt) * half, Math.Sin(tilt) * half);
            return new(near, s.Hunter + d + new Vector2d(m["ax"], m["ay"]));
        }
        // whoever has learnt that plate throws a blow back waits for the arc to face them
        bool strikes = dist < 2.0 && (openHere || !Knows(Lesson.Strike) || r.NextDouble() < 0.05);
        return new(near, g.Position, BladeHeld: strikes && m["steps"] % (slow ? 34 : 16) < 5);
    }

    /// <summary>
    /// The same person on a tired evening, and the measure for how hard an enemy may be: reacts after 0.40 s, misses the moment by up to
    /// 0.17 s, overlooks one blow in four and strikes half as often. Knows from earlier rooms what is given here, and learns the rest from the screen.
    /// </summary>
    public static Bot Slow(params Lesson[] knows) => (s, r, m) =>
    {
        if (!m.ContainsKey("late"))
        {
            m["late"] = 1;
            foreach (var l in knows) m["knows" + (int)l] = 1;
        }
        return Newcomer(s, r, m);
    };
}
