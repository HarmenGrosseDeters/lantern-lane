using g3;
using LanternLane.Vigil.Core.Geometry;

namespace LanternLane.Vigil.Core.Duel;

/// <summary>
/// The end of a part of a fight: a ghost that has somewhere to go (<see cref="DuelGhost.FleesTo"/>) is not gone when its health is, it runs.
/// Nothing touches it on the way, its wounds stay, and the hunter keeps a piece of its plate.
/// </summary>
public sealed partial class DuelSimulation
{
    public const double FleesAt = 4.4, ClimbsAt = 3.0;
    /// <summary>Nobody runs longer than this to the first place; whoever is stuck goes straight through.</summary>
    private const double LongestRun = 8;
    public const double PicksUpAt = 0.9;

    /// <summary>The piece of plate that lies there for the hunter, in the room.</summary>
    public PlateLoot? Loot { get; private set; }
    /// <summary>The share of every blow that the hunter's armour takes.</summary>
    public double ArmourShare { get; set; }

    private void Flee(DuelGhost g)
    {
        GiveUp(g);
        // out of the fight from now on, as in a room the hunter has not entered
        g.Asleep = true;
        g.Mood = GhostMood.Flee;
        g.Attack = null;
        g.Seal = null;
        g.Carries = g.Smashing = g.RunsForGap = g.Faded = g.Dazzled = g.Blinded = false;
        g.ThrownTo = null;
        g.Hp = 0;
        g.Timer = 0;
        g.GoalAge = 99;
        g.Path.Clear();
        lurkerCame = true;
        foreach (var o in Ghosts) if (o != g && o.Alive) Leave(o);
        Tell(DuelEventKind.Fled, g.Position);
        if (g.BestPiece == null) return;
        Loot = new PlateLoot(g.BestPiece, true);
        Tell(DuelEventKind.PlateLeft, Loot.At);
    }

    private void StepFlight(DuelGhost g)
    {
        var way = g.FleesTo!;
        g.Timer += Dt;
        g.GoalAge += Dt;
        g.Flash = Math.Max(0, g.Flash - Dt);
        var to = way[g.FleesPast] - g.Position;
        bool inside = g.FleesPast == 0;
        if (to.Length < (inside ? 0.35 : 0.12))
        {
            if (inside)
            {
                if (Loot == null)
                {
                    Drop(new Polygon2d(RimPiece.Select(g.ToWorld)), true, new Vector2d(1.2, -2.2), 0.5);
                    Loot = new PlateLoot(Pieces[^1], false);
                    Tell(DuelEventKind.PlateLeft, Loot.At);
                }
                Tell(DuelEventKind.GrilleTorn, way[0]);
            }
            if (++g.FleesPast < way.Count) return;
            Leave(g);
            return;
        }
        if (inside && g.Timer < LongestRun)
        {
            g.Slow = 0;
            Walk(g, way[0], FleesAt / g.Pace);
            g.Position = Level.ResolveCircleCollision(g.Position + g.Velocity * Dt, g.Radius * 0.85);
        }
        else
        {
            g.Velocity = to.Normalized * Math.Min(ClimbsAt, to.Length / Dt);
            g.Position += g.Velocity * Dt;
        }
        if (g.Velocity.Length > 0.3) Turn(g, Angle(g.Velocity), 9);
    }

    private void PickUp()
    {
        if (Loot is not { Taken: false } loot || Lost || loot.At.Distance(Hunter) > PicksUpAt) return;
        loot.Taken = true;
        ArmourShare = Math.Max(ArmourShare, loot.Guards);
        Tell(DuelEventKind.PlateTaken, loot.At, loot.Guards);
    }

    /// <summary>For whoever cut nothing off: a piece of the rim that breaks at the grille, in his own frame.</summary>
    private static readonly Vector2d[] RimPiece = Enumerable.Range(0, 5).Select(i => Rim(i, 0.80)).Concat(Enumerable.Range(0, 5).Select(i => Rim(4 - i, 0.52))).ToArray();

    private static Vector2d Rim(int i, double r) => new(Math.Cos(1.9 + 0.12 * i) * r, Math.Sin(1.9 + 0.12 * i) * r);
}

/// <summary>A piece of the verger's plate on the floor that becomes the hunter's armour.</summary>
/// <param name="Cut">The hunter has cut it off; otherwise it is the piece everybody gets.</param>
public sealed record PlateLoot(CutPiece Piece, bool Cut)
{
    public Vector2d At => VigilLevelGeometry.ComputeCentroid(Piece.Now);
    public bool Taken { get; internal set; }
    /// <summary>The share of a blow it takes: 8 % for the rim, up to 20 % for a large piece.</summary>
    public double Guards => Cut ? Math.Clamp(0.08 + 0.20 * Math.Abs(Piece.Ring.SignedArea), 0.10, 0.20) : 0.08;
}
