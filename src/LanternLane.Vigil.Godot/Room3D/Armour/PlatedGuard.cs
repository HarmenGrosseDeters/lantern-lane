using Godot;
using g3;
using LanternLane.Vigil.Core.Armour;
using LanternLane.Vigil.Core.Exact;
using Part = LanternLane.Vigil.Core.Exact.Part;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// The guard of the armour trial. Every part of the rules' body has its sheet of iron and the ghost under it, and both stand where the rules have the part. How
/// much of the ghost still shines is all there is to see of his health.
/// </summary>
public sealed partial class PlatedGuard : Node3D
{
    /// <summary>He is drawn on a layer of his own, so that a light can be meant for him alone.</summary>
    public const uint Layer = 2;
    private static float Shown => StrongLight.Runs ? 1 : 5;
    private readonly MeshInstance3D[] sheets = new MeshInstance3D[Body.Parts], ghosts = new MeshInstance3D[Body.Parts];
    private readonly ShaderMaterial iron;
    private readonly ShaderMaterial[] spirits = new ShaderMaterial[PlateShapes.Plates];
    private readonly (int Dents, bool Torn, bool Off)[] shown = new (int, bool, bool)[PlateShapes.Plates];
    private readonly double[] light = new double[PlateShapes.Plates], flare = new double[PlateShapes.Plates];
    private readonly MeshBin tools = new(), dark = new(), eyes = new(), cloth = new();
    private readonly ArrayMesh toolMesh = new(), darkMesh = new(), eyeMesh = new(), clothMesh = new();
    private readonly Vector3d[] tail = new Vector3d[3];
    private double clock, blaze = 1, gone;

    /// <summary>What a cut has taken off him just now: a sheet, where it was, and how it was moving.</summary>
    public event Action<IReadOnlyList<BeatenPlate.Facet>, Transform3D, Vector3>? Fell;

    public PlatedGuard(Material glow, ArmourFight fight)
    {
        iron = Stage.Shade("iron");
        // the simple renderer shows everything darker
        iron.SetShaderParameter("lift", 0.05f * Shown);
        iron.SetShaderParameter("rim", 0.35f * Shown);
        iron.SetShaderParameter("rusting", 0.45f);
        iron.SetShaderParameter("moon", 0.35f * Shown);
        for (int i = 0; i < spirits.Length; i++)
        {
            spirits[i] = Stage.Shade("spirit");
            light[i] = 1;
        }
        for (int p = 0; p < Body.Parts; p++)
        {
            var bin = new MeshBin();
            var part = (Part)p;
            var shape = PlateShapes.Mesh(part, ghost: true);
            foreach (var t in shape.Triangles())
            {
                Vector3d a = shape.GetVertex(t.a), b = shape.GetVertex(t.b), c = shape.GetVertex(t.c), m = (a + b + c) / 3;
                bin.Tri(a, b, c, new Vector3d(m.x, m.y, Math.Abs(m.x) + Math.Abs(m.y) < 0.01 ? m.z - 0.05 : 0), new Color(1, 1, 1, 0.92f));
            }
            AddChild(ghosts[p] = bin.Node(spirits[(int)PlateShapes.On(part)]));
            AddChild(sheets[p] = new MeshInstance3D { Mesh = new ArrayMesh(), MaterialOverride = iron, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
            Beat(fight, part);
        }
        MeshInstance3D Own(ArrayMesh m, Material mat) { var n = new MeshInstance3D { Mesh = m, MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off }; AddChild(n); return n; }
        Own(toolMesh, iron);
        Own(darkMesh, glow);
        Own(eyeMesh, glow);
        Own(clothMesh, new StandardMaterial3D { VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, Roughness = 0.95f, CullMode = BaseMaterial3D.CullModeEnum.Disabled });
    }

    public override void _Ready()
    {
        foreach (var part in GetChildren().OfType<VisualInstance3D>()) part.Layers = Layer;
    }

    private void Beat(ArmourFight s, Part part)
    {
        var p = s[PlateShapes.On(part)];
        var bin = new MeshBin();
        if (!p.Off) BeatenPlate.Put(bin, BeatenPlate.Build(part, p.Dents, p.Torn));
        bin.Commit((ArrayMesh)sheets[(int)part].Mesh);
    }

    /// <summary>The place of a part as a Godot transform of its own measure.</summary>
    private static Transform3D Place(Body body, int p)
    {
        var (head, x, y, z, _) = ExactHits.Frame(body, p);
        float s = (float)body.Size;
        return new Transform3D(new Basis(MeshBin.ToGodot(x) * s, MeshBin.ToGodot(z) * s, MeshBin.ToGodot(-1 * y) * s), MeshBin.ToGodot(head));
    }

    /// <summary>Before the picture is drawn, for every event of a step.</summary>
    public void Tell(ArmourFight s, SwiftEvent e)
    {
        if (e.Kind is SwiftEventKind.Wound or SwiftEventKind.PlateOff or SwiftEventKind.Torn) flare[(int)PlateShapes.On(e.Part)] = 1;
        if (e.Kind == SwiftEventKind.GuardDown)
            foreach (var part in Enum.GetValues<Part>())
                if (!s[PlateShapes.On(part)].Off) Drop(part, BeatenPlate.Build(part, s[PlateShapes.On(part)].Dents, s[PlateShapes.On(part)].Torn), new Vector3(0, -0.2f, 0));
        if (e.Kind != SwiftEventKind.PlateOff) return;
        var plate = (Plate)(int)e.Amount;
        var swept = MeshBin.ToGodot(e.Swept);
        foreach (var part in Enum.GetValues<Part>().Where(q => PlateShapes.On(q) == plate))
        {
            var sheet = BeatenPlate.Build(part, s[plate].Dents, true);
            if (part != e.Part) { Drop(part, sheet, swept * 1.2f); continue; }
            // the piece that was struck comes apart in the plane the blade went through
            var (head, x, y, z, _) = ExactHits.Frame(s.Guard.Body, (int)part);
            var normal = e.Along.Cross(e.Swept);
            if (normal.Length < 0.1) normal = new Vector3d(0, 0, 1);
            normal.Normalize();
            var local = new Vector3d(normal.Dot(x), normal.Dot(y), normal.Dot(z)).Normalized;
            var at = (e.At - head) / s.Guard.Body.Size;
            var (over, under) = BeatenPlate.Halve(sheet, new Vector3d(at.Dot(x), at.Dot(y), at.Dot(z)), local);
            var apart = MeshBin.ToGodot(normal);
            if (over.Count > 0) Drop(part, over, swept * 1.4f + apart * 1.3f);
            if (under.Count > 0) Drop(part, under, swept * 1.4f - apart * 1.3f);
        }

        void Drop(Part part, List<BeatenPlate.Facet> sheet, Vector3 speed)
        {
            var place = Place(s.Guard.Body, (int)part);
            // off the body, to the outside
            var out_ = place.Origin - MeshBin.ToGodot(s.Guard.Position, place.Origin.Y);
            Fell?.Invoke(sheet, place, speed + out_ * 3 + Vector3.Up * 0.8f);
        }
    }

    public void Step(double dt, ArmourFight s)
    {
        clock += dt;
        if (s.Won) gone = Math.Min(1, gone + dt / 1.6);
        for (int i = 0; i < light.Length; i++)
        {
            light[i] += (s.Plates[i].Light / s.Plates[i].Share - light[i]) * (1 - Math.Exp(-9 * dt));
            flare[i] *= Math.Exp(-7 * dt);
        }
        bool knows = s.Habits.Expects != SwiftHabit.None, begins = s.Guard.State == SwiftState.Insight;
        blaze += ((begins ? 3.0 : knows ? 1.6 : 1) - blaze) * (1 - Math.Exp(-10 * dt));
        // the torn cloth from his belt hangs after him
        var body = s.Guard.Body;
        var back = body.Bones[(int)Part.Pelvis].Head - new Vector3d(s.Guard.Facing.x, s.Guard.Facing.y, 0) * 0.20;
        for (int i = 0; i < tail.Length; i++)
        {
            var want = back + new Vector3d(-s.Guard.Facing.x * 0.05 * (i + 1) - s.Guard.Velocity.x * 0.06 * (i + 1) + 0.02 * Math.Sin(clock * 2 + i), -s.Guard.Facing.y * 0.05 * (i + 1) - s.Guard.Velocity.y * 0.06 * (i + 1), -0.24 * (i + 1));
            want.z = Math.Max(0.04, want.z);
            if (tail[i] == Vector3d.Zero) tail[i] = want;
            tail[i] += (want - tail[i]) * (1 - Math.Exp(-(11 - 2.5 * i) * dt));
        }
    }

    public Vector3 SeenThrough
    {
        set
        {
            iron.SetShaderParameter("seen_through", value);
            foreach (var m in spirits) m.SetShaderParameter("seen_through", value);
        }
    }

    public void Draw(ArmourFight s)
    {
        for (int i = 0; i < s.Plates.Length; i++)
        {
            var p = s.Plates[i];
            var now = (p.Dents.Count, p.Torn, p.Off);
            if (now != shown[i])
            {
                shown[i] = now;
                foreach (var part in Enum.GetValues<Part>()) if ((int)PlateShapes.On(part) == i) Beat(s, part);
            }
            float left = (float)light[i];
            spirits[i].SetShaderParameter("glow", (0.16f + 1.25f * left + 1.6f * (float)flare[i]) * (1 - (float)gone) * (StrongLight.Runs ? 1 : 1.8f));
            spirits[i].SetShaderParameter("breath", (0.16f + 0.84f * Math.Min(1, left * 2.2f)) * (1 - (float)gone));
        }
        var body = s.Guard.Body;
        for (int p = 0; p < Body.Parts; p++)
        {
            var place = Place(body, p);
            sheets[p].Transform = ghosts[p].Transform = place;
            sheets[p].Visible = !s.Won;
            ghosts[p].Visible = gone < 1;
        }
        tools.Clear();
        dark.Clear();
        eyes.Clear();
        cloth.Clear();
        if (!s.Won)
        {
            if (s.Armed) Sword(tools, body.BladeBase, body.Along, body.BladeSide, body.Shape.Long);
            Eyes(s, body);
            Tatters(s, body);
        }
        tools.Commit(toolMesh);
        dark.Commit(darkMesh);
        eyes.Commit(eyeMesh);
        cloth.Commit(clothMesh);
    }

    /// <summary>Two points of light in the slit of the helm, or, without it, the face of the ghost. They turn yellow while he knows what comes.</summary>
    private void Eyes(ArmourFight s, Body body)
    {
        var (head, x, y, z, _) = ExactHits.Frame(body, (int)Part.Head);
        double size = body.Size;
        bool knows = s.Habits.Expects != SwiftHabit.None;
        double shines = Math.Max(0.12, light[(int)Plate.Helm]) * blaze * (s.Guard.State == SwiftState.Reel ? 0.5 : 1);
        var spark = (knows ? GhostFace.Knowing : GhostFace.Calm) * (float)Math.Min(2.2, 0.9 * shines);
        if (s[Plate.Helm].Off)
        {
            // with no light left in the head only the two sparks hang in the air
            GhostFace.Draw(s[Plate.Helm].Dark ? new MeshBin() : dark, eyes, head + z * (0.055 * size), 0.44 * size, (f, l, u) => y * f - x * l + z * u, spark, open: s.Guard.State is SwiftState.Strike or SwiftState.Reel ? 1.8 : 1, blaze: Math.Min(1.7, blaze));
            return;
        }
        foreach (double e in new[] { 1.0, -1.0 })
        {
            // the slit lies on the round of the helm
            double turn = Math.PI / 2 - e * 0.36, wide = 0.017 * Math.Min(1.5, 0.8 + 0.25 * blaze), high = 0.0065 * Math.Min(1.8, 0.8 + 0.3 * blaze);
            var at = PlateShapes.Surface(Part.Head, 0.069, turn, 1.05);
            var middle = head + (x * at.x + y * at.y + z * at.z) * size;
            Vector3d across = (x * Math.Sin(turn) - y * Math.Cos(turn)) * (wide * size), up = z * (high * size), out_ = x * at.x + y * at.y;
            eyes.Tri(middle - across, middle + up, middle + across, out_, spark);
            eyes.Tri(middle - across, middle + across, middle - up, out_, spark);
        }
    }

    /// <summary>What is left of a red coat of arms: a strip behind and one before.</summary>
    private void Tatters(ArmourFight s, Body body)
    {
        var red = new Color(0.52f, 0.10f, 0.12f);
        Vector3d side = body.Right, ahead = new(s.Guard.Facing.x, s.Guard.Facing.y, 0);
        var hips = body.Bones[(int)Part.Pelvis].Head;
        Strip(new[] { hips - ahead * 0.235 + new Vector3d(0, 0, 0.16), tail[0], tail[1], tail[2] }, new[] { 0.15, 0.19, 0.17, 0.09 }, -ahead);
        // in front it lies on the skirt of plate and swings with the knees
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

    /// <summary>A long sword for two hands: a straight blade with two edges and a hollow down its middle.</summary>
    public static void Sword(MeshBin bin, Vector3d from, Vector3d along, Vector3d side, double length)
    {
        var flat = along.Cross(side).Normalized;
        var fist = from - along * Body.BladeFrom;
        Hunter3D.Ring(bin, fist - along * 0.26, fist + along * 0.055, 0.019, 0.022, new Color(0.20f, 0.12f, 0.09f, 0), 8);
        Hunter3D.Ring(bin, fist - along * 0.32, fist - along * 0.26, 0.018, 0.036, new Color(0.80f, 0.60f, 0.27f, 0), 8);
        foreach (double s in new[] { 1.0, -1.0 }) Hunter3D.Ring(bin, fist + along * 0.065, fist + along * 0.085 + side * (0.17 * s), 0.021, 0.013, new Color(0.80f, 0.60f, 0.27f, 0), 6);
        double[] at = { 0.06, 0.40, 0.80, length - 0.10, length }, wide = { 0.036, 0.034, 0.031, 0.026, 0.001 };
        Color bright = new(0.95f, 1.0f, 1.12f, 0), shade = new(0.50f, 0.54f, 0.64f, 0);
        for (int i = 0; i + 1 < at.Length; i++)
            foreach (double f in new[] { 1.0, -1.0 })
                foreach (double e in new[] { 1.0, -1.0 })
                {
                    double thick = i + 2 == at.Length ? 0 : 0.008;
                    Vector3d a = fist + along * at[i], b = fist + along * at[i + 1], ma = a + flat * (0.009 * f), mb = b + flat * (thick * f), ea = a + side * (wide[i] * e), eb = b + side * (wide[i + 1] * e);
                    var out_ = flat * f + side * (0.4 * e);
                    bin.Tri(ma, ea, eb, out_, e * f > 0 ? bright : shade);
                    bin.Tri(ma, eb, mb, out_, e * f > 0 ? bright : shade);
                }
    }
}
