using Godot;
using g3;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// Moss, soot, lime, rust and cracks, laid over whatever stone is there. The pictures are painted on black: how bright a spot
/// is says how much of it covers the stone. No rims of dried puddles: on the floor they would be taken for a ring of salt. The simple renderer cannot lay pictures over things, there the stone stays clean.
/// </summary>
public static class Stains
{
    /// <param name="Low">Brightness (0 to 1) up to which nothing covers the stone.</param>
    /// <param name="High">Brightness from which it is covered.</param>
    /// <param name="Dark">The stain darkens: only its shape is taken from the picture, not its colour.</param>
    private sealed record Kind(double Low, double High, Color? Dark = null);

    private static readonly Dictionary<string, Kind> kinds = new()
    {
        ["moss-corner"] = new(0.03, 0.22), ["rust-bolt"] = new(0.03, 0.30), ["lime-streaks"] = new(0.05, 0.75),
        ["soot-torch"] = new(0.03, 0.30, new Color(0.035f, 0.030f, 0.032f)), ["cracks-stone"] = new(0.10, 0.42, new Color(0.10f, 0.08f, 0.10f))
    };
    private static readonly Dictionary<string, ImageTexture> made = new();

    /// <summary>Lays a stain on a surface.</summary>
    /// <param name="at">A point of the surface, the middle of the picture.</param>
    /// <param name="outward">Away from the surface.</param>
    /// <param name="up">Where the picture's upper edge is.</param>
    /// <param name="wide">Width and height of the picture in metres. A negative width turns it over.</param>
    /// <param name="strength">How much of it there is, 0 to 1.</param>
    /// <param name="deep">How uneven the surface is: so far in front of the point and behind it the stain still lies on things.</param>
    public static void Lay(Node3D on, string name, Vector3d at, Vector3d outward, Vector3d up, double wide, double high, double strength = 1, double deep = 0.14)
    {
        if (!StrongLight.Runs || !Surfaces.Painted(name)) return;
        Vector3 y = MeshBin.ToGodot(outward).Normalized(), z = -MeshBin.ToGodot(up).Normalized(), x = y.Cross(z);
        // the box may not be turned inside out: the picture itself is turned over
        bool over = wide < 0;
        on.AddChild(new Decal
        {
            Transform = new Transform3D(new Basis(x, y, z), MeshBin.ToGodot(at)), Size = new Vector3((float)Math.Abs(wide), (float)(2 * deep), (float)high),
            TextureAlbedo = Of(name, over), Modulate = new Color(1, 1, 1, (float)strength), NormalFade = 0.25f, UpperFade = 0.02f, LowerFade = 0.02f,
            DistanceFadeEnabled = false
        });
    }

    private static ImageTexture Of(string name, bool over)
    {
        string key = over ? name + "~" : name;
        if (made.TryGetValue(key, out var there)) return there;
        var kind = kinds[name];
        var picture = GD.Load<Texture2D>($"res://Textures/{name}.png").GetImage();
        if (picture.IsCompressed()) picture.Decompress();
        picture.Convert(Image.Format.Rgb8);
        if (over) picture.FlipX();
        int w = picture.GetWidth(), h = picture.GetHeight();
        var px = picture.GetData();
        var bytes = new byte[w * h * 4];
        Parallel.For(0, w * h, i =>
        {
            double r = px[i * 3] / 255.0, g = px[i * 3 + 1] / 255.0, b = px[i * 3 + 2] / 255.0, light = Math.Max(r, Math.Max(g, b));
            double a = Math.Clamp((light - kind.Low) / (kind.High - kind.Low), 0, 1);
            a = a * a * (3 - 2 * a);
            // its own colour, without the black that shines through where it is thin
            double back = 1 / Math.Max(0.25, a);
            var c = kind.Dark ?? new Color((float)Math.Min(1, r * back), (float)Math.Min(1, g * back), (float)Math.Min(1, b * back));
            (bytes[i * 4], bytes[i * 4 + 1], bytes[i * 4 + 2], bytes[i * 4 + 3]) = ((byte)(c.R * 255), (byte)(c.G * 255), (byte)(c.B * 255), (byte)(a * 255));
        });
        var image = Image.CreateFromData(w, h, false, Image.Format.Rgba8, bytes);
        image.GenerateMipmaps();
        return made[key] = ImageTexture.CreateFromImage(image);
    }
}
