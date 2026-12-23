using Godot;
using g3;
using LanternLane.Vigil.Core;
using LanternLane.Vigil.Core.Geometry;
using LanternLane.Vigil.Core.Villa;
using LanternLane.Vigil.Godot.Room3D;

namespace LanternLane.Vigil.Godot.Villa;

/// <summary>
/// The forecourt of the villa, the first room (part 1 of the briefs): walk with WASD or the arrows from the shut archway past the covered
/// well to the front door. No fight. It starts with one short look up to the belfry, which any key skips. The look follows the concept
/// picture of the street; fog, light and hunter are to come from the game's shared pieces.
/// The camera is the quiet one, low behind the hunter; C changes softly to the fight camera and back.
/// godot res://Villa/Forecourt/ForecourtRoom.tscn -- [--view=concept] [--look-up] [--fight-camera] [--walk] [--shot=file.png] [--check-views]
/// With --walk the hunter goes from the archway past the well to the door by itself, then the room closes (film it with --write-movie).
/// </summary>
public partial class ForecourtRoom : Node3D
{
    /// <summary>Raised once, with the door's name, when the hunter walks into an open door; from then on they take no more input.</summary>
    public event Action<string>? Through;

    /// <summary>The door to arrive by, read and cleared when the room starts; null: the archway.</summary>
    public static string? ArriveAt { get; set; }

    internal Vector2d At => pos;
    /// <summary>Forward for the keys.</summary>
    internal Vector2d Ahead => quiet.Share > 0.5 ? quiet.View.Heading : Vector2d.AxisY;

    private bool gone;
    private string? at;
    private string? arrived;
    private readonly MeshBin stone = new(), roof = new(), dark = new(), lit = new(), wet = new(), metal = new(), far = new(), amber = new(), wood = new(), brass = new(), water = new(), loose = new(), rails = new(), haze = new();
    private readonly Random random = new(11);
    private string? shot;
    private bool concept, lookUp, checkViews, fightCamera, walking;
    private QuietCamera quiet = null!;
    private ShaderMaterial walls = null!;
    private int leg;
    private static readonly Vector2d[] Way = { new(6.5, 5.2), new(10.8, 6.0), new(11.4, 10.0), new(8.0, 11.6), new(4.5, 12.6), new(7.0, 14.3), new(11.5, 14.4), new(15.2, Forecourt.FrontY) };
    private int frame;
    private Hunter3D hunter = null!;
    private OmniLight3D halo = null!, rim = null!;
    private SpotLight3D cone = null!;
    private Camera3D cam = null!;
    private Label says = null!;
    private Vector2d pos, vel, aim;
    /// <summary>Seconds of the look up to the belfry still to come.</summary>
    private double intro;
    private const double Intro = 5;

    public override void _Ready()
    {
        (arrived, ArriveAt) = (ArriveAt, null);
        (pos, aim) = Forecourt.Entry(arrived);
        Gloom.Without(OS.GetCmdlineUserArgs());
        foreach (var a in OS.GetCmdlineUserArgs())
        {
            if (a.StartsWith("--shot=")) shot = a[7..];
            if (a == "--view=concept") concept = true;
            if (a == "--look-up") lookUp = true;
            if (a == "--check-views") checkViews = true;
            if (a == "--fight-camera") fightCamera = true;
            if (a == "--walk") walking = true;
            // for pictures of one place: --arrive=front --at=15,7.1
            if (a.StartsWith("--arrive=")) (arrived, (pos, aim)) = (a[9..], Forecourt.Entry(a[9..]));
            if (a.StartsWith("--at=") && a[5..].Split(',') is [var x, var y]) pos = Forecourt.Resolve(new Vector2d(double.Parse(x, System.Globalization.CultureInfo.InvariantCulture), double.Parse(y, System.Globalization.CultureInfo.InvariantCulture)));
        }
        Ground();
        Walls();
        Yard();
        Skyline();
        Clutter();
        if (checkViews)
        {
            CheckViews();
            SetProcess(false);
            GetTree().Quit();
            return;
        }
        Picture.Apply(this, walking ? Picture.Choose(null) : LanternLane.Vigil.Core.Duel.PictureLevel.High);
        Commit();
        Figures();
        Light();
    }

    private QuietView View() => new() { Focus = p => Forecourt.Focus(p, arrived), Blocked = Forecourt.Sight.Blocked };

    // ---- building blocks ----

    private void Add(IEnumerable<HouseFacet> facets, float tone = 1, bool distant = false)
    {
        foreach (var f in facets)
        {
            var c = ForecourtLook.Of(f.Part) * (f.Shade * tone);
            c.A = 1;
            var bin = f.Part == HousePart.Door ? wood : f.Part == HousePart.Timber ? metal : f.Part == HousePart.Glass ? lit : distant ? far : f.Part is HousePart.Roof or HousePart.RoofDark ? roof : f.Part == HousePart.DarkGlass ? dark : stone;
            bin.Tri(f.A, f.B, f.C, f.Outward, c);
        }
    }

    private void Solid(MeshBin bin, Color colour, Action<List<HouseFacet>> make)
    {
        var facets = new List<HouseFacet>();
        make(facets);
        foreach (var f in facets)
        {
            var c = colour * f.Shade;
            c.A = 1;
            bin.Tri(f.A, f.B, f.C, f.Outward, c);
        }
    }

    private static WallFrame Frame(double x, double y, double turn = 0) =>
        new(new Vector2d(x, y), new Vector2d(Math.Cos(turn), Math.Sin(turn)), new Vector2d(Math.Sin(turn), -Math.Cos(turn)));

    private static void Box(List<HouseFacet> to, double x0, double x1, double y0, double y1, double z0, double z1) =>
        Gothic.Block(to, Frame(0, 0), x0, x1, z0, z1, -y1, -y0);

    private double Between(double a, double b) => a + (b - a) * random.NextDouble();

    private static double Stones => Surfaces.Painted("wall-stone") ? 0.12 : 1;

    private BuiltBlock House(double x0, double y0, double x1, double y1, double height, double slope, bool gableEastWest, int seed, StoneHouseStyle? style = null, bool distant = false)
    {
        // edges: 0 south, 1 east, 2 north, 3 west
        var block = new HouseBlock(new Vector2d[] { new(x0, y0), new(x1, y0), new(x1, y1), new(x0, y1) })
        {
            WallHeight = height, Slope = slope, Overhang = 0.25, Gables = gableEastWest ? new[] { 1, 3 } : new[] { 0, 2 }, Seed = seed
        };
        var house = Gothic.StoneHouse(block, style);
        if (house.Roof != HouseRoof.Full) GD.Print($"house at {x0},{y0}: roof {house.Roof} {house.Refusal}");
        Add(house.Facets, (float)Between(0.9, 1.08), distant);
        return house;
    }

    private static List<HouseFacet> Doorway(Vector2d at, Vector2d along, Vector2d facing, double width, double height)
    {
        var f = new List<HouseFacet>();
        var wall = new WallFrame(at, along, facing);
        Gothic.Window(f, wall, 0, 0.02, width, height, false);
        Gothic.Window(f, wall with { Origin = wall.Origin + wall.Out * 0.1 }, 0, 0.02, width * 1.2, height * 1.12, false, 0.85f);
        // the outer frame keeps only its stone
        f.RemoveAll(x => x.Part == HousePart.DarkGlass && (new Vector2d(x.A.x, x.A.y) - wall.Origin).Dot(facing) > 0.08);
        return f;
    }

    // ---- the room ----

    private void Ground()
    {
        // round cobbles over the whole yard, a band of flags along the walls behind a kerb and a gutter
        const double band = 1.15;
        for (int j = 0; band + j * 0.27 < Forecourt.Depth - band; j++)
            for (double x = band + (j % 2) * 0.13; x < Forecourt.Width - band; x += 0.29)
            {
                double y = band + 0.12 + j * 0.27;
                Cobble(wet, ForecourtLook.Cobble * (Path(x, y) ? 1.12f : 0.92f), x + Between(-0.045, 0.045), y + Between(-0.035, 0.035), Between(0.25, 0.34), Between(0.23, 0.31), 0.022, 0.024);
            }
        for (int j = 0; j * 0.56 < Forecourt.Depth; j++)
            for (double x = 0.28 + (j % 2) * 0.25; x < Forecourt.Width; x += 0.56)
            {
                double y = 0.28 + j * 0.56;
                if (x < band - 0.2 || x > Forecourt.Width - band + 0.2 || y > Forecourt.Depth - band + 0.2) Cobble(wet, ForecourtLook.Flag, x, y, 0.53, 0.53, 0.016);
            }
        for (double y = 0.3; y < Forecourt.Depth - band; y += 0.6)
            foreach (double x in new[] { band - 0.12, Forecourt.Width - band + 0.12 }) Cobble(wet, ForecourtLook.Flag * 1.3f, x, y, 0.2, 0.57, 0.02);
        for (double x = band; x < Forecourt.Width - band; x += 0.6) Cobble(wet, ForecourtLook.Flag * 1.3f, x + 0.28, Forecourt.Depth - band + 0.12, 0.57, 0.2, 0.02);
        // puddles where the yard has sunk: flat water just over the stones' feet
        foreach (var (x, y, r) in new[] { (4.6, 6.2, 0.9), (7.4, 11.8, 1.2), (11.4, 9.6, 0.7), (2.9, 12.9, 0.8), (12.9, 13.4, 0.6), (6.2, 2.4, 0.7) }) Puddle(new Vector2d(x, y), r);
        // what shows in the joints: earth and grit, not a black hole
        Solid(wet, ForecourtLook.Cobble * 0.85f, f => Box(f, -14, 30, -14, 40, -0.3, -0.033));
    }

    private void Puddle(Vector2d at, double radius)
    {
        const int n = 18;
        var rim = Enumerable.Range(0, n).Select(i =>
        {
            double a = i * 2 * Math.PI / n, r = radius * Between(0.55, 1.15);
            return at + new Vector2d(Math.Cos(a) * r * 1.3, Math.Sin(a) * r * 0.8);
        }).ToArray();
        for (int i = 0; i < n; i++)
            water.Tri(new(at.x, at.y, 0.0095), new(rim[i].x, rim[i].y, 0.0095), new(rim[(i + 1) % n].x, rim[(i + 1) % n].y, 0.0095), Vector3d.AxisZ, new Color(1, 1, 1));
    }

    /// <summary>The worn way from the arch in the west to the front door in the north-east.</summary>
    private static bool Path(double x, double y) => Math.Abs(y - (Forecourt.ArchY + Math.Max(0, x - 4) * (Forecourt.FrontY - Forecourt.ArchY) / 11.5)) < 1.7;

    /// <summary>One uneven stone: a bevelled, slightly tilted cap.</summary>
    private void Cobble(MeshBin bin, Color colour, double x, double y, double wide, double deep, double high, double skew = 0)
    {
        float k = (float)Between(0.88, 1.12);
        var c = new Color(colour.R * k, colour.G * k, colour.B * k);
        x += Between(-0.012, 0.012);
        var tilt = new Vector2d(Between(-0.02, 0.02), Between(-0.02, 0.02));
        Vector3d P(double dx, double dy, double z) => new(x + dx, y + dy, z <= 0 ? -0.04 : z - 0.05 + dx * tilt.x + dy * tilt.y);
        double w = wide / 2, d = deep / 2, b = Math.Min(0.04, wide * 0.18), h = high + Between(0, 0.012);
        double J() => skew == 0 ? 0 : Between(-skew, skew);
        double[] dx = { -w + J(), w + J(), w + J(), -w + J() }, dy = { -d + J(), -d + J(), d + J(), d + J() };
        Vector3d[] low = { P(dx[0], dy[0], 0), P(dx[1], dy[1], 0), P(dx[2], dy[2], 0), P(dx[3], dy[3], 0) },
            top = { P(dx[0] + b, dy[0] + b, h), P(dx[1] - b, dy[1] + b, h), P(dx[2] - b, dy[2] - b, h), P(dx[3] + b, dy[3] - b, h) };
        var up = new Vector3d(-tilt.x, -tilt.y, 1);
        bin.Tri(top[0], top[1], top[2], up, c);
        bin.Tri(top[0], top[2], top[3], up, c);
        var outs = new Vector3d[] { new(0, -1, 1), new(1, 0, 1), new(0, 1, 1), new(-1, 0, 1) };
        for (int i = 0; i < 4; i++)
        {
            bin.Tri(low[i], low[(i + 1) % 4], top[(i + 1) % 4], outs[i], c);
            bin.Tri(low[i], top[(i + 1) % 4], top[i], outs[i], c);
        }
    }

    private void Walls()
    {
        const double north = 16.1, east = Forecourt.Width, back = north + 6.5;
        var tall = new StoneHouseStyle { Storey = 3.1, Pinnacles = true, Courses = 6.2, Varied = true, LitWindows = 0, Protruding = Stones };
        // behind the north wall stands the chapel: a low wing, the nave's gable that steps forward with tall windows, the belfry above
        House(-0.5, back - 2.0, 4.4, back + 6, 3.6, 1.7, false, 1, tall with { Buttresses = false }, true);
        House(4.4, back + 0.4, 6.6, back + 8, 6.4, 1.5, false, 9, tall, true);
        House(6.6, back - 1.4, 11.4, back + 8, 9.2, 1.8, false, 2, new StoneHouseStyle { Storey = 4.6, Bay = 1.55, WindowWidth = 0.7, Pinnacles = true, LitWindows = 0.1, Courses = 6.0, Varied = true, Protruding = Stones }, true);
        House(11.4, back + 1.0, east + 0.4, back + 7, 4.8, 1.5, false, 3, tall, true);
        // the sides of the garden between the wall and the house
        House(-6, 16.1, -1.2, back + 2, 5.2, 1.7, true, 10, tall with { Buttresses = false }, true);
        House(east + 0.02, north + 0.6, east + 6, back + 2, 6.0, 1.6, true, 11, tall with { Buttresses = false }, true);
        // the east wing with the front door
        House(east, -1, east + 6, 6, 8.5, 1.5, false, 4, tall with { Chimneys = 1, Bay = 2.1 });
        House(east + 0.02, 6.2, east + 6, 12.6, 7.4, 1.8, false, 5, tall);
        // the west wall: two houses with the arch between them
        House(-6, -1, 0, Forecourt.ArchY - 1.7, 7.0, 1.7, true, 6, new StoneHouseStyle { Buttresses = false, LitWindows = 0, Courses = 6.0, Varied = true, Protruding = Stones });
        House(-6, Forecourt.ArchY + 1.7, 0, 11.5, 8.6, 1.7, true, 7, new StoneHouseStyle { Buttresses = false, LitWindows = 0, Pinnacles = true, Courses = 6.0, Varied = true, Protruding = Stones });
        House(-6, 11.7, -0.02, 16, 7.4, 1.9, true, 8, new StoneHouseStyle { Buttresses = false, LitWindows = 0, Courses = 6.0, Varied = true, Protruding = Stones });
        Solid(stone, ForecourtLook.Stone, f =>
        {
            var arch = new WallFrame(new Vector2d(-0.45, Forecourt.ArchY), new Vector2d(0, 1), new Vector2d(1, 0));
            Gothic.ArchWall(f, arch, 3.4, 5.4, 0.9, Forecourt.DoorWidth, 2.1);
            for (double u = -1.4; u <= 1.41; u += 1.4) Gothic.Pinnacle(f, new Vector2d(-0.45, Forecourt.ArchY + u), 5.55, 0.26, 1.4);
            // the front wall of the east wing around the door
            Box(f, east, east + 0.35, 12.6, Forecourt.FrontY - 1.5, 0, 7.6);
            Box(f, east, east + 0.35, Forecourt.FrontY - 1.5, north, 4.4, 7.6);
            // and behind the door, or the sky shows through
            Box(f, east + 0.3, east + 0.5, Forecourt.FrontY - 1.6, north + 0.2, 0, 4.6);
        });
        NorthSide(north, back);
        // the grille that has come down in the arch
        Railing(new Vector2d(-0.45, Forecourt.ArchY - 1.1), new Vector2d(-0.45, Forecourt.ArchY + 1.1), 0, 2.7);
        // the front door: a deep pointed frame, dark wood, green light in the gap, two flat steps
        var door = new Vector2d(east - 0.02, Forecourt.FrontY);
        Add(Doorway(door, new Vector2d(0, 1), new Vector2d(-1, 0), Forecourt.DoorWidth, 3.0), 1.15f);
        Solid(wood, ForecourtLook.Wood, f => Box(f, east - 0.05, east, door.y - 1.0, door.y + 1.0, 0.02, 2.2));
        Solid(lit, ForecourtLook.LitPane, f => Box(f, east - 0.07, east - 0.05, door.y - 0.03, door.y + 0.03, 0.05, 2.15));
        Solid(stone, ForecourtLook.Stone * 1.25f, f =>
        {
            Box(f, east - 1.5, east, door.y - 1.4, door.y + 1.1, 0, 0.02);
            Box(f, east - 0.9, east, door.y - 1.25, door.y + 1.1, 0.02, 0.035);
        });
        // a doorway that goes nowhere
        Add(Doorway(new Vector2d(east - 0.02, 2.6), new Vector2d(0, 1), new Vector2d(-1, 0), 1.7, 2.9));

        // behind the arch a lane runs off into the fog
        var lane = new StoneHouseStyle { Buttresses = false, Chimneys = 1, Varied = true, LitWindows = 0.05 };
        House(-13, -1.5, -6.3, Forecourt.ArchY - 1.9, 8.5, 1.8, true, 31, lane, true);
        House(-13.5, Forecourt.ArchY + 1.9, -6.3, 11, 9.5, 1.8, true, 32, lane, true);
        Solid(far, ForecourtLook.Stone, f =>
        {
            Gothic.ArchWall(f, new WallFrame(new Vector2d(-9, Forecourt.ArchY), new Vector2d(0, 1), new Vector2d(1, 0)), 4.0, 6.0, 0.7, 2.4, 2.4);
            var tower = new Vector2d(-24, Forecourt.ArchY + 1);
            Gothic.Tower(f, tower, 4, 13, 8);
        });
        Haze(new Vector2d(-4.5, -2), new Vector2d(-4.5, 12), 0.14f);
        Haze(new Vector2d(-10, -2), new Vector2d(-10, 12), 0.2f);
        for (double y = Forecourt.ArchY - 1.6; y < Forecourt.ArchY + 1.7; y += 0.27)
            for (double x = -12; x < 0; x += 0.29) Cobble(wet, ForecourtLook.Cobble, x, y, 0.25, 0.23, 0.012);

        // a gallery with an iron railing along the east wing
        Solid(stone, ForecourtLook.Stone, f =>
        {
            Box(f, east - 0.55, east, 7.2, 11.8, 2.95, 3.12);
            for (double y = 7.4; y < 11.8; y += 1.4) Gothic.Extrude(f, Frame(east, y), new Vector2d[] { new(0, 2.45), new(0, 2.95), new(-0.5, 2.95) }, -0.1, 0.1, HousePart.Stone);
        });
        Railing(new Vector2d(east - 0.52, 7.2), new Vector2d(east - 0.52, 11.8), 3.12, 0.8);

        Solid(stone, ForecourtLook.Stone * 1.35f, f =>
        {
            var wall = new WallFrame(new Vector2d(east, Forecourt.FrontY), new Vector2d(0, -1), new Vector2d(-1, 0));
            Gothic.Block(f, wall, -1.35, 1.35, 3.15, 3.3, 0, 1.0, HousePart.Stone, 1.1f);
            foreach (double u in new[] { -1.2, 1.2 })
                Gothic.Extrude(f, new WallFrame(new Vector2d(east, Forecourt.FrontY - u), new Vector2d(-1, 0), new Vector2d(0, 1)), new Vector2d[] { new(0, 2.4), new(0, 3.15), new(0.85, 3.15) }, -0.08, 0.08, HousePart.Stone);
            // flat plates: what lies on the floor stays under 5 cm
            Box(f, east - 2.2, east - 1.5, Forecourt.FrontY - 1.7, Forecourt.FrontY + 1.1, 0, 0.012);
        });
        // the field above the door is carved stone, and the canopy has a roof of its own
        var porch = new WallFrame(new Vector2d(east, Forecourt.FrontY), new Vector2d(0, -1), new Vector2d(-1, 0));
        Solid(stone, ForecourtLook.Stone * 1.15f, f =>
        {
            var arch = Gothic.Arch(Forecourt.DoorWidth, 0.02, 1.115, 1.905, 12).Where(p => p.y > 2.32).ToList();
            double half = arch.Max(p => p.x);
            arch.Insert(0, new Vector2d(half + 0.03, 2.2));
            arch.Add(new Vector2d(-half - 0.03, 2.2));
            Gothic.Extrude(f, porch, arch.ToArray(), 0.02, 0.09, HousePart.Stone);
            Gothic.Block(f, porch, -1.1, 1.1, 2.2, 2.34, 0, 0.16, HousePart.Stone, 1.25f);
            Gothic.Extrude(f, porch, new Vector2d[] { new(-0.45, 2.45), new(0.45, 2.45), new(0, 3.05) }, 0.09, 0.14, HousePart.Stone, 0.8f);
        });
        Solid(roof, ForecourtLook.Slate, f =>
            Gothic.Extrude(f, porch, new Vector2d[] { new(-1.55, 3.3), new(-1.38, 3.3), new(0, 4.02), new(1.38, 3.3), new(1.55, 3.3), new(0, 4.18) }, 0, 1.1, HousePart.Roof));
        Solid(stone, ForecourtLook.Stone * 1.2f, f => Gothic.Extrude(f, porch, new Vector2d[] { new(-1.38, 3.3), new(1.38, 3.3), new(0, 4.02) }, 0.72, 0.82, HousePart.Stone));
        // the front door is where one is going: a steep gable over it, a pinnacle on each side
        Solid(stone, ForecourtLook.Stone * 1.2f, f =>
        {
            var wall = new WallFrame(new Vector2d(east, Forecourt.FrontY), new Vector2d(0, -1), new Vector2d(-1, 0));
            foreach (double side in new[] { -1.0, 1.0 })
            {
                Gothic.Extrude(f, wall, new Vector2d[] { new(side * 1.55, 2.6), new(side * 1.55, 2.95), new(0, 5.3), new(0, 4.95) }, 0, 0.28, HousePart.Stone, 1.2f);
                Gothic.Buttress(f, wall, side * 1.55, 3.9, 0.34, 0.38, 1.1f);
                Gothic.Pinnacle(f, new Vector2d(east - 0.14, Forecourt.FrontY - side * 1.55), 3.9, 0.28, 1.7);
            }
            Gothic.Pinnacle(f, new Vector2d(east - 0.14, Forecourt.FrontY), 5.2, 0.24, 1.1);
        });

        // the belfry: what the level looks up to at the start
        var tower = new List<HouseFacet>();
        Gothic.Tower(tower, new Vector2d(13.6, 28.5), 4.6, 19.5, 9);
        Add(tower, 1.1f);
        Solid(stone, ForecourtLook.Stone, f =>
        {
            var front = new WallFrame(new Vector2d(13.6, 26.15), new Vector2d(1, 0), new Vector2d(0, -1));
            Gothic.Block(f, front, -1.3, 1.3, 13.4, 17.0, -0.1, 0.02, HousePart.Stone, 0.25f);
            foreach (double u in new[] { -1.35, 1.35 }) Gothic.Block(f, front, u - 0.18, u + 0.18, 13.2, 17.2, 0, 0.4, HousePart.Stone, 1.1f);
            Gothic.Block(f, front, -1.6, 1.6, 17.0, 17.3, 0, 0.5, HousePart.Stone, 1.2f);
            Gothic.Block(f, front, -1.6, 1.6, 13.1, 13.4, 0, 0.5, HousePart.Stone, 1.2f);
        });
        // the bell
        var bell = new Vector2d(13.6, 25.85);
        Solid(brass, ForecourtLook.Brass, f =>
        {
            (double z, double r)[] profile = { (14.4, 0.95), (14.65, 0.72), (15.3, 0.55), (15.95, 0.46), (16.25, 0.2), (17.0, 0.08) };
            for (int k = 0; k + 1 < profile.Length; k++)
                for (int i = 0; i < 10; i++)
                {
                    double a0 = i * Math.PI / 5, a1 = a0 + Math.PI / 5;
                    Vector3d P(double a, int n) => new(bell.x + profile[n].r * Math.Cos(a), bell.y + profile[n].r * Math.Sin(a), profile[n].z);
                    var out_ = new Vector3d(Math.Cos((a0 + a1) / 2), Math.Sin((a0 + a1) / 2), 0.4);
                    f.Add(new HouseFacet(P(a0, k), P(a1, k), P(a1, k + 1), out_, HousePart.Stone, i % 2 == 0 ? 1.2f : 0.85f));
                    f.Add(new HouseFacet(P(a0, k), P(a1, k + 1), P(a0, k + 1), out_, HousePart.Stone, i % 2 == 0 ? 1.2f : 0.85f));
                }
        });
    }

    private void Pier(List<HouseFacet> f, double x, double y, double height, double size = 0.42, bool pinnacle = false)
    {
        Box(f, x - size / 2, x + size / 2, y - size / 2, y + size / 2, 0, height);
        Box(f, x - size * 0.7, x + size * 0.7, y - size * 0.7, y + size * 0.7, height, height + 0.14);
        Box(f, x - size * 0.62, x + size * 0.62, y - size * 0.62, y + size * 0.62, 0, 0.3);
        if (pinnacle) Gothic.Pinnacle(f, new Vector2d(x, y), height + 0.14, size * 0.7, height * 0.55);
        else Gothic.Cone(f, new Vector2d(x, y), height + 0.14, size * 0.62, 0.22, 4, HousePart.Stone);
    }

    /// <summary>Iron bars with spear points between a and b, standing on z.</summary>
    private void Railing(Vector2d a, Vector2d b, double z, double height)
    {
        var along = (b - a).Normalized;
        double len = a.Distance(b), turn = Math.Atan2(along.y, along.x);
        Solid(rails, ForecourtLook.Iron, f =>
        {
            var w = new WallFrame(a, along, new Vector2d(along.y, -along.x));
            foreach (double v in new[] { z + 0.12, z + height - 0.22 }) Gothic.Block(f, w, 0, len, v, v + 0.05, -0.025, 0.025);
            for (double u = 0.1; u < len; u += 0.16)
            {
                var p = a + along * u;
                Gothic.Block(f, w, u - 0.016, u + 0.016, z, z + height, -0.016, 0.016);
                Gothic.Cone(f, p, z + height, 0.045, 0.14, 4, HousePart.Stone, 1, turn);
            }
        });
    }

    private void LeftFence()
    {
        double[] at = { 1.8, 4.2, 6.6, 9.2, 12, 15, 18.2, 21.6 };
        Solid(stone, ForecourtLook.Stone, f =>
        {
            foreach (var y in at) Pier(f, -2.35, y, 2.25);
            Box(f, -2.5, -2.2, 1.8, 21.6, 0, 0.62);
        });
        for (int i = 0; i + 1 < at.Length; i++)
            if (i != 4) Railing(new Vector2d(-2.35, at[i] + 0.22), new Vector2d(-2.35, at[i + 1] - 0.22), 0.62, 1.3);
    }

    private void Yard()
    {
        // the rail in the south, low enough that it covers nothing
        Solid(stone, ForecourtLook.Stone, f =>
        {
            Box(f, 0, Forecourt.Width, -0.3, -0.05, 0, 0.18);
            for (double x = 0.2; x < Forecourt.Width; x += 2.5) Box(f, x - 0.14, x + 0.14, -0.32, -0.03, 0, 0.48);
        });

        // the covered well: courses of stones, boards on top, a winch with rope and a bucket
        var mid = Forecourt.Well;
        Solid(stone, ForecourtLook.Stone * 1.1f, f =>
        {
            for (int c = 0; c < 3; c++)
                for (int i = 0; i < 14; i++)
                {
                    double a0 = (i + (c % 2) * 0.5) * Math.PI / 7 + 0.015, a1 = a0 + Math.PI / 7 - 0.03;
                    double r0 = 0.8, r1 = c == 2 ? Forecourt.WellRadius : Forecourt.WellRadius - 0.1;
                    Vector2d P(double a, double r) => mid + new Vector2d(Math.Cos(a), Math.Sin(a)) * r;
                    Slab(f, new[] { P(a0, r0), P(a0, r1), P(a1, r1), P(a1, r0) }, c * 0.24, c * 0.24 + 0.22, (float)Between(0.9, 1.15));
                }
        });
        Solid(wood, ForecourtLook.Wood, f =>
        {
            for (int i = -3; i <= 3; i++)
            {
                double half = Math.Sqrt(1 - Math.Pow(i / 3.6, 2)) * 1.05;
                Box(f, mid.x + i * 0.3 - 0.13, mid.x + i * 0.3 + 0.13, mid.y - half, mid.y + half, 0.72, 0.77 + (i % 2) * 0.015);
            }
            foreach (double s in new[] { -1.05, 1.05 }) Box(f, mid.x + s - 0.08, mid.x + s + 0.08, mid.y - 0.08, mid.y + 0.08, 0.7, 2.3);
            Box(f, mid.x - 1.22, mid.x + 1.22, mid.y - 0.09, mid.y + 0.09, 2.3, 2.46);
            // the bucket stands on the boards
            Gothic.Cone(f, mid + new Vector2d(0.45, -0.2), 0.77, 0.2, 0.05, 8, HousePart.Stone);
        });
        Solid(wood, ForecourtLook.Wood * 1.2f, f =>
        {
            for (int i = 0; i < 10; i++)
            {
                double a0 = i * Math.PI / 5, a1 = a0 + Math.PI / 5 - 0.02;
                var at = mid + new Vector2d(0.45, -0.2);
                Slab(f, new[] { at, at + new Vector2d(Math.Cos(a0), Math.Sin(a0)) * 0.19, at + new Vector2d(Math.Cos(a1), Math.Sin(a1)) * 0.19 }, 0.78, 1.08, i % 2 == 0 ? 1.1f : 0.85f);
            }
        });
        Solid(metal, ForecourtLook.Iron, f => Pipe(f, new(mid.x + 0.45, mid.y - 0.2, 1.08), new(mid.x, mid.y, 2.3), 0.015));

        // the night light: the only amber besides the hunter's lantern
        var night = Forecourt.NightLight;
        Solid(metal, ForecourtLook.Iron, f =>
        {
            Box(f, night.x - 0.04, night.x + 0.04, night.y - 0.04, night.y + 0.04, 0, 1.25);
            Box(f, night.x - 0.22, night.x + 0.22, night.y - 0.22, night.y + 0.22, 0, 0.08);
            foreach (double dx in new[] { -0.15, 0.15 })
                foreach (double dy in new[] { -0.15, 0.15 }) Box(f, night.x + dx - 0.02, night.x + dx + 0.02, night.y + dy - 0.02, night.y + dy + 0.02, 1.25, 1.66);
            Gothic.Cone(f, night, 1.66, 0.3, 0.3, 4, HousePart.Stone);
        });
        Solid(amber, Gloom.Amber, f => Box(f, night.x - 0.11, night.x + 0.11, night.y - 0.11, night.y + 0.11, 1.3, 1.58));
    }

    /// <summary>
    /// What one sees past the yard's north edge and cannot walk to: a low wall with blind arches, posts and railings, behind it piers with
    /// flying arches up to the villa, and fog that lies between them.
    /// </summary>
    private void NorthSide(double north, double back)
    {
        double[] posts = { 0.25, 3.3, 6.4, 9.5, 12.6, 15.25 };
        var front = new WallFrame(new Vector2d(0, north), new Vector2d(1, 0), new Vector2d(0, -1));
        Solid(stone, ForecourtLook.Stone * 1.1f, f =>
        {
            Box(f, 0, Forecourt.Width, north, north + 0.32, 0, 1.1);
            Box(f, -0.1, Forecourt.Width + 0.1, north - 0.08, north + 0.4, 1.1, 1.24);
            foreach (double x in posts)
            {
                Box(f, x - 0.22, x + 0.22, north - 0.1, north + 0.42, 0, 1.9);
                Box(f, x - 0.3, x + 0.3, north - 0.18, north + 0.5, 1.9, 2.04);
                Gothic.Pinnacle(f, new Vector2d(x, north + 0.16), 2.04, 0.3, 0.9);
            }
        });
        for (int i = 0; i + 1 < posts.Length; i++)
        {
            double from = posts[i] + 0.22, to = posts[i + 1] - 0.22;
            var arches = new List<HouseFacet>();
            foreach (double t in new[] { 0.27, 0.73 }) Gothic.Window(arches, front, from + (to - from) * t, 0.12, (to - from) * 0.34, 0.82, false, 0.9f);
            Add(arches, 1.2f);
            Railing(new Vector2d(from, north + 0.16), new Vector2d(to, north + 0.16), 1.24, 0.95);
        }
        Solid(far, ForecourtLook.Stone * 1.15f, f =>
        {
            foreach (double x in new[] { 3.3, 12.6 })
            {
                double y = north + 2.6;
                Box(f, x - 0.35, x + 0.35, y - 0.35, y + 0.35, 0, 3.4);
                Box(f, x - 0.45, x + 0.45, y - 0.45, y + 0.45, 3.4, 3.6);
                Gothic.Pinnacle(f, new Vector2d(x, y), 3.6, 0.5, 1.8);
                Flyer(f, new WallFrame(new Vector2d(x, y + 0.3), new Vector2d(0, 1), new Vector2d(1, 0)), back - y + 0.4, 2.9, 4.8);
            }
        });
        // fog in layers, thickest near the ground: each layer makes what lies behind it paler
        Haze(new Vector2d(-8, north + 1.5), new Vector2d(24, north + 1.5), 0.13f);
        Haze(new Vector2d(-8, north + 4.2), new Vector2d(24, north + 4.2), 0.18f);
    }

    /// <summary>A sheet of fog from a to b that thins out upwards.</summary>
    private void Haze(Vector2d a, Vector2d b, float strength)
    {
        (double z, float share)[] layers = { (0, 1f), (2.2, 0.8f), (5.5, 0.35f), (9, 0f) };
        var facing = (b - a).Perp;
        var outward = new Vector3d(facing.x, facing.y, 0);
        for (int i = 0; i + 1 < layers.Length; i++)
        {
            Color low = new(ForecourtLook.Fog, strength * layers[i].share), high = new(ForecourtLook.Fog, strength * layers[i + 1].share);
            Vector3d p = new(a.x, a.y, layers[i].z), q = new(b.x, b.y, layers[i].z), r = new(b.x, b.y, layers[i + 1].z), t = new(a.x, a.y, layers[i + 1].z);
            haze.Tri(p, q, r, outward, low, low, high);
            haze.Tri(p, r, t, outward, low, high, high);
        }
    }

    /// <summary>A flying arch in an upright plane, from a pier up to a wall <paramref name="span"/> metres along: a curved band.</summary>
    private static void Flyer(List<HouseFacet> f, WallFrame plane, double span, double z0, double z1)
    {
        double rise = z1 - z0;
        Vector2d Under(double t) => new(span * t, z0 + rise * Math.Sin(t * Math.PI / 2));
        for (int i = 0; i < 8; i++)
        {
            Vector2d a = Under(i / 8.0), b = Under((i + 1) / 8.0);
            double ta = 0.35 + 0.25 * (i / 8.0), tb = 0.35 + 0.25 * ((i + 1) / 8.0);
            Gothic.Extrude(f, plane, new[] { a, b, b + new Vector2d(0, tb), a + new Vector2d(0, ta) }, -0.18, 0.18, HousePart.Stone, i % 2 == 0 ? 1.08f : 0.95f);
        }
    }

    /// <summary>A block with any convex floor plan.</summary>
    private static void Slab(List<HouseFacet> to, Vector2d[] plan, double z0, double z1, float shade)
    {
        var mid = plan.Aggregate(Vector2d.Zero, (s, p) => s + p) / plan.Length;
        Vector3d At(Vector2d p, double z) => new(p.x, p.y, z);
        for (int i = 0; i < plan.Length; i++)
        {
            Vector2d a = plan[i], b = plan[(i + 1) % plan.Length], o = (a + b) / 2 - mid;
            to.Add(new HouseFacet(At(a, z0), At(b, z0), At(b, z1), new Vector3d(o.x, o.y, 0), HousePart.Stone, shade));
            to.Add(new HouseFacet(At(a, z0), At(b, z1), At(a, z1), new Vector3d(o.x, o.y, 0), HousePart.Stone, shade));
        }
        for (int i = 1; i + 1 < plan.Length; i++) to.Add(new HouseFacet(At(plan[0], z1), At(plan[i], z1), At(plan[i + 1], z1), Vector3d.AxisZ, HousePart.Stone, shade));
    }

    private void Skyline()
    {
        (double x, double y, double w, double shaft, double spire)[] towers =
        {
            (-3.5, 62, 6.5, 26, 12), (5, 80, 4.5, 24, 14), (27, 64, 8, 29, 14), (-18, 56, 5, 22, 11), (19, 44, 3.6, 18, 9),
            (36, 46, 4, 22, 10), (-24, 26, 4.5, 18, 9), (30, 20, 4, 16, 9), (9, 58, 3, 14, 7)
        };
        foreach (var t in towers)
        {
            var f = new List<HouseFacet>();
            Gothic.Tower(f, new Vector2d(t.x, t.y), t.w, t.shaft, t.spire);
            Add(f, 1, true);
        }
        House(-14, 40, -2, 47, 13, 1.9, true, 21, new StoneHouseStyle { Storey = 6.5, Bay = 2.4, Pinnacles = true }, true);
        House(12, 48, 24, 55, 15, 1.9, true, 22, new StoneHouseStyle { Storey = 7.5, Bay = 2.4, Pinnacles = true }, true);
    }

    private void Clutter()
    {
        // rubble, planks, barrels and a cart, all within 30 cm of a wall or lying flat
        Solid(loose, ForecourtLook.Stone * 0.95f, f =>
        {
            foreach (var (x, y, n) in new[] { (0.2, 10.8, 30), (6.8, 15.9, 34), (15.3, 8.0, 30), (0.2, 1.2, 26), (13.2, 15.9, 20), (0.3, 15.7, 40), (15.2, 1.0, 30), (10.4, 15.9, 14) })
                for (int i = 0; i < n; i++)
                {
                    var at = new Vector2d(Math.Clamp(x + Between(-0.5, 0.5), 0.1, 15.4), Math.Clamp(y + Between(-0.5, 0.5), 0.1, 15.95));
                    double turn = Between(0, 3), w = Between(0.05, 0.16), h = Between(0.04, 0.12);
                    var d = new Vector2d(Math.Cos(turn), Math.Sin(turn)) * w;
                    Slab(f, new[] { at - d, at + new Vector2d(d.y, -d.x) * 0.6, at + d, at - new Vector2d(d.y, -d.x) * 0.6 }, 0, h, (float)Between(0.8, 1.2));
                }
        });
        Solid(wood, ForecourtLook.Wood, f =>
        {
            foreach (var (x, y, turn) in new[] { (0.7, 9.6, 1.4), (0.8, 10.0, 1.8), (14.7, 7.4, 0.3), (14.6, 7.8, -0.4) })
                Gothic.Block(f, Frame(x, y, turn), -0.55, 0.55, 0.012, 0.02, -0.07, 0.07);
            foreach (var at in Forecourt.Barrels)
                for (int i = 0; i < 10; i++)
                {
                    double a0 = i * Math.PI / 5, a1 = a0 + Math.PI / 5 - 0.02;
                    Slab(f, new[] { at, at + new Vector2d(Math.Cos(a0), Math.Sin(a0)) * Forecourt.BarrelRadius, at + new Vector2d(Math.Cos(a1), Math.Sin(a1)) * Forecourt.BarrelRadius }, 0, 0.8, i % 2 == 0 ? 1.1f : 0.85f);
                }
            var cart = Frame(8.6, 15.72, 0);
            Gothic.Block(f, cart, -0.9, 0.9, 0.55, 0.65, -0.3, 0.3);
            Gothic.Block(f, cart, -0.9, 0.9, 0.65, 0.95, 0.24, 0.3);
            Gothic.Extrude(f, cart, new Vector2d[] { new(-0.9, 0.55), new(-1.6, 0.0), new(-1.52, 0.0), new(-0.82, 0.55) }, 0.1, 0.18, HousePart.Stone);
            for (int i = 0; i < 12; i++)
            {
                double a0 = i * Math.PI / 6, a1 = a0 + Math.PI / 6;
                Vector2d R(double a, double r) => new(0.45 + r * Math.Cos(a), 0.45 + r * Math.Sin(a));
                Gothic.Extrude(f, cart, new[] { R(a0, 0.45), R(a1, 0.45), R(a1, 0.37), R(a0, 0.37) }, 0.31, 0.38, HousePart.Stone);
                if (i % 2 == 0) Gothic.Extrude(f, cart, new[] { R(a0 - 0.12, 0.02), R(a0, 0.4), R(a0 + 0.08, 0.4) }, 0.33, 0.36, HousePart.Stone);
            }
        });
        Solid(metal, ForecourtLook.Iron, f =>
        {
            foreach (var (x, y) in new[] { (3.4, 9.4), (10.6, 4.6) })
            {
                Box(f, x - 0.45, x + 0.45, y - 0.35, y - 0.29, 0, 0.02);
                Box(f, x - 0.45, x + 0.45, y + 0.29, y + 0.35, 0, 0.02);
                for (double u = -0.45; u <= 0.45; u += 0.128) Box(f, x + u - 0.022, x + u + 0.022, y - 0.35, y + 0.35, 0, 0.018);
            }
        });
        // brass pipes down the east wing
        Solid(brass, ForecourtLook.Brass, f =>
        {
            Pipe(f, new(15.38, 5.6, 9), new(15.38, 5.6, 2.46));
            Pipe(f, new(15.38, 5.6, 2.46), new(15.38, 6.7, 2.46));
            Pipe(f, new(15.38, 6.7, 2.46), new(15.38, 6.7, 0));
            Pipe(f, new(15.4, 4.2, 0.68), new(15.4, 12.4, 0.68));
            foreach (double z in new[] { 3.6, 6.0, 8.4 }) Pipe(f, new(15.38, 5.6, z), new(15.38, 5.6, z + 0.12), 0.11);
        });
    }

    /// <summary>A round pipe from a to b, with a collar at each end.</summary>
    private static void Pipe(List<HouseFacet> to, Vector3d a, Vector3d b, double radius = 0.075)
    {
        var d = (b - a).Normalized;
        var side = (Math.Abs(d.z) > 0.9 ? Vector3d.AxisX : d.Cross(Vector3d.AxisZ)).Normalized;
        var up = side.Cross(d);
        for (int i = 0; i < 8; i++)
        {
            double a0 = i * Math.PI / 4, a1 = a0 + Math.PI / 4;
            Vector3d r0 = side * (Math.Cos(a0) * radius) + up * (Math.Sin(a0) * radius), r1 = side * (Math.Cos(a1) * radius) + up * (Math.Sin(a1) * radius);
            float shade = i % 2 == 0 ? 1.1f : 0.9f;
            to.Add(new HouseFacet(a + r0, a + r1, b + r1, r0 + r1, HousePart.Stone, shade));
            to.Add(new HouseFacet(a + r0, b + r1, b + r0, r0 + r1, HousePart.Stone, shade));
        }
    }

    // ---- show it ----

    private void Commit()
    {
        // the yard's own copy of the wall: darker towards the ground and in the corners
        walls = (ShaderMaterial)Surfaces.Of("wall-stone", cutaway: true).Duplicate();
        walls.SetShaderParameter("grime", 0.4f);
        walls.SetShaderParameter("calm", 0.75f);
        walls.SetShaderParameter("yard", new Vector4(0, -(float)Forecourt.Depth, (float)Forecourt.Width, 0));
        AddChild(stone.Node(walls, true));
        AddChild(loose.Node(walls));
        AddChild(far.Node(Surfaces.Of("wall-stone", cutaway: true)));
        AddChild(haze.Node(new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha, CullMode = BaseMaterial3D.CullModeEnum.Disabled
        }));
        AddChild(roof.Node(Surfaces.Of("slate-roof", cutaway: true), true));
        AddChild(wet.Node(Surfaces.Of("cobbles", wet: 1)));
        AddChild(metal.Node(Surfaces.Of("iron", cutaway: true), true));
        AddChild(rails.Node(Surfaces.Of("iron", cutaway: true)));
        AddChild(wood.Node(Surfaces.Of("wood-dark", cutaway: true), true));
        AddChild(brass.Node(Surfaces.Of("brass", cutaway: true)));
        // still water: dark, smooth, gives back the sky and the lamps
        AddChild(water.Node(new StandardMaterial3D { AlbedoColor = new Color(0.03f, 0.04f, 0.035f, 0.55f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, Roughness = 0.04f, MetallicSpecular = 1, Emission = new Color(0.10f, 0.13f, 0.085f), EmissionEnabled = true }));
        // what has no painted skin fades before the lens by distance, or a window pane would hide the hunter from inside a house
        AddChild(dark.Node(Fading(new StandardMaterial3D { VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, Roughness = 0.12f })));
        var glow = Fading(new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true });
        AddChild(lit.Node(glow));
        AddChild(amber.Node(glow));
        int triangles = stone.TriangleCount + far.TriangleCount + roof.TriangleCount + wet.TriangleCount + metal.TriangleCount + dark.TriangleCount + lit.TriangleCount + amber.TriangleCount + wood.TriangleCount + brass.TriangleCount + loose.TriangleCount + rails.TriangleCount + haze.TriangleCount;
        GD.Print($"forecourt: {triangles} triangles");
    }

    private static StandardMaterial3D Fading(StandardMaterial3D m)
    {
        m.DistanceFadeMode = BaseMaterial3D.DistanceFadeModeEnum.PixelDither;
        (m.DistanceFadeMinDistance, m.DistanceFadeMaxDistance) = (2.0f, 3.0f);
        return m;
    }

    private void Light()
    {
        var sky = new ShaderMaterial { Shader = GD.Load<Shader>("res://Villa/Forecourt/gloom.gdshader") };
        sky.SetShaderParameter("low", ForecourtLook.SkyLow);
        sky.SetShaderParameter("high", ForecourtLook.SkyHigh);
        var env = Gloom.Air();
        // a yard lies open: the shared air, with the fog's sky over it and the far town fading into it
        env.BackgroundMode = global::Godot.Environment.BGMode.Sky;
        env.AmbientLightEnergy = ForecourtLook.AmbientEnergy;
        // the yard is calmer than the rooms inside: muted, and the darkest wall stays readable
        env.AmbientLightColor = ForecourtLook.Ambient;
        env.AdjustmentSaturation = 0.84f;
        env.AdjustmentContrast = 1.0f;
        env.Sky = new Sky { SkyMaterial = sky };
        env.ReflectedLightSource = global::Godot.Environment.ReflectionSource.Disabled;
        env.FogEnabled = true;
        env.FogMode = global::Godot.Environment.FogModeEnum.Depth;
        env.FogLightColor = ForecourtLook.Fog;
        env.FogDensity = 1;
        env.FogDepthBegin = ForecourtLook.FogBegin;
        env.FogDepthEnd = ForecourtLook.FogEnd;
        env.FogDepthCurve = ForecourtLook.FogCurve;
        env.FogSkyAffect = 0;
        cam.Environment = env;
        // the glow of the sky stands behind the house: it edges roofs and ledges
        AddChild(new DirectionalLight3D
        {
            RotationDegrees = new Vector3(-28, 162, 0), LightColor = ForecourtLook.Fog, LightEnergy = ForecourtLook.SkylightEnergy, LightSpecular = 0.15f,
            ShadowEnabled = true, ShadowOpacity = 0.55f, DirectionalShadowMode = DirectionalLight3D.ShadowMode.Orthogonal, DirectionalShadowMaxDistance = 90
        });
        AddChild(Gloom.Dusk(new Vector3d(-8, -10, 12)));
        // the front door and the arch: green light and fog that rolls in low
        var front = new Vector3d(Forecourt.Width - 0.5, Forecourt.FrontY, 1.4);
        AddChild(Gloom.Seep(front, 1.2f, 3.5f));
        AddChild(Gloom.Roll(new Vector3d(Forecourt.Width - 0.5, Forecourt.FrontY, 0.2), 2.6, 0.7, 0.8f));
    }

    private void Figures()
    {
        // the night light burns and glows on the ground around it
        var night = Forecourt.NightLight;
        AddChild(new OmniLight3D { Position = MeshBin.ToGodot(night, 1.45), LightColor = Gloom.Amber, LightEnergy = 1.6f, OmniRange = 4.5f, OmniAttenuation = 1.2f });
        if (concept) pos = new Vector2d(6.4, 3.2);
        if (concept) aim = new Vector2d(0.95, 0.5).Normalized;
        hunter = new Hunter3D(Stage.Shade("stone"), new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true }, pos);
        AddChild(hunter);
        // the hunter's lantern, as in the fight rooms
        (halo, cone, var ghostLight) = Stage.Lights(this);
        ghostLight.Visible = false;
        foreach (var node in GetTree().GetNodesInGroup("moon")) ((Node3D)node).Visible = false;
        halo.OmniRange = 8;
        // paler than in the fight rooms: the orange light turns the coat orange
        halo.LightColor = new Color(1f, 0.78f, 0.56f);
        AddChild(rim = new OmniLight3D { LightColor = new Color(0.95f, 0.92f, 0.94f), LightEnergy = 1.1f, OmniRange = 1.9f, OmniAttenuation = 0.7f, LightVolumetricFogEnergy = 0 });

        cam = concept ? new Camera3D { Fov = 50, Position = MeshBin.ToGodot(new Vector3d(6.6, -3.1, 2.75)), RotationDegrees = new Vector3(1.5f, -9, 0) } : Eye.Low.Camera();
        AddChild(cam);
        cam.Far = 400;
        cam.Current = true;
        quiet = new QuietCamera(View(), Eye.Low) { On = !fightCamera };
        if (!concept)
        {
            // settle at once, so that the first picture is the right one
            quiet.Aim(cam, pos, Middle(pos), fightCamera ? 10 : 0);
        }
        var layer = new CanvasLayer();
        AddChild(layer);
        layer.AddChild(says = new Label { Position = new Vector2(24, 20) });
        intro = lookUp || shot == null && !concept && !walking && arrived == null ? Intro : 0;
        if (lookUp) intro = Intro / 2;
        Show(0);
    }

    private void Show(double delta)
    {
        hunter.Step(delta > 0 ? delta : 1.0 / 60, pos, vel, aim);
        hunter.Draw();
        var lantern = new Vector2d(hunter.Lantern.x, hunter.Lantern.y);
        halo.Position = cone.Position = MeshBin.ToGodot(lantern, hunter.Lantern.z);
        cone.LookAt(MeshBin.ToGodot(lantern + aim * 5, 0.55), Vector3.Up);
        halo.LightEnergy = 0.9f;
        cone.LightEnergy = 3.5f;
        rim.Position = MeshBin.ToGodot(pos - aim * 0.5 + new Vector2d(0, -0.5), 1.7);
        // what stands between the camera and the hunter becomes a fine grid one sees through
        var none = new Vector3(0, -100, 0);
        var figures = new[] { MeshBin.ToGodot(pos, 1.0), none, none, none };
        Surfaces.Everywhere("figures", figures);
        walls.SetShaderParameter("figures", figures);
        if (concept) return;
        quiet.Aim(cam, pos, Middle(pos), delta);
        if (intro <= 0) return;
        // up the house to the bell and back: the camera stands still and tips up
        double t = 1 - intro / Intro, up = Math.Sin(Math.Clamp(t, 0, 1) * Math.PI);
        up = Math.Min(1, up * 1.4);
        up = up * up * (3 - 2 * up);
        var toBell = MeshBin.ToGodot(new Vector3d(13.6, 25.9, 14)) - cam.Position;
        float pitch = Mathf.RadToDeg(Mathf.Atan2(toBell.Y, new Vector2(toBell.X, toBell.Z).Length())), yaw = Mathf.RadToDeg(Mathf.Atan2(-toBell.X, -toBell.Z));
        var now = cam.RotationDegrees;
        cam.RotationDegrees = new Vector3(Mathf.Lerp(now.X, pitch - 4, (float)up), Mathf.RadToDeg(Mathf.LerpAngle(Mathf.DegToRad(now.Y), Mathf.DegToRad(yaw), (float)up)), 0);
    }

    /// <summary>The camera follows the hunter but keeps the room in the picture: it shows about 14 m and never turns.</summary>
    private static Vector2d Middle(Vector2d hunter) => new(Math.Clamp(hunter.x, 6.0, Forecourt.Width - 6.0), Math.Clamp(hunter.y + 0.6, 2.5, Forecourt.Depth - 3));

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.C }) quiet.On = !quiet.On;
        if (intro > 0 && e is InputEventKey { Pressed: true } or InputEventMouseButton { Pressed: true }) intro = 0;
    }

    /// <summary>
    /// How often stone stands between the game's camera and the hunter, over every place to stand on a grid of 0.5 m (the chest, 1.1 m up).
    /// </summary>
    private void CheckViews()
    {
        var sight = new Sightline(stone, loose, roof, metal, rails, dark, wood, brass);
        var eyeCam = Eye.Low.Camera();
        AddChild(eyeCam);
        int places = 0, hidden = 0, behind = 0;
        var where = new List<string>();
        for (double x = 0.25; x < Forecourt.Width; x += 0.5)
            for (double y = 0.25; y < Forecourt.Depth; y += 0.5)
            {
                var p = new Vector2d(x, y);
                if (Forecourt.Resolve(p).Distance(p) > 1e-9) continue;
                places++;
                Eye.Low.Aim(eyeCam, Middle(p));
                Vector3 from = eyeCam.Position, to = MeshBin.ToGodot(p, 1.1), dir = to - from;
                bool hit = sight.Blocked(new Vector3d(from.X, -from.Z, from.Y), new Vector3d(p.x, p.y, 1.1));
                var near = View();
                var (eye, _) = near.Follow(p, 0);
                if (sight.Blocked(eye, new Vector3d(p.x, p.y, 1.1))) behind++;
                if (!hit) continue;
                hidden++;
                where.Add($"({x:0.00},{y:0.00})");
            }
        GD.Print($"check-views: hunter behind stone at {hidden} of {places} places ({100.0 * hidden / places:0.0} %) {string.Join(" ", where.Take(40))}; with the quiet camera at {behind}");
    }

    public override void _Process(double delta)
    {
        frame++;
        if (shot != null)
        {
            if (frame < 12) return;
            GetViewport().GetTexture().GetImage().SavePng(shot);
            GD.Print($"forecourt shot: {Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame)} draw calls, {Performance.GetMonitor(Performance.Monitor.RenderTotalPrimitivesInFrame)} primitives");
            GetTree().Quit();
            return;
        }
        var wish = Vector2d.Zero;
        if (intro > 0) intro -= delta;
        else if (!gone)
        {
            if (Input.IsKeyPressed(Key.A) || Input.IsKeyPressed(Key.Left)) wish.x -= 1;
            if (Input.IsKeyPressed(Key.D) || Input.IsKeyPressed(Key.Right)) wish.x += 1;
            if (Input.IsKeyPressed(Key.W) || Input.IsKeyPressed(Key.Up)) wish.y += 1;
            if (Input.IsKeyPressed(Key.S) || Input.IsKeyPressed(Key.Down)) wish.y -= 1;
        }
        // with the quiet camera forward is where it looks, with the fight camera north
        if (quiet.Share > 0.5) wish = quiet.View.Wish(wish);
        if (walking)
        {
            if (leg < Way.Length && pos.Distance(Way[leg]) < 0.35) leg++;
            wish = leg < Way.Length ? Way[leg] - pos : Vector2d.Zero;
            if (leg >= Way.Length || Forecourt.Door(pos) != null) GetTree().Quit();
        }
        // filmed at a stroll
        var next = Forecourt.Walk(pos, wish, walking ? delta * 0.6 : delta);
        vel = delta > 0 ? (next - pos) / delta : Vector2d.Zero;
        if (wish.Length > 0) aim = wish.Normalized;
        pos = next;
        var here = Forecourt.Door(pos);
        bool entered = here != at;
        at = here;
        if (here is { } door && entered && !gone)
        {
            GD.Print($"door: {door}");
            if (Through != null)
            {
                gone = true;
                Through(door);
            }
        }
        says.Text = Through == null && Forecourt.Door(pos) is { } d ? $"door: {d}" : "";
        Show(delta);
    }
}
