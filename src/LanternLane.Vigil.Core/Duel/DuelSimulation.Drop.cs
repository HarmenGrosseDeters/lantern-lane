using g3;

namespace LanternLane.Vigil.Core.Duel;

/// <summary>
/// A gap in a railing from which one drops to the ground, and never gets back up. In the plan the raised floor lies beside the ground with
/// a wall between them; the gap is not open in the plan, or light and blows would go through it.
/// </summary>
/// <param name="Edge">The gap, on the side of the raised floor.</param>
/// <param name="Down">The way out over the edge, across the wall.</param>
/// <param name="Across">From the edge to where one lands.</param>
/// <param name="High">How deep it goes.</param>
public sealed record Ledge(Segment2d Edge, Vector2d Down, double Across, double High)
{
    public double Time => Math.Sqrt(2 * High / 9.81);
}

public sealed partial class DuelSimulation
{
    /// <summary>So near to the edge one more step goes over it.</summary>
    public const double LedgeReach = 0.12;

    private Vector2d dropFrom, dropTo;

    public Ledge? Ledge { get; }

    /// <summary>How high above the ground the hunter still is on the way down; null while they stand on something.</summary>
    public double? Aloft => State == HunterState.Drop ? Ledge!.High * Math.Max(0, 1 - Math.Pow(StateTime / Ledge.Time, 2)) : null;

    private bool StepsOff(Vector2d way)
    {
        if (Ledge is not { } ledge || State is not (HunterState.Free or HunterState.Dodge) || way.Dot(ledge.Down) < 0.6) return false;
        // from the raised side only, and with the whole body in the gap
        double along = (Hunter - ledge.Edge.Center).Dot(ledge.Edge.Direction), off = (ledge.Edge.Center - Hunter).Dot(ledge.Down);
        if (Math.Abs(along) > ledge.Edge.Extent - HunterRadius * 0.5 || off < 0 || off > HunterRadius + LedgeReach) return false;
        dropFrom = Hunter;
        dropTo = Level.ResolveCircleCollision(Hunter + ledge.Down * (off + ledge.Across), HunterRadius);
        HunterVelocity = (dropTo - dropFrom) / ledge.Time;
        Enter(HunterState.Drop);
        // nothing reaches somebody in the air, and the first moment on the ground is theirs
        Safe = Math.Max(Safe, ledge.Time + 0.25);
        Tell(DuelEventKind.Dropped, Hunter, ledge.High);
        return true;
    }

    private void StepDrop()
    {
        double u = Math.Min(1, StateTime / Ledge!.Time);
        Hunter = dropFrom + (dropTo - dropFrom) * u;
        if (u < 1) return;
        HunterVelocity *= 0.2;
        stepLength = 0;
        Enter(HunterState.Free);
        Tell(DuelEventKind.Landed, Hunter, Ledge.High);
        Hear(Hunter, 12);
    }
}
