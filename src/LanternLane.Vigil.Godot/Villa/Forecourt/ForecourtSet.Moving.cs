using Godot;
using g3;
using LanternLane.Vigil.Core.Duel;
using LanternLane.Vigil.Core.Geometry;
using LanternLane.Vigil.Core.Villa;
using LanternLane.Vigil.Godot.Room3D;

namespace LanternLane.Vigil.Godot.Villa;

/// <summary>What moves in the yard: the boards on the well, whoever climbs out from under them, and the leaf of the front door.</summary>
public partial class ForecourtSet
{
    private ForecourtYard? visit;
    private DuelSimulation? sim;
    private Node3D lid = null!, climber = null!, leaf = null!;
    private Node3D[]? halves;
    /// <summary>Seconds since the boards burst and since the door gave way; negative: not yet.</summary>
    private double burst = -1, fallen = -1;
    private Vector2d climbs = -Vector2d.AxisX;

    private const double East = Forecourt.Width, Hinge = East - 0.04;
    private const double Bursts = 0.4;

    private static Vector3 To(double x, double y, double z) => MeshBin.ToGodot(new Vector3d(x, y, z));

    private void BuildMoving()
    {
        lid = new Node3D();
        lid.AddChild(lidWood.Node(Surfaces.Of("wood-dark", cutaway: true), true));
        lid.AddChild(lidMetal.Node(Surfaces.Of("iron", cutaway: true)));
        AddChild(lid);
        leaf = Leaf(new[] { new Vector2d(-1, 0.02), new(1, 0.02), new(1, 2.2), new(-1, 2.2) }, 0);
        AddChild(leaf);
        AddChild(climber = Climber());
        climber.Visible = false;
    }

    /// <summary>
    /// A piece of the door: a convex part of it in the plane of the wall (u along the wall from the middle, v up), with the iron bands that
    /// lie on it. The node turns about the sill.
    /// </summary>
    private Node3D Leaf(IReadOnlyList<Vector2d> part, int side)
    {
        var wall = new WallFrame(new Vector2d(Hinge, Forecourt.FrontY), new Vector2d(0, 1), new Vector2d(-1, 0));
        var planks = new MeshBin();
        var iron = new MeshBin();
        void Put(MeshBin bin, Color colour, Vector2d[] shape, double from, double to)
        {
            var facets = new List<HouseFacet>();
            Gothic.Extrude(facets, wall, shape, from, to, HousePart.Stone);
            foreach (var f in facets)
            {
                var c = colour * f.Shade;
                c.A = 1;
                bin.Tri(f.A, f.B, f.C, f.Outward, c);
            }
        }
        // planks: the part cut into strips
        for (int i = -5; i < 5; i++)
        {
            var strip = Clip(Clip(part, new Vector2d(-1, 0), -(i * 0.2 + 0.006)), new Vector2d(1, 0), (i + 1) * 0.2 - 0.006);
            if (strip.Count >= 3) Put(planks, ForecourtLook.Wood * (i % 2 == 0 ? 1.15f : 0.95f), strip.ToArray(), -0.03, 0.03);
        }
        foreach (double v in new[] { 0.45, 1.65 })
        {
            var band = Clip(Clip(part, new Vector2d(0, -1), -v), new Vector2d(0, 1), v + 0.09);
            if (band.Count >= 3) Put(iron, ForecourtLook.Iron, band.ToArray(), 0.03, 0.05);
        }
        // the lock
        var plate = Clip(Clip(Clip(Clip(part, new Vector2d(-1, 0), -0.55), new Vector2d(1, 0), 0.8), new Vector2d(0, -1), -1.0), new Vector2d(0, 1), 1.28);
        if (plate.Count >= 3) Put(iron, ForecourtLook.Iron * 1.5f, plate.ToArray(), 0.03, 0.07);
        var sill = To(Hinge, Forecourt.FrontY, 0);
        var node = new Node3D { Position = sill, Name = $"leaf{side}" };
        var wood_ = planks.Node(Surfaces.Of("wood-dark", cutaway: true), true);
        var iron_ = iron.Node(Surfaces.Of("iron", cutaway: true));
        wood_.Position = iron_.Position = -sill;
        node.AddChild(wood_);
        node.AddChild(iron_);
        return node;
    }

    /// <summary>The part of a convex polygon where along · p ≤ limit.</summary>
    private static List<Vector2d> Clip(IReadOnlyList<Vector2d> poly, Vector2d along, double limit)
    {
        var kept = new List<Vector2d>();
        for (int i = 0; i < poly.Count; i++)
        {
            Vector2d a = poly[i], b = poly[(i + 1) % poly.Count];
            double da = along.Dot(a) - limit, db = along.Dot(b) - limit;
            if (da <= 0) kept.Add(a);
            if (da * db < 0) kept.Add(a + (b - a) * (da / (da - db)));
        }
        return kept;
    }

    /// <summary>Splits the door where the stroke crossed it, leaning as the stroke did.</summary>
    private void Split((Vector2d From, Vector2d To) stroke)
    {
        var d = stroke.To - stroke.From;
        double at = Math.Clamp((stroke.From.y + stroke.To.y) / 2 - Forecourt.FrontY, -0.45, 0.45);
        // a stroke drawn a little towards the door leans the cut
        double lean = Math.Abs(d.y) < 1e-6 ? 0 : Math.Clamp(d.x / d.y, -0.5, 0.5);
        var normal = new Vector2d(2.18, -2 * lean).Normalized;
        double limit = normal.Dot(new Vector2d(at, 1.11));
        var whole = new[] { new Vector2d(-1, 0.02), new(1, 0.02), new(1, 2.2), new(-1, 2.2) };
        halves = new[] { Leaf(Clip(whole, normal, limit - 0.012), -1), Leaf(Clip(whole, -normal, -limit - 0.012), 1) };
        foreach (var h in halves) AddChild(h);
        leaf.QueueFree();
        var light = new OmniLight3D { Position = To(East + 1.2, Forecourt.FrontY, 1.4), LightColor = ForecourtLook.LitPane, LightEnergy = 1.8f, OmniRange = 4.5f };
        AddChild(light);
    }

    /// <summary>Whoever fetched the water here: pale, bent, the bucket still on its rope.</summary>
    private Node3D Climber()
    {
        var body = new MeshBin();
        var pale = new Color(0.50f, 0.66f, 0.56f);
        var facets = new List<HouseFacet>();
        // a long wet smock, bent forward: rings from the hem to the shoulders, then the head under its hood
        Loft(facets, (0.02, 0.36, 0.30, 0.00), (0.35, 0.27, 0.22, 0.00), (0.70, 0.21, 0.17, 0.04), (0.95, 0.29, 0.20, 0.10), (1.14, 0.33, 0.19, 0.16), (1.24, 0.12, 0.11, 0.21));
        Loft(facets, (1.18, 0.07, 0.07, 0.24), (1.27, 0.14, 0.15, 0.29), (1.40, 0.15, 0.17, 0.28), (1.52, 0.10, 0.13, 0.22), (1.57, 0.02, 0.03, 0.17));
        // the hood hangs down the back
        Loft(facets, (0.92, 0.04, 0.02, -0.07), (1.28, 0.17, 0.07, 0.09), (1.54, 0.12, 0.08, 0.14), (1.62, 0.02, 0.02, 0.17));
        foreach (double s in new[] { -1.0, 1.0 })
        {
            Pipe(facets, new(s * 0.29, 0.15, 1.08), new(s * 0.34, 0.34, 0.8), 0.06);
            Pipe(facets, new(s * 0.34, 0.34, 0.8), new(s * 0.3, 0.55, 0.98), 0.045);
            for (int finger = -1; finger <= 1; finger++) Pipe(facets, new(s * 0.3, 0.55, 0.98), new(s * 0.3 + finger * 0.07, 0.72, 0.93), 0.016);
        }
        Pipe(facets, new(0.3, 0.55, 0.96), new(0.42, 0.45, 0.35), 0.012);
        Gothic.Cone(facets, new Vector2d(0.42, 0.45), 0.16, 0.13, 0.2, 8, HousePart.Stone);
        foreach (var f in facets)
        {
            var c = pale * f.Shade;
            c.A = 1;
            body.Tri(f.A, f.B, f.C, f.Outward, c);
        }
        var node = new Node3D();
        node.AddChild(body.Node(new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, Roughness = 0.2f, EmissionEnabled = true, Emission = new Color(0.10f, 0.20f, 0.14f)
        }));
        node.AddChild(new OmniLight3D { Position = new Vector3(0, 1.1f, 0), LightColor = new Color(0.55f, 0.9f, 0.7f), LightEnergy = 0.7f, OmniRange = 2.2f });
        return node;
    }

    /// <summary>A closed skin over oval rings, each with its height, half width, half depth and how far forward it leans.</summary>
    private static void Loft(List<HouseFacet> to, params (double Z, double Wide, double Deep, double Lean)[] rings)
    {
        const int n = 10;
        Vector3d At(int ring, int i)
        {
            var r = rings[ring];
            double a = i * 2 * Math.PI / n;
            return new(r.Wide * Math.Cos(a), r.Lean + r.Deep * Math.Sin(a), r.Z);
        }
        for (int k = 0; k + 1 < rings.Length; k++)
            for (int i = 0; i < n; i++)
            {
                var out_ = new Vector3d(Math.Cos((i + 0.5) * 2 * Math.PI / n), Math.Sin((i + 0.5) * 2 * Math.PI / n), 0.3);
                float shade = (i + k) % 2 == 0 ? 1.08f : 0.9f;
                to.Add(new HouseFacet(At(k, i), At(k, i + 1), At(k + 1, i + 1), out_, HousePart.Stone, shade));
                to.Add(new HouseFacet(At(k, i), At(k + 1, i + 1), At(k + 1, i), out_, HousePart.Stone, shade));
            }
    }

    public override void _Process(double delta)
    {
        Weather(delta);
        if (visit == null || sim == null) return;
        double? climb = visit.Climbing(sim);
        var ghost = sim.Ghosts.Count > 0 ? sim.Ghosts[0] : null;
        Lid(climb, ghost, delta);
        Come(climb, ghost);
        Door(delta);
    }

    /// <summary>The boards rattle, then fly off to the far side and lie there.</summary>
    private void Lid(double? climb, DuelGhost? ghost, double delta)
    {
        if (climb is { } && ghost != null && (ghost.Position - Forecourt.Well).Length > 0.1) climbs = (ghost.Position - Forecourt.Well).Normalized;
        var mid = To(Forecourt.Well.x, Forecourt.Well.y, 0.75);
        // a yard that has been laid to rest before stays open
        bool open = ghost == null || !ghost.Asleep || climb > Bursts;
        if (!open)
        {
            double shake = climb is { } c ? 0.012 + 0.05 * c : 0;
            double t = sim!.Time * 47;
            lid.Position = new Vector3((float)(Math.Sin(t) * shake * 0.3), (float)(Math.Abs(Math.Sin(t * 0.73)) * shake), (float)(Math.Cos(t * 1.31) * shake * 0.3));
            return;
        }
        burst = burst < 0 ? (ghost is { Asleep: true } ? 0 : 1) : burst + delta;
        float p = (float)Math.Min(1, burst / 0.55);
        // thrown over the rim: up, over and down flat
        var away = To(-climbs.x, -climbs.y, 0);
        var turn = new Basis(away.Cross(Vector3.Up).Normalized(), -Mathf.DegToRad(12) * p - Mathf.Sin(p * Mathf.Pi) * 0.9f);
        var land = mid + away * 2.0f * p + Vector3.Up * (Mathf.Sin(p * Mathf.Pi) * 1.3f - 0.68f * p);
        lid.Transform = new Transform3D(turn, land - turn * mid);
    }

    private void Come(double? climb, DuelGhost? ghost)
    {
        climber.Visible = climb > Bursts * 0.7 && ghost != null;
        if (!climber.Visible) return;
        double c = climb!.Value, up = Math.Clamp((c - Bursts * 0.7) / 0.45, 0, 1), over = Math.Clamp((c - 0.75) / 0.25, 0, 1);
        // hands at the rim first, then the body over it and down onto the cobbles
        var at = Forecourt.Well + climbs * (0.35 + (ForecourtYard.Rim - 0.35) * over);
        double z = -1.0 + 1.0 * up + (over > 0 ? 0.75 * Math.Sin(over * Math.PI * 0.8) * 1.0 : 0.75 * Math.Max(0, up - 0.6) / 0.4);
        climber.Position = To(at.x, at.y, z - 0.0);
        // it faces outwards, towards the one it has heard
        climber.Rotation = new Vector3(0, (float)Math.Atan2(-climbs.x, climbs.y), 0);
    }

    private void Door(double delta)
    {
        if (!visit!.DoorBroken) return;
        if (halves == null)
        {
            Split(visit.Stroke ?? (new Vector2d(Forecourt.Width, Forecourt.FrontY - 0.5), new Vector2d(Forecourt.Width, Forecourt.FrontY + 0.5)));
            // already open when the hunter came: no second fall
            fallen = visit.Stroke == null ? 10 : 0;
        }
        fallen += delta;
        for (int i = 0; i < 2; i++)
        {
            double p = Math.Clamp((fallen - 0.12 - 0.22 * i) / 0.7, 0, 1), bounce = p >= 1 ? 0 : Math.Sin(p * Math.PI) * 0.04;
            // gathering speed as it tips inwards
            halves![i].Rotation = new Vector3(0, 0, -(float)(Mathf.DegToRad(i == 0 ? 84 : 77) * p * p - bounce));
            halves[i].Position = To(Hinge, Forecourt.FrontY + (i == 0 ? -0.12 : 0.12) * p, 0);
        }
    }
}
