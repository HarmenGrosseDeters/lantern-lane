using Godot;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// Measures how much of the hunter the finished picture shows, with everything in it: a flat figure of their size takes their place, once in the
/// room and once alone. Who fights the hunter is left out, so what still hides them is the room. Start: --check-hunter=40 with a room and a --demo;
/// it looks at every 45th step. With --fixed-fps 60, or stone falls at the wrong pace.
/// </summary>
public sealed class HunterSeen
{
    /// <summary>Steps of the rules from one look to the next.</summary>
    public const int Every = 45;
    private const uint Layer = 1u << 19;
    private readonly MeshInstance3D figure;
    private readonly int looks;
    private int outside;
    private readonly List<(double Share, int Step, Vector3 At)> seen = new();

    public HunterSeen(Node3D root, int looks)
    {
        this.looks = looks;
        var paint = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(1, 0, 1), DisableFog = true };
        root.AddChild(figure = new MeshInstance3D
        {
            Mesh = new CapsuleMesh { Radius = 0.22f, Height = 1.6f, RadialSegments = 12, Rings = 4 }, MaterialOverride = paint, Layers = Layer,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
    }

    /// <summary>One look at the hunter, whose feet are here. True when all looks are done and told.</summary>
    public bool Look(Node3D hunter, Camera3D cam, Vector3 feet, int step, IEnumerable<Node3D> others, string? keep = null)
    {
        var away = others.Append(hunter).Where(n => n.Visible).ToList();
        foreach (var n in away) n.Visible = false;
        figure.Position = feet + new Vector3(0, 0.82f, 0);
        // otherwise the renderer hears of it only after this frame, and the figure stands where the last look was
        figure.ForceUpdateTransform();
        int Count(uint mask, string? path)
        {
            uint before = cam.CullMask;
            cam.CullMask = mask;
            // the first picture still carries the last one's glow and shadows
            for (int i = 0; i < 2; i++) RenderingServer.ForceDraw(false);
            using var picture = cam.GetViewport().GetTexture().GetImage();
            cam.CullMask = before;
            if (path != null) picture.SavePng(path);
            int n = 0;
            for (int y = 0; y < picture.GetHeight(); y += 2)
                for (int x = 0; x < picture.GetWidth(); x += 2)
                {
                    var c = picture.GetPixel(x, y);
                    // the picture brightens it to pink; nothing else in the rooms is of that colour
                    if (Math.Min(c.R, c.B) - c.G > 0.18f && Math.Min(c.R, c.B) > 0.45f) n++;
                }
            return n;
        }
        int alone = Count(Layer, null), there = Count(uint.MaxValue, keep == null ? null : $"{keep}/{step}.png");
        foreach (var n in away) n.Visible = true;
        if (alone > 0) seen.Add(((double)there / alone, step, feet)); else outside++;
        if (seen.Count + outside < looks || seen.Count == 0) return false;
        var bad = seen.Where(s => s.Share < 0.5).ToList();
        GD.Print($"hunter seen: {seen.Average(s => s.Share):0%} on average, below half in {bad.Count} of {seen.Count}, outside the picture in {outside} more");
        foreach (var (share, at, p) in bad.OrderBy(s => s.Share).Take(12)) GD.Print($"  {share:0%} at step {at}, x {p.X:0.0} y {-p.Z:0.0}");
        return true;
    }
}
