using Godot;
using g3;
using LanternLane.Vigil.Core.Duel;
using LanternLane.Vigil.Core.Geometry;
using static LanternLane.Vigil.Godot.Study.StudyGeometry;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// The thin brick wall of <see cref="HoleRoom"/> as it stands, the line that is being drawn on it, and the pieces that fell out of it: each keeps its
/// bricks wherever it is carried. A fresh edge glows for a while, then the raw brick is seen.
/// </summary>
public sealed partial class CutWallView : Node3D
{
    private const double Falls = 0.55, Moves = 0.28, Glows = 2.6, FloorAt = 0.07;

    private readonly HoleRoom room;
    private readonly ShaderMaterial bricks = Surfaces.Of("bricks-sooty", cutaway: true), raw = Surfaces.Of("wall-stone-plain", cutaway: true);
    private readonly Node3D wall = new();
    private int wallShown = -1;
    private readonly Dictionary<int, Piece> pieces = new();
    private readonly List<(GeneralPolygon2d Shape, double Age, double Side)> embers = new();
    private readonly MeshBin lines = new();
    private readonly ArrayMesh lineMesh = new();
    private readonly OmniLight3D spark = new() { LightColor = new Color(1f, 0.62f, 0.28f), OmniRange = 2.2f, OmniAttenuation = 1.4f, LightEnergy = 0, ShadowEnabled = false, LightVolumetricFogEnergy = 0 };
    private readonly Motes motes = new();
    private double open;

    /// <summary>A piece has come down on the floor.</summary>
    public event Action<Vector2d>? Landed;

    private sealed class Piece
    {
        public required Node3D Node;
        public int Shown = -1;
        public required Transform3D From;
        public double Since;
        public required string State;
        public bool Down;
    }

    public CutWallView(HoleRoom room)
    {
        this.room = room;
        AddChild(wall);
        AddChild(new MeshInstance3D { Mesh = lineMesh, MaterialOverride = Stage.Shade("shine"), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        AddChild(spark);
        AddChild(motes);
        foreach (var m in new[] { bricks, raw })
        {
            m.SetShaderParameter("clear_from", 0.12f);
            m.SetShaderParameter("clear_most", 1f);
        }
    }

    private static readonly Color Face = new(0.47f, 0.46f, 0.49f);

    /// <summary>A flat piece of the wall, x to the side, y up, z towards the camera, with its faces in one bin and its broken sides in the other.</summary>
    private static void Slab(MeshBin faces, MeshBin sides, GeneralPolygon2d shape, double thick, Vector2d from, int side)
    {
        double half = thick / 2;
        static Vector3d Up(double x, double y, double z) => new(x, -z, y);
        if (Triangulate(shape, 25, 0.10) is { } m)
            foreach (var t in m.Triangles)
            {
                Vector2d a = m.Positions[t.a], b = m.Positions[t.b], c = m.Positions[t.c], mid = (a + b + c) / 3 + from;
                var tone = Shade(1 + 0.10 * StoneMason.Noise(mid.x * 1.3, mid.y * 1.3, 4), Face);
                foreach (int s in new[] { 1, -1 }) faces.Tri(Up(a.x, a.y, s * half), Up(b.x, b.y, s * half), Up(c.x, c.y, s * half), Up(0, 0, s), tone);
            }
        foreach (var ring in shape.Holes.Prepend(shape.Outer))
            for (int e = 0; e < ring.VertexCount; e++)
            {
                Vector2d a = ring[e], b = ring[(e + 1) % ring.VertexCount];
                double len = a.Distance(b);
                if (len < 1e-6) continue;
                var n = new Vector2d(b.y - a.y, a.x - b.x) / len;
                int parts = Math.Max(1, (int)Math.Ceiling(len / 0.06));
                const int rows = 4;
                Vector3d P(int i, int k)
                {
                    var p = a + (b - a) * (i / (double)parts);
                    double z = -half + thick * k / rows;
                    // it breaks unevenly between the two faces, by its place in the wall only, so that hole and piece agree
                    if (k is > 0 and < rows) p += n * (0.020 * StoneMason.Noise((p.x * side + from.x) * 13, (p.y + from.y) * 13, z * 21));
                    return Up(p.x, p.y, z);
                }
                for (int i = 0; i < parts; i++)
                {
                    var q = a + (b - a) * ((i + 0.5) / parts) + from;
                    bool mortar = Math.Abs(Math.IEEERemainder(q.y - 0.06, 0.125)) < 0.013;
                    for (int k = 0; k < rows; k++)
                    {
                        var c = Shade(1 + 0.22 * StoneMason.Noise(q.x * 9, q.y * 9, k * 1.7), mortar ? new Color(0.62f, 0.59f, 0.52f) : new Color(0.72f, 0.44f, 0.34f));
                        sides.Tri(P(i, k), P(i + 1, k), P(i + 1, k + 1), Up(n.x, n.y, 0), c);
                        sides.Tri(P(i, k), P(i + 1, k + 1), P(i, k + 1), Up(n.x, n.y, 0), c);
                    }
                }
            }
    }

    private static Color Shade(double k, Color c) => new((float)(c.R * k), (float)(c.G * k), (float)(c.B * k));

    private void ShowWall()
    {
        wallShown = room.Wall.Version;
        foreach (var n in wall.GetChildren()) n.QueueFree();
        MeshBin faces = new(), sides = new(), cast = new();
        foreach (var s in room.Wall.Stands)
        {
            Slab(faces, sides, s, HoleRoom.Thick, Vector2d.Zero, 1);
            // thinner than what is seen, so that the wall does not stand in its own shadow
            Slab(cast, cast, s, HoleRoom.Thick * 0.4, Vector2d.Zero, 1);
        }
        var on = new Node3D { Position = new Vector3(0, 0, (float)-HoleRoom.WallY) };
        on.AddChild(faces.Node(bricks));
        on.AddChild(sides.Node(raw));
        var caster = cast.Node(new StandardMaterial3D { CullMode = BaseMaterial3D.CullModeEnum.Disabled });
        caster.CastShadow = GeometryInstance3D.ShadowCastingSetting.ShadowsOnly;
        on.AddChild(caster);
        wall.AddChild(on);
    }

    private static ShaderMaterial Loose(string skin, Vector3 from)
    {
        var m = (ShaderMaterial)Surfaces.Of(skin).Duplicate();
        m.SetShaderParameter("loose", true);
        m.SetShaderParameter("cut_from", from);
        return m;
    }

    private void ShowPiece(WallPiece p, Piece show)
    {
        show.Shown = p.Version;
        foreach (var n in show.Node.GetChildren()) n.QueueFree();
        MeshBin faces = new(), sides = new();
        Slab(faces, sides, p.Shape, HoleRoom.Thick, p.From, p.Side);
        var from = new Vector3((float)p.From.x, (float)p.From.y, (float)-HoleRoom.WallY);
        show.Node.AddChild(faces.Node(Loose("bricks-sooty", from), castsShadow: !p.Carried));
        show.Node.AddChild(sides.Node(Loose("wall-stone-plain", from), castsShadow: !p.Carried));
    }

    private static Basis Turn(Vector3d right, Vector3d up) => new(MeshBin.ToGodot(right), MeshBin.ToGodot(up), MeshBin.ToGodot(right).Cross(MeshBin.ToGodot(up)));

    private static Transform3D InWall(WallPiece p) => new(Turn(new(p.Side, 0, 0), new(0, 0, 1)), MeshBin.ToGodot(new Vector3d(p.From.x, HoleRoom.WallY, p.From.y)));

    private static Transform3D Wanted(WallPiece p, DuelSimulation sim)
    {
        if (p.Carried)
        {
            var side = sim.Aim.Perp;
            var ahead = sim.Hunter + sim.Aim * 0.62;
            double high = Math.Max(1.05, 0.10 - p.Shape.Outer.Bounds.Min.y);
            // leaning a little towards whoever carries it
            var up = new Vector3d(-0.10 * sim.Aim.x, -0.10 * sim.Aim.y, 1).Normalized;
            return new(Turn(new(side.x, side.y, 0), up), MeshBin.ToGodot(new Vector3d(ahead.x, ahead.y, high)));
        }
        return new(Turn(new(p.Up.Perp.x, p.Up.Perp.y, 0), new(p.Up.x, p.Up.y, 0)), MeshBin.ToGodot(new Vector3d(p.At.x, p.At.y, FloorAt + HoleRoom.Thick / 2)));
    }

    private static string State(WallPiece p) => p.Carried ? "carried" : p.Gone ? "gone" : p.Bridge ? "bridge" : $"lies {p.At.x:0.000} {p.At.y:0.000}";

    /// <summary>How high somebody stands who steps on a piece.</summary>
    public double Underfoot(Vector2d at)
    {
        double most = 0;
        foreach (var p in room.Pieces)
        {
            if (p.Carried || p.Gone || pieces.TryGetValue(p.Id, out var s) && !s.Down) continue;
            var o = p.OnFloor();
            double off = o.Outer.Contains(at) ? 0 : Math.Sqrt(o.Outer.DistanceSquared(at));
            most = Math.Max(most, (FloorAt + HoleRoom.Thick) * Math.Clamp(1 - off / 0.16, 0, 1));
        }
        return most;
    }

    public void Broke(Vector2d at) { motes.Struck(at, 0.9, 2.2); motes.Struck(at, 0.4, 1.6); }

    public void Bitten(Vector2d at) => motes.Struck(at, 1.0, 1.3);

    /// <summary>With every step of the rules.</summary>
    public void Step(DuelSimulation sim, double delta)
    {
        if (wallShown != room.Wall.Version) ShowWall();
        // seen from behind, the wall gives way far around the figures; from the front it hides what stands behind it
        bool behind = sim.Hunter.y > HoleRoom.WallY;
        open += ((behind ? 1 : 0) - open) * (1 - Math.Exp(-5 * delta));
        var clear = new Vector2(Mathf.Lerp(0.001f, 3.4f, (float)open), Mathf.Lerp(0.002f, 5.6f, (float)open));
        bricks.SetShaderParameter("clear_size", clear);
        raw.SetShaderParameter("clear_size", clear);

        foreach (var p in room.Pieces)
        {
            if (!pieces.TryGetValue(p.Id, out var s))
            {
                pieces[p.Id] = s = new Piece { Node = new Node3D { Transform = InWall(p) }, From = InWall(p), State = State(p) };
                AddChild(s.Node);
                embers.Add((p.Side > 0 ? StoneBreak.Shift(p.Shape, p.From) : StoneBreak.Shift(WallPiece.Turned(p.Shape), p.From), 0, p.Side));
                motes.Struck(new(p.From.x, HoleRoom.WallY), 0.3, 0.9);
            }
            if (s.State != State(p))
            {
                (s.From, s.Since, s.State) = (s.Node.Transform, 0, State(p));
                s.Shown = -1;
            }
            if (s.Shown != p.Version) ShowPiece(p, s);
            s.Since += delta;
            if (p.Gone)
            {
                // over the edge and down, or broken to bits in the hands
                bool down = HoleRoom.Over(p.At) && s.Since < 1.2;
                s.Node.Visible = down;
                if (down) s.Node.Transform = new(s.From.Basis.Rotated(Vector3.Right, (float)(-1.8 * s.Since)), s.From.Origin + new Vector3(0, (float)(-4.9 * s.Since * s.Since), (float)(-0.8 * s.Since)));
                continue;
            }
            bool falls = !s.Down && !p.Carried;
            double t = Math.Min(1, s.Since / (falls ? Falls : Moves)), u = falls ? t * t : t * t * (3 - 2 * t);
            var to = Wanted(p, sim);
            var at = s.From.Origin.Lerp(to.Origin, (float)u);
            // falling, it turns about its foot: its middle goes round in an arc
            if (falls) at.Y = Mathf.Lerp(to.Origin.Y, s.From.Origin.Y, Mathf.Cos((float)(u * Math.PI / 2)));
            s.Node.Transform = new(new Basis(s.From.Basis.GetRotationQuaternion().Slerp(to.Basis.GetRotationQuaternion(), (float)u)), at);
            if (t < 1 || s.Down) continue;
            s.Down = true;
            if (p.Carried) continue;
            foreach (double k in new[] { -0.4, 0, 0.4 }) motes.Struck(p.At + p.Up * (p.Shape.Outer.Bounds.Height * k), 0.05, 1.2);
            Landed?.Invoke(p.At);
        }

        for (int i = 0; i < embers.Count; i++) embers[i] = embers[i] with { Age = embers[i].Age + delta };
        embers.RemoveAll(e => e.Age > Glows);
        spark.LightEnergy *= (float)Math.Exp(-9 * delta);
        motes.Step(delta);
    }

    /// <summary>Before every picture.</summary>
    public void Draw(DuelSimulation sim)
    {
        lines.Clear();
        foreach (var (shape, age, side) in embers)
        {
            float left = (float)(1 - age / Glows);
            foreach (var ring in shape.Holes.Prepend(shape.Outer))
                Ribbon(ring.Vertices.Append(ring[0]).ToList(), side, 0.035, new Color(1f, 0.16f + 0.30f * left, 0.03f + 0.12f * left * left, 1.3f * left * left));
        }
        if (room.Line.Count > 0)
        {
            double side = sim.Hunter.y < HoleRoom.WallY ? 1 : -1;
            Ribbon(room.Line, side, 0.10, new Color(1f, 0.30f, 0.04f, 0.45f));
            Ribbon(room.Line, side, 0.030, new Color(1f, 0.62f, 0.22f, 1.6f));
            var tip = room.Line[^1];
            spark.Position = MeshBin.ToGodot(new Vector3d(tip.x, HoleRoom.WallY - side * 0.30, tip.y));
            spark.LightEnergy = StrongLight.Runs ? 2.6f : 1.2f;
        }
        lines.Commit(lineMesh);
        motes.Draw();
    }

    /// <summary>A glowing band on the face of the wall, brightest in its middle.</summary>
    private void Ribbon(IReadOnlyList<Vector2d> way, double side, double wide, Color c)
    {
        double y = HoleRoom.WallY - side * (HoleRoom.Thick / 2 + 0.012);
        var gone = new Color(c.R, c.G, c.B, 0);
        Vector3d On(Vector2d p) => new(p.x, y, p.y);
        for (int i = 0; i + 1 < way.Count; i++)
        {
            Vector2d a = way[i], b = way[i + 1], d = b - a;
            if (d.Length < 1e-5) continue;
            d.Normalize();
            var n = d.Perp * wide;
            var to = new Vector3d(0, -side, 0);
            foreach (int s in new[] { 1, -1 })
            {
                lines.Tri(On(a), On(b), On(b + n * s), to, c, c, gone);
                lines.Tri(On(a), On(b + n * s), On(a + n * s), to, c, gone, gone);
            }
        }
    }
}
