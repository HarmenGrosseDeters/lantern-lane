using Godot;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// The painted skins of the villa, one material for each name. Meshes need no texture coordinates: the picture is laid on from three
/// sides by the place in the room. A picture res://Textures/NAME.png is used if it is there; until then one is made here, so a room looks
/// the same whether the pictures have arrived or not, only plainer. The names with -plain are the skin of one stone or board without joints,
/// for things built stone by stone; the others show whole masonry, for large faces that never break. Relief and roughness come from the brightness of the picture.
/// The colours of the mesh tint it: 0.6 grey leaves it as it is.
/// </summary>
public static class Surfaces
{
    /// <summary>Wide and High: metres one picture covers. Depth: how strong its relief is. Dull: roughness of its bright parts. Metal: 0 or more.</summary>
    private sealed record Skin(double Wide, double High, float Depth, float Dull, float Metal, Color Base, Func<double, double, (double Height, double Tone, Color? Own)> Make);

    public static IEnumerable<string> Names => All.Keys;

    private static readonly Dictionary<string, Skin> All = new()
    {
        ["wall-stone"] = new(3, 3, 0.5f, 0.86f, 0, new(0.500f, 0.484f, 0.505f), (u, v) => { double c = Chips(u, v, 9), f = Cloud(u, v, 5); return (0.60 * c + 0.40 * Cloud(u, v, 24), 0.75 * f + 0.25 * c, null); }),
        ["wall-stone-plain"] = new(2, 2, 1.0f, 0.86f, 0, new(0.500f, 0.484f, 0.505f), (u, v) => { double c = Chips(u, v, 9), f = Cloud(u, v, 5); return (0.60 * c + 0.40 * Cloud(u, v, 24), 0.75 * f + 0.25 * c, null); }),
        ["floor-slabs"] = new(2, 2, 0.7f, 0.70f, 0, new(0.44f, 0.475f, 0.48f), (u, v) => { double f = Cloud(u, v, 4), g = Cloud(u, v, 40); return (0.55 * Chips(u, v, 6) + 0.45 * g, 0.8 * f + 0.2 * g, null); }),
        ["floor-slabs-plain"] = new(2, 2, 0.7f, 0.70f, 0, new(0.44f, 0.475f, 0.48f), (u, v) => { double f = Cloud(u, v, 4), g = Cloud(u, v, 40); return (0.55 * Chips(u, v, 6) + 0.45 * g, 0.8 * f + 0.2 * g, null); }),
        ["wood-dark"] = new(1, 1, 0.6f, 0.62f, 0, new(0.33f, 0.265f, 0.205f), (u, v) => { double g = Grain(u, v, 9); return (g, g, null); }),
        ["wood-dark-plain"] = new(1, 1, 0.6f, 0.62f, 0, new(0.33f, 0.265f, 0.205f), (u, v) => { double g = Grain(u, v, 9); return (g, g, null); }),
        ["cobbles"] = new(2, 2, 0.9f, 0.72f, 0, new(0.42f, 0.42f, 0.46f), (u, v) => (0.5 * Chips(u, v, 14) + 0.5 * Cloud(u, v, 30), Cloud(u, v, 6), null)),
        ["slate-roof"] = new(2, 2, 0.8f, 0.60f, 0, new(0.27f, 0.29f, 0.36f), (u, v) => { double s = Noise(u, v, 5, 60, 3); return (0.6 * s + 0.4 * Chips(u, v, 10), 0.5 * s + 0.5 * Cloud(u, v, 5), null); }),
        ["bricks-sooty"] = new(2, 2, 1.0f, 0.90f, 0, new(0.46f, 0.38f, 0.36f), (u, v) => { double c = Chips(u, v, 9), f = Cloud(u, v, 5); return (0.60 * c + 0.40 * Cloud(u, v, 24), 0.75 * f + 0.25 * c, null); }),
        ["plaster"] = new(2, 2, 0.35f, 0.92f, 0, new(0.58f, 0.55f, 0.52f), (u, v) => { double f = Cloud(u, v, 4), crack = Math.Clamp(Math.Abs(Cloud(u, v, 7) - 0.5) * 22, 0, 1); return (0.7 * crack + 0.3 * Cloud(u, v, 30), 0.75 * f + 0.25 * crack, null); }),
        ["iron"] = new(0.5, 0.5, 0.6f, 0.55f, 0.55f, new(0.20f, 0.20f, 0.22f), (u, v) => { double r = Math.Clamp((Cloud(u, v, 6) - 0.52) * 5, 0, 1); return (0.6 * Cloud(u, v, 26) + 0.4 * Chips(u, v, 16), 0.5 + 0.3 * r, r > 0.05 ? Mix(new(0.20f, 0.20f, 0.22f), new(0.30f, 0.16f, 0.09f), r) : null); }),
        ["brass"] = new(0.5, 0.5, 0.3f, 0.34f, 0.70f, new(0.68f, 0.47f, 0.20f), (u, v) => { double t = Cloud(u, v, 5); return (Cloud(u, v, 34), t, t < 0.42 ? Mix(new(0.68f, 0.47f, 0.20f), new(0.30f, 0.26f, 0.14f), Math.Min(1, (0.42 - t) * 6)) : null); }),
        ["parquet"] = new(2, 2, 0.4f, 0.62f, 0, new(0.40f, 0.26f, 0.16f), (u, v) => { double g = Grain(u, v, 14); return (g, 0.8 * g + 0.2 * Cloud(u, v, 3), null); }),
        ["books"] = new(1, 0.3, 1.4f, 0.66f, 0, new(0.34f, 0.18f, 0.12f), Spines),
        // what the hunter wears; these lie on by the body at rest, see SkinnedFigure
        ["coat-leather"] = new(0.5, 0.5, 0.6f, 0.60f, 0, new(0.56f, 0.38f, 0.25f), (u, v) => { double c = Cloud(u, v, 6), crease = Math.Clamp(Math.Abs(Cloud(u, v, 9) - 0.5) * 14, 0, 1); return (0.6 * crease + 0.4 * Cloud(u, v, 40), 0.7 * c + 0.3 * crease, null); }),
        ["hat-felt"] = new(0.3, 0.3, 0.3f, 0.90f, 0, new(0.44f, 0.31f, 0.22f), (u, v) => (Cloud(u, v, 40), 0.25 + 0.5 * Cloud(u, v, 5), null)),
        ["scarf-wool"] = new(0.3, 0.3, 0.8f, 0.95f, 0, new(0.82f, 0.77f, 0.66f), (u, v) => { double r = 0.5 + 0.5 * Math.Sin((u * 22 + 0.3 * Noise(u, v, 8, 8, 61)) * 2 * Math.PI); return (r, 0.3 + 0.4 * r, null); }),
        ["trousers-cloth"] = new(0.5, 0.5, 0.3f, 0.90f, 0, new(0.27f, 0.24f, 0.21f), (u, v) => (Cloud(u, v, 60), 0.3 + 0.4 * Cloud(u, v, 6), null)),
        ["hunter-face"] = new(0.155, 0.155, 0.3f, 0.70f, 0, new(0.80f, 0.60f, 0.46f), Face),
        // one picture is the whole carpet: it is not repeated, and the library lays it where the picture begins
        ["carpet"] = new(ChoirPlace.CarpetWide, ChoirPlace.CarpetHigh, 0.35f, 0.95f, 0, new(0.36f, 0.21f, 0.20f), Rug),
        ["chair-leather"] = new(0.5, 0.5, 0.6f, 0.45f, 0, new(0.34f, 0.12f, 0.10f), (u, v) => { double c = Cloud(u, v, 5), crease = Math.Clamp(Math.Abs(Cloud(u, v, 11) - 0.5) * 16, 0, 1); return (0.65 * crease + 0.35 * Cloud(u, v, 44), 0.65 * c + 0.35 * crease, null); }),
        ["curtain-velvet"] = new(1, 1, 0.3f, 0.95f, 0, new(0.20f, 0.15f, 0.21f), (u, v) => (Cloud(u, v, 50), 0.35 + 0.35 * Cloud(u, v, 5), null)),
        ["soil-moss"] = new(1, 1, 1.3f, 0.96f, 0, new(0.19f, 0.15f, 0.11f), (u, v) => { double m = Math.Clamp((Cloud(u, v, 5) - 0.46) * 5, 0, 1), g = Cloud(u, v, 44); return (0.5 * g + 0.5 * Chips(u, v, 18), g, Mix(new(0.19f, 0.15f, 0.11f), new(0.20f, 0.27f, 0.11f), m)); })
    };

    public static double Metres(string name) => All[name].Wide;

    private static readonly Dictionary<string, (ImageTexture Paint, ImageTexture Relief, Vector3 Mean)> made = new();

    /// <summary>False when a stand-in is shown.</summary>
    public static bool Painted(string name) => ResourceLoader.Exists($"res://Textures/{name}.png");

    private static readonly Dictionary<(string, float, bool, bool, Color), ShaderMaterial> materials = new();

    /// <summary>
    /// The material with this skin, one for each set of arguments however often it is asked for. <paramref name="wet"/> from 0 to 1: puddles and shine on whatever looks up. With
    /// <paramref name="cutaway"/> it opens in front of the figures like every wall. Floors whose slabs sink under a blow say <paramref name="slabs"/>.
    /// <paramref name="tone"/> darkens stone whose own colours were chosen for another room.
    /// </summary>
    public static ShaderMaterial Of(string name, float wet = 0, bool cutaway = false, bool slabs = false, Color? tone = null)
    {
        var k = tone ?? Colors.White;
        if (materials.TryGetValue((name, wet, cutaway, slabs, k), out var there)) return there;
        var skin = All[name];
        var t = Pictures(name);
        var m = Stage.Shade(slabs ? "painted_slabs" : "painted");
        m.SetShaderParameter("paint", t.Paint);
        m.SetShaderParameter("relief", t.Relief);
        m.SetShaderParameter("mean", t.Mean);
        // however bright a picture was painted, on average it comes out as bright as its stand-in
        double Bright(double r, double g, double b) => 0.21 * r + 0.72 * g + 0.07 * b;
        m.SetShaderParameter("gain", (float)(Bright(Math.Pow(skin.Base.R, 2.2), Math.Pow(skin.Base.G, 2.2), Math.Pow(skin.Base.B, 2.2)) / Bright(t.Mean.X, t.Mean.Y, t.Mean.Z)));
        m.SetShaderParameter("metres", new Vector2((float)skin.Wide, (float)skin.High));
        m.SetShaderParameter("depth", skin.Depth);
        m.SetShaderParameter("dull", skin.Dull);
        m.SetShaderParameter("metal", skin.Metal);
        m.SetShaderParameter("wet", wet);
        // patches of brick, tarnish and moss would be seen to return on a large face
        m.SetShaderParameter("scatter", name is "plaster" or "brass" or "iron" or "soil-moss" ? 1f : 0f);
        m.SetShaderParameter("cutaway", cutaway);
        m.SetShaderParameter("tone", new Vector3(k.R, k.G, k.B));
        return materials[(name, wet, cutaway, slabs, k)] = m;
    }

    /// <summary>Sets a parameter on every material handed out, eg "figures" (whom cutaway walls let through) or "painted" (with or without pictures).</summary>
    public static void Everywhere(string parameter, Variant value)
    {
        foreach (var m in materials.Values) m.SetShaderParameter(parameter, value);
    }

    /// <summary>
    /// The picture and its relief (red and green: slope across and down, 0.5 is flat; blue: height) for things that move. They need a shader with
    /// texture coordinates of their own, because the materials above would slide over them.
    /// </summary>
    public static (ImageTexture Paint, ImageTexture Relief, Vector3 Mean) Pictures(string name) => made.TryGetValue(name, out var t) ? t : made[name] = Load(name, All[name]);

    private static (ImageTexture, ImageTexture, Vector3) Load(string name, Skin skin)
    {
        Image paint;
        double[]? height = null;
        if (Painted(name))
        {
            paint = GD.Load<Texture2D>($"res://Textures/{name}.png").GetImage();
            if (paint.IsCompressed()) paint.Decompress();
            paint.ClearMipmaps();
            paint.Convert(Image.Format.Rgb8);
        }
        else (paint, height) = StandIn(skin);

        int w = paint.GetWidth(), h = paint.GetHeight();
        var px = paint.GetData();
        height ??= Heights(px, w, h);
        var bytes = new byte[w * h * 3];
        // how far the ground rises over a pixel, against its size in metres
        double sx = w / skin.Wide * 0.010, sy = h / skin.High * 0.010;
        Parallel.For(0, h, y =>
        {
            int up = (y + h - 1) % h * w, down = (y + 1) % h * w;
            for (int x = 0; x < w; x++)
            {
                double gx = (height[y * w + (x + 1) % w] - height[y * w + (x + w - 1) % w]) * 0.5 * sx, gy = (height[down + x] - height[up + x]) * 0.5 * sy;
                int k = (y * w + x) * 3;
                bytes[k] = Byte(0.5 + 0.5 * Math.Clamp(gx, -1, 1));
                bytes[k + 1] = Byte(0.5 + 0.5 * Math.Clamp(gy, -1, 1));
                bytes[k + 2] = Byte(height[y * w + x]);
            }
        });
        double r = 0, g = 0, b = 0;
        for (int i = 0; i < px.Length; i += 3 * 7) { r += Math.Pow(px[i] / 255.0, 2.2); g += Math.Pow(px[i + 1] / 255.0, 2.2); b += Math.Pow(px[i + 2] / 255.0, 2.2); }
        double n = Math.Ceiling(px.Length / 21.0);
        var relief = Image.CreateFromData(w, h, false, Image.Format.Rgb8, bytes);
        paint.GenerateMipmaps();
        relief.GenerateMipmaps();
        return (ImageTexture.CreateFromImage(paint), ImageTexture.CreateFromImage(relief), new Vector3((float)(r / n), (float)(g / n), (float)(b / n)));
    }

    /// <summary>Bright is high, but a large light or dark patch is only colour: what counts is the difference from the surroundings.</summary>
    private static double[] Heights(byte[] px, int w, int h)
    {
        var l = new double[w * h];
        for (int i = 0; i < l.Length; i++) l[i] = (0.3 * px[i * 3] + 0.59 * px[i * 3 + 1] + 0.11 * px[i * 3 + 2]) / 255;
        var wide = Blur(l, w, h, Math.Max(2, w / 24));
        var fine = Blur(l, w, h, 1);
        for (int i = 0; i < l.Length; i++) l[i] = Math.Clamp(0.5 + 1.6 * (fine[i] - wide[i]), 0, 1);
        return l;
    }

    private static double[] Blur(double[] a, int w, int h, int r)
    {
        double[] b = new double[a.Length], c = new double[a.Length];
        Parallel.For(0, h, y =>
        {
            double s = 0;
            for (int x = -r; x <= r; x++) s += a[y * w + (x + w) % w];
            for (int x = 0; x < w; x++) { b[y * w + x] = s / (2 * r + 1); s += a[y * w + (x + r + 1) % w] - a[y * w + (x - r + w) % w]; }
        });
        Parallel.For(0, w, x =>
        {
            double s = 0;
            for (int y = -r; y <= r; y++) s += b[(y + h) % h * w + x];
            for (int y = 0; y < h; y++) { c[y * w + x] = s / (2 * r + 1); s += b[(y + r + 1) % h * w + x] - b[(y - r + h) % h * w + x]; }
        });
        return c;
    }

    private static byte Byte(double v) => (byte)Math.Clamp((int)(v * 255 + 0.5), 0, 255);
    private static Color Mix(Color a, Color b, double t) => a.Lerp(b, (float)t);

    // ---------------------------------------------------------------- the stand-ins; all of them repeat without a seam

    private static (Image, double[]) StandIn(Skin skin)
    {
        int n = skin.Wide > 3 ? 1024 : 512;
        int h = skin.High < skin.Wide / 2 ? n / 2 : n;
        var px = new byte[n * h * 3];
        var height = new double[n * h];
        Parallel.For(0, h, y =>
        {
            for (int x = 0; x < n; x++)
            {
                var (z, tone, own) = skin.Make((x + 0.5) / n, (y + 0.5) / h);
                var c = own ?? skin.Base;
                double k = 0.62 + 0.76 * tone * (0.80 + 0.40 * z);
                int i = (y * n + x) * 3;
                (px[i], px[i + 1], px[i + 2]) = (Byte(c.R * k), Byte(c.G * k), Byte(c.B * k));
                height[y * n + x] = Math.Clamp(z, 0, 1);
            }
        });
        return (Image.CreateFromData(n, h, false, Image.Format.Rgb8, px), height);
    }

    private static double Hash(int a, int b, int c)
    {
        uint h = unchecked((uint)a * 374761393u + (uint)b * 668265263u + (uint)c * 2246822519u);
        h = unchecked((h ^ (h >> 13)) * 1274126177u);
        return ((h ^ (h >> 16)) & 0xffff) / 65535.0;
    }

    private static double Noise(double u, double v, int nu, int nv, int seed)
    {
        double x = u * nu, y = v * nv;
        int xi = (int)Math.Floor(x), yi = (int)Math.Floor(y);
        double fx = x - xi, fy = y - yi;
        fx = fx * fx * (3 - 2 * fx);
        fy = fy * fy * (3 - 2 * fy);
        double H(int i, int j) => Hash((i % nu + nu) % nu, (j % nv + nv) % nv, seed);
        return (H(xi, yi) * (1 - fx) + H(xi + 1, yi) * fx) * (1 - fy) + (H(xi, yi + 1) * (1 - fx) + H(xi + 1, yi + 1) * fx) * fy;
    }

    private static double Cloud(double u, double v, int n) => 0.50 * Noise(u, v, n, n, 1) + 0.27 * Noise(u, v, n * 2, n * 2, 2) + 0.15 * Noise(u, v, n * 4, n * 4, 3) + 0.08 * Noise(u, v, n * 8, n * 8, 4);

    /// <summary>Flat chips as a chisel leaves them, each tilted its own way.</summary>
    private static double Chips(double u, double v, int n)
    {
        double x = u * n + 0.5 * Noise(u, v, n, n, 11), y = v * n + 0.5 * Noise(u, v, n, n, 12), best = 9, z = 0;
        int xi = (int)Math.Floor(x), yi = (int)Math.Floor(y);
        for (int j = -1; j <= 1; j++)
            for (int i = -1; i <= 1; i++)
            {
                int a = ((xi + i) % n + n) % n, b = ((yi + j) % n + n) % n;
                double dx = x - (xi + i + Hash(a, b, 21)), dy = y - (yi + j + Hash(a, b, 22)), d = dx * dx + dy * dy;
                if (d >= best) continue;
                best = d;
                z = 0.5 + 0.35 * (Hash(a, b, 23) - 0.5) + 0.55 * (dx * (Hash(a, b, 24) - 0.5) + dy * (Hash(a, b, 25) - 0.5));
            }
        return z;
    }

    private static double Grain(double u, double v, int rings)
    {
        double bend = 0.10 * Noise(u, v, 3, 2, 31) + 0.03 * Noise(u, v, 6, 5, 32);
        double line = 0.5 + 0.5 * Math.Sin((u + bend) * rings * 2 * Math.PI);
        return 0.45 * line + 0.35 * Noise(u + bend, v, 90, 4, 33) + 0.20 * Noise(u, v, 160, 14, 34);
    }

    /// <summary>A stern face from the front, u to the right, v down: brows, eyes, the shadow of the nose, mouth, stubble.</summary>
    private static (double, double, Color?) Face(double u, double v)
    {
        double x = Math.Abs(u - 0.5), tone = 0.45 + 0.10 * Cloud(u, v, 6);
        double Oval(double cx, double cy, double rx, double ry) => Math.Pow((x - cx) / rx, 2) + Math.Pow((v - cy) / ry, 2);
        if (Oval(0.155, 0.41, 0.028, 0.022) < 1) return (0.3, 0.5, new Color(0.10f, 0.07f, 0.06f));
        if (Oval(0.155, 0.41, 0.072, 0.030) < 1) return (0.4, 0.5, new Color(0.74f, 0.66f, 0.60f));
        if (Math.Abs(v - (0.35 - 0.12 * (x - 0.1))) < 0.022 && x > 0.05 && x < 0.27) return (0.8, 0.5, new Color(0.20f, 0.13f, 0.09f));
        if (Math.Abs(v - 0.63) < 0.018 && x > 0.035 && x < 0.085) return (0.3, 0.5, new Color(0.50f, 0.32f, 0.26f));
        if (Math.Abs(v - 0.755 - 0.1 * x) < 0.018 && x < 0.13) return (0.35, 0.5, new Color(0.46f, 0.25f, 0.21f));
        if (v > 0.69 && Cloud(u, v, 60) > 0.40 - (v - 0.69)) return (0.5, tone, new Color(0.56f, 0.43f, 0.36f));
        return (0.5, tone, null);
    }

    /// <summary>A worn carpet: a border of three bands, a field with tendrils, a star in the middle.</summary>
    private static (double, double, Color?) Rug(double u, double v)
    {
        double worn = Cloud(u, v, 5), thread = 0.5 + 0.25 * Noise(u, v, 240, 180, 71) + 0.25 * Noise(u, v, 60, 45, 72);
        // counted in metres, folded to one quarter
        double x = Math.Abs(u - 0.5) * 6.5, y = Math.Abs(v - 0.5) * 4.875, edge = Math.Min(3.25 - x, 2.4375 - y);
        Color red = new(0.40f, 0.17f, 0.16f), night = new(0.22f, 0.18f, 0.24f), ochre = new(0.60f, 0.47f, 0.28f), violet = new(0.42f, 0.34f, 0.40f), c = red;
        double Wave(double a, double b) => Math.Sin(a * 9.0) * Math.Cos(b * 9.0) + 0.5 * Math.Sin((a + b) * 14);
        if (edge < 0.10) c = night;
        else if (edge < 0.15) c = ochre;
        else if (edge < 0.62) c = Math.Abs(Wave(x * 1.3, y * 1.3)) < 0.22 ? ochre : Wave(x * 1.3, y * 1.3) > 0.9 ? red : violet;
        else if (edge < 0.67) c = ochre;
        else if (edge < 0.80) c = Math.Sin((x + y) * 34) > 0 ? night : red;
        else
        {
            double r = Math.Sqrt(x * x + y * y * 1.7), turn = Math.Atan2(y * 1.3, x), star = 1.05 + 0.18 * Math.Cos(turn * 8);
            if (r < star * 0.34) c = Math.Cos(turn * 8 + r * 9) > 0 ? ochre : night;
            else if (r < star * 0.92) c = Math.Abs(Wave(x * 1.6, y * 1.6)) < 0.20 ? ochre : night;
            else if (r < star) c = ochre;
            else c = Math.Abs(Wave(x, y)) < 0.13 ? violet : Wave(x + 0.4, y) > 1.15 ? ochre : red;
        }
        // threadbare in patches: the colours fade to grey
        double bare = Math.Clamp((worn - 0.50) * 3.2, 0, 0.75);
        return (thread, 0.35 + 0.45 * thread, Mix(c, new Color(0.42f, 0.37f, 0.34f), bare));
    }

    /// <summary>A row of old books; it repeats sideways only.</summary>
    private static (double, double, Color?) Spines(double u, double v)
    {
        // widths that add up to the whole picture
        double at = 0, sum = 0;
        const int books = 26;
        for (int i = 0; i < books; i++) sum += 0.6 + 0.9 * Hash(i, 1, 51);
        for (int i = 0; i < books; i++)
        {
            double w = (0.6 + 0.9 * Hash(i, 1, 51)) / sum;
            if (u > at + w && i < books - 1) { at += w; continue; }
            double x = (u - at) / w, round = Math.Sqrt(Math.Max(0, 1 - Math.Pow(2 * x - 1, 2))), top = 0.05 + 0.22 * Hash(i, 2, 52);
            if (v < top) return (0.02, 0.10, new Color(0.05f, 0.04f, 0.04f));
            var c = (int)(Hash(i, 3, 53) * 5) switch { 0 => new Color(0.36f, 0.12f, 0.10f), 1 => new Color(0.16f, 0.22f, 0.18f), 2 => new Color(0.20f, 0.17f, 0.26f), 3 => new Color(0.42f, 0.30f, 0.16f), _ => new Color(0.30f, 0.19f, 0.12f) };
            double k = (v - top) / (1 - top);
            bool band = Math.Abs(k - 0.16) < 0.012 || Math.Abs(k - 0.30) < 0.012 || Math.Abs(k - 0.86) < 0.012;
            return (0.15 + 0.75 * round + (band ? 0.1 : 0), 0.35 + 0.45 * round + 0.2 * Cloud(u, v, 20), band ? new Color(0.62f, 0.47f, 0.20f) : c);
        }
        return (0, 0, null);
    }
}
