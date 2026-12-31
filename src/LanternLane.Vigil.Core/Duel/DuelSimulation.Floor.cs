using g3;

namespace LanternLane.Vigil.Core.Duel;

/// <summary>A slab that a wave has left standing up against the foot of a pillar.</summary>
public sealed class RaisedStone
{
    public required int Id { get; init; }
    public required Vector2d At { get; init; }
    /// <summary>The way the wave ran when it broke there: the slab leans back against it.</summary>
    public required Vector2d Way { get; init; }
    public double Age { get; set; }
}

/// <summary>
/// The bell-ringer's hammer sends its ring through the floor as well. Where stone stops the wave, the slab in front of it stays up. For the
/// hunter it is slow and loud to walk over; she is blind and trips over it when a noise draws her that way.
/// </summary>
public sealed partial class DuelSimulation
{
    public const int MostRaised = 6;
    public const double RaisedRadius = 0.75;
    /// <summary>So far before the stone that stops the wave the middle of the slab lies.</summary>
    public const double BeforeStone = 1.0;
    /// <summary>The walking speed that is left on a raised slab.</summary>
    public const double RaisedPace = 0.60;
    public const double StumbleTime = 1.1, StumbleHurt = 6;
    /// <summary>For so long after a fall she feels her way with the hammer and does not trip again.</summary>
    public const double StumbleRest = 9;

    public IReadOnlyList<RaisedStone> Raised => slabsUp;

    private readonly List<RaisedStone> slabsUp = new();
    private int nextRaised = 1;

    /// <summary>The slab somebody at this place stands on, if it has been raised.</summary>
    public RaisedStone? RaisedUnder(Vector2d p) => slabsUp.FirstOrDefault(r => r.At.DistanceSquared(p) < RaisedRadius * RaisedRadius);

    /// <summary>Where a wave from here will break: before the three nearest stones it reaches, with the distance it has to run.</summary>
    private List<(double Far, Vector2d At)> Breaks(Vector2d from, double reach)
    {
        var all = new List<(double Far, Vector2d At)>();
        foreach (var o in Level.Obstacles)
        {
            if (!o.Active) continue;
            var foot = o.Polygon.Outer.SegmentItr().Select(e => e.NearestPoint(from)).MinBy(q => q.DistanceSquared(from));
            double far = foot.Distance(from);
            if (far < 1.7 || far > reach) continue;
            var at = foot - (foot - from) / far * BeforeStone;
            if (Level.HasLineOfSight(from, at, 0.02)) all.Add((far, at));
        }
        return all.OrderBy(b => b.Far).Take(3).ToList();
    }

    /// <summary>The ring has run this far: the slabs it has pushed against stone stay up.</summary>
    private void RaiseStones(SoundRing r)
    {
        foreach (var (far, at) in r.Breaks)
        {
            if (far > r.Radius || far <= r.RaisedTo) continue;
            if (slabsUp.Any(o => o.At.Distance(at) < RaisedRadius * 1.6)) continue;
            if (slabsUp.Count == MostRaised) Settle(slabsUp[0]);
            slabsUp.Add(new RaisedStone { Id = nextRaised++, At = at, Way = (at - r.Origin).Normalized });
            Tell(DuelEventKind.FloorRaised, at);
        }
        r.RaisedTo = r.Radius;
    }

    private void Settle(RaisedStone s)
    {
        slabsUp.Remove(s);
        Tell(DuelEventKind.FloorSettled, s.At);
    }

    private void StepRaised()
    {
        foreach (var s in slabsUp) s.Age += Dt;
        foreach (var g in Ghosts)
        {
            if (slabsUp.Count == 0) return;
            if (g.Kind != GhostKind.BellRinger || !g.Alive || g.Seal != null || g.Mood is not (GhostMood.Hunt or GhostMood.Search)) continue;
            // whoever stands still on a slab that has just come up does not trip
            if (g.Velocity.Length < 0.8 || RaisedUnder(g.Position) is not { } s || Time < BellState(g).SteadyUntil) continue;
            BellState(g).SteadyUntil = Time + StumbleRest;
            Settle(s);
            Wound(g, StumbleHurt);
            if (!g.Alive) continue;
            Stun(g, StumbleTime);
            Tell(DuelEventKind.Stumbled, g.Position, StumbleTime);
        }
    }
}
