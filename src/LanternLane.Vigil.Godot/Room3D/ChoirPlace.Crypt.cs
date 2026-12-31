using Godot;
using g3;
using static LanternLane.Vigil.Godot.Study.StudyGeometry;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// The crypt of the bell-ringer after docs/vigil/concepts/gothic/01-crypt.jpg: bare masonry, a chapel with stained glass in the north, lancets
/// with fog behind them, coffins in low niches, and brass works along the walls. Fighting floor, pillars and tomb come from the rules;
/// everything here stands behind the outline of the floor.
/// </summary>
public sealed partial class ChoirPlace
{
    private const double CryptWall = 6.9, CryptSpring = 3.9, ChapelDeep = 2.5, ChapelFloor = 0.36;
    private static readonly Vector2d chapel = new(11, 14);
    // along the wall: x in the north, y in the west, depth from the north in the east
    private static readonly Gloom.Lancet[] cryptNorth = { new(6.35, 0.62, 1.55, 3.00), new(15.65, 0.62, 1.55, 3.00) },
        cryptWest = { new(7.0, 0.66, 1.65, 3.10), new(2.3, 0.50, 2.70, 3.45), new(11.7, 0.50, 2.70, 3.45) };

    /// <summary>Floor and walls. Marks of heavy blows appear on these two.</summary>
    public static (ShaderMaterial Floor, ShaderMaterial Wall) CryptStone()
    {
        var wall = Surfaces.Of("wall-stone-plain", cutaway: true, tone: new Color(0.46f, 0.47f, 0.54f));
        // thick pillars: they open sooner and farther around a figure
        wall.SetShaderParameter("clear_from", 0.3f);
        wall.SetShaderParameter("clear_size", new Vector2(0.95f, 1.75f));
        return (Surfaces.Of("floor-slabs-plain", wet: 1, slabs: true), wall);
    }

    /// <summary>Darker than the rooms above: no evening light reaches down here.</summary>
    public static global::Godot.Environment CryptSky()
    {
        var air = Gloom.Air();
        air.AmbientLightEnergy *= StrongLight.Runs ? 0.45f : 4f;
        return air;
    }

    private void BuildCrypt()
    {
        CryptWalls();
        CryptChapel();
        CryptWorks();
        CryptSouth();
        CryptRubble();
        CryptVigil();
        foreach (var (skin, bin) in hall)
            Put(bin, skin switch
            {
                "plain" => stone, "glow" => glow, "outside" => Gloom.Outside(), "rib" => Surfaces.Of("wall-stone-plain", 0, cutaway: true),
                "step" => Surfaces.Of("floor-slabs-plain", 0.8f), "wall-stone" or "wall-stone-plain" => Surfaces.Of(skin, 0.12f), _ => Surfaces.Of(skin)
            });
        CryptAir();
        CryptStains();
        AddChild(cold);
    }

    private readonly ColdFlames cold = new();

    /// <summary>A low arched niche for a coffin.</summary>
    private static GeneralPolygon2d Niche(double middle) => Pointed(middle, 1.05, 0.10, 0.75);

    private void CryptWalls()
    {
        Vector2d nw = new(1, 14), ne = new(21, 14), outN = new(0, -1), outW = new(1, 0), outE = new(-1, 0);
        const double bare = -0.55, corner = 0.7071;
        // the walls go on behind each other at the slanted corners
        double[] northNiches = { 2.55, 19.45 }, westNiches = { 4.95, 9.05 }, eastNiches = { 14 - 4.95, 14 - 9.05 };
        var north = On(new(0, 14), new(22, 14), outN);
        var arch = Pointed(chapel.x, 1.55, 0, 2.05);
        Skin(new(0, 14), new(22, 14), outN, Rect(0.6, -0.3, 21.4, CryptWall), cryptNorth.Select(Opening).Concat(northNiches.Select(Niche)).Append(arch).ToList(), Gloom.Stone, thick: 0.95, blocks: 0.16, bareFrom: bare);
        foreach (var w in cryptNorth) Sill(north, w, outN);

        // west: three windows, the fog's light falls in through them
        var west = On(new(0, 0), new(0, 14), outW);
        Skin(new(0, 0), new(0, 14), outW, Rect(-4, -0.3, 13.4, CryptWall), cryptWest.Select(Opening).Concat(westNiches.Select(Niche)).ToList(), Gloom.Stone, thick: 0.95, blocks: 0.16, bareFrom: bare);
        foreach (var w in cryptWest) Sill(west, w, outW);

        // east: no window, the works of the bell
        var eastward = On(new(22, 14), new(22, 0), outE);
        Skin(new(22, 14), new(22, 0), outE, Rect(0.6, -0.3, 18, CryptWall), eastNiches.Select(Niche).ToList(), Gloom.Stone, thick: 0.95, blocks: 0.16, bareFrom: bare);

        Skin(new(-0.15, 12.85), new(1.15, 14.15), new(corner, -corner), Rect(0, -0.3, 1.84, CryptWall), Array.Empty<GeneralPolygon2d>(), Gloom.Stone, bareFrom: bare);
        Skin(new(20.85, 14.15), new(22.15, 12.85), new(-corner, -corner), Rect(0, -0.3, 1.84, CryptWall), Array.Empty<GeneralPolygon2d>(), Gloom.Stone, bareFrom: bare);

        foreach (double m in northNiches) Coffin(north, m, outN);
        foreach (double m in westNiches) Coffin(west, m, outW);
        foreach (double m in eastNiches) Coffin(eastward, m, outE);

        // half columns that take up the arches from the pillars, and ribs along the walls between them
        double[] columns = { 4.0, 8.7, 13.3, 18.0 }, rows = { 3.6, 10.4 };
        foreach (double x in columns) WallPier(new(x, 14), outN, 0, CryptSpring - 0.32, 0.30);
        foreach (double y in rows)
        {
            WallPier(new(0, y), outW, 0, CryptSpring - 0.32, 0.30);
            WallPier(new(22, y), outE, 0, CryptSpring - 0.32, 0.30);
        }
        var bin = Of("rib");
        var dark = Shade(Gloom.Carved, 0.86);
        double[] across = { 0.9, 4.0, 8.7, 13.3, 18.0, 21.1 }, along = { 0.2, 3.6, 10.4, 13.1 };
        for (int i = 0; i + 1 < across.Length; i++) Rib(bin, new(across[i], 13.9), new(across[i + 1], 13.9), CryptSpring, 2.6, 0.24, 0.32, dark, CryptWall);
        foreach (double x in new[] { 0.10, 21.9 })
            for (int i = 0; i + 1 < along.Length; i++) Rib(bin, new(x, along[i]), new(x, along[i + 1]), CryptSpring, 2.6, 0.24, 0.32, dark, CryptWall);
    }

    private void Sill(Func<Vector3d, Vector3d> place, Gloom.Lancet w, Vector2d outward)
    {
        Tracery(place, w, outward, 0.34);
        StoneMason.Block(Of("wall-stone-plain"), Rect(w.Middle - w.Half - 0.16, w.Foot - 0.16, w.Middle + w.Half + 0.16, w.Foot), -0.3, 0.14, Gloom.Carved, Carved(0.06, 0.04, 0.006, place), mark++);
    }

    /// <summary>The back of the niche and the coffin in it: a shaped box with a ridged lid and iron bands.</summary>
    private void Coffin(Func<Vector3d, Vector3d> place, double middle, Vector2d outward)
    {
        Fill("wall-stone", place, Niche(middle), -0.94, Shade(Gloom.Stone, 0.8));
        var carved = Of("wall-stone-plain");
        // seen from the front: sides, then the lid in two steps
        double half = 0.80 + 0.06 * rng.NextDouble(), turn = (rng.NextDouble() - 0.5) * 0.10;
        Vector3d Lie(Vector3d p) => place(new(middle + p.x + turn * p.z, 0.10 + p.y, p.z - turn * p.x));
        void Box(double w, double z0, double z1, double back, double front, double bevel) => StoneMason.Block(carved, Rect(-w, z0, w, z1), back, front, Vary(Gloom.Carved, 0.06), Carved(0.10, bevel, 0.006, Lie), mark++);
        Box(half + 0.06, 0, 0.09, -0.86, -0.06, 0.02);
        Box(half, 0.09, 0.50, -0.82, -0.12, 0.02);
        Box(half + 0.05, 0.505, 0.60, -0.86, -0.07, 0.03);
        Box(half - 0.10, 0.60, 0.71, -0.76, -0.18, 0.05);
        foreach (double k in new[] { -0.52, 0.0, 0.52 })
        {
            StoneMason.Block(Of("iron"), Rect(k * half - 0.03, 0.10, k * half + 0.03, 0.60), -0.12, -0.055, DarkIron, Carved(0.3, 0.008, 0, Lie), mark++);
            Hunter3D.Ring(Of("brass"), Lie(new(k * half, 0.32, -0.055)), Lie(new(k * half, 0.32, -0.035)), 0.045, 0.03, Clean, 7);
        }
        Candles(Lie(new(half * 0.4, 0.71, -0.4)), 3);
    }

    /// <summary>Burnt down candles. What still burns on them is cold (<see cref="ColdFlames"/>): only the lantern is warm.</summary>
    private void Candles(Vector3d at, int count, float energy = 1.5f, float reach = 2.7f)
    {
        var plain = Of("plain");
        var burning = new List<Vector3d>();
        for (int i = 0; i < count; i++)
        {
            var foot = at + new Vector3d(0.085 * (i - (count - 1) / 2.0) + 0.02 * rng.NextDouble(), 0.05 * (rng.NextDouble() - 0.5), 0);
            double high = 0.07 + 0.15 * rng.NextDouble();
            var wax = Vary(new Color(0.70f, 0.66f, 0.52f), 0.08);
            Hunter3D.Ring(plain, foot, foot + new Vector3d(0, 0, 0.02), 0.045, 0.030, wax, 7);
            Hunter3D.Ring(plain, foot, foot + new Vector3d(0, 0, high), 0.026, 0.024, wax, 7);
            Bar(plain, foot + new Vector3d(0, 0, high), foot + new Vector3d(0.004, 0, high + 0.025), 0.004, new Color(0.05f, 0.04f, 0.04f));
            if (i != count / 2) burning.Add(foot + new Vector3d(0.004, 0, high + 0.02));
        }
        cold.Light(burning, energy, reach);
    }

    /// <summary>Behind the arch in the middle of the north wall: steps, an altar with a small bell over it, and the window.</summary>
    private void CryptChapel()
    {
        double x = chapel.x, back = chapel.y + ChapelDeep;
        var place = On(new(0, chapel.y), new(22, chapel.y), new(0, -1));
        // the vault of the recess goes on from the arch to its back wall
        var ring = Pointed(x, 1.55, 0, 2.05).Outer;
        for (int i = 0; i < ring.VertexCount; i++)
        {
            Vector2d p = ring[i], q = ring[(i + 1) % ring.VertexCount];
            const int deep = 4;
            for (int k = 0; k < deep; k++)
            {
                double z0 = -0.9 - k * (ChapelDeep - 0.9) / deep, z1 = -0.9 - (k + 1) * (ChapelDeep - 0.9) / deep;
                var inside = place(new(x, 1.8, z0)) - place(new((p.x + q.x) / 2, (p.y + q.y) / 2, z0));
                var c = Vary(Shade(Gloom.Stone, 0.92), 0.05);
                Of("wall-stone").Tri(place(new(p.x, p.y, z0)), place(new(q.x, q.y, z0)), place(new(q.x, q.y, z1)), inside, c);
                Of("wall-stone").Tri(place(new(p.x, p.y, z0)), place(new(q.x, q.y, z1)), place(new(p.x, p.y, z1)), inside, c);
            }
        }
        const double half = 0.80, foot = 1.25, high = 2.84;
        var glass = Pointed(x, half, foot, foot + high - 2 * half * Math.Sin(Math.PI / 3));
        Skin(new(0, back), new(22, back), new(0, -1), Rect(x - 1.7, -0.1, x + 1.7, 5), new[] { glass }, Gloom.Stone, thick: 0.30, blocks: 0.2, bareFrom: -0.5);
        StainedGlass(new(x, back + 0.16, foot + high / 2), 2 * half, high);
        // steps and altar
        for (int i = 0; i < 3; i++)
            StoneMason.Block(Of("step"), Rect(x - 1.52, chapel.y + 0.10 + 0.32 * i, x + 1.52, back), -0.1, ChapelFloor * (i + 1) / 3, Vary(Shade(Gloom.Slab, 0.9), 0.06), Carved(0.12, 0.025, 0.006), mark++);
        var carved = Of("wall-stone-plain");
        StoneMason.Block(carved, Rect(x - 0.62, back - 0.85, x + 0.62, back - 0.25), ChapelFloor, ChapelFloor + 0.62, Gloom.Carved, Carved(0.08, 0.03, 0.008), mark++);
        StoneMason.Block(carved, Rect(x - 0.72, back - 0.93, x + 0.72, back - 0.18), ChapelFloor + 0.625, ChapelFloor + 0.74, Shade(Gloom.Carved, 1.05), Carved(0.08, 0.04, 0.006), mark++);
        Candles(new(x - 0.48, back - 0.6, ChapelFloor + 0.74), 3);
        Candles(new(x + 0.48, back - 0.6, ChapelFloor + 0.74), 3);
        // the small bell hangs in the arch
        var brass = Of("brass");
        Vector3d crown = new(x, chapel.y + 0.75, 3.36);
        foreach (var (z0, z1, r0, r1) in new[] { (0.0, 0.06, 0.05, 0.12), (0.06, 0.26, 0.12, 0.15), (0.26, 0.38, 0.15, 0.23), (0.38, 0.42, 0.24, 0.23) })
            Hunter3D.Ring(brass, crown - new Vector3d(0, 0, z0), crown - new Vector3d(0, 0, z1), r0, r1, Clean, 12);
        Bar(Of("iron"), crown, crown + new Vector3d(0, 0, 0.7), 0.014, DarkIron);
        Bar(Of("iron"), crown - new Vector3d(0, 0, 0.2), crown - new Vector3d(0, 0, 0.46), 0.022, DarkIron);
    }

    /// <summary>The painted window, lit from behind.</summary>
    private void StainedGlass(Vector3d middle, double wide, double high)
    {
        if (!ResourceLoader.Exists("res://Textures/stained-glass.png")) return;
        float bright = StrongLight.Runs ? 1.3f : 0.9f;
        AddChild(new MeshInstance3D
        {
            Mesh = new QuadMesh { Size = new Vector2((float)wide, (float)high) }, Position = MeshBin.ToGodot(middle), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            MaterialOverride = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoTexture = GD.Load<Texture2D>("res://Textures/stained-glass.png"), AlbedoColor = new Color(bright, bright, bright), DisableFog = true, TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic }
        });
    }

    /// <summary>A toothed wheel flat before a wall.</summary>
    private void Cog(Func<Vector3d, Vector3d> place, Vector2d at, double r, int teeth, double z = 0.06)
    {
        var rim = new List<Vector2d>();
        for (int i = 0; i < teeth; i++)
            foreach (var (part, far) in new[] { (0.0, 0.86), (0.18, 1.0), (0.48, 1.0), (0.66, 0.86) })
            {
                double t = (i + part) * 2 * Math.PI / teeth;
                rim.Add(at + new Vector2d(Math.Cos(t), Math.Sin(t)) * r * far);
            }
        var holes = Enumerable.Range(0, 5).Select(i => Disc(at + new Vector2d(Math.Cos(i * 1.2566), Math.Sin(i * 1.2566)) * r * 0.47, r * 0.19, 8)).ToList();
        foreach (var f in Minus(new[] { Poly(rim.ToArray()) }, holes)) StoneMason.Block(Of("brass"), f, z, z + 0.07, Clean, Carved(0.2, 0.012, 0, place), mark++);
        Hunter3D.Ring(Of("iron"), place(new(at.x, at.y, 0)), place(new(at.x, at.y, z + 0.13)), r * 0.13, r * 0.11, DarkIron, 8);
    }

    /// <summary>Pipes and wheels that once rang the bells.</summary>
    private void CryptWorks()
    {
        var brass = Of("brass");
        var eastward = On(new(22, 14), new(22, 0), new(-1, 0));
        Cog(eastward, new(7.0, 2.35), 0.62, 16);
        Cog(eastward, new(7.86, 1.72), 0.36, 10, 0.08);
        Cog(eastward, new(6.02, 1.66), 0.42, 12, 0.07);
        Pipe(brass, 0.10, new(21.80, 9.9, 0.05), new(21.80, 9.9, 3.2), new(21.80, 7.9, 3.2), new(21.80, 7.9, 2.75));
        Pipe(brass, 0.10, new(21.80, 4.1, 0.05), new(21.80, 4.1, 2.85), new(21.80, 6.2, 2.85), new(21.80, 6.2, 5.8));
        Pipe(brass, 0.07, new(21.84, 9.9, 2.4), new(21.84, 12.4, 2.4), new(21.84, 12.4, 5.8));
        Wheel(new(21.62, 4.1, 1.5), new(-1, 0, 0), 0.17);
        // west: one pipe under the high windows
        Pipe(brass, 0.10, new(0.20, 10.85, 5.8), new(0.20, 10.85, 2.35), new(0.20, 12.75, 2.35), new(0.20, 12.75, 0.05));
        Pipe(brass, 0.09, new(0.19, 3.15, 0.05), new(0.19, 3.15, 2.25), new(0.19, 1.2, 2.25), new(0.19, 1.2, 0.05));
        Cog(On(new(0, 0), new(0, 14), new(1, 0)), new(11.8, 1.45), 0.44, 12);
        // north, between the windows and the half columns
        var north = On(new(0, 14), new(22, 14), new(0, -1));
        Pipe(brass, 0.09, new(4.72, 13.81, 0.05), new(4.72, 13.81, 5.8));
        Pipe(brass, 0.09, new(17.28, 13.81, 0.05), new(17.28, 13.81, 3.35), new(19.2, 13.81, 3.35), new(19.2, 13.81, 5.8));
        Cog(north, new(19.95, 2.85), 0.40, 12);
        Cog(north, new(2.15, 3.05), 0.46, 13);
        Cog(north, new(2.86, 2.62), 0.28, 9, 0.08);
        Wheel(new(17.28, 13.63, 1.45), new(0, -1, 0), 0.17);
    }

    /// <summary>The side of the camera: a low kerb round the slanted corners and wet paving in front of it.</summary>
    private void CryptSouth()
    {
        foreach (var (a, b) in new[] { (new Vector2d(-0.4, 1.4), new Vector2d(1.0, 0)), (new Vector2d(1, 0), new Vector2d(21, 0)), (new Vector2d(21, 0), new Vector2d(22.4, 1.4)) })
        {
            var d = (b - a).Normalized;
            var o = new Vector2d(d.y, -d.x);
            int n = Math.Max(1, (int)Math.Round((b - a).Length / 1.4));
            for (int i = 0; i < n; i++)
            {
                Vector2d p = a + (b - a) * (i / (double)n) + d * 0.006, q = a + (b - a) * ((i + 1) / (double)n) - d * 0.006;
                StoneMason.Block(Of("wall-stone-plain"), Poly(p + o * 0.42, q + o * 0.42, q + o * 0.04, p + o * 0.04), -0.3, 0.20, Vary(Gloom.Stone, 0.08), Carved(0.1, 0.04, 0.012), mark++);
            }
        }
        for (int row = 0; row < 5; row++)
        {
            double y1 = -0.44 - row * 1.12, y0 = y1 - 1.11;
            for (double x = -4 + row % 2 * 0.8; x < east + 4; x += 1.55)
                StoneMason.Block(Of("step"), Rect(x + 0.008, y0, x + 1.542, y1), -0.3, 0.06 + 0.02 * rng.NextDouble(), Vary(Shade(Gloom.Slab, 0.9), 0.10), Carved(0.2, 0.025, 0.008), mark++);
        }
    }

    /// <summary>Candles where one sees who fights by them: on both ends of the tomb, and on the kerb before the camera, which light the near side of the figures.</summary>
    private void CryptVigil()
    {
        foreach (var tomb in whole.Values.Where(q => q.Bounds.Width > 2))
            foreach (int s in new[] { -1, 1 }) Candles(new(tomb.Bounds.Center.x + s * (tomb.Bounds.Width / 2 - 0.30), tomb.Bounds.Center.y - 0.2, 1.29), 3, 1.6f, 3.4f);
        foreach (double x in new[] { 3.0, 7.0, 11.0, 15.0, 19.0 }) Candles(new(x, -0.25, 0.20), 3, 1.1f, 4.6f);
    }

    /// <summary>Chips and broken stones close to walls and pillars, low enough to walk over.</summary>
    private void CryptRubble()
    {
        var ring = sim.Level.OuterBoundary;
        double Free(Vector2d p) => Math.Min(Math.Sqrt(ring.DistanceSquared(p)), whole.Values.Min(q => Math.Sqrt(q.Outer.DistanceSquared(p))));
        for (int i = 0; i < 1500; i++)
        {
            var p = new Vector2d(22 * rng.NextDouble(), 14 * rng.NextDouble());
            double s = 0.02 + 0.13 * Math.Pow(rng.NextDouble(), 3);
            if (!ring.Contains(p) || whole.Values.Any(q => q.Outer.Contains(p)) || Free(p) is < 0.03 or > 0.36) continue;
            StoneMason.Block(Of("wall-stone-plain"), Disc(p, s, 5, rng.NextDouble() * 6), 0, 0.06 + s * (0.6 + 0.8 * rng.NextDouble()), Vary(Gloom.Carved, 0.2), new StoneMason.Cut { Bevel = s * 0.3, Relief = 0, MaxArea = 1, Tilt = 0.35, AllSides = true }, mark++);
        }
    }

    /// <summary>The tomb in the middle: a plinth, a body with blind arches, a heavy lid with a brass cross. Its outline is that of the rules.</summary>
    private void Tomb(MeshBin bin, GeneralPolygon2d shape)
    {
        var box = shape.Bounds;
        foreach (var s in Offset(shape, 0.012))
        {
            StoneMason.Block(bin, s, 0, 0.20, Shade(Gloom.Carved, 0.92), Carved(0.05, 0.045, 0.010), 3500);
            StoneMason.Block(bin, s, 1.00, 1.20, Shade(Gloom.Carved, 1.05), Carved(0.05, 0.05, 0.008), 3501);
        }
        foreach (var s in Offset(shape, -0.09)) StoneMason.Block(bin, s, 0.20, 1.00, Shade(Gloom.Stone, 0.86), Carved(0.08, 0.02, 0.008), 3502);
        foreach (var s in Offset(shape, -0.16)) StoneMason.Block(bin, s, 1.20, 1.29, Gloom.Carved, Carved(0.08, 0.05, 0.008), 3503);
        foreach (var (a, b) in new[] { (box.Min, new Vector2d(box.Max.x, box.Min.y)), (new Vector2d(box.Max.x, box.Min.y), box.Max), (new Vector2d(box.Min.x, box.Max.y), box.Min) })
        {
            var d = (b - a).Normalized;
            var place = On(a, b, new Vector2d(d.y, -d.x));
            double len = (b - a).Length;
            int n = (int)Math.Round(len / 0.53);
            double w = len / n;
            foreach (var f in Minus(new[] { Rect(0.02, 0.20, len - 0.02, 1.0) }, Enumerable.Range(0, n).Select(i => Pointed((i + 0.5) * w, w * 0.36, 0.28, 0.58)).ToList()))
                StoneMason.Block(bin, f, -0.09, -0.01, Gloom.Carved, Carved(0.05, 0.02, 0.004, place), 3510);
        }
    }

    private void CryptAir()
    {
        AddChild(Gloom.Shafts(0, cryptWest, new(0.80, -0.10, -0.50), 7.5, 0.7f));
        // fog lies along the north and creeps out of the chapel
        AddChild(Gloom.Roll(new(chapel.x, 14.4, 0.1), 4.6, 1.9, 1.5f));
        AddChild(Gloom.Roll(new(4.6, 14.2, 0.1), 3.6, 1.3, 1.1f));
        AddChild(Gloom.Roll(new(17.4, 14.2, 0.1), 3.6, 1.3, 1.1f));
        AddChild(Gloom.Roll(new(0, 7.0, 0.1), 3.8, 1.3, 1.1f));
        AddChild(Gloom.Dusk(new(9, -6, 7)));
        AddChild(Gloom.Seep(new(chapel.x, 15.4, 2.3), 2.6f, 4.2f));
        AddChild(Gloom.Seep(new(chapel.x, 13.2, 2.6), 1.6f, 4.6f));
        foreach (var w in cryptNorth) AddChild(Gloom.Seep(new(w.Middle, 13.3, 2.6), 1.7f, 4.2f));
        AddChild(Gloom.Seep(new(0.7, 7.0, 2.6), 1.7f, 4.4f));
        AddChild(Gloom.Seep(new(0.7, 11.7, 3.2), 1.0f, 3.0f));
        AddChild(Gloom.Seep(new(0.7, 2.3, 3.2), 1.0f, 3.0f));
        AddChild(Gloom.Seep(new(2.3, 13.2, 2.6), 0.8f, 3.4f));
        AddChild(Gloom.Seep(new(19.6, 13.2, 2.6), 0.8f, 3.4f));
        AddChild(Gloom.Seep(new(21.2, 7.0, 2.4), 1.0f, 4.4f));
        AddChild(Picture.Dust(new CpuParticles3D
        {
            Amount = 160, Lifetime = 9, Preprocess = 9, Position = MeshBin.ToGodot(new Vector3d(11, 8.0, 2.2)), EmissionShape = CpuParticles3D.EmissionShapeEnum.Box, EmissionBoxExtents = new Vector3(10f, 2.0f, 6),
            Gravity = new Vector3(0.012f, -0.008f, 0), InitialVelocityMin = 0.02f, InitialVelocityMax = 0.10f, Direction = new Vector3(1, 0.3f, 0.2f), Spread = 90,
            Mesh = new QuadMesh { Size = new Vector2(0.011f, 0.011f) },
            MaterialOverride = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, AlbedoColor = new Color(0.86f, 0.90f, 0.62f, 0.35f) },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        }));
    }

    private void CryptStains()
    {
        Vector3d up = new(0, 0, 1), south = new(0, -1, 0), inWest = new(1, 0, 0), inEast = new(-1, 0, 0);
        foreach (var w in cryptNorth) Stains.Lay(this, "lime-streaks", new(w.Middle, 14, w.Foot - 0.75), south, up, 1.4, 1.5, 0.35);
        Stains.Lay(this, "lime-streaks", new(0, 7.0, 0.95), inWest, up, 1.5, 1.4, 0.35);
        Stains.Lay(this, "moss-corner", new(7.5, 14, 0.65), south, up, 1.6, 1.4, 0.8);
        Stains.Lay(this, "moss-corner", new(14.4, 14, 0.65), south, up, -1.6, 1.4, 0.8);
        Stains.Lay(this, "moss-corner", new(0, 6.2, 0.65), inWest, up, 1.6, 1.4, 0.8);
        Stains.Lay(this, "moss-corner", new(22, 6.6, 0.65), inEast, up, 1.6, 1.4, 0.8);
        Stains.Lay(this, "cracks-stone", new(15.6, 14, 4.8), south, up, 2.4, 2.2, 0.7);
        Stains.Lay(this, "cracks-stone", new(22, 9.0, 3.9), inEast, up, 2.4, 2.2, 0.7);
    }
}
