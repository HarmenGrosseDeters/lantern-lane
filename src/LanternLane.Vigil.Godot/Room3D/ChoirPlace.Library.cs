using Godot;
using g3;
using LanternLane.Vigil.Core.Geometry;
using LanternLane.Vigil.Core.Villa;
using static LanternLane.Vigil.Godot.Study.StudyGeometry;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// The villa's library after docs/vigil/concepts/gothic/07-library.jpg: a high room of violet stone under a pointed vault, bookcases on two
/// floors, a timber gallery above that is only scenery, the winding stair to it, the cold chimney between brass pipes, and in the east the low gallery the
/// hunter comes in on. What stands on the ground stands where the rules (<see cref="Library"/>) have it, behind their outline or within 0.3 m of it.
/// Bins whose name begins with "cut:" open in front of the figures.
/// </summary>
public sealed partial class ChoirPlace
{
    private const double LibraryHigh = 9.4, Gable = 11.6, Upper = 3.75, UpperNorth = 18.1, UpperWest = 3.35, UpperEast = 17.7, UpperRail = 0.98;
    private static readonly Color Timber = new(0.58f, 0.47f, 0.42f), OakWood = new(0.52f, 0.42f, 0.38f), Shelf = new(0.44f, 0.35f, 0.32f), Teal = new(0.35f, 0.95f, 0.85f);
    private static readonly Color[] Leathers =
    {
        new(0.52f, 0.25f, 0.24f), new(0.38f, 0.20f, 0.22f), new(0.26f, 0.44f, 0.46f), new(0.28f, 0.38f, 0.66f), new(0.50f, 0.46f, 0.40f), new(0.36f, 0.33f, 0.33f), new(0.66f, 0.66f, 0.62f), new(0.34f, 0.32f, 0.52f), new(0.30f, 0.46f, 0.36f), new(0.44f, 0.34f, 0.32f)
    };

    private void BuildLibrary()
    {
        LibraryFloor();
        LibraryWalls();
        LibraryChimney();
        LibraryVault();
        LibraryShelves();
        UpperGallery();
        LowGallery();
        WindingStair();
        LibraryThings();
        foreach (var (skin, bin) in hall)
        {
            bool cut = skin.StartsWith("cut:");
            string name = cut ? skin[4..] : skin;
            Put(bin, name switch
            {
                "plain" => stone, "glow" => glow, "outside" => Gloom.Outside(), "rib" => Surfaces.Of("wall-stone-plain", 0, cutaway: true),
                "wall-stone" or "wall-stone-plain" => Surfaces.Of(name, 0.06f, cut), "parquet" => Surfaces.Of(name, 0.12f, cut), _ => Surfaces.Of(name, 0, cut)
            });
        }
        HallForeground();
        LibraryAir();
        LibraryFurniture();
    }

    /// <summary>A plain board or box: six faces, or five without the one that nobody sees.</summary>
    private void Board(string skin, Func<Vector3d, Vector3d> place, double x0, double y0, double z0, double x1, double y1, double z1, Color c, double vary = 0.10)
    {
        var bin = Of(skin);
        c = Vary(c, vary);
        var o = place(Vector3d.Zero);
        void Face(Vector3d a, Vector3d b, Vector3d d, Vector3d e, Vector3d n)
        {
            var to = place(n) - o;
            Vector3d p = place(a), q = place(b), r = place(d), s = place(e);
            bin.Tri(p, q, r, to, c);
            bin.Tri(p, r, s, to, c);
        }
        Face(new(x0, y0, z1), new(x1, y0, z1), new(x1, y1, z1), new(x0, y1, z1), new(0, 0, 1));
        Face(new(x0, y0, z0), new(x1, y0, z0), new(x1, y0, z1), new(x0, y0, z1), new(0, -1, 0));
        Face(new(x0, y1, z0), new(x1, y1, z0), new(x1, y1, z1), new(x0, y1, z1), new(0, 1, 0));
        Face(new(x0, y0, z0), new(x0, y1, z0), new(x0, y1, z1), new(x0, y0, z1), new(-1, 0, 0));
        Face(new(x1, y0, z0), new(x1, y1, z0), new(x1, y1, z1), new(x1, y0, z1), new(1, 0, 0));
    }

    // ---------------------------------------------------------------- floor

    /// <summary>Herringbone from the picture on boards of half a metre, which sink a little under a heavy blow, and the large carpet.</summary>
    private void LibraryFloor()
    {
        var bin = new MeshBin();
        const double s = 0.5;
        for (double y = Library.GallerySouth - 0.5; y < Library.Depth; y += s)
            for (double x = 0; x < Library.Width; x += s)
            {
                if (x + s > Library.GalleryWest && y + s <= Library.GalleryNorth) continue;
                bin.Middle = new Vector2d(x + s / 2, y + s / 2);
                var c = Vary(new Color(0.60f, 0.56f, 0.56f), 0.05);
                Vector3d a = new(x, y, 0.06), b = new(x + s, y, 0.06), d = new(x + s, y + s, 0.06), e = new(x, y + s, 0.06), up = new(0, 0, 1);
                bin.Tri(a, b, d, up, c);
                bin.Tri(a, d, e, up, c);
            }
        Put(bin, slabs);
        // one copy of the picture is the whole carpet, so it lies where the picture begins (Surfaces, "carpet")
        const double w = CarpetWide, h = CarpetHigh, x0 = w, y0 = h;
        var carpet = Of("carpet");
        const int nx = 26, ny = 20;
        double Lift(int i, int k) => 0.069 + 0.004 * StoneMason.Noise(i * 0.7, k * 0.7, 3) + (i == 0 || k == 0 || i == nx || k == ny ? -0.005 : 0);
        for (int i = 0; i < nx; i++)
            for (int k = 0; k < ny; k++)
            {
                Vector3d P(int a, int b) => new(x0 + w * a / nx, y0 + h * b / ny, Lift(a, b));
                carpet.Tri(P(i, k), P(i + 1, k), P(i + 1, k + 1), new(0, 0, 1), Bright);
                carpet.Tri(P(i, k), P(i + 1, k + 1), P(i, k + 1), new(0, 0, 1), Bright);
            }
        // fringes at the short ends
        for (double y = y0 + 0.03; y < y0 + h; y += 0.055)
            foreach (int side in new[] { -1, 1 })
            {
                double x = side < 0 ? x0 : x0 + w, far = x + side * (0.07 + 0.05 * rng.NextDouble()), lean = 0.03 * (rng.NextDouble() - 0.5);
                Of("plain").Tri(new(x, y - 0.012, 0.067), new(x, y + 0.012, 0.067), new(far, y + lean, 0.064), new(0, 0, 1), Vary(new Color(0.42f, 0.36f, 0.27f), 0.2));
            }
    }

    private static readonly Color Bright = new(0.78f, 0.78f, 0.78f);
    /// <summary>The size of the carpet, 4 to 3 as its picture.</summary>
    public const double CarpetWide = 6.5, CarpetHigh = 4.875;

    // ---------------------------------------------------------------- walls

    private static readonly Gloom.Lancet[] libraryWest = { new(6.2, 0.62, 5.0, 6.5), new(9.6, 0.62, 5.0, 6.5), new(12.9, 0.62, 5.0, 6.5) };
    private static readonly Gloom.Lancet[] libraryNorthLow = { new(6.75, 0.62, 0.85, 2.15), new(15.35, 0.62, 0.85, 2.15) }, libraryNorthHigh = { new(6.3, 0.72, 4.75, 6.4), new(13.2, 0.72, 4.75, 6.4) };
    private static readonly Color LibraryStone = new(0.56f, 0.50f, 0.52f);

    private void LibraryWalls()
    {
        const double back = Library.Depth, east = Library.Width;
        Vector2d w0 = new(0, 0), w1 = new(0, back), n0 = new(0, back), n1 = new(east, back), e0 = new(east, back), e1 = new(east, 0);
        Vector2d outW = new(1, 0), outN = new(0, -1), outE = new(-1, 0);
        Func<Vector3d, Vector3d> west = On(w0, w1, outW), north = On(n0, n1, outN), eastward = On(e0, e1, outE);

        // the side walls go on to the south, past the open side: the quiet camera stands out there and would see where they end
        const double beyond = 3.8;
        // west: the bolted door, the kitchen's door, high windows over the gallery
        GeneralPolygon2d hallDoor = Pointed(Library.HallDoorY, 1.05, 0, 1.35), kitchen = Pointed(Library.KitchenDoorY, 0.95, 0, 1.25);
        Skin(w0, w1, outW, Rect(-beyond, -0.1, back, LibraryHigh), libraryWest.Select(Opening).Append(hallDoor).Append(kitchen).ToList(), LibraryStone, bareFrom: 0.05);
        foreach (var w in libraryWest) Tracery(west, w, outW, 0.30);
        Leaf(west, hallDoor, Library.HallDoorY, 1.05, bolted: true);
        Leaf(west, kitchen, Library.KitchenDoorY, 0.95, bolted: false);

        // north: windows below and above, the doorway behind the bookcase
        var secret = Pointed(Library.BookcaseX + 0.05, 0.62, 0, 1.30);
        Skin(n0, n1, outN, Rect(0, -0.1, east, Gable), libraryNorthLow.Concat(libraryNorthHigh).Select(Opening).Append(secret).ToList(), LibraryStone, bareFrom: 0.05);
        foreach (var w in libraryNorthLow.Concat(libraryNorthHigh))
        {
            Tracery(north, w, outN, 0.30);
            Curtains(north, w);
        }
        foreach (var w in libraryNorthLow) StoneMason.Block(Of("wall-stone-plain"), Rect(w.Middle - w.Half - 0.14, w.Foot - 0.14, w.Middle + w.Half + 0.14, w.Foot), -0.3, 0.14, Gloom.Carved, Carved(0.06, 0.04, 0.006, north), mark++);
        // the dark passage, a cold light deep in it
        Fill("glow", north, secret, -1.6, new Color(0.03f, 0.16f, 0.15f));

        // east: the door from the terrace stands on the low gallery
        var terrace = Pointed(back - Library.TerraceDoorY, 1.0, Library.GalleryHeight, Library.GalleryHeight + 1.35);
        Gloom.Lancet high = new(back - 7.6, 0.62, 4.6, 6.0);
        Skin(e0, e1, outE, Rect(0, -0.1, back + beyond, LibraryHigh), new[] { terrace, Opening(high) }, LibraryStone, bareFrom: 0.05);
        Tracery(eastward, high, outE, 0.30);
        Leaf(eastward, terrace, back - Library.TerraceDoorY, 1.0, bolted: true, foot: Library.GalleryHeight);

        // half columns that carry the vault
        foreach (double y in new[] { 1.4, 5.2 - 0.25, 11.25, 16.9 }) WallPier(new(0, y), outW, 0, 4.9, 0.26);
        foreach (double y in new[] { 1.4, 11.25, 16.9 }) WallPier(new(east, y), outE, y < 10 ? Library.GalleryHeight : 0, 4.9, 0.26);
        foreach (double x in new[] { 3.2, 16.9 }) WallPier(new(x, back), outN, Upper, 4.9, 0.26);
        // the south side is open to the picture: only a kerb
        for (double x = -0.3; x < Library.GalleryWest; x += 1.5) StoneMason.Block(Of("wall-stone-plain"), Rect(x + 0.006, 0.45, Math.Min(x + 1.494, Library.GalleryWest), 0.92), -0.3, 0.22, Vary(LibraryStone, 0.08), Carved(0.1, 0.04, 0.012), mark++);
    }

    private static GeneralPolygon2d Opening(Gloom.Lancet w) => Pointed(w.Middle, w.Half, w.Foot, w.Spring);

    private void Fill(string skin, Func<Vector3d, Vector3d> place, GeneralPolygon2d shape, double z, Color c)
    {
        if (Triangulate(shape) is not { } m) return;
        var to = place(new(0, 0, 1)) - place(Vector3d.Zero);
        foreach (var t in m.Triangles)
        {
            Vector3d P(int i) => place(new(m.Positions[i].x, m.Positions[i].y, z));
            Of(skin).Tri(P(t.a), P(t.b), P(t.c), to, c);
        }
    }

    /// <summary>A door of planks with iron straps, shut; one with its bolt on this side.</summary>
    private void Leaf(Func<Vector3d, Vector3d> place, GeneralPolygon2d hole, double middle, double half, bool bolted, double foot = 0)
    {
        var leaf = Offset(hole, -0.02).First();
        double wide = 2 * half / 7;
        for (int i = 0; i < 7; i++)
            foreach (var p in Clip(leaf, new[] { Rect(middle - half + i * wide, foot + 0.05, middle - half + (i + 1) * wide - 0.007, foot + 4) })) StoneMason.Block(Of("wood-dark"), p, -0.28, -0.20, Vary(Timber, 0.12), Carved(0.2, 0.012, 0.004, place), mark++);
        foreach (double z in new[] { 0.42, 1.45 })
            foreach (var p in Clip(leaf, new[] { Rect(middle - half, foot + z, middle + half, foot + z + 0.10) })) StoneMason.Block(Of("iron"), p, -0.21, -0.17, DarkIron, Carved(0.3, 0.010, 0, place), mark++);
        Hunter3D.Ring(Of("brass"), place(new(middle + half * 0.62, foot + 1.0, -0.2)), place(new(middle + half * 0.62, foot + 1.0, -0.11)), 0.05, 0.035, Clean, 8);
        if (!bolted) return;
        // the bolt slides, so it is a thing of its own
        var bin = new MeshBin();
        StoneMason.Block(bin, Rect(middle - half * 0.55, foot + 1.13, middle + half + 0.10, foot + 1.22), -0.16, -0.10, new Color(0.66f, 0.62f, 0.62f), Carved(0.3, 0.012, 0, place), mark++);
        var bar = new Node3D();
        AddChild(bar);
        Put(bin, Surfaces.Of("iron"), bar);
        if (foot == 0) (bolt, drawnBack) = (bar, MeshBin.ToGodot(place(new(-0.42, 0, 0)) - place(Vector3d.Zero)));
        if (foot == 0 && unbolted) bar.Position = drawnBack;
        foreach (double x in new[] { -0.4, 0.15, 0.75 }) StoneMason.Block(Of("iron"), Rect(middle + half * x - 0.04, foot + 1.08, middle + half * x + 0.04, foot + 1.27), -0.18, -0.07, DarkIron, Carved(0.3, 0.012, 0, place), mark++);
    }

    private Node3D? bolt;
    private Vector3 drawnBack;

    /// <summary>Draws the bolt of the door to the hall back, a little with every picture. True in the first one.</summary>
    public bool Unbolt(double delta)
    {
        if (bolt == null || bolt.Position == drawnBack) return false;
        bool first = bolt.Position == Vector3.Zero;
        bolt.Position = bolt.Position.MoveToward(drawnBack, (float)delta * 0.8f);
        return first;
    }

    /// <summary>Heavy cloth on a brass rod to both sides of a window, tied back.</summary>
    private void Curtains(Func<Vector3d, Vector3d> place, Gloom.Lancet w)
    {
        double top = w.Spring + w.Half * 1.95, low = w.Foot - 0.75, out0 = w.Half + 0.42;
        Hunter3D.Ring(Of("brass"), place(new(w.Middle - out0 - 0.1, top, 0.17)), place(new(w.Middle + out0 + 0.1, top, 0.17)), 0.022, 0.022, Clean, 6);
        var cloth = Of("curtain-velvet");
        var dark = new Color(0.60f, 0.60f, 0.60f);
        foreach (int side in new[] { -1, 1 })
        {
            const int folds = 14, rows = 9;
            double tie = low + (w.Spring - low) * 0.42;
            Vector3d P(int i, int k)
            {
                double z = top + (low - top) * k / rows, u = i / (double)folds;
                // gathered where it is tied, wide above and below
                double pull = Math.Exp(-Math.Pow((z - tie) / 0.42, 2)), width = (z > tie ? 0.62 : 0.50) * (1 - 0.55 * pull), edge = out0 + 0.05;
                double x = w.Middle + side * (edge - width * u), deep = 0.13 + 0.055 * Math.Sin(i * 1.75 + 0.5 * side) * (1 - 0.4 * pull) + 0.02 * StoneMason.Noise(i * 0.9, k * 0.8, w.Middle);
                return place(new(x, k == rows ? low + 0.05 * Math.Abs(StoneMason.Noise(i * 0.8, 2, side)) : z, deep));
            }
            var to = place(new(0, 0, 1)) - place(Vector3d.Zero);
            for (int i = 0; i < folds; i++)
                for (int k = 0; k < rows; k++)
                {
                    var c = Shade(dark, 0.92 + 0.16 * Math.Sin(i * 1.75 + 0.5 * side));
                    cloth.Tri(P(i, k), P(i + 1, k), P(i + 1, k + 1), to, c);
                    cloth.Tri(P(i, k), P(i + 1, k + 1), P(i, k + 1), to, c);
                }
        }
    }

    // ---------------------------------------------------------------- the chimney

    private void LibraryChimney()
    {
        const double x0 = Library.BreastWest, x1 = Library.BreastEast, y = Library.BreastSouth, mid = (x0 + x1) / 2, back = Library.Depth;
        Vector2d a = new(x0, y), b = new(x1, y), south = new(0, -1);
        var place = On(a, b, south);
        const double c = (x1 - x0) / 2;
        var hearth = Poly(new(c - 0.78, 0.12), new(c + 0.78, 0.12), new(c + 0.78, 0.95), new(c + 0.62, 1.16), new(c + 0.32, 1.28), new(c, 1.32), new(c - 0.32, 1.28), new(c - 0.62, 1.16), new(c - 0.78, 0.95));
        Skin(a, b, south, Rect(0, -0.1, x1 - x0, Gable), new[] { hearth }, LibraryStone, 0.75, 0.10, bareFrom: -0.35);
        Skin(new(x0, back), new(x0, y), new(-1, 0), Rect(0, -0.1, back - y, LibraryHigh), Array.Empty<GeneralPolygon2d>(), LibraryStone, bareFrom: -0.2);
        Skin(new(x1, y), new(x1, back), new(1, 0), Rect(0, -0.1, back - y, LibraryHigh), Array.Empty<GeneralPolygon2d>(), LibraryStone, bareFrom: -0.2);
        var carved = Of("wall-stone-plain");
        // the surround: two posts, a lintel with its arch, a shelf, and a hood that narrows upwards
        foreach (int s in new[] { -1, 1 })
        {
            double m = c + s * 1.02;
            StoneMason.Block(carved, Rect(m - 0.21, 0, m + 0.21, 0.20), 0, 0.27, Gloom.Carved, Carved(0.05, 0.03, 0.004, place), mark++);
            StoneMason.Block(carved, Rect(m - 0.16, 0.20, m + 0.16, 1.32), 0, 0.22, Vary(Gloom.Carved, 0.05), Carved(0.05, 0.035, 0.005, place), mark++);
            StoneMason.Block(carved, Rect(m - 0.21, 1.32, m + 0.21, 1.50), 0, 0.27, Gloom.Carved, Carved(0.05, 0.035, 0.004, place), mark++);
        }
        foreach (var f in Minus(new[] { Rect(c - 0.86, 0.9, c + 0.86, 1.50) }, new[] { Offset(hearth, 0.03).First() })) StoneMason.Block(carved, f, 0, 0.17, Vary(Gloom.Carved, 0.04), Carved(0.05, 0.025, 0.004, place), mark++);
        StoneMason.Block(carved, Rect(c - 1.42, 1.50, c + 1.42, 1.64), 0, 0.33, Gloom.Carved, Carved(0.06, 0.05, 0.004, place), mark++);
        for (int i = 0; i < 4; i++)
        {
            double z0 = 1.66 + i * 0.30, w0 = 1.20 - i * 0.20, deep = 0.26 - i * 0.055;
            for (int k = 0; k < 3; k++)
            {
                double u0 = c - w0 + 2 * w0 * k / 3 + (i % 2 == 0 ? 0 : 0.09), u1 = c - w0 + 2 * w0 * (k + 1) / 3 + (i % 2 == 0 ? 0 : 0.09);
                StoneMason.Block(carved, Poly(new(Math.Max(u0, c - w0) + 0.006, z0), new(Math.Min(u1, c + w0) - 0.006, z0), new(Math.Min(u1, c + w0) - (k == 2 ? 0.17 : 0.006), z0 + 0.29), new(Math.Max(u0, c - w0) + (k == 0 ? 0.17 : 0.006), z0 + 0.29)), 0, deep, Vary(LibraryStone, 0.08), Carved(0.05, 0.03, 0.01, place), mark++);
            }
        }
        // the hearth: black back, a grate with cold logs
        Fill("plain", place, Offset(hearth, 0.1).First(), -0.6, new Color(0.10f, 0.09f, 0.09f));
        StoneMason.Block(Of("wall-stone-plain"), Rect(mid - 1.45, y - 0.42, mid + 1.45, y), -0.1, 0.12, Shade(Gloom.Slab, 0.8), Carved(0.05, 0.03, 0.006), mark++);
        for (int i = 0; i < 9; i++) Bar(Of("iron"), place(new(c - 0.5 + i * 0.125, 0.14, -0.12)), place(new(c - 0.5 + i * 0.125, 0.52, -0.12)), 0.012, DarkIron);
        foreach (double z in new[] { 0.24, 0.50 }) Bar(Of("iron"), place(new(c - 0.58, z, -0.12)), place(new(c + 0.58, z, -0.12)), 0.014, DarkIron);
        foreach (var (u, z, t) in new[] { (-0.30, 0.30, 0.10), (0.05, 0.31, -0.12), (-0.10, 0.42, 0.22) }) Hunter3D.Ring(Of("plain"), place(new(c + u - 0.28, z, -0.32 - t)), place(new(c + u + 0.32, z + 0.03, -0.32 + t)), 0.065, 0.055, new Color(0.16f, 0.13f, 0.12f), 7);
        // the string course where the gallery meets it, and brass pipes to both sides
        foreach (int s in new[] { -1, 1 })
        {
            double x = s < 0 ? x0 - 0.20 : x1 + 0.20, near = y + 0.55;
            Pipe(Of("brass"), 0.085, new(x + s * 0.14, near - 0.42, 0.06), new(x + s * 0.14, near - 0.42, 0.62), new(x, near, 0.62), new(x, near, 2.55), new(x - s * 0.02, near, 9.6));
            Wheel(new(x, near - 0.16, 1.25), new(0, -1, 0), 0.17);
        }
        Pipe(Of("brass"), 0.07, new(x1 + 0.20, y + 0.5, 3.30), new(14.6, y + 0.5, 3.30), new(17.2, y + 0.5, 3.30), new(17.2, y + 0.5, 0.2));
        // letters and a pair of vases on the shelf
        foreach (double u in new[] { -1.15, 1.12 })
            foreach (var (z0, z1, r0, r1) in new[] { (0.0, 0.05, 0.05, 0.05), (0.05, 0.20, 0.045, 0.085), (0.20, 0.28, 0.085, 0.04), (0.28, 0.33, 0.04, 0.06) }) Hunter3D.Ring(Of("brass"), place(new(c + u, 1.64 + z0, 0.16)), place(new(c + u, 1.64 + z1, 0.16)), r0, r1, Clean, 9);
    }

    // ---------------------------------------------------------------- vault

    private void LibraryVault()
    {
        var bin = Of("rib");
        var dark = Shade(new Color(0.60f, 0.54f, 0.55f), 0.86);
        const double spring = 5.2, rise = 5.6, east = Library.Width, back = Library.Depth, until = 11.5;
        double[] bays = { 1.4, 4.95, 11.25, 16.9, back };
        foreach (double y in bays[1..^1]) Rib(bin, new(0.12, y), new(east - 0.12, y), spring, rise, 0.36, 0.42, dark, until);
        Rib(bin, new(0.12, back - 0.12), new(east - 0.12, back - 0.12), spring, rise, 0.30, 0.34, dark, until);
        foreach (double x in new[] { 0.10, east - 0.10 })
            for (int i = 0; i + 1 < bays.Length; i++) Rib(bin, new(x, bays[i]), new(x, bays[i + 1]), spring, 2.7, 0.18, 0.26, dark, until);
        foreach (var (y0, y1) in new[] { (4.95, 11.25), (11.25, 4.95), (11.25, 16.9), (16.9, 11.25) })
            foreach (int s in new[] { 0, 1 }) Rib(bin, new(s == 0 ? 0.15 : east - 0.15, y0), new(east / 2, y1), spring, rise, 0.22, 0.26, dark, until, half: true);
        // from the walls towards the pillars
        foreach (var p in Library.Pillars)
        {
            double wallAt = p.x < east / 2 ? 0.12 : east - 0.12, meet = p.x + (p.x < east / 2 ? -1 : 1) * (OuterArch + 0.15);
            Rib(bin, new(wallAt, p.y), new(2 * meet - wallAt, p.y), 4.9, 2.15, 0.26, 0.30, dark, until, half: true);
        }
        // the cells between the ribs: a pointed barrel along the room, crossed by a smaller one in every bay
        const int along = 14, up = 16;
        const double top = 1.30;
        for (int s = 0; s < 2; s++)
            for (int b = 0; b + 1 < bays.Length; b++)
            {
                double w = (bays[b + 1] - bays[b]) / 2;
                double Far(double t, double half) => half * (1 - Math.Cos(t)) / (1 - Math.Cos(top));
                Vector3d At(int i, int j)
                {
                    double t = top * j / up, x = Far(t, east / 2 + 0.05), u = i <= along / 2 ? top * i / (along / 2) : top * (along - i) / (along / 2), y = i <= along / 2 ? bays[b] + Far(u, w) : bays[b + 1] - Far(u, w);
                    double z = spring + 0.14 + Math.Max(rise * Math.Sin(t) / Math.Sin(top), 2.7 * Math.Sin(u) / Math.Sin(top));
                    return new(s == 0 ? x : east - x, y, z + 0.03 * StoneMason.Noise(x * 1.3, y * 1.3, 4));
                }
                for (int i = 0; i < along; i++)
                    for (int j = 0; j < up; j++)
                    {
                        Vector3d p = At(i, j), q = At(i + 1, j), r = At(i + 1, j + 1), v = At(i, j + 1);
                        var inward = new Vector3d(east / 2, (bays[b] + bays[b + 1]) / 2, 3) - p;
                        var c = Vary(Shade(LibraryStone, 0.80), 0.08);
                        bin.Tri(p, q, r, inward, c);
                        bin.Tri(p, r, v, inward, c);
                    }
            }
    }

    // ---------------------------------------------------------------- books

    /// <summary>A bookcase along a wall from a to b: frame, cornice, boards, and books that were taken out, laid down and never put back.</summary>
    private void Bookcase(Vector2d a, Vector2d b, Vector2d outward, double foot, double high, double deep, string cut = "", bool back = true) => Bookcase(On(a, b, outward), a.Distance(b), foot, high, deep, cut, back);

    private void Bookcase(Func<Vector3d, Vector3d> at, double wide, double foot, double high, double deep, string cut = "", bool back = true)
    {
        string wood = cut + "wood-dark-plain", cover = cut + "coat-leather";
        Vector3d Place(Vector3d p) => at(new(p.x, p.y + foot, p.z));
        const double side = 0.055, plinth = 0.34, cap = 0.16;
        if (back) Board(wood, Place, 0, 0, 0, wide, high - cap, 0.02, Shade(Shelf, 0.42));
        int columns = Math.Max(1, (int)Math.Round(wide / 1.05));
        double each = wide / columns;
        for (int c = 0; c <= columns; c++)
        {
            double x = Math.Clamp(each * c - side / 2, 0, wide - side);
            StoneMason.Block(Of(wood), Rect(x, 0, x + side, high - cap), 0, deep + 0.012, Vary(Shelf, 0.08), Carved(0.6, 0.008, 0.002, Place), mark++);
        }
        // the plinth with a panel in every column, the cornice in two steps
        for (int c = 0; c < columns; c++)
        {
            double x0 = each * c + side / 2, x1 = each * (c + 1) - side / 2;
            Board(wood, Place, x0, 0, 0, x1, plinth, deep - 0.02, Shelf);
            StoneMason.Block(Of(wood), Rect(x0 + 0.06, 0.08, x1 - 0.06, plinth - 0.05), deep - 0.04, deep + 0.006, Vary(Shelf, 0.10), Carved(0.6, 0.02, 0.002, Place), mark++);
        }
        StoneMason.Block(Of(wood), Rect(-0.03, high - cap, wide + 0.03, high - 0.07), 0, deep + 0.05, Vary(Shelf, 0.05), Carved(0.8, 0.02, 0.002, Place), mark++);
        StoneMason.Block(Of(wood), Rect(-0.06, high - 0.07, wide + 0.06, high), 0, deep + 0.09, Vary(Shelf, 0.05), Carved(0.8, 0.02, 0.002, Place), mark++);
        int rows = Math.Max(1, (int)Math.Round((high - cap - plinth) / 0.40));
        double row = (high - cap - plinth) / rows;
        for (int c = 0; c < columns; c++)
        {
            double x0 = each * c + side / 2, x1 = each * (c + 1) - side / 2;
            for (int r = 0; r < rows; r++)
            {
                double z = plinth + row * r;
                Board(wood, Place, x0, z - 0.012, 0, x1, z + 0.018, deep, Shelf);
                Row(cover, Place, x0 + 0.01, x1 - 0.01, z + 0.018, row - 0.06, deep);
            }
        }
    }

    /// <summary>One board full of books, with gaps, some leaning, some lying.</summary>
    private void Row(string cover, Func<Vector3d, Vector3d> place, double x0, double x1, double z, double room, double deep)
    {
        double x = x0;
        // sets of the same binding stand together
        int set = 0;
        Color own = Leathers[0];
        double tall = room * 0.8;
        while (x < x1 - 0.03)
        {
            if (set-- <= 0) (set, own, tall) = (2 + rng.Next(6), Leathers[rng.Next(Leathers.Length)], room * (0.60 + 0.36 * rng.NextDouble()));
            double fate = rng.NextDouble(), w = 0.026 + 0.034 * rng.NextDouble(), h = tall * (0.97 + 0.05 * rng.NextDouble()), d = deep - 0.03 - 0.05 * rng.NextDouble();
            if (fate < 0.022) { x += 0.05 + 0.16 * rng.NextDouble(); continue; }
            if (fate < 0.045 && x1 - x > 0.30)
            {
                // a pile
                double top = z;
                for (int i = 0; i < 2 + rng.Next(3) && top < z + room - 0.06; i++)
                {
                    double t = 0.028 + 0.025 * rng.NextDouble(), wide = 0.20 + 0.05 * rng.NextDouble();
                    Book(cover, place, x + 0.02 * rng.NextDouble(), top, x + wide, top + t, d - 0.02, Leathers[rng.Next(Leathers.Length)], lies: true);
                    top += t;
                }
                x += 0.27;
                continue;
            }
            if (x + w > x1) break;
            double lean = fate > 0.965 ? 0.10 + 0.08 * rng.NextDouble() : 0;
            if (lean > 0 && x + w + h * lean > x1) lean = 0;
            Book(cover, place, x, z, x + w - 0.003, z + h, d, own, lean: lean * h);
            x += w + lean * h * 0.55;
        }
    }

    /// <summary>The back of a book, a little round, with two bands of worn gold; its other sides only where they can be seen.</summary>
    private void Book(string cover, Func<Vector3d, Vector3d> place, double x0, double z0, double x1, double z1, double d, Color c, double lean = 0, bool lies = false)
    {
        var bin = Of(cover);
        c = Vary(c, 0.14);
        var o = place(Vector3d.Zero);
        Vector3d Way(double x, double y, double z) => place(new(x, y, z)) - o;
        Vector3d P(double u, double v, double z) => place(new(x0 + (x1 - x0) * u + lean * v, z0 + (z1 - z0) * v, z));
        void Quad(Vector3d a, Vector3d b, Vector3d e, Vector3d f, Vector3d n, Color k) { bin.Tri(a, b, e, n, k); bin.Tri(a, e, f, n, k); }
        double round = 0.010;
        if (lies)
        {
            Quad(P(0, 0, d), P(1, 0, d), P(1, 1, d), P(0, 1, d), Way(0, 0, 1), c);
            Quad(P(0, 1, d - 0.17), P(1, 1, d - 0.17), P(1, 1, d), P(0, 1, d), Way(0, 1, 0), c);
            Quad(P(1, 0, d - 0.17), P(1, 1, d - 0.17), P(1, 1, d), P(1, 0, d), Way(1, 0, 0), Shade(c, 0.9));
            return;
        }
        Quad(P(0, 0, d - round), P(0.5, 0, d), P(0.5, 1, d), P(0, 1, d - round), Way(-0.4, 0, 1), c);
        Quad(P(0.5, 0, d), P(1, 0, d - round), P(1, 1, d - round), P(0.5, 1, d), Way(0.4, 0, 1), Shade(c, 0.92));
        // the tops of the pages
        Quad(P(0, 1, d - 0.15), P(1, 1, d - 0.15), P(1, 1, d - round), P(0, 1, d - round), Way(0, 1, 0), new Color(0.50f, 0.45f, 0.36f));
        if (lean > 0) Quad(P(1, 0, d - 0.15), P(1, 1, d - 0.15), P(1, 1, d - round), P(1, 0, d - round), Way(1, 0, 0), Shade(c, 0.85));
        if (x1 - x0 < 0.034) return;
        foreach (double v in new[] { 0.16, 0.80 }) Quad(P(0.02, v, d + 0.002), P(0.98, v, d + 0.002), P(0.98, v + 0.035, d + 0.002), P(0.02, v + 0.035, d + 0.002), Way(0, 0, 1), Vary(new Color(0.62f, 0.50f, 0.28f), 0.15));
    }

    private void LibraryShelves()
    {
        const double back = Library.Depth, east = Library.Width, front = 0.42;
        Vector2d south = new(0, -1);
        // north, under the gallery
        Bookcase(new(0.15, back - 0.12), new(3.45, back - 0.12), south, 0, 3.05, front);
        Bookcase(new(16.55, back - 0.12), new(east - 0.15, back - 0.12), south, 0, 3.05, front);
        // the bookcase that is a door: it has swung out by a hand's breadth
        double turn = 0.24, wide = 1.62;
        Vector2d hinge = new(Library.BookcaseX - 0.78, back - 0.03), along = new(Math.Cos(turn), -Math.Sin(turn)), face = new(-Math.Sin(turn), -Math.Cos(turn));
        Bookcase(On(hinge, hinge + along * wide, face), wide, 0.02, 2.72, 0.27);
        // the two that divide the aisle from the room, back to back
        foreach (var (y0, y1) in Library.Shelves)
        {
            double x0 = Library.ShelfWest, x1 = Library.ShelfEast, mid = (x0 + x1) / 2, inset = 0.03;
            Bookcase(new(mid, y0 + 0.10), new(mid, y1 - 0.10), new(1, 0), 0, 2.62, (x1 - x0) / 2 - inset, "cut:");
            Bookcase(new(mid, y1 - 0.10), new(mid, y0 + 0.10), new(-1, 0), 0, 2.62, (x1 - x0) / 2 - inset, "cut:");
            // the ends that look at the picture: panels with a pointed arch
            foreach (var (y, o) in new[] { (y0, -1.0), (y1, 1.0) })
            {
                var end = On(o < 0 ? new Vector2d(x0, y + 0.10) : new(x1, y - 0.10), o < 0 ? new Vector2d(x1, y + 0.10) : new(x0, y - 0.10), new Vector2d(0, o));
                double w = x1 - x0;
                Board("cut:wood-dark", end, 0.01, 0, -0.02, w - 0.01, 2.5, 0.03, OakWood);
                foreach (var f in Minus(new[] { Rect(0.02, 0, w - 0.02, 2.48) }, new[] { Pointed(w / 2, 0.29, 0.30, 1.75), Rect(-1, -1, 0, 0) })) StoneMason.Block(Of("cut:wood-dark"), f, 0.03, 0.075, Vary(OakWood, 0.05), Carved(0.4, 0.016, 0.002, end), mark++);
            }
        }
        // against the west wall in the aisle, and on the low gallery
        Bookcase(new(0.02, 6.1), new(0.02, 10.6), new(1, 0), 0, 3.0, 0.26, "cut:");
        Bookcase(new(east - 0.02, 9.7), new(east - 0.02, 5.3), new(-1, 0), Library.GalleryHeight, 2.6, 0.27, "cut:");
        // upstairs
        Bookcase(new(0.12, back - 0.05), new(2.7, back - 0.05), south, Upper, 2.5, 0.34);
        Bookcase(new(3.75, back - 0.05), new(5.0, back - 0.05), south, Upper, 2.3, 0.34);
        Bookcase(new(14.6, back - 0.05), new(16.4, back - 0.05), south, Upper, 2.5, 0.34);
        Bookcase(new(17.3, back - 0.05), new(east - 0.1, back - 0.05), south, Upper, 2.5, 0.34);
        foreach (var (y0, y1) in new[] { (2.2, 5.1), (7.3, 8.5), (13.9, 16.4) }) Bookcase(new(0.05, y0), new(0.05, y1), new(1, 0), Upper, 2.5, 0.36);
        foreach (var (y0, y1) in new[] { (16.2, 13.6), (13.3, 11.7) }) Bookcase(new(east - 0.05, y0), new(east - 0.05, y1), new(-1, 0), Upper, 2.5, 0.36);
    }

    // ---------------------------------------------------------------- the upper gallery and the winding stair

    private void UpperGallery()
    {
        const double back = Library.Depth, east = Library.Width, thick = 0.26, west0 = 5.0;
        // boards across, a beam along the edge
        void Boards(double x0, double y0, double x1, double y1, bool alongX, string skin)
        {
            for (double t = alongX ? x0 : y0; t < (alongX ? x1 : y1) - 0.02; t += 0.31)
            {
                double u = Math.Min(t + 0.302, alongX ? x1 : y1);
                Board(skin, p => p, alongX ? t : x0, alongX ? y0 : t, Upper - 0.06, alongX ? u : x1, alongX ? y1 : u, Upper, Timber, 0.14);
            }
        }
        const string near = "cut:wood-dark", far = "wood-dark";
        Boards(0, UpperNorth, east, back, true, far);
        Boards(0, west0, UpperWest, UpperNorth, false, near);
        Boards(UpperEast, Library.WallNorth, east, UpperNorth, false, near);
        // joists below
        for (double x = 0.6; x < east; x += 0.95) if (x is < Library.BreastWest - 0.2 or > Library.BreastEast + 0.2) Board(far, p => p, x - 0.07, UpperNorth, Upper - 0.20, x + 0.07, back, Upper - 0.06, Shade(Timber, 0.75));
        for (double y = west0 + 0.4; y < UpperNorth; y += 0.95) Board(near, p => p, 0, y - 0.07, Upper - 0.20, UpperWest, y + 0.07, Upper - 0.06, Shade(Timber, 0.75));
        for (double y = Library.WallNorth + 0.4; y < UpperNorth; y += 0.95) Board(near, p => p, UpperEast, y - 0.07, Upper - 0.20, east, y + 0.07, Upper - 0.06, Shade(Timber, 0.75));
        void Beam(Vector2d a, Vector2d b, Vector2d o, string skin) =>
            StoneMason.Block(Of(skin), Rect(-0.08, Upper - thick, a.Distance(b) + 0.08, Upper + 0.02), -0.12, 0.08, Vary(Timber, 0.05), Carved(0.5, 0.03, 0.006, On(a, b, o)), mark++);
        Beam(new(UpperWest, UpperNorth), new(UpperEast, UpperNorth), new(0, -1), far);
        Beam(new(UpperWest, west0), new(UpperWest, UpperNorth), new(1, 0), near);
        Beam(new(UpperEast, UpperNorth), new(UpperEast, Library.WallNorth), new(-1, 0), near);
        Beam(new(0, west0), new(UpperWest, west0), new(0, -1), near);
        TimberRail(new(UpperWest, UpperNorth), new(UpperEast, UpperNorth), Upper, far);
        TimberRail(new(UpperWest, west0), new(UpperWest, UpperNorth), Upper, near);
        TimberRail(new(UpperEast, UpperNorth), new(UpperEast, Library.WallNorth), Upper, near);
        Beam(new(UpperEast, Library.WallNorth), new(east, Library.WallNorth), new(0, -1), near);
        TimberRail(new(UpperEast, Library.WallNorth), new(east - 0.05, Library.WallNorth), Upper, near);
        TimberRail(new(0.1, west0), new(UpperWest, west0), Upper, near);
        // posts where the rules have shelves, with braces up to the beam; elsewhere brackets out of the wall
        double[] posts = Library.Shelves.SelectMany(s => new[] { s.South + 0.16, s.North - 0.16 }).ToArray();
        foreach (double y in posts)
        {
            StoneMason.Block(Of(near), Rect(UpperWest - 0.13, y - 0.13, UpperWest + 0.13, y + 0.13), 0, Upper - thick, Vary(Timber, 0.05), Carved(0.5, 0.025, 0.006), mark++);
            StoneMason.Block(Of(near), Rect(UpperWest - 0.19, y - 0.19, UpperWest + 0.19, y + 0.19), 0, 0.34, Vary(Timber, 0.05), Carved(0.5, 0.03, 0.006), mark++);
            foreach (int s in new[] { -1, 1 }) Brace(new(UpperWest, y, Upper - 0.95), new(UpperWest, y + s * 0.72, Upper - thick), near);
        }
        foreach (double x in new[] { 3.6, 5.85, 7.7, 11.8, 14.5, 16.4 }) Brace(new(x, back, Upper - 1.25), new(x, UpperNorth + 0.05, Upper - thick), far);
        foreach (double y in new[] { 11.2, 13.4, 15.6, 17.6 }) Brace(new(east, y, Upper - 1.15), new(UpperEast + 0.05, y, Upper - thick), near);
    }

    /// <summary>A curved timber from a lower point to a beam.</summary>
    private void Brace(Vector3d low, Vector3d high, string skin)
    {
        const int n = 5;
        var flat = new Vector2d(high.x - low.x, high.y - low.y);
        var corner = new Vector3d(low.x + flat.x * 0.25, low.y + flat.y * 0.25, high.z - (high.z - low.z) * 0.18);
        Vector2d side = flat.Normalized.Perp * 0.07;
        Vector3d At(double t) => low * ((1 - t) * (1 - t)) + corner * (2 * t * (1 - t)) + high * (t * t);
        var bin = Of(skin);
        for (int i = 0; i < n; i++)
        {
            Vector3d a = At(i / (double)n), b = At((i + 1) / (double)n), d = (b - a).Normalized, s = new(side.x, side.y, 0), up = s.Cross(d).Normalized * 0.085;
            var c = Vary(Timber, 0.05);
            Vector3d[] p = { a - s - up, a + s - up, a + s + up, a - s + up }, q = { b - s - up, b + s - up, b + s + up, b - s + up };
            for (int k = 0; k < 4; k++)
            {
                int l = (k + 1) % 4;
                var o = (p[k] + p[l]) / 2 - a;
                bin.Tri(p[k], p[l], q[l], o, c);
                bin.Tri(p[k], q[l], q[k], o, c);
            }
        }
    }

    /// <summary>The railing of the picture: slender posts that meet in pointed arches under a broad rail, stout posts every few metres.</summary>
    private void TimberRail(Vector2d a, Vector2d b, double z, string skin, double from = 0, double? to = null)
    {
        double len = a.Distance(b), end = to ?? len;
        var o = (b - a).Normalized.Perp;
        var flat = On(a, b, o);
        Vector3d Place(Vector3d p) => flat(new(p.x, p.y + z, p.z));
        var bin = Of(skin);
        int count = Math.Max(2, (int)Math.Round((end - from) / 0.27));
        double w = (end - from) / count;
        for (int i = 0; i < count; i++)
        {
            double x0 = from + w * i, x1 = x0 + w, x = (x0 + x1) / 2;
            foreach (var part in Minus(new[] { Rect(x0, UpperRail - 0.40, x1, UpperRail - 0.09) }, new[] { Pointed(x, w * 0.38, UpperRail - 0.7, UpperRail - 0.41) }))
                StoneMason.Block(bin, part, -0.022, 0.022, Vary(OakWood, 0.06), Carved(1, 0.006, 0, Place), mark++);
            Board(skin, Place, x0 - 0.020, 0.09, -0.020, x0 + 0.020, UpperRail - 0.38, 0.020, OakWood);
        }
        StoneMason.Block(bin, Rect(from, 0.02, end, 0.10), -0.06, 0.06, Vary(OakWood, 0.04), Carved(1, 0.015, 0.002, Place), mark++);
        StoneMason.Block(bin, Rect(from - 0.02, UpperRail - 0.10, end + 0.02, UpperRail), -0.085, 0.085, Vary(OakWood, 0.04), Carved(1, 0.025, 0.002, Place), mark++);
        int stout = Math.Max(1, (int)Math.Round((end - from) / 2.6));
        for (int i = 0; i <= stout; i++)
        {
            double x = from + (end - from) * i / stout;
            StoneMason.Block(bin, Rect(x - 0.095, -0.02, x + 0.095, UpperRail + 0.10), -0.095, 0.095, Vary(OakWood, 0.05), Carved(1, 0.02, 0.002, Place), mark++);
            StoneMason.Block(bin, Rect(x - 0.13, UpperRail + 0.10, x + 0.13, UpperRail + 0.17), -0.13, 0.13, Vary(OakWood, 0.05), Carved(1, 0.025, 0.002, Place), mark++);
        }
    }

    /// <summary>Black iron round a pole up to the gallery. A chain with a plate closes its foot.</summary>
    private void WindingStair()
    {
        var iron = Of("iron");
        var at = Library.WindingStair;
        const double r = Library.WindingRadius - 0.04, high = Upper;
        const int steps = 17;
        double Turn(double k) => -2.2 + k * 0.40;
        Vector3d P(double k, double far, double z) => new(at.x + Math.Cos(Turn(k)) * far, at.y + Math.Sin(Turn(k)) * far, z);
        var c = new Color(0.60f, 0.58f, 0.64f);
        Hunter3D.Ring(iron, new(at.x, at.y, 0.04), new(at.x, at.y, high + 1.35), 0.065, 0.055, c, 9);
        Hunter3D.Ring(iron, new(at.x, at.y, 0.04), new(at.x, at.y, 0.12), 0.20, 0.12, c, 9);
        Hunter3D.Ring(iron, new(at.x, at.y, high + 1.35), new(at.x, at.y, high + 1.50), 0.085, 0.02, c, 9);
        for (int k = 0; k < steps; k++)
        {
            double z = high * (k + 1) / steps;
            var tread = Poly(new Vector2d(at.x, at.y) + Way(Turn(k)) * 0.06, new Vector2d(at.x, at.y) + Way(Turn(k)) * r, new Vector2d(at.x, at.y) + Way(Turn(k + 0.55)) * r, new Vector2d(at.x, at.y) + Way(Turn(k + 1.08)) * r, new Vector2d(at.x, at.y) + Way(Turn(k + 1.08)) * 0.06);
            StoneMason.Block(iron, tread, z - 0.035, z, Vary(c, 0.06), Carved(0.3, 0.008, 0), mark++);
            // an openwork riser and a rod with a knob at the outside
            for (int i = 1; i <= 3; i++) Bar(iron, P(k, r * i / 3.4, z), P(k, r * i / 3.4, z - high / steps + 0.0), 0.008, c);
            Hunter3D.Ring(iron, P(k + 0.1, r, z - 0.05), P(k + 0.1, r, z + 0.95), 0.012, 0.012, c, 5);
            Hunter3D.Ring(iron, P(k + 0.6, r, z + 0.0), P(k + 0.6, r, z + 0.95 + high / steps * 0.5), 0.009, 0.009, c, 5);
            Hunter3D.Ring(iron, P(k + 0.1, r, z + 0.42), P(k + 0.1, r, z + 0.50), 0.024, 0.024, c, 6);
            // the hand rail and a second band below it
            for (int i = 0; i < 2; i++)
            {
                double u0 = k + 0.1 + i * 0.5, u1 = u0 + 0.5, z0 = z + high / steps * i * 0.5, z1 = z0 + high / steps * 0.5;
                Hunter3D.Ring(iron, P(u0, r, z0 + 0.95), P(u1, r, z1 + 0.95), 0.024, 0.024, c, 6);
                Hunter3D.Ring(iron, P(u0, r, z0 + 0.12), P(u1, r, z1 + 0.12), 0.012, 0.012, c, 5);
            }
        }
        // the chain across its foot
        Vector3d a = P(-0.2, r, 1.0), b = P(-2.6, r, 1.0);
        Hunter3D.Ring(iron, new(b.x, b.y, 0.04), new(b.x, b.y, 1.06), 0.02, 0.02, c, 6);
        for (int i = 0; i < 9; i++)
        {
            Vector3d Q(int k) => a + (b - a) * (k / 9.0) - new Vector3d(0, 0, 0.22 * (1 - Math.Pow(2 * k / 9.0 - 1, 2)));
            Hunter3D.Ring(iron, Q(i), Q(i + 1), 0.014, 0.014, c, 5);
        }
        static Vector2d Way(double t) => new(Math.Cos(t), Math.Sin(t));
    }

    // ---------------------------------------------------------------- the low gallery in the east

    private void LowGallery()
    {
        const double h = Library.GalleryHeight, x0 = Library.WallWest, x1 = Library.GalleryWest, y0 = Library.GallerySouth, y1 = Library.GalleryNorth, n = Library.WallNorth, east = Library.Width;
        const string wall1 = "cut:wood-dark";
        for (double y = y0; y < n - 0.02; y += 0.31) Board(wall1, p => p, x0, y, h - 0.06, east, Math.Min(y + 0.302, n), h, Timber, 0.14);
        // its walls: masonry with a timber edge
        Course(new(x0, n), new(x0, y0 - 0.4), new(-1, 0));
        Course(new(east, n), new(x0, n), new(0, 1));
        Course(new(x0, y0 - 0.4), new(east, y0 - 0.4), new(0, -1));
        void Course(Vector2d a, Vector2d b, Vector2d o)
        {
            var place = On(a, b, o);
            double len = a.Distance(b);
            for (int row = 0; row < 4; row++)
                for (double x = -0.35 * (row % 2); x < len; x += 0.78)
                {
                    double u0 = Math.Max(0, x), u1 = Math.Min(len, x + 0.77);
                    if (u1 - u0 < 0.06) continue;
                    StoneMason.Block(Of("cut:wall-stone-plain"), Rect(u0 + 0.004, row * 0.335, u1 - 0.004, (row + 1) * 0.335 - 0.008), -0.2, 0.015 + 0.02 * rng.NextDouble(), Vary(LibraryStone, 0.10), Carved(0.12, 0.022, 0.009, place), mark++);
                }
            StoneMason.Block(Of(wall1), Rect(-0.05, h - 0.17, len + 0.05, h + 0.02), -0.15, 0.07, Vary(Timber, 0.05), Carved(0.6, 0.03, 0.005, place), mark++);
        }
        // the railing with the gap in it
        double mid = (x0 + x1) / 2;
        Vector2d a1 = new(mid, y0), b1 = new(mid, n - 0.17);
        TimberRail(a1, b1, h, wall1, 0, Library.GapSouth - y0 - 0.12);
        TimberRail(a1, b1, h, wall1, Library.GapNorth - y0 + 0.12, b1.y - y0);
        TimberRail(new(mid, n - 0.17), new(east - 0.05, n - 0.17), h, wall1);
        // what is left of the broken piece: stumps, a rail that hangs down, splinters below
        var bin = Of(wall1);
        for (double y = Library.GapSouth + 0.16; y < Library.GapNorth - 0.1; y += 0.27)
        {
            double up = 0.08 + 0.22 * rng.NextDouble(), lean = -0.07 * rng.NextDouble();
            Vector3d foot = new(mid, y, h), tip = new(mid + lean, y + 0.05 * (rng.NextDouble() - 0.5), h + up);
            Hunter3D.Ring(bin, foot, tip, 0.026, 0.006, Vary(new Color(0.74f, 0.60f, 0.48f), 0.10), 4);
        }
        Beam(new(mid - 0.05, Library.GapNorth + 0.06, h + 0.86), new(x0 - 0.28, Library.GapNorth - 0.62, h - 0.42), 0.055);
        Beam(new(x0 - 0.42, Library.GapSouth - 0.5, 0.10), new(x0 - 0.10, Library.GapSouth + 0.75, 0.13), 0.05);
        Beam(new(x0 - 0.16, Library.GapNorth + 0.2, 0.10), new(x0 - 0.28, Library.GapNorth + 1.1, 0.10), 0.045);
        for (int i = 0; i < 26; i++)
        {
            Vector3d s = new(x0 - 0.05 - 0.55 * rng.NextDouble(), Library.GapSouth - 0.3 + 2.6 * rng.NextDouble(), 0.075);
            double t = rng.NextDouble() * 6.3, l = 0.05 + 0.16 * rng.NextDouble();
            Hunter3D.Ring(bin, s, s + new Vector3d(Math.Cos(t) * l, Math.Sin(t) * l, 0.02), 0.012, 0.002, Vary(new Color(0.72f, 0.58f, 0.46f), 0.2), 4);
        }
        void Beam(Vector3d a, Vector3d b, double r) => Hunter3D.Ring(bin, a, b, r, r * 0.8, Vary(OakWood, 0.1), 5);
    }

    // ---------------------------------------------------------------- what lies about

    private void LibraryThings()
    {
        var plain = Of("plain");
        var prints = new Prints();
        Color paper = new(0.62f, 0.57f, 0.45f);
        // loose pages: on the floor, more of them near the desk and the shelves
        void Page(Vector2d p, double z, double t, double s, Color c)
        {
            Vector2d u = new Vector2d(Math.Cos(t), Math.Sin(t)) * s, v = u.Perp * 0.70;
            Vector3d P(Vector2d q, double up) => new(q.x, q.y, z + up);
            double curl = 0.004 + 0.022 * rng.NextDouble();
            if (Prints.There)
            {
                prints.Sheet(rng.Next(16), P(p + u + v, curl * 0.6), P(p + u - v, 0), P(p - u - v, curl), P(p - u + v, 0), new(0, 0, 1), Shade(c, 1.45));
                return;
            }
            plain.Tri(P(p - u - v, curl), P(p + u - v, 0), P(p + u + v, curl * 0.6), new(0, 0, 1), c);
            plain.Tri(P(p - u - v, curl), P(p + u + v, curl * 0.6), P(p - u + v, 0), new(0, 0, 1), c);
            // lines of ink
            for (int i = 0; i < 4; i++)
            {
                Vector2d m = p - v * (0.55 - i * 0.36), e = u * (0.72 - 0.2 * rng.NextDouble());
                Vector2d thin = v.Normalized * 0.0045;
                plain.Tri(P(m - e - thin, curl + 0.003), P(m + e - thin, curl + 0.003), P(m + e + thin, curl + 0.003), new(0, 0, 1), new Color(0.24f, 0.18f, 0.14f));
                plain.Tri(P(m - e - thin, curl + 0.003), P(m + e + thin, curl + 0.003), P(m - e + thin, curl + 0.003), new(0, 0, 1), new Color(0.24f, 0.18f, 0.14f));
            }
        }
        var ring = sim.Level.OuterBoundary;
        bool Floor(Vector2d p) => ring.Contains(p) && !Library.OnGallery(p) && !whole.Values.Any(q => q.Outer.Contains(p) || q.Outer.DistanceSquared(p) < 0.03);
        double Free(Vector2d p) => Math.Min(Math.Sqrt(ring.DistanceSquared(p)), whole.Values.Min(q => Math.Sqrt(q.Outer.DistanceSquared(p))));
        for (int i = 0; i < 150; i++)
        {
            var p = i % 3 == 0 ? Library.Desk.Center + new Vector2d(5 * (rng.NextDouble() - 0.5), 4.5 * (rng.NextDouble() - 0.6)) : new Vector2d(19 * rng.NextDouble(), 1.4 + 17.6 * rng.NextDouble());
            if (!Floor(p) || Free(p) > 2.3) continue;
            Page(p, 0.078, rng.NextDouble() * 7, 0.14 + 0.04 * rng.NextDouble(), Vary(paper, 0.16));
        }
        // piles of books along the shelves and walls, where nobody can stand
        void Pile(Vector2d at, int many)
        {
            double z = 0.065, t = rng.NextDouble() * 3;
            for (int i = 0; i < many; i++)
            {
                double h = 0.035 + 0.035 * rng.NextDouble(), w = 0.13 + 0.05 * rng.NextDouble(), d = w * 0.72;
                t += (rng.NextDouble() - 0.5) * 0.7;
                Vector2d u = new(Math.Cos(t), Math.Sin(t));
                Vector3d Place(Vector3d p) => new(at.x + u.x * p.x - u.y * p.y, at.y + u.y * p.x + u.x * p.y, p.z);
                var c = Leathers[rng.Next(Leathers.Length)];
                Board("coat-leather", Place, -w, -d, z, w, d, z + 0.008, c);
                Board("plain", Place, -w + 0.012, -d + 0.012, z + 0.008, w, d - 0.012, z + h - 0.008, new Color(0.52f, 0.46f, 0.36f));
                Board("coat-leather", Place, -w, -d, z + h - 0.008, w, d, z + h, c);
                Board("coat-leather", Place, -w - 0.008, -d, z, -w + 0.006, d, z + h, c);
                z += h;
            }
        }
        foreach (var (x, y, many) in new[] { (4.0, 6.9, 9), (4.02, 7.3, 5), (4.0, 10.3, 7), (4.02, 13.3, 11), (4.0, 13.72, 6), (4.05, 16.6, 4), (2.72, 8.2, 8), (8.75, 16.1, 5), (8.72, 16.6, 8), (6.55, 16.2, 6), (11.75, 18.95, 7), (15.45, 9.6, 6), (15.42, 4.1, 5), (15.45, 3.7, 9), (19.3, 12.6, 9), (19.28, 13.0, 5), (16.2, 19.2, 7) }) Pile(new(x, y), many);
        // open books: on the floor beside the carpet, on the desk
        void Open(Vector3d at, double t, double s)
        {
            Vector2d u = new(Math.Cos(t), Math.Sin(t)), v = u.Perp;
            Vector3d P(double a, double b, double z) => new(at.x + (u.x * a + v.x * b) * s, at.y + (u.y * a + v.y * b) * s, at.z + z * s);
            foreach (int k in new[] { -1, 1 })
            {
                Color c = Vary(paper, 0.08);
                (double, double)[] line = { (0, 0.10), (0.12, 0.22), (0.45, 0.20), (0.95, 0.07) };
                for (int i = 0; i < 3; i++)
                {
                    var (a0, z0) = line[i];
                    var (a1, z1) = line[i + 1];
                    plain.Tri(P(k * a0, -0.68, z0), P(k * a1, -0.68, z1), P(k * a1, 0.68, z1), new(0, 0, 1), Shade(c, 0.8 + 0.1 * i));
                    plain.Tri(P(k * a0, -0.68, z0), P(k * a1, 0.68, z1), P(k * a0, 0.68, z0), new(0, 0, 1), Shade(c, 0.8 + 0.1 * i));
                    plain.Tri(P(k * a0, -0.68, 0), P(k * a1, -0.68, 0), P(k * a1, -0.68, z1), new(-v.x, -v.y, 0), Shade(c, 0.7));
                    plain.Tri(P(k * a0, -0.68, 0), P(k * a1, -0.68, z1), P(k * a0, -0.68, z0), new(-v.x, -v.y, 0), Shade(c, 0.7));
                }
                plain.Tri(P(0, -0.74, 0.02), P(k * 1.0, -0.74, 0.02), P(k * 1.0, 0.74, 0.02), new(0, 0, 1), Leathers[0]);
                plain.Tri(P(0, -0.74, 0.02), P(k * 1.0, 0.74, 0.02), P(0, 0.74, 0.02), new(0, 0, 1), Leathers[0]);
            }
        }
        foreach (var (x, y, t) in new[] { (4.55, 12.3, 0.4), (5.3, 15.3, 1.2), (10.4, 16.9, -0.3), (14.9, 12.6, 0.9), (14.6, 3.2, -0.5) }) Open(new(x, y, 0.07), t, 0.21);
        const double top = 0.80;
        Open(new(7.45, 16.25, top), 0.1, 0.20);
        for (int i = 0; i < 14; i++) Page(new(6.85 + 1.6 * rng.NextDouble(), 16.0 + 0.7 * rng.NextDouble()), top + 0.004 + 0.002 * i, 1.57 + rng.NextDouble() * 0.9, 0.11, Vary(paper, 0.14));
        // luggage at the right window, as in the picture
        void Trunk(Vector2d at, double turn, double w, double d, double z, double h, Color c)
        {
            Vector2d u = new(Math.Cos(turn), Math.Sin(turn));
            Vector3d Place(Vector3d p) => new(at.x + u.x * p.x - u.y * p.y, at.y + u.y * p.x + u.x * p.y, p.z);
            StoneMason.Block(Of("coat-leather"), Rect(-w / 2, -d / 2, w / 2, d / 2), z, z + h, c, Carved(0.2, 0.025, 0.004, Place), mark++);
            foreach (double k in new[] { -0.30, 0.30 }) StoneMason.Block(Of("wood-dark-plain"), Rect(w * k - 0.03, -d / 2 - 0.012, w * k + 0.03, d / 2 + 0.012), z - 0.002, z + h + 0.012, Shelf, Carved(1, 0.006, 0, Place), mark++);
            Hunter3D.Ring(Of("brass"), Place(new(0, -d / 2 - 0.005, z + h * 0.62)), Place(new(0, -d / 2 - 0.03, z + h * 0.62)), 0.035, 0.028, Clean, 6);
        }
        Trunk(new(14.95, 19.62), 0.06, 0.72, 0.42, 0.06, 0.46, new(0.58f, 0.36f, 0.24f));
        Trunk(new(15.72, 19.60), -0.10, 0.60, 0.38, 0.06, 0.36, new(0.44f, 0.24f, 0.20f));
        Trunk(new(15.0, 19.64), -0.12, 0.52, 0.32, 0.53, 0.24, new(0.36f, 0.34f, 0.26f));
        // sheets pinned to the wall between door and shelves, and on the chimney
        void Pinned(Func<Vector3d, Vector3d> place, double x, double y, double s)
        {
            double t = (rng.NextDouble() - 0.5) * 0.3, w = 0.12 * s, h = 0.17 * s;
            Vector3d P(double a, double b, double z) => place(new(x + a * Math.Cos(t) - b * Math.Sin(t), y + a * Math.Sin(t) + b * Math.Cos(t), 0.055 + z));
            var to = place(new(0, 0, 1)) - place(Vector3d.Zero);
            var c = Vary(paper, 0.16);
            Hunter3D.Ring(Of("brass"), P(0, h * 0.86, 0), P(0, h * 0.86, 0.02), 0.012, 0.012, Clean, 5);
            if (Prints.There)
            {
                prints.Sheet(rng.Next(16), P(-w, h, 0), P(w, h, 0), P(w, -h, 0.03), P(-w, -h, 0.012), to, Shade(c, 1.45));
                return;
            }
            plain.Tri(P(-w, h, 0), P(w, h, 0), P(w, -h, 0.03), to, c);
            plain.Tri(P(-w, h, 0), P(w, -h, 0.03), P(-w, -h, 0.012), to, c);
            for (int i = 0; i < 5; i++) Bar(plain, P(-w * 0.7, h * (0.6 - i * 0.28), 0.012 + i * 0.004), P(w * (0.3 + 0.4 * rng.NextDouble()), h * (0.6 - i * 0.28), 0.012 + i * 0.005), 0.003, new Color(0.25f, 0.19f, 0.15f));
        }
        var west = On(new(0, 0), new(0, Library.Depth), new(1, 0));
        foreach (var (y, z, s) in new[] { (11.55, 1.7, 1.2), (11.95, 1.95, 1.0), (12.1, 1.5, 1.1), (12.45, 1.8, 1.3), (12.75, 1.45, 0.9), (2.1, 1.6, 1.2), (2.45, 1.85, 1.0), (1.8, 1.95, 0.9) }) Pinned(west, y, z, s);
        // the trail of cold wax to the bookcase
        var trail = new MeshBin();
        var pools = new MeshBin();
        var dice = new Random(5);
        Vector2d from = new(11.6, 13.2), to2 = new(Library.BookcaseX + 0.62, Library.ShelvesNorth - 0.1);
        for (int i = 0; i < 30; i++)
        {
            double u = i / 29.0;
            var p = from + (to2 - from) * u + new Vector2d(0.55 * Math.Sin(u * 5.2) + 0.16 * (dice.NextDouble() - 0.5), 0.2 * (dice.NextDouble() - 0.5));
            double r = 0.018 + 0.030 * dice.NextDouble();
            var c = new Color(0.36f, 0.78f, 0.70f);
            for (int k = 0; k < 7; k++)
            {
                double t0 = k * Math.PI * 2 / 7, t1 = (k + 1) * Math.PI * 2 / 7;
                Vector3d Rim(double t, double far, double z) => new(p.x + Math.Cos(t) * far, p.y + Math.Sin(t) * far, z);
                trail.Tri(new(p.x, p.y, 0.092), Rim(t0, r, 0.079), Rim(t1, r, 0.079), new(0, 0, 1), c);
                pools.Tri(new(p.x, p.y, 0.080), Rim(t0, r * 6, 0.080), Rim(t1, r * 6, 0.080), new(0, 0, 1), new Color(Teal, 0.16f), new Color(Teal, 0), new Color(Teal, 0));
            }
        }
        Put(trail, glow);
        Put(pools, shine);
        // the tall mirror under its sheet, on the east wall north of the gallery
        if (prints.Mesh() is { } sheets) AddChild(sheets);
        LibraryStains();
        TallMirror(On(new(Library.Width, 15.3), new(Library.Width, 14.1), new(-1, 0)));
    }

    /// <summary>What damp, smoke and time have done to the stone, sparingly.</summary>
    private void LibraryStains()
    {
        Vector3d up = new(0, 0, 1), south = new(0, -1, 0), east = new(1, 0, 0), west = new(-1, 0, 0);
        const double mid = (Library.BreastWest + Library.BreastEast) / 2, front = Library.BreastSouth, back = Library.Depth, wide = Library.Width;
        // soot over the hearth and up the chimney
        Stains.Lay(this, "soot-torch", new(mid, front - 0.1, 2.35), south, up, 2.6, 2.2, 0.85, 0.30);
        Stains.Lay(this, "soot-torch", new(mid + 0.3, front, 5.6), south, up, -2.2, 3.2, 0.55);
        // rain has come in at the windows
        Stains.Lay(this, "lime-streaks", new(6.9, back, 6.3), south, up, 1.8, 2.8, 0.32);
        Stains.Lay(this, "lime-streaks", new(0, 10.0, 6.4), east, up, 2.0, 3.0, 0.32);
        Stains.Lay(this, "lime-streaks", new(wide, 11.6, 5.4), west, up, 2.0, 3.0, 0.32);
        Stains.Lay(this, "lime-streaks", new(Library.WallWest, 4.6, 1.0), west, up, 1.1, 1.2, 0.32);
        // moss where wall and floor meet
        Stains.Lay(this, "moss-corner", new(wide, 13.3, 0.75), west, up, 1.9, 1.6, 0.8);
        Stains.Lay(this, "moss-corner", new(0, 11.9, 0.70), east, up, 1.7, 1.5, 0.8);
        Stains.Lay(this, "moss-corner", new(Library.WallWest, 9.3, 0.60), west, up, 1.5, 1.2, 0.85);
        // the wall has settled
        Stains.Lay(this, "cracks-stone", new(Library.WallWest, 7.0, 0.85), west, up, 1.7, 1.5, 0.8);
        Stains.Lay(this, "cracks-stone", new(0, 3.2, 5.6), east, up, 2.6, 2.6, 0.7);
    }

    /// <summary>A tall glass in a carved frame, half hidden by a dust sheet.</summary>
    private void TallMirror(Func<Vector3d, Vector3d> place)
    {
        var whole1 = Rect(0, 0.10, 1.05, 2.25);
        foreach (var f in Minus(new[] { whole1 }, new[] { Rect(0.12, 0.24, 0.93, 2.11) })) StoneMason.Block(Of("wood-dark-plain"), f, 0.10, 0.22, Vary(OakWood, 0.05), Carved(0.3, 0.035, 0.004, place), mark++);
        Fill("brass", place, Rect(0.10, 0.22, 0.95, 2.13), 0.14, new Color(0.22f, 0.27f, 0.27f));
        var cloth = Of("plain");
        const int nx = 12, ny = 14;
        Vector3d P(int i, int k)
        {
            double u = i / (double)nx, low = 0.35 + 1.1 * Math.Pow(1 - u, 1.6), v = k / (double)ny, y = 2.32 - (2.32 - low) * v;
            return place(new(-0.05 + 1.18 * u, y, 0.24 + 0.05 * Math.Sin(i * 1.9) * (0.3 + v) + 0.02 * StoneMason.Noise(i * 0.7, k * 0.6, 8)));
        }
        var to = place(new(0, 0, 1)) - place(Vector3d.Zero);
        for (int i = 0; i < nx; i++)
            for (int k = 0; k < ny; k++)
            {
                var c = Shade(new Color(0.56f, 0.54f, 0.50f), 0.92 + 0.12 * Math.Sin(i * 1.9));
                cloth.Tri(P(i, k), P(i + 1, k), P(i + 1, k + 1), to, c);
                cloth.Tri(P(i, k), P(i + 1, k + 1), P(i, k + 1), to, c);
            }
    }

    private void LibraryFurniture()
    {
        var batch = new Furnishing.Batch();
        void Set(string name, double x, double y, double z, double turn = 0, double size = 1, double deep = 1, bool shadow = false) =>
            batch.Add(name, new Transform3D(Basis.FromEuler(new Vector3(0, (float)turn, 0)) * Basis.FromScale(new Vector3((float)size, (float)size, (float)(size * deep))), MeshBin.ToGodot(new Vector3d(x, y, z))), shadow);
        var desk = Library.Desk.Center;
        Set("writing-table", desk.x, desk.y, 0.05, size: 1.0, shadow: false);
        Set("globe", desk.x + 0.62, desk.y + 0.12, 0.80, size: 0.62);
        Set("typewriter", desk.x - 0.55, desk.y + 0.14, 0.80, turn: 0.2);
        Set("candelabrum", desk.x + 0.12, desk.y + 0.24, 0.80, size: 0.8);
        Set("armchair", Library.Armchair.x, Library.Armchair.y, 0.06, turn: -0.75);
        Set("clock", 16.95, Library.WallNorth + 0.26, 0.06, turn: Math.PI);
        Set("bust", 9.75, Library.BreastSouth - 0.17, 1.64, size: 0.62);
        Set("encyclopedia", 9.15, Library.BreastSouth - 0.16, 1.64);
        Set("chandelier", 9.75, 13.6, 5.6);
        var chain = new MeshBin();
        Hunter3D.Ring(chain, new(9.75, 13.6, 5.58), new(9.75, 13.6, 10.6), 0.018, 0.018, DarkIron, 6);
        Put(chain, Surfaces.Of("iron"));
        Triangles += batch.Commit(this);
    }

    // ---------------------------------------------------------------- light and air

    private void LibraryAir()
    {
        var dusk = Gloom.Dusk(new(9, -6, 7));
        (dusk.LightColor, dusk.LightEnergy) = (new Color(0.62f, 0.53f, 0.66f), dusk.LightEnergy * 1.5f);
        AddChild(dusk);
        AddChild(Gloom.Shafts(0, libraryWest, new(0.80, -0.16, -0.50), 9.0, 0.55f));
        // fog that seeps in at the windows, and the green lamps of the house
        foreach (var w in libraryNorthLow) AddChild(Gloom.Seep(new(w.Middle, 19.1, 1.9), 1.6f, 4.2f));
        foreach (var w in libraryNorthHigh) AddChild(Gloom.Seep(new(w.Middle, 18.8, 6.0), 1.5f, 4.4f));
        foreach (var w in libraryWest.Where((_, i) => i != 1)) AddChild(Gloom.Seep(new(0.8, w.Middle, 6.0), 1.2f, 4.0f));
        AddChild(Gloom.Roll(new(6.75, 19.0, 0.1), 2.8, 1.1, 0.8f));
        AddChild(Gloom.Roll(new(15.35, 19.0, 0.1), 2.8, 1.1, 0.8f));
        Lamp(new(UpperWest + 0.16, Library.Shelves[0].North - 0.16, 2.35), new(1, 0));
        Lamp(new(UpperWest + 0.16, Library.Shelves[1].South + 0.16, 2.35), new(1, 0));
        Lamp(new(Library.WallWest - 0.05, 4.3, 1.95), new(-1, 0));
        Lamp(new(Library.WallWest - 0.05, 9.3, 1.95), new(-1, 0));
        Lamp(new(UpperEast - 0.08, 13.0, Upper + 0.35), new(-1, 0));
        Lamp(new(UpperWest + 0.08, 15.0, Upper + 0.35), new(1, 0));
        Lamp(new(9.75 - 1.95, Library.BreastSouth - 0.02, 2.45), new(0, -1));
        // the cold light behind the bookcase
        AddChild(new OmniLight3D { Position = MeshBin.ToGodot(new Vector3d(Library.BookcaseX + 0.75, 19.2, 0.9)), LightColor = Teal, LightEnergy = StrongLight.Runs ? 1.4f : 0.6f, OmniRange = 2.6f, OmniAttenuation = 1.3f, LightVolumetricFogEnergy = 0, ShadowEnabled = false });
        AddChild(Picture.Dust(new CpuParticles3D
        {
            Amount = 180, Lifetime = 9, Preprocess = 9, Position = MeshBin.ToGodot(new Vector3d(9, 10.0, 2.6)), EmissionShape = CpuParticles3D.EmissionShapeEnum.Box, EmissionBoxExtents = new Vector3(8f, 2.4f, 8),
            Gravity = new Vector3(0.012f, -0.008f, 0), InitialVelocityMin = 0.02f, InitialVelocityMax = 0.10f, Direction = new Vector3(1, 0.3f, 0.2f), Spread = 90,
            Mesh = new QuadMesh { Size = new Vector2(0.011f, 0.011f) },
            MaterialOverride = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, AlbedoColor = new Color(0.86f, 0.90f, 0.62f, 0.35f) },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        }));

        void Lamp(Vector3d at, Vector2d outward)
        {
            var brass = new MeshBin();
            Vector3d o = new(outward.x, outward.y, 0), b = at + o * 0.16;
            Hunter3D.Ring(brass, at - o * 0.05, at + o * 0.02, 0.07, 0.06, Clean, 8);
            Hunter3D.Ring(brass, at, b, 0.016, 0.016, Clean, 6);
            Hunter3D.Ring(brass, b, b + new Vector3d(0, 0, 0.06), 0.03, 0.05, Clean, 8);
            Hunter3D.Ring(brass, b + new Vector3d(0, 0, 0.25), b + new Vector3d(0, 0, 0.29), 0.06, 0.02, Clean, 8);
            for (int i = 0; i < 4; i++) { double t = i * Math.PI / 2; Vector3d r = new(Math.Cos(t) * 0.052, Math.Sin(t) * 0.052, 0.06); Bar(brass, b + r, b + r + new Vector3d(0, 0, 0.20), 0.005, Clean); }
            Put(brass, Surfaces.Of("brass"));
            var flame = new MeshBin();
            Hunter3D.Ring(flame, b + new Vector3d(0, 0, 0.07), b + new Vector3d(0, 0, 0.12), 0.012, 0.028, new Color(0.62f, 0.86f, 0.34f), 6);
            Hunter3D.Ring(flame, b + new Vector3d(0, 0, 0.12), b + new Vector3d(0, 0, 0.21), 0.028, 0.002, new Color(0.80f, 0.98f, 0.52f), 6);
            Put(flame, glow);
            AddChild(Gloom.Seep(b + o * 0.15 + new Vector3d(0, 0, 0.15), 1.0f, 3.2f));
        }
    }
}
