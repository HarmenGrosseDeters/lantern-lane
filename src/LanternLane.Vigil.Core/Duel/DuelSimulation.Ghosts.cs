using g3;
using g3.Clipper2;
using LanternLane.Vigil.Core.Geometry;

namespace LanternLane.Vigil.Core.Duel;

public sealed partial class DuelSimulation
{
    /// <summary>The border of a shadow pushes the warden at most this fast. A faster border runs over it.</summary>
    public const double BorderPush = 6.5;
    public const double BetweenAttacks = 0.42;

    private bool lurkerCame;
    /// <summary>For a fight that begins with chosen ghosts: a lurker comes later, as it does after the Küster.</summary>
    public bool LurkerFollows { init => lurkerCame = !value; }
    private double sinceLessons;
    private double sinceAttack = 1;

    private bool IsLargeLevel => hooks?.LargeLevel ?? false;

    /// <summary>Only one ghost attacks at a time, and there is a breath between two attacks.</summary>
    private bool MayAttack(DuelGhost me)
    {
        if (sinceAttack < BetweenAttacks || Lost || Ghosts.Any(g => g != me && !g.Asleep && g.Busy)) return false;
        // they take turns: whoever attacked last lets a partner go first who is ready, for a moment
        return lastAttacker != me.Id || sinceAttack > 1.6 ||
               !Ghosts.Any(g => g != me && g.Alive && !g.Asleep && g.Cooldown <= 0 && g.Seal == null && g.Mood is GhostMood.Hunt);
    }

    /// <summary>The same for a blow that has to reach the hunter; a thrown stone flies over a parapet.</summary>
    private bool MayStrike(DuelGhost me) => MayAttack(me) && !Apart(me.Position, Hunter);

    private int lastAttacker;

    private void Hear(Vector2d at, double range, bool bellRingerOnly = false)
    {
        foreach (var g in Ghosts)
            if (g.Alive && !g.Asleep && (!bellRingerOnly || g.Kind == GhostKind.BellRinger) && (g.Position - at).Length < range)
            {
                g.Knows = at;
                g.KnowsAge = 0;
                if (g.Kind == GhostKind.BellRinger) OnBellRingerHeard(g, at);
            }
    }

    private void StepGhosts()
    {
        if (!lurkerCame)
        {
            var w = Ghosts[0];
            if (Lessons is { Over: false } || w.Asleep) sinceLessons = Time;
            else if (w.Kind == GhostKind.BellRinger ? (w.Hp <= w.MaxHp * 0.6 || !w.Alive) : (Time - sinceLessons > 9 || w.Hp < w.MaxHp * 0.8 || !w.Alive)) Summon();
        }
        sinceAttack += Dt;
        foreach (var g in Ghosts)
        {
            if (g.Mood == GhostMood.Flee) StepFlight(g);
            if (g is { Asleep: true, Alive: true, After.Alive: false }) (g.Asleep, g.Knows, g.KnowsAge, g.Cooldown) = (false, Hunter, 0, 1.6);
            if (!g.Alive || g.Asleep) continue;
            g.Timer += Dt;
            g.Cooldown = Math.Max(0, g.Cooldown - Dt);
            g.Flash = Math.Max(0, g.Flash - Dt);
            g.Slow = Math.Max(0, g.Slow - Dt);
            g.PinRest = Math.Max(0, g.PinRest - Dt);
            g.KnowsAge += Dt;
            g.GoalAge += Dt;
            // whoever stands in the light sees who carries it (except the blind bell-ringer)
            if (g.Kind != GhostKind.BellRinger && Light.IsLit(g.Position)) { g.Knows = Hunter; g.KnowsAge = 0; }
            if (g.Kind == GhostKind.Warden) StepWarden(g);
            else if (g.Kind == GhostKind.BellRinger) StepBellRinger(g);
            else if (g.Kind == GhostKind.Drowned) StepDrowned(g);
            else if (g.Kind == GhostKind.Moth) StepMoth(g);
            else StepLurker(g);
            if (!g.Alive) continue;

            var want = g.Position + g.Velocity * Dt;
            g.Position = Level.ResolveCircleCollision(want, g.Radius * 0.85);
            if (g.Kind == GhostKind.Warden) KeepToItsSide(g);
            // a blink of the shutter does not give it back the dark
            else if (g.Kind == GhostKind.Lurker && (Light.Open || ClosedFor >= HiddenTime)) g.InDark = Light.IsDark(g.Position);
            if (g.Seal != null) KeepInside(g, g.Seal.Ring);
        }
    }

    private void Summon()
    {
        lurkerCame = true;
        var spots = DarkSpots(0.42).Where(p => Ledge == null || !Apart(p, Hunter)).ToList();
        var at = spots.Count > 0 ? spots.MaxBy(p => (p - Hunter).Length) : Level.ResolveCircleCollision(new Vector2d(18, 13) - Hunter, 0.5);
        Ghosts.Add(DuelGhost.Lurker(at, Hunter));
        Tell(DuelEventKind.LurkerCame, at);
    }

    // ---------------------------------------------------------------- borders

    /// <summary>
    /// The warden stays on its side of the border between light and dark. A slow border pushes it along; a fast one runs over it and
    /// then holds it on the other side. Between a border and a wall it is crushed.
    /// </summary>
    private void KeepToItsSide(DuelGhost g)
    {
        bool dark = Light.Open && Light.IsDark(g.Position);
        if (IsLargeLevel && (g.Position - Light.Eye).LengthSquared > 15.0 * 15.0)
        {
            g.InDark = dark;
            g.DarkTime = g.InDark ? g.DarkTime + Dt : 0;
            g.PinTime = 0;
            return;
        }
        var near = Light.NearestBorder(g.Position);
        g.Forces = Math.Max(0, g.Forces - Dt);
        if (near == null || g.Forces > 0)
        {
            if (g.InDark && !dark) Tell(DuelEventKind.Freed, g.Position);
            g.InDark = dark;
            g.DarkTime = g.InDark ? g.DarkTime + Dt : 0;
            g.PinTime = 0;
            return;
        }
        double room = g.Radius * 0.6, d = near.Value.Distance;
        var away = d > 1e-6 ? (g.Position - near.Value.Point) / d : g.Facing;
        double push = 0;
        if (dark == g.InDark) push = Math.Max(0, room - d);
        else if (d > 0.5)
        {
            g.InDark = dark;
            Tell(dark ? DuelEventKind.Swallowed : DuelEventKind.Freed, g.Position);
        }
        else
        {
            away = -away;
            push = d + room;
        }
        g.DarkTime = g.InDark ? g.DarkTime + Dt : 0;
        if (push > 1e-6)
        {
            double step = Math.Min(push, BorderPush * Dt);
            var was = g.Position;
            g.Position = Level.ResolveCircleCollision(was + away * step, g.Radius * 0.85);
            double into = g.Velocity.Dot(away);
            if (into < 0) g.Velocity -= away * into;
            bool stuck = step > 0.02 && (g.Position - was).Dot(away) < step * 0.6;
            g.PinTime = stuck ? g.PinTime + Dt : Math.Max(0, g.PinTime - Dt);
            if (g.PinTime > 0.09 && g.PinRest <= 0)
            {
                g.PinTime = 0;
                g.PinRest = 6;
                Tell(DuelEventKind.Pinned, g.Position);
                Wound(g, 10);
                if (g.Alive) Stun(g, 1.9);
            }
        }
        else g.PinTime = 0;
    }

    private static void KeepInside(DuelGhost g, Polygon2d ring)
    {
        const double room = 0.22;
        for (int k = 0; k < 3; k++)
        {
            double best = double.MaxValue;
            Vector2d at = default;
            for (int i = 0; i < ring.VertexCount; i++)
            {
                var q = new Segment2d(ring[i], ring[(i + 1) % ring.VertexCount]).NearestPoint(g.Position);
                double l = (q - g.Position).Length;
                if (l < best) { best = l; at = q; }
            }
            bool inside = ring.Contains(g.Position);
            if (inside && best >= room) return;
            var dir = best > 1e-6 ? (g.Position - at) / best : Vector2d.Zero;
            g.Position = at + (inside ? dir : -dir) * room;
            double into = g.Velocity.Dot(inside ? dir : -dir);
            if (into < 0) g.Velocity -= (inside ? dir : -dir) * into;
        }
    }

    // ---------------------------------------------------------------- moving

    private void Turn(DuelGhost g, double want, double rate)
    {
        if (g.Seal != null) rate *= 0.4;
        double d = Math.IEEERemainder(want - g.Heading, Math.PI * 2);
        g.Heading += Math.Clamp(d, -rate * Dt, rate * Dt);
    }

    private static double Angle(Vector2d v) => Math.Atan2(v.y, v.x);

    private void Walk(DuelGhost g, Vector2d goal, double speed)
    {
        if (g.Still) { g.Velocity *= 0.8; return; }
        speed *= g.Pace;
        if (g.Slow > 0) speed *= 0.45;
        if (g.Seal != null) speed *= 0.5;
        var to = goal - g.Position;
        if (to.Length < 0.08) { g.Velocity *= 0.8; return; }
        if (!Level.HasLineOfSight(g.Position, goal, 0.05) || Blocked(g.Position, goal))
        {
            double repath = IsLargeLevel && to.Length > 10 ? 1.2 + (g.Id % 5) * 0.15 : 0.3;
            if (g.GoalAge > repath || (g.Path.Count == 0 && (!IsLargeLevel || g.GoalAge > 0.25)))
            {
                g.GoalAge = 0;
                g.Path.Clear();
                // whoever stands close to a wall is outside the ground for walking; the nearest part of it may lie behind that wall
                var r = !darkWays ? Level.FindNavPath(g.Position, goal)
                    : Level.FindNavPath(Level.ResolveCircleCollision(g.Position, OffWalls), Level.ResolveCircleCollision(goal, OffWalls));
                if (r.Ok) g.Path.AddRange(r.Path);
            }
            while (g.Path.Count > 0 && (g.Path[0] - g.Position).Length < 0.25) g.Path.RemoveAt(0);
            if (g.Path.Count > 0) to = g.Path[0] - g.Position;
        }
        else g.Path.Clear();
        if (to.Length > 1e-6) g.Velocity += (to.Normalized * speed - g.Velocity) * 0.16;
    }

    /// <summary>A little more than what the ground for walking keeps from walls.</summary>
    private const double OffWalls = 0.42;
    private readonly bool darkWays;

    /// <summary>Would the body, not only its middle, touch stone on the straight way?</summary>
    private bool Blocked(Vector2d a, Vector2d b)
    {
        var d = b - a;
        if (d.Length < 0.3) return false;
        var side = d.Normalized.Perp * 0.36;
        return !Level.HasLineOfSight(a + side, b + side, 0.3) || !Level.HasLineOfSight(a - side, b - side, 0.3);
    }

    // ---------------------------------------------------------------- the warden

    private void StepWarden(DuelGhost g)
    {
        var to = Hunter - g.Position;
        double dist = to.Length;
        switch (g.Mood)
        {
            case GhostMood.Stunned:
                g.Velocity *= 0.85;
                if (g.ThrownTo is { } round && Time >= g.ReelsFrom) Turn(g, round, 16);
                if (g.Timer >= 0) { g.Mood = GhostMood.Hunt; g.Cooldown = Math.Max(g.Cooldown, 0.5); g.ThrownTo = null; }
                return;

            case GhostMood.Stuck:
                StepStuck(g);
                return;

            case GhostMood.Windup:
                if (g.Timer > 0.2) NoteAnswer(g);
                if (g.Attack!.Shape == AttackShape.Throw) AimThrow(g);
                else
                {
                    g.Velocity *= 0.80;
                    if (g.Timer < g.Attack.Windup - GhostAttack.Lock)
                    {
                        if (!g.Smashing && Light.IsLit(g.Position)) g.AttackDir = to.Normalized;
                        Turn(g, Angle(g.AttackDir), 7);
                    }
                }
                if (g.Timer < g.Attack.Windup) return;
                g.Mood = GhostMood.Attack;
                g.Timer = 0;
                g.HasHit = false;
                g.BlowFrom = g.Position;
                g.Heading = Angle(g.AttackDir);
                g.Velocity = g.AttackDir * (g.Attack.Shape == AttackShape.Slam ? 3.5 : 3.0);
                Attacks++;
                Tell(DuelEventKind.GhostStrike, g.Position);
                if (g.Attack.Shape == AttackShape.Throw) { g.Velocity = Vector2d.Zero; Release(g); }
                if (g.Attack.Shape == AttackShape.Slam)
                {
                    StrikeFloor(g);
                    BreakPillars(g);
                }
                return;

            case GhostMood.Attack:
                g.Velocity *= 0.90;
                TryHit(g);
                MeetStone(g);
                if (g.Mood != GhostMood.Attack || g.Timer < g.Attack!.Active) return;
                EndAttack(g);
                MeetStone(g);
                return;

            case GhostMood.Recover:
                g.Velocity *= 0.82;
                if (g.Timer < (g.Attack?.Recovery ?? 0.4) * (g.Ready ? ReadySooner : 1)) return;
                g.Mood = GhostMood.Hunt;
                g.Attack = null;
                g.Cooldown = (g.Ready ? 0.1 : 0.55 + 0.35 * Roll()) + (Lessons?.MoreRest ?? 0);
                g.Ready = false;
                return;
        }

        if (g.Seal != null)
        {
            // held fast: it can only turn its plate towards the hunter and hit whoever comes close
            g.Velocity *= 0.9;
            Turn(g, Angle(to) + Guard(g), 2.6);
            if (dist < 2.1 && g.Cooldown <= 0 && MayStrike(g)) Begin(g, GhostAttack.Sweep, to);
            return;
        }

        if (Lessons?.HoldsStill == true)
        {
            // it lets itself be ringed this once
            g.Velocity *= 0.8;
            Turn(g, Angle(to), 1.2);
            return;
        }

        var gap = WidestGap(g);
        // it takes a moment to understand what the line is for
        g.GapTime = gap.Gap < Math.PI * 0.75 ? g.GapTime + Dt : 0;
        bool closing = g.GapTime > 0.35;
        if (closing && !g.RunsForGap) Tell(DuelEventKind.Caught, g.Position);
        g.RunsForGap = closing;
        if (closing)
        {
            var out1 = new Vector2d(Math.Cos(gap.Direction), Math.Sin(gap.Direction));
            Held(g);
            Walk(g, Level.ResolveCircleCollision(g.Position + out1 * 2.2, 0.6), 2.9);
            Turn(g, gap.Direction, 5);
            return;
        }

        if (g.InDark && Light.Open)
        {
            // shut in by a shadow: after a while it breaks the pillar that throws it
            if (g.DarkTime > ForcesAfter)
            {
                g.Forces = 1.6;
                g.DarkTime = 0;
                Tell(DuelEventKind.Freed, g.Position);
            }
            if (g.Forces > 0)
            {
                Walk(g, Hunter, 3.3);
                Turn(g, Angle(to), 4);
                return;
            }
            var pillar = Shading(g.Position);
            if (pillar == null) { g.Velocity *= 0.8; Turn(g, Angle(to), 3); return; }
            var tp = pillar.Center - g.Position;
            if (g.DarkTime < 1.6 || Lessons?.SparesStone == true)
            {
                Walk(g, g.Position + (Light.NearestBorder(g.Position)?.Point - g.Position ?? Vector2d.Zero), 1.4);
                Turn(g, Angle(to), 3);
                return;
            }
            Turn(g, Angle(tp), 4);
            if (tp.Length > 2.3) Walk(g, g.Position + tp.Normalized * (tp.Length - 2.0), 2.4);
            else
            {
                g.Velocity *= 0.8;
                if (g.Cooldown <= 0 && MayAttack(g)) { g.Smashing = true; Begin(g, GhostAttack.Slam with { Windup = 1.15 }, tp); }
            }
            return;
        }

        if (g.KnowsAge > 0.4)
        {
            // it no longer sees the hunter: go to where they were, then listen
            g.Mood = GhostMood.Search;
            var there = g.Knows - g.Position;
            if (there.Length > 0.9) { Walk(g, g.Knows, 2.5); Turn(g, Angle(there), 3); }
            else
            {
                g.Velocity *= 0.85;
                g.Heading += Math.Sin(Time * 1.8) * 1.6 * Dt;
                if (g.KnowsAge > 4.5)
                {
                    var b = g.HomeBounds ?? Level.OuterBoundary.Bounds;
                    g.Knows = Level.ResolveCircleCollision(new Vector2d(b.Min.x + 2 + Math.Max(0.5, b.Width - 4) * Roll(), b.Min.y + 2 + Math.Max(0.5, b.Height - 4) * Roll()), 0.6);
                    g.KnowsAge = 0.5;
                }
            }
            if (dist < 1.3 && g.Cooldown <= 0 && MayStrike(g) && HunterVelocity.Length > 1) Begin(g, GhostAttack.Sweep, g.Knows - g.Position);
            return;
        }
        g.Mood = GhostMood.Hunt;

        if (Fetch(g, to, dist)) return;

        // while the other one attacks it keeps its distance and shows its plate
        bool mine = Ghosts.All(o => o == g || o.Asleep || !o.Busy);
        double keep = !mine ? 3.4 : g.Pole < WholePole ? Math.Min(1.7, g.Pole + 0.1) : 1.7;
        if (dist > keep) { Held(g); Walk(g, Hunter, dist > 5 ? 3.3 : 2.7); }
        else if (dist < keep - 0.5 && !mine) Walk(g, g.Position - to, 1.6);
        else g.Velocity *= 0.85;
        Turn(g, Angle(to) + Guard(g), g.TurnRate);

        if (g.Cooldown > 0 || !MayStrike(g) || dist > (g.Pole < WholePole ? g.Pole + 0.75 : 3.0)) return;
        if (Lessons?.Choose(g, dist) is (var wanted, true))
        {
            if (wanted != null) Begin(g, wanted, to);
            return;
        }
        g.Expects = Memory.Expect;
        var attack = g.Expects switch
        {
            Habit.Glare => GhostAttack.LateSweep,
            Habit.DodgeLeft => GhostAttack.HookLeft,
            Habit.DodgeRight => GhostAttack.HookRight,
            Habit.DodgeBack => GhostAttack.Slam,
            _ => dist > 2.2 || Roll() < 0.35 ? GhostAttack.Slam : Roll() < 0.25 ? GhostAttack.LateSweep : GhostAttack.Sweep
        };
        if (g.Expects != Habit.None) Tell(DuelEventKind.LearnedHabit, g.Position, (int)g.Expects);
        Begin(g, g.Sticks ? ByPole(g, attack, to) : attack, to);
    }

    /// <summary>The share of its recovery that is left when the hunter has done what it expected.</summary>
    private const double ReadySooner = 0.5;

    /// <summary>A shadow it cannot break holds it no longer than this; then it forces its way through the border.</summary>
    public const double ForcesAfter = 6;

    /// <summary>The only way to the hunter, or out of a corner, leads through a shadow: it does not wait before that border for good either.
    /// To be asked before it walks on: then its speed is what the border has left of it.</summary>
    private void Held(DuelGhost g)
    {
        g.HeldTime = g.Velocity.Length < 0.5 && Lessons is not { Over: false } ? g.HeldTime + Dt : 0;
        if (g.HeldTime < HeldAtMost) return;
        g.HeldTime = 0;
        g.Forces = 1.6;
    }

    public const double HeldAtMost = 2.5;

    /// <summary>The stone that keeps the lantern off this place, the last one on the way.</summary>
    private LevelObstacle? Shading(Vector2d at)
    {
        var ray = new Segment2d(Light.Eye, at);
        return Level.Obstacles.Where(o => o.Active && o.Kind == ObstacleKind.BrittlePillar && o.Polygon.Outer.Intersects(ray)).MinBy(o => (o.Center - at).Length);
    }

    /// <summary>How far it turns away from the hunter so that whole plate, not a hole, points at them.</summary>
    private double Guard(DuelGhost g)
    {
        if (g.Armour == null) return 0;
        double best = 0, least = double.MaxValue;
        double toHunter = Angle(Hunter - g.Position);
        foreach (double o in new[] { 0, 0.5, -0.5, 1.0, -1.0, 1.5, -1.5, 2.1, -2.1 })
        {
            // the plate is fixed to the body: what would face the hunter if it stood turned by o?
            double local = -o;
            int bare = 0;
            for (int i = -3; i <= 3; i++)
                if (!g.Armour.Contains(new Vector2d(Math.Cos(local + i * 0.21), Math.Sin(local + i * 0.21)) * (g.Radius * 0.92))) bare++;
            double cost = bare + Math.Abs(o) * 0.35 + Math.Abs(Math.IEEERemainder(toHunter + o - g.Heading, Math.PI * 2)) * 0.15;
            if (cost < least) { least = cost; best = o; }
        }
        return best;
    }

    /// <summary>Starts an attack on the hunter at once, for practice and tests.</summary>
    public void StartAttack(DuelGhost g, GhostAttack attack) => Begin(g, attack, Hunter - g.Position);

    private void Begin(DuelGhost g, GhostAttack attack, Vector2d dir)
    {
        g.Attack = WithPole(g, attack);
        g.Bit = null;
        g.AttackDir = dir.Length > 1e-6 ? dir.Normalized : g.Facing;
        g.Mood = GhostMood.Windup;
        g.Timer = 0;
        g.HasHit = g.Escaped = g.Blinded = false;
        answer = Habit.None;
        hunterStood = Hunter;
        Tell(g.Kind == GhostKind.Lurker ? DuelEventKind.Crouch : DuelEventKind.Windup, g.Position, (int)attack.Shape);
    }

    private void EndAttack(DuelGhost g)
    {
        g.Mood = GhostMood.Recover;
        g.Timer = 0;
        // whoever does what it expects gets away once, but it is ready again sooner
        g.Ready = g.Expects != Habit.None && !g.HasHit;
        g.Expects = Habit.None;
        sinceAttack = 0;
        lastAttacker = g.Id;
        // whoever walks out of the way gives an answer too
        var walked = Hunter - hunterStood;
        if (answer == Habit.None && !g.HasHit && !g.Smashing && walked.Length > 0.8) answer = Side(hunterStood - g.Position, walked.Normalized);
        g.Smashing = false;
        if (g.Escaped && !g.HasHit) Tell(DuelEventKind.Evaded, Hunter);
        g.Escaped = false;
        // what it could not see teaches it nothing, and does not make the hunter harder to read either
        if (!ShutterClosed) Memory.Note(answer);
    }

    private Habit answer;
    private Vector2d hunterStood;

    private static Habit Side(Vector2d fromGhost, Vector2d dir)
    {
        var line = fromGhost.Normalized;
        return dir.Dot(line) > 0.75 ? Habit.DodgeBack : line.DotPerp(dir) > 0 ? Habit.DodgeLeft : Habit.DodgeRight;
    }

    /// <summary>
    /// The ground a blow has covered after the share <paramref name="t"/> of its time, for the hit test and for drawing. At 1 it is the
    /// marked area. The pole does not reach through stone: what the ghost cannot see from where it stands is left out. The blow down
    /// breaks stone and covers its whole length at once.
    /// </summary>
    public IReadOnlyList<GeneralPolygon2d> Swing(DuelGhost g, GhostAttack a, double t)
    {
        if (a.Shape == AttackShape.Throw)
            return new[] { new GeneralPolygon2d(new Polygon2d(Enumerable.Range(0, 32).Select(i => g.Lands + new Vector2d(Math.Cos(i * Math.PI / 16), Math.Sin(i * Math.PI / 16)) * ThrowRadius))) };
        var from = g.Mood == GhostMood.Attack ? g.BlowFrom : g.Position;
        if (a.Shape is AttackShape.Slam or AttackShape.BucketDrop)
            return new[] { new GeneralPolygon2d(new Polygon2d(HitboxGeometry.BuildThrustSmear(from, g.AttackDir, 0, a.Reach, GhostAttack.SlamHalfWidth, 1).Polygon)) };
        if (a.Shape == AttackShape.Thrust)
            return Seen(new GeneralPolygon2d(new Polygon2d(HitboxGeometry.BuildThrustSmear(from, g.AttackDir, 0, a.Reach, GhostAttack.ThrustHalfWidth, 1).Polygon)), from, a.Reach);
        // always the same corners, so that no part of a blow leaves the marked area
        double first = Angle(g.AttackDir) + (a.Offset - a.Arc / 2) * Math.PI / 180;
        int all = (int)Math.Ceiling(a.Arc / 6), n = Steps(a, t);
        if (Meets(g, a, from, g.AttackDir) is { } met) n = Math.Min(n, met.Step - 1);
        if (n < 1) return Array.Empty<GeneralPolygon2d>();
        var fan = new Polygon2d(new[] { from });
        for (int i = 0; i <= n; i++)
        {
            double angle = first + a.Arc * Math.PI / 180 * i / all;
            fan.AppendVertex(from + new Vector2d(Math.Cos(angle), Math.Sin(angle)) * a.Reach);
        }
        return Seen(new GeneralPolygon2d(fan), from, a.Reach);
    }

    private IReadOnlyList<GeneralPolygon2d> Seen(GeneralPolygon2d area, Vector2d from, double reach)
    {
        var whole = new[] { area };
        if (!Level.WallSegments.Any(w => new Segment2d(w.A, w.B).DistanceSquared(from) < reach * reach)) return whole;
        var seen = Level.VisibilitySolver.Compute(from);
        return seen.Ok && seen.Polygon.VertexCount > 2 ? Clipper2Polygons.Intersection(whole, new[] { new GeneralPolygon2d(seen.Polygon) }).Polygons : whole;
    }

    /// <summary>Would the blow it is winding up for hit the hunter where they stand now?</summary>
    public bool WouldTouch(DuelGhost g) => Flying.FirstOrDefault(f => f.By == g) is { } fly ? fly.Into == null && (Hunter - fly.To).Length < ThrowRadius + HunterRadius * 0.85 : g.Attack != null && !Apart(g.Position, Hunter) && (g.Attack.Shape is AttackShape.Toll or AttackShape.DoubleToll
        ? WouldRingTouch(g)
        : g.Attack.Shape is AttackShape.Leap or AttackShape.Dive
            ? new Segment2d(g.Position, g.Position + g.AttackDir * 5).DistanceSquared(Hunter) < 0.8 * 0.8
            : Covers(Swing(g, g.Attack, 1), Hunter, HunterRadius * 0.85));

    private static bool Covers(IReadOnlyList<GeneralPolygon2d> area, Vector2d at, double radius) =>
        area.Any(p => HitboxGeometry.CircleIntersectsPolygon(at, radius, p.Outer));

    /// <summary>What the hunter does about an attack is remembered, whether it works or not, also when it comes too early.</summary>
    private void NoteAnswer(DuelGhost g)
    {
        if (State == HunterState.Dodge && answer == Habit.None) answer = Side(Hunter - g.Position, dodgeDir);
        if (State == HunterState.Glare) answer = Habit.Glare;
    }

    private void TryHit(DuelGhost g)
    {
        var a = g.Attack!;
        bool touches = a.Shape is AttackShape.Leap or AttackShape.Dive
            ? (Hunter - g.Position).Length < a.Reach
            : Covers(Swing(g, a, g.Timer / a.Active), Hunter, HunterRadius * 0.85);
        NoteAnswer(g);
        if (a.Shape == AttackShape.Throw) return; // the block hits when it lands
        if (!touches || g.HasHit || Lost || Apart(g.Position, Hunter)) return;
        if (Safe > 0) return;
        g.HasHit = true;
        Hurt(g, a.Damage);
    }

    /// <summary>
    /// What the heavy blow it is winding up for would do to the pillars if it came now. The display computes the solid pieces from it
    /// before the blow lands. Until the direction is fixed it may still change with the hunter.
    /// </summary>
    public IReadOnlyList<StoneBreak> Coming(DuelGhost g) =>
        g is not { Alive: true, Mood: GhostMood.Windup } ? Array.Empty<StoneBreak>()
        : g.Attack!.Shape == AttackShape.Slam ? Breaks(g)
        : g.Attack.Shape == AttackShape.Throw ? ThrowBreaks(g).ToList() : Array.Empty<StoneBreak>();

    private readonly Dictionary<int, StoneBreak> announced = new();

    private List<StoneBreak> Breaks(DuelGhost g)
    {
        var swing = Swing(g, g.Attack!, 1)[0].Outer;
        return Level.Obstacles.Where(o => o.Active && o.Kind == ObstacleKind.BrittlePillar && HitboxGeometry.PolygonsIntersect(swing, o.Polygon.Outer))
            .Select(o => announced[o.Id] = StoneBreak.Of(o, g.Position, g.AttackDir, announced.GetValueOrDefault(o.Id))).ToList();
    }

    /// <summary>Where the head of the pole hits the floor, for the marks it leaves; nothing in the rules depends on it.</summary>
    private void StrikeFloor(DuelGhost g)
    {
        double free = Level.RaycastWalls(g.Position, g.AttackDir, PoleHead + 0.35) - 0.35;
        if (free > 0.4) Tell(DuelEventKind.FloorStruck, g.Position + g.AttackDir * Math.Min(PoleHead, free), g.Smashing ? 1 : 0.8);
    }

    private const double PoleHead = 2.4;

    private void BreakPillars(DuelGhost g)
    {
        foreach (var b in Breaks(g))
        {
            BreakPillar(b, g);
            if (g.Sticks && Level.Obstacles.Any(o => o.Id == b.ObstacleId && o.Active)) g.Bit = (b.Impact, b.ObstacleId);
        }
    }

    private void BreakPillar(StoneBreak b, DuelGhost by)
    {
        int i = Level.Obstacles.FindIndex(o => o.Id == b.ObstacleId);
        var o = Level.Obstacles[i];
        if (b.Stays == null && LastToStand())
        {
            LeaveBlocks(b.Impact, -b.Direction, 1);
            Pause = 0.08;
            Tell(DuelEventKind.StoneShattered, b.Impact, 0.5);
            return;
        }
        if (b.Stays != null)
            Level.Obstacles[i] = VigilLevelGeometry.CreateObstacle(o.Id, o.Name, o.Kind, b.Stays.Outer.Vertices.ToArray(), o.ExtrudeHeight, o.Integrity);
        else o.Active = false;
        Level.RebuildAll();
        LeaveBlocks(b.Bite == null ? o.Center : b.Impact, -b.Direction, b.Bite == null ? 2 : 1);
        Pause = 0.08;
        Tell(DuelEventKind.StoneShattered, b.Impact, b.Bite == null ? 1 : 0.5);
        foreach (var (ring, speed) in b.Shards)
        {
            var piece = new CutPiece { Id = nextPiece++, Ring = new Polygon2d(ring), Velocity = speed, Bottom = 0, Break = b };
            piece.Hit.Add(by.Id); // its own rubble does not hurt it, but it may hit the other one
            Pieces.Add(piece);
        }
        hooks?.OnGeometryChanged?.Invoke();
    }

    // ---------------------------------------------------------------- the lurker

    private IEnumerable<Vector2d> DarkSpots(double radius)
    {
        bool large = IsLargeLevel;
        double step = large ? 1.2 : 0.8;
        foreach (var d in Light.Dark)
        {
            var b = d.Outer.Bounds;
            double minX = large ? Math.Max(b.Min.x, Hunter.x - 10) : b.Min.x;
            double maxX = large ? Math.Min(b.Max.x, Hunter.x + 10) : b.Max.x;
            double minY = large ? Math.Max(b.Min.y, Hunter.y - 10) : b.Min.y;
            double maxY = large ? Math.Min(b.Max.y, Hunter.y + 10) : b.Max.y;
            if (minX >= maxX || minY >= maxY) continue;
            for (double y = minY + 0.4; y < maxY; y += step)
                for (double x = minX + 0.4; x < maxX; x += step)
                {
                    var p = new Vector2d(x, y);
                    if (!d.Contains(p) || (Level.ResolveCircleCollision(p, radius) - p).Length > 1e-6) continue;
                    if ((Light.NearestBorder(p)?.Distance ?? 9) < radius * 0.8) continue;
                    yield return p;
                }
        }
    }

    private void StepLurker(DuelGhost g)
    {
        var to = Hunter - g.Position;
        double dist = to.Length;
        // a lantern that burns low does not frighten it: it comes out of the shadow and leaps from anywhere
        bool lit = Light.IsLit(g.Position) && Low <= 0;
        bool pack = hooks?.PackLurkers == true;
        switch (g.Mood)
        {
            case GhostMood.Stunned:
            case GhostMood.Exposed:
                g.Velocity *= 0.84;
                if (g.Timer >= 0) { g.Mood = GhostMood.Hunt; g.GoalAge = 99; }
                return;

            case GhostMood.Windup:
                if (g.Timer > 0.2) NoteAnswer(g);
                // it leans out of the shadow first: from here on light falls on it and the blade can touch it
                if (g.Timer < g.Attack!.Windup * 0.6) Walk(g, pack ? Hunter : g.Goal, pack ? 3.2 : 2.6);
                else g.Velocity *= 0.7;
                if (g.Timer < g.Attack.Windup - GhostAttack.Lock)
                {
                    var lead = to.Normalized;
                    if (!pack)
                    {
                        // it has learnt which way the hunter dodges and jumps a little to that side
                        if (g.Expects == Habit.DodgeLeft) lead = Rotate(lead, 0.20);
                        if (g.Expects == Habit.DodgeRight) lead = Rotate(lead, -0.20);
                    }
                    g.AttackDir = lead;
                    Turn(g, Angle(lead), 9);
                }
                if (g.Timer < g.Attack.Windup) return;
                g.Mood = GhostMood.Attack;
                g.Timer = 0;
                g.HasHit = false;
                g.BlowFrom = g.Position;
                Attacks++;
                bool hook = g.Attack.Shape is AttackShape.HookLeft or AttackShape.HookRight;
                double launch = hook ? 4.2 : pack && g.Expects == Habit.DodgeBack ? 16.5 : 13;
                g.Velocity = g.AttackDir * launch;
                Tell(DuelEventKind.Leap, g.Position);
                return;

            case GhostMood.Attack:
                {
                    bool hookAttack = g.Attack!.Shape is AttackShape.HookLeft or AttackShape.HookRight;
                    double fly = hookAttack ? 4.2 : pack && g.Expects == Habit.DodgeBack ? 16.5 : 13;
                    double drag = hookAttack ? 0.65 : 0.35;
                    g.Velocity = g.AttackDir * (fly * (1 - drag * g.Timer / g.Attack.Active));
                }
                TryHit(g);
                if (g.Timer < g.Attack.Active && !g.HasHit) return;
                bool landed = g.HasHit;
                bool readHabit = pack && g.Expects != Habit.None;
                EndAttack(g);
                g.Mood = GhostMood.Exposed;
                g.Timer = pack
                    ? (landed ? -0.35 : readHabit ? (lit ? -0.95 : -0.55) : (lit ? -1.70 : -0.90))
                    : (lit ? -1.35 : -0.7);
                g.Attack = null;
                g.Cooldown = pack
                    ? (readHabit ? 0.90 + 0.45 * Roll() : 1.25 + 0.65 * Roll())
                    : 2.2 + 1.2 * Roll();
                return;
        }

        if (g.Seal != null || g.Still) { g.Velocity *= 0.9; Turn(g, Angle(to), 5); return; }

        if (lit && g.InDark)
        {
            // the shadow has been pulled away from it
            g.Mood = GhostMood.Exposed;
            g.Timer = pack ? -0.35 : -0.75;
            Tell(DuelEventKind.Caught, g.Position);
            return;
        }

        Turn(g, Angle(to), 6);
        // the shadows of a room can lie so that no leap out of them reaches the hunter, below a gallery or behind a column: then it gives them up
        g.Waited = Loft != null && g.Cooldown <= 0 && MayAttack(g) ? g.Waited + Dt : 0;
        g.Lurks = g.Cooldown <= 0 ? g.Lurks + Dt : 0;
        g.DarkTime += Dt;
        if (g.DarkTime > (IsLargeLevel && dist > 12 ? 1.2 : 0.35))
        {
            g.DarkTime = 0;
            bool ways = darkWays && LookForWays(g.Position, g.Radius * 0.85);
            g.Goal = IsLargeLevel && dist > 12 ? g.Knows : ChooseSpot(g, ways);
            g.Over = ways ? DarkStep(g.Position, g.Goal) : null;
        }
        if (g.Over is { } next && next.Distance(g.Position) < 0.25) g.Over = null;
        Walk(g, g.Over ?? g.Goal, lit ? (pack ? 4.6 : 3.3) : (pack ? 4.8 : 4.4));

        if (IsLargeLevel && dist > 12) return;
        if (g.Cooldown > 0 || !MayStrike(g) || dist > (pack ? 5.4 : 5.0) || dist < 0.8) return;
        bool noShade = Light.Open && (Light.Dark.Count == 0 || Loft != null && noCover);
        var start = g.Position;
        if (Light.Open && !noShade && Low <= 0)
        {
            if (lit)
            {
                if (!pack || dist > 3.2) return;
            }
            else
            {
                var edge = Light.NearestBorder(g.Position);
                if (edge == null || edge.Value.Distance > (pack ? 1.25 : 0.75)) return;
                var lean = (edge.Value.Point - g.Position).Normalized;
                start = edge.Value.Point + lean * 0.45;
                if (pack && (Blocked(start, Hunter) || !Level.HasLineOfSight(start, Hunter, 0.05)))
                    start = edge.Value.Point + lean * 0.90;
            }
        }
        if (Blocked(start, Hunter) || !Level.HasLineOfSight(start, Hunter, 0.05))
        {
            if (!pack || !Level.HasLineOfSight(g.Position, Hunter, 0.05) || Blocked(g.Position, Hunter)) return;
            start = g.Position;
        }
        g.Goal = start;
        g.Expects = Memory.Expect;
        var leap = GhostAttack.Leap;
        if (pack)
        {
            leap = g.Expects switch
            {
                Habit.DodgeBack => leap with { Windup = 0.76, Active = 0.54, Damage = 34 },
                Habit.DodgeLeft => new GhostAttack(AttackShape.HookLeft, 0.72, 0.34, 0.10, 3.6, 132, 62, 34),
                Habit.DodgeRight => new GhostAttack(AttackShape.HookRight, 0.72, 0.34, 0.10, 3.6, 132, -62, 34),
                Habit.Glare => leap with { Windup = 0.72, Active = 0.46, Reach = 1.02, Damage = 36 },
                _ => leap with { Windup = noShade ? 0.85 : 0.74, Damage = 16 }
            };
        }
        else if (noShade) leap = leap with { Windup = 0.95 };
        Begin(g, leap, to);
        if (g.Expects is Habit.DodgeLeft or Habit.DodgeRight || pack && g.Expects is Habit.DodgeBack or Habit.Glare)
            Tell(DuelEventKind.LearnedHabit, g.Position, (int)g.Expects);
    }

    private static Vector2d Rotate(Vector2d v, double a) => new(v.x * Math.Cos(a) - v.y * Math.Sin(a), v.x * Math.Sin(a) + v.y * Math.Cos(a));

    /// <summary>
    /// Where to wait: in the dark, behind the hunter's back, on the other side from the warden, near enough to jump.
    /// </summary>
    private Vector2d ChooseSpot(DuelGhost g, bool ways)
    {
        if (!Light.Open)
        {
            var behind = g.Knows - Aim * 2.6;
            return Level.ResolveCircleCollision(behind, 0.5);
        }
        var warden = Ghosts.FirstOrDefault(o => o.Alive && !o.Asleep && o.Kind == GhostKind.Warden);
        Vector2d? best = null;
        double most = double.MinValue;
        foreach (var p in g.Waited > Patience ? Array.Empty<Vector2d>() : DarkSpots(g.Radius).Concat(EdgeSpots(g)))
        {
            var d = p - Hunter;
            double l = d.Length;
            // below a gallery there is no stair to come nearer by: a shadow it cannot leap from is no place to wait
            if (l < 1.5 || Loft != null && (l > (Ledge != null ? 4.8 : 6) || Apart(p, Hunter))) continue;
            var u = d / l;
            double score = -0.9 * u.Dot(Aim) - 0.35 * Math.Abs(l - 3.6) - 0.22 * (ways && g.Lurks < LurksAtMost ? WayTo(p) : (p - g.Position).Length);
            if (warden != null) score -= 0.6 * u.Dot((warden.Position - Hunter).Normalized);
            if (g.Cooldown <= 0.3 && (Light.NearestBorder(p)?.Distance ?? 9) < 0.5) score += 0.8;
            if (score > most) { most = score; best = p; }
        }
        noCover = best == null;
        if (best != null) return best.Value;
        // no shadow left anywhere: keep away, on the far side
        // (and the other way round, when it has come to stand in a corner from which it cannot leap either)
        double turn = Loft != null && g.Waited > 1.5 * Patience && (int)(g.Waited / Patience) % 2 == 1 ? -0.5 : 0.5;
        var away = Hunter + Rotate((g.Position - Hunter).Normalized, turn) * 4.4;
        away = Level.ResolveCircleCollision(away, 0.6);
        if (!Apart(away, Hunter)) return away;
        // up on the loft or on the stairs that would lie behind the wall
        return Enumerable.Range(0, 16).Select(i => Level.ResolveCircleCollision(Hunter + Rotate(new Vector2d(3.4, 0), i * Math.PI / 8), 0.6))
            .Where(p => !Apart(p, Hunter)).DefaultIfEmpty(Hunter).MaxBy(p => (p - Hunter).Length);
    }

    /// <summary>In a room with a loft: all shadows lie beyond the wall or far away, so the lurker has to come through the light.</summary>
    private bool noCover;
    private const double Patience = 3;
    /// <summary>So long it waits for a dark way to the hunter; then it comes through the light.</summary>
    public const double LurksAtMost = 2.5;

    private IEnumerable<Vector2d> EdgeSpots(DuelGhost g)
    {
        foreach (var s in Light.Borders)
            foreach (double t in new[] { -0.6, 0.0, 0.6 })
            {
                var p = s.Center + s.Direction * (s.Extent * t);
                var n = s.Direction.Perp * 0.38;
                foreach (var q in new[] { p + n, p - n })
                    if (Light.IsDark(q) && (Level.ResolveCircleCollision(q, g.Radius) - q).Length < 1e-6) yield return q;
            }
    }
}
