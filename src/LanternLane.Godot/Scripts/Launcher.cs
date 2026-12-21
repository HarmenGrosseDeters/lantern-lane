using Godot;
using LanternLane.Poly.Core;

namespace LanternLane.Godot;

/// <summary>
/// Unified Godot 4.8 Game Hub Launcher for all three Lantern Lane games:
///   [1] Villa Mystery (8-room co-op detective)
///   [2] Action Platformer (7 scrolling biome-matched bosses)
///   [3] Polygonal Arena (live geometry3Sharp MVC cage, carve, shatter, mirror beam, Salt Seal)
/// Also supports --capture-trilogy to render real Godot 4.8 PNG screenshots of all games!
/// </summary>
public partial class Launcher : Node2D
{
    private AudioSynth audio = null!;
    private Node2D? activeHost;
    private int selected;
    private readonly Dictionary<Key, bool> prevKeys = new();

    private bool captureMode;
    private int captureStep;
    private int waitFrames;

    private readonly (string Title, string Sub, string Badge, string BgImg, string SpriteImg, Color Accent)[] cards =
    {
        ("I · Villa Mystery", "8-room co-op detective\nClipper2 light cones, CDT navmesh,\nhiding cutouts & Clue Notebook", "LanternLane.Core", "bg_library.jpg", "ghost_dustwick.png", new Color(0.98f, 0.78f, 0.28f)),
        ("II · Action Platformer", "7 biome-matched boss arenas\nSlopes, grapple bells, telegraphed\nattacks & GameCamera2d", "Platformer.Core", "bg_conservatory.jpg", "ghost_hushmire.png", new Color(0.75f, 0.56f, 0.98f)),
        ("III · Polygonal Arena", "Live geometry3Sharp meshes\nFloater MVC cage, Z-laser bank shot,\nmist carve & freehand Salt Seal", "Poly.Core", "bg_belfry.jpg", "ghost_frostbell.png", new Color(0.38f, 0.92f, 0.84f))
    };

    public override void _Ready()
    {
        audio = new AudioSynth();
        AddChild(audio);

        string[] args = OS.GetCmdlineUserArgs();
        captureMode = args.Contains("--capture-trilogy");
        if (captureMode)
        {
            captureStep = 0;
            waitFrames = 4;
        }
    }

    private bool Pressed(Key k)
    {
        bool now = Input.IsKeyPressed(k);
        prevKeys.TryGetValue(k, out bool prev);
        prevKeys[k] = now;
        return now && !prev;
    }

    private void ReturnToLauncher()
    {
        if (activeHost != null)
        {
            activeHost.QueueFree();
            activeHost = null;
        }
        Visible = true;
        var cam = new Camera2D { Position = new Vector2(640, 360) };
        AddChild(cam);
        cam.MakeCurrent();
        cam.QueueFree();
        QueueRedraw();
    }

    private Node2D LaunchGame(int index)
    {
        if (activeHost != null) { activeHost.QueueFree(); activeHost = null; }
        Node2D host = index switch
        {
            0 => new VillaHost(),
            1 => new PlatformerHost(),
            _ => new PolyHost()
        };
        if (host is VillaHost vh) vh.Init(audio, ReturnToLauncher);
        else if (host is PlatformerHost ph) ph.Init(audio, ReturnToLauncher);
        else if (host is PolyHost poly) poly.Init(audio, ReturnToLauncher);

        activeHost = host;
        GetTree().Root.AddChild(host);
        Visible = false;
        return host;
    }

    public override void _Input(InputEvent @event)
    {
        if (activeHost != null || captureMode) return;
        if (@event is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left)
        {
            for (int i = 0; i < 3; i++)
            {
                if (CardRect(i).HasPoint(mb.Position))
                {
                    selected = i;
                    LaunchGame(i);
                    break;
                }
            }
        }
    }

    public override void _Process(double delta)
    {
        if (captureMode)
        {
            ProcessCapture();
            return;
        }
        if (activeHost != null) return;

        if (Pressed(Key.Left) || Pressed(Key.A)) selected = (selected + 2) % 3;
        if (Pressed(Key.Right) || Pressed(Key.D)) selected = (selected + 1) % 3;
        if (Pressed(Key.Key1)) LaunchGame(0);
        if (Pressed(Key.Key2)) LaunchGame(1);
        if (Pressed(Key.Key3)) LaunchGame(2);
        if (Pressed(Key.Enter) || Pressed(Key.Space)) LaunchGame(selected);
        QueueRedraw();
    }

    private void ProcessCapture()
    {
        if (--waitFrames > 0) return;
        string dir = ProjectSettings.GlobalizePath("res://../../screenshots/godot48");
        DirAccess.MakeDirRecursiveAbsolute(dir);

        string file = captureStep switch
        {
            0 => "g01_launcher.png",
            1 => "g02_villa_8rooms.png",
            2 => "g03_platformer_hushmire.png",
            3 => "g04_poly_act1_dustwick.png",
            4 => "g05_poly_act2_hushmire.png",
            5 => "g06_poly_act3_frostbell.png",
            _ => $"g_{captureStep}.png"
        };
        GetViewport().GetTexture().GetImage().SavePng(Path.Combine(dir, file));
        GD.Print($"Saved Godot 4.8 screenshot: {file}");

        captureStep++;
        switch (captureStep)
        {
            case 1:
                ((VillaHost)LaunchGame(0)).SetupCapturePose();
                waitFrames = 5;
                break;
            case 2:
                ((PlatformerHost)LaunchGame(1)).SetupCapturePose();
                waitFrames = 5;
                break;
            case 3:
                ((PolyHost)LaunchGame(2)).SetupCapturePose(PolyAct.Dustwick);
                waitFrames = 5;
                break;
            case 4:
                ((PolyHost)activeHost!).SetupCapturePose(PolyAct.Hushmire);
                waitFrames = 5;
                break;
            case 5:
                ((PolyHost)activeHost!).SetupCapturePose(PolyAct.Frostbell);
                waitFrames = 5;
                break;
            default:
                GetTree().Quit();
                break;
        }
    }

    private static Rect2 CardRect(int i) => new(64 + i * 392, 200, 368, 410);

    public override void _Draw()
    {
        var vp = GetViewportRect().Size;
        var font = ArtCache.GetFont();

        var bg = ArtCache.Get("bg_rooftops.jpg");
        if (bg != null) DrawTextureRect(bg, new Rect2(0, 0, vp.X, vp.Y), false, new Color(0.55f, 0.58f, 0.72f));
        else DrawRect(new Rect2(0, 0, vp.X, vp.Y), new Color(0.05f, 0.06f, 0.13f));
        DrawRect(new Rect2(0, 0, vp.X, vp.Y), new Color(0.04f, 0.055f, 0.12f, 0.58f));

        // Title header
        DrawString(font, new Vector2(64, 96), "LANTERN LANE TRILOGY", fontSize: 40, modulate: new Color(1f, 0.92f, 0.62f));
        DrawString(font, new Vector2(66, 134), "Unified Godot 4.8 (.NET) Desktop Host  ·  Powered by geometry3Sharp", fontSize: 16, modulate: new Color(0.75f, 0.92f, 0.96f));

        // 3 Game Cards
        for (int i = 0; i < 3; i++)
        {
            var c = cards[i];
            var r = CardRect(i);
            bool sel = i == selected;
            DrawRect(r, new Color(0.08f, 0.10f, 0.19f, 0.92f));
            var cBg = ArtCache.Get(c.BgImg);
            if (cBg != null)
                DrawTextureRect(cBg, new Rect2(r.Position + new Vector2(8, 8), new Vector2(r.Size.X - 16, 195)), false, new Color(0.86f, 0.88f, 0.96f));
            var spr = ArtCache.Get(c.SpriteImg);
            if (spr != null)
                DrawTextureRect(spr, new Rect2(r.Position + new Vector2(r.Size.X * 0.5f - 62, 42), new Vector2(124, 136)), false);

            DrawRect(r, sel ? c.Accent : new Color(0.30f, 0.36f, 0.54f), false, sel ? 3.5f : 1.5f);
            DrawString(font, r.Position + new Vector2(20, 238), c.Title, fontSize: 22, modulate: c.Accent.Lightened(0.25f));
            DrawString(font, r.Position + new Vector2(20, 264), c.Badge, fontSize: 12, modulate: new Color(0.65f, 0.78f, 0.92f));

            string[] lines = c.Sub.Split('\n');
            for (int li = 0; li < lines.Length; li++)
                DrawString(font, r.Position + new Vector2(20, 300 + li * 22), lines[li], fontSize: 13, modulate: new Color(0.90f, 0.92f, 0.96f));

            DrawString(font, r.Position + new Vector2(20, 386), $"Press [{i + 1}] or Click to Launch →", fontSize: 13, modulate: sel ? Colors.White : c.Accent);
        }

        DrawString(font, new Vector2(64, 668), "Controls:  [1/2/3] or Click to launch  ·  [Esc] inside any game returns here  ·  Gamepads supported in Villa & Platformer",
            fontSize: 13, modulate: new Color(0.70f, 0.78f, 0.90f));
    }
}
