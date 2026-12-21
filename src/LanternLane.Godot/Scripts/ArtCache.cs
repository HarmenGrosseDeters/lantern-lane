using Godot;

namespace LanternLane.Godot;

/// <summary>
/// Loads shared Nano Banana painted art directly from sibling project image folders via Image.LoadFromFile
/// (no duplicated binary files committed to git and zero headless .import stalls).
/// Also synthesizes smooth radial light textures for real Godot PointLight2D nodes.
/// </summary>
public static class ArtCache
{
    private static readonly Dictionary<string, Texture2D?> Cache = new(StringComparer.Ordinal);
    private static Texture2D? radialLight;
    private static Texture2D? softConeLight;

    public static Texture2D? Get(string relativeFile)
    {
        if (Cache.TryGetValue(relativeFile, out var cached)) return cached;

        string[] roots =
        {
            ProjectSettings.GlobalizePath("res://Assets"),
            ProjectSettings.GlobalizePath("res://../LanternLane.Web/wwwroot/img"),
            ProjectSettings.GlobalizePath("res://../LanternLane.Platformer.Web/wwwroot/img"),
            ProjectSettings.GlobalizePath("res://../LanternLane.Poly.Web/wwwroot/img")
        };

        foreach (string root in roots)
        {
            string full = Path.Combine(root, relativeFile);
            if (!File.Exists(full)) continue;
            var img = Image.LoadFromFile(full);
            if (img == null || img.IsEmpty()) continue;
            var tex = ImageTexture.CreateFromImage(img);
            Cache[relativeFile] = tex;
            return tex;
        }

        Cache[relativeFile] = null;
        return null;
    }

    public static Texture2D GetRadialLight()
    {
        if (radialLight != null) return radialLight;
        const int size = 256;
        var img = Image.CreateEmpty(size, size, false, Image.Format.Rgba8);
        float c = (size - 1) * 0.5f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = (x - c) / c;
                float dy = (y - c) / c;
                float d = MathF.Sqrt(dx * dx + dy * dy);
                float a = Math.Clamp(1.0f - d, 0f, 1f);
                a = a * a * (3f - 2f * a); // smoothstep falloff
                img.SetPixel(x, y, new Color(1f, 0.96f, 0.85f, a));
            }
        }
        radialLight = ImageTexture.CreateFromImage(img);
        return radialLight;
    }

    public static Texture2D GetSoftWhite()
    {
        if (softConeLight != null) return softConeLight;
        var img = Image.CreateEmpty(4, 4, false, Image.Format.Rgba8);
        img.Fill(Colors.White);
        softConeLight = ImageTexture.CreateFromImage(img);
        return softConeLight;
    }

    public static Font GetFont() => ThemeDB.FallbackFont;
}
