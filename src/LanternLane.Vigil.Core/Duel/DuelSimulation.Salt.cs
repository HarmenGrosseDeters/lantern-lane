using g3;
using LanternLane.Vigil.Core.Geometry;

namespace LanternLane.Vigil.Core.Duel;

public sealed partial class DuelSimulation
{
    public const double SaltFull = 17, SaltSpacing = 0.25, SaltResume = 1.6, SaltLife = 12, LargestSeal = 24, SmallestSeal = 0.8;

    public double Salt { get; private set; } = SaltFull;
    /// <summary>The line on the floor, oldest first, with the age of each grain.</summary>
    public List<(Vector2d At, double Age)> SaltLine { get; } = new();
    public SaltSeal? Seal { get; private set; }

    private bool saltDrawing;
    /// <summary>Salt is running now.</summary>
    public bool Strewing => saltDrawing;
    private double saltRest;

    private void StepSalt(in DuelInput input)
    {
        for (int i = 0; i < SaltLine.Count; i++) SaltLine[i] = (SaltLine[i].At, SaltLine[i].Age + Dt);
        SaltLine.RemoveAll(s => s.Age > SaltLife);

        bool can = input.SaltHeld && Salt > 0 && State is HunterState.Free or HunterState.Dodge && input.SaltHeld;
        if (can && !saltDrawing && SaltLine.Count > 0)
        {
            // who let go, struck or was hit goes on where the line ended; anywhere else a new line begins and the old one no longer counts
            var end = SaltLine[^1].At;
            double gap = (Hunter - end).Length;
            if (gap > SaltResume || SaltLine[^1].Age > SaltLife - 1) SaltLine.Clear();
            else for (int k = 1, n = (int)(gap / SaltSpacing); k < n; k++) SaltLine.Add((end + (Hunter - end) * k / n, 0));
        }
        saltDrawing = can && Salt > 0;
        saltRest = saltDrawing ? 0 : saltRest + Dt;
        if (saltRest > 0.8) Salt = Math.Min(SaltFull, Salt + 2.0 * Dt);

        if (saltDrawing)
        {
            if (SaltLine.Count == 0) { SaltLine.Add((Hunter, 0)); }
            else
            {
                double d = (Hunter - SaltLine[^1].At).Length;
                if (d >= SaltSpacing)
                {
                    Salt = Math.Max(0, Salt - d);
                    SaltLine.Add((Hunter, 0));
                    TryClose();
                }
            }
        }

        // a loose ghost that walks over an open line scatters it and is slowed
        foreach (var g in Ghosts)
        {
            if (!g.Alive || g.Asleep || g.Seal != null) continue;
            int gone = SaltLine.RemoveAll(s => s.Age > 0.15 && (s.At - g.Position).Length < g.Radius * 0.75);
            if (gone == 0) continue;
            g.Slow = 0.5;
            Tell(DuelEventKind.SaltScattered, g.Position, gone);
        }

        if (Seal == null) return;
        Seal.Life -= Dt;
        bool held = false;
        foreach (var g in Ghosts)
        {
            if (g.Seal != Seal) continue;
            if (!g.Alive) continue;
            held = true;
            Wound(g, (2.5 + 9.5 * Seal.Power) * Dt, quiet: true);
        }
        if (Seal.Life > 0 && (held || Seal.Holds == 0)) return;
        Tell(Seal.Holds > 0 ? DuelEventKind.SealBurnt : DuelEventKind.SealFizzled, VigilLevelGeometry.ComputeCentroid(Seal.Ring));
        foreach (var g in Ghosts) g.Seal = null;
        Seal = null;
    }

    private void Wound(DuelGhost g, double damage, bool quiet)
    {
        if (g.Hp - damage <= 0) { Wound(g, damage); return; }
        g.Hp -= damage;
    }

    /// <summary>
    /// Closed areas of the line together with the walls and pillars. A line from wall to wall across a corner closes as well as a ring.
    /// </summary>
    private void TryClose()
    {
        var tip = SaltLine[^1].At;
        bool near = false;
        for (int i = 0; i < SaltLine.Count - 7 && !near; i++) near = (SaltLine[i].At - tip).Length < 0.65;
        bool AtWall(Vector2d p) => Math.Sqrt(Level.OuterBoundary.DistanceSquared(p)) < HunterRadius + 0.14 ||
                                   Level.Obstacles.Any(o => o.Active && Math.Sqrt(o.Polygon.Outer.DistanceSquared(p)) < HunterRadius + 0.14);
        bool wall = SaltLine.Count > 5 && AtWall(tip) && SaltLine.Take(SaltLine.Count - 4).Any(s => AtWall(s.At));
        if (!near && !wall) return;

        var lines = new List<(Vector2d, Vector2d)>();
        for (int i = 1; i < SaltLine.Count; i++)
            if ((SaltLine[i].At - SaltLine[i - 1].At).Length < 3 * SaltSpacing) lines.Add((SaltLine[i - 1].At, SaltLine[i].At));
        for (int i = 0; i < SaltLine.Count - 7; i++)
            if ((SaltLine[i].At - tip).Length < 0.65) { lines.Add((tip, SaltLine[i].At)); break; }
        if (wall)
        {
            // the hunter cannot walk into the wall, so the line is carried on to it
            foreach (var s in SaltLine)
            {
                var q = Level.WallSegments.Select(w => new Segment2d(w.A, w.B).NearestPoint(s.At)).MinBy(p => (p - s.At).LengthSquared);
                if ((q - s.At).Length < HunterRadius + 0.14) lines.Add((s.At, q + (q - s.At) * 0.02));
            }
            lines.AddRange(Level.WallSegments);
        }

        SaltSealCell? best = null;
        int bestHeld = -1;
        foreach (var c in SaltSealGeometry.ExtractClosedSeals(lines, SmallestSeal, 0.03))
        {
            if (c.Area > LargestSeal || SaltShare(c.OuterPolygon) < 0.25) continue;
            if (Level.Obstacles.Any(o => o.Active && c.OuterPolygon.Contains(o.Center) && c.Area < o.Polygon.Area * 1.3)) continue;
            int held = Ghosts.Count(g => g.Alive && !g.Asleep && c.OuterPolygon.Contains(g.Position));
            if (held > bestHeld || (held == bestHeld && c.Area > best!.Area)) { best = c; bestHeld = held; }
        }
        if (best == null || (bestHeld == 0 && !near)) return;

        double power = Math.Clamp(3.5 / best.Area, 0.12, 1);
        bool hasBellRinger = Ghosts.Any(g => g.Alive && g.Kind == GhostKind.BellRinger);
        bool hunterShield = bestHeld == 0 && hasBellRinger
            && (best.OuterPolygon.Contains(Hunter) || Math.Sqrt(best.OuterPolygon.DistanceSquared(Hunter)) < 0.75);
        double life = bestHeld > 0 ? 2.6 + 4.0 * power : hunterShield ? 10.0 : 0.9;
        foreach (var g in Ghosts) g.Seal = null;
        Seal = new SaltSeal { Ring = best.OuterPolygon, Area = best.Area, Power = power, Life = life, FullLife = life, Holds = bestHeld, HunterShield = hunterShield };
        foreach (var g in Ghosts)
            if (g.Alive && !g.Asleep && best.OuterPolygon.Contains(g.Position))
            {
                g.Seal = Seal;
                g.RunsForGap = false;
                Stun(g, 0.8 + 0.9 * power);
            }
        SaltLine.Clear();
        Tell(DuelEventKind.SealClosed, best.Centroid, power);
    }

    private double SaltShare(Polygon2d ring)
    {
        double salt = 0, all = 0;
        for (int i = 0; i < ring.VertexCount; i++)
        {
            Vector2d a = ring[i], b = ring[(i + 1) % ring.VertexCount];
            double l = (b - a).Length;
            all += l;
            if (SaltLine.Any(s => (s.At - (a + b) * 0.5).Length < SaltSpacing)) salt += l;
        }
        return all > 0 ? salt / all : 0;
    }

    /// <summary>
    /// How far a line has closed around a ghost: the widest gap it could still leave through, as an angle, and its direction.
    /// </summary>
    private (double Gap, double Direction) WidestGap(DuelGhost g)
    {
        var angles = SaltLine.Where(s => (s.At - g.Position).Length < 4.2).Select(s => Math.Atan2(s.At.y - g.Position.y, s.At.x - g.Position.x)).OrderBy(a => a).ToList();
        if (angles.Count < 8) return (Math.PI * 2, 0);
        double best = 0, dir = 0;
        for (int i = 0; i < angles.Count; i++)
        {
            double a = angles[i], b = i + 1 < angles.Count ? angles[i + 1] : angles[0] + Math.PI * 2;
            if (b - a > best) { best = b - a; dir = (a + b) / 2; }
        }
        return (best, dir);
    }
}
