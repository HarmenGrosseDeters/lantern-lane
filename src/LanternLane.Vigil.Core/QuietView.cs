using g3;

namespace LanternLane.Vigil.Core;

/// <summary>
/// The quiet camera, for walking through a room in which nobody fights: low behind the hunter, looking towards what the room wants seen.
/// The heading comes from the place alone (<see cref="Focus"/>), never from the keys, so that walking cannot spin the picture. Keep the
/// focus points well outside the places one can stand, or the heading jumps where the hunter passes them.
/// </summary>
public sealed class QuietView
{
    /// <summary>What the camera turns towards from a place.</summary>
    public required Func<Vector2d, Vector2d> Focus { get; init; }

    /// <summary>Whether something stands between two points (x east, y north, z up).</summary>
    public Func<Vector3d, Vector3d, bool> Blocked { get; init; } = (_, _) => false;

    /// <summary>Where the camera may stand at all, seen from above: false inside a pier or beyond a wall one cannot see over.</summary>
    public Func<Vector2d, bool> Allowed { get; init; } = _ => true;

    /// <summary>
    /// How far behind the hunter and how high, best first. All lie on one line from the chest, so that coming closer keeps the angle.
    /// </summary>
    public static readonly IReadOnlyList<(double Back, double Height)> Places =
        new[] { 5.5, 4.6, 3.7, 2.8, 2.0 }.Select(back => (back, 1.0 + back * 1.2 / 5.5)).ToArray();

    /// <summary>How far below the middle of the picture the hunter's feet stand, in radians. In the open that looks a little upwards.</summary>
    private const double Below = 23 * Math.PI / 180;

    /// <summary>How quickly the camera turns: a part of the way each second, and never more than this many radians.</summary>
    private const double Turn = 1.2, FastestTurn = 40 * Math.PI / 180;

    public Vector2d Heading { get; private set; }
    public double Back { get; private set; } = Places[0].Back;
    public double Height { get; private set; } = Places[0].Height;
    private Vector2d behind;
    private bool started;

    public Vector2d HeadingAt(Vector2d hunter) => (Focus(hunter) - hunter).Normalized;

    /// <summary>
    /// Where the camera wants to be for a hunter there who is seen along <paramref name="heading"/>: the furthest place that sees all of
    /// the figure but perhaps one point, else the one that hides least of it. What is still in the way the room has to fade.
    /// </summary>
    public (double Back, double Height) Choose(Vector2d hunter, Vector2d heading)
    {
        var best = Places[^1];
        int least = int.MaxValue;
        foreach (var place in Places)
        {
            int hidden = Hidden(hunter, heading, At(hunter, heading, place.Back, place.Height));
            if (hidden >= least) continue;
            (best, least) = (place, hidden);
            if (hidden <= 1) break;
        }
        return best;
    }

    /// <summary>
    /// How much is in the way of a camera at <paramref name="eye"/>: points of the figure it cannot see, and much more if it may not stand
    /// there or something is within an arm's length of it and would fill the picture.
    /// </summary>
    public int Hidden(Vector2d hunter, Vector2d heading, Vector3d eye)
    {
        if (!Allowed(new Vector2d(eye.x, eye.y))) return 100;
        var side = new Vector2d(heading.y, -heading.x);
        int n = 0;
        foreach (var (beside, up) in new[] { (0.0, 0.5), (0.0, 1.0), (0.0, 1.6), (-0.4, 1.1), (0.4, 1.1) })
            if (Blocked(new Vector3d(hunter.x + side.x * beside, hunter.y + side.y * beside, up), eye)) n++;
        foreach (var near in new[] { new Vector3d(side.x, side.y, 0), new Vector3d(-side.x, -side.y, 0), new Vector3d(0, 0, -1), new Vector3d(heading.x, heading.y, 0) })
            if (Blocked(eye, eye + near * 0.6)) n += 10;
        return n;
    }

    private static Vector3d At(Vector2d hunter, Vector2d heading, double back, double height) =>
        new(hunter.x - heading.x * back, hunter.y - heading.y * back, height);

    /// <summary>
    /// Follows with a delay and turns slowly; comes closer when something is in the way and goes back more slowly still. The first call
    /// jumps there.
    /// </summary>
    public (Vector3d Eye, Vector3d Target) Follow(Vector2d hunter, double seconds)
    {
        var heading = HeadingAt(hunter);
        if (!started) (Heading, behind) = (heading, hunter);
        double angle = Math.Atan2(Heading.x * heading.y - Heading.y * heading.x, Heading.Dot(heading));
        angle = Math.Sign(angle) * Math.Min(Math.Abs(angle) * Part(Turn, seconds), FastestTurn * seconds);
        Heading = new Vector2d(Heading.x * Math.Cos(angle) - Heading.y * Math.Sin(angle), Heading.x * Math.Sin(angle) + Heading.y * Math.Cos(angle));
        behind += (hunter - behind) * Part(6, seconds);
        var (back, height) = Choose(hunter, Heading);
        double share = started ? Part(back < Back ? 5 : 1, seconds) : 1;
        Back += (back - Back) * share;
        Height += (height - Height) * share;
        started = true;
        var eye = At(behind, Heading, Back, Height);
        double pitch = Math.Atan2(Height, Back) - Below;
        var way = new Vector3d(Heading.x * Math.Cos(pitch), Heading.y * Math.Cos(pitch), -Math.Sin(pitch));
        return (eye, eye + way * 10);
    }

    private static double Part(double rate, double seconds) => 1 - Math.Exp(-rate * seconds);

    /// <summary>The keys (x right, y forward) as a direction in the room: forward is where the camera looks.</summary>
    public Vector2d Wish(Vector2d keys) => new Vector2d(Heading.y, -Heading.x) * keys.x + Heading * keys.y;
}
