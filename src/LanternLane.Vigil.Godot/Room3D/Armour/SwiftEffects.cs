using Godot;
using g3;
using LanternLane.Vigil.Core.Armour;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>What flies and shines for a moment: sparks from iron, light out of a ghost, the way of a blade, the beam that dazzles.</summary>
public sealed partial class SwiftEffects : Node3D
{
    private readonly MeshBin light = new();
    private readonly ArrayMesh mesh = new();
    private readonly Random dice = new(3);
    private readonly List<(Vector3d At, Vector3d Speed, double Age, double Life, double Falls, Color Colour, double Size)> sparks = new();
    private readonly List<(Vector3d Near, Vector3d Far)>[] ways = { new(), new() };
    private readonly double[] fades = new double[2];
    private double beam;

    public SwiftEffects() => AddChild(new MeshInstance3D { Mesh = mesh, MaterialOverride = Stage.Shade("shine"), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });

    private static readonly Color Iron = new(1.0f, 0.72f, 0.35f), Soul = new(0.40f, 0.85f, 1.0f), Blood = new(0.75f, 0.06f, 0.04f);

    private void Burst(int count, Vector3d at, Vector3d way, double speed, double spread, double life, double falls, Color colour, double size)
    {
        for (int i = 0; i < count; i++)
        {
            var d = new Vector3d(dice.NextDouble() - 0.5, dice.NextDouble() - 0.5, dice.NextDouble() - 0.4) * 2;
            sparks.Add((at, way * (speed * (0.4 + dice.NextDouble())) + d * spread, 0, life * (0.5 + dice.NextDouble()), falls, colour, size));
        }
    }

    public void Tell(ArmourFight s, SwiftEvent e)
    {
        var back = (e.Swept - new Vector3d(s.Hunter.Facing.x, s.Hunter.Facing.y, 0) * 0.8).Normalized;
        switch (e.Kind)
        {
            case SwiftEventKind.Dent: Burst(e.Amount > 1 ? 26 : 14, e.At, back, 2.2, 1.4, 0.30, 7, Iron, 0.012); break;
            case SwiftEventKind.Clash: Burst(34, e.At, back, 2.5, 2.2, 0.35, 7, new Color(1f, 0.85f, 0.6f), 0.014); break;
            case SwiftEventKind.Torn: Burst(24, e.At, back, 2.4, 1.6, 0.35, 7, Iron, 0.013); Burst(22, e.At, back, 1.0, 0.8, 0.9, -1.2, Soul, 0.020); break;
            case SwiftEventKind.PlateOff: Burst(40, e.At, e.Swept, 3.0, 2.4, 0.45, 7, Iron, 0.015); Burst(40, e.At, e.Swept, 1.2, 1.4, 1.1, -1.2, Soul, 0.024); break;
            case SwiftEventKind.Wound: Burst(e.Amount > 1 ? 44 : 26, e.At, e.Swept, 2.2, 1.0, 0.9, -1.0, Soul, 0.022); break;
            case SwiftEventKind.Dark: Burst(60, e.At, new Vector3d(0, 0, 1), 0.8, 1.6, 1.5, -1.4, Soul, 0.026); break;
            case SwiftEventKind.GuardDown: Burst(150, e.At, new Vector3d(0, 0, 1), 0.8, 2.6, 2.2, -1.6, Soul, 0.030); break;
            case SwiftEventKind.HunterHurt: Burst(22, e.At, e.Swept, 1.8, 0.9, 0.4, 6, Blood, 0.020); break;
            case SwiftEventKind.Stone: Burst(20, e.At, new Vector3d(0, 0, 1), 0.6, 1.8, 0.35, 7, Iron, 0.012); break;
            case SwiftEventKind.Glare: beam = 1; break;
        }
    }

    public void Step(double dt, ArmourFight s)
    {
        beam = Math.Max(0, beam - dt * 4);
        for (int i = sparks.Count - 1; i >= 0; i--)
        {
            var p = sparks[i];
            p.Age += dt;
            if (p.Age > p.Life) { sparks.RemoveAt(i); continue; }
            p.Speed = p.Speed * Math.Exp(-(p.Falls > 0 ? 1.0 : 2.5) * dt) - new Vector3d(0, 0, p.Falls * dt);
            p.At += p.Speed * dt;
            if (p.At.z < 0.08) (p.At.z, p.Speed.z) = (0.08, -0.3 * p.Speed.z);
            sparks[i] = p;
        }
        for (int who = 0; who < 2; who++)
        {
            var f = who == 0 ? s.Hunter : s.Guard;
            if (f.State == SwiftState.Strike && (who == 0 || s.Armed) && s.Hold == 0)
            {
                if (fades[who] < 1) ways[who].Clear();
                fades[who] = 1;
                ways[who].Add((f.Body.Blade(0.60), f.Body.BladeTip));
            }
            else fades[who] = Math.Min(fades[who], 0.999) - dt * 5.5;
        }
    }

    public void Draw(ArmourFight s, Vector3 camera)
    {
        light.Clear();
        var eye = new Vector3d(camera.X, -camera.Z, camera.Y);
        foreach (var p in sparks)
        {
            float left = (float)(1 - p.Age / p.Life);
            Color c = new(p.Colour, left);
            // drawn along its own way, so that fast ones are streaks
            var tail = p.At - p.Speed * (p.Falls > 0 ? 0.022 : 0.03);
            if ((tail - p.At).Length < p.Size) tail = p.At - new Vector3d(0, 0, p.Size);
            var across = (tail - p.At).Cross(eye - p.At).Normalized * (p.Size * (p.Falls > 0 ? 0.5 : 0.35 + 0.65 * left));
            light.Tri(p.At + across, p.At - across, tail, eye - p.At, c, c, new Color(c, 0));
            light.Tri(p.At + across, p.At - across, p.At + (p.At - tail).Normalized * p.Size, eye - p.At, c, c, new Color(c, 0));
        }
        for (int who = 0; who < 2; who++) if (fades[who] > 0) Way(ways[who], fades[who], who == 0 ? new Color(1f, 0.90f, 0.70f) : new Color(0.72f, 0.86f, 1f));
        light.Commit(mesh);
    }

    /// <summary>The surface the outer half of a blade has gone over, rounded between the steps of the rules.</summary>
    private void Way(List<(Vector3d Near, Vector3d Far)> way, double fade, Color colour)
    {
        const int fine = 4;
        int n = way.Count;
        if (n < 2) return;
        (Vector3d Near, Vector3d Far) At(double t)
        {
            int i = Math.Min((int)t, n - 2);
            double u = t - i;
            var (a, b, c, d) = (way[Math.Max(0, i - 1)], way[i], way[i + 1], way[Math.Min(n - 1, i + 2)]);
            Vector3d Curve(Vector3d p0, Vector3d p1, Vector3d p2, Vector3d p3) => 0.5 * (2 * p1 + (p2 - p0) * u + (2 * p0 - 5 * p1 + 4 * p2 - p3) * (u * u) + (3 * p1 - p0 - 3 * p2 + p3) * (u * u * u));
            return (Curve(a.Near, b.Near, c.Near, d.Near), Curve(a.Far, b.Far, c.Far, d.Far));
        }
        int all = (n - 1) * fine;
        for (int i = 0; i < all; i++)
        {
            var (p, q) = (At((double)i / fine), At((i + 1.0) / fine));
            float a = (float)(0.38 * fade * Math.Pow((double)i / all, 1.6)), b = (float)(0.38 * fade * Math.Pow((i + 1.0) / all, 1.6));
            light.Tri(p.Near, p.Far, q.Far, Vector3d.AxisZ, new Color(colour, 0), new Color(colour, a), new Color(colour, b));
            light.Tri(p.Near, q.Far, q.Near, Vector3d.AxisZ, new Color(colour, 0), new Color(colour, b), new Color(colour, 0));
        }
    }

    /// <summary>1 when the light has just been thrown, then falling.</summary>
    public double Beam => beam;
}
