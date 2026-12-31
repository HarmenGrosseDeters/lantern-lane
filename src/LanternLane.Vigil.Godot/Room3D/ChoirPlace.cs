using Godot;
using g3;
using LanternLane.Vigil.Core.Duel;
using LanternLane.Vigil.Core.Geometry;
using static LanternLane.Vigil.Godot.Study.StudyGeometry;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// The room around a fight, the choir or one of the small rooms before it: paving, walls, a window of leaded glass that throws its colours on the floor, and pillars that are
/// rebuilt from the polygon of the rules whenever the blade or the pole has changed it.
/// </summary>
public sealed partial class ChoirPlace : Node3D
{
    private readonly DuelSimulation sim;
    private readonly bool villa, library;
    /// <summary>The door between hall and library: open in the hall, its bolt drawn back in the library.</summary>
    private readonly bool unbolted;
    private readonly ShaderMaterial stone, slabs, wall, shine, glow;
    private readonly Random rng = new(12);
    private readonly Dictionary<int, Pillar> pillars = new();
    /// <summary>All that has been prepared for a pillar as it stands now, one for each place where it may be hit.</summary>
    private readonly Dictionary<int, List<Job>> jobs = new();
    private readonly HashSet<StoneBreak> solid = new();
    private readonly Queue<Job> falling = new();
    private readonly Dictionary<int, GeneralPolygon2d> whole = new();
    private readonly Dictionary<int, Rubble> rubble = new();
    private sealed record Rubble(CutPiece Piece, List<(Node3D Node, double Bottom, double Lies, Vector3 Axis, float Tip, double Delay, double Far)> Parts);

    private readonly double north, east;
    private readonly bool crypt;
    private readonly (double, double)[] windows = { (5.0, 6.7), (7.9, 10.1), (11.3, 13.0) };
    private readonly (double, double)? door;
    /// <summary>With an apse, an aisle and the night around the fighting floor, see BuildDepth.</summary>
    private readonly bool deep;
    /// <summary>For the flat camera, which sees more than five metres up the far wall.</summary>
    private readonly bool tall;
    private const double Tall = 6.4;
    /// <summary>The stone of falling pieces. Like a wall it opens before the figures, or a falling pillar hides the hunter in the middle of the fight.</summary>
    private readonly ShaderMaterial loose;

    public int Triangles { get; private set; }

    public ChoirPlace(DuelSimulation sim, ShaderMaterial stone, ShaderMaterial slabs, ShaderMaterial wall, ShaderMaterial shine, ShaderMaterial glow, bool deep, bool villa = false, bool library = false, bool unbolted = false, HoleRoom? cellar = null)
    {
        crypt = sim.Ghosts.Any(g => g.Kind == GhostKind.BellRinger);
        (this.deep, tall) = (deep && sim.Door == null && !crypt, deep);
        (this.sim, this.stone, this.slabs, this.wall, this.shine, this.glow, this.villa) = (sim, stone, slabs, wall, shine, glow, villa);
        (this.library, this.unbolted) = (library, unbolted);
        loose = (ShaderMaterial)stone.Duplicate();
        loose.SetShaderParameter("cutaway", true);
        // they come down right beside the hunter, much nearer than any wall stands
        loose.SetShaderParameter("clear_from", 0.05f);
        loose.SetShaderParameter("clear_size", new Vector2(0.85f, 1.5f));
        this.cellar = cellar;
        // the thin wall of the cellar is no pillar: it shows itself
        if (cellar == null) foreach (var o in sim.Level.Obstacles) whole[o.Id] = o.Polygon;
        north = sim.Level.OuterBoundary.Bounds.Max.y;
        east = sim.Level.OuterBoundary.Bounds.Max.x;
        if (crypt) windows = Array.Empty<(double, double)>();
        else if (sim.Door is { } at)
        {
            door = (at.x - 0.85, at.x + 0.85);
            windows = new[] { (at.x - 3.0, at.x - 1.75), (at.x + 1.75, at.x + 3.0) };
        }
        if (cellar != null)
        {
            BuildHallFloor();
            BuildCellar();
        }
        else if (library) BuildLibrary();
        else if (villa)
        {
            BuildHallFloor();
            BuildHall();
        }
        else if (crypt)
        {
            BuildFloor();
            BuildCrypt();
        }
        else
        {
            BuildFloor();
            if (this.deep) BuildDepth(); else BuildWalls();
            if (sim.Loft is { } loft) BuildLoft(loft);
            BuildWindow();
        }
        if (door != null) BuildDoor();
        BuildGround();
        if (tall) BuildShafts();
        Refresh();
    }

    private void Put(MeshBin bin, Material m, Node3D? on = null)
    {
        Triangles += bin.TriangleCount;
        (on ?? this).AddChild(bin.Node(m));
    }

    private Color Vary(Color c, double amount)
    {
        float k = 1f + (float)((rng.NextDouble() * 2 - 1) * amount), t = (float)((rng.NextDouble() * 2 - 1) * amount * 0.3);
        return new Color(c.R * k * (1 + t), c.G * k, c.B * k * (1 - t));
    }

    public static Color Glass(int i) => (((i % 5) + 5) % 5) switch
    {
        0 => new Color(0.95f, 0.42f, 0.08f),
        1 => new Color(0.10f, 0.28f, 0.85f),
        2 => new Color(0.85f, 0.10f, 0.14f),
        3 => new Color(0.08f, 0.58f, 0.50f),
        _ => new Color(0.93f, 0.72f, 0.22f)
    };

    /// <summary>The level ground of the room, without stairs and loft.</summary>
    private GeneralPolygon2d Room
    {
        get
        {
            var all = new GeneralPolygon2d(new Polygon2d(sim.Level.OuterBoundary));
            return sim.Loft is not { } loft ? all : Minus(new[] { all }, new[] { new GeneralPolygon2d(new Polygon2d(loft.Stairs)), new GeneralPolygon2d(new Polygon2d(loft.Floor)) }).MaxBy(p => p.Area)!;
        }
    }

    // ---------------------------------------------------------------- floor

    /// <summary>The middle of every slab, as the shader knows it.</summary>
    public IReadOnlyList<Vector2d> Slabs => middles;
    private readonly List<Vector2d> middles = new();

    private void BuildFloor()
    {
        // the bed between the slabs stays where it is: its middle lies far away from every blow
        var bin = new MeshBin { Middle = new Vector2d(0, -100) };
        // in the crypt the joints are full of dirt, nearly to the top
        double bed = crypt ? 0.036 : -0.02;
        var room = Room;
        var joints = Triangulate(room, 27, 0.4)!;
        foreach (var t in joints.Triangles)
        {
            Vector2d a = joints.Positions[t.a], b = joints.Positions[t.b], c = joints.Positions[t.c];
            bin.Tri(new(a.x, a.y, bed), new(b.x, b.y, bed), new(c.x, c.y, bed), new(0, 0, 1), crypt ? new Color(0.44f, 0.41f, 0.42f) : new Color(0.34f, 0.32f, 0.31f));
        }

        bool rosette = door == null && !crypt;
        var middle = new Vector2d(9, 6.5);
        var sites = new List<Vector2d>();
        for (double y = 0.5; y < north + 0.5; y += 1.06)
            for (double x = -0.4; x < east + 1; x += 1.20)
                sites.Add(new Vector2d(x + ((int)(y / 1.06) % 2) * 0.6 + (rng.NextDouble() - 0.5) * 0.5, y + (rng.NextDouble() - 0.5) * 0.42));
        int n = 0;
        foreach (var part in rosette ? Minus(new[] { room }, new[] { Disc(middle, 2.62, 48) }) : new List<GeneralPolygon2d> { room })
            foreach (var cell in Cells(part, sites))
            {
                n++;
                var pieces = new List<GeneralPolygon2d> { cell };
                if (rng.NextDouble() < 0.14 && cell.Area > 0.6)
                {
                    var c = Centre(cell);
                    pieces = Cells(cell, new[] { c + new Vector2d(0.3, 0.1), c + new Vector2d(-0.25, 0.28), c + new Vector2d(-0.1, -0.3) });
                }
                foreach (var s in pieces.SelectMany(p => Offset(p, -0.020)))
                {
                    bin.Middle = Centre(s);
                    if (s.Area > 0.02)
                    {
                        middles.Add(Centre(s));
                        // in the crypt they are lifted, and their sides are seen
                        StoneMason.Block(bin, s, crypt ? -0.42 : -0.03, 0.055 + 0.012 * (rng.NextDouble() - 0.5), Vary(crypt ? new Color(0.55f, 0.55f, 0.57f) : new Color(0.60f, 0.60f, 0.64f), 0.12),
                            new StoneMason.Cut { Bevel = 0.032, Relief = 0.013, Grain = 0.42, MaxArea = 0.034, Tilt = 0.03, Wear = 0.010, AllSides = true }, n);
                    }
                }
            }

        // a rosette of two stones in the middle
        double[] radii = { 0.0, 0.55, 1.20, 1.90, 2.60 };
        int[] counts = { 1, 8, 16, 24 };
        for (int r = 0; rosette && r < 4; r++)
            for (int i = 0; i < counts[r]; i++)
            {
                GeneralPolygon2d s0;
                if (r == 0) s0 = Disc(middle, radii[1], 16);
                else
                {
                    double a0 = Math.PI * 2 * i / counts[r] + r * 0.13, a1 = a0 + Math.PI * 2 / counts[r];
                    var pts = new List<Vector2d>();
                    for (int k = 0; k <= 4; k++) pts.Add(Pol(radii[r + 1], a0 + (a1 - a0) * k / 4));
                    for (int k = 4; k >= 0; k--) pts.Add(Pol(radii[r], a0 + (a1 - a0) * k / 4));
                    s0 = Poly(pts.ToArray());
                }
                foreach (var s in Offset(s0, -0.018))
                {
                    bin.Middle = Centre(s);
                    StoneMason.Block(bin, s, -0.03, 0.06, Vary((i + r) % 2 == 0 ? new Color(0.62f, 0.52f, 0.42f) : new Color(0.36f, 0.35f, 0.40f), 0.09),
                        new StoneMason.Cut { Bevel = 0.026, Relief = 0.006, MaxArea = 0.03, Tilt = 0.01, AllSides = true }, 900 + r * 40 + i);
                }
            }
        Put(bin, slabs);
        Vector2d Pol(double r, double a) => middle + new Vector2d(Math.Cos(a), Math.Sin(a)) * r;
    }

    // ---------------------------------------------------------------- walls and window

    private void BuildWalls()
    {
        var bin = new MeshBin();
        var ring = sim.Level.OuterBoundary;
        int seed = 2000;
        for (int e = 0; e < ring.VertexCount; e++)
        {
            Vector2d a = ring[e], b = ring[(e + 1) % ring.VertexCount];
            var d = (b - a).Normalized;
            double len = (b - a).Length;
            var outside = new Vector2d(d.y, -d.x);
            bool front = outside.y < -0.1; // between the camera and the room: only a low kerb
            double height = front ? 0.36 : tall ? Tall : outside.y > 0.1 ? 3.7 : 3.1;
            int layers = Math.Max(1, (int)Math.Round(height / 0.62));
            for (int layer = 0; layer < layers; layer++)
            {
                double z0 = height * layer / layers, z1 = height * (layer + 1) / layers - 0.012, s = layer % 2 == 0 ? -0.3 : -0.9;
                while (s < len + 0.3)
                {
                    double w = 1.2 + rng.NextDouble() * 0.6, x0 = Math.Max(-0.35, s), x1 = Math.Min(len + 0.35, s + w);
                    s += w;
                    if (x1 - x0 < 0.12) continue;
                    var holes = new List<(double, double)>();
                    if (outside.y > 0.9 && z1 > 0.7 && z0 < 3.68) holes.AddRange(windows);
                    if (outside.y > 0.9 && door != null && z1 < DoorHeight + 0.1) holes.Add(door.Value);
                    if (holes.Any(o => a.x + d.x * x0 < o.Item2 + 0.02 && a.x + d.x * x1 > o.Item1 - 0.02 || a.x + d.x * x1 < o.Item2 && a.x + d.x * x0 > o.Item1))
                    {
                        // leave the windows open: cut the stone at their edges
                        double left = Math.Min((a + d * x0).x, (a + d * x1).x), right = Math.Max((a + d * x0).x, (a + d * x1).x);
                        var rest = new List<(double, double)> { (left, right) };
                        foreach (var (o0, o1) in holes) rest = rest.SelectMany(q => new[] { (q.Item1, Math.Min(q.Item2, o0)), (Math.Max(q.Item1, o1), q.Item2) }).Where(q => q.Item2 - q.Item1 > 0.08).ToList();
                        foreach (var (l, r) in rest) Stone(Rect(l, a.y, r, a.y + 0.7));
                        continue;
                    }
                    Vector2d p = a + d * x0, q1 = a + d * x1;
                    Stone(Poly(p, q1, q1 + outside * 0.7, p + outside * 0.7));

                    void Stone(GeneralPolygon2d cell)
                    {
                        foreach (var q in Offset(cell, -0.010))
                            StoneMason.Block(bin, q, z0, z1, Vary(new Color(0.60f, 0.61f, 0.68f), 0.12),
                                new StoneMason.Cut { Bevel = 0.045, Relief = 0.030, Grain = 0.38, MaxArea = 0.045, Tilt = layer == layers - 1 ? 0.05 : 0, Wear = 0.02 }, seed++);
                    }
                }
            }
        }
        if (tall) RoofBeams(bin);
        Put(bin, stone);
    }

    private const double DoorHeight = 2.46;

    /// <summary>Three lancets of leaded glass. The moon stands behind them, so each pane is thrown on the floor as well.</summary>
    private void BuildWindow()
    {
        var glass = new MeshBin();
        var lead = new MeshBin();
        var cast = new MeshBin();
        var room = Room;
        double y = deep ? ApseWall + 0.2 : north + 0.18;
        // from the far wall it must come flatter to reach the fighting floor
        var moon = (deep ? new Vector3d(-0.10, -0.86, -0.36) : new Vector3d(-0.10, -0.62, -0.60)).Normalized;
        int tint = 0;
        var beams = StrongLight.Runs ? new WindowBeams(windows.Min(w => w.Item1), windows.Max(w => w.Item2), y, moon) : null;
        foreach (var (x0, x1) in windows)
        {
            bool big = x1 - x0 > 2;
            double foot = deep ? ApseFloor + 0.95 : 0.75, spring = deep ? big ? 3.35 : 2.9 : big ? 2.75 : 2.3, w = x1 - x0, cx = (x0 + x1) / 2;
            var arch = new List<Vector2d> { new(x0, foot), new(x1, foot) };
            for (int i = 0; i <= 8; i++) arch.Add(new Vector2d(x0 + w * Math.Cos(Math.PI / 3 * i / 8), spring + w * 0.80 * Math.Sin(Math.PI / 3 * i / 8)));
            for (int i = 7; i >= 0; i--) arch.Add(new Vector2d(x1 - w * Math.Cos(Math.PI / 3 * i / 8), spring + w * 0.80 * Math.Sin(Math.PI / 3 * i / 8)));
            var pane = Poly(arch.ToArray());
            double heart = spring - 0.13;
            // rows of panes, with a round light in the head of the big one
            var parts = new List<(GeneralPolygon2d, int)>();
            var body = new List<GeneralPolygon2d> { pane };
            if (big)
            {
                var eye = Disc(new Vector2d(cx, heart), 0.62, 20);
                body = Minus(body, new[] { eye });
                var petals = Enumerable.Range(0, 7).Select(i => i == 6 ? new Vector2d(cx, heart) : new Vector2d(cx + 0.42 * Math.Cos(i * Math.PI / 3), heart + 0.42 * Math.Sin(i * Math.PI / 3))).ToList();
                int k = 0;
                foreach (var c in Cells(eye, petals)) parts.Add((c, k++ % 2 == 0 ? 0 : 4));
            }
            var sites = new List<Vector2d>();
            for (int j = 0; j < 9; j++)
                for (int i = 0; i < (big ? 5 : 4); i++)
                    sites.Add(new Vector2d(x0 + w * (i + 0.5 + 0.35 * (rng.NextDouble() - 0.5)) / (big ? 5 : 4), foot + 0.42 * j + 0.18 * rng.NextDouble()));
            foreach (var c in body.SelectMany(b => Cells(b, sites))) parts.Add((c, tint++ * 3 + (int)(Centre(c).y * 2)));
            foreach (var (cell, k) in parts)
            {
                var col = Vary(Glass(k), 0.18);
                foreach (var q in Offset(cell, -0.016))
                {
                    var m = Triangulate(q);
                    if (m == null) continue;
                    foreach (var t in m.Triangles)
                        glass.Tri(On(m.Positions[t.a]), On(m.Positions[t.b]), On(m.Positions[t.c]), new(0, -1, 0), new Color(col.R * 0.75f, col.G * 0.75f, col.B * 0.75f));
                    if (beams != null) foreach (var t in m.Triangles) beams.Pane(m.Positions[t.a], m.Positions[t.b], m.Positions[t.c], col);
                    var thrown = Poly(q.Outer.Vertices.Select(v => { var p = On(v); double f = p.z / -moon.z; return new Vector2d(p.x + moon.x * f, p.y + moon.y * f); }).ToArray());
                    foreach (var c in Clip(thrown, new[] { room }))
                    {
                        var fm = Triangulate(c);
                        if (fm == null) continue;
                        foreach (var t in fm.Triangles) cast.Tri(F(fm.Positions[t.a]), F(fm.Positions[t.b]), F(fm.Positions[t.c]), new(0, 0, 1), new Color(col.R, col.G, col.B, 0.13f));
                    }
                }
            }
            // the lead between the panes, and a stone frame
            foreach (var l in Minus(new[] { pane }, parts.SelectMany(p => Offset(p.Item1, -0.014))))
            {
                var m = Triangulate(l);
                if (m == null) continue;
                foreach (var t in m.Triangles) lead.Tri(On(m.Positions[t.a]), On(m.Positions[t.b]), On(m.Positions[t.c]), new(0, -1, 0), new Color(0.05f, 0.05f, 0.06f));
            }
            var frame = Minus(Offset(pane, 0.17), new[] { pane });
            foreach (var f in deep ? new() : frame)
                StoneMason.Block(lead, f, -0.05, 0.22, Vary(new Color(0.66f, 0.62f, 0.60f), 0.05), new StoneMason.Cut
                {
                    Bevel = 0.05, Relief = 0.012, MaxArea = 0.03, AllSides = true, Place = p => new Vector3d(p.x, y - p.z, p.y)
                }, 7000);
            foreach (var f in deep ? new() : Minus(new[] { Rect(x0 - 0.02, 0.62, x1 + 0.02, tall ? 3.86 : 3.70) }, new[] { pane }))
            {
                var m = Triangulate(f);
                if (m == null) continue;
                foreach (var t in m.Triangles) lead.Tri(On(m.Positions[t.a]), On(m.Positions[t.b]), On(m.Positions[t.c]), new(0, -1, 0), new Color(0.42f, 0.43f, 0.48f));
            }
        }
        Put(glass, glow);
        Put(lead, stone);
        Put(cast, shine);
        if (beams != null) AddChild(beams.Haze());
        Vector3d On(Vector2d v) => new(v.x, y, v.y);
        Vector3d F(Vector2d v) => new(v.x, v.y, 0.085);
    }

    // ---------------------------------------------------------------- the door

    private readonly List<(Node3D Leaf, double Opens)> leaves = new();
    private Node3D? beyond;
    private double opened;

    /// <summary>Two leaves of oak in a stone frame. Behind them it is warm and bright, which shows only once they are open.</summary>
    private void BuildDoor()
    {
        var (x0, x1) = door!.Value;
        double w = x1 - x0, cx = (x0 + x1) / 2, spring = 1.65, y = north + 0.10;
        var arch = new List<Vector2d> { new(x0, 0), new(x1, 0) };
        for (int i = 0; i <= 12; i++) arch.Add(new Vector2d(cx + w / 2 * Math.Cos(Math.PI * i / 12), spring + 0.78 * Math.Sin(Math.PI * i / 12)));
        var hole = Poly(arch.ToArray());
        var frame = new MeshBin();
        var around = Minus(Offset(hole, 0.20), new[] { hole, Rect(x0 - 1, -1, x1 + 1, 0) });
        foreach (var f in around.Concat(Minus(new[] { Rect(x0 - 0.02, spring, x1 + 0.02, DoorHeight + 0.02) }, new[] { hole })))
            StoneMason.Block(frame, f, -0.05, 0.20, Vary(new Color(0.70f, 0.65f, 0.60f), 0.05), new StoneMason.Cut
            {
                Bevel = 0.05, Relief = 0.012, MaxArea = 0.02, AllSides = true, Place = p => new Vector3d(p.x, y - p.z, p.y)
            }, 7100);
        // the sill, and the floor behind it
        StoneMason.Block(frame, Rect(x0 - 0.05, north - 0.06, x1 + 0.05, north + 0.75), -0.1, 0.075, new Color(0.62f, 0.57f, 0.52f), new StoneMason.Cut { Bevel = 0.03, Relief = 0.008, MaxArea = 0.02, AllSides = true }, 7150);
        Put(frame, stone);
        foreach (int s in new[] { -1, 1 })
        {
            double hinge = s < 0 ? x0 : x1;
            var leaf = new Node3D { Position = MeshBin.ToGodot(new Vector2d(hinge, y + 0.12), 0) };
            AddChild(leaf);
            var bin = new MeshBin();
            const int planks = 4;
            for (int i = 0; i < planks; i++)
            {
                double a = Math.Min(hinge, cx) + w / 2 * i / planks, b = a + w / 2 / planks;
                foreach (var p in Clip(Rect(a + 0.006, 0.03, b - 0.006, 3), new[] { hole }))
                    StoneMason.Block(bin, p, 0, 0.07, Vary(new Color(0.46f, 0.31f, 0.19f), 0.16), Flat(0.012), 7200 + i + s * 10);
            }
            foreach (double z in new[] { 0.42, 1.42 })
                foreach (var p in Clip(Rect(Math.Min(hinge, cx) + 0.03, z, Math.Max(hinge, cx) - 0.05, z + 0.09), new[] { hole }))
                    StoneMason.Block(bin, p, 0.05, 0.10, new Color(0.34f, 0.35f, 0.40f), Flat(0.012), 7300);
            Put(bin, stone, leaf);
            leaves.Add((leaf, s < 0 ? -1.9 : 1.9));
            StoneMason.Cut Flat(double bevel) => new() { Bevel = bevel, Relief = 0.004, MaxArea = 0.02, AllSides = true, Place = p => new Vector3d(p.x - hinge, -p.z, p.y) };
        }
        beyond = new Node3D { Visible = false };
        AddChild(beyond);
        var warm = new MeshBin();
        var m = Triangulate(hole)!;
        foreach (var t in m.Triangles)
            warm.Tri(On(m.Positions[t.a]), On(m.Positions[t.b]), On(m.Positions[t.c]), new(0, -1, 0), new Color(1f, 0.70f, 0.34f));
        Put(warm, glow, beyond);
        var way = new MeshBin();
        Color near = new(1f, 0.70f, 0.36f, 0.42f), far = new(1f, 0.70f, 0.36f, 0);
        Vector3d l0 = new(x0, north, 0.09), r0 = new(x1, north, 0.09), r1 = new(x1 + 0.9, north - 2.6, 0.09), l1 = new(x0 - 0.9, north - 2.6, 0.09);
        way.Tri(l0, r0, r1, new(0, 0, 1), near, near, far);
        way.Tri(l0, r1, l1, new(0, 0, 1), near, far, far);
        Put(way, shine, beyond);
        beyond.AddChild(new OmniLight3D { Position = MeshBin.ToGodot(new Vector2d(cx, north - 0.5), 1.5), LightColor = new Color(1f, 0.72f, 0.42f), LightEnergy = 2.2f, OmniRange = 4.5f });
        Vector3d On(Vector2d v) => new(v.x, north + 0.62, v.y);
    }

    private void MoveDoor()
    {
        if (door == null || !sim.DoorOpen || opened >= 1) return;
        opened = Math.Min(1, opened + 1 / 45.0);
        beyond!.Visible = true;
        double u = 1 - Math.Pow(1 - opened, 3);
        foreach (var (leaf, opens) in leaves) leaf.Rotation = new Vector3(0, (float)(opens * u), 0);
    }

    // ---------------------------------------------------------------- pillars and what falls off them

    /// <summary>What a coming blow will leave: computed beside the game, then built bit by bit, unseen, until the blow lands.</summary>
    private sealed class Job
    {
        public required StoneBreak Break { get; set; }
        public required Task<StoneSolid.Broken> Work;
        public required Vector2d At;
        public required string Name;
        public bool FromStock;
        public Pillar? Stump;
        public System.Diagnostics.Stopwatch? Late;
        public List<(StoneSolid.Piece Piece, RigidBody3D Body)> Bodies = new();
        public bool Built => Work.IsCompletedSuccessfully && Bodies.Count == Work.Result.Pieces.Count && (Stump != null || Break.Bite == null);
    }

    /// <summary>
    /// Starts on the solid pieces while the ghost still raises the pole, and builds them over several pictures, so that nothing is left to
    /// do when the blow lands.
    /// </summary>
    public void Expect()
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        foreach (var g in sim.Ghosts)
            foreach (var b in sim.Coming(g))
                if (Start(b) is { } job)
                    while (job.Work.IsCompletedSuccessfully && !job.Built)
                    {
                        Build(job);
                        if (clock.Elapsed.TotalMilliseconds > 1) return;
                    }
    }

    /// <summary>Pieces are being computed beside the game right now.</summary>
    public bool Working => jobs.Values.Any(l => l.Any(j => !j.Work.IsCompleted));

    private Job? Start(StoneBreak b)
    {
        if (!jobs.TryGetValue(b.ObstacleId, out var ready)) jobs[b.ObstacleId] = ready = new();
        if (ready.FirstOrDefault(j => j.Break.SameStone(b)) is { } had) return had;
        if (!pillars.TryGetValue(b.ObstacleId, out var p) || p.Drums is not { } drums) return null;
        int id = b.ObstacleId;
        var first = StoneBreak.Shift(whole[id], -p.At).Outer;
        string name = StoneStock.Name(p.Name, b);
        var stock = StoneStock.Find(name);
        var job = new Job
        {
            Break = b, At = p.At, Name = name, FromStock = stock is { IsValueCreated: true }, Work = Task.Run(() =>
            {
                _ = b.Shards;
                return stock?.Value ?? StoneSolid.Break(b.Moved(-p.At), drums, first);
            })
        };
        ready.Add(job);
        return job;
    }

    /// <summary>The blow never came, and now the pillar has another shape.</summary>
    private void Drop(int pillar, Job? but = null)
    {
        if (!jobs.Remove(pillar, out var ready)) return;
        foreach (var job in ready.Where(j => j != but)) Drop(job);
    }

    private static void Drop(Job job)
    {
        job.Stump?.Node.QueueFree();
        foreach (var (_, body) in job.Bodies) body.QueueFree();
    }

    /// <summary>One more part of it, the stump first.</summary>
    private void Build(Job job)
    {
        var r = job.Work.Result;
        if (job.Stump == null && job.Break.Stays is { } stays)
        {
            job.Stump = StandBroken(stays, r, job.At, job.Name);
            job.Stump.Node.Visible = false;
            return;
        }
        var p = r.Pieces[job.Bodies.Count];
        var body = new RigidBody3D
        {
            Mass = (float)Math.Max(1, p.Volume * 2200), Position = MeshBin.ToGodot(p.Centre + new Vector3d(job.At.x, job.At.y, 0)), AngularDamp = 0.6f, Freeze = true, Visible = false, CollisionLayer = 0, CollisionMask = 0,
            PhysicsMaterialOverride = new PhysicsMaterial { Friction = 0.85f, Bounce = 0.10f }
        };
        body.AddChild(new CollisionShape3D { Shape = new ConvexPolygonShape3D { Points = p.Hull } });
        Put(p.Mesh, loose, body);
        AddChild(body);
        job.Bodies.Add((p, body));
    }

    /// <summary>Brings pillars and shadow casters in line with the rules. Cheap when nothing has changed.</summary>
    public void Refresh()
    {
        // the blow holds the game for a moment anyway: the pieces are let go one picture after they are shown
        while (falling.TryDequeue(out var loose)) Fall(loose);
        if (cellar != null) return;
        foreach (var o in sim.Level.Obstacles)
        {
            bool have = pillars.TryGetValue(o.Id, out var old);
            if (have && o.Active && ReferenceEquals(old!.Shape, o.Polygon) || !have && !o.Active) continue;
            if (!have) { pillars[o.Id] = BuildPillar(o.Polygon, o.Id); continue; }

            // the shadow changes with the rules at once; the stone follows as soon as its pieces are ready, as a rule in the same picture
            var blow = sim.Pieces.LastOrDefault(p => p.Break?.ObstacleId == o.Id)?.Break;
            bool broken = blow != null && ReferenceEquals(blow.Before, old!.Shape);
            var job = broken ? Start(blow!) : null;
            var work = job?.Work;
            if (work is { IsFaulted: true }) GD.PushError($"pillar {o.Id}: {work.Exception!.InnerException!.Message}");
            if (work is { IsCompleted: false })
            {
                job!.Late ??= System.Diagnostics.Stopwatch.StartNew();
                if (old!.Caster == null) continue;
                old.Caster.QueueFree();
                Cast(old.Node, o.Active ? o.Polygon : null);
                old.Caster = null;
                continue;
            }
            old!.Node.QueueFree();
            pillars.Remove(o.Id);
            if (work is { IsCompletedSuccessfully: true })
            {
                int left = 0;
                for (; !job!.Built; left++) Build(job);
                if (job.Stump is { } stump)
                {
                    stump.Shape = o.Polygon;
                    stump.Node.Visible = true;
                    pillars[o.Id] = stump;
                }
                // prepared for a blow from anywhere, it falls as this one drives it
                job.Break = blow!;
                solid.Add(job.Break);
                foreach (var (_, body) in job.Bodies) body.Visible = true;
                falling.Enqueue(job);
                GD.Print($"pillar: {(blow!.Bite == null ? "fell" : "bitten")}, {job.Bodies.Count} pieces {(job.FromStock ? "from the stock" : $"computed in {work.Result.Milliseconds:0} ms")}, {left} not built before the blow, {job.Late?.ElapsedMilliseconds ?? 0} ms late");
                Drop(o.Id, but: job);
                // the next blow fells it, wherever it lands
                if (o.Active) Start(StoneBreak.Whole(o));
            }
            else
            {
                Drop(o.Id);
                if (o.Active) pillars[o.Id] = BuildPillar(o.Polygon, o.Id);
            }
        }
        foreach (var p in sim.Pieces)
            if (!rubble.ContainsKey(p.Id) && !(p.Break != null && (solid.Any(b => b.Same(p.Break)) || jobs.TryGetValue(p.Break.ObstacleId, out var l) && l.Any(j => j.Break.SameStone(p.Break) && !j.Work.IsFaulted)))) rubble[p.Id] = BuildRubble(p);
    }

    private sealed class Pillar
    {
        public required GeneralPolygon2d Shape;
        public required Node3D Node;
        /// <summary>Where the drums stand: they are kept around the middle of the unbroken pillar.</summary>
        public required Vector2d At;
        public required string Name;
        public MeshInstance3D? Caster;
        /// <summary>Closed solids, or null when the blade has left a shape that only the flat builder can show.</summary>
        public DMesh3[]? Drums;
    }

    private Pillar BuildPillar(GeneralPolygon2d shape, int id)
    {
        var node = new Node3D();
        AddChild(node);
        var bin = new MeshBin();
        var at = VigilLevelGeometry.ComputeCentroid(whole[id].Outer);
        if (library && sim.Level.Obstacles.First(o => o.Id == id) is { Kind: ObstacleKind.SolidWall } built)
        {
            // what it looks like stands in the room already; no lantern looks over any of it
            Collide(node, shape);
            return new Pillar { Shape = shape, Node = node, At = at, Name = "", Caster = Cast(node, shape, Math.Max(1.4, built.ExtrudeHeight)), Drums = null };
        }
        if (crypt && sim.Level.Obstacles.FirstOrDefault(o => o.Id == id)?.Kind == ObstacleKind.SolidWall)
        {
            Tomb(bin, shape);
            Put(bin, wall, node);
            Collide(node, shape);
            return new Pillar { Shape = shape, Node = node, At = at, Name = "", Caster = Cast(node, shape), Drums = null };
        }
        var (own, first) = (StoneBreak.Shift(shape, -at), StoneBreak.Shift(whole[id], -at));
        var drums = StoneSolid.Whole(own);
        string name = StoneStock.Name(own);
        if (drums != null && ReferenceEquals(shape, whole[id])) StoneStock.Fill(name, own, drums);
        var skin = new Node3D { Position = MeshBin.ToGodot(at) };
        node.AddChild(skin);
        for (int i = 0; i < StoneSolid.Drums.Length - 1; i++)
        {
            if (drums != null) { StoneSolid.Paint(bin, drums[i], Vector3d.Zero, i, first.Outer, StoneSolid.Tone(i)); continue; }
            var pale = new Color(1.10f, 0.96f, 0.80f);
            // every drum has the footprint of the rules: one set back would stand in the shadow of its own caster, so they stand out by a centimetre
            foreach (var s in Offset(own, 0.012)) StoneMason.Block(bin, s, StoneSolid.Drums[i], StoneSolid.Drums[i + 1] - 0.01, StoneSolid.Tone(i), new StoneMason.Cut
            {
                Bevel = 0.05, Relief = 0.012, Grain = 0.30, MaxArea = 0.020, Tilt = 0,
                Side = (a, b) => Math.Sqrt(first.Outer.DistanceSquared((a + b) / 2)) > 0.05 ? pale : null
            }, 3000 + id * 10 + i);
        }
        Put(bin, wall, skin);
        Collide(node, shape);
        return new Pillar { Shape = shape, Node = node, At = at, Name = name, Caster = Cast(node, shape), Drums = drums };
    }

    private Pillar StandBroken(GeneralPolygon2d shape, StoneSolid.Broken r, Vector2d at, string name)
    {
        var node = new Node3D();
        AddChild(node);
        var skin = new Node3D { Position = MeshBin.ToGodot(at) };
        node.AddChild(skin);
        Put(r.RestMesh, wall, skin);
        Collide(node, shape);
        return new Pillar { Shape = shape, Node = node, At = at, Name = name, Caster = Cast(node, shape), Drums = r.Rest };
    }

    private MeshInstance3D? Cast(Node3D node, GeneralPolygon2d? shape, double? high = null)
    {
        if (shape == null) return null;
        var cast = new MeshBin();
        StoneMason.ShadowCaster(cast, shape, high ?? (tall ? Foot : 4));
        var caster = cast.Node(new StandardMaterial3D { CullMode = BaseMaterial3D.CullModeEnum.Front });
        caster.CastShadow = GeometryInstance3D.ShadowCastingSetting.ShadowsOnly;
        node.AddChild(caster);
        return caster;
    }

    // ---------------------------------------------------------------- falling stone

    /// <summary>Pieces bounce off the outline of the rules, split into convex prisms.</summary>
    private static void Collide(Node3D node, GeneralPolygon2d shape)
    {
        var body = new StaticBody3D();
        var parts = ConvexPartition2d.HertelMehlhorn(shape);
        foreach (var ring in parts.Ok ? parts.Pieces : new[] { shape.Outer })
            body.AddChild(new CollisionShape3D { Shape = new ConvexPolygonShape3D { Points = ring.Vertices.SelectMany(v => new[] { MeshBin.ToGodot(v, -0.2), MeshBin.ToGodot(v, 2.2) }).ToArray() } });
        node.AddChild(body);
    }

    private void BuildGround()
    {
        var ground = new StaticBody3D { PhysicsMaterialOverride = new PhysicsMaterial { Friction = 0.9f, Bounce = 0.12f } };
        ground.AddChild(new CollisionShape3D { Shape = new WorldBoundaryShape3D { Plane = new Plane(Vector3.Up, 0) } });
        // walls for falling stone: beside the choir only the choir's own, since these planes have no end
        var outer = library ? new Polygon2d(new Vector2d[] { new(0, 1), new(Core.Villa.Library.WallWest, 1), new(Core.Villa.Library.WallWest, Core.Villa.Library.BreastSouth), new(0, Core.Villa.Library.BreastSouth) }) : sim.Loft == null ? sim.Level.OuterBoundary : DuelRoom.Choir().Outer;
        var middle = outer.Bounds.Center;
        for (int i = 0; i < outer.VertexCount; i++)
        {
            Vector2d a = outer[i], n = (outer[(i + 1) % outer.VertexCount] - a).Normalized.Perp;
            if ((middle - a).Dot(n) < 0) n = -n;
            ground.AddChild(new CollisionShape3D { Shape = new WorldBoundaryShape3D { Plane = new Plane(MeshBin.ToGodot(n), MeshBin.ToGodot(n).Dot(MeshBin.ToGodot(a))) } });
        }
        AddChild(ground);
    }

    private void Fall(Job job)
    {
        var b = job.Break;
        var led = sim.Pieces.Where(p => p.Break?.Same(b) == true).Select(p => (At: VigilLevelGeometry.ComputeCentroid(p.Ring), p.Velocity)).ToList();
        var dice = new Random(b.Seed);
        double Roll() => dice.NextDouble() * 2 - 1;
        foreach (var (p, body) in job.Bodies)
        {
            // it flies with the piece of the rules it belongs to, the upper ones further
            var at = new Vector2d(p.Centre.x, p.Centre.y) + job.At;
            var v = led.Count == 0 ? b.Direction : led.MinBy(l => (l.At - at).LengthSquared).Velocity;
            v *= (b.Bite == null ? 0.45 : 0.75) + 0.30 * p.Centre.z / 2.2;
            (body.CollisionLayer, body.CollisionMask, body.Freeze) = (1, 1, false);
            body.LinearVelocity = MeshBin.ToGodot(v, 0.6 + 0.8 * dice.NextDouble());
            body.AngularVelocity = new Vector3((float)Roll(), (float)Roll(), (float)Roll()) * 3.5f;
            if (b.Bite == null) heap.Add(new Lump { Body = body, Hull = p.Hull, Low = 0.10 + 0.14 * dice.NextDouble() });
        }
    }

    private static Color Tone(int seed, Color c)
    {
        float k = 1f + 0.10f * (float)StoneMason.Noise(seed * 3.7, 0.5, 0.5);
        return new Color(c.R * k, c.G * k, c.B * k);
    }

    private Rubble BuildRubble(CutPiece p)
    {
        var parts = new List<(Node3D, double, double, Vector3, float, double, double)>();
        var ring = new GeneralPolygon2d(new Polygon2d(p.Ring));
        if (ring.Outer.SignedArea < 0) ring.Outer.Reverse();
        var c = Centre(ring);
        var dice = new Random(p.Id * 31 + 7);
        Vector3 Axis() => new Vector3((float)dice.NextDouble() - 0.5f, 0, (float)dice.NextDouble() - 0.5f).Normalized();
        if (p.Iron)
        {
            var bin = new MeshBin();
            Warden3D.Shell(bin, ring, q => new Vector3d(q.x - c.x, q.y - c.y, -0.6 * (q - c).LengthSquared), null);
            var node = bin.Node(stone);
            AddChild(node);
            parts.Add((node, 0.95, 0.12, Axis(), 0.35f, 0, 1));
        }
        else
        {
            int layers = ring.Area < 0.12 ? 2 : 4;
            for (int i = 0; i < layers; i++)
            {
                double h = Math.Min(0.46, 0.25 + 0.4 * Math.Sqrt(ring.Area));
                var bin = new MeshBin();
                StoneMason.Block(bin, ring, -h / 2, h / 2, Tone(p.Id + i * 5, new Color(0.80f, 0.73f, 0.66f)), new StoneMason.Cut
                {
                    Bevel = 0.03, Relief = 0.012, MaxArea = 0.03, AllSides = true, Place = q => new Vector3d(q.x - c.x, q.y - c.y, q.z)
                }, 8000 + p.Id * 7 + i);
                var node = bin.Node(loose);
                AddChild(node);
                // the drums slide off one after the other; what lies on the floor has sunk in and broken up to a low heap
                parts.Add((node, 0.25 + i * 1.9 / layers, 0.02 + 0.07 * i, Axis(), (float)(0.3 + 0.9 * dice.NextDouble()), 0.03 * i, 1 + 0.16 * i));
            }
        }
        var r = new Rubble(p, parts);
        Move(r);
        return r;
    }

    public void Animate()
    {
        Flicker();
        MoveDoor();
        ShowLoot();
        foreach (var r in rubble.Values)
            if (r.Piece.Age < 2.2) Move(r);
    }

    private static void Move(Rubble r)
    {
        var c = VigilLevelGeometry.ComputeCentroid(r.Piece.Ring);
        foreach (var (node, bottom, rest, axis, tip, delay, far) in r.Parts)
        {
            double t = Math.Max(0, r.Piece.Age - delay), z = Math.Max(rest, bottom - 0.5 * 9.8 * t * t);
            double ground = Math.Sqrt(2 * Math.Max(0, bottom - rest) / 9.8) + 0.12, u = Math.Clamp(t / ground, 0, 1);
            // a small bounce
            if (t > ground) z += 0.05 * Math.Abs(Math.Sin((t - ground) * 14)) * Math.Exp(-(t - ground) * 7);
            var at = c + r.Piece.Shift * (1 + (far - 1) * u);
            node.Position = MeshBin.ToGodot(at, z);
            node.Quaternion = new Quaternion(axis, (float)(tip * u * u));
            float s = r.Piece.Iron ? 1 : (float)(1 - 0.12 * u);
            node.Scale = new Vector3(s, r.Piece.Iron ? 1 : (float)(1 - 0.35 * u), s);
        }
    }
}
