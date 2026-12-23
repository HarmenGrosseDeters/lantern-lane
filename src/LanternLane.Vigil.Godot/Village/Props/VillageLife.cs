using Godot;
using g3;
using LanternLane.Vigil.Godot.Room3D;
using static LanternLane.Vigil.Godot.Village.Props.PropKit;

namespace LanternLane.Vigil.Godot.Village.Props;

/// <summary>
/// Step 7 — Movement around the well square: swaying hanging sign and lamps, billowing washing on the lines,
/// drifting autumn leaves, a black village cat with glowing eyes that bolts when approached, and perched crows
/// on the bare tree, wall pier and well roof that take flight when a fight starts (<see cref="StartleCrows"/>).
/// </summary>
public sealed partial class VillageLife : Node3D
{
    private readonly List<(Node3D Node, double Phase, double Amp)> swayingCloth = new();
    private readonly List<(Node3D Node, double Phase, double Amp)> swayingLamps = new();
    private readonly List<(Node3D Node, double Phase, double Amp)> swayingSigns = new();
    private readonly List<Crow> crows = new();

    private Node3D? cat;
    private Vector3d catPos;
    private bool catFleeing;
    private double catFleeTime;
    private double time;

    public int ExtraTriangles { get; private set; }
    public bool CrowsStartled { get; private set; }
    public bool CatFleeing => catFleeing;

    private sealed class Crow
    {
        public Node3D Root = null!;
        public Node3D WingL = null!;
        public Node3D WingR = null!;
        public Vector3d Home;
        public Vector3d FlyDir;
        public double Phase;
        public double FlightTime;
        public bool Flying;
    }

    public VillageLife(
        ShaderMaterial stoneMat, ShaderMaterial glowMat,
        IEnumerable<(Node3D, double, double)> cloth,
        IEnumerable<(Node3D, double, double)> lamps,
        IEnumerable<(Node3D, double, double)> signs,
        Vector3d treePerch, Vector3d wallPerch, Vector3d wellPerch)
    {
        Name = "VillageLife";
        swayingCloth.AddRange(cloth);
        swayingLamps.AddRange(lamps);
        swayingSigns.AddRange(signs);

        BuildCat(stoneMat, glowMat, new Vector3d(-0.22, 8.2, VillageWorld.WallH + 0.11));
        BuildCrow(stoneMat, "CrowTree", treePerch, new Vector3d(-0.7, 0.5, 0.65), 0.2);
        BuildCrow(stoneMat, "CrowWall", wallPerch, new Vector3d(-0.85, 0.25, 0.55), 1.5);
        BuildCrow(stoneMat, "CrowWell", wellPerch, new Vector3d(0.45, 0.72, 0.60), 2.7);
        BuildDriftingLeaves();
    }

    /// <summary>Startles all perched crows into flapping flight (called when a fight begins).</summary>
    public void StartleCrows()
    {
        if (CrowsStartled) return;
        CrowsStartled = true;
        foreach (var c in crows) c.Flying = true;
    }

    private void BuildCat(ShaderMaterial stoneMat, ShaderMaterial glowMat, Vector3d at)
    {
        catPos = at;
        cat = new Node3D { Name = "VillageCat", Position = MeshBin.ToGodot(at) };
        AddChild(cat);
        var fur = new Color(0.08f, 0.08f, 0.10f);
        var body = new MeshBin();
        var eyes = new MeshBin();

        // crouched/sitting body facing east into the square (+x)
        OrientedBox(body, new Vector3d(0, 0, 0.14), new(0.18, 0, 0), new(0, 0.08, 0), new(0, 0, 0.10), fur);
        // front paws
        foreach (double sy in new[] { -0.05, 0.05 })
            Cylinder(body, new Vector3d(0.12, sy, 0.0), new Vector3d(0.12, sy, 0.16), 0.025, 0.022, 5, fur);
        // head and pointed ears
        OrientedBox(body, new Vector3d(0.18, 0, 0.26), new(0.075, 0, 0), new(0, 0.070, 0), new(0, 0, 0.068), fur);
        foreach (double sy in new[] { -0.048, 0.048 })
            Cylinder(body, new Vector3d(0.18, sy, 0.32), new Vector3d(0.17, sy * 1.15, 0.40), 0.026, 0.004, 4, fur);
        // curled upright tail
        Cylinder(body, new Vector3d(-0.16, 0, 0.12), new Vector3d(-0.26, 0.04, 0.30), 0.022, 0.016, 5, fur);
        Cylinder(body, new Vector3d(-0.26, 0.04, 0.30), new Vector3d(-0.22, 0.08, 0.42), 0.016, 0.012, 5, fur);

        // two tiny glowing pale-gold eyes
        var eyeCol = new Color(1.0f, 0.88f, 0.35f);
        foreach (double sy in new[] { -0.032, 0.032 })
            OrientedBox(eyes, new Vector3d(0.258, sy, 0.275), new(0.006, 0, 0), new(0, 0.014, 0), new(0, 0, 0.010), eyeCol);

        var bNode = body.Node(stoneMat); bNode.Layers = VillageSlope.Surroundings; cat.AddChild(bNode);
        var eNode = eyes.Node(glowMat); eNode.Layers = VillageSlope.Surroundings; cat.AddChild(eNode);
        ExtraTriangles += body.TriangleCount + eyes.TriangleCount;
    }

    private void BuildCrow(ShaderMaterial stoneMat, string name, Vector3d perch, Vector3d flyDir, double phase)
    {
        var root = new Node3D { Name = name, Position = MeshBin.ToGodot(perch) };
        AddChild(root);
        var feather = new Color(0.09f, 0.10f, 0.13f);
        var beak = new Color(0.22f, 0.21f, 0.24f);

        var body = new MeshBin();
        // sleek tilted bird torso, head, beak and tail fan
        Cylinder(body, new Vector3d(-0.14, 0, 0.04), new Vector3d(0.10, 0, 0.14), 0.045, 0.068, 6, feather);
        Cylinder(body, new Vector3d(0.08, 0, 0.15), new Vector3d(0.17, 0, 0.21), 0.048, 0.042, 6, feather);
        Cylinder(body, new Vector3d(0.19, 0, 0.20), new Vector3d(0.27, 0, 0.19), 0.018, 0.004, 4, beak);
        OrientedBox(body, new Vector3d(-0.20, 0, 0.02), new(0.08, 0, 0), new(0, 0.045, 0), new(0, 0, 0.010), feather);
        var bNode = body.Node(stoneMat); bNode.Layers = VillageSlope.Surroundings; root.AddChild(bNode);

        // articulated left and right wings (folded when perched, flapping when flying)
        Node3D MakeWing(double side)
        {
            var wp = new Node3D { Position = MeshBin.ToGodot(new Vector3d(0.0, side * 0.05, 0.12)) };
            root.AddChild(wp);
            var wb = new MeshBin();
            wb.Tri(new(0.06, 0, 0), new(-0.10, 0, -0.02), new(-0.04, side * 0.34, 0.02), new(0, 0, 1), feather);
            wb.Tri(new(0.06, 0, 0), new(-0.04, side * 0.34, 0.02), new(0.04, side * 0.22, 0.03), new(0, 0, 1), feather);
            wb.Tri(new(-0.10, 0, -0.02), new(0.06, 0, 0), new(-0.04, side * 0.34, 0.02), new(0, 0, -1), Shade(feather, 0.8f));
            var wn = wb.Node(stoneMat); wn.Layers = VillageSlope.Surroundings; wp.AddChild(wn);
            ExtraTriangles += wb.TriangleCount;
            return wp;
        }
        var wl = MakeWing(1.0);
        var wr = MakeWing(-1.0);
        // start with wings neatly folded against the sides
        wl.Rotation = new Vector3(-1.15f, 0, 0);
        wr.Rotation = new Vector3(1.15f, 0, 0);
        ExtraTriangles += body.TriangleCount;

        crows.Add(new Crow
        {
            Root = root, WingL = wl, WingR = wr,
            Home = perch, FlyDir = flyDir.Normalized, Phase = phase
        });
    }

    private void BuildDriftingLeaves()
    {
        var mat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.PerVertex,
            VertexColorUseAsAlbedo = true,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled
        };
        var p = new CpuParticles3D
        {
            Name = "DriftingLeaves",
            Position = MeshBin.ToGodot(new Vector3d(7.5, 9.5, 2.2)),
            Amount = 26,
            Lifetime = 7.5,
            Preprocess = 5.0,
            EmissionShape = CpuParticles3D.EmissionShapeEnum.Box,
            EmissionBoxExtents = new Vector3(9.5f, 1.8f, 6.5f),
            Mesh = new QuadMesh { Size = new Vector2(0.11f, 0.07f), Material = mat },
            Direction = new Vector3(0.65f, -0.35f, 0.22f),
            Spread = 28f,
            InitialVelocityMin = 0.55f,
            InitialVelocityMax = 1.25f,
            Gravity = new Vector3(0.15f, -0.18f, 0.05f),
            AngularVelocityMin = -90f,
            AngularVelocityMax = 90f,
            Color = new Color(0.50f, 0.32f, 0.16f),
            Layers = VillageSlope.Surroundings
        };
        AddChild(p);
    }

    public void Step(double delta, Vector2d hunterPos)
    {
        time += delta;
        double wind = 1.0 + 0.35 * Math.Sin(time * 0.7);

        // billowing washing on the lines
        foreach (var (node, phase, amp) in swayingCloth)
            node.Rotation = new Vector3((float)(Math.Sin(time * 2.1 + phase) * amp * wind), 0, (float)(Math.Cos(time * 1.4 + phase) * amp * 0.35));

        // gently pendulum-swinging lanterns and street sign
        foreach (var (node, phase, amp) in swayingLamps)
            node.Rotation = new Vector3((float)(Math.Sin(time * 1.9 + phase) * amp * wind), 0, (float)(Math.Sin(time * 1.3 + phase) * amp * 0.6));
        foreach (var (node, phase, amp) in swayingSigns)
            node.Rotation = new Vector3((float)(Math.Sin(time * 2.4 + phase) * amp * wind), 0, 0);

        // village cat: watches the hunter; bolts down the west wall into the garden when approached
        if (cat != null)
        {
            if (!catFleeing && (new Vector2d(catPos.x, catPos.y) - hunterPos).Length < 4.5)
                catFleeing = true;
            if (catFleeing)
            {
                catFleeTime += delta;
                double hop = Math.Abs(Math.Sin(catFleeTime * 11.0)) * 0.22;
                // runs west off the wall down toward the terraced gardens
                var p = catPos + new Vector3d(-catFleeTime * 2.8, catFleeTime * 1.4, hop - Math.Max(0, catFleeTime - 0.35) * 1.6);
                cat.Position = MeshBin.ToGodot(p);
                cat.Rotation = new Vector3(0, (float)(Math.PI * 0.85), 0);
                if (catFleeTime > 3.2) cat.Visible = false;
            }
            else
            {
                // subtle curious head/body turn towards hunter
                double yaw = Math.Atan2(hunterPos.y - catPos.y, hunterPos.x - catPos.x);
                cat.Rotation = new Vector3(0, (float)(yaw - Math.PI * 0.0), 0);
            }
        }

        // perched crows: subtle head bobbing, or wheeling flapping flight when startled
        foreach (var c in crows)
        {
            if (!c.Flying)
            {
                float look = (float)(Math.Sin(time * 1.6 + c.Phase) * 0.38);
                c.Root.Rotation = new Vector3(0, look, 0);
            }
            else
            {
                c.FlightTime += delta;
                double t = c.FlightTime;
                double flap = Math.Sin(t * 17.0 + c.Phase) * 0.85;
                c.WingL.Rotation = new Vector3((float)flap, 0, 0);
                c.WingR.Rotation = new Vector3((float)-flap, 0, 0);
                // spiral up and away over the slope
                var pos = c.Home + c.FlyDir * (t * 4.8) + new Vector3d(Math.Sin(t * 1.8 + c.Phase) * 0.9, Math.Cos(t * 1.5) * 0.6, t * t * 0.75);
                c.Root.Position = MeshBin.ToGodot(pos);
                c.Root.Rotation = new Vector3(0.25f, (float)(Math.Atan2(c.FlyDir.y, c.FlyDir.x)), 0);
                if (t > 6.0) c.Root.Visible = false;
            }
        }
    }
}
