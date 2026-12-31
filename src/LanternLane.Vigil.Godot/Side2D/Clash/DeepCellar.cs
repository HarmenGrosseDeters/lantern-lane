using g3;
using Godot;
using LanternLane.Vigil.Core.SoftLight;

namespace LanternLane.Vigil.Godot.Side2D.Clash;

/// <summary>
/// The cellar of the duel in layers, with real depth and light (docs/vigil/cellar-depth-trial.md): the wall with its floor, the machines, the barrels, the
/// arcade in front, and something dark near the eye. The paintings are made ready by tools/vigil/side-rooms/cellar_layers.py. It only looks different; the
/// rules know nothing of it.
/// </summary>
public sealed partial class DeepCellar : Node2D
{
    private const float PerMetre = SideStage.PerMetre, Floor = SideStage.Ground + 12, Usual = 1.6f;
    private const float Middle = 8.07f * PerMetre, Horizon = 345, Much = 0.80f;
    private const float LampAhead = 0.9f, LampSize = 0.26f;
    private const float DeepSpan = 0.2f;    // share from black to white in the depth pictures
    private static readonly AxisAlignedBox2d Room = new(-5, -2, 22, 10);
    private static readonly Vector2 FirePlace = new(1405, 440);
    private const float FireShare = 0.86f;

    private readonly List<ShaderMaterial> known = new();
    /// <summary>The same layers once more, for the light that goes on from them (BouncedLight). Whoever takes it puts it into a picture of its own.</summary>
    public Node2D ForBounce { get; } = new();
    private readonly List<(Sprite2D Node, Vector2 At, float Share, Vector2 Size)> grounds = new();
    private PlanShadows tall = null!, small = null!;
    private Light tallMap = null!, smallMap = null!;
    private Node2D front = null!;
    private SubViewport map = null!;
    private Vector2 camera = new(Middle, Usual), wobble;

    /// <summary>The shadows of one kind of things, seen from above, in one colour.</summary>
    private sealed partial class Light : Node2D
    {
        public required Color Colour;
        public IReadOnlyList<PlanShadows.Corner> Corners = [];
        public override void _Draw()
        {
            var size = new Vector2(1024, 256);
            if (Corners.Count == 0) { DrawRect(new Rect2(Vector2.Zero, size), Colour); return; }
            var points = new Vector2[Corners.Count];
            var colours = new Color[Corners.Count];
            for (int i = 0; i < points.Length; i++)
            {
                var p = Corners[i].At;
                points[i] = new Vector2((float)((p.x - Room.Min.x) / Room.Width), (float)((p.y - Room.Min.y) / Room.Height)) * size;
                float l = (float)Corners[i].Light;
                colours[i] = new Color(Colour.R * l, Colour.G * l, 0);
            }
            RenderingServer.CanvasItemAddTriangleArray(GetCanvasItem(), Enumerable.Range(0, points.Length).ToArray(), points, colours);
        }
    }

    public override void _Ready()
    {
        var about = ResourceLoader.Load<Json>("res://Side2D/Clash/Cellar/layers.json").Data.AsGodotDictionary();
        Things();
        AddChild(map = new SubViewport { Size = new Vector2I(1024, 256), Disable3D = true, TransparentBg = false, RenderTargetUpdateMode = SubViewport.UpdateMode.Always, RenderTargetClearMode = SubViewport.ClearMode.Always });
        map.AddChild(new ColorRect { Size = new Vector2(1024, 256), Color = Colors.Black });
        var add = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
        map.AddChild(tallMap = new Light { Colour = new Color(1, 0, 0), Material = add });
        map.AddChild(smallMap = new Light { Colour = new Color(0, 1, 0), Material = add });

        Wall(about["back"].AsGodotDictionary());
        Blob(new Vector2(270, 552), 0.84f, 1.5f);
        Blob(new Vector2(1442, 568), 0.88f, 1.7f);
        Set(CutOut("machines", about, 0.86f, 26, 0.95f), "embers", new Vector3(FirePlace.X, FirePlace.Y, 1));
        Blob(new Vector2(674, 572), 0.92f, 1.3f);
        Blob(new Vector2(1037, 575), 0.92f, 0.8f);
        Blob(new Vector2(1266, 566), 0.92f, 0.85f);
        Blob(new Vector2(130, 580), 0.92f, 1.0f);
        CutOut("props", about, 0.92f, 22, 0.55f);
        foreach (float x in new[] { 548f, 1122f }) Blob(new Vector2(x, 598), 0.975f, 0.95f);
        CutOut("arcade", about, 0.975f, 30, 0.35f);
        AddChild(front = new Node2D { ZIndex = 20 });
        if (about.ContainsKey("front")) CutOut("front", about, 1.05f, 30, 0, front);
    }

    /// <summary>What throws shadows, seen from above. Places are measured on the painting.</summary>
    private void Things()
    {
        AxisAlignedBox2d Box(float x0, float x1, float share, double thick)
        {
            double z = Depth.Behind(share), a = Depth.Along(x0 / PerMetre, Middle / PerMetre, share), b = Depth.Along(x1 / PerMetre, Middle / PerMetre, share);
            return new(a, z, b, z + thick);
        }
        tall = new PlanShadows(Room, [Box(494, 604, 0.975f, 0.55), Box(1070, 1177, 0.975f, 0.55), Box(-90, 38, 0.975f, 0.55), Box(1634, 1780, 0.975f, 0.55),
            Box(168, 366, 0.86f, 1.0), Box(1312, 1567, 0.86f, 0.9)]);
        small = new PlanShadows(Room, [Box(574, 774, 0.92f, 0.45), Box(982, 1094, 0.92f, 0.45)]);
    }

    /// <summary>A soft dark place under something heavy.</summary>
    private void Blob(Vector2 at, float share, float wide)
    {
        var s = new Sprite2D
        {
            Texture = new GradientTexture2D
            {
                Width = 128, Height = 128, Fill = GradientTexture2D.FillEnum.Radial, FillFrom = new Vector2(0.5f, 0.5f), FillTo = new Vector2(1, 0.5f),
                Gradient = new Gradient { Offsets = [0, 0.45f, 1], Colors = [new Color(0.02f, 0.01f, 0.03f, 0.85f), new Color(0.02f, 0.01f, 0.03f, 0.55f), new Color(0.02f, 0.01f, 0.03f, 0)] }
            },
            Material = new CanvasItemMaterial { LightMode = CanvasItemMaterial.LightModeEnum.Unshaded }
        };
        AddChild(s);
        grounds.Add((s, at, share, new Vector2(wide, 0.30f) * PerMetre / 64));
    }

    /// <summary>The wall and the floor are one painting. A net of small squares lets every part of it move as far as its depth says.</summary>
    private void Wall(global::Godot.Collections.Dictionary about)
    {
        var line = about["ground"].AsGodotArray().Select(p => p.AsFloat32Array()).Select(p => new Vector2d(p[0], p[1])).ToArray();
        var r = about["rect"].AsFloat32Array();
        // fine enough that the depth inside the painting bends it smoothly
        const int wide = 300, high = 150;
        var deepness = Picture("back").GetImage();
        var points = new List<Vector2>();
        var colours = new List<Color>();
        var corners = new List<int>();
        for (int j = 0; j <= high; j++)
            for (int i = 0; i <= wide; i++)
            {
                float x = r[0] + r[2] * i / wide, y = r[1] + r[3] * j / high;
                double foot = Depth.Line(line, x), share = Depth.OnFloor(Math.Max(y, foot), Floor, Horizon, Much);
                // the stones at the very front are a wall again
                float ground = Mathf.SmoothStep((float)foot - 4, (float)foot + 8, y) * (1 - Mathf.SmoothStep(634, 646, y));
                points.Add(new Vector2(x, y));
                var spot = deepness.GetPixel(Math.Min(deepness.GetWidth() - 1, i * deepness.GetWidth() / wide), Math.Min(deepness.GetHeight() - 1, j * deepness.GetHeight() / high));
                // green: how much nearer than the layer, as the depth picture says it
                colours.Add(new Color(ground, spot.R, 0, Packed((float)share)));
                if (i == wide || j == high) continue;
                int a = j * (wide + 1) + i;
                corners.AddRange([a, a + 1, a + wide + 2, a, a + wide + 2, a + wide + 1]);
            }
        // a pillar on the wall moves over what lies behind it, so what is further away is drawn first
        corners = [.. corners.Chunk(3).OrderBy(t => t.Min(c => colours[c].A * 0.8f + colours[c].G * DeepSpan)).SelectMany(t => t)];
        Set(Make("back", points, colours, corners, r, this), "painted_floor", true);
    }

    private static void Set(ShaderMaterial[] both, string name, Variant what)
    {
        foreach (var m in both) m.SetShaderParameter(name, what);
    }

    private static Texture2D Picture(string layer) => GD.Load<Texture2D>($"res://Side2D/Clash/Cellar/{layer}_deep.png");

    /// <summary>Stones further back and further in front within one painting, or every painting flat.</summary>
    public void Inside(bool yes)
    {
        foreach (var m in known) m.SetShaderParameter("inside", yes ? 1.0f : 0.0f);
    }

    private static float Packed(float share) => (share - 0.25f) / 0.8f;

    private ShaderMaterial[] CutOut(string name, global::Godot.Collections.Dictionary all, float share, double round, float thick, Node? under = null)
    {
        var about = all[name].AsGodotDictionary();
        var points = new List<Vector2>();
        var colours = new List<Color>();
        var corners = new List<int>();
        foreach (var o in about["outlines"].AsGodotArray())
        {
            var d = o.AsGodotDictionary();
            var shape = new GeneralPolygon2d(Ring(d["outer"], false));
            foreach (var h in d["holes"].AsGodotArray()) shape.AddHole(Ring(h, true), false, false);
            var made = Rounded.Of(shape, round, round * 0.5);
            int first = points.Count;
            for (int i = 0; i < made.Points.Length; i++)
            {
                points.Add(new Vector2((float)made.Points[i].x, (float)made.Points[i].y));
                colours.Add(new Color((float)made.Tilt[i].x * 0.5f + 0.5f, (float)made.Tilt[i].y * 0.5f + 0.5f, 0, Packed(share)));
            }
            foreach (var t in made.Triangles) corners.AddRange([first + t.a, first + t.b, first + t.c]);
        }
        var m = Make(name, points, colours, corners, about["rect"].AsFloat32Array(), under ?? this);
        Set(m, "before", 0.06f);
        Set(m, "holds_depth", true);
        Set(m, "deepness", Picture(name));
        return m;

        static Polygon2d Ring(Variant v, bool hole)
        {
            var p = new Polygon2d(v.AsGodotArray().Select(q => q.AsFloat32Array()).Select(q => new Vector2d(q[0], q[1])));
            if (p.IsClockwise != hole) p.Reverse();
            return p;
        }
    }

    private ShaderMaterial[] Make(string name, List<Vector2> points, List<Color> colours, List<int> corners, float[] rect, Node under)
    {
        var data = new global::Godot.Collections.Array();
        data.Resize((int)Mesh.ArrayType.Max);
        data[(int)Mesh.ArrayType.Vertex] = points.Select(p => new Vector3(p.X, p.Y, 0)).ToArray();
        data[(int)Mesh.ArrayType.TexUV] = points.Select(p => new Vector2((p.X - rect[0]) / rect[2], (p.Y - rect[1]) / rect[3])).ToArray();
        data[(int)Mesh.ArrayType.Color] = colours.ToArray();
        data[(int)Mesh.ArrayType.Index] = corners.ToArray();
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, data);
        var m = new ShaderMaterial { Shader = GD.Load<Shader>("res://Side2D/Shaders/layer.gdshader") };
        m.SetShaderParameter("relief", PuppetArt.Smooth($"res://Side2D/Clash/Cellar/{name}_relief.png"));
        m.SetShaderParameter("shade", map.GetTexture());
        m.SetShaderParameter("shade_room", new Vector4((float)Room.Min.x, (float)Room.Min.y, (float)Room.Width, (float)Room.Height));
        m.SetShaderParameter("painted", new Vector2(rect[2], rect[3]));
        m.SetShaderParameter("usual", Usual);
        m.SetShaderParameter("middle", new Vector2(Middle, Floor));
        m.SetShaderParameter("centre", new Vector2(SideStage.Screen.X / 2, 604));
        var node = new MeshInstance2D { Mesh = mesh, Texture = PuppetArt.Smooth($"res://Side2D/Clash/Cellar/{name}.png"), Material = m, TextureFilter = TextureFilterEnum.LinearWithMipmaps };
        under.AddChild(node);
        // the shader moves it, so its own place says nothing about whether it can be seen
        RenderingServer.CanvasItemSetCustomRect(node.GetCanvasItem(), true, new Rect2(-4000, -4000, 9000, 9000));

        var twin = (ShaderMaterial)m.Duplicate();
        twin.Shader = GD.Load<Shader>("res://Side2D/Shaders/layer_bounce.gdshader");
        // nearer to the fighters means more in the way of their light
        twin.SetShaderParameter("thick", name switch { "back" => 0.30f, "machines" => 1.8f, "props" => 2.2f, _ => 3.0f });
        var again = new MeshInstance2D { Mesh = mesh, Texture = node.Texture, Material = twin, TextureFilter = TextureFilterEnum.LinearWithMipmaps };
        ForBounce.AddChild(again);
        RenderingServer.CanvasItemSetCustomRect(again.GetCanvasItem(), true, new Rect2(-4000, -4000, 9000, 9000));
        known.AddRange([m, twin]);
        return [m, twin];
    }

    /// <summary>Where a place of the painting is in the picture.</summary>
    public Vector2 Seen(Vector2 at, float share)
    {
        float zoom = Usual * (1 + (camera.Y / Usual - 1) * share);
        return new Vector2(SideStage.Screen.X / 2, 604) + (at - new Vector2(Middle, Floor)) * zoom - new Vector2((camera.X - Middle) * zoom * share, 0) + wobble * share;
    }

    /// <summary>What the layers get back from each other, or nothing.</summary>
    public void Bounce(Texture2D light, Texture2D way, bool on)
    {
        foreach (var m in known)
        {
            m.SetShaderParameter("bounce", light);
            m.SetShaderParameter("bounce_way", way);
            m.SetShaderParameter("bounced", on ? 1.0f : 0.0f);
        }
    }

    public Vector2 Fire => Seen(FirePlace, FireShare);

    /// <param name="x">The middle of the picture, in metres.</param>
    /// <param name="lamp">The glass of the lantern, in pixels of the room.</param>
    /// <param name="flash">Where steel last met steel, in pixels of the room, and how bright it still is.</param>
    public void Look(float x, float zoom, Vector2 shake, Vector2 lamp, float lampPower, float burn, Vector2 flash, float flashPower)
    {
        (camera, wobble) = (new Vector2(x * PerMetre, zoom), shake);
        var eye = new Vector2d(lamp.X / PerMetre, -LampAhead);
        tallMap.Corners = [.. tall.From(eye, LampSize)];
        smallMap.Corners = [.. small.From(eye, LampSize)];
        tallMap.QueueRedraw();
        smallMap.QueueRedraw();

        float fx = (float)Depth.Along(FirePlace.X / PerMetre, Middle / PerMetre, FireShare), fz = (float)Depth.Behind(FireShare);
        Vector4[] lamps =
        [
            new(lamp.X / PerMetre, (Floor - lamp.Y) / PerMetre, -LampAhead * 0.75f, 7.5f),
            new(fx, 1.35f, fz - 0.75f, 7.0f),
            new(8.6f, 3.6f, 3.4f, 8.5f),
            new(1.6f, 2.6f, -0.6f, 5.5f),
            new(flash.X / PerMetre, (Floor - flash.Y) / PerMetre, -0.45f, 4.6f)
        ];
        Vector4[] colours =
        [
            new(3.8f * lampPower, 2.45f * lampPower, 1.22f * lampPower, 1),
            new(2.5f * burn, 1.02f * burn, 0.36f * burn, 1),
            new(0.34f, 0.50f, 0.92f, 0.7f),
            new(0.46f, 0.32f, 0.21f, 0.8f),
            new(3.4f * flashPower, 2.7f * flashPower, 1.7f * flashPower, 0.9f)
        ];
        foreach (var m in known)
        {
            m.SetShaderParameter("camera", camera);
            m.SetShaderParameter("wobble", wobble);
            m.SetShaderParameter("lamps", lamps);
            m.SetShaderParameter("colours", colours);
        }
        foreach (var (node, at, share, size) in grounds) (node.Position, node.Scale) = (Seen(at, share), size * (Usual * (1 + (zoom / Usual - 1) * share)));
    }
}
