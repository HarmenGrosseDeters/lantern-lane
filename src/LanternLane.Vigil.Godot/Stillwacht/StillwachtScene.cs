using System.Globalization;
using Godot;
using LanternLane.Vigil.Core.Stillwacht;
using LanternLane.Vigil.Godot.Side2D;

namespace LanternLane.Vigil.Godot.Stillwacht;

/// <summary>
/// Standalone 2D Godot entry scene for Stillwacht (Stillwacht.bat / --stillwacht).
/// Wires <see cref="StillwachtEngine"/>, <see cref="StillwachtArt"/> (28 bespoke painted 2D assets: 10 stages, 6 heroes, 8 enemies, 4 props),
/// <see cref="StillwachtStage"/>, <see cref="StillwachtArena"/>, <see cref="StillwachtHud"/>,
/// <see cref="SideSparks"/>, and <see cref="SideSounds"/>.
/// CLI flags: --stillwacht --seed=N --demo --screen=select|map|combat --at=N --shot=file.png --smoke=file.txt
/// </summary>
public sealed partial class StillwachtScene : Node2D
{
    private StillwachtEngine engine = null!;
    private StillwachtArt art = null!;
    private StillwachtStage stage = null!;
    private StillwachtArena arena = null!;
    private StillwachtHud hud = null!;
    private SideSparks sparks = null!;
    private SideSounds sounds = null!;

    private uint seed = 7;
    private bool seeded;
    private bool demo;
    private string? startScreen;
    private string? shotPath;
    private int shotAtFrame = 28;
    private int frameCount;
    private float demoTimer;
    private float shakeMag;
    private int audioLevel = 2; // 2=An (-6 dB), 1=Leise (-16 dB), 0=Aus
    private readonly Random shakeRng = new(19);

    public override void _Ready()
    {
        string? smokePath = null;
        foreach (string arg in OS.GetCmdlineUserArgs())
        {
            if (arg.StartsWith("--seed=", StringComparison.Ordinal) && uint.TryParse(arg[7..], out uint s)) { seed = s; seeded = true; }
            else if (arg == "--demo") demo = true;
            else if (arg.StartsWith("--screen=", StringComparison.Ordinal)) startScreen = arg[9..].Trim().ToLowerInvariant();
            else if (arg.StartsWith("--shot=", StringComparison.Ordinal)) shotPath = arg[7..].Trim();
            else if (arg.StartsWith("--at=", StringComparison.Ordinal) && int.TryParse(arg[5..], out int at)) shotAtFrame = Math.Max(4, at);
            else if (arg.StartsWith("--smoke=", StringComparison.Ordinal)) smokePath = arg[8..].Trim();
        }

        if (!seeded) seed = (uint)(Time.GetTicksUsec() % 1000003 + 1);
        if (smokePath is not null)
        {
            RunHeadlessSmoke(smokePath);
            return;
        }

        engine = new StillwachtEngine(seed);
        engine.InitSelect(seed);

        art = new StillwachtArt();
        art.LoadAll();

        AddChild(new WorldEnvironment
        {
            Environment = new global::Godot.Environment
            {
                BackgroundMode = global::Godot.Environment.BGMode.Canvas,
                GlowEnabled = true,
                GlowIntensity = 0.28f,
                GlowStrength = 0.92f,
                GlowBloom = 0.0f,
                GlowHdrThreshold = 0.95f,
                GlowBlendMode = global::Godot.Environment.GlowBlendModeEnum.Additive,
                TonemapMode = global::Godot.Environment.ToneMapper.Linear
            }
        });

        stage = new StillwachtStage { Art = art };
        AddChild(stage);

        sparks = new SideSparks();
        stage.World.AddChild(sparks);

        arena = new StillwachtArena { Engine = engine, Art = art, Sparks = sparks };
        stage.World.AddChild(arena);

        var uiLayer = new CanvasLayer { Layer = 10 };
        AddChild(uiLayer);
        hud = new StillwachtHud
        {
            Engine = engine,
            Art = art,
            Arena = arena,
            AudioLevel = audioLevel,
            OnToggleAudio = CycleAudioLevel,
            OnRequestRestart = () => { arena.ResetCombatVisuals(); engine.InitSelect((uint)(Time.GetTicksUsec() % 1000003 + 1)); hud.QueueRedraw(); },
            OnRequestQuit = () => GetTree().Quit(),
            OnStateMutated = FlushEngineVisuals
        };
        uiLayer.AddChild(hud);

        sounds = new SideSounds();
        AddChild(sounds);

        if (demo || startScreen == "combat")
        {
            engine.StartRun(seed, ["bellringer", "ashwitch", "nightblade"]);
            var firstNode = engine.GetReachableIds().FirstOrDefault();
            if (firstNode is not null) engine.EnterNode(firstNode);
            if (demo && engine.State.Combat is not null)
                StillwachtBot.TrySingleCombatAction(engine, StillwachtBotStrategy.Mixed);
            FlushEngineVisuals();
        }
        else if (startScreen == "map")
        {
            engine.StartRun(seed, ["bellringer", "ashwitch", "nightblade"]);
            FlushEngineVisuals();
        }
    }

    private void CycleAudioLevel()
    {
        audioLevel = (audioLevel + 2) % 3; // 2 -> 1 -> 0 -> 2
        hud.AudioLevel = audioLevel;
        if (audioLevel > 0) sounds.Play("latch", CurrentSoundDb());
    }

    private float CurrentSoundDb() => audioLevel switch { 2 => -6f, 1 => -16f, _ => -80f };

    private void RunHeadlessSmoke(string path)
    {
        SetProcess(false);
        var mixed = StillwachtBot.RunFullSimulation(StillwachtBotStrategy.Mixed, ["bellringer", "ashwitch", "nightblade"], seed);
        var loud = StillwachtBot.RunFullSimulation(StillwachtBotStrategy.Loud, ["bellringer", "ashwitch", "gunner"], seed);
        string summary = string.Create(CultureInfo.InvariantCulture,
            $"SMOKE_OK stillwacht seed={seed} mixedWon={mixed.Won} mixedAct={mixed.Act} mixedNodes={mixed.NodesCleared} mixedTurns={mixed.TurnsPlayed} loudWon={loud.Won}");
        GD.Print(summary);
        System.IO.File.WriteAllText(path, summary + "\n");
        GetTree().Quit(mixed.NodesCleared > 0 ? 0 : 1);
    }

    private void FlushEngineVisuals()
    {
        var evs = engine.DrainVisualEvents();
        if (evs.Count > 0)
            arena.ProcessVisualEvents(evs, mag => shakeMag = Math.Max(shakeMag, mag), sounds, CurrentSoundDb());
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventMouseMotion mm)
        {
            Vector2 m = mm.Position;
            hud.MousePos = m;
            arena.MousePos = m;
            hud.QueueRedraw();
            return;
        }

        if (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right })
        {
            if (arena.SwapPickIdx >= 0) { arena.SwapPickIdx = -1; hud.QueueRedraw(); }
            else if (engine.State.Combat is not null && engine.State.Combat.SelectedProp)
            {
                engine.State.Combat.SelectedProp = false;
                hud.QueueRedraw();
            }
            return;
        }

        if (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } mb)
        {
            Vector2 pos = mb.Position;
            hud.MousePos = pos;
            arena.MousePos = pos;
            if (!hud.TryClick(pos) && !hud.Paused && engine.State.Screen == StillwachtScreen.Combat)
            {
                if (arena.TryClick(pos))
                {
                    if (audioLevel > 0) sounds.Play("latch", CurrentSoundDb() - 6f);
                    FlushEngineVisuals();
                    hud.QueueRedraw();
                }
            }
            return;
        }

        if (@event is not InputEventKey { Pressed: true, Echo: false } k) return;

        if (k.PhysicalKeycode == Key.F11)
        {
            DisplayServer.WindowSetMode(DisplayServer.WindowGetMode() == DisplayServer.WindowMode.Fullscreen
                ? DisplayServer.WindowMode.Windowed
                : DisplayServer.WindowMode.Fullscreen);
            return;
        }
        if (k.PhysicalKeycode == Key.Escape)
        {
            if (arena.SwapPickIdx >= 0) { arena.SwapPickIdx = -1; hud.QueueRedraw(); return; }
            hud.Paused = !hud.Paused;
            hud.QueueRedraw();
            return;
        }
        if (hud.Paused)
        {
            if (k.PhysicalKeycode == Key.Q) GetTree().Quit();
            if (k.PhysicalKeycode == Key.R) { hud.Paused = false; engine.InitSelect(); hud.QueueRedraw(); }
            return;
        }

        var c = engine.State.Combat;
        if (engine.State.Screen != StillwachtScreen.Combat || c is null) return;

        switch (k.PhysicalKeycode)
        {
            case Key.Z:
                arena.SwapPickIdx = -1;
                engine.UndoAction();
                break;
            case Key.S:
                if (c.SwapsUsed < engine.MaxSwapsPerCombat())
                    arena.SwapPickIdx = arena.SwapPickIdx >= 0 ? -1 : c.SelectedHero;
                break;
            case Key.P:
                if (!c.Prop.Triggered) c.SelectedProp = !c.SelectedProp;
                break;
            case Key.Space:
            case Key.Enter:
                arena.SwapPickIdx = -1;
                engine.EndPlayerTurn();
                break;
            case Key.Tab:
            case Key.E:
                CycleHero(1);
                break;
            case Key.Q:
                CycleHero(-1);
                break;
            case Key.A:
            case Key.Left:
                CycleEnemy(-1);
                break;
            case Key.D:
            case Key.Right:
                CycleEnemy(1);
                break;
            case Key.Key1: UseSelectedHeroWeapon(0); break;
            case Key.Key2: UseSelectedHeroWeapon(1); break;
            case Key.Key3: UseSelectedHeroWeapon(2); break;
            case Key.Key4: UseSelectedHeroWeapon(3); break;
        }
        FlushEngineVisuals();
        hud.QueueRedraw();
    }

    private void CycleHero(int dir)
    {
        var c = engine.State.Combat;
        if (c is null) return;
        for (int step = 1; step <= engine.State.Party.Count; step++)
        {
            int idx = (c.SelectedHero + dir * step + engine.State.Party.Count * 2) % engine.State.Party.Count;
            if (engine.State.Party[idx].Hp > 0) { c.SelectedHero = idx; break; }
        }
    }

    private void CycleEnemy(int dir)
    {
        var c = engine.State.Combat;
        if (c is null || c.Enemies.Count == 0) return;
        for (int step = 1; step <= c.Enemies.Count; step++)
        {
            int idx = (c.SelectedEnemy + dir * step + c.Enemies.Count * 2) % c.Enemies.Count;
            if (c.Enemies[idx].Hp > 0 && !engine.IsEnemyCovered(c.Enemies[idx]))
            {
                c.SelectedProp = false;
                c.SelectedEnemy = idx;
                break;
            }
        }
    }

    private void UseSelectedHeroWeapon(int wi)
    {
        var c = engine.State.Combat;
        if (c is null) return;
        arena.SwapPickIdx = -1;
        engine.UseWeapon(c.SelectedHero, wi);
    }

    public override void _Process(double delta)
    {
        float dt = (float)Math.Min(delta, 0.1);
        frameCount++;

        if (demo && !hud.Paused)
        {
            demoTimer += dt;
            if (demoTimer >= 0.48f)
            {
                demoTimer = 0f;
                StillwachtBot.StepSingleDemoAction(engine, StillwachtBotStrategy.Mixed);
                FlushEngineVisuals();
            }
        }

        shakeMag = Mathf.Max(0f, shakeMag - 26f * dt);
        Vector2 shake = shakeMag > 0.1f
            ? new Vector2((float)(shakeRng.NextDouble() * 2 - 1) * shakeMag, (float)(shakeRng.NextDouble() * 2 - 1) * shakeMag * 0.7f)
            : Vector2.Zero;

        string activeVenue = engine.State.Combat?.Venue.Id
            ?? engine.State.LastVenueId
            ?? (engine.State.Act == 2 ? "cloister" : "alley");
        stage.UpdateAtmosphere(activeVenue, engine.State.Combat?.Noise ?? 0, shake, dt);
        sparks.Pass(dt);
        arena.Pass(dt);
        hud.Pass(dt);

        if (shotPath is not null && frameCount >= shotAtFrame)
        {
            var img = GetViewport().GetTexture().GetImage();
            img.SavePng(shotPath);
            GD.Print($"SHOT_OK stillwacht path={shotPath} screen={engine.State.Screen}");
            GetTree().Quit(0);
        }
    }
}
