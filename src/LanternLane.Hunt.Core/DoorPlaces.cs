using System.Text.Json;

namespace LanternLane.Hunt.Core;

/// <summary>
/// Where the ways out are to be seen, in room units: what is painted (or drawn by the game) and the sign above it.
/// A tap leads out of a room only inside these; the places come from Art/manor/portals.json.
/// </summary>
public static class DoorPlaces
{
    public readonly record struct Box(double Left, double Bottom, double Right, double Top)
    {
        public bool Holds(double x, double y) => x >= Left && x <= Right && y >= Bottom && y <= Top;
    }

    // the paintings are 1920x1080 and show the floor line at 0.895 of their height
    private const double PictureWidth = 1920.0, FloorLine = 0.895 * 1080.0;
    /// <summary>Little fingers: each place is a bit larger than the paint.</summary>
    private const double Margin = 16.0;

    private static readonly Dictionary<(int Link, int Room), double[]> Painted = Read("doors");
    private static readonly Dictionary<(int Link, int Room), double[]> Signs = Read("signs");

    private static Dictionary<(int, int), double[]> Read(string name)
    {
        using var stream = typeof(DoorPlaces).Assembly.GetManifestResourceStream("portals.json")!;
        using var doc = JsonDocument.Parse(stream);
        return doc.RootElement.GetProperty(name).EnumerateObject().ToDictionary(
            e => (int.Parse(e.Name.Split('_')[0]), int.Parse(e.Name.Split('_')[1])),
            e => e.Value.EnumerateArray().Select(v => v.GetDouble()).ToArray());
    }

    private static Box FromPicture(ManorLayoutData layout, double left, double top, double right, double bottom)
    {
        double px = PictureWidth / layout.RoomWidth;
        return new Box((left - Margin) / px, (FloorLine - bottom - Margin) / px, (right + Margin) / px, (FloorLine - top + Margin) / px);
    }

    /// <summary>The opening itself, as it is seen in this room.</summary>
    public static Box Opening(ManorLayoutData layout, ManorLinkState link, int room)
    {
        if (Painted.TryGetValue((link.Id, room), out var r)) return FromPicture(layout, r[0], r[1], r[2], r[3]);
        // trapdoor and food lift have no painting: the game draws them on the walking line
        double x = link.EndpointX(room) * PictureWidth / layout.RoomWidth;
        if (link.Kind == "Dumbwaiter") return FromPicture(layout, x - 76, FloorLine - 275, x + 76, FloorLine);
        if (room == link.RoomA) return FromPicture(layout, x - 90, FloorLine - 50, x + 90, FloorLine + 40); // the hatch in the floor
        return FromPicture(layout, x - 60, FloorLine - 570, x + 60, FloorLine); // the rope ladder
    }

    /// <summary>Does a tap here mean this way out: on the opening, or on the board that says where it goes?</summary>
    public static bool Holds(ManorLayoutData layout, ManorLinkState link, int room, double x, double y)
    {
        // the floor below the walking line is never a way out, only the hatch that lies in it
        if (y < 0 && !(link.Kind == "Trapdoor" && room == link.RoomA)) return false;
        if (Opening(layout, link, room).Holds(x, y)) return true;
        if (link.Kind == "SecretPassage" && !link.IsOpen) return false; // no board yet
        // boards beside a side wall are pushed into the picture, so their place reaches further inwards
        return Signs.TryGetValue((link.Id, room), out var s)
            && FromPicture(layout, Math.Min(s[0] - 120, PictureWidth - 320), s[1] - 30, Math.Max(s[0] + 120, 320), s[1] + 70).Holds(x, y);
    }
}
