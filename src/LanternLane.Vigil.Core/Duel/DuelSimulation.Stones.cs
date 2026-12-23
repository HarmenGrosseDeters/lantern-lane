using g3;
using LanternLane.Vigil.Core.Geometry;

namespace LanternLane.Vigil.Core.Duel;

/// <summary>A block that a fallen pillar has left. The verger can throw it once; it stops nobody.</summary>
public sealed class LooseStone
{
    public required int Id { get; init; }
    public required Vector2d At { get; set; }
    /// <summary>Where the pillar stood that it comes from.</summary>
    public required Vector2d From { get; init; }
    public required double Fell { get; init; }
}

/// <summary>A block in the air. Where it lands is settled when it leaves the hands.</summary>
public sealed class FlyingStone
{
    public required LooseStone Stone { get; init; }
    public required DuelGhost By { get; init; }
    public required Vector2d From { get; init; }
    public required Vector2d To { get; init; }
    /// <summary>The stone in the way that takes the blow, or null when the block reaches the floor.</summary>
    public int? Into { get; init; }
    public required double Flight { get; init; }
    public double Age { get; set; }
}

/// <summary>The verger throws what is left of a fallen pillar.</summary>
public sealed partial class DuelSimulation
{
    public const double BlockRadius = 0.34, ThrowRadius = 0.90, ThrowFlight = 0.45;
    /// <summary>The block hangs over his head from this moment of the wind-up. From then on a glare makes him drop it on himself.</summary>
    public const double Heaved = 0.45;
    public const double ThrowFar = 11, ThrowNear = 1.2;
    /// <summary>He aims so far ahead of a walking hunter, and so far to the side they usually dodge to.</summary>
    public const double ThrowLead = 1.2, ThrowAside = 0.9;
    private const double KeepsAway = 3.4, KeepsAwayFor = 0.8, FetchFrom = 4.5, FetchTime = 3.5, ThrowsBelow = 0.75, AngryRest = 5, Glide = 6.5, BetweenThrows = 5, DroppedDamage = 12, DroppedStun = 1.6;

    public List<LooseStone> Stones { get; } = new();
    public List<FlyingStone> Flying { get; } = new();
    private int nextStone;

    /// <summary>
    /// So many pillars of a choir crack and lose blocks but never fall. Without any shadow or cover varied play won 41 % instead of 74 %, and
    /// whoever kept away from him had lost all four after half a fight.
    /// </summary>
    public const int PillarsThatHold = 2;
    private readonly int pillarsAtFirst;

    private int Standing => Level.Obstacles.Count(o => o.Active && o.Kind == ObstacleKind.BrittlePillar);

    /// <summary>A room built round one or two pillars is about breaking them, so there they fall.</summary>
    private bool LastToStand() => pillarsAtFirst > PillarsThatHold && Standing <= PillarsThatHold;

    /// <summary>What a break leaves to throw: one block where a piece was bitten out, two more where the rest of the pillar stood.</summary>
    private void LeaveBlocks(Vector2d at, Vector2d away, int count)
    {
        for (int i = 0; i < count; i++)
        {
            double turn = (i - (count - 1) / 2.0) * 1.9;
            var d = new Vector2d(away.x * Math.Cos(turn) - away.y * Math.Sin(turn), away.x * Math.Sin(turn) + away.y * Math.Cos(turn));
            Stones.Add(new LooseStone { Id = nextStone++, At = Level.ResolveCircleCollision(at + d * 0.85, 0.6), From = at, Fell = Time });
        }
    }

    /// <summary>
    /// When the hunter keeps away he goes for a block, and once, when he has lost much, also when they do not. If none lies near he breaks one out of a
    /// pillar. True while he is busy with that.
    /// </summary>
    private bool Fetch(DuelGhost g, Vector2d to, double dist)
    {
        g.FarTime = dist > KeepsAway ? g.FarTime + Dt : 0;
        if (!g.Throws || Lessons is { Over: false } || Ghosts.Any(o => o != g && o.Busy)) { g.Fetches = null; return false; }
        bool angry = Time >= g.NextThrow + (g.HasThrown ? AngryRest : 0) && g.Hp < g.MaxHp * ThrowsBelow && Ghosts.All(o => o == g || !o.Alive || o.Asleep);
        // on his way through the edge of a shadow towards the stairs he does not turn back for a block
        if (Loft != null && g.Forces > 0) { g.Fetches = null; return false; }
        if (g.FetchUntil <= Time)
        {
            if (Time < g.NextThrow || !angry && g.FarTime < KeepsAwayFor) return false;
            g.FetchUntil = Time + FetchTime;
        }
        if (!angry && dist < 2.2) { GiveUp(g); return false; }
        if (g.Fetches == null || !Stones.Contains(g.Fetches))
            g.Fetches = Stones.Where(s => (s.At - g.Position).Length < FetchFrom && Light.IsLit(s.At) && !Apart(g.Position, s.At)).MinBy(s => (s.At - g.Position).Length);
        var pillar = g.Fetches != null ? null : Level.Obstacles.Where(o => o.Active && o.Kind == ObstacleKind.BrittlePillar && !Apart(g.Position, o.Center) && (!IsLargeLevel || (o.Center - g.Position).Length <= 11.0)).MinBy(o => (o.Center - g.Position).Length);
        if (g.Fetches == null && pillar == null) { GiveUp(g); return false; }
        var way = (g.Fetches?.At ?? pillar!.Center) - g.Position;
        if (way.Length > (pillar != null ? 2.0 : g.Radius + 0.15))
        {
            // from the stairs the light can stand still for long, and a block beyond its edge would hold him there
            if (Loft != null) Held(g);
            // he glides away from a hunter who is close, and never shows them his back
            Walk(g, g.Position + way, dist < KeepsAway ? Glide : 3.3);
            Turn(g, Angle(to) + Guard(g), 5);
            if (Time + Dt >= g.FetchUntil) GiveUp(g);
            return true;
        }
        g.FetchUntil = Math.Max(g.FetchUntil, Time + GhostAttack.Throw.Windup);
        if (pillar != null)
        {
            g.Velocity *= 0.8;
            Turn(g, Angle(way), 6);
            if (g.Cooldown > 0 || !MayAttack(g)) return true;
            g.Smashing = true;
            g.FetchUntil = Time + FetchTime;
            Begin(g, GhostAttack.Slam with { Windup = 0.9 }, way);
            return true;
        }
        g.Velocity *= 0.8;
        Turn(g, Angle(to), 5);
        if (g.Cooldown > 0 || !MayAttack(g)) return true;
        g.Expects = Memory.Expect;
        if (g.Expects != Habit.None) Tell(DuelEventKind.LearnedHabit, g.Position, (int)g.Expects);
        g.Lands = Target(g);
        g.HasThrown = true;
        Begin(g, GhostAttack.Throw, to);
        return true;
    }

    private void GiveUp(DuelGhost g) => (g.Fetches, g.FetchUntil, g.NextThrow) = (null, 0, Time + BetweenThrows);

    /// <summary>Where the block would come down if it were thrown now.</summary>
    private Vector2d Target(DuelGhost g)
    {
        var lead = HunterVelocity * ThrowFlight;
        if (lead.Length > ThrowLead) lead = lead.Normalized * ThrowLead;
        var line = (Hunter - g.Position).Normalized;
        if (g.Expects == Habit.DodgeLeft) lead = line.Perp * -ThrowAside;
        else if (g.Expects == Habit.DodgeRight) lead = line.Perp * ThrowAside;
        else if (g.Expects == Habit.DodgeBack) lead = line * ThrowAside;
        var d = Hunter + lead - g.Position;
        d = d.Normalized * Math.Clamp(d.Length, ThrowNear, ThrowFar);
        return Level.ResolveCircleCollision(g.Position + d, BlockRadius);
    }

    /// <summary>One moment of the wind-up. The shadow on the floor stands still for as long as the direction of every other blow does.</summary>
    private void AimThrow(DuelGhost g)
    {
        g.Velocity *= 0.8;
        if (g.Fetches != null && g.Timer >= Heaved && !g.Carries)
        {
            g.Carries = true;
            Tell(DuelEventKind.StoneLifted, g.Position);
        }
        if (g.Timer < GhostAttack.Throw.Windup - GhostAttack.Lock && Light.IsLit(g.Position))
        {
            // the shadow glides, it does not jump
            var want = Target(g) - g.Lands;
            g.Lands += want.Length > 9 * Dt ? want.Normalized * (9 * Dt) : want;
        }
        var to = g.Lands - g.Position;
        if (to.Length > 1e-6) g.AttackDir = to.Normalized;
        Turn(g, Angle(g.AttackDir), 7);
    }

    private void Release(DuelGhost g)
    {
        if (g.Fetches is not { } stone) return;
        var (at, into) = InTheWay(g);
        double far = (g.Lands - g.Position).Length;
        Flying.Add(new FlyingStone { Stone = stone, By = g, From = g.Position, To = at, Into = into, Flight = ThrowFlight * (far > 1e-6 ? (at - g.Position).Length / far : 1) });
        Stones.Remove(stone);
        g.Fetches = null;
        g.Carries = false;
        g.FetchUntil = 0;
        g.NextThrow = Time + BetweenThrows;
    }

    /// <summary>The first standing stone between him and the place he aims at.</summary>
    private (Vector2d At, int? Into) InTheWay(DuelGhost g)
    {
        var line = new Segment2d(g.Position, g.Lands);
        double best = double.MaxValue;
        int? into = null;
        foreach (var o in Level.Obstacles.Where(o => o.Active))
            for (int i = 0, n = o.Polygon.Outer.VertexCount; i < n; i++)
            {
                var hit = new IntrSegment2Segment2(line, new Segment2d(o.Polygon.Outer[i], o.Polygon.Outer[(i + 1) % n]));
                if (!hit.Find() || hit.Quantity == 0) continue;
                double t = (hit.Point0 - g.Position).Dot(g.AttackDir);
                if (t < best) (best, into) = (t, o.Id);
            }
        return into == null ? (g.Lands, null) : (g.Position + g.AttackDir * best, into);
    }

    /// <summary>What the block will break if he throws it now, for the display.</summary>
    private IEnumerable<StoneBreak> ThrowBreaks(DuelGhost g)
    {
        if (g.Timer < GhostAttack.Throw.Windup - GhostAttack.Lock) yield break;
        var (at, into) = InTheWay(g);
        if (Level.Obstacles.FirstOrDefault(o => o.Id == into && o.Kind == ObstacleKind.BrittlePillar) is { } o) yield return Broken(o, at, g.AttackDir);
    }

    private StoneBreak Broken(LevelObstacle o, Vector2d at, Vector2d dir) => announced[o.Id] = StoneBreak.Of(o, at - dir, dir, announced.GetValueOrDefault(o.Id));

    private void StepStones()
    {
        foreach (var g in Ghosts)
            g.Faded = g.Alive && g.Throws && g.FetchUntil > Time && !g.Carries && (g.Mood == GhostMood.Hunt || g.Smashing || g.Mood == GhostMood.Windup && g.Attack!.Shape == AttackShape.Throw || g.Mood == GhostMood.Recover && g.Attack?.Shape == AttackShape.Slam);
        foreach (var g in Ghosts)
        {
            if (g.Fetches == null || g is { Alive: true, Attack.Shape: AttackShape.Throw } || g is { Alive: true, Carries: false } && g.Mood is GhostMood.Hunt or GhostMood.Recover) continue;
            // something has stopped him: what hung over his head comes down on it
            if (g.Carries)
            {
                Stones.Remove(g.Fetches);
                Tell(DuelEventKind.StoneLanded, g.Position, 0.6);
                if (g is { Alive: true, Mood: GhostMood.Stunned })
                {
                    Wound(g, DroppedDamage);
                    if (g.Alive) g.Timer = Math.Min(g.Timer, -DroppedStun);
                }
            }
            g.Carries = false;
            g.Fetches = null;
            g.FetchUntil = 0;
            g.NextThrow = Time + BetweenThrows;
        }
        for (int i = Flying.Count - 1; i >= 0; i--)
        {
            var f = Flying[i];
            f.Age += Dt;
            if (f.Age < f.Flight) continue;
            Flying.RemoveAt(i);
            Tell(DuelEventKind.StoneLanded, f.To, 1);
            if (f.Into != null)
            {
                if (Level.Obstacles.FirstOrDefault(o => o.Id == f.Into && o.Active && o.Kind == ObstacleKind.BrittlePillar) is { } o) BreakPillar(Broken(o, f.To, (f.To - f.From).Normalized), f.By);
                continue;
            }
            if (Lost || Safe > 0 || (Hunter - f.To).Length > ThrowRadius + HunterRadius * 0.85) continue;
            Hurt(f.By, GhostAttack.Throw.Damage);
        }
    }
}
