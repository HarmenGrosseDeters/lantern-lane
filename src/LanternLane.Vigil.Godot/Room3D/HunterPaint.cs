using Godot;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// The drawing of the hunter, res://Characters/hunter/turnaround.png: front, left side and back beside each other, the whole figure each
/// time and equally tall, on a transparent or one-coloured ground. Each is laid on the body straight ahead: its height is taken as the
/// figure's height and the middle of the hat as the middle. Colours are carried on past the outline, so that a body that is a little
/// wider than the drawing still gets paint. Without the file the hunter wears the plain skins of <see cref="Surfaces"/>.
/// </summary>
public static class HunterPaint
{
    /// <summary><see cref="Scale"/> and <see cref="Offset"/> take (metres to the picture's right, metres up) to texture coordinates.</summary>
    public sealed record View(ImageTexture Picture, Vector2 Scale, Vector2 Offset);

    private const string Path = "res://Characters/hunter/turnaround.png";
    private static (View Front, View Side, View Back)? made;
    private static bool tried;

    public static (View Front, View Side, View Back)? Views(double height)
    {
        if (tried) return made;
        tried = true;
        if (!ResourceLoader.Exists(Path)) return null;
        var image = GD.Load<Texture2D>(Path).GetImage();
        if (image.IsCompressed()) image.Decompress();
        image.ClearMipmaps();
        image.Convert(Image.Format.Rgba8);
        int w = image.GetWidth(), h = image.GetHeight();
        var px = image.GetData();
        var inside = new bool[w * h];
        for (int i = 0; i < inside.Length; i++) inside[i] = px[4 * i + 3] > 128;
        if (inside.All(a => a)) KeyOut(px, inside, w, h);
        // the pixels along the outline are half ground: take them away, or it shows as a light rim on the body
        for (int round = 0; round < 4; round++)
        {
            var was = (bool[])inside.Clone();
            for (int i = w; i < was.Length - w; i++) inside[i] = was[i] && was[i - 1] && was[i + 1] && was[i - w] && was[i + w];
        }

        // the three figures are the three fullest runs of columns
        var runs = new List<(int From, int To, int Full)>();
        int start = -1, full = 0;
        for (int x = 0; x <= w; x++)
        {
            int n = x == w ? 0 : Enumerable.Range(0, h).Count(y => inside[y * w + x]);
            if (n > 2) { if (start < 0) start = x; full += n; }
            else if (start >= 0) { runs.Add((start, x, full)); (start, full) = (-1, 0); }
        }
        if (runs.Count < 3) { GD.PushWarning($"{Path}: {runs.Count} figures found, three are needed"); return null; }
        var three = runs.OrderByDescending(r => r.Full).Take(3).OrderBy(r => r.From).Select(r => Cut(px, inside, w, h, r.From, r.To, height)).ToArray();
        return made = (three[0], three[1], three[2]);
    }

    private static View Cut(byte[] sheet, bool[] all, int sheetWide, int h, int from, int to, double height)
    {
        int w = to - from;
        var px = new byte[w * h * 4];
        var inside = new bool[w * h];
        for (int y = 0; y < h; y++)
        {
            Array.Copy(sheet, 4 * (y * sheetWide + from), px, 4 * y * w, 4 * w);
            Array.Copy(all, y * sheetWide + from, inside, y * w, w);
        }

        int top = -1, bottom = -1;
        for (int y = 0; y < h; y++)
            if (Enumerable.Range(0, w).Any(x => inside[y * w + x])) { if (top < 0) top = y; bottom = y; }
        // the hat: the rows of the first tenth
        int left = w, right = 0;
        for (int y = top; y <= top + (bottom - top) / 14; y++)
            for (int x = 0; x < w; x++)
                if (inside[y * w + x]) { left = Math.Min(left, x); right = Math.Max(right, x); }

        Spread(px, inside, w, h);
        var spread = Image.CreateFromData(w, h, false, Image.Format.Rgba8, px);
        spread.GenerateMipmaps();
        double perMetre = (bottom + 1 - top) / height, centre = (left + right + 1) / 2.0;
        return new View(ImageTexture.CreateFromImage(spread), new Vector2((float)(perMetre / w), (float)(-perMetre / h)), new Vector2((float)(centre / w), (bottom + 1f) / h));
    }

    /// <summary>The ground is what can be reached from the border through colours close to the corner's.</summary>
    private static void KeyOut(byte[] px, bool[] inside, int w, int h)
    {
        var queue = new Queue<int>();
        void Try(int i)
        {
            if (!inside[i] || Math.Abs(px[4 * i] - px[0]) + Math.Abs(px[4 * i + 1] - px[1]) + Math.Abs(px[4 * i + 2] - px[2]) > 60) return;
            inside[i] = false;
            queue.Enqueue(i);
        }
        for (int x = 0; x < w; x++) { Try(x); Try((h - 1) * w + x); }
        for (int y = 0; y < h; y++) { Try(y * w); Try(y * w + w - 1); }
        while (queue.TryDequeue(out int i))
        {
            if (i % w > 0) Try(i - 1);
            if (i % w < w - 1) Try(i + 1);
            if (i >= w) Try(i - w);
            if (i < w * (h - 1)) Try(i + w);
        }
    }

    private static void Spread(byte[] px, bool[] inside, int w, int h)
    {
        var done = (bool[])inside.Clone();
        var queue = new Queue<int>(Enumerable.Range(0, w * h).Where(i => inside[i]));
        while (queue.TryDequeue(out int i))
            foreach (int j in new[] { i % w > 0 ? i - 1 : -1, i % w < w - 1 ? i + 1 : -1, i - w, i + w })
            {
                if (j < 0 || j >= w * h || done[j]) continue;
                done[j] = true;
                Array.Copy(px, 4 * i, px, 4 * j, 3);
                queue.Enqueue(j);
            }
    }
}
