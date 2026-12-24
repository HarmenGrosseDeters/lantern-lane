using Godot;
using g3;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// The small witch: the soft body of <see cref="WitchBody"/>, and the gnarled broom with its bottle of pale light, drawn anew for every
/// picture. She stands with the broom upright beside her, walks with it, or sweeps. No rules yet: she is not in a fight.
/// </summary>
public sealed partial class Witch3D : Node3D
{
    private static readonly RobedBones Cut = new(WitchBody.Rest, WitchBody.LegL, WitchBody.LegR, WitchBody.SkirtUpper, WitchBody.SkirtLower,
        WitchBody.Strips, WitchBody.Waist, WitchBody.Hem, WitchBody.WaistRound, WitchBody.HemRound, WitchBody.Wide, WitchBody.Deep, 0.72);

    private static readonly Color Wood = new(0.24f, 0.16f, 0.11f, 0), Straw = new(0.52f, 0.38f, 0.19f, 0), StrawDark = new(0.36f, 0.26f, 0.13f, 0),
        Cord = new(0.40f, 0.31f, 0.18f, 0), Cork = new(0.34f, 0.21f, 0.12f, 0);

    private static List<ArrayMesh>? shared;
    private readonly SkinnedFigure body;
    private readonly MeshBin hard = new(), glow = new();
    private readonly ArrayMesh hardMesh = new(), glowMesh = new();
    private readonly Gait gait;
    private Vector2d pos, vel;
    private double heading, clock, sweeping;

    public Witch3D(Material glowing, Vector2d at, double facing)
    {
        var cloth = Stage.Shade("cloth");
        cloth.SetShaderParameter("rim", new Color(0.24f, 0.20f, 0.30f));
        shared ??= WitchBody.Parts.Select(SkinnedFigure.Facets).ToList();
        AddChild(body = new SkinnedFigure(WitchBody.Rest, shared.Select(m => (m, (Material)cloth)).ToList()));
        var iron = Stage.Shade("iron");
        iron.SetShaderParameter("lift", 0.15f);
        iron.SetShaderParameter("rim", 0.4f);
        iron.SetShaderParameter("rusting", 0f);
        AddChild(new MeshInstance3D { Mesh = hardMesh, MaterialOverride = iron, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        AddChild(new MeshInstance3D { Mesh = glowMesh, MaterialOverride = glowing, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        (pos, heading) = (at, facing);
        gait = new Gait(at, facing, 0.085, 0.72);
    }

    public void Step(double dt, Vector2d position, double facing, bool sweep)
    {
        clock += dt;
        vel = (position - pos) / Math.Max(dt, 1e-9);
        if (vel.Length > 6) vel = vel.Normalized * 6;
        (pos, heading) = (position, facing);
        sweeping += ((sweep ? 1 : 0) - sweeping) * (1 - Math.Exp(-6 * dt));
        ReadOnlySpan<Vector2d> home = stackalloc Vector2d[] { new(-0.09, 0.07 * sweeping), new(0.09, -0.08 * sweeping) };
        gait.Step(dt, pos, vel, heading, home, high: 0.07);
    }

    private Vector3d Turn(double forward, double left, double up, double extra = 0)
    {
        double a = heading + extra;
        return new(Math.Cos(a) * forward - Math.Sin(a) * left, Math.Sin(a) * forward + Math.Cos(a) * left, up);
    }

    private Vector3d At(double forward, double left, double up) => new Vector3d(pos.x, pos.y, 0) + Turn(forward, left, up);

    public void Draw()
    {
        hard.Clear();
        glow.Clear();
        double walk = Math.Min(1, vel.Length / 0.8), breath = 0.004 * Math.Sin(clock * 2.1) + 0.012 * walk * Math.Abs(Math.Sin(gait.Phase * Math.PI * 2));
        double stroke = Math.Sin(clock * 3.6), bent = sweeping;
        double twist = 0.35 * stroke * bent;
        var waist = At(0.01 * bent, 0, WitchBody.Waist - 0.025 * bent + breath);
        var chest = At(0.02 * walk + 0.10 * bent, 0, 1.02 - 0.05 * bent + breath);
        Vector3d Carried(Vector3d p)
        {
            double h = (p.z - WitchBody.Waist) / (1.02 - WitchBody.Waist);
            return waist + (chest - waist) * h + Turn(p.y, -p.x, 0, twist * Math.Clamp(h, 0, 1));
        }
        for (int b = WitchBody.Pelvis; b <= WitchBody.Chest; b++)
        {
            var (from, to) = WitchBody.Rest[b];
            body.Place(b, Carried(from), Carried(to), heading + twist * 0.5 * b, true);
        }
        Cut.Legs(body, gait, waist, heading);
        Cut.Skirt(body, gait, waist, heading, vel, 0);

        var neck = Carried(new Vector3d(0, 0, 1.08));
        var tall = (new Vector3d(0, 0, 1) + Turn(0.10 * walk + 0.30 * bent, 0.02 * Math.Sin(clock * 0.9), 0)).Normalized;
        body.Place(WitchBody.Head, neck, neck + tall * 0.32, heading + 0.3 * twist, true);

        // the broom: from the bristles' end to the crooked top
        var side = At(0.06 + 0.04 * walk, -0.27, 0.02 + 0.05 * walk);
        var upright = side + Turn(0.02 + 0.20 * walk, 0.02, 1.40);
        var low = At(0.62, -0.42 * stroke, 0.03);
        var high = At(-0.10, 0.10 * stroke, 1.12);
        var foot = side + (low - side) * sweeping;
        var top = upright + (high - upright) * sweeping;
        var along = (top - foot).Normalized;
        top = foot + along * 1.40;
        Broom(foot, along, top);

        // right hand on the broom; the left one swings free, or takes the broom too when sweeping
        Vector3d onRight = foot + along * (0.74 + 0.22 * sweeping), onLeft = foot + along * 1.22;
        var free = At(-0.02 + 0.10 * Math.Sin(gait.Phase * Math.PI * 2) * walk, 0.215, 0.60 + breath);
        Arm(Carried, 0, free + (onLeft - free) * sweeping, twist);
        Arm(Carried, 1, onRight, twist);

        hard.Commit(hardMesh);
        glow.Commit(glowMesh);
    }

    private void Arm(Func<Vector3d, Vector3d> carried, int i, Vector3d hand, double twist)
    {
        int k = i == 0 ? -1 : 1, first = i == 0 ? WitchBody.ArmL : WitchBody.ArmR;
        var shoulder = carried(WitchBody.Shoulder(k));
        var elbow = Hunter3D.Bend(shoulder, hand, WitchBody.UpperArm, WitchBody.Forearm + 0.04, shoulder + Turn(-0.5, -0.45 * k, -0.6, twist));
        var way = (hand - elbow).Normalized;
        var wrist = hand - way * 0.04;
        body.Place(first, shoulder, elbow, heading + twist, true);
        body.Place(first + 1, elbow, wrist, heading + twist, true);
        body.Place(first + 2, wrist, wrist + way * 0.07, heading + twist);
    }

    private void Tube(Vector3d a, Vector3d b, double ra, double rb, Color c, int n = 7) => Hunter3D.Ring(hard, a, b, ra, rb, c, n);

    private void Broom(Vector3d foot, Vector3d along, Vector3d top)
    {
        var u = along.Cross(Turn(1, 0, 0)).Normalized;
        var v = along.Cross(u);
        // the knotted stick
        double[] at = { 0.30, 0.55, 0.78, 0.98, 1.16, 1.31, 1.40 };
        double[] off = { 0, 0.014, -0.012, 0.010, -0.024, -0.006, 0.040 };
        var last = foot + along * at[0];
        for (int i = 1; i < at.Length; i++)
        {
            var next = foot + along * at[i] + u * off[i];
            Tube(last, next, 0.020, 0.019, Wood);
            last = next;
        }
        Tube(last, last + along * 0.02, 0.026, 0.022, Wood);
        // the straw, tied twice
        var neck = foot + along * 0.36;
        for (int i = 0; i < 26; i++)
        {
            double a = i * 2.399, r = 0.020 + 0.075 * ((i * 7) % 11) / 11.0, short_ = 0.035 * ((i * 5) % 7) / 7.0;
            var end = foot + along * short_ + (u * Math.Cos(a) + v * Math.Sin(a)) * r;
            Tube(neck + (u * Math.Cos(a) + v * Math.Sin(a)) * 0.018, end, 0.017, 0.004, i % 3 == 0 ? StrawDark : Straw, 4);
        }
        foreach (double h in new[] { 0.33, 0.37 }) Tube(foot + along * h, foot + along * (h + 0.018), 0.046 - (h - 0.33) * 0.4, 0.046 - (h - 0.33) * 0.4, Cord, 9);

        // the bottle hangs from the top and keeps upright
        var tie = foot + along * 1.20 + u * -0.02;
        var down = new Vector3d(0, 0, -1);
        var hang = tie + Turn(0.055, 0, 0) + down * 0.085;
        Tube(tie, hang, 0.004, 0.004, Cord, 4);
        Tube(hang, hang + down * 0.025, 0.014, 0.016, Cork, 7);
        var light = new Color(0.62f, 0.85f, 0.32f);
        Hunter3D.Ring(glow, hang + down * 0.025, hang + down * 0.050, 0.016, 0.040, light, 9);
        Hunter3D.Ring(glow, hang + down * 0.050, hang + down * 0.090, 0.040, 0.038, light, 9);
        Hunter3D.Ring(glow, hang + down * 0.090, hang + down * 0.104, 0.038, 0.014, light, 9);
    }
}
