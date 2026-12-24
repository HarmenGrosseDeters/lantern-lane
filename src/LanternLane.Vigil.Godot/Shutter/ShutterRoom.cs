using Godot;
using g3;
using g3.Clipper2;
using LanternLane.Vigil.Core.Shutter;

namespace LanternLane.Vigil.Godot.Shutter;

/// <summary>
/// The room of the shutter fight, seen from straight above, so that every shape of light lies as the rules have it. After `--`:
/// --demo lets a practice player play, --stage=N starts at that lesson, --seed=N, --shot=file.png --at=N, --frames=N ends a film.
/// </summary>
public sealed partial class ShutterRoom : Node2D
{
    private const float Scale_ = 76;

    private ShutterLessons lessons = null!;
    private ShutterBot? bot;
    private Node2D floor = null!, light = null!, things = null!;
    private ShaderMaterial lit = null!;
    private Texture2D stone = null!, wall = null!;
    private Label hint = null!, news = null!, keys = null!;
    private readonly Dictionary<string, AudioStreamPlayer[]> sounds = new();
    private readonly List<(Vector2d[] Outline, Vector2d Drift, double Age)> pieces = new();
    private readonly List<(ShutterEventKind Kind, Vector2d At, double Age)> marks = new();
    private bool slit, ring, demo;
    private uint seed = 1;
    private int stage, frame, shotAt = 120, frames;
    private string? shot;
    private double pending, clock, newsFor, burning;

    public override void _Ready()
    {
        foreach (var a in OS.GetCmdlineUserArgs())
        {
            if (a == "--demo") demo = true;
            if (a.StartsWith("--seed=")) seed = uint.Parse(a[7..]);
            if (a.StartsWith("--stage=")) stage = int.Parse(a[8..]);
            if (a.StartsWith("--shot=")) shot = a[7..];
            if (a.StartsWith("--at=")) shotAt = int.Parse(a[5..]);
            if (a.StartsWith("--frames=")) frames = int.Parse(a[9..]);
        }
        lessons = new ShutterLessons(seed, stage);
        if (demo) bot = new ShutterBot(ShutterHabit.Changes, seed);
        RenderingServer.SetDefaultClearColor(new Color(0.018f, 0.016f, 0.035f));
        stone = GD.Load<Texture2D>("res://Textures/floor-slabs-plain.png");
        wall = GD.Load<Texture2D>("res://Textures/wall-stone.png");

        lit = new ShaderMaterial { Shader = GD.Load<Shader>("res://Shutter/lantern_floor.gdshader") };
        lit.SetShaderParameter("stone", stone);
        var centre = new Vector2(640, 344);
        AddChild(floor = new Node2D { Position = centre });
        AddChild(light = new Node2D { Position = centre, Material = lit });
        AddChild(things = new Node2D { Position = centre });
        floor.Draw += DrawFloor;
        light.Draw += DrawLight;
        things.Draw += DrawThings;

        var ui = new CanvasLayer();
        AddChild(ui);
        Label Text(float y, int size, Color colour)
        {
            var l = new Label { Position = new Vector2(0, y), Size = new Vector2(1280, size * 1.6f), HorizontalAlignment = HorizontalAlignment.Center };
            l.AddThemeFontSizeOverride("font_size", size);
            l.AddThemeColorOverride("font_color", colour);
            l.AddThemeColorOverride("font_outline_color", new Color(0, 0, 0, 0.85f));
            l.AddThemeConstantOverride("outline_size", 6);
            ui.AddChild(l);
            return l;
        }
        hint = Text(24, 22, new Color(0.96f, 0.9f, 0.72f));
        news = Text(300, 34, new Color(1.0f, 0.93f, 0.8f));
        keys = Text(690, 15, new Color(0.6f, 0.6f, 0.68f));
        keys.Text = "WASD gehen   linke Taste Spalt   rechte Taste Ring   Leertaste Schatten   Tab Lektionen überspringen   R neu   Esc Ende";

        foreach (var (name, files) in new[] { ("cut", "swish"), ("hit", "glass"), ("ring", "latch"), ("caught", "bell"), ("hurt", "thump"), ("block", "clank") })
            sounds[name] = Enumerable.Range(1, 2).Select(i =>
            {
                var file = $"res://Room3D/Sounds/{files}_{(files == "bell" ? 1 : i)}.wav";
                var p = new AudioStreamPlayer { Stream = GD.Load<AudioStream>(file), VolumeDb = -6 };
                AddChild(p);
                return p;
            }).ToArray();
    }

    private static Vector2 At(Vector2d p) => new((float)p.x * Scale_, (float)-p.y * Scale_);
    private static Vector2[] At(Polygon2d p) => p.Vertices.Select(At).ToArray();

    private void Play(string name) => sounds[name][frame % 2].Play();

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) slit = true;
        if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right }) ring = true;
        if (e is not InputEventKey { Pressed: true, Echo: false } key) return;
        if (key.PhysicalKeycode == Key.R) { lessons.Again(); Forget(); }
        if (key.PhysicalKeycode == Key.Tab) { lessons.Skip(); Forget(); }
        if (key.PhysicalKeycode == Key.Escape) GetTree().Quit();
    }

    private void Forget()
    {
        pieces.Clear();
        marks.Clear();
        news.Text = "";
    }

    private ShutterInput Mine()
    {
        if (bot != null) return bot.Act(lessons.Room);
        var walk = Vector2d.Zero;
        if (Input.IsPhysicalKeyPressed(Key.A)) walk.x -= 1;
        if (Input.IsPhysicalKeyPressed(Key.D)) walk.x += 1;
        if (Input.IsPhysicalKeyPressed(Key.W)) walk.y += 1;
        if (Input.IsPhysicalKeyPressed(Key.S)) walk.y -= 1;
        var m = things.GetLocalMousePosition();
        return new ShutterInput(walk, new Vector2d(m.X / Scale_, -m.Y / Scale_), slit, ring, Input.IsPhysicalKeyPressed(Key.Space));
    }

    public override void _Process(double delta)
    {
        // a picture or a film takes one step for each frame, whatever the machine
        pending += shot != null || frames > 0 ? ShutterFight.Dt : Math.Min(delta, 0.1);
        while (pending >= ShutterFight.Dt - 1e-9)
        {
            pending -= ShutterFight.Dt;
            var room = lessons.Room;
            var before = room.WorldBody();
            lessons.Step(Mine());
            slit = ring = false;
            clock += ShutterFight.Dt;
            foreach (var e in room.Events) Heard(room, e, before);
            if (room != lessons.Room) Forget();
            burning -= ShutterFight.Dt;
            for (int i = 0; i < pieces.Count; i++) pieces[i] = pieces[i] with { Age = pieces[i].Age + ShutterFight.Dt };
            for (int i = 0; i < marks.Count; i++) marks[i] = marks[i] with { Age = marks[i].Age + ShutterFight.Dt };
            pieces.RemoveAll(p => p.Age > 1.2);
            marks.RemoveAll(m => m.Age > 0.8);
            if ((newsFor -= ShutterFight.Dt) < 0 && !lessons.Room.Over) news.Text = "";
        }
        hint.Text = lessons.Hint;
        lit.SetShaderParameter("eye", At(lessons.Room.Hunter));
        floor.QueueRedraw();
        light.QueueRedraw();
        things.QueueRedraw();
        frame++;
        if (shot != null && frame == shotAt)
        {
            GetViewport().GetTexture().GetImage().SavePng(shot);
            GetTree().Quit();
        }
        if (frames > 0 && frame >= frames) GetTree().Quit();
    }

    private void Heard(ShutterFight room, ShutterEvent e, Polygon2d before)
    {
        marks.Add((e.Kind, e.At, 0));
        switch (e.Kind)
        {
            case ShutterEventKind.SlitBurns:
                burning = 0.16;
                Play("cut");
                break;
            case ShutterEventKind.Cut:
                Play("hit");
                // what was burnt off drifts away and goes out
                foreach (var gone in Clipper2Polygons.Difference(new[] { new GeneralPolygon2d(before) }, new[] { new GeneralPolygon2d(room.WorldBody()) }).Polygons)
                {
                    if (gone.Outer.Area < 0.01) continue;
                    var middle = ShutterFight.Middle(gone.Outer);
                    var away = middle - room.Ghost;
                    pieces.Add((gone.Outer.Vertices.ToArray(), away.Length > 0.01 ? away.Normalized : new Vector2d(0, 1), 0));
                }
                break;
            case ShutterEventKind.RingCast: Play("ring"); break;
            case ShutterEventKind.Caught: Play("caught"); break;
            case ShutterEventKind.Hurt: Play("hurt"); break;
            case ShutterEventKind.Blocked:
            case ShutterEventKind.ShadowBroke: Play("block"); break;
            case ShutterEventKind.Won:
                (news.Text, newsFor) = (lessons.Stage == ShutterLessons.Fight ? "Er ist vergangen.   R: noch einmal" : "", 99);
                break;
            case ShutterEventKind.Lost:
                (news.Text, newsFor) = ("Deine Laterne erlischt.   R: noch einmal", 99);
                break;
        }
    }

    private void DrawFloor()
    {
        var room = new Rect2(-(float)ShutterFight.HalfWidth * Scale_, -(float)ShutterFight.HalfHeight * Scale_, 2 * (float)ShutterFight.HalfWidth * Scale_, 2 * (float)ShutterFight.HalfHeight * Scale_);
        // the floor in the dark: the slabs barely there
        var corners = new[] { room.Position, new Vector2(room.End.X, room.Position.Y), room.End, new Vector2(room.Position.X, room.End.Y) };
        floor.DrawPolygon(corners, Enumerable.Repeat(new Color(0.11f, 0.11f, 0.2f), 4).ToArray(), corners.Select(c => c / 300).ToArray(), stone);
        floor.TextureRepeat = CanvasItem.TextureRepeatEnum.Enabled;
        floor.DrawRect(room.Grow(10), new Color(0.13f, 0.11f, 0.15f), false, 20);
    }

    /// <summary>A fan from the lantern over what it sees; the shader puts the lit stone there.</summary>
    private void DrawLight()
    {
        var f = lessons.Room;
        var eye = At(f.Hunter);
        var seen = At(f.Seen);
        float share = f.Shading ? 0.75f : 1;
        var plain = new Color(0.62f * share, 0.47f * share, 0.26f * share);
        for (int i = 0; i < seen.Length; i++)
            Triangle(eye, seen[i], seen[(i + 1) % seen.Length], plain);
        // the ring burnt into the floor
        if (f.RingLeft > 0)
        {
            float left = (float)Math.Min(1, f.RingLeft / 1.0);
            var colour = f.Held ? new Color(1.5f, 1.15f, 0.55f, left) : new Color(1.15f, 0.8f, 0.4f, left);
            foreach (var piece in f.Ring) Fill(piece, colour);
        }
        if (burning > 0) foreach (var piece in f.SlitShape) Fill(piece, new Color(3.2f, 2.7f, 1.8f, (float)(burning / 0.16)));
    }

    private void Triangle(Vector2 a, Vector2 b, Vector2 c, Color colour)
    {
        if (Math.Abs((b - a).Cross(c - a)) < 0.5f) return;
        light.DrawPrimitive(new[] { a, b, c }, new[] { colour, colour, colour }, new[] { a, b, c });
    }

    private void Fill(GeneralPolygon2d shape, Color colour)
    {
        var made = new TriangulatedPolygonGenerator { Polygon = shape, Subdivisions = 1 };
        made.Generate();
        var mesh = made.MakeDMesh();
        foreach (var t in mesh.Triangles())
        {
            Vector3d a = mesh.GetVertex(t.a), b = mesh.GetVertex(t.b), c = mesh.GetVertex(t.c);
            Triangle(At(new Vector2d(a.x, a.y)), At(new Vector2d(b.x, b.y)), At(new Vector2d(c.x, c.y)), colour);
        }
    }

    private void Outline(IReadOnlyList<GeneralPolygon2d> shapes, Color colour, float width)
    {
        foreach (var s in shapes)
            foreach (var ring_ in s.Holes.Prepend(s.Outer))
            {
                var line = At(ring_);
                things.DrawPolyline(line.Append(line[0]).ToArray(), colour, width, true);
            }
    }

    private void DrawThings()
    {
        var f = lessons.Room;
        var eye = At(f.Hunter);
        if (f.Shading)
        {
            var wedge = Clipper2Polygons.Intersection(new[] { new GeneralPolygon2d(Ccw(f.ShadowWedge())) }, new[] { new GeneralPolygon2d(f.Seen) }).Polygons;
            foreach (var part in wedge)
            {
                var line = At(part.Outer);
                if (Geometry2D.TriangulatePolygon(line).Length > 0) things.DrawColoredPolygon(line, new Color(0.02f, 0.0f, 0.06f, 0.88f));
            }
            Outline(wedge, new Color(0.45f, 0.3f, 0.8f, 0.8f), 2);
        }
        // the line that will burn
        if (f.Charging > 0) Outline(f.SlitShape, new Color(1.0f, 0.95f, 0.75f, 0.35f + 0.5f * (float)(1 - f.Charging / ShutterFight.SlitCharge)), 1);

        foreach (var piece in pieces)
        {
            var moved = piece.Outline.Select(v => At(v + piece.Drift * (piece.Age * 0.9))).ToArray();
            float a = (float)Math.Max(0, 1 - piece.Age / 1.2);
            if (Geometry2D.TriangulatePolygon(moved).Length > 0) things.DrawColoredPolygon(moved, new Color(1.0f, 0.62f * a, 0.25f, 0.75f * a));
        }
        DrawGhost(f);

        foreach (var pillar in f.Pillars) Pillar(pillar);
        DrawHunter(f, eye);

        foreach (var m in marks)
        {
            float t = (float)(m.Age / 0.8);
            if (m.Kind is ShutterEventKind.Wail)
                things.DrawArc(At(m.At), (float)ShutterFight.WailReach * Scale_ * Math.Min(1, t * 2.5f), 0, Mathf.Tau, 96, new Color(0.7f, 0.8f, 1.0f, 0.7f * (1 - t)), 8, true);
            if (m.Kind is ShutterEventKind.Hurt)
                things.DrawArc(At(m.At), 20 + 70 * t, 0, Mathf.Tau, 48, new Color(1.0f, 0.2f, 0.15f, 1 - t), 6, true);
            if (m.Kind is ShutterEventKind.ShadowBroke or ShutterEventKind.Blocked)
                things.DrawArc(At(m.At), 12 + 50 * t, 0, Mathf.Tau, 48, new Color(0.65f, 0.45f, 1.0f, 1 - t), 5, true);
        }
    }

    private static Polygon2d Ccw(Polygon2d p)
    {
        if (p.SignedArea < 0) p.Reverse();
        return p;
    }

    private void Pillar(Polygon2d pillar)
    {
        var foot = At(pillar);
        var middle = At(ShutterFight.Middle(pillar));
        var top = foot.Select(v => middle + (v - middle) * 0.82f + new Vector2(0, -14)).ToArray();
        for (int i = 0; i < foot.Length; i++)
        {
            int j = (i + 1) % foot.Length;
            var side = new[] { foot[i], foot[j], top[j], top[i] };
            float shade = 0.12f + 0.1f * Math.Max(0, (At(lessons.Room.Hunter) - (foot[i] + foot[j]) / 2).Normalized().Dot(((foot[i] + foot[j]) / 2 - middle).Normalized()));
            if (Geometry2D.TriangulatePolygon(side).Length > 0) things.DrawColoredPolygon(side, new Color(shade, shade * 0.85f, shade * 0.9f));
        }
        things.DrawPolygon(top, top.Select(_ => new Color(0.55f, 0.5f, 0.55f)).ToArray(), top.Select(v => v / 140).ToArray(), wall);
        things.DrawPolyline(top.Append(top[0]).ToArray(), new Color(0.05f, 0.04f, 0.06f), 2, true);
    }

    private void DrawGhost(ShutterFight f)
    {
        var state = f.State;
        double t = f.StateTime;
        if (state == ShutterGhostState.Dead)
        {
            float gone = (float)Math.Max(0, 1 - t);
            if (gone <= 0) return;
        }
        var way = (f.Hunter - f.Ghost).Normalized;
        double swell = state == ShutterGhostState.Inhale ? 1 + 0.35 * t / ShutterFight.InhaleTime : 1;
        double gather = state == ShutterGhostState.Gather ? t / ShutterFight.GatherTime : 0;
        var body = f.Body.Vertices.Select((v, i) =>
        {
            // it breathes and frays; gathering, it draws itself back and out into a point towards the hunter
            double ripple = 1 + 0.04 * Math.Sin(clock * 7 + i * 1.7);
            var p = v * ripple * swell;
            if (gather > 0 && p.Length > 0.01)
            {
                double facing = p.Normalized.Dot(way);
                p += way * (gather * (0.5 * Math.Pow(Math.Max(0, facing), 6) - 0.25));
            }
            if (state == ShutterGhostState.Reel) p += new Vector2d(Math.Sin(clock * 23 + i), Math.Cos(clock * 19 + i)) * 0.06;
            return At(f.Ghost + p);
        }).ToArray();
        var colour = f.Wary ? new Color(0.62f, 0.45f, 0.95f) : new Color(0.55f, 0.82f, 0.95f);
        if (gather > 0) colour = colour.Lerp(new Color(1.0f, 0.35f, 0.3f), (float)gather);
        float alpha = state == ShutterGhostState.Dead ? (float)Math.Max(0, 1 - t) : f.Shaded(f.Ghost) ? 0.35f : 0.8f;
        var at = At(f.Ghost);
        if (state == ShutterGhostState.Lunge)
            for (int k = 1; k <= 3; k++)
                things.DrawCircle(At(f.Ghost - f.LungeWay * 0.35 * k), (float)f.Reach * Scale_ * (1 - 0.2f * k), new Color(colour, 0.25f / k));
        things.DrawCircle(at, (float)f.Reach * Scale_ * 1.5f, new Color(colour, 0.09f * alpha));
        if (Geometry2D.TriangulatePolygon(body).Length > 0) things.DrawColoredPolygon(body, new Color(colour * 0.75f, alpha));
        things.DrawPolyline(body.Append(body[0]).ToArray(), new Color(colour.Lerp(Colors.White, 0.6f), alpha), 2.5f, true);
        if (state == ShutterGhostState.Dead) return;
        var eyes = At(way * (f.Reach * 0.4));
        var beside = At(way.Perp * (f.Reach * 0.22));
        var eye = state is ShutterGhostState.Gather or ShutterGhostState.Lunge ? new Color(1.0f, 0.85f, 0.3f) : new Color(0.03f, 0.02f, 0.08f);
        float wide = state == ShutterGhostState.Reel ? 2 : (float)Math.Max(3, f.Reach * 9);
        things.DrawCircle(at + eyes + beside, wide, eye);
        things.DrawCircle(at + eyes - beside, wide, eye);
        // the mouth opens as it draws breath
        if (state == ShutterGhostState.Inhale)
        {
            things.DrawCircle(at + eyes * 0.3f, (float)(3 + 14 * t / ShutterFight.InhaleTime), new Color(0.03f, 0.02f, 0.08f));
            float r = (float)(f.Reach * Scale_ * (2.6 - 1.4 * (t * 2 % 1)));
            things.DrawArc(at, r, 0, Mathf.Tau, 48, new Color(colour, 0.5f), 2, true);
        }
    }

    private void DrawHunter(ShutterFight f, Vector2 at)
    {
        float r = (float)ShutterFight.HunterRadius * Scale_;
        var way = At(f.Aim).Normalized();
        var side = new Vector2(-way.Y, way.X);
        things.DrawCircle(at + new Vector2(4, 6), r * 1.05f, new Color(0, 0, 0, 0.45f));
        things.DrawColoredPolygon(new[] { at - side * r * 1.1f - way * r * 0.2f, at - way * r * 1.35f - side * r * 0.45f, at - way * r * 1.35f + side * r * 0.45f, at + side * r * 1.1f - way * r * 0.2f, at + way * r * 0.5f }, new Color(0.33f, 0.2f, 0.13f));
        things.DrawCircle(at, r * 0.82f, new Color(0.16f, 0.1f, 0.08f));
        things.DrawCircle(at, r * 0.42f, new Color(0.27f, 0.17f, 0.11f));
        // the lantern in the hunter's fist, its shutter showing what it throws
        var lamp = at + way * r * 1.25f + side * r * 0.55f;
        things.DrawCircle(lamp, 17, new Color(1.0f, 0.75f, 0.35f, 0.18f));
        things.DrawCircle(lamp, 7.5f, new Color(0.3f, 0.22f, 0.1f));
        if (f.Shading) things.DrawCircle(lamp, 5.5f, new Color(0.25f, 0.12f, 0.45f));
        else things.DrawCircle(lamp, 5.5f, new Color(1.0f, 0.85f, 0.5f));
        // what is left of the hunter: flames; and the oil for the ring
        for (int i = 0; i < ShutterFight.Lives; i++)
            things.DrawCircle(at + new Vector2((i - 1) * 11, r + 13), 3.5f, i < f.Life ? new Color(1.0f, 0.72f, 0.3f) : new Color(0.3f, 0.25f, 0.25f, 0.6f));
        things.DrawRect(new Rect2(at.X - 20, at.Y + r + 20, 40, 4), new Color(0, 0, 0, 0.6f));
        things.DrawRect(new Rect2(at.X - 20, at.Y + r + 20, 40 * (float)f.Oil, 4), f.Oil >= ShutterFight.RingOil ? new Color(0.95f, 0.85f, 0.5f) : new Color(0.55f, 0.4f, 0.3f));
    }
}
