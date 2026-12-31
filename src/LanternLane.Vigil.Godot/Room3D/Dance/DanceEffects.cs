using Godot;
using g3;
using LanternLane.Vigil.Core.Dance;
using Part = LanternLane.Vigil.Core.Exact.Part;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// Sparks, stone dust, and 3D ribbon trails for the Sword Dance:
/// golden-white Hunter blade ribbon (brightens with Tempo), steel-blue Guard ribbon,
/// crisp boot arc during kicks/shoves, and heavy stone bursts on WallSlam.
/// </summary>
public sealed partial class DanceEffects : Node3D
{
    private readonly MeshBin light = new();
    private readonly ArrayMesh mesh = new();
    private readonly Random dice = new(11);
    private readonly List<(Vector3d At, Vector3d Speed, double Age, double Life, double Falls, Color Colour, double Size)> sparks = new();
    private readonly List<(Vector3d Near, Vector3d Far)>[] ways = { new(), new() };
    private readonly double[] fades = new double[2];
    private readonly List<(Vector3d Near, Vector3d Far)> kickWay = new();
    private double kickFade;

    public DanceEffects() => AddChild(new MeshInstance3D { Mesh = mesh, MaterialOverride = Stage.Shade("shine"), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });

    private static readonly Color Gold = new(1.0f, 0.84f, 0.38f), WhiteGold = new(1.0f, 0.96f, 0.78f);
    private static readonly Color Steel = new(0.66f, 0.84f, 1.0f), Blood = new(0.82f, 0.08f, 0.06f);
    private static readonly Color Dust = new(0.85f, 0.76f, 0.58f), Brass = new(1.0f, 0.68f, 0.28f);

    private void Burst(int count, Vector3d at, Vector3d way, double speed, double spread, double life, double falls, Color colour, double size)
    {
        for (int i = 0; i < count; i++)
        {
            var d = new Vector3d(dice.NextDouble() - 0.5, dice.NextDouble() - 0.5, dice.NextDouble() - 0.35) * 2;
            sparks.Add((at, way * (speed * (0.4 + dice.NextDouble())) + d * spread, 0, life * (0.5 + dice.NextDouble()), falls, colour, size));
        }
    }

    public void Tell(DanceFight s, DanceEvent e)
    {
        var back = (e.Swept - new Vector3d(s.Hunter.Facing.x, s.Hunter.Facing.y, 0) * 0.7);
        if (back.Length > 1e-6) back.Normalize(); else back = new Vector3d(0, 0, 1);
        switch (e.Kind)
        {
            case DanceEventKind.Hit:
                Burst(22, e.At, back, 2.4, 1.5, 0.32, 7, Brass, 0.014);
                break;
            case DanceEventKind.HeavyHit:
                Burst(38, e.At, back, 3.0, 2.0, 0.42, 7, Gold, 0.018);
                break;
            case DanceEventKind.FinisherHit:
                Burst(75, e.At, new Vector3d(0, 0, 1), 1.6, 2.8, 0.95, -0.8, WhiteGold, 0.026);
                Burst(45, e.At, back, 3.2, 2.4, 0.50, 6, Gold, 0.020);
                break;
            case DanceEventKind.ShoveHit:
                Burst(24, e.At, e.Along.Length > 1e-6 ? e.Along : back, 2.6, 1.4, 0.34, 5, Dust, 0.022);
                Burst(14, e.At, back, 2.0, 1.2, 0.28, 7, Gold, 0.014);
                break;
            case DanceEventKind.WallSlam:
                Burst(56, e.At, e.Along.Length > 1e-6 ? e.Along : new Vector3d(0, 0, 1), 2.8, 2.6, 0.55, 7, Dust, 0.028);
                Burst(36, e.At, new Vector3d(0, 0, 1), 1.4, 2.2, 0.48, 6, Gold, 0.020);
                break;
            case DanceEventKind.GuardClash:
                Burst(30, e.At, back, 2.6, 2.0, 0.35, 7, Brass, 0.015);
                break;
            case DanceEventKind.Deflected:
                Burst(52, e.At, back, 3.4, 2.6, 0.48, 5, WhiteGold, 0.019);
                break;
            case DanceEventKind.GuardBroken:
                Burst(36, e.At, new Vector3d(0, 0, 1), 1.5, 2.2, 0.55, 5, Blood, 0.019);
                break;
            case DanceEventKind.Graze:
                Burst(34, e.At, new Vector3d(0, 0, 1), 1.4, 2.0, 0.42, -0.6, Gold, 0.018);
                break;
            case DanceEventKind.PostureBreak:
                Burst(80, e.At, new Vector3d(0, 0, 1), 1.2, 2.6, 0.90, -1.0, WhiteGold, 0.028);
                break;
            case DanceEventKind.PhaseTwo:
                Burst(90, e.At, new Vector3d(0, 0, 1), 1.5, 2.8, 1.25, -1.2, Gold, 0.030);
                break;
            case DanceEventKind.HunterHurt:
                Burst(28, e.At, e.Swept.Length > 1e-6 ? e.Swept : back, 2.0, 1.2, 0.45, 6, Blood, 0.022);
                break;
            case DanceEventKind.GuardDown:
                Burst(140, e.At, new Vector3d(0, 0, 1), 1.0, 2.8, 2.0, -1.5, Gold, 0.030);
                break;
            case DanceEventKind.Stone:
                Burst(22, e.At, new Vector3d(0, 0, 1), 0.7, 1.8, 0.36, 7, Brass, 0.013);
                break;
        }
    }

    public void Step(double dt, DanceFight s)
    {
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
            bool bladeSwing = f.State == DanceState.Strike && (who == 1 || f.Data is { IsShove: false });
            if (bladeSwing && s.Hold == 0)
            {
                if (fades[who] < 1) ways[who].Clear();
                fades[who] = 1;
                ways[who].Add((f.Body.Blade(0.55), f.Body.BladeTip));
            }
            else fades[who] = Math.Min(fades[who], 0.999) - dt * 5.2;
        }
        if (s.Hunter.State == DanceState.Strike && s.Hunter.Data is { IsShove: true } && s.Hold == 0)
        {
            if (kickFade < 1) kickWay.Clear();
            kickFade = 1;
            var body = s.Hunter.Body;
            bool leftKick = body.Bones[(int)Part.FootL].Tail.z > body.Bones[(int)Part.FootR].Tail.z;
            var tip = s.Hunter.Blow == DanceBlow.Shove ? body.Bones[(int)Part.HandL].Tail : body.Bones[(int)(leftKick ? Part.FootL : Part.FootR)].Tail;
            var root = s.Hunter.Blow == DanceBlow.Shove ? body.Bones[(int)Part.ForearmL].Head : body.Bones[(int)(leftKick ? Part.ShinL : Part.ShinR)].Head;
            kickWay.Add((root, tip));
        }
        else kickFade = Math.Min(kickFade, 0.999) - dt * 6.0;
    }

    public void Draw(DanceFight s, Vector3 camera)
    {
        light.Clear();
        var eye = new Vector3d(camera.X, -camera.Z, camera.Y);
        foreach (var p in sparks)
        {
            float left = (float)(1 - p.Age / p.Life);
            Color c = new(p.Colour, left);
            var tail = p.At - p.Speed * (p.Falls > 0 ? 0.024 : 0.032);
            if ((tail - p.At).Length < p.Size) tail = p.At - new Vector3d(0, 0, p.Size);
            var across = (tail - p.At).Cross(eye - p.At).Normalized * (p.Size * (p.Falls > 0 ? 0.55 : 0.35 + 0.65 * left));
            light.Tri(p.At + across, p.At - across, tail, eye - p.At, c, c, new Color(c, 0));
            light.Tri(p.At + across, p.At - across, p.At + (p.At - tail).Normalized * p.Size, eye - p.At, c, c, new Color(c, 0));
        }
        var hunterTrail = new Color(1.0f, 0.88f, 0.56f).Lerp(WhiteGold, s.Tempo / 3.0f);
        if (fades[0] > 0) Way(ways[0], fades[0], hunterTrail, 0.42 + 0.14 * s.Tempo / 3.0);
        if (fades[1] > 0) Way(ways[1], fades[1], s.PhaseTwo ? new Color(1.0f, 0.78f, 0.42f) : Steel, 0.44);
        if (kickFade > 0) Way(kickWay, kickFade, Dust.Lerp(Gold, 0.4f), 0.45);
        light.Commit(mesh);
    }

    private void Way(List<(Vector3d Near, Vector3d Far)> way, double fade, Color colour, double alpha)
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
            float a = (float)(alpha * fade * Math.Pow((double)i / all, 1.5)), b = (float)(alpha * fade * Math.Pow((i + 1.0) / all, 1.5));
            light.Tri(p.Near, p.Far, q.Far, Vector3d.AxisZ, new Color(colour, 0), new Color(colour, a), new Color(colour, b));
            light.Tri(p.Near, q.Far, q.Near, Vector3d.AxisZ, new Color(colour, 0), new Color(colour, b), new Color(colour, 0));
        }
    }
}
