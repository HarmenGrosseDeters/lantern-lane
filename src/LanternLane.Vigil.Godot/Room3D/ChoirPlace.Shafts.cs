using Godot;
using g3;
using g3.Clipper2;
using LanternLane.Vigil.Core.Duel;
using LanternLane.Vigil.Core.Geometry;
using static LanternLane.Vigil.Godot.Study.StudyGeometry;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// What the pillars carry. The rules know the lower 2.24 m, which break under a heavy blow. For the flat camera a slimmer shaft stands on
/// it, with a capital and the start of the arches that leave the picture at the top. It is laid of single stones: when the pillar falls they come down
/// apart at their joints, break up and are gone, so that nothing lies where the rules have free floor. A shaft that would hide a fighter
/// or a warning turns into a grid as a whole.
/// </summary>
public sealed partial class ChoirPlace
{
    private sealed class Shaft
    {
        public required LevelObstacle Stone;
        public required Vector2d At;
        public required Node3D Node;
        public required ShaderMaterial Skin;
        public required List<(RigidBody3D Body, float Mass)> Blocks;
        public double Open, Down = -1;
    }

    private readonly List<Shaft> shafts = new();
    /// <summary>Where the part that the rules know ends.</summary>
    public const double Foot = 2.24;
    /// <summary>The width of the shaft as a share of the foot, and the heights at which the capital begins and ends.</summary>
    private const double Slim = 0.74, Neck = 3.62, Spring = 3.98, ArchRadius = 2.4;
    private const double Lies = 1.4, Sinks = 0.7;

    private void BuildShafts()
    {
        foreach (var o in sim.Level.Obstacles)
            if (o.Active && o.Kind == ObstacleKind.BrittlePillar) shafts.Add(BuildShaft(o));
    }

    /// <summary>The outline around its own middle, made smaller or larger.</summary>
    private static GeneralPolygon2d Scaled(GeneralPolygon2d shape, double by) => new(new Polygon2d(shape.Outer.Vertices.Select(v => v * by)));

    private Shaft BuildShaft(LevelObstacle o)
    {
        var at = VigilLevelGeometry.ComputeCentroid(whole[o.Id].Outer);
        var foot = StoneBreak.Shift(whole[o.Id], -at);
        double reach = foot.Outer.Vertices.Max(v => v.Length);
        var skin = (ShaderMaterial)wall.Duplicate();
        var node = new Node3D { Position = MeshBin.ToGodot(at) };
        AddChild(node);
        var all = new MeshBin();
        var blocks = new List<(RigidBody3D, float)>();

        void Lay(GeneralPolygon2d outline, double z0, double z1, int number, Func<Vector3d, Vector3d>? place = null, double bevel = 0.035)
        {
            place ??= p => p;
            var colour = StoneSolid.Tone(number);
            var cut = Carved(0.03, bevel, 0.010, place);
            StoneMason.Block(all, outline, z0, z1, colour, cut, mark);
            // the same stone for itself, around its own middle and with an underside
            var c = outline.Outer.Vertices.Aggregate(Vector2d.Zero, (a, v) => a + v) / outline.Outer.VertexCount;
            var middle = place(new Vector3d(c.x, c.y, (z0 + z1) / 2));
            var own = new MeshBin();
            StoneMason.Block(own, outline, z0, z1, colour, Carved(0.06, bevel, 0.010, p => place(p) - middle), mark++);
            var under = Triangulate(outline);
            if (under != null)
                foreach (var t in under.Triangles)
                {
                    Vector3d P(int i) => place(new Vector3d(under.Positions[i].x, under.Positions[i].y, z0)) - middle;
                    own.Tri(P(t.a), P(t.b), P(t.c), place(Vector3d.Zero) - place(new Vector3d(0, 0, 1)), new Color(1.0f, 0.88f, 0.74f));
                }
            var body = new RigidBody3D { Position = MeshBin.ToGodot(new Vector3d(at.x, at.y, 0) + middle), AngularDamp = 0.8f, Freeze = true, Visible = false, CollisionLayer = 0, CollisionMask = 0, PhysicsMaterialOverride = new PhysicsMaterial { Friction = 0.9f, Bounce = 0.05f } };
            var corners = outline.Outer.Vertices.SelectMany(v => new[] { MeshBin.ToGodot(place(new Vector3d(v.x, v.y, z0)) - middle), MeshBin.ToGodot(place(new Vector3d(v.x, v.y, z1)) - middle) }).ToArray();
            body.AddChild(new CollisionShape3D { Shape = new ConvexPolygonShape3D { Points = corners } });
            body.AddChild(own.Node(stone));
            AddChild(body);
            blocks.Add((body, (float)(outline.Area * (z1 - z0) * 2200)));
        }

        // courses of three stones each, every second one turned
        void Course(GeneralPolygon2d outline, double z0, double z1, int number, double bevel = 0.035)
        {
            for (int k = 0; k < 3; k++)
            {
                double a = (k * 2 + number % 2) * Math.PI / 3, b = a + 2 * Math.PI / 3, far = 3 * reach;
                var wedge = Poly(Vector2d.Zero, new Vector2d(Math.Cos(a), Math.Sin(a)) * far, new Vector2d(Math.Cos((a + b) / 2), Math.Sin((a + b) / 2)) * far, new Vector2d(Math.Cos(b), Math.Sin(b)) * far);
                foreach (var part in Clipper2Polygons.Intersection(new[] { outline }, new[] { wedge }).Polygons)
                    foreach (var s in Offset(part, -0.004)) Lay(s, z0, z1, number, null, bevel);
            }
        }

        Course(Scaled(foot, 0.90), Foot - 0.02, Foot + 0.13, 6, 0.05);
        for (int k = 0; k < 3; k++) Course(Scaled(foot, Slim), Foot + 0.14 + k * (Neck - Foot - 0.15) / 3, Foot + 0.14 + (k + 1) * (Neck - Foot - 0.15) / 3 - 0.01, 7 + k);
        Course(Scaled(foot, Slim + 0.10), Neck, Neck + 0.12, 10, 0.03);
        Course(Scaled(foot, Slim + 0.24), Neck + 0.13, Spring, 11, 0.06);
        // the start of an arch to each side, drawn in its own plane: x away from the pillar, y upwards
        for (int side = 0; side < 4; side++)
        {
            var d = new Vector2d(Math.Cos(side * Math.PI / 2), Math.Sin(side * Math.PI / 2));
            var n = d.Perp;
            // a stone has no back, and the villa is always looked at from the south
            if ((villa || crypt) && side % 2 == 0) n = new Vector2d(0, -1);
            Vector3d Place(Vector3d p) => new(d.x * p.x + n.x * p.z, d.y * p.x + n.y * p.z, p.y);
            double inner = reach * Slim * 0.35, thick = reach * 0.42;
            if (villa)
            {
                // here they go on: across the room to each other and to the ribs from the walls, along it up to the ribs of the vault
                double far = side % 2 == 0 ? 3 : 2.45, high = side % 2 == 0 ? 3.05 : 4.3;
                // the library's vault is too high for them: there three whole arches go across the room, from wall to pillar to pillar to wall
                bool outer = library && (d.x > 0) != (at.x < Core.Villa.Library.Width / 2);
                if (library && side % 2 == 1) continue;
                if (library) (far, high) = outer ? (Math.Min(at.x, Core.Villa.Library.Width - at.x) / 2 + inner / 2, 2.9) : (Core.Villa.Library.Width / 2 - Math.Min(at.x, Core.Villa.Library.Width - at.x), 3.7);
                int stones = library ? 12 : 9;
                Vector2d On(double t) => new(inner + (far - inner) * (1 - Math.Cos(t)), Spring + high * Math.Sin(t));
                Vector2d Q(double t, double r) => On(t) + (On(t + 0.01) - On(t - 0.01)).Normalized.Perp * -r;
                for (int k = 0; k < stones; k++)
                {
                    double t0 = k * 1.56 / stones + 0.002, t1 = (k + 1) * 1.56 / stones;
                    Lay(Poly(Q(t0, 0), Q(t0, thick), Q(t1, thick), Q(t1, 0)), -0.17, 0.17, 12 + k, Place, 0.04);
                    // its other half comes down at the wall
                    if (outer) Lay(Poly(Q(t0, 0), Q(t0, thick), Q(t1, thick), Q(t1, 0)), -0.17, 0.17, 24 + k, p => Place(new(2 * far - p.x, p.y, p.z)), 0.04);
                }
                continue;
            }
            if (crypt)
            {
                // pointed arches to the next pillar on every side, and over to the wall where there is none
                if (side == 3 && at.y < north / 2) continue;
                double wallAt = side switch { 0 => east - at.x, 1 => north - at.y, 2 => at.x, _ => 99 };
                bool last = wallAt < 4.2;
                double next = last ? wallAt : side % 2 == 0 ? Neighbour(at, d) : north - 2 * Math.Min(at.y, north - at.y);
                double half = next / 2, rise = 1.2 + 0.55 * half;
                const double top = 1.25;
                const int stones = 7;
                Vector2d Along(double t) => new(inner + (half - inner) * (1 - Math.Cos(t)) / (1 - Math.Cos(top)), Spring + rise * Math.Sin(t) / Math.Sin(top));
                Vector2d Edge(double t, double r) => Along(t) + (Along(t + 0.01) - Along(t - 0.01)).Normalized.Perp * -r;
                for (int k = 0; k < stones; k++)
                {
                    double t0 = k * top / stones + 0.002, t1 = (k + 1) * top / stones;
                    var arch = Poly(Edge(t0, 0), Edge(t0, thick), Edge(t1, thick), Edge(t1, 0));
                    Lay(arch, -0.17, 0.17, 12 + k, Place, 0.04);
                    if (last) Lay(arch, -0.17, 0.17, 24 + k, p => Place(new(next - p.x, p.y, p.z)), 0.04);
                }
                continue;
            }
            for (int k = 0; k < 4; k++)
            {
                Vector2d P(double t, double r) => new(inner + ArchRadius - (ArchRadius - r) * Math.Cos(t), Spring + (ArchRadius - r) * Math.Sin(t));
                double t0 = k * 0.19 + 0.003, t1 = (k + 1) * 0.19;
                Lay(Poly(P(t0, 0), P(t0, thick), P(t1, thick), P(t1, 0)), -0.17, 0.17, 12 + k, Place, 0.04);
            }
        }
        Put(all, skin, node);
        // the shadow of the foot ends with the foot, or the slimmer shaft would stand in it
        var cast = new MeshBin();
        StoneMason.ShadowCaster(cast, Scaled(foot, Slim), 6);
        var caster = cast.Node(new StandardMaterial3D { CullMode = BaseMaterial3D.CullModeEnum.Front });
        caster.CastShadow = GeometryInstance3D.ShadowCastingSetting.ShadowsOnly;
        node.AddChild(caster);
        return new Shaft { Stone = o, At = at, Node = node, Skin = skin, Blocks = blocks };
    }

    /// <summary>How far the next pillar stands in this direction.</summary>
    private double Neighbour(Vector2d at, Vector2d d) => sim.Level.Obstacles.Where(o => o.Kind == ObstacleKind.BrittlePillar).Select(o => VigilLevelGeometry.ComputeCentroid(whole[o.Id].Outer) - at)
        .Where(v => v.Dot(d) > 1 && Math.Abs(v.DotPerp(d)) < 0.5).Select(v => v.Dot(d)).DefaultIfEmpty(4.6).Min();

    /// <summary>Opens what hides somebody and lets fall what has lost its foot.</summary>
    public void Shafts(double dt, Vector3 camera)
    {
        foreach (var l in heap) l.Settle(dt);
        heap.RemoveAll(l => l.Time > Lies + Sinks);
        if (shafts.Count == 0) return;
        var seen = Sight.Matters(sim).ToList();
        var figures = wall.GetShaderParameter("figures");
        foreach (var s in shafts)
        {
            if (s.Down >= 0) { Crumble(s, dt); continue; }
            if (!s.Stone.Active && !pillars.ContainsKey(s.Stone.Id)) { Collapse(s); continue; }
            double want = seen.Count == 0 ? 0 : seen.Max(p => Sight.Hides(MeshBin.ToGame(camera), camera.Y, s.At, Reach(s.Stone), Foot, p.At, p.Height));
            s.Open += (want - s.Open) * (1 - Math.Exp(-(want > s.Open ? 9 : 4) * dt));
            s.Skin.SetShaderParameter("open", s.Open);
            s.Skin.SetShaderParameter("figures", figures);
        }
    }

    /// <summary>Half the width of the shaft on this pillar.</summary>
    public static double Reach(LevelObstacle o) => Math.Sqrt(o.Polygon.Area / Math.PI) * Slim;

    private static void Collapse(Shaft s)
    {
        s.Down = 0;
        s.Node.QueueFree();
        var dice = new Random(s.Stone.Id * 7 + 3);
        foreach (var (body, mass) in s.Blocks)
        {
            (body.Visible, body.Mass, body.CollisionLayer, body.CollisionMask, body.Freeze) = (true, Math.Max(1, mass), 1, 1, false);
            // the lowest go first and to the side, the rest comes down into the gap
            float high = body.Position.Y - (float)Foot;
            var out1 = new Vector3((float)(dice.NextDouble() - 0.5), 0, (float)(dice.NextDouble() - 0.5)) * 1.6f;
            body.LinearVelocity = out1 + Vector3.Down * 0.3f * high;
            body.AngularVelocity = new Vector3((float)dice.NextDouble() - 0.5f, (float)dice.NextDouble() - 0.5f, (float)dice.NextDouble() - 0.5f) * 3f;
        }
    }

    /// <summary>What is left of the foot. It lies as it fell for a moment and then breaks up to low rubble, because the fighters walk over it.</summary>
    private sealed class Lump
    {
        public required RigidBody3D Body;
        public required Vector3[] Hull;
        public required double Low;
        public double Time;
        private double from, to;

        public void Settle(double dt)
        {
            Time += dt;
            if (Time < Lies) return;
            if (!Body.Freeze)
            {
                (Body.Freeze, Body.CollisionLayer, Body.CollisionMask) = (true, 0, 0);
                from = Body.Position.Y;
                to = Math.Min(from, from + Low - Hull.Max(h => (Body.Transform * h).Y));
            }
            double t = Math.Clamp((Time - Lies) / Sinks, 0, 1);
            Body.Position = Body.Position with { Y = (float)(from + (to - from) * t * t * (3 - 2 * t)) };
        }
    }

    private readonly List<Lump> heap = new();

    private static void Crumble(Shaft s, double dt)
    {
        double was = s.Down;
        s.Down += dt;
        if (was > Lies + Sinks + 0.6) return;
        for (int i = 0; i < s.Blocks.Count; i++)
        {
            var body = s.Blocks[i].Body;
            double t = s.Down - Lies - 0.05 * (i % 12);
            if (t < 0 || !GodotObject.IsInstanceValid(body)) continue;
            if (!body.Freeze) (body.Freeze, body.CollisionLayer, body.CollisionMask) = (true, 0, 0);
            if (t > Sinks) { body.QueueFree(); continue; }
            body.Position += Vector3.Down * (float)(0.75 * dt);
        }
    }
}
