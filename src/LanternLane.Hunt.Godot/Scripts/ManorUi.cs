using System;
using System.Collections.Generic;
using System.IO;
using Godot;

namespace LanternLane.Hunt.Godot;

/// <summary>
/// Fonts, text with key caps, panels, icons and light textures shared by every screen of the villa.
/// Texts mark keys in square brackets, eg "Falle stellen mit [T]"; "[Linksklick]" and "[Rechtsklick]" become a mouse.
/// </summary>
public static class ManorUi
{
    public static readonly Color Gold = new(0.96f, 0.80f, 0.42f);
    public static readonly Color Cream = new(0.99f, 0.95f, 0.84f);
    public static readonly Color Ink = new(0.055f, 0.06f, 0.10f);
    public static readonly Color Cold = new(0.62f, 0.90f, 1.0f);
    public static readonly Color PaperInk = new(0.20f, 0.13f, 0.08f);

    public static Font Body { get; private set; } = ThemeDB.FallbackFont;
    public static Font Title { get; private set; } = ThemeDB.FallbackFont;
    /// <summary>Soft round light: white in the centre, fading to nothing at the rim.</summary>
    public static Texture2D Glow { get; private set; } = null!;
    /// <summary>Lantern beam: starts in the middle of the left edge and opens to the right.</summary>
    public static Texture2D Cone { get; private set; } = null!;
    /// <summary>Half opening angle painted into <see cref="Cone"/>.</summary>
    public const float ConeHalfAngle = 0.40f;

    private static readonly Dictionary<(Color, Color, int, int), StyleBoxFlat> panels = new();

    public static void Init()
    {
        if (Glow != null) return;
        var system = ThemeDB.FallbackFont;
        Body = LoadFont("Andika-Bold.ttf", system) ?? system;
        var title = LoadFont("GrenzeGotisch.ttf", system);
        Title = title == null ? Body : new FontVariation
        {
            BaseFont = title,
            VariationOpentype = new global::Godot.Collections.Dictionary { { "wght", 640 } }
        };
        ThemeDB.FallbackFont = Body;
        Glow = MakeGlow(192);
        Cone = MakeCone(384, 320);
    }

    public static string? FindArtFile(string relPath)
    {
        foreach (string p in new[]
        {
            Path.Combine(Path.GetDirectoryName(OS.GetExecutablePath()) ?? "", "Art", relPath),
            Path.Combine(AppContext.BaseDirectory, "Art", relPath),
            ProjectSettings.GlobalizePath("res://Art/" + relPath)
        })
            if (File.Exists(p)) return p;
        return null;
    }

    private static FontFile? LoadFont(string file, Font fallback)
    {
        string? path = FindArtFile("fonts/" + file);
        if (path == null) return null;
        var f = new FontFile();
        if (f.LoadDynamicFont(path) != Error.Ok) return null;
        f.Fallbacks = [fallback];
        return f;
    }

    private static ImageTexture MakeGlow(int n)
    {
        var data = new byte[n * n * 4];
        for (int y = 0; y < n; y++)
        for (int x = 0; x < n; x++)
        {
            float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
            float k = Math.Max(0f, 1f - dx * dx - dy * dy);
            Put(data, (y * n + x) * 4, k * k);
        }
        return ImageTexture.CreateFromImage(Image.CreateFromData(n, n, false, Image.Format.Rgba8, data));
    }

    private static ImageTexture MakeCone(int w, int h)
    {
        var data = new byte[w * h * 4];
        float tan = (float)Math.Tan(ConeHalfAngle);
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            float px = (x + 0.5f) / w, py = ((y + 0.5f) / h * 2f - 1f) * tan;
            float r = (float)Math.Sqrt(px * px + py * py);
            float side = 1f - Math.Abs((float)Math.Atan2(py, px)) / ConeHalfAngle;
            float edge = Smooth(Math.Clamp(side / 0.45f, 0f, 1f));
            float fall = Smooth(Math.Clamp((1f - r) / 0.55f, 0f, 1f)) * (0.55f + 0.45f * (1f - r));
            Put(data, (y * w + x) * 4, edge * fall);
        }
        return ImageTexture.CreateFromImage(Image.CreateFromData(w, h, false, Image.Format.Rgba8, data));
    }

    private static float Smooth(float t) => t * t * (3f - 2f * t);

    private static void Put(byte[] d, int i, float a)
    {
        d[i] = d[i + 1] = d[i + 2] = 255;
        d[i + 3] = (byte)Math.Round(Math.Clamp(a, 0f, 1f) * 255f);
    }

    // ---------------------------------------------------------------- light

    public static void DrawGlow(CanvasItem c, Vector2 p, float radius, Color col) => DrawGlow(c, p, radius, radius, col);

    public static void DrawGlow(CanvasItem c, Vector2 p, float rx, float ry, Color col) =>
        c.DrawTextureRect(Glow, new Rect2(p.X - rx, p.Y - ry, rx * 2f, ry * 2f), false, col);

    /// <param name="angle">Direction in world terms: 0 = right, positive = up.</param>
    public static void DrawCone(CanvasItem c, Vector2 origin, float angle, float range, float halfAngle, Color col)
    {
        float half = range * (float)Math.Tan(halfAngle * 1.25f);
        c.DrawSetTransform(origin, -angle, Vector2.One);
        c.DrawTextureRect(Cone, new Rect2(0, -half, range, half * 2f), false, col);
        c.DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
    }

    /// <summary>Draws a texture upright with its foot at <paramref name="foot"/>; flipping keeps the anchor in place.</summary>
    public static void DrawStanding(CanvasItem c, Texture2D tex, Vector2 foot, float height, float anchorX, bool flip, Color tint, float tilt = 0f, float stretch = 1f)
    {
        float w = height * tex.GetWidth() / Math.Max(1f, tex.GetHeight());
        c.DrawSetTransform(foot, tilt, new Vector2((flip ? -1f : 1f) / (float)Math.Sqrt(stretch), stretch));
        c.DrawTextureRect(tex, new Rect2(-w * anchorX, -height, w, height), false, tint);
        c.DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
    }

    // ---------------------------------------------------------------- panels

    public static void Panel(CanvasItem c, Rect2 r, Color fill, Color border, int radius = 14, int width = 2)
    {
        var key = (fill, border, radius, width);
        if (!panels.TryGetValue(key, out var sb))
        {
            if (panels.Count > 400) panels.Clear(); // fading colours create many variants
            sb = new StyleBoxFlat { BgColor = fill, BorderColor = border, AntiAliasing = true };
            sb.SetBorderWidthAll(width);
            sb.SetCornerRadiusAll(radius);
            panels[key] = sb;
        }
        c.DrawStyleBox(sb, r);
    }

    /// <summary>The painted boards "sign" and "sign_dark"; set once the pictures are loaded.</summary>
    public static readonly Dictionary<string, Texture2D> Boards = new();

    /// <summary>A painted wooden board of any width: the ends keep their shape, only the middle stretches.</summary>
    public static void Board(CanvasItem c, Rect2 r, string key, Color tint)
    {
        if (!Boards.TryGetValue(key, out var tex)) { Panel(c, r, new Color(0.34f, 0.22f, 0.13f, tint.A), new Color(0.10f, 0.06f, 0.04f, tint.A), 7, 3); return; }
        float tw = tex.GetWidth(), th = tex.GetHeight(), k = r.Size.Y / th, end = 44f;
        float mid = r.Size.X - 2f * end * k, src = Math.Min(tw - 2f * end, mid / k);
        c.DrawTextureRectRegion(tex, new Rect2(r.Position, end * k, r.Size.Y), new Rect2(0, 0, end, th), tint);
        c.DrawTextureRectRegion(tex, new Rect2(r.Position.X + end * k, r.Position.Y, mid, r.Size.Y), new Rect2(end, 0, src, th), tint);
        c.DrawTextureRectRegion(tex, new Rect2(r.End.X - end * k, r.Position.Y, end * k, r.Size.Y), new Rect2(tw - end, 0, end, th), tint);
    }

    public static float Quantize(float a) => (float)Math.Round(Math.Clamp(a, 0f, 1f) * 20f) / 20f;

    /// <summary>Old paper sheet with a dark edge, used by letters, map and album.</summary>
    public static void Paper(CanvasItem c, Rect2 r)
    {
        DrawGlow(c, r.GetCenter() + new Vector2(0, 14f), r.Size.X * 0.72f, r.Size.Y * 0.76f, new Color(0, 0, 0, 0.75f));
        Panel(c, r, new Color(0.93f, 0.86f, 0.70f), new Color(0.36f, 0.22f, 0.12f), 10, 5);
        DrawGlow(c, r.GetCenter(), r.Size.X * 0.55f, r.Size.Y * 0.60f, new Color(1f, 0.97f, 0.86f, 0.55f));
        Panel(c, r.Grow(-14f), new Color(0, 0, 0, 0), new Color(0.62f, 0.44f, 0.24f, 0.75f), 6, 2);
    }

    // ---------------------------------------------------------------- text

    public static float Width(Font f, string s, int size) => f.GetStringSize(s, HorizontalAlignment.Left, -1, size).X;

    public static void Text(CanvasItem c, Vector2 baseline, string s, int size, Color col, bool centered = false, Font? font = null, bool outline = false)
    {
        font ??= Body;
        if (centered) baseline.X -= Width(font, s, size) * 0.5f;
        if (outline) c.DrawStringOutline(font, baseline, s, HorizontalAlignment.Left, -1, size, Math.Max(4, size / 4), new Color(0.03f, 0.03f, 0.07f, col.A * 0.85f));
        c.DrawString(font, baseline, s, HorizontalAlignment.Left, -1, size, col);
    }

    private static List<(string Text, bool Key)> Split(string s)
    {
        var parts = new List<(string, bool)>();
        int i = 0;
        while (i < s.Length)
        {
            int a = s.IndexOf('[', i), b = a < 0 ? -1 : s.IndexOf(']', a);
            if (a < 0 || b < 0) { parts.Add((s[i..], false)); break; }
            if (a > i) parts.Add((s[i..a], false));
            parts.Add((s[(a + 1)..b], true));
            i = b + 1;
        }
        return parts;
    }

    public static float RichWidth(string s, int size)
    {
        float w = 0f;
        foreach (var (t, key) in Split(s)) w += key ? KeyWidth(t, size) + 6f : Width(Body, t, size);
        return w;
    }

    /// <summary>Draws text with key caps, vertically centred on <paramref name="mid"/>.</summary>
    public static void Rich(CanvasItem c, Vector2 mid, string s, int size, Color col, bool centered = false, bool dark = false)
    {
        if (centered) mid.X -= RichWidth(s, size) * 0.5f;
        float baseY = mid.Y + size * 0.36f;
        foreach (var (t, key) in Split(s))
        {
            if (key)
            {
                KeyCap(c, new Vector2(mid.X + 3f, mid.Y), t, size, col.A, dark);
                mid.X += KeyWidth(t, size) + 6f;
            }
            else
            {
                c.DrawString(Body, new Vector2(mid.X, baseY), t, HorizontalAlignment.Left, -1, size, col);
                mid.X += Width(Body, t, size);
            }
        }
    }

    public static List<string> Wrap(string s, int size, float maxWidth)
    {
        var lines = new List<string>();
        foreach (string para in s.Replace("\r", "").Split('\n'))
        {
            string line = "";
            foreach (string word in para.Split(' '))
            {
                string next = line.Length == 0 ? word : line + " " + word;
                if (line.Length > 0 && RichWidth(next, size) > maxWidth) { lines.Add(line); line = word; }
                else line = next;
            }
            lines.Add(line);
        }
        return lines;
    }

    /// <summary>Wraps like <see cref="Wrap"/>, but makes the lines about equally long, so that no single word is left on the last one.</summary>
    public static List<string> WrapEven(string s, int size, float maxWidth)
    {
        var best = Wrap(s, size, maxWidth);
        for (float w = maxWidth - 20f; best.Count > 1 && w > maxWidth * 0.45f; w -= 20f)
        {
            var next = Wrap(s, size, w);
            if (next.Count > best.Count) break;
            best = next;
        }
        return best;
    }

    private static bool IsMouse(string key) => key is "Linksklick" or "Rechtsklick";
    private static bool IsArrow(string key) => key is "←" or "→" or "↑" or "↓";

    public static float KeyWidth(string key, int size)
    {
        if (IsMouse(key)) return size * 1.05f;
        if (IsArrow(key)) return size * 1.5f;
        return Math.Max(size * 1.5f, Width(Body, key, (int)(size * 0.86f)) + size * 0.8f);
    }

    /// <summary>Key cap (or mouse) with its left edge at <paramref name="leftMid"/>.</summary>
    public static void KeyCap(CanvasItem c, Vector2 leftMid, string key, int size, float alpha = 1f, bool dark = false)
    {
        alpha = Quantize(alpha);
        float w = KeyWidth(key, size), h = size * 1.5f;
        if (IsMouse(key))
        {
            float mh = size * 1.55f;
            var r = new Rect2(leftMid.X, leftMid.Y - mh * 0.5f, w, mh);
            var line = dark ? new Color(0.20f, 0.13f, 0.08f, alpha) : new Color(0.10f, 0.10f, 0.14f, alpha);
            Panel(c, r, new Color(0.97f, 0.95f, 0.88f, alpha), line, (int)(w * 0.48f), 2);
            bool left = key == "Linksklick";
            var hot = new Color(0.90f, 0.32f, 0.20f, alpha);
            float cx = r.Position.X + w * 0.5f, top = r.Position.Y + 3f, mid = r.Position.Y + mh * 0.44f;
            float x0 = left ? r.Position.X + 3f : cx + 1f, x1 = left ? cx - 1f : r.End.X - 3f;
            float cut = w * 0.26f;
            c.DrawColoredPolygon(left
                ? [new(x0, mid), new(x0, top + cut), new(x0 + cut, top), new(x1, top), new(x1, mid)]
                : [new(x0, mid), new(x0, top), new(x1 - cut, top), new(x1, top + cut), new(x1, mid)], hot);
            c.DrawLine(new Vector2(cx, top - 1f), new Vector2(cx, mid), line, 2f);
            c.DrawLine(new Vector2(r.Position.X + 2f, mid), new Vector2(r.End.X - 2f, mid), line, 2f);
            return;
        }

        var box = new Rect2(leftMid.X, leftMid.Y - h * 0.5f, w, h);
        Panel(c, new Rect2(box.Position + new Vector2(0, 3f), box.Size), new Color(0.42f, 0.34f, 0.24f, alpha), new Color(0.12f, 0.09f, 0.07f, alpha), 7, 2);
        Panel(c, new Rect2(box.Position + new Vector2(0, -1f), box.Size - new Vector2(0, 2f)), new Color(0.98f, 0.94f, 0.84f, alpha), new Color(0.12f, 0.09f, 0.07f, alpha), 7, 2);
        var ink = new Color(0.14f, 0.10f, 0.08f, alpha);
        var m = box.GetCenter() + new Vector2(0, -2f);
        if (IsArrow(key))
        {
            float s = size * 0.36f;
            var d = key switch { "←" => Vector2.Left, "→" => Vector2.Right, "↑" => Vector2.Up, _ => Vector2.Down };
            Arrow(c, m, d, s, ink);
        }
        else
        {
            int ks = (int)(size * 0.86f);
            Text(c, new Vector2(m.X, m.Y + ks * 0.36f), key, ks, ink, centered: true);
        }
    }

    // ---------------------------------------------------------------- icons

    public static void Arrow(CanvasItem c, Vector2 m, Vector2 d, float s, Color col)
    {
        var n = new Vector2(-d.Y, d.X);
        c.DrawColoredPolygon([m + d * s, m + n * s * 0.9f, m - n * s * 0.9f], col);
        c.DrawLine(m, m - d * s, col, s * 0.66f);
    }

    public static void Star(CanvasItem c, Vector2 p, float r, Color col, float rot = 0f)
    {
        var pts = new Vector2[10];
        for (int i = 0; i < 10; i++)
        {
            float a = i * (float)Math.PI / 5f - (float)Math.PI / 2f + rot;
            pts[i] = p + new Vector2((float)Math.Cos(a), (float)Math.Sin(a)) * (i % 2 == 0 ? r : r * 0.46f);
        }
        c.DrawColoredPolygon(pts, col);
        c.DrawPolyline([.. pts, pts[0]], new Color(0.36f, 0.20f, 0.05f, col.A * 0.9f), Math.Max(1.4f, r * 0.11f), true);
    }

    public static void Flame(CanvasItem c, Vector2 p, float s, bool alive, double t)
    {
        float f = alive ? (float)Math.Sin(t * 9.0 + p.X) * 0.06f : 0f;
        Vector2[] Shape(float k, float dy) =>
        [
            p + new Vector2(0, -s * 1.30f * k * (1f + f) + dy), p + new Vector2(s * 0.42f * k, -s * 0.45f * k + dy),
            p + new Vector2(s * 0.62f * k, s * 0.15f * k + dy), p + new Vector2(s * 0.34f * k, s * 0.62f * k + dy),
            p + new Vector2(-s * 0.34f * k, s * 0.62f * k + dy), p + new Vector2(-s * 0.62f * k, s * 0.15f * k + dy),
            p + new Vector2(-s * 0.36f * k, -s * 0.35f * k + dy)
        ];
        var outer = Shape(1f, 0f);
        if (alive) DrawGlow(c, p, s * 2.2f, new Color(1f, 0.66f, 0.24f, 0.55f));
        c.DrawColoredPolygon(outer, alive ? new Color(1f, 0.58f, 0.16f) : new Color(0.16f, 0.17f, 0.24f, 0.85f));
        c.DrawPolyline([.. outer, outer[0]], alive ? new Color(0.40f, 0.14f, 0.04f) : new Color(0.40f, 0.43f, 0.55f, 0.8f), 2f, true);
        if (alive) c.DrawColoredPolygon(Shape(0.55f, s * 0.20f), new Color(1f, 0.92f, 0.56f));
    }

    public static void Lock(CanvasItem c, Vector2 p, float s)
    {
        c.DrawArc(p + new Vector2(0, -s * 0.35f), s * 0.52f, (float)Math.PI, (float)Math.PI * 2f, 14, new Color(0.10f, 0.09f, 0.08f), s * 0.42f, true);
        c.DrawArc(p + new Vector2(0, -s * 0.35f), s * 0.52f, (float)Math.PI, (float)Math.PI * 2f, 14, new Color(0.76f, 0.72f, 0.62f), s * 0.22f, true);
        Panel(c, new Rect2(p.X - s * 0.85f, p.Y - s * 0.35f, s * 1.7f, s * 1.35f), new Color(0.84f, 0.62f, 0.24f), new Color(0.24f, 0.14f, 0.05f), 5, 2);
        c.DrawCircle(p + new Vector2(0, s * 0.2f), s * 0.2f, new Color(0.18f, 0.10f, 0.04f));
        c.DrawLine(p + new Vector2(0, s * 0.2f), p + new Vector2(0, s * 0.62f), new Color(0.18f, 0.10f, 0.04f), s * 0.16f);
    }
}
