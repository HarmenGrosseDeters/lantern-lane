using Godot;
using g3;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// The coloured beams under a leaded window, for the strong look: haze that glows where the way back along the moonlight goes
/// through a pane. The panes are painted into a small picture once, and the shader asks it for every place in the air.
/// </summary>
public sealed class WindowBeams
{
    private const double Low = 0.6, High = 3.8, Reach = 5.5;
    private readonly double left, right, plane;
    private readonly Vector3d moon;
    private readonly Image panes;

    public WindowBeams(double left, double right, double plane, Vector3d moon)
    {
        (this.left, this.right, this.plane, this.moon) = (left, right, plane, moon);
        panes = Image.CreateEmpty((int)((right - left) * 40), (int)((High - Low) * 40), false, Image.Format.Rgb8);
    }

    /// <summary>One triangle of a pane, x along the wall and y upwards.</summary>
    public void Pane(Vector2d a, Vector2d b, Vector2d c, Color colour)
    {
        double sx = panes.GetWidth() / (right - left), sy = panes.GetHeight() / (High - Low);
        var (p, q, r) = (At(a), At(b), At(c));
        double area = Turn(p, q, r);
        if (area == 0) return;
        int x0 = Math.Max(0, (int)Math.Min(p.x, Math.Min(q.x, r.x))), x1 = Math.Min(panes.GetWidth() - 1, (int)Math.Max(p.x, Math.Max(q.x, r.x)));
        int y0 = Math.Max(0, (int)Math.Min(p.y, Math.Min(q.y, r.y))), y1 = Math.Min(panes.GetHeight() - 1, (int)Math.Max(p.y, Math.Max(q.y, r.y)));
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                var m = new Vector2d(x + 0.5, y + 0.5);
                if (Turn(p, q, m) * area >= 0 && Turn(q, r, m) * area >= 0 && Turn(r, p, m) * area >= 0) panes.SetPixel(x, y, colour);
            }
        Vector2d At(Vector2d v) => new((v.x - left) * sx, (v.y - Low) * sy);
        static double Turn(Vector2d a, Vector2d b, Vector2d c) => (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);
    }

    public FogVolume Haze()
    {
        var material = new ShaderMaterial { Shader = GD.Load<Shader>("res://Room3D/beams.gdshader") };
        material.SetShaderParameter("panes", ImageTexture.CreateFromImage(panes));
        material.SetShaderParameter("place", new Vector4((float)left, (float)(right - left), (float)Low, (float)(High - Low)));
        material.SetShaderParameter("plane", (float)-plane);
        material.SetShaderParameter("moon", MeshBin.ToGodot(moon));
        material.SetShaderParameter("strength", StrongLight.Try("beams", 20));
        return new FogVolume
        {
            Shape = RenderingServer.FogVolumeShape.Box, Material = material,
            Size = new Vector3((float)(right - left) + 2, (float)High, (float)Reach),
            Position = MeshBin.ToGodot(new Vector3d((left + right) / 2, plane - Reach / 2, High / 2))
        };
    }
}
