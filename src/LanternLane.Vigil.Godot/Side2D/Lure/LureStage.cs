using g3;
using Godot;
using LanternLane.Vigil.Core.Lure;

namespace LanternLane.Vigil.Godot.Side2D.Lure;

/// <summary>
/// One room with its light. Nothing is bright by itself: the paintings hold colour, a little night comes through the windows, and the
/// lamps do the rest. The screens stop the light along the same lines as in LureGame.
/// </summary>
public sealed partial class LureStage : Node2D
{
    private const string Rooms = "res://Side2D/Lure/Rooms/";
    private const float PerMetre = SideStage.PerMetre;
    private static readonly Color Lamplight = new(1.0f, 0.64f, 0.30f);

    private sealed record Lamp(LureLamp Rule, PointLight2D Light, Sprite2D Halo, Node2D Flame) { public float Bright; }

    private readonly List<Lamp> lamps = new();
    private readonly List<(LureScreen Rule, Sprite2D Picture, LightOccluder2D Stops)> screens = new();
    private readonly LureGame game;
    private GradientTexture2D round = null!, wide = null!;
    private Sprite2D? doorShut, doorOpen, bell;
    private Line2D? rope;
    private Color night;
    private float time, bellSwing, bellSpeed, ropePull;

    public PointLight2D Lantern { get; private set; } = null!;
    public Sprite2D LanternHalo { get; private set; } = null!;
    /// <summary>The figures are put in here, in front of the walls and behind the screens.</summary>
    public Node2D Figures { get; } = new() { ZIndex = 5 };

    public LureStage(LureGame g) => game = g;

    public override void _Ready()
    {
        round = Gradient([0, 0.18f, 0.5f, 1], [1, 0.55f, 0.14f, 0]);
        // far enough that one can see on the wall where a shadow lies
        wide = Gradient([0, 0.10f, 0.30f, 0.62f, 1], [1, 0.78f, 0.42f, 0.15f, 0]);
        bool dining = game.Place == LurePlace.DiningRoom;
        night = dining ? new Color(0.37f, 0.40f, 0.52f) : new Color(0.40f, 0.37f, 0.50f);
        AddChild(new CanvasModulate { Color = night });
        if (dining) Dining(); else Cellar();
        AddChild(Figures);
        foreach (var l in game.Lamps) AddLamp(l);
        foreach (var s in game.Screens) AddScreen(s);
        Lantern = Light(Vector2.Zero, Lamplight, 9.5f, true);
        LanternHalo = Halo(Vector2.Zero, 110, new Color(1, 0.58f, 0.2f, 0.5f));
    }

    private static GradientTexture2D Gradient(float[] at, float[] much) => new()
    {
        Width = 512, Height = 512, Fill = GradientTexture2D.FillEnum.Radial, FillFrom = new Vector2(0.5f, 0.5f), FillTo = new Vector2(1, 0.5f),
        Gradient = new Gradient { Offsets = at, Colors = much.Select(m => new Color(1, 1, 1, m)).ToArray() }
    };

    private Sprite2D Picture(string name, Vector2 at, float size = 1, Color? tint = null, int z = 0, bool mirrored = false)
    {
        var s = new Sprite2D
        {
            Texture = PuppetArt.Smooth(name.StartsWith("res") ? name : Rooms + name + ".png"), Centered = false, Position = at, Scale = Vector2.One * size, Modulate = tint ?? Colors.White,
            FlipH = mirrored, ZIndex = z, TextureFilter = TextureFilterEnum.LinearWithMipmaps
        };
        AddChild(s);
        return s;
    }

    private PointLight2D Light(Vector2 at, Color colour, float metres, bool shadow, float energy = 1)
    {
        var l = new PointLight2D
        {
            Position = at, Texture = wide, Color = colour, Energy = energy, TextureScale = metres * 2 * PerMetre / 512, ShadowEnabled = shadow,
            ShadowFilter = Light2D.ShadowFilterEnum.Pcf5, ShadowFilterSmooth = 1.2f, ShadowColor = new Color(0, 0, 0, 0)
        };
        AddChild(l);
        return l;
    }

    private Sprite2D Halo(Vector2 at, float radius, Color colour)
    {
        var s = new Sprite2D
        {
            Texture = round, Position = at, Scale = Vector2.One * radius / 256, Modulate = colour, ZIndex = 9,
            Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add, LightMode = CanvasItemMaterial.LightModeEnum.Unshaded }
        };
        AddChild(s);
        return s;
    }

    private void Dining()
    {
        Picture("dining_wall", new Vector2(-70, 0));
        foreach (float x in new[] { 5.55f, 9.68f, 13.15f })
        {
            Light(new Vector2(x * PerMetre, 250), new Color(0.52f, 0.72f, 0.40f), 3.4f, false, 0.75f);
            Beam(x * PerMetre);
        }
        Picture("chandelier_out", new Vector2(8.6f * PerMetre - 105, -110), 0.63f, new Color(0.85f, 0.85f, 0.9f));
        Picture("dining_table", new Vector2(8.95f * PerMetre - 320, 592 - 190));
        var door = new Vector2((float)LureGame.DoorX * PerMetre - 90, 574 - 284);
        doorOpen = Picture("door_open", door);
        doorShut = Picture("door_shut", door);
    }

    /// <summary>Night that falls through a window onto the floor.</summary>
    private void Beam(float x)
    {
        var p = new Polygon2D
        {
            Polygon = [new(x - 62, 190), new(x + 62, 190), new(x + 190, 640), new(x - 10, 640)],
            VertexColors = [new Color(0.55f, 0.75f, 0.42f, 0.15f), new Color(0.55f, 0.75f, 0.42f, 0.15f), new Color(0.55f, 0.75f, 0.42f, 0), new Color(0.55f, 0.75f, 0.42f, 0)],
            Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add, LightMode = CanvasItemMaterial.LightModeEnum.Unshaded }, ZIndex = 1
        };
        AddChild(p);
    }

    private void Cellar()
    {
        Picture("cellar_wall", new Vector2(-50, 0));
        // the fire of the machine burns behind iron that no ghost can pass
        float fire = 1105 * 1.32f - 50;
        Light(new Vector2(fire, 455), new Color(1.0f, 0.42f, 0.14f), 2.6f, false, 0.55f);
        foreach (float dx in new[] { -152f, 0f }) Picture("grille", new Vector2(fire + dx - 4, 596 - 611 * 0.52f - 8), 0.52f, new Color(0.72f, 0.70f, 0.80f));
        float x = (float)LureGame.BellX * PerMetre;
        Light(new Vector2(x, 250), new Color(0.42f, 0.55f, 0.85f), 4.2f, false, 0.55f);
        // the worn ring of stone below it says where he has to stand
        AddChild(new Ring { Position = new Vector2(x, SideStage.Ground + 14), ZIndex = 1 });
        var beam = new Line2D { Points = [new(x, -10), new(x, 128)], Width = 7, DefaultColor = new Color(0.16f, 0.14f, 0.17f) };
        AddChild(beam);
        bell = new Sprite2D { Texture = PuppetArt.Smooth(Rooms + "cellar_bell.png"), Position = new Vector2(x, 112), Offset = new Vector2(0, 87), TextureFilter = TextureFilterEnum.LinearWithMipmaps, ZIndex = 1 };
        AddChild(bell);
        float r = (float)LureGame.RopeX * PerMetre;
        // over two wheels to the bell
        AddChild(new Line2D { Points = [new(x, 122), new(r, 60)], Width = 3, DefaultColor = new Color(0.44f, 0.35f, 0.24f) });
        rope = new Line2D { Width = 6, DefaultColor = new Color(0.72f, 0.58f, 0.38f), ZIndex = 1, JointMode = Line2D.LineJointMode.Round };
        AddChild(rope);
    }

    private void AddLamp(LureLamp l)
    {
        var at = SideStage.At(l.At.x, l.At.y);
        Picture("sconce", at - new Vector2(30, 34), 1, new Color(1.15f, 1.15f, 1.2f), 2);
        var flame = new Flame { Position = at, ZIndex = 8 };
        AddChild(flame);
        lamps.Add(new Lamp(l, Light(at, Lamplight, 8.5f, true), Halo(at, 120, new Color(1, 0.58f, 0.2f, 0.5f)), flame));
    }

    private void AddScreen(LureScreen s)
    {
        var picture = Picture(s.OnWheels ? "screen_wheels" : "screen", Vector2.Zero, 1, null, 4);
        // down below the floor as well, so that the boards behind it lie in the shadow too
        float half = (float)LureScreen.Half * PerMetre * 0.5f, up = (float)LureScreen.Tall * PerMetre;
        var stops = new LightOccluder2D { Occluder = new OccluderPolygon2D { CullMode = OccluderPolygon2D.CullModeEnum.Disabled, Polygon = [new(-half, -up), new(half, -up), new(half, 160), new(-half, 160)] } };
        AddChild(stops);
        screens.Add((s, picture, stops));
    }

    public void RingBell() => bellSpeed = 5.5f;
    public void PullRope() => ropePull = 1;

    /// <summary>What of the light falls on a figure there: the night, and every lamp that reaches it.</summary>
    public Color On(Vector2d p, out Vector2 from)
    {
        // figures are painted brighter than the walls, so that they stand out in the dark as well
        var sum = new Color(night.R * 1.75f, night.G * 1.75f, night.B * 1.7f);
        float most = 0;
        var way = Vector2.Up;
        void Add(Vector2d at, float energy, float metres)
        {
            if (energy <= 0.01f || !game.Clear(at, p)) return;
            var d = at - p;
            float k = energy * Mathf.Pow(Mathf.Clamp(1 - (float)d.Length / metres, 0, 1), 1.6f);
            sum += new Color(Lamplight.R * k, Lamplight.G * k, Lamplight.B * k, 0);
            if (k > most) (most, way) = (k, new Vector2((float)d.x, (float)-d.y));
        }
        foreach (var l in lamps) Add(l.Rule.At, l.Bright, 8.5f);
        Add(game.Lantern, Lantern.Energy, 9);
        from = way;
        return new Color(Mathf.Min(sum.R, 1.12f), Mathf.Min(sum.G, 1.08f), Mathf.Min(sum.B, 1.05f));
    }

    public void Pass(float dt)
    {
        time += dt;
        foreach (var l in lamps)
        {
            l.Bright = Mathf.Lerp(l.Bright, l.Rule.Lit ? 1 : 0, 1 - Mathf.Exp(-(l.Rule.Lit ? 9 : 22) * dt));
            float w = 1 + 0.05f * Mathf.Sin(time * 9 + (float)l.Rule.At.x) + 0.03f * Mathf.Sin(time * 23);
            l.Light.Energy = l.Bright * w * 0.95f;
            l.Light.Enabled = l.Bright > 0.01f;
            l.Halo.Modulate = l.Halo.Modulate with { A = 0.5f * l.Bright * w };
            l.Flame.Scale = Vector2.One * l.Bright;
            l.Flame.Visible = l.Bright > 0.03f;
        }
        foreach (var (rule, picture, stops) in screens)
        {
            float x = (float)rule.X * PerMetre;
            picture.Position = new Vector2(x - 75, SideStage.Ground + 6 - 230);
            stops.Position = new Vector2(x, SideStage.Ground);
        }
        if (doorShut is not null) doorShut.Visible = !game.DoorOpen;
        if (doorOpen is not null) doorOpen.Visible = game.DoorOpen;
        if (bell is not null && rope is not null)
        {
            bellSpeed += (-34 * bellSwing - 0.9f * bellSpeed) * dt;
            bellSwing += bellSpeed * dt;
            bell.Rotation = bellSwing * 0.42f;
            ropePull = Mathf.MoveToward(ropePull, 0, dt * 1.6f);
            float r = (float)LureGame.RopeX * PerMetre, low = 452 + 46 * Mathf.Sin(ropePull * Mathf.Pi);
            rope.Points = [new(r, 60), new(r + 2 * Mathf.Sin(time), low * 0.6f), new(r + 4 * Mathf.Sin(time * 0.9f), low), new(r + 5 * Mathf.Sin(time * 0.9f), low + 22)];
        }
    }

    private sealed partial class Flame : Node2D
    {
        private float time;
        public override void _Ready() => Material = new CanvasItemMaterial { LightMode = CanvasItemMaterial.LightModeEnum.Unshaded };
        public override void _Process(double dt) { time += (float)dt; QueueRedraw(); }
        public override void _Draw() => Draw(this, Vector2.Zero, 1, time);

        public static void Draw(CanvasItem on, Vector2 at, float size, float time)
        {
            void One(float k, Color c)
            {
                var p = new Vector2[14];
                for (int i = 0; i < p.Length; i++)
                {
                    float t = i / (float)p.Length * Mathf.Tau, up = Mathf.Max(0, -Mathf.Sin(t));
                    p[i] = at + new Vector2(Mathf.Cos(t) * 7 * (1 - 0.6f * up) + 1.5f * Mathf.Sin(time * 11) * up * up, 5 + Mathf.Sin(t) * 7 - up * up * up * 12) * size * k;
                }
                on.DrawColoredPolygon(p, c);
            }
            One(1, new Color(1, 0.62f, 0.2f));
            One(0.55f, new Color(1, 0.95f, 0.72f));
        }
    }

    /// <summary>Worn stone below the bell.</summary>
    private sealed partial class Ring : Node2D
    {
        public override void _Draw()
        {
            float wide = (float)LureGame.BellReach * PerMetre;
            DrawSetTransform(Vector2.Zero, 0, new Vector2(1, 0.16f));
            DrawCircle(Vector2.Zero, wide, new Color(0.50f, 0.55f, 0.75f, 0.13f));
            DrawArc(Vector2.Zero, wide, 0, Mathf.Tau, 72, new Color(0.10f, 0.08f, 0.13f, 0.95f), 9);
            DrawArc(Vector2.Zero, wide - 7, 0, Mathf.Tau, 72, new Color(0.72f, 0.72f, 0.88f, 0.6f), 4);
            DrawArc(Vector2.Zero, wide - 34, 0, Mathf.Tau, 72, new Color(0.72f, 0.72f, 0.88f, 0.28f), 3);
            for (int i = 0; i < 12; i++)
            {
                var d = Vector2.FromAngle(i * Mathf.Tau / 12);
                DrawLine(d * (wide - 32), d * (wide - 9), new Color(0.72f, 0.72f, 0.88f, 0.45f), 5);
            }
        }
    }
}
