using Godot;
using g3;
using LanternLane.Vigil.Core.Armour;
using LanternLane.Vigil.Core.Dance;
using LanternLane.Vigil.Core.Exact;
using Part = LanternLane.Vigil.Core.Exact.Part;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// The Guard ("Der Wächter") of the 3D Geometric Sword Dance: intact gothic iron & brass plate throughout the fight (Option B).
/// Eyes shift steel-blue (Phase 1) -> burning gold (Phase 2) -> dimmed (Staggered).
/// Blade emits a subtle plane glint during Windup so horizontal vs. centreline attacks read unmistakably.
/// </summary>
public sealed partial class DanceDuelist : Node3D
{
    public const uint Layer = PlatedGuard.Layer;
    private static float Shown => StrongLight.Runs ? 1 : 5;
    private readonly MeshInstance3D[] sheets = new MeshInstance3D[Body.Parts];
    private readonly ShaderMaterial iron;
    private readonly MeshBin tools = new(), eyes = new(), glint = new(), cloth = new();
    private readonly ArrayMesh toolMesh = new(), eyeMesh = new(), glintMesh = new(), clothMesh = new();
    private readonly Vector3d[] tail = new Vector3d[3];
    private double clock, flare, blaze = 1, gone;

    public DanceDuelist(Material glow)
    {
        iron = Stage.Shade("iron");
        iron.SetShaderParameter("lift", 0.06f * Shown);
        iron.SetShaderParameter("rim", 0.42f * Shown);
        iron.SetShaderParameter("rusting", 0.25f);
        iron.SetShaderParameter("moon", 0.40f * Shown);

        for (int p = 0; p < Body.Parts; p++)
        {
            var bin = new MeshBin();
            BeatenPlate.Put(bin, BeatenPlate.Build((Part)p, Array.Empty<Dent>(), torn: false));
            var mesh = new ArrayMesh();
            bin.Commit(mesh);
            AddChild(sheets[p] = new MeshInstance3D { Mesh = mesh, MaterialOverride = iron, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        }

        MeshInstance3D Own(ArrayMesh m, Material mat) { var n = new MeshInstance3D { Mesh = m, MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off }; AddChild(n); return n; }
        Own(toolMesh, iron);
        Own(eyeMesh, glow);
        Own(glintMesh, Stage.Shade("shine"));
        Own(clothMesh, new StandardMaterial3D { VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, Roughness = 0.95f, CullMode = BaseMaterial3D.CullModeEnum.Disabled });
    }

    public override void _Ready()
    {
        foreach (var part in GetChildren().OfType<VisualInstance3D>()) part.Layers = Layer;
    }

    public void Tell(DanceEvent e)
    {
        if (e.Kind is DanceEventKind.Hit or DanceEventKind.HeavyHit or DanceEventKind.FinisherHit or DanceEventKind.ShoveHit or DanceEventKind.WallSlam or DanceEventKind.PostureBreak)
            flare = 1.0;
        if (e.Kind == DanceEventKind.PhaseTwo)
            blaze = 2.8;
    }

    public void Step(double dt, DanceFight s)
    {
        clock += dt;
        if (s.Won) gone = Math.Min(1, gone + dt / 1.4);
        flare *= Math.Exp(-7 * dt);
        double wantBlaze = s.Guard.State == DanceState.Staggered ? 0.35 : s.PhaseTwo ? 2.1 : 1.15;
        blaze += (wantBlaze - blaze) * (1 - Math.Exp(-8 * dt));
        iron.SetShaderParameter("rim", (float)((0.42 + 0.35 * flare + (s.PhaseTwo ? 0.16 : 0)) * Shown));

        var body = s.Guard.Body;
        var back = body.Bones[(int)Part.Pelvis].Head - new Vector3d(s.Guard.Facing.x, s.Guard.Facing.y, 0) * 0.20;
        for (int i = 0; i < tail.Length; i++)
        {
            var want = back + new Vector3d(-s.Guard.Facing.x * 0.05 * (i + 1) - s.Guard.Velocity.x * 0.07 * (i + 1) + 0.02 * Math.Sin(clock * 2.4 + i), -s.Guard.Facing.y * 0.05 * (i + 1) - s.Guard.Velocity.y * 0.07 * (i + 1), -0.24 * (i + 1));
            want.z = Math.Max(0.04, want.z);
            if (tail[i] == Vector3d.Zero) tail[i] = want;
            tail[i] += (want - tail[i]) * (1 - Math.Exp(-(12 - 2.5 * i) * dt));
        }
    }

    private static Transform3D Place(Body body, int p)
    {
        var (head, x, y, z, _) = ExactHits.Frame(body, p);
        float s = (float)body.Size;
        return new Transform3D(new Basis(MeshBin.ToGodot(x) * s, MeshBin.ToGodot(z) * s, MeshBin.ToGodot(-1 * y) * s), MeshBin.ToGodot(head));
    }

    public void Draw(DanceFight s)
    {
        var body = s.Guard.Body;
        for (int p = 0; p < Body.Parts; p++)
        {
            sheets[p].Transform = Place(body, p);
            sheets[p].Visible = gone < 1;
        }
        tools.Clear();
        eyes.Clear();
        glint.Clear();
        cloth.Clear();

        if (!s.Won)
        {
            PlatedGuard.Sword(tools, body.BladeBase, body.Along, body.BladeSide, body.Shape.Long);
            Eyes(s, body);
            WindupGlint(s, body);
            Tatters(s, body);
        }
        tools.Commit(toolMesh);
        eyes.Commit(eyeMesh);
        glint.Commit(glintMesh);
        cloth.Commit(clothMesh);
    }

    private void Eyes(DanceFight s, Body body)
    {
        var (head, x, y, z, _) = ExactHits.Frame(body, (int)Part.Head);
        double size = body.Size;
        Color baseColor = s.Guard.State == DanceState.Staggered
            ? new Color(0.28f, 0.34f, 0.45f)
            : s.PhaseTwo
                ? new Color(1.0f, 0.72f, 0.24f)
                : new Color(0.42f, 0.80f, 1.0f);
        var spark = baseColor * (float)Math.Min(2.4, 0.95 * blaze);
        foreach (double e in new[] { 1.0, -1.0 })
        {
            double turn = Math.PI / 2 - e * 0.36;
            double wide = 0.018 * Math.Min(1.5, 0.85 + 0.25 * blaze);
            double high = 0.007 * Math.Min(1.8, 0.85 + 0.25 * blaze);
            var at = PlateShapes.Surface(Part.Head, 0.069, turn, 1.05);
            var middle = head + (x * at.x + y * at.y + z * at.z) * size;
            Vector3d across = (x * Math.Sin(turn) - y * Math.Cos(turn)) * (wide * size), up = z * (high * size), out_ = x * at.x + y * at.y;
            eyes.Tri(middle - across, middle + up, middle + across, out_, spark);
            eyes.Tri(middle - across, middle + across, middle - up, out_, spark);
        }
    }

    private void WindupGlint(DanceFight s, Body body)
    {
        if (s.Guard.State != DanceState.Windup || s.Guard.Data is not { } d) return;
        double windup = d.Windup * (s.PhaseTwo ? 0.90 : 1.0);
        double frac = Math.Clamp(s.Guard.Timer / Math.Max(1e-6, windup), 0, 1);
        double pulse = Math.Sin(Math.PI * Math.Min(1, frac * 1.15));
        bool centreline = s.Guard.Blow is DanceBlow.Thrust or DanceBlow.OverheadChop;
        // Warm amber for horizontal sweeps (duck/hop), bright gold-white for centreline (slip/deflect)
        Color c = centreline ? new Color(1.0f, 0.97f, 0.80f, (float)(0.92 * pulse)) : new Color(1.0f, 0.68f, 0.20f, (float)(0.88 * pulse));
        Color none = new(c, 0);
        double width = 0.052 + 0.072 * frac;
        var a = body.Blade(0.08);
        var b = body.BladeTip;
        var side = body.BladeSide * width;
        var up = Vector3d.AxisZ * (centreline ? width * 0.75 : width * 0.30);
        var n = body.Along.Cross(body.BladeSide).Normalized;
        glint.Tri(a - side, b - side * 0.3, b + side * 0.3, n, none, c, c);
        glint.Tri(a - side, b + side * 0.3, a + side, n, none, c, none);
        glint.Tri(a - up, b - up * 0.3, b + up * 0.3, n, none, c, c);
        glint.Tri(a - up, b + up * 0.3, a + up, n, none, c, none);
    }

    private void Tatters(DanceFight s, Body body)
    {
        var red = s.PhaseTwo ? new Color(0.68f, 0.14f, 0.10f) : new Color(0.50f, 0.10f, 0.12f);
        Vector3d side = body.Right, ahead = new(s.Guard.Facing.x, s.Guard.Facing.y, 0);
        var hips = body.Bones[(int)Part.Pelvis].Head;
        Strip(new[] { hips - ahead * 0.235 + new Vector3d(0, 0, 0.16), tail[0], tail[1], tail[2] }, new[] { 0.15, 0.19, 0.17, 0.09 }, -ahead);
        double knee = Math.Max(body.Bones[(int)Part.ShinL].Head.xy.Dot(ahead.xy), body.Bones[(int)Part.ShinR].Head.xy.Dot(ahead.xy)) - s.Guard.Position.Dot(ahead.xy);
        double hang = Math.Max(0.27, knee + 0.11);
        Strip(new[] { hips + ahead * 0.205 + new Vector3d(0, 0, 0.17), hips + ahead * 0.275 - new Vector3d(0, 0, 0.18), hips + ahead * hang - new Vector3d(0, 0, 0.42) }, new[] { 0.075, 0.095, 0.045 }, ahead);

        void Strip(Vector3d[] line, double[] half, Vector3d out_)
        {
            const int threads = 5;
            for (int i = 0; i + 1 < line.Length; i++)
                for (int k = 0; k < threads; k++)
                {
                    bool last = i + 2 == line.Length;
                    double a = -1 + 2.0 * k / threads, b = -1 + 2.0 * (k + 1) / threads, m = (a + b) / 2, uneven = 0.12 * Math.Sin(k * 2.7 + line.Length);
                    Vector3d p = line[i] + side * (half[i] * a), q = line[i] + side * (half[i] * b), end = line[i + 1] + (line[i + 1] - line[i]) * (last ? uneven : 0);
                    var shade = red * (float)(0.75 + 0.35 * Math.Abs(Math.Sin(k * 1.9 + i)));
                    shade.A = 1;
                    if (last) cloth.Tri(p, q, end + side * (half[i + 1] * m * 1.6), out_, shade);
                    else
                    {
                        Vector3d u = end + side * (half[i + 1] * a), w = end + side * (half[i + 1] * b);
                        cloth.Tri(p, q, w, out_, shade);
                        cloth.Tri(p, w, u, out_, shade);
                    }
                }
        }
    }
}
