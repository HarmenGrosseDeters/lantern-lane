using Godot;
using g3;
using static LanternLane.Vigil.Godot.Study.StudyGeometry;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>A ghost: a torn sheet over something that is not there. Moving the skull, shoulders and claws under it moves the sheet.</summary>
public sealed partial class Ghost3D : Node3D
{
    private readonly MeshBin veil = new(), dark = new(), eyes = new();
    private readonly ArrayMesh veilMesh = new(), darkMesh = new(), eyeMesh = new();
    private readonly Cloth sheet;
    private readonly List<Cloth.Ball> body = new();
    private double clock, heading;
    private Vector2d pos, vel;
    private Vector3d skull;

    public Ghost3D(Material spirit, Material glow, Vector2d at, double facing)
    {
        AddChild(new MeshInstance3D { Mesh = veilMesh, MaterialOverride = spirit, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        AddChild(new MeshInstance3D { Mesh = darkMesh, MaterialOverride = glow, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        AddChild(new MeshInstance3D { Mesh = eyeMesh, MaterialOverride = glow, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        pos = at;
        heading = facing;

        // the pattern: a round sheet with a ragged hem, longer behind; the crown lies over the skull
        var pts = new List<Vector2d>();
        var rng = new Random(8);
        const int n = 44;
        for (int i = 0; i < n; i++)
        {
            double a = Math.PI * 2 * i / n;
            double r = 1.42 - 0.18 * Math.Cos(a) + (i % 2 == 0 ? 0.10 : -0.16) * (0.6 + rng.NextDouble());
            pts.Add(new Vector2d(Math.Cos(a) * r, Math.Sin(a) * r));
        }
        Pose();
        sheet = new Cloth(Poly(pts.ToArray()), 0.011, p => skull + Turn(p.x * 0.55, p.y * 0.55, 0.25 - 0.55 * p.Length), p => p.Length < Hood)
        { Gravity = 5.0, Drag = 2.4, Floor = 0.10, Rounds = 9 };
        for (int i = 0; i < 260; i++) Step(1 / 60.0, at, Vector2d.Zero, facing);
    }

    private Vector3d Turn(double forward, double left, double up) =>
        new(Math.Cos(heading) * forward - Math.Sin(heading) * left, Math.Sin(heading) * forward + Math.Cos(heading) * left, up);

    /// <summary>The face turns a little towards the camera, so that it can be read from every side.</summary>
    private Vector3d Face(double forward, double left, double up) => GhostFace.Frame(heading)(forward, left, up);

    private const double Hood = 0.36, Skull = 0.21;

    /// <summary>The middle of the sheet lies on the skull like a hood and turns with the face.</summary>
    private Vector3d Crown(Vector2d p)
    {
        double r = p.Length, a = r / Skull;
        if (r < 1e-9) return skull + Face(0, 0, Skull);
        return skull + Face(Math.Sin(a) * p.x / r * Skull, Math.Sin(a) * p.y / r * Skull * 0.92, Math.Cos(a) * Skull);
    }

    private void Pose()
    {
        double sway = Math.Sin(clock * 1.5), breath = Math.Sin(clock * 2.3);
        skull = new Vector3d(pos.x, pos.y, 1.50 + 0.05 * breath) + Turn(0.10, 0.03 * sway, 0);
        body.Clear();
        body.Add(new(skull, 0.20));
        body.Add(new(skull + Turn(-0.12, 0.21, -0.42), 0.16));
        body.Add(new(skull + Turn(-0.12, -0.21, -0.42), 0.16));
        body.Add(new(skull + Turn(-0.10, 0, -0.75), 0.20));
        // two claws reach forward under the sheet
        for (int i = 0; i < 3; i++)
        {
            double t = (i + 1) / 3.0;
            body.Add(new(skull + Turn(-0.02 + 0.40 * t, 0.27 + 0.30 * t, -0.42 + 0.16 * t + 0.05 * sway), 0.13 - 0.012 * i));
            body.Add(new(skull + Turn(-0.02 + 0.44 * t, -0.27 - 0.28 * t, -0.44 + 0.10 * t - 0.05 * sway), 0.13 - 0.012 * i));
        }
    }

    public void Step(double dt, Vector2d position, Vector2d velocity, double facing)
    {
        clock += dt;
        pos = position;
        vel = velocity;
        heading += Math.IEEERemainder(facing - heading, Math.PI * 2) * (1 - Math.Exp(-5 * dt));
        Pose();
        sheet?.Step(dt, Crown, body, p => new Vector3d(
            Math.Sin(clock * 1.9 + p.z * 5) * 0.9 - vel.x * 0.7,
            Math.Cos(clock * 1.5 + p.z * 4) * 0.9 - vel.y * 0.7,
            p.z < 0.5 ? 1.8 * Math.Sin(clock * 2.6 + p.x * 4) : 0));
    }

    public void Draw()
    {
        veil.Clear();
        dark.Clear();
        eyes.Clear();
        sheet.Draw(veil, p =>
        {
            float a = (float)Math.Clamp((1.62 - p.Length) / 0.55, 0.0, 1);
            return new Color(1, 1, 1, 0.98f * a);
        });
        GhostFace.Draw(dark, eyes, skull, 1, Face, GhostFace.Calm);
        veil.Commit(veilMesh);
        dark.Commit(darkMesh);
        eyes.Commit(eyeMesh);
    }
}
