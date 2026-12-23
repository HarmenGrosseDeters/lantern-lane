using g3;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>A loose end that trails after where it is tied: links of fixed length under weight and drag. Godot-free, for any figure.</summary>
public sealed class Chain
{
    private readonly Vector3d[] at, was;
    private readonly double link, drag, weight;

    public Chain(Vector3d tie, int links, double link, double drag = 0.86, double weight = 7)
    {
        this.link = link;
        this.drag = drag;
        this.weight = weight;
        at = new Vector3d[links + 1];
        for (int i = 0; i <= links; i++) at[i] = tie - new Vector3d(0, 0, link * i);
        was = (Vector3d[])at.Clone();
    }

    public int Count => at.Length;
    public Vector3d this[int i] => at[i];

    /// <summary><paramref name="keep"/> puts a point that has got into the body back out of it.</summary>
    public void Step(double dt, Vector3d tie, Func<Vector3d, Vector3d> keep)
    {
        at[0] = tie;
        for (int i = 1; i < at.Length; i++)
        {
            var p = at[i];
            at[i] += (p - was[i]) * drag - new Vector3d(0, 0, weight * dt * dt);
            was[i] = p;
        }
        for (int round = 0; round < 3; round++)
            for (int i = 1; i < at.Length; i++)
            {
                var d = at[i] - at[i - 1];
                at[i] = at[i - 1] + (d.Length < 1e-9 ? new Vector3d(0, 0, -1) : d.Normalized) * link;
                at[i] = keep(at[i]);
            }
    }
}
