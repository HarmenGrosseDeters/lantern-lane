using g3;
using LanternLane.Vigil.Core.Geometry;

namespace LanternLane.Vigil.Core.Duel;

/// <summary>What is left of a pole in the stone after the hunter has cut the shaft: from the cut to where it sticks.</summary>
public sealed record PoleRest(Vector2d Cut, Vector2d In, int Stone);

/// <summary>
/// The Küster's pole meets the room. A side swing ends where it touches a pillar and sticks there for a moment, and so does the blow down that
/// bites one. While it sticks the shaft can be cut: what is left in his hands is his reach from then on, and he fights differently with it.
/// After he has been caught twice he does not swing beside stone any more.
/// </summary>
public sealed partial class DuelSimulation
{
    /// <summary>From his middle to the end of the pole, as far as his widest hook goes.</summary>
    public const double WholePole = 2.65;
    /// <summary>For so long the pole sticks after a side swing, and after the blow down.</summary>
    public const double SticksFor = 1.7, SticksDeep = 2.2;
    /// <summary>His hands hold it up to here; nobody cuts nearer to him.</summary>
    public const double PoleHands = 0.85;
    /// <summary>Nearer than this to stone he does not begin a swing towards it.</summary>
    public const double SwingRoom = 1.4;
    /// <summary>So often he is caught before he minds the stone.</summary>
    public const int LearnsAfter = 2;

    /// <summary>What his blow does when he has read the hunter and puts his whole weight behind the short pole.</summary>
    public const double ReadDamage = 34;
    /// <summary>He goes after somebody who always gives way to the same side: so much farther than the pole he reaches with that step.</summary>
    public const double StepsIn = 1.4;
    /// <summary>And after somebody who always backs away: he runs as far as that dodge goes, and the way takes him a moment.</summary>
    public static readonly GhostAttack Lunge = GhostAttack.Thrust with { Windup = 0.86, Active = 0.30, Reach = GhostAttack.Thrust.Reach + 2.4, Damage = ReadDamage };

    /// <summary>Blinded again and again, he fights on with one hand and holds the other before his eyes. That hand is free only while the pole is short.</summary>
    public static bool Shields(DuelGhost g) => g is { Sticks: true, Pole: < WholePole, Expects: Habit.Glare, Mood: GhostMood.Windup or GhostMood.Attack };

    /// <summary>With the short pole he goes after a dodge that he has seen coming.</summary>
    private static bool StepsAfter(DuelGhost g) => g is { Sticks: true, Pole: < WholePole, Expects: Habit.DodgeLeft or Habit.DodgeRight or Habit.DodgeBack };

    /// <summary>The ends of cut poles that still stick in stone.</summary>
    public List<PoleRest> PoleRests { get; } = new();

    /// <summary>
    /// Where a side swing meets a pillar: the step of its fan at which it does, the place on the stone and which stone it is.
    /// Null when nothing is in its way.
    /// </summary>
    public (int Step, Vector2d At, int Stone)? Meets(DuelGhost g, GhostAttack a, Vector2d from, Vector2d dir)
    {
        if (!g.Sticks || a.Shape is not (AttackShape.Sweep or AttackShape.LateSweep or AttackShape.HookLeft or AttackShape.HookRight)) return null;
        var near = Level.Obstacles.Where(o => o.Active && o.Kind == ObstacleKind.BrittlePillar && o.Polygon.Outer.DistanceSquared(from) < a.Reach * a.Reach).ToList();
        if (near.Count == 0) return null;
        double first = Angle(dir) + (a.Offset - a.Arc / 2) * Math.PI / 180;
        int all = (int)Math.Ceiling(a.Arc / 6);
        for (int i = 0; i <= all; i++)
        {
            double angle = first + a.Arc * Math.PI / 180 * i / all, least = 1;
            var way = new Vector2d(Math.Cos(angle), Math.Sin(angle)) * a.Reach;
            int stone = -1;
            foreach (var o in near)
            {
                var ring = o.Polygon.Outer;
                for (int k = 0; k < ring.VertexCount; k++)
                {
                    Vector2d p = ring[k] - from, edge = ring[(k + 1) % ring.VertexCount] - ring[k];
                    double across = way.DotPerp(edge);
                    if (Math.Abs(across) < 1e-12) continue;
                    double t = p.DotPerp(edge) / across, u = p.DotPerp(way) / across;
                    if (t >= 0 && t < least && u is >= 0 and <= 1) (least, stone) = (t, o.Id);
                }
            }
            if (stone >= 0) return (i, from + way * least, stone);
        }
        return null;
    }

    private static int Steps(GhostAttack a, double t) => (int)Math.Ceiling((int)Math.Ceiling(a.Arc / 6) * Math.Clamp(t * 1.2, 0.2, 1));

    /// <summary>A side swing under way ends at the stone, the blow down when it is over.</summary>
    private void MeetStone(DuelGhost g)
    {
        if (g.Mood == GhostMood.Attack && Meets(g, g.Attack!, g.BlowFrom, g.AttackDir) is { } met && Steps(g.Attack!, g.Timer / g.Attack!.Active) >= met.Step)
        {
            EndAttack(g);
            Stick(g, met.At, met.Stone, SticksFor);
        }
        else if (g.Mood == GhostMood.Recover && g.Bit is { } bit) Stick(g, bit.At, bit.Stone, SticksDeep);
    }

    private void Stick(DuelGhost g, Vector2d at, int stone, double time)
    {
        (g.Mood, g.Timer, g.StuckFor, g.StuckAt, g.StuckStone, g.Attack, g.Bit) = (GhostMood.Stuck, 0, time, at, stone, null, null);
        g.Caught++;
        Pause = Math.Max(Pause, 0.06);
        Tell(DuelEventKind.PoleStuck, at, time);
    }

    private void StepStuck(DuelGhost g)
    {
        g.Velocity *= 0.7;
        var to = g.StuckAt - g.Position;
        Turn(g, Angle(to), 6);
        // the stone he holds on to has gone
        bool holds = Level.Obstacles.Any(o => o.Id == g.StuckStone && o.Active);
        if (holds && g.Timer < g.StuckFor) return;
        (g.Mood, g.Cooldown) = (GhostMood.Hunt, Math.Max(g.Cooldown, 0.5));
        Tell(DuelEventKind.PoleFree, g.StuckAt);
    }

    /// <summary>The part of the shaft that can be cut now, from his hands to the stone.</summary>
    public Segment2d? Shaft(DuelGhost g)
    {
        if (g is not { Alive: true, Asleep: false, Mood: GhostMood.Stuck }) return null;
        var way = g.StuckAt - g.Position;
        return way.Length < PoleHands + 0.1 ? null : new Segment2d(g.Position + way.Normalized * PoleHands, g.StuckAt);
    }

    /// <summary>Does a stroke between these points cross the shaft of a pole that sticks? Such a stroke goes where it was drawn.</summary>
    private bool CrossesShaft(Vector2d a, Vector2d b) => Ghosts.Any(g => Shaft(g) is { } s && Crossing(s, a, b) != null);

    private static double? Crossing(Segment2d shaft, Vector2d a, Vector2d b)
    {
        Vector2d s = shaft.P1 - shaft.P0, c = b - a, p = a - shaft.P0;
        double across = s.DotPerp(c);
        if (Math.Abs(across) < 1e-12) return null;
        double t = p.DotPerp(c) / across, u = p.DotPerp(s) / across;
        return t is >= 0 and <= 1 && u is >= 0 and <= 1 ? t : null;
    }

    private void CutPoles(Vector2d a, Vector2d b)
    {
        foreach (var g in Ghosts)
        {
            if (Shaft(g) is not { } shaft || Crossing(shaft, a, b) is not { } t) continue;
            var at = shaft.P0 + (shaft.P1 - shaft.P0) * t;
            double left = (at - g.Position).Length;
            // a stroke past the end of what he has left takes nothing off
            if (left >= g.Pole - 0.02) continue;
            double lost = g.Pole - left;
            g.Pole = left;
            PoleRests.Add(new PoleRest(at, g.StuckAt, g.StuckStone));
            Pause = 0.12;
            Stun(g, 0.7);
            // he staggers back from it, but nothing holds him: blows do not count double
            g.ThrownTo = g.Heading;
            Tell(DuelEventKind.PoleCut, at, lost);
        }
    }

    /// <summary>What a blow becomes with the pole he has left.</summary>
    private static GhostAttack WithPole(DuelGhost g, GhostAttack a) => g.Pole >= WholePole ? a : a.Shape switch
    {
        AttackShape.Slam => a with { Reach = Math.Min(a.Reach, g.Pole + 0.75) },
        AttackShape.Sweep or AttackShape.LateSweep => a with { Reach = Math.Min(a.Reach, g.Pole + 0.2) },
        // the short end is quick
        AttackShape.HookLeft or AttackShape.HookRight when StepsAfter(g) => a with
        {
            // the step takes longer than a dodge keeps the hunter safe
            Active = 0.24, Reach = g.Pole + StepsIn, Arc = a.Arc + 10, Offset = a.Offset - 5 * Math.Sign(a.Offset), Damage = ReadDamage
        },
        AttackShape.HookLeft or AttackShape.HookRight => a with { Reach = Math.Min(a.Reach, g.Pole + 0.3), Windup = 0.85 * a.Windup },
        // he puts his weight behind the short one
        AttackShape.Thrust => a with { Reach = g.Pole + 0.8 + a.Reach - GhostAttack.Thrust.Reach },
        _ => a
    };

    /// <summary>How he fights with the pole he has, and beside stone once he knows what it does.</summary>
    private GhostAttack ByPole(DuelGhost g, GhostAttack wanted, Vector2d to)
    {
        if (g.Pole < WholePole)
            return g.Expects switch
            {
                Habit.DodgeLeft or Habit.DodgeRight => wanted,
                Habit.Glare => GhostAttack.Thrust with { Damage = ReadDamage, Windup = GhostAttack.Thrust.Windup + 0.35 },
                Habit.DodgeBack => Lunge,
                _ => Roll() < 0.3 ? GhostAttack.Thrust with { Windup = GhostAttack.Thrust.Windup + 0.35 } : GhostAttack.Thrust
            };
        if (Meets(g, wanted, g.Position, to) is not { } met) return wanted;
        // right beside the stone there is no room to swing at all
        if (met.At.Distance(g.Position) < SwingRoom) return GhostAttack.Thrust;
        if (g.Caught < LearnsAfter) return wanted;
        Tell(DuelEventKind.MindsStone, g.Position);
        return GhostAttack.Thrust;
    }
}
