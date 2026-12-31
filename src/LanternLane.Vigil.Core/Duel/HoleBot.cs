using g3;

namespace LanternLane.Vigil.Core.Duel;

/// <summary>
/// Plays the room with the cut wall from the first line to the door, as a person would: draws a door-shaped piece, picks it up, holds it against the guard,
/// goes to the gap with it and walks over. For tests, pictures and the film.
/// </summary>
public sealed class HoleBot
{
    /// <summary>The line it draws: an uneven arch a little higher than the hunter.</summary>
    public static readonly IReadOnlyList<Vector2d> Arch = Enumerable.Range(0, 61).Select(i =>
    {
        double t = i / 60.0;
        const double half = 0.62, up = 1.50;
        var p = t < 0.36 ? new Vector2d(-half, up * t / 0.36) : t < 0.64 ? new Vector2d(-half * Math.Cos((t - 0.36) / 0.28 * Math.PI), up + 0.60 * Math.Sin((t - 0.36) / 0.28 * Math.PI)) : new Vector2d(half, up * (1 - t) / 0.36);
        return p + new Vector2d(0.03 * Math.Sin(17 * t), 0.02 * Math.Sin(23 * t));
    }).ToList();

    private int at, wait;
    /// <summary>Stands behind its shield so many blows long before it goes on.</summary>
    public int Bears { get; init; } = 1;
    private int borne;
    private readonly Random dice = new(7);
    private readonly Dictionary<string, double> notes = new();

    public (DuelInput Input, Vector2d? OnWall) Next(HoleRoom room, DuelSimulation s)
    {
        borne += room.News.Count(n => n.What == "borne");
        var none = (new DuelInput(Vector2d.Zero, s.Hunter + s.Aim * 2), (Vector2d?)null);
        if (wait > 0) { wait--; return none; }
        const double x = HoleRoom.Width / 2;
        if (room.Wall.Version == 0)
        {
            var before = new Vector2d(x, HoleRoom.WallY - 1.25);
            if (s.Hunter.Distance(before) > 0.15) return Go(s, before);
            if (at >= Arch.Count * 3) { at = 0; wait = 30; return none; }
            var p = Arch[Math.Min(at++ / 3, Arch.Count - 1)] + new Vector2d(x, 0);
            return (new DuelInput(Vector2d.Zero, new Vector2d(p.x, HoleRoom.WallY), BladeHeld: true), p);
        }
        var piece = room.Pieces.FirstOrDefault(p => !p.Gone);
        var guard = s.Ghosts.FirstOrDefault(g => g.Alive);
        if (piece is { Carried: false, Bridge: false } && guard is { Asleep: false }) return (DuelBots.Adapting(s, dice, notes), null);
        if (piece is { Carried: false, Bridge: false })
        {
            if (room.InHandsReach(s) == piece) { wait = 12; return (none.Item1 with { SaltHeld = true }, null); }
            return Go(s, new Vector2d(x, Math.Max(HoleRoom.WallY + 0.5, piece.At.y - 0.9)));
        }
        if (piece is { Bridge: true } || piece == null) return Go(s, s.Hunter.y < HoleRoom.GapSouth - 0.3 && piece != null && Math.Abs(s.Hunter.x - piece.At.x) > 0.1 ? new Vector2d(piece.At.x, HoleRoom.GapSouth - 0.5) : HoleRoom.Door);
        if (guard != null && s.Time < 60)
        {
            // behind the shield, face to face, until it has borne enough; then it is laid down and the blade speaks
            if (borne >= Bears) return (none.Item1 with { SaltHeld = true }, null);
            var to = guard.Asleep ? new Vector2d(x, HoleRoom.WallY + 0.7) : guard.Position;
            return (new DuelInput(to.Distance(s.Hunter) > (guard.Asleep ? 0.1 : 2.0) ? (to - s.Hunter).Normalized * 0.7 : Vector2d.Zero, guard.Position), null);
        }
        var edge = new Vector2d(x, HoleRoom.GapSouth - 0.55);
        if (s.Hunter.Distance(edge) > 0.2) return Go(s, edge);
        if (s.Aim.y < 0.9) return (new DuelInput(Vector2d.Zero, s.Hunter + new Vector2d(0, 3)), null);
        wait = 6;
        return (new DuelInput(Vector2d.Zero, s.Hunter + new Vector2d(0, 3), SaltHeld: true), null);
    }

    private static (DuelInput, Vector2d?) Go(DuelSimulation s, Vector2d to)
    {
        var d = to - s.Hunter;
        return (new DuelInput(d.Length > 0.3 ? d.Normalized : d * 2.5, s.Hunter + d.Normalized * 3), null);
    }
}
