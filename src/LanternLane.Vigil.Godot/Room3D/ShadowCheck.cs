using Godot;
using g3;
using LanternLane.Vigil.Core.Geometry;
using LanternLane.Vigil.Godot.Study;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// Compares the drawn shadow with the shadow of the rules: a white floor seen from straight above, one lamp, every pixel
/// asked of the visibility polygon. Prints how far wrong pixels lie from the edge of that polygon.
/// </summary>
public sealed partial class ShadowCheck : Node3D
{
    private readonly VigilLevelGeometry level;
    private readonly OmniLight3D lamp;
    private readonly List<Vector2d> eyes = new();
    private readonly List<double> wrong = new();
    private int foot;
    private long asked;
    private int phase;
    private Image? open;
    private const double Span = 15.2;

    public ShadowCheck(VigilLevelGeometry level, OmniLight3D lamp)
    {
        this.level = level;
        this.lamp = lamp;
        var rng = new Random(1);
        while (eyes.Count < 24)
        {
            var p = new Vector2d(0.6 + rng.NextDouble() * 14, 0.6 + rng.NextDouble() * 14);
            if (eyes.Count % 3 == 0) p = new Vector2d(11.4, 4.2) + new Vector2d(Math.Cos(eyes.Count), Math.Sin(eyes.Count)) * 1.35; // right at the pillar
            if ((level.ResolveCircleCollision(p, 0.3) - p).Length < 1e-6) eyes.Add(p);
        }
    }

    public override void _Ready()
    {
        var floor = new MeshInstance3D { Mesh = new PlaneMesh { Size = new Vector2(40, 40) }, MaterialOverride = new StandardMaterial3D { AlbedoColor = Colors.White, Roughness = 1, MetallicSpecular = 0 } };
        floor.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        AddChild(floor);
        foreach (var other in GetParent().GetChildren().OfType<Light3D>()) other.Visible = other == lamp;
        foreach (var w in GetParent().GetChildren().OfType<WorldEnvironment>()) w.Environment = new global::Godot.Environment { BackgroundMode = global::Godot.Environment.BGMode.Color, BackgroundColor = Colors.Black, AmbientLightSource = global::Godot.Environment.AmbientSource.Color, AmbientLightEnergy = 0 };
        var cam = new Camera3D { Projection = Camera3D.ProjectionType.Orthogonal, Size = (float)Span, Position = new Vector3((float)Span / 2, 20, (float)-Span / 2), RotationDegrees = new Vector3(-90, 0, 0) };
        AddChild(cam);
        cam.MakeCurrent();
        lamp.OmniRange = 30;
        lamp.OmniAttenuation = 0.2f;
        lamp.LightEnergy = 3;
    }

    public override void _Process(double delta)
    {
        int i = phase / 6, sub = phase % 6;
        phase++;
        if (i >= eyes.Count)
        {
            wrong.Sort();
            double Pick(double q) => wrong.Count == 0 ? 0 : wrong[(int)Math.Min(wrong.Count - 1, wrong.Count * q)];
            GD.Print($"shadowcheck: {eyes.Count} lamp places, {asked} pixels, {wrong.Count} ({100.0 * wrong.Count / asked:0.000} %) differ, {foot} more at the foot of a stone; distance to the edge of the rules' shadow: median {Pick(0.5) * 100:0.0} cm, 99 % {Pick(0.99) * 100:0.0} cm, largest {Pick(1) * 100:0.0} cm; one pixel is {Span / GetViewport().GetVisibleRect().Size.Y * 100:0.0} cm");
            GetTree().Quit();
            return;
        }
        if (sub == 0) { lamp.Position = MeshBin.ToGodot(eyes[i], Hunter3D.LanternHeight); lamp.ShadowEnabled = false; }
        if (sub == 2) { open = GetViewport().GetTexture().GetImage(); lamp.ShadowEnabled = true; }
        if (sub == 5) Compare(eyes[i], GetViewport().GetTexture().GetImage());
    }

    private void Compare(Vector2d eye, Image lit)
    {
        var vis = level.VisibilitySolver.Compute(eye);
        int w = lit.GetWidth(), h = lit.GetHeight();
        double px = Span / h;
        for (int y = 0; y < h; y += 2)
            for (int x = 0; x < w; x += 2)
            {
                var p = new Vector2d(Span / 2 + (x + 0.5 - w / 2.0) * px, Span - (y + 0.5) * px);
                if (p.x < 0.05 || p.x > 15.15 || p.y < 0.05 || p.y > 15.15) continue;
                if (level.Obstacles.Any(o => o.Active && o.Polygon.Contains(p))) continue;
                float full = open!.GetPixel(x, y).G;
                if (full < 0.05f) continue;
                asked++;
                bool bright = lit.GetPixel(x, y).G > full * 0.55f;
                if (bright == vis.Polygon.Contains(p)) continue;
                double off = Math.Sqrt(vis.Polygon.DistanceSquared(p));
                // a thin line of light right behind the stone, which the stone that is drawn covers
                if (off > 0.05 && level.Obstacles.Any(o => o.Active && o.Polygon.Outer.DistanceSquared(p) < 0.03 * 0.03)) foot++;
                else wrong.Add(off);
            }
        }
}
