using Godot;
using g3;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// What heavy blows leave behind for the rest of a fight: slabs that have sunk and tilted by a few centimetres, cracks in the floor and in
/// the pillars. The shader does all of it from a list of places, so a blow costs no mesh. Only for show: in the rules the floor stays flat.
/// </summary>
public sealed class BlowMarks
{
    /// <summary>As many as the shader has room for; the oldest makes way.</summary>
    private const int Most = 20;
    private readonly ShaderMaterial floor, pillars;
    private readonly List<(Vector4 At, double Age)> slabs = new(), stones = new();

    public BlowMarks(ShaderMaterial floor, ShaderMaterial pillars)
    {
        (this.floor, this.pillars) = (floor, pillars);
        Show();
    }

    public void Floor(Vector2d at, double strength) => Add(slabs, new Vector4((float)at.x, 0, (float)-at.y, (float)strength));
    public void Stone(Vector2d at) => Add(stones, new Vector4((float)at.x, 1.25f, (float)-at.y, 1));

    private static void Add(List<(Vector4, double)> marks, Vector4 at)
    {
        if (marks.Count == Most) marks.RemoveAt(0);
        marks.Add((at, 0));
    }

    /// <summary>Slabs give way within a tenth of a second.</summary>
    public void Step(double dt)
    {
        bool moving = false;
        foreach (var list in new[] { slabs, stones })
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].Age > 0.1) continue;
                moving = true;
                list[i] = (list[i].At, list[i].Age + dt);
            }
        if (moving) Show();
    }

    private void Show()
    {
        foreach (var (material, list) in new[] { (floor, slabs), (pillars, stones) })
        {
            material.SetShaderParameter("marked", list.Count);
            material.SetShaderParameter("marks", Enumerable.Range(0, Most).Select(i => i < list.Count ? list[i].At with { W = list[i].At.W * (float)Math.Min(1, list[i].Age / 0.1) } : Vector4.Zero).ToArray());
        }
    }
}
