using System.Globalization;
using g3;
using Godot;
using LanternLane.Vigil.Core.Clash;

namespace LanternLane.Vigil.Godot.Side2D.Clash;

/// <summary>
/// The duel in the cellar (docs/vigil/clash-trial.md): keys, picture and sound. ClashFight decides everything.
/// V takes the life out of the room again (docs/vigil/cellar-life-trial.md): dust, swinging chains, the light of blows and the computed sounds.
/// K changes the guard between the figure with depth and the painting on bones.
/// Arguments: --painted --demo[=habit] --seed=n --practice --shot=file.png --at=step[,step...] --moves=hunter|guard:movement[:from:to] (or walk, away) --smoke=file.txt --flat --still --direct --level --times --lightmap (what BouncedLight found, instead of the picture)
/// L switches the light that goes on from lit things (docs/vigil/bounced-light-trial.md), F3 shows how long the picture takes.
/// G takes the depth inside the paintings away and back (docs/vigil/cellar-relief-depth-trial.md).
/// T changes between the cellar in layers (DeepCellar) and the old one, which is one painting.
/// </summary>
public sealed partial class ClashScene : Node2D
{
    private const float PerMetre = SideStage.PerMetre, Floor = SideStage.Ground + 12;
    private static readonly Color Lamplight = new(1.0f, 0.66f, 0.32f), Fire = new(1.0f, 0.44f, 0.16f), Night = new(0.44f, 0.41f, 0.54f), Cold = new(0.62f, 0.84f, 1.0f);

    private sealed class Actor
    {
        public required CanvasGroup Group;
        public required ClashFigure Figure;
        public required ShaderMaterial Material;
        public float Turned = 1, Flash, Gone;
        public int Falls;
        public Vector2 On(Vector2 v) => Group.Position + v * Figure.Scale;
    }

    private Node2D root = null!, front = null!;
    private DeepCellar? deep;
    private readonly List<CanvasItem> old = new();
    private bool flat;
    private Actor hunter = null!, guard = null!;
    private SideSparks sparks = null!;
    private SideSounds sounds = null!;
    private ClashHud hud = null!;
    private GradientTexture2D round = null!, wide = null!;
    private PointLight2D lamp = null!, fire = null!;
    private Sprite2D halo = null!, fireHalo = null!;

    private ClashFight fight = null!;
    private ClashBot? bot;
    private uint seed = 1;
    private WeaponKind startWeapon = WeaponKind.Sabre;
    private bool paused, practice, dodge, heal, strike, block, switchWeapon;
    private float behind, clock, camera = 8, zoom = 1.6f, punch, slow, lampPower = 1, eyes = 0.4f, fade;
    private Vector2 shake, kick;
    private CellarDust dust = null!;
    private CellarChains chains = null!;
    private CellarSounds cellar = null!;
    private CellarProps props = null!;
    private PointLight2D spark = null!;
    private Vector2 flashAt;
    private float flash, clink;
    private bool still, direct, times, level, stands;
    private BouncedLight bounce = null!;
    private double told;
    private readonly Sprite2D[] shadows = new Sprite2D[6];
    private readonly RandomNumberGenerator dice = new() { Seed = 3 };

    private string? shot;
    private readonly Queue<int> shotsAt = new();
    private int shotCount, frame;

    public override void _Ready()
    {
        string? smoke = null, moves = null;
        foreach (string a in OS.GetCmdlineUserArgs())
        {
            if (a == "--practice") practice = true;
            if (a == "--flat") flat = true;
            if (a == "--still") still = true;
            if (a == "--direct") direct = true;
            if (a == "--times") times = true;
            if (a.StartsWith("--weapon=") && a[9..].Equals("halberd", StringComparison.OrdinalIgnoreCase)) startWeapon = WeaponKind.Halberd;
            if (a == "--level") level = true;
            if (a.StartsWith("--seed=")) seed = uint.Parse(a[7..]);
            if (a.StartsWith("--shot=")) shot = a[7..];
            if (a.StartsWith("--at=")) foreach (string n in a[5..].Split(',')) shotsAt.Enqueue(int.Parse(n));
            if (a.StartsWith("--moves=")) moves = a[8..];
            if (a.StartsWith("--smoke=")) smoke = a[8..];
        }
        foreach (string a in OS.GetCmdlineUserArgs())
            if (a.StartsWith("--demo")) bot = new ClashBot(a.Length > 7 ? Enum.Parse<ClashHabit>(a[7..]) : ClashHabit.Good, seed);
        if (smoke is not null) bot ??= new ClashBot(ClashHabit.Good, seed);
        if (shot is not null && shotsAt.Count == 0) shotsAt.Enqueue(120);

        AddChild(new WorldEnvironment
        {
            Environment = new global::Godot.Environment
            {
                BackgroundMode = global::Godot.Environment.BGMode.Canvas, GlowEnabled = true, GlowIntensity = 0.45f, GlowStrength = 1.0f, GlowBloom = 0.0f, GlowHdrThreshold = 0.92f,
                GlowBlendMode = global::Godot.Environment.GlowBlendModeEnum.Additive, TonemapMode = global::Godot.Environment.ToneMapper.Linear
            }
        });
        AddChild(deep = new DeepCellar());
        AddChild(root = new Node2D());
        Room();
        root.AddChild(props = new CellarProps(Floor, PerMetre));
        guard = MakeActor(new GuardFigure());
        hunter = MakeActor(new HunterFigure());
        root.AddChild(dust = new CellarDust());
        root.AddChild(sparks = new SideSparks());
        AddChild(front = new Node2D { ZIndex = 20 });
        front.AddChild(chains = new CellarChains());
        AddChild(cellar = new CellarSounds());
        AddChild(sounds = new SideSounds { Bus = CellarSounds.Bus });
        var above = new CanvasLayer { Layer = 5 };
        AddChild(above);
        above.AddChild(hud = new ClashHud());
        Deepen(!flat);
        Enliven(!still);
        AddChild(bounce = new BouncedLight(deep.ForBounce));
        // the light sees the fighters and nothing else of this picture; the way down to them must be open for it
        root.VisibilityLayer = BouncedLight.Usual | BouncedLight.Shines;
        foreach (var a in new[] { hunter, guard }) Shines(a.Group);
        Fill(!OS.GetCmdlineUserArgs().Contains("--painted"));
        Bounce(!direct);
        deep.Inside(!level);
        Time(times);
        if (OS.GetCmdlineUserArgs().Contains("--lightmap"))
        {
            var over = new CanvasLayer { Layer = 4 };
            over.AddChild(new TextureRect { Texture = bounce.Light, Position = BouncedLight.Field.Position, Size = BouncedLight.Field.Size, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, Modulate = new Color(4, 4, 4) });
            AddChild(over);
        }
        Restart();
        if (moves is not null) { ShowMoves(moves); return; }
        if (smoke is not null) SmokeTest(smoke);
    }

    private void Restart()
    {
        fight = new ClashFight(seed, weapon: startWeapon) { Practice = practice };
        ((HunterFigure)hunter.Figure).SetWeapon(fight.Weapon);
        blades.Clear();
        props.UpdateProps(fight.Props);
        hud.Fight = fight;
        hud.Begin(practice ? "Übung" : "Der Heizkeller");
        sparks.Clear();
        (flash, clink) = (0, 0);
        foreach (var a in new[] { hunter, guard }) (a.Gone, a.Flash, a.Falls) = (0, 0, 0);
        (slow, behind, lampPower, fade, stands) = (0, 0, 1, 0, false);
        guard.Turned = -1;
        hunter.Turned = 1;
        camera = 8;
        Show(0);
        for (int i = 0; i < 30; i++) { hunter.Figure.Swing(0); guard.Figure.Swing(0); }
    }

    // ------------------------------------------------------------------ the place

    private static GradientTexture2D Gradient(float[] at, float[] much) => new()
    {
        Width = 512, Height = 512, Fill = GradientTexture2D.FillEnum.Radial, FillFrom = new Vector2(0.5f, 0.5f), FillTo = new Vector2(1, 0.5f),
        Gradient = new Gradient { Offsets = at, Colors = much.Select(m => new Color(1, 1, 1, m)).ToArray() }
    };

    /// <summary>The cellar in layers, or the old one.</summary>
    private void Deepen(bool yes)
    {
        flat = !yes;
        deep!.Visible = yes;
        foreach (var o in old) o.Visible = !yes;
        foreach (var a in new[] { hunter, guard }) a.Material.SetShaderParameter("relief", yes ? 1.0f : 0.0f);
    }

    /// <summary>The guard with depth, or the painting on bones.</summary>
    private void Fill(bool yes)
    {
        ((GuardFigure)guard.Figure).Round = yes;
        guard.Material.SetShaderParameter("solid_has", yes ? 1.0f : 0.0f);
        guard.Material.SetShaderParameter("solid_ways", ((GuardFigure)guard.Figure).Solid.Normals);
    }

    private static void Shines(Node n)
    {
        if (n is CanvasItem c) c.VisibilityLayer = BouncedLight.Usual | BouncedLight.Shines;
        foreach (var child in n.GetChildren()) Shines(child);
    }

    /// <summary>Lit things light each other, or only the lamps shine. The old cellar never has it.</summary>
    private void Bounce(bool yes)
    {
        direct = !yes;
        bounce.Turn(yes && !flat);
        deep!.Bounce(bounce.Light, bounce.Way, bounce.On);
        foreach (var a in new[] { hunter, guard })
        {
            a.Material.SetShaderParameter("bounce", bounce.Light);
            a.Material.SetShaderParameter("bounce_way", bounce.Way);
            a.Material.SetShaderParameter("bounced", bounce.On ? 1.0f : 0.0f);
        }
    }

    private void Time(bool yes)
    {
        times = yes;
        hud.Times = "";
        told = 1;
        RenderingServer.ViewportSetMeasureRenderTime(GetViewport().GetViewportRid(), yes);
        bounce.Measure(yes);
    }

    /// <summary>Twice a second, or nobody could read it.</summary>
    private void Tell(double real)
    {
        if (!times || (told += real) < 0.5) return;
        told = 0;
        double picture = RenderingServer.ViewportGetMeasuredRenderTimeGpu(GetViewport().GetViewportRid());
        string light = !bounce.Possible ? "hier nicht möglich" : bounce.On ? $"{bounce.Cost:0.00} ms" : "aus";
        hud.Times = $"{Engine.GetFramesPerSecond():0} Bilder/s    Streulicht: {light}    übriges Bild: {picture:0.00} ms (Grafikkarte)";
    }

    /// <summary>The room that answers the fight, or the quiet one of before.</summary>
    private void Enliven(bool yes)
    {
        still = !yes;
        dust.Visible = yes;
        chains.Still = still;
        cellar.On = yes;
        if (still) flash = 0;
    }

    private void Room()
    {
        round = Gradient([0, 0.18f, 0.5f, 1], [1, 0.55f, 0.14f, 0]);
        wide = Gradient([0, 0.10f, 0.30f, 0.62f, 1], [1, 0.78f, 0.42f, 0.15f, 0]);
        root.AddChild(new CanvasModulate { Color = Night });
        var wall = new Sprite2D { Texture = PuppetArt.Smooth("res://Side2D/Lure/Rooms/cellar_wall.png"), Centered = false, Position = new Vector2(-50, 0), TextureFilter = TextureFilterEnum.LinearWithMipmaps };
        root.AddChild(wall);
        old.Add(wall);
        fire = Light(new Vector2(1410, 440), Fire, 6.0f, 1.0f);
        fireHalo = Halo(new Vector2(1410, 430), 190, Fire with { A = 0.28f });
        // a little night from the grating in the middle, so that the guard's iron shines there
        Light(new Vector2(940, 210), new Color(0.40f, 0.56f, 0.92f), 5.2f, 0.60f);
        Light(new Vector2(250, 380), new Color(0.92f, 0.52f, 0.24f), 3.4f, 0.42f);
        lamp = Light(Vector2.Zero, Lamplight, 6.4f, 1);
        spark = Light(Vector2.Zero, new Color(1.0f, 0.88f, 0.62f), 3.2f, 0);
        // mist above the floor: most of it behind the figures, a little in front of their feet. Both thin out downwards, so that no edge lies on the floor
        old.Add(Mist(new Rect2(-100, 440, 1950, 250), 0.26f, 0.62f, 0));
        Mist(new Rect2(-100, 545, 1950, 150), 0.17f, 0.50f, 8);
        Shadows();
    }

    private ColorRect Mist(Rect2 where, float much, float thickest, int z)
    {
        var m = new ShaderMaterial { Shader = GD.Load<Shader>("res://Side2D/Shaders/mist.gdshader") };
        m.SetShaderParameter("colour", new Color(0.40f, 0.36f, 0.54f, much));
        m.SetShaderParameter("speed", 0.02f);
        m.SetShaderParameter("offset", z * 1.7f);
        m.SetShaderParameter("thickest", thickest);
        var mist = new ColorRect { Position = where.Position, Size = where.Size, Material = m, MouseFilter = Control.MouseFilterEnum.Ignore, ZIndex = z };
        root.AddChild(mist);
        return mist;
    }

    /// <summary>Under each figure a wide shadow, and a small dark one under each foot, which gets lighter when the foot leaves the ground.</summary>
    private void Shadows()
    {
        for (int i = 0; i < shadows.Length; i++)
            root.AddChild(shadows[i] = new Sprite2D { Texture = round, Material = new CanvasItemMaterial { LightMode = CanvasItemMaterial.LightModeEnum.Unshaded } });
    }

    private void Shade(int first, Fighter f, float x, float part)
    {
        float near = Mathf.Lerp((float)f.FeetBefore.Near.X, (float)f.Feet.Near.X, part), far = Mathf.Lerp((float)f.FeetBefore.Far.X, (float)f.Feet.Far.X, part);
        One(0, (near + far) / 2 * 0.7f + x * 0.3f, (float)Math.Min(f.Feet.Near.Up, f.Feet.Far.Up) * 0.5f, 1.05f + 0.35f * Mathf.Abs(near - far), 0.22f, 0.80f);
        One(1, near + 0.06f * f.Side, (float)f.Feet.Near.Up, 0.42f, 0.095f, 1.0f);
        One(2, far + 0.06f * f.Side, (float)f.Feet.Far.Up, 0.38f, 0.085f, 0.9f);

        void One(int i, float at, float up, float wide, float high, float dark)
        {
            var s = shadows[first + i];
            float k = Mathf.Clamp(1 - up / 0.7f, 0.15f, 1);
            s.Position = new Vector2(at * PerMetre, Floor - 1);
            s.Scale = new Vector2(wide, high) * PerMetre * 2 / 512 * (1.4f - 0.4f * k);
            s.Modulate = new Color(0.02f, 0.012f, 0.035f, dark * k);
        }
    }

    private PointLight2D Light(Vector2 at, Color colour, float metres, float energy)
    {
        var l = new PointLight2D { Position = at, Texture = wide, Color = colour, Energy = energy, TextureScale = metres * 2 * PerMetre / 512 };
        root.AddChild(l);
        return l;
    }

    private Sprite2D Halo(Vector2 at, float radius, Color colour)
    {
        var s = new Sprite2D
        {
            Texture = round, Position = at, Scale = Vector2.One * radius / 256, Modulate = colour, ZIndex = 9,
            Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add, LightMode = CanvasItemMaterial.LightModeEnum.Unshaded }
        };
        root.AddChild(s);
        return s;
    }

    private Actor MakeActor(ClashFigure figure)
    {
        var m = new ShaderMaterial { Shader = GD.Load<Shader>("res://Side2D/Shaders/figure.gdshader") };
        // a quiet rim: a bright one looks like a cut-out on the painted wall
        m.SetShaderParameter("cold", new Color(0.32f, 0.35f, 0.52f));
        m.SetShaderParameter("warm", new Color(0.92f, 0.56f, 0.26f));
        m.SetShaderParameter("steel", figure is GuardFigure ? 0.72f : 0.34f);
        var g = new CanvasGroup { Material = m, FitMargin = 60, ClearMargin = 60, TextureFilter = TextureFilterEnum.LinearWithMipmaps };
        root.AddChild(g);
        g.AddChild(figure);
        if (figure is HunterFigure) halo = Halo(Vector2.Zero, 100, Lamplight);
        return new Actor { Group = g, Figure = figure, Material = m };
    }

    // ------------------------------------------------------------------ keys

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is InputEventMouseButton { Pressed: true } b && !paused)
        {
            // a press shorter than a step of the rules counts too
            if (b.ButtonIndex == MouseButton.Left) strike = true;
            if (b.ButtonIndex == MouseButton.Right) block = true;
        }
        if (e is not InputEventKey { Pressed: true, Echo: false } k) return;
        switch (k.PhysicalKeycode)
        {
            case Key.Space when !paused: dodge = true; break;
            case Key.E when !paused: heal = true; break;
            case Key.Q or Key.Tab when !paused: switchWeapon = true; break;
            case Key.Escape: hud.Paused = paused = !paused; cellar.Paused = paused; hud.QueueRedraw(); break;
            case Key.X when paused: GetTree().Quit(); break;
            case Key.T: Deepen(flat); Bounce(!direct); if (paused) Show(0); hud.Note(flat ? "Alter Keller" : "Neuer Keller", new Color(0.90f, 0.88f, 0.80f)); break;
            case Key.V: Enliven(still); hud.Note(still ? "Stiller Keller" : "Lebendiger Keller", new Color(0.90f, 0.88f, 0.80f)); break;
            case Key.L:
                Bounce(direct);
                hud.Note(!bounce.Possible ? "Streulicht geht mit dieser Grafik nicht" : flat ? "Streulicht gibt es nur im neuen Keller" : direct ? "Nur direktes Licht" : "Streulicht", new Color(0.90f, 0.88f, 0.80f));
                break;
            case Key.G:
                deep!.Inside(level);
                level = !level;
                hud.Note(flat ? "Tiefe in den Bildern gibt es nur im neuen Keller" : level ? "Flache Bilder" : "Tiefe in den Bildern", new Color(0.90f, 0.88f, 0.80f));
                break;
            case Key.F3: Time(!times); break;
            case Key.K: Fill(!((GuardFigure)guard.Figure).Round); hud.Note(((GuardFigure)guard.Figure).Round ? "Wächter mit Tiefe" : "Gemalter Wächter", new Color(0.90f, 0.88f, 0.80f)); break;
            case Key.H: hud.Bars = !hud.Bars; break;
            case Key.R: (practice, paused, hud.Paused, cellar.Paused) = (false, false, false, false); seed++; Restart(); break;
            case Key.Key0 or Key.Kp0: (practice, paused, hud.Paused, cellar.Paused) = (true, false, false, false); seed++; Restart(); break;
            case Key.F11:
                DisplayServer.WindowSetMode(DisplayServer.WindowGetMode() == DisplayServer.WindowMode.Fullscreen ? DisplayServer.WindowMode.Windowed : DisplayServer.WindowMode.Fullscreen);
                break;
        }
    }

    private ClashKeys Keys()
    {
        if (bot is not null) return bot.Next(fight);
        static bool Down(Key k) => Input.IsPhysicalKeyPressed(k);
        var keys = new ClashKeys((Down(Key.D) || Down(Key.Right) ? 1 : 0) - (Down(Key.A) || Down(Key.Left) ? 1 : 0),
            strike || Input.IsMouseButtonPressed(MouseButton.Left), block || Input.IsMouseButtonPressed(MouseButton.Right), dodge, heal, switchWeapon);
        strike = block = dodge = heal = switchWeapon = false;
        return keys;
    }

    // ------------------------------------------------------------------ time

    public override void _Process(double real)
    {
        Tell(real);
        // the light can be switched in the pause too
        if (paused) { Bounced(); return; }
        if (shot is null) { Pass((float)Math.Min(real, 0.1)); Bounced(); return; }
        // the last ones before a picture are drawn, because light goes on from what the picture before showed
        while (shotsAt.Count > 0 && ++frame < shotsAt.Peek() - 6) Pass(1 / 60f);
        Pass(1 / 60f);
        Bounced();
        TakeShot();
    }

    /// <summary>Once for every drawn picture.</summary>
    private void Bounced()
    {
        if (!bounce.On) return;
        float z = root.Scale.X;
        bounce.Shine(sparks.Shining().Select(d => (root.Position + d.At * z, Mathf.Max(d.Size * z, 5), d.Colour)));
        bounce.Pass(PerMetre * z);
    }

    private void Pass(float dt)
    {
        clock += dt;
        // a great moment is shown slowly
        slow = Mathf.Max(0, slow - dt);
        behind = Mathf.Min(behind + dt * (slow > 0 ? 0.30f : 1) * 60, 6);
        while (behind >= 1)
        {
            behind--;
            bool stood = fight.Frozen;
            fight.Pass(Keys());
            stands = stood || fight.Frozen;
            foreach (var e in fight.Events) React(e);
            if (fight.Frozen) continue;
            hunter.Figure.Swing((float)((fight.Hunter.X - fight.Hunter.BeforeX) * 60 * fight.Hunter.Side));
            guard.Figure.Swing((float)((fight.Guard.X - fight.Guard.BeforeX) * 60 * fight.Guard.Side));
        }
        Show(dt);
        hud.Pass(dt);
    }

    // ------------------------------------------------------------------ what happens

    private static Vector2 At(Vector2d p) => new((float)p.x * PerMetre, Floor - (float)p.y * PerMetre);

    private void Quake(float much, float way = 0)
    {
        // a hard enough shock reaches the chains
        chains.Push(much * 16 * (way != 0 ? way : 1));
        if (much >= 6 && clink <= 0)
        {
            cellar.Play("chain", -26 + much, 1.0f);
            clink = 0.5f;
        }
        shake = new Vector2(much, much * 0.6f);
        kick = new Vector2(way * much * 1.4f, 0);
    }

    /// <summary>The light of steel on steel, gone in a blink.</summary>
    private void Flash(Vector2 at, float much)
    {
        if (still || much < flash) return;
        (flashAt, flash) = (at, much);
    }

    /// <summary>Grit that a hard blow shakes out of the vault.</summary>
    private void Grit(float x, int count)
    {
        if (still) return;
        for (int i = 0; i < count; i++)
            sparks.Burst(new Vector2(x + dice.RandfRange(-320, 320), dice.RandfRange(20, 160)), new Vector2(0, 1), 3, 60, new Color(0.62f, 0.54f, 0.50f, 0.55f), 0.3f, 420, false, 0.9f, 1.6f);
    }

    private void React(in ClashEvent e)
    {
        var at = At(e.At);
        float way = fight.Hunter.Side;
        bool halberd = fight.Weapon == WeaponKind.Halberd;
        var hot = new Color(1.0f, 0.80f, 0.42f);
        switch (e.What)
        {
            case ClashHappened.WeaponSwitched:
                ((HunterFigure)hunter.Figure).SetWeapon(fight.Weapon);
                blades.Clear();
                sounds.Play("latch", -5, 1.15f);
                sounds.Play("steel", -11, halberd ? 0.88f : 1.32f);
                sparks.Wave(at, 44, new Color(1.0f, 0.84f, 0.46f, 0.65f), 0.18f);
                break;
            case ClashHappened.FlameStolen:
                lampPower = Mathf.Min(lampPower, 0.42f);
                sparks.Burst(at, new Vector2(way, -0.4f), 16, 260, new Color(1.0f, 0.62f, 0.18f), 0.7f, -40, false, 0.55f, 3.0f);
                break;
            case ClashHappened.FlameReclaimed:
            {
                var glassPos = hunter.On(((HunterFigure)hunter.Figure).Glass);
                var toLamp = (glassPos - at).Normalized();
                lampPower = Mathf.Max(lampPower, 1.65f);
                sounds.Play("glass", -6, 1.22f);
                sounds.Play("bell", -16, 1.65f);
                sparks.Burst(at, toLamp, 18, 420, new Color(1.0f, 0.76f, 0.30f), 0.45f, -60, false, 0.42f, 3.2f);
                sparks.Wave(glassPos, 48, new Color(1.0f, 0.82f, 0.40f, 0.85f), 0.22f);
                break;
            }
            case ClashHappened.Swing: sounds.Play("swish", -9, (e.Much >= 3 ? 1.25f : 1.05f) * (halberd ? 0.78f : 1.0f)); break;
            case ClashHappened.HeavySwing: sounds.Play("swish", -4, 0.72f * (halberd ? 0.84f : 1.0f)); if (e.ByHunter) sounds.Play("cloth", -8, 0.8f); break;
            case ClashHappened.Charged:
                sounds.Play("glass", -12, 1.6f);
                sparks.Wave(at, 34, new Color(1, 0.92f, 0.7f, 0.9f), 0.2f);
                break;
            case ClashHappened.Dodged:
                sounds.Play("cloth", -5, 1.15f);
                hunter.Figure.KickCloth(-way * 320);
                sparks.Burst(at, new Vector2(-way, -0.4f), 9, 120, new Color(0.5f, 0.46f, 0.55f, 0.4f), 0.8f, 60, false, 0.5f, 5);
                break;
            case ClashHappened.Riposte:
                sounds.Play("swish", -3, 1.38f * (halberd ? 0.82f : 1.0f));
                hunter.Figure.KickCloth(way * 260);
                sparks.Wave(at, 46, new Color(1, 0.92f, 0.66f, 0.72f), 0.16f);
                break;
            case ClashHappened.Hit or ClashHappened.HeavyHit:
            {
                bool heavy = e.What == ClashHappened.HeavyHit;
                var hitTint = halberd ? new Color(1.0f, 0.82f, 0.44f) : new Color(0.72f, 0.88f, 1.0f);
                sounds.Play(heavy ? "plate" : "clank", heavy ? 0 : -5, (heavy ? 0.8f : 1.05f) * (halberd ? 0.82f : 1.0f));
                sounds.Play("thump", heavy ? -2 : -7, halberd ? 0.88f : 1.0f);
                sparks.Burst(at, new Vector2(way, -0.3f), heavy ? 26 : 13, heavy ? 620 : 430, hitTint, 0.7f);
                guard.Flash = heavy ? 0.9f : 0.55f;
                if (heavy) guard.Figure.KickCloth(-way * 360);
                Flash(at, heavy ? 0.6f : 0.22f);
                dust.Push(at, new Vector2(way, -0.3f), heavy ? 320 : 170, 200);
                if (heavy) cellar.Play("boom", -5);
                Quake(heavy ? 8 : 3, way);
                punch = Mathf.Max(punch, heavy ? 0.05f : 0.015f);
                break;
            }
            case ClashHappened.Clash:
                sounds.Play("steel", -7, 0.85f);
                Flash(at, 0.4f);
                dust.Push(at, new Vector2(-way, -0.5f), 160, 180);
                sparks.Burst(at, new Vector2(-way, -0.6f), 9, 360, hot, 1.0f);
                Quake(2, -way);
                break;
            case ClashHappened.Parried:
            {
                int chain = Math.Clamp((int)e.Much, 1, 5);
                float lift = 0.09f * (chain - 1);
                sounds.Play("steel", 0, 1.18f + lift);
                sounds.Play("bell", -17 + chain, 2.0f + lift * 1.4f);
                sparks.Burst(at, new Vector2(way, -0.7f), 32 + chain * 6, 740 + chain * 45, new Color(1, 0.86f, 0.5f), 1.3f, life: 0.5f, size: 2.3f);
                sparks.Wave(at, 74 + chain * 12, new Color(1, 0.90f, 0.62f, 0.92f), 0.24f);
                sparks.Dot(at, 26 + chain * 4, new Color(1, 0.97f, 0.85f));
                hunter.Figure.KickCloth(-way * 280);
                guard.Figure.KickCloth(way * 260);
                if (!still)
                {
                    // glowing chips that fall and hop on the stones
                    sparks.Burst(at, new Vector2(way, -0.9f), 18 + chain * 3, 480, new Color(1.0f, 0.62f, 0.24f), 1.1f, 1300, true, 0.85f, 1.8f);
                    cellar.Play("ring", -9 + Math.Min(3, chain - 1), 1.0f + lift);
                }
                Flash(at, Mathf.Min(1.25f, 0.95f + 0.08f * chain));
                dust.Push(at, new Vector2(way, -0.4f), 420 + chain * 40, 260);
                Quake(still ? 6 : 7 + chain * 0.6f, way);
                punch = 0.055f + 0.01f * chain;
                if (practice) hud.Note(chain > 1 ? $"Pariert! ({chain}×)" : "Pariert!", new Color(1, 0.86f, 0.5f));
                break;
            }
            case ClashHappened.Deflected:
                sounds.Play("steel", 1, 1.32f);
                sounds.Play("plate", -1, 0.92f);
                sparks.Burst(at, new Vector2(way, -0.55f), 42, 820, new Color(1, 0.92f, 0.62f), 1.25f, life: 0.55f, size: 2.5f);
                sparks.Wave(at, 110, new Color(1, 0.94f, 0.72f, 0.95f), 0.28f);
                sparks.Dot(at, 32, new Color(1, 0.98f, 0.88f));
                hunter.Figure.KickCloth(-way * 460);
                guard.Figure.KickCloth(way * 420);
                if (!still) cellar.Play("ring", -6, 1.28f);
                Flash(at, 1.15f);
                dust.Push(at, new Vector2(way, -0.35f), 500, 300);
                Quake(10, way);
                (slow, punch) = (0.22f, 0.09f);
                if (practice) hud.Note("Abgelenkt!", new Color(1, 0.92f, 0.68f));
                break;
            case ClashHappened.Slammed:
            {
                bool boiler = e.Much < 0;
                if (boiler)
                {
                    cellar.Play("boiler", -2, 0.95f);
                    sparks.Burst(at, new Vector2(-way, -0.4f), 26, 520, new Color(1.0f, 0.64f, 0.28f), 1.0f, 950, true, 0.65f, 2.2f);
                }
                else
                {
                    sounds.Play("rock", 0, 0.68f);
                    cellar.Play("boom", -2, 0.72f);
                    Grit(at.X, 16);
                }
                guard.Flash = 0.85f;
                guard.Figure.KickCloth(-way * 420);
                dust.Push(at, new Vector2(-way, -0.3f), 540, 340);
                Quake(13, way);
                (slow, punch) = (Mathf.Max(slow, 0.30f), Mathf.Max(punch, 0.12f));
                break;
            }
            case ClashHappened.PropShattered:
                props.UpdateProps(fight.Props);
                cellar.Play("wood", -4, 0.98f);
                sparks.Burst(at, new Vector2(way, -0.8f), 18, 360, new Color(0.46f, 0.30f, 0.18f, 0.88f), 1.25f, 1100, true, 0.68f, 3.0f);
                sparks.Burst(at, new Vector2(0, -0.5f), 10, 150, new Color(0.56f, 0.48f, 0.44f, 0.42f), 1.5f, 90, false, 0.75f, 6.5f);
                dust.Push(at, new Vector2(way * 0.4f, -0.6f), 260, 180);
                Quake(4, way);
                break;
            case ClashHappened.Held:
                sounds.Play("steel", -3, 0.68f);
                sounds.Play("thump", -8, 0.8f);
                Flash(at, 0.35f);
                dust.Push(at, new Vector2(-way, -0.3f), 200, 200);
                sparks.Burst(at, new Vector2(-way, -0.5f), 11, 330, hot, 0.9f);
                Quake(5, -way);
                if (practice) hud.Note("Gehalten. Für eine Parade später drücken.", new Color(0.90f, 0.88f, 0.80f));
                break;
            case ClashHappened.Hurt or ClashHappened.Rammed or ClashHappened.Lost:
                sounds.Play("thump", 1, 0.75f);
                sounds.Play("cloth", -3, 0.8f);
                if (e.What == ClashHappened.Rammed) sounds.Play("plate", -2, 0.7f);
                sparks.Burst(at, new Vector2(-way, -0.3f), 22, 520, Lamplight, 0.8f);
                hunter.Flash = 0.8f;
                dust.Push(at, new Vector2(-way, -0.2f), 300, 230);
                cellar.Play("boom", -6, e.What == ClashHappened.Rammed ? 0.8f : 1.1f);
                if (e.What == ClashHappened.Rammed) Grit(at.X, 10);
                lampPower = 0.35f;
                Quake(10, -way);
                if (e.What == ClashHappened.Lost) { slow = 0.7f; sounds.Play("glass", 0, 0.8f); }
                break;
            case ClashHappened.HunterBroke:
                sounds.Play("steel", 1, 0.5f);
                sounds.Play("plate", -2, 0.8f);
                sparks.Burst(at, Vector2.Zero, 30, 520, hot);
                Quake(12, -way);
                slow = 0.25f;
                break;
            case ClashHappened.Broke:
                sounds.Play("plate", 2, 0.62f);
                sounds.Play("steel", 0, 0.7f);
                sparks.Burst(at, Vector2.Zero, 44, 700, new Color(0.85f, 0.94f, 1), life: 0.6f, size: 2.3f);
                sparks.Wave(At(fight.Guard.Body.Chest), 130, new Color(0.75f, 0.88f, 1, 0.4f), 0.35f);
                guard.Flash = 1;
                Flash(at, 1.1f);
                dust.Push(at, Vector2.Zero, 520, 340);
                cellar.Play("ring", -8, 0.66f);
                cellar.Play("boom", -3, 0.85f);
                Grit(at.X, 12);
                Quake(12, way);
                (slow, punch) = (0.45f, 0.12f);
                break;
            case ClashHappened.Finished:
                sounds.Play("plate", 3, 0.5f);
                sounds.Play("thump", 3, 0.6f);
                sparks.Burst(at + new Vector2(way * 30, 0), new Vector2(way, -0.1f), 50, 900, new Color(0.80f, 0.92f, 1), 0.45f, life: 0.7f, size: 2.4f);
                guard.Flash = 1;
                Flash(at, 0.9f);
                dust.Push(at, new Vector2(way, -0.2f), 600, 380);
                cellar.Play("boom", -1, 0.7f);
                Grit(at.X, 14);
                Quake(14, way);
                (slow, punch) = (0.5f, 0.20f);
                break;
            case ClashHappened.Won:
                sounds.Play("bell", -2, 0.55f);
                (slow, punch) = (0.9f, 0.18f);
                break;
            case ClashHappened.Healed:
                sounds.Play("glass", -6, 0.7f);
                lampPower = 2.3f;
                sparks.Burst(at, new Vector2(0, -1), 18, 130, new Color(1, 0.72f, 0.34f, 0.9f), 1.0f, -120, false, 0.9f, 3);
                break;
            case ClashHappened.Landed:
                sounds.Play("rock", -1, 0.7f);
                cellar.Play("boom", -2, 0.75f);
                dust.Push(at, new Vector2(0, -1), 380, 320);
                Grit(at.X, 12);
                sounds.Play("plate", -5, 0.8f);
                sparks.Burst(at, new Vector2(0, -1), 22, 260, new Color(0.5f, 0.45f, 0.5f, 0.5f), 1.3f, 300, false, 0.6f, 6);
                Quake(9);
                break;
            case ClashHappened.Learned:
            {
                var habit = (Custom)Math.Clamp((int)e.Much, 0, 4);
                switch (habit)
                {
                    case Custom.Parries:
                        eyes = 2.3f;
                        cellar.Play("scrape", -9, 1.12f);
                        sparks.Burst(guard.On(guard.Figure.Hand), new Vector2(-way, -0.5f), 8, 220, new Color(0.92f, 0.96f, 1.0f), 0.7f, 400, true, 0.28f, 1.8f);
                        break;
                    case Custom.GoesThrough:
                        eyes = 2.6f;
                        sounds.Play("clank", -7, 0.75f);
                        dust.Push(guard.Group.Position, new Vector2(0, -0.8f), 220, 140);
                        sparks.Burst(guard.Group.Position, new Vector2(0, -0.4f), 8, 120, new Color(0.55f, 0.48f, 0.52f, 0.38f), 1.2f, 60, false, 0.55f, 4.2f);
                        break;
                    case Custom.Guards:
                        eyes = 3.3f;
                        sounds.Play("plate", -6, 0.65f);
                        sparks.Dot(guard.On(((GuardFigure)guard.Figure).Eyes), 22, Cold with { A = 0.45f });
                        break;
                    case Custom.GoesBack:
                        eyes = 2.1f;
                        cellar.Play("chain", -14, 0.85f);
                        dust.Push(guard.Group.Position, new Vector2(-way, -0.3f), 180, 130);
                        break;
                    default:
                        eyes = 2.2f;
                        sounds.Play("latch", -7, 0.7f);
                        sparks.Burst(guard.On(guard.Figure.Tip), Vector2.Zero, 6, 180, Cold, 1.5f, 200, true, 0.24f, 1.6f);
                        break;
                }
                break;
            }
            case ClashHappened.Angry:
                eyes = 3;
                sounds.Play("bell", -9, 0.42f);
                sparks.Wave(at, 190, new Color(0.60f, 0.80f, 1, 0.7f), 0.5f);
                Quake(7);
                break;
            case ClashHappened.Slipped: sounds.Play("cloth", -10, 1.5f); break;
        }
    }

    // ------------------------------------------------------------------ picture

    private void Show(float dt)
    {
        var (h, g) = (fight.Hunter, fight.Guard);
        // while a blow stops both, the last step is over: drawn again from its start, they would tremble
        float part = stands ? 1 : behind;
        float hx = (float)(h.BeforeX + (h.X - h.BeforeX) * part), gx = (float)(g.BeforeX + (g.X - g.BeforeX) * part), apart = Mathf.Abs(hx - gx);

        // the picture stays between both, nearer to the hunter, and comes closer when they do
        float goal = Mathf.Lerp(hx, gx, 0.42f), near = Mathf.Lerp(1.98f, 1.46f, Mathf.Clamp((apart - 1.6f) / 3.8f, 0, 1));
        punch = Mathf.MoveToward(punch, 0, dt * 0.16f);
        zoom = Mathf.Lerp(zoom, near, 1 - Mathf.Exp(-2.4f * dt));
        camera = Mathf.Lerp(camera, goal, 1 - Mathf.Exp(-5 * dt));
        float z = zoom * (1 + punch), half = SideStage.Screen.X / 2 / z / PerMetre;
        float x = Mathf.Clamp(camera, half - 0.42f, 16.55f - half);
        shake *= Mathf.Exp(-13 * dt);
        kick *= Mathf.Exp(-10 * dt);
        var wobble = new Vector2(dice.RandfRange(-1, 1) * shake.X, dice.RandfRange(-1, 1) * shake.Y) + kick;
        root.Scale = Vector2.One * z;
        root.Position = new Vector2(SideStage.Screen.X / 2 - x * PerMetre * z, 604 - Floor * z) + wobble;
        front.Position = new Vector2(SideStage.Screen.X / 2 - x * PerMetre * z * 1.25f + 60, 0) + wobble * 1.3f;

        sparks.NoDots();
        lampPower = Mathf.Lerp(lampPower, fight.Lost ? 0 : h.Act == Act.Heal ? 1.7f : (float)fight.LanternGlow, 1 - Mathf.Exp(-(fight.Lost ? 1.6f : 3.5f) * dt));
        float flicker = 1 + 0.04f * Mathf.Sin(clock * 9) + 0.03f * Mathf.Sin(clock * 23), burn = 1 + 0.10f * Mathf.Sin(clock * 7.3f) + 0.07f * Mathf.Sin(clock * 17.1f);
        fire.Energy = 1.0f * burn;
        fireHalo.Modulate = Fire with { A = 0.26f * burn };
        if (flat) (fire.Position, fireHalo.Position) = (new Vector2(1410, 440), new Vector2(1410, 430));
        else fire.Position = fireHalo.Position = (deep!.Fire - root.Position) / z;

        Place(hunter, h, hx, part, dt);
        Place(guard, g, gx, part, dt);
        Shade(0, h, hx, part);
        Shade(3, g, gx, part);
        var glass = hunter.On(((HunterFigure)hunter.Figure).Glass);
        (lamp.Position, lamp.Energy) = (glass, 0.95f * lampPower * flicker);
        flash *= Mathf.Exp(-13 * dt);
        clink -= dt;
        (spark.Position, spark.Energy) = (flashAt, 0.9f * flash);
        if (!flat) deep!.Look(x, z, wobble, glass, 0.95f * lampPower * flicker, burn, flashAt, flash);
        float slowed = dt * (slow > 0 ? 0.35f : fight.Frozen ? 0.25f : 1);
        if (!still)
        {
            // whoever moves quickly stirs the air
            foreach (var (a, f) in new[] { (hunter, h), (guard, g) })
            {
                float speed = (float)(f.X - f.BeforeX) * 60;
                if (Mathf.Abs(speed) > 0.5f && !fight.Frozen) dust.Push(a.Group.Position + new Vector2(0, -80), new Vector2(speed, 0), 26 * slowed, 110);
                dust.Push(a.On(a.Figure.Tip), Vector2.Zero, f.Blow is not null && !fight.Frozen ? 900 * slowed : 0, 70);
            }
            dust.Pass(slowed, glass, Mathf.Min(1.5f, lampPower) * flicker, fire.Position, burn, flashAt, flash);
            cellar.Pass(dt, Mathf.Clamp(1 - (fire.Position.X - hunter.Group.Position.X) / 900, 0, 1));
        }
        chains.Pass(slowed);
        // for the relief on the figures: where the lights are in the picture
        foreach (var a in new[] { hunter, guard })
        {
            a.Material.SetShaderParameter("lamp_at", root.Position + glass * z);
            a.Material.SetShaderParameter("fire_at", root.Position + fire.Position * z);
            a.Material.SetShaderParameter("lamp_much", lampPower * flicker);
            a.Material.SetShaderParameter("near", z);
        }
        (halo.Position, halo.Modulate) = (glass, Lamplight with { A = Mathf.Min(0.9f, 0.46f * lampPower * flicker) });
        if (lampPower > 0.05f)
        {
            sparks.Dot(glass, 8, new Color(1, 0.72f, 0.30f, 0.55f * Mathf.Min(1, lampPower)));
            sparks.Dot(glass, 4.5f, new Color(1, 0.95f, 0.75f, Mathf.Min(1, lampPower)));
        }

        // stolen flame pulses on the guard's chest so the player reads the rally window without another bar
        if (fight.RallyPool > 0.1)
        {
            float pulse = 0.75f + 0.25f * Mathf.Sin(clock * 14f);
            float fade = Mathf.Clamp((float)(fight.RallyTimer / ClashFight.RallyDuration), 0.2f, 1.0f);
            var stolenAt = guard.Group.Position + new Vector2(guard.Turned * 10, -118);
            sparks.Dot(stolenAt, 14 * pulse * fade + 6, new Color(1.0f, 0.58f, 0.16f, 0.65f * fade));
            sparks.Dot(stolenAt, 5.5f * pulse, new Color(1.0f, 0.92f, 0.62f, 0.95f * fade));
        }

        // the eyes of the guard say how he is: brighter when he has learned something, bright before the blow that no guard holds
        bool ram = g.Blow is { Rams: true } && g.Time < g.Clip.Active.To;
        eyes = Mathf.Lerp(eyes, g.Act == Act.Fall ? 0 : ram ? 3.4f : g.Act is Act.Broken or Act.Tired ? 0.25f : fight.Angry ? 1.3f : 0.7f, 1 - Mathf.Exp(-(ram ? 16 : 3) * dt));
        var eye = guard.On(((GuardFigure)guard.Figure).Eyes);
        if (eyes > 0.05f)
        {
            sparks.Dot(eye, 3 + 7 * Mathf.Min(1, eyes * 0.3f), Cold with { A = 0.16f * Mathf.Min(eyes, 3) });
            sparks.Dot(eye, 1.9f, new Color(0.85f, 0.96f, 1, Mathf.Min(1, eyes)));
            if (ram) sparks.Dot(eye, 20, Cold with { A = 0.22f });
        }

        var hunterTrail = fight.Weapon == WeaponKind.Halberd
            ? new Color(1.0f, 0.76f, 0.34f, h.Blow is { Heavy: true } ? 0.95f : 0.75f)
            : new Color(1.0f, 0.90f, 0.70f, h.Blow is { Heavy: true } ? 0.95f : 0.7f);
        Trail(hunter, h, 1, hunterTrail);
        Trail(guard, g, 2, new Color(0.66f, 0.82f, 1.0f, 0.85f));
        Steps(hunter, h, -17, 1.1f);
        Steps(guard, g, -9, 0.7f);
        sparks.Pass(slowed);
    }

    private readonly Dictionary<int, (Vector2 Hand, Vector2 Tip)> blades = new();

    private void Trail(Actor a, Fighter f, int owner, Color colour)
    {
        var (hand, tip) = (a.On(a.Figure.Hand), a.On(a.Figure.Tip));
        if (f.Blow is { Rams: false } b && f.Time > b.Clip.Active.From - 0.05 && f.Time < b.Clip.Active.To + 0.04 && blades.TryGetValue(owner, out var last) && !fight.Frozen)
            for (int i = 1; i <= 6; i++)
            {
                float k = i / 6f;
                var from = last.Hand.Lerp(hand, k);
                var way = (last.Tip - last.Hand).Lerp(tip - hand, k);
                float goal = Mathf.Lerp((last.Tip - last.Hand).Length(), (tip - hand).Length(), k), l = way.Length();
                if (l > 0.3f * goal && l > 0.01f) way *= goal / l;
                sparks.Blade(owner, from + way * 0.40f, from + way, colour);
            }
        blades[owner] = (hand, tip);
    }

    private void Steps(Actor a, Fighter f, float db, float pitch)
    {
        if (f.Feet.Falls == a.Falls) return;
        a.Falls = f.Feet.Falls;
        sounds.Play("step", db, pitch);
        if (!still)
        {
            var under = new Vector2(a.Group.Position.X, Floor - 3);
            sparks.Burst(under, new Vector2(0, -1), 4, 46, new Color(0.56f, 0.48f, 0.48f, 0.26f), 1.4f, 40, false, 0.5f, 3.5f);
            dust.Push(under, new Vector2(0, -0.6f), 60, 90);
        }
        if (a == guard) sounds.Play("clank", -24, 0.8f);
    }

    private void Place(Actor a, Fighter f, float x, float part, float dt)
    {
        float beforeTurn = a.Turned;
        a.Turned = Mathf.MoveToward(a.Turned, f.Side, dt * 28);
        if (Mathf.Sign(beforeTurn) != Mathf.Sign(a.Turned) && Mathf.Abs(a.Turned) > 0.01f)
            a.Figure.KickCloth(-f.Side * 240);
        float k = PerMetre / a.Figure.PerMetre, turn = Mathf.Abs(a.Turned) < 0.62f ? 0.62f * f.Side : a.Turned;
        a.Figure.Show(f, part);
        a.Figure.Scale = new Vector2(k * turn, k);
        a.Group.Position = new Vector2(x * PerMetre, Floor);
        if (a.Figure is GuardFigure filled)
        {
            // where his picture of the ways lies; a negative width says that he looks to the left
            var picture = filled.Solid.Picture;
            var from_ = root.Position + (a.Group.Position + picture.Position * a.Figure.Scale) * root.Scale;
            var wide = picture.Size * a.Figure.Scale * root.Scale;
            a.Material.SetShaderParameter("solid_field", new Vector4(from_.X, from_.Y, wide.X, wide.Y));
        }
        a.Flash = Mathf.MoveToward(a.Flash, 0, dt * 5);
        if (a == guard && fight.Won && f.Time > 1.3) a.Gone = Mathf.MoveToward(a.Gone, 1, dt * 0.42f);

        // what falls on the figure: the night, the lantern, the fire
        var at = a.Group.Position + new Vector2(0, -110);
        float lantern = a == hunter ? 0.42f : 0.55f * Fade(lamp.Position, 5.2f), fires = 0.8f * Fade(fire.Position, 5.5f);
        lantern *= Mathf.Min(1.6f, lampPower);
        var sum = (a == hunter ? new Color(0.64f, 0.62f, 0.76f) : new Color(0.62f, 0.65f, 0.82f)) + Lamplight * lantern * 0.50f + Fire * fires * 0.30f;
        a.Figure.Modulate = new Color(Mathf.Min(sum.R, 1.2f), Mathf.Min(sum.G, 1.12f), Mathf.Min(sum.B, 1.06f));
        var from = a == hunter ? lamp.Position : fires > lantern ? fire.Position : lamp.Position;
        a.Material.SetShaderParameter("warm_from", (from - at).Normalized());
        a.Material.SetShaderParameter("warm_much", 0.08f + 0.30f * Mathf.Max(lantern, fires));
        a.Material.SetShaderParameter("flash", a.Flash * 0.5f);
        a.Material.SetShaderParameter("gone", a.Gone);

        float Fade(Vector2 light, float metres) => Mathf.Pow(Mathf.Clamp(1 - light.DistanceTo(at) / (metres * PerMetre), 0, 1), 1.4f);
    }

    // ------------------------------------------------------------------ checks

    /// <summary>One movement in ten pictures beside each other, to look at it.</summary>
    private void ShowMoves(string what)
    {
        SetProcess(false);
        var parts = what.Split(':');
        bool his = parts[0] == "guard";
        var type = his ? typeof(GuardMoves) : typeof(HunterMoves);
        double pace = parts[1] switch { "walk" => his ? 2.2 : 3.1, "away" => -1.8, _ => 0 };
        object value = type.GetField(pace != 0 ? "Stand" : parts[1], System.Reflection.BindingFlags.IgnoreCase | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)!.GetValue(null)!;
        var (clip, blow) = value is Blow b ? (b.Clip, b) : ((Clip)value, null);
        double from = parts.Length > 2 ? double.Parse(parts[2], CultureInfo.InvariantCulture) : 0, to = parts.Length > 3 ? double.Parse(parts[3], CultureInfo.InvariantCulture) : clip.Length;
        foreach (var a in new[] { hunter, guard }) a.Group.Visible = false;
        halo.Visible = false;
        deep!.Visible = false;
        hud.Visible = false;
        (lamp.Visible, fire.Visible, fireHalo.Visible, front.Visible) = (false, false, false, false);
        root.AddChild(new ColorRect { Position = new Vector2(-900, -900), Size = new Vector2(3600, 2600), Color = Colors.White });
        root.Scale = Vector2.One * 0.62f;
        root.Position = Vector2.Zero;
        const int count = 14;
        for (int i = 0; i < count; i++)
        {
            var f = new Fighter(his ? Build.Guard : Build.Hunter, his ? GuardMoves.Stand : HunterMoves.Stand, 0, 1, 1);
            for (int s = 0; s < 40; s++) { f.Speed = pace; f.Pass(-99, 99); }
            double start = f.X, t = from + (to - from) * i / (count - 1);
            f.Begin(Act.Strike, clip, blow);
            var a = MakeActor(his ? new GuardFigure() : new HunterFigure());
            a.Figure.Show(f, 1);
            for (int s = 0; s < 20; s++) a.Figure.Swing(0);
            for (int s = 0; s * Fighter.Dt < t; s++)
            {
                double before = f.X;
                f.Speed = pace;
                f.Pass(-99, 99);
                a.Figure.Show(f, 1);
                a.Figure.Swing((float)((f.X - before) * 60));
            }
            a.Figure.Show(f, 1);
            float k = PerMetre / a.Figure.PerMetre * 1.5f;
            a.Figure.Scale = Vector2.One * k;
            a.Group.Position = new Vector2(150 + i % 7 * 290 + (pace != 0 ? 0 : (float)(f.X - start) * PerMetre * 0.5f), i < 7 ? 480 : 1060);
        }
        SetProcess(false);
        Later();
        async void Later()
        {
            for (int i = 0; i < 3; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            GetViewport().GetTexture().GetImage().SavePng(shot ?? "moves.png");
            GetTree().Quit();
        }
    }

    /// <summary>Without a window: whole fights of a practice player.</summary>
    private void SmokeTest(string path)
    {
        SetProcess(false);
        int won = 0, over = 0;
        for (uint i = 1; i <= 3; i++)
        {
            seed = i;
            bot = new ClashBot(ClashHabit.Good, i);
            Restart();
            for (int s = 0; s < 60 * 150 && !fight.Over; s++) Pass(1 / 60f);
            for (int s = 0; s < 240; s++) Pass(1 / 60f);
            over += fight.Over ? 1 : 0;
            won += fight.Won ? 1 : 0;
        }
        string line = $"SMOKE_{(over == 3 ? "OK" : "FAIL")} clash fights={over} won={won}";
        GD.Print(line);
        System.IO.File.WriteAllText(path, line + "\n");
        GetTree().Quit(over == 3 ? 0 : 1);
    }

    private async void TakeShot()
    {
        if (shot is null || shotsAt.Count == 0 || frame < shotsAt.Peek()) return;
        shotsAt.Dequeue();
        bool end = shotsAt.Count == 0;
        SetProcess(false);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        string path = end && shotCount == 0 ? shot : shot.Replace(".png", $"-{shotCount:00}.png");
        shotCount++;
        GetViewport().GetTexture().GetImage().SavePng(path);
        SetProcess(true);
        if (end) GetTree().Quit();
    }
}
