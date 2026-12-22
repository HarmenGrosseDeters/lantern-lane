using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Godot;
using LanternLane.Hunt.Core;

namespace LanternLane.Hunt.Godot;

/// <summary>
/// Main Godot 4.8 .NET host for the Illustrated Haunted Villa (4-room Night 1 foundation).
/// Features: snowy nocturnal forest start + gruss.txt greeting letter, 4 hand-painted connected rooms
/// (Eingangshalle, Küche, Galerie, Bibliothek), automatic 2P split-screen when children are in
/// different rooms, Tab hand-drawn house map (never showing the ghost), German UI & Easy Mode,
/// kind Esc pause menu with quit confirmation, and 32-voice CC0 spatial audio.
/// </summary>
public sealed partial class ManorGameRoot : Node2D
{
    private const float BaseW = 1920f;
    private const float BaseH = 1080f;
    private const float TopBarH = 68f;

    private ManorSimulation sim = null!;
    private VillaExteriorState exterior = null!;
    private readonly VillaExteriorRenderer exteriorRenderer = new();
    private readonly ManorArtLibrary art = new();
    private readonly ManorRoomRenderer roomRenderer = new();
    private VillaV2ControlsConfig controls = null!;
    private VillaV2InputLayer inputLayer = null!;
    private VillaAudio audio = null!;
    private readonly VillaListeningTest listeningTest = new();

    // Clipped split-screen canvas panes (zero extra SubViewport cost, 60+ fps on integrated GPUs!)
    private CanvasLayer viewLayer = null!;
    private PaneCanvas fullPane = null!;
    private PaneCanvas splitLeftPane = null!;
    private PaneCanvas splitRightPane = null!;
    private HudOverlayCanvas hudCanvas = null!;
    private CanvasLayer pauseLayer = null!;
    private VBoxContainer pauseMainBox = null!;
    private VBoxContainer quitConfirmBox = null!;
    private Button leaveP2Btn = null!;

    private bool inExterior = true;
    private bool showGreetingLetter = true;
    private string greetingText = "";
    private bool showMap;
    private bool showHelpCard = true;
    private bool paused;
    private bool showDebug;
    private int currentSeed = 4012;
    private double accumulator;
    private double interpAlpha = 1.0;
    private Vector2 mouseWorld = new(14f, 2f);

    // Performance & capture modes
    private double frameMsAvg = 16.67;
    private double frameMsWorst;
    private long lastFrameTicks;
    private double fpsDisplay = 60.0;
    private bool smokeTest;
    private string? smokeOutputPath;
    private string? captureDir;
    private int capturePhase;
    private readonly List<string> captureLog = new();
    private bool exitPending;

    public override void _Ready()
    {
        controls = VillaV2ControlsConfig.Load();
        inputLayer = new VillaV2InputLayer(controls);
        audio = new VillaAudio();
        AddChild(audio);

        ParseArgs();
        art.LoadAll();
        exteriorRenderer.LoadAssets();
        greetingText = LoadGreetingLetter();

        sim = new ManorSimulation(seed: currentSeed, nightNumber: 1);
        exterior = new VillaExteriorState(seed: currentSeed);
        audio.ResetAudio(currentSeed);

        BuildViewportPanes();
        BuildPauseMenu();

        lastFrameTicks = Stopwatch.GetTimestamp();
        DisplayServer.WindowSetTitle("Lantern Lane — Die Spukvilla");

        // Fullscreen at start for normal desktop play (skip in headless/capture/smoke runs)
        if (!smokeTest && captureDir == null && DisplayServer.GetName() != "headless")
            DisplayServer.WindowSetMode(DisplayServer.WindowMode.Fullscreen);
    }

    private void ParseArgs()
    {
        foreach (string arg in OS.GetCmdlineUserArgs())
        {
            if (arg == "--debug") showDebug = true;
            else if (arg == "--smoke-test") smokeTest = true;
            else if (arg.StartsWith("--smoke-test=", StringComparison.Ordinal)) { smokeTest = true; smokeOutputPath = arg[13..]; }
            else if (arg.StartsWith("--seed=", StringComparison.Ordinal) && int.TryParse(arg[7..], out int s)) currentSeed = s;
            else if (arg.StartsWith("--capture-manor=", StringComparison.Ordinal)) captureDir = arg[16..];
        }
    }

    private static string LoadGreetingLetter()
    {
        string[] candidates =
        [
            Path.Combine(Path.GetDirectoryName(OS.GetExecutablePath()) ?? "", "gruss.txt"),
            Path.Combine(AppContext.BaseDirectory, "gruss.txt"),
            ProjectSettings.GlobalizePath("res://Data/gruss.txt")
        ];
        foreach (string p in candidates)
        {
            if (!string.IsNullOrEmpty(p) && File.Exists(p))
            {
                string txt = File.ReadAllText(p).Trim();
                if (!string.IsNullOrEmpty(txt)) return txt;
            }
        }
        return "Willkommen in der Spukvilla im Wald!\n\nSchnappt euch Laterne, Thermometer und Hörrohr,\nstellt schlaue Fallen — und fangt den Geist!\n\nFrohe Weihnachten!";
    }

    private void BuildViewportPanes()
    {
        viewLayer = new CanvasLayer { Layer = 1 };
        AddChild(viewLayer);

        fullPane = new PaneCanvas { Position = Vector2.Zero, Size = new Vector2(BaseW, BaseH), ClipContents = true };
        fullPane.OnDraw += DrawFullView;
        viewLayer.AddChild(fullPane);

        splitLeftPane = new PaneCanvas { Position = new Vector2(0, TopBarH), Size = new Vector2(BaseW * 0.5f - 3f, BaseH - TopBarH), ClipContents = true, Visible = false };
        splitLeftPane.OnDraw += DrawSplitLeft;
        viewLayer.AddChild(splitLeftPane);

        splitRightPane = new PaneCanvas { Position = new Vector2(BaseW * 0.5f + 3f, TopBarH), Size = new Vector2(BaseW * 0.5f - 3f, BaseH - TopBarH), ClipContents = true, Visible = false };
        splitRightPane.OnDraw += DrawSplitRight;
        viewLayer.AddChild(splitRightPane);

        hudCanvas = new HudOverlayCanvas { Position = Vector2.Zero, Size = new Vector2(BaseW, BaseH), MouseFilter = Control.MouseFilterEnum.Ignore };
        hudCanvas.OnDraw += DrawHudOverlay;
        viewLayer.AddChild(hudCanvas);
    }

    private void BuildPauseMenu()
    {
        pauseLayer = new CanvasLayer { Layer = 10, Visible = false };
        AddChild(pauseLayer);
        pauseLayer.AddChild(new ColorRect { Color = new Color(0.02f, 0.025f, 0.045f, 0.78f), AnchorRight = 1f, AnchorBottom = 1f });

        var center = new CenterContainer { AnchorRight = 1f, AnchorBottom = 1f };
        pauseLayer.AddChild(center);

        var card = new PanelContainer { CustomMinimumSize = new Vector2(560, 0) };
        card.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.09f, 0.10f, 0.14f, 0.96f),
            BorderColor = new Color(0.86f, 0.76f, 0.44f, 1f),
            BorderWidthLeft = 2, BorderWidthRight = 2, BorderWidthTop = 2, BorderWidthBottom = 2,
            CornerRadiusTopLeft = 12, CornerRadiusTopRight = 12, CornerRadiusBottomLeft = 12, CornerRadiusBottomRight = 12,
            ContentMarginLeft = 32, ContentMarginRight = 32, ContentMarginTop = 26, ContentMarginBottom = 26
        });
        center.AddChild(card);

        var rootBox = new VBoxContainer();
        rootBox.AddThemeConstantOverride("separation", 12);
        card.AddChild(rootBox);

        pauseMainBox = new VBoxContainer();
        pauseMainBox.AddThemeConstantOverride("separation", 10);
        rootBox.AddChild(pauseMainBox);

        var title = new Label { Text = "PAUSE — DIE SPUKVILLA", HorizontalAlignment = HorizontalAlignment.Center };
        title.AddThemeFontSizeOverride("font_size", 28);
        pauseMainBox.AddChild(title);

        pauseMainBox.AddChild(MakeBigButton("Weiterspielen (Esc)", () => SetPaused(false)));
        pauseMainBox.AddChild(MakeBigButton("Runde neu starten (R)", () => RestartRun(keepHints: false)));
        leaveP2Btn = MakeBigButton("Spieler 2 abmelden (Computer übernimmt)", () => { sim.LeavePlayer2(); SetPaused(false); });
        leaveP2Btn.Visible = false;
        pauseMainBox.AddChild(leaveP2Btn);

        pauseMainBox.AddChild(MakeBigButton("Vollbild umschalten (F11)", ToggleFullscreen));

        // 3 Volume Sliders: Geräusche, Hintergrund, Musik (Block E #24)
        var volHdr = new Label { Text = "Lautstärke", HorizontalAlignment = HorizontalAlignment.Center };
        volHdr.AddThemeFontSizeOverride("font_size", 20);
        pauseMainBox.AddChild(volHdr);
        pauseMainBox.AddChild(MakeSlider("Geräusche", audio.Engine.MasterVolume, v => audio.Engine.MasterVolume = v));
        pauseMainBox.AddChild(MakeSlider("Hintergrund", audio.Engine.RoomVolume, v => audio.Engine.RoomVolume = v));
        pauseMainBox.AddChild(MakeSlider("Geist", audio.Engine.GhostVolume, v => audio.Engine.GhostVolume = v));

        // Visual key guide (Block G #31)
        var keys = new Label
        {
            Text = "Steuerung:  [A/D] Laufen   [W/S] Treppen & Türen   [E] Benutzen / Falle\n[Linksklick] Strahl   [Rechtsklick] Horchen   [Q] Partner   [Tab] Karte   [H] Hilfe\nSpieler 2:  [Pfeiltasten] jederzeit mitspielen (Geteilter Bildschirm)",
            HorizontalAlignment = HorizontalAlignment.Center
        };
        keys.AddThemeFontSizeOverride("font_size", 15);
        pauseMainBox.AddChild(keys);

        pauseMainBox.AddChild(MakeBigButton("Vergleich: Villa v2 (Grautest) / Hörtest", () => GetTree().ChangeSceneToFile("res://Scenes/VillaV2Main.tscn")));
        pauseMainBox.AddChild(MakeBigButton("Beenden", () => { pauseMainBox.Visible = false; quitConfirmBox.Visible = true; }));

        // Quit confirmation (Block G #31: Quitting always asks first!)
        quitConfirmBox = new VBoxContainer { Visible = false };
        quitConfirmBox.AddThemeConstantOverride("separation", 14);
        rootBox.AddChild(quitConfirmBox);

        var qLbl = new Label { Text = "Möchtest du das Spiel wirklich beenden?", HorizontalAlignment = HorizontalAlignment.Center };
        qLbl.AddThemeFontSizeOverride("font_size", 22);
        quitConfirmBox.AddChild(qLbl);
        quitConfirmBox.AddChild(MakeBigButton("Nein, weiterspielen", () => { quitConfirmBox.Visible = false; pauseMainBox.Visible = true; }));
        quitConfirmBox.AddChild(MakeBigButton("Ja, Spiel beenden", () => GetTree().Quit()));
    }

    private static Button MakeBigButton(string text, Action onClick)
    {
        var b = new Button { Text = text, CustomMinimumSize = new Vector2(0, 48) };
        b.AddThemeFontSizeOverride("font_size", 20);
        b.Pressed += onClick;
        return b;
    }

    private static HBoxContainer MakeSlider(string label, double init, Action<double> onChanged)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 10);
        var l = new Label { Text = label, CustomMinimumSize = new Vector2(126, 0) };
        l.AddThemeFontSizeOverride("font_size", 18);
        var v = new Label { Text = $"{Math.Round(init * 100)}%", CustomMinimumSize = new Vector2(54, 0), HorizontalAlignment = HorizontalAlignment.Right };
        v.AddThemeFontSizeOverride("font_size", 17);
        var sl = new HSlider { MinValue = 0.0, MaxValue = 1.0, Step = 0.05, Value = init, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        sl.ValueChanged += nv => { onChanged(nv); v.Text = $"{Math.Round(nv * 100)}%"; };
        row.AddChild(l); row.AddChild(sl); row.AddChild(v);
        return row;
    }

    private void SetPaused(bool value)
    {
        paused = value;
        pauseLayer.Visible = paused;
        pauseMainBox.Visible = true;
        quitConfirmBox.Visible = false;
        leaveP2Btn.Visible = sim.Player2Active;
        if (paused) inputLayer.ClearLatches();
    }

    private void RestartRun(bool keepHints)
    {
        if (!keepHints) currentSeed = (currentSeed + 1) & 0x7FFF;
        sim.Reset(currentSeed, nightNumber: 1, keepExtraHints: keepHints);
        if (!keepHints)
        {
            exterior.Reset(currentSeed);
            inExterior = true;
            showGreetingLetter = false;
        }
        showMap = false;
        audio.ResetAudio(currentSeed);
        inputLayer.ResetMatchState();
        accumulator = 0;
        interpAlpha = 1.0;
        SetPaused(false);
    }

    private void ToggleFullscreen()
    {
        var m = DisplayServer.WindowGetMode();
        DisplayServer.WindowSetMode(m is DisplayServer.WindowMode.Fullscreen or DisplayServer.WindowMode.ExclusiveFullscreen
            ? DisplayServer.WindowMode.Windowed
            : DisplayServer.WindowMode.Fullscreen);
    }

    public override void _Input(InputEvent @event)
    {
        if (smokeTest || captureDir != null) return;

        // Dismiss greeting letter with Space / Enter / E / Mouse click
        if (inExterior && showGreetingLetter)
        {
            if ((@event is InputEventKey lk && lk.Pressed && !lk.Echo && lk.Keycode is Key.Space or Key.Enter or Key.E or Key.Escape)
                || (@event is InputEventMouseButton lmb && lmb.Pressed))
            {
                showGreetingLetter = false;
                return;
            }
        }

        if (!inExterior && !paused && @event is InputEventKey ke && ke.Pressed && !ke.Echo)
        {
            if (ke.Keycode == Key.Tab) { showMap = !showMap; return; }
            if (ke.Keycode == Key.H) { showHelpCard = !showHelpCard; return; }
            if (ke.Keycode == Key.Backspace && sim.Player2Active) { sim.LeavePlayer2(); return; }
            if (sim.Outcome != VillaRoundOutcome.InProgress && ke.Keycode is Key.Space or Key.Enter or Key.R)
            {
                RestartRun(keepHints: sim.Outcome == VillaRoundOutcome.Lost);
                return;
            }
        }

        inputLayer.HandleEvent(@event);
        if (inputLayer.FullscreenRequested) { inputLayer.FullscreenRequested = false; ToggleFullscreen(); }
        if (inputLayer.PauseRequested) { inputLayer.PauseRequested = false; SetPaused(!paused); }
        if (inputLayer.RestartRequested) { inputLayer.RestartRequested = false; RestartRun(keepHints: sim.Outcome == VillaRoundOutcome.Lost); }
        if (inputLayer.DebugToggleRequested) { inputLayer.DebugToggleRequested = false; showDebug = !showDebug; }
    }

    public override void _Process(double delta)
    {
        if (exitPending) return;

        long now = Stopwatch.GetTimestamp();
        double frameMs = (now - lastFrameTicks) * 1000.0 / Stopwatch.Frequency;
        lastFrameTicks = now;
        if (frameMs > 0.05 && frameMs < 2000.0)
        {
            frameMsAvg = frameMsAvg * 0.92 + frameMs * 0.08;
            if (frameMs > frameMsWorst) frameMsWorst = frameMs;
            fpsDisplay = 1000.0 / Math.Max(0.1, frameMsAvg);
        }

        if (smokeTest) { RunSmokeTest(); return; }
        if (captureDir != null) { StepCaptureMode(); RedrawAll(); return; }

        if (inputLayer.HasMouseMoved)
        {
            if (inExterior)
            {
                mouseWorld = VillaExteriorRenderer.ToWorld(inputLayer.MouseScreenPos);
            }
            else
            {
                var p1Vp = sim.IsSplitScreen
                    ? new Rect2(0, TopBarH, BaseW * 0.5f - 3f, BaseH - TopBarH)
                    : new Rect2(0, TopBarH, BaseW, BaseH - TopBarH);
                float panX = ManorRoomRenderer.ComputeCamPanX(p1Vp, sim.Layout.RoomWidth, sim.Player1.X);
                mouseWorld = ManorRoomRenderer.ScreenToRoom(p1Vp, sim.Layout.RoomWidth, inputLayer.MouseScreenPos, panX);
            }
        }

        if (!paused && !(inExterior && showGreetingLetter))
        {
            double clamped = Math.Clamp(delta, 0.0, 0.1);
            accumulator += clamped;
            double fixedDt = sim.Settings.FixedDt;
            int safety = 0;
            while (accumulator >= fixedDt && safety < 8)
            {
                var frameInput = inputLayer.ConsumeFixedStepInput(mouseWorld.X, mouseWorld.Y);
                if (inExterior)
                {
                    exterior.StepFixed(frameInput);
                    audio.StepSimulationAudio(exterior.BuildSoundFrameState());
                    if (exterior.EnteredVilla)
                    {
                        inExterior = false;
                        sim.Player1.RoomFadeTimer = 0.35;
                        sim.RecomputeVisibility();
                    }
                }
                else
                {
                    sim.StepFixed(frameInput, computeRenderVisibility: false);
                    audio.StepSimulationAudio(sim.BuildSoundFrameState());
                }
                accumulator -= fixedDt;
                safety++;
            }
            if (!inExterior) sim.RecomputeVisibility();
            interpAlpha = Math.Clamp(accumulator / fixedDt, 0.0, 1.0);
        }

        bool split = !inExterior && sim.IsSplitScreen;
        fullPane.Visible = !split;
        splitLeftPane.Visible = split;
        splitRightPane.Visible = split;
        RedrawAll();
    }

    private void RedrawAll()
    {
        if (fullPane.Visible) fullPane.QueueRedraw();
        if (splitLeftPane.Visible) splitLeftPane.QueueRedraw();
        if (splitRightPane.Visible) splitRightPane.QueueRedraw();
        hudCanvas.QueueRedraw();
    }

    // -------------------------------------------------------------------------
    // Headless Smoke Test & Visual Capture Suite
    // -------------------------------------------------------------------------

    private void RunSmokeTest()
    {
        for (int i = 0; i < 400 && !exterior.EnteredVilla; i++)
        {
            exterior.StepFixed(new VillaV2FrameInput(
                new VillaV2PlayerInput(MoveX: exterior.NearDoor ? 0.0 : 1.0, UsePressed: exterior.NearDoor && !exterior.EnteringDoor),
                default));
            audio.StepSimulationAudio(exterior.BuildSoundFrameState());
        }

        // Verify 2P split screen in smoke test
        sim.StepFixed(new VillaV2FrameInput(default, new VillaV2PlayerInput(MoveX: 1.0)), computeRenderVisibility: false);
        for (int i = 0; i < 240 && !sim.IsSplitScreen; i++)
        {
            var p2In = sim.SteerChildTo(sim.Player2, 2, 12.0, allowSecrets: false);
            if (i % 2 == 1) p2In = p2In with { UpPressed = false, DownPressed = false, UsePressed = false };
            sim.StepFixed(new VillaV2FrameInput(default, p2In), computeRenderVisibility: false);
            audio.StepSimulationAudio(sim.BuildSoundFrameState());
        }
        bool splitOk = sim.IsSplitScreen;
        sim.LeavePlayer2();

        double stepSum = 0;
        for (int i = 0; i < 30; i++)
        {
            sim.StepFixed(new VillaV2FrameInput(
                new VillaV2PlayerInput(MoveX: 1.0, AimX: 18.0, AimY: 2.0, HasAim: true, BeamHeld: true, InstrumentHeld: true),
                default));
            audio.StepSimulationAudio(sim.BuildSoundFrameState());
            stepSum += sim.LastStepMs;
        }

        string msg = $"SMOKE_OK manor rooms={sim.Rooms.Length} spots={sim.Spots.Length} links={sim.Links.Length} loadedClips={audio.LoadedClips} maxVoices={VillaSoundEngine.MaxVoices} loadedArt={art.LoadedCount} exteriorArtLoaded={(exteriorRenderer.BackdropLoaded ? 1 : 0)} exteriorEntered={(exterior.EnteredVilla ? 1 : 0)} splitScreen={(splitOk ? 1 : 0)} avgStepMs={stepSum / 30.0:F3}";
        Console.WriteLine(msg);
        if (!string.IsNullOrEmpty(smokeOutputPath))
            File.WriteAllText(smokeOutputPath, msg + System.Environment.NewLine);
        exitPending = true;
        GetTree().Quit(0);
    }

    private void StepCaptureMode()
    {
        Directory.CreateDirectory(captureDir!);
        capturePhase++;

        if (capturePhase == 2)
        {
            // Shot 1: Snowy nocturnal forest villa exterior + gruss.txt greeting letter!
            inExterior = true; showGreetingLetter = true; showMap = false;
            exterior.Reset(4012);
            for (int i = 0; i < 30; i++) exterior.StepFixed(default);
            fullPane.Visible = true; splitLeftPane.Visible = false; splitRightPane.Visible = false;
        }
        else if (capturePhase == 4)
        {
            SaveShot("01_exterior_snow_letter.png");
            // Shot 2: Room 0 — Eingangshalle (with glowing Christmas tree, armed trap coverage, & animated heroes!)
            inExterior = false; showGreetingLetter = false; showMap = false;
            sim.Reset(4012);
            sim.Spots[1].HasTrap = true; sim.Player1.RoomId = 0; sim.Player1.X = 11.2; sim.Player2.RoomId = 0; sim.Player2.X = 8.4;
            for (int i = 0; i < 65; i++)
                sim.StepFixed(new VillaV2FrameInput(new VillaV2PlayerInput(AimX: 19.0, AimY: 2.4, HasAim: true, BeamHeld: true, InstrumentHeld: true), default));
            fullPane.Visible = true; splitLeftPane.Visible = false; splitRightPane.Visible = false;
        }
        else if (capturePhase == 6)
        {
            SaveShot("02_room_eingangshalle.png");
            // Shot 3: Room 1 — Küche
            sim.Player1.RoomId = 1; sim.Player1.X = 11.0; sim.Player2.RoomId = 1; sim.Player2.X = 8.0;
            sim.Lamps.First(l => l.RoomId == 1).Lit = true;
            sim.VisitedRooms[1] = true;
            sim.StepFixed(new VillaV2FrameInput(new VillaV2PlayerInput(AimX: 20.0, AimY: 2.2, HasAim: true, BeamHeld: true), default));
        }
        else if (capturePhase == 8)
        {
            SaveShot("03_room_kueche.png");
            // Shot 4: Room 2 — Galerie
            sim.Player1.RoomId = 2; sim.Player1.X = 12.0; sim.Player2.RoomId = 2; sim.Player2.X = 9.0;
            sim.VisitedRooms[2] = true;
            sim.StepFixed(new VillaV2FrameInput(new VillaV2PlayerInput(AimX: 21.0, AimY: 2.4, HasAim: true, BeamHeld: true), default));
        }
        else if (capturePhase == 10)
        {
            SaveShot("04_room_galerie.png");
            // Shot 5: Room 3 — Bibliothek + Tab Old-House Blueprint Map!
            sim.Player1.RoomId = 3; sim.Player1.X = 12.0; sim.Player2.RoomId = 3; sim.Player2.X = 9.0;
            sim.VisitedRooms[3] = true;
            sim.Links[4].IsOpen = true;
            sim.StepFixed(new VillaV2FrameInput(new VillaV2PlayerInput(AimX: 21.0, AimY: 2.4, HasAim: true, BeamHeld: true), default));
        }
        else if (capturePhase == 12)
        {
            SaveShot("05_room_bibliothek.png");
            showMap = true;
        }
        else if (capturePhase == 14)
        {
            SaveShot("06_tab_hauskarte.png");
            showMap = false;
            // Shot 7: 2-Player Split Screen (P1 in Eingangshalle, P2 in Galerie!)
            sim.StepFixed(new VillaV2FrameInput(default, new VillaV2PlayerInput(MoveX: 1.0)), computeRenderVisibility: false);
            sim.Player1.RoomId = 0; sim.Player1.X = 13.0;
            sim.Player2.RoomId = 2; sim.Player2.X = 15.0;
            sim.StepFixed(new VillaV2FrameInput(new VillaV2PlayerInput(AimX: 22.0, AimY: 2.2, HasAim: true, BeamHeld: true), default));
            fullPane.Visible = false; splitLeftPane.Visible = true; splitRightPane.Visible = true;
        }
        else if (capturePhase == 16)
        {
            SaveShot("07_split_screen_2p.png");
            // Shot 8: Rope of Light Tug-of-War catch!
            sim.LeavePlayer2();
            fullPane.Visible = true; splitLeftPane.Visible = false; splitRightPane.Visible = false;
            sim.Reset(4012);
            var gs = sim.Spots[sim.CurrentSpotId];
            int trapId = gs.Neighbors.First(n => sim.Spots[n].RoomId == gs.RoomId);
            var trapSpot = sim.Spots[trapId];
            trapSpot.HasTrap = true;
            double awayDir = gs.X >= trapSpot.X ? 1.0 : -1.0;
            sim.Player1.RoomId = gs.RoomId;
            sim.Player1.X = Math.Clamp(gs.X + awayDir * 4.8, 1.8, 26.2);
            sim.Player2.RoomId = gs.RoomId;
            sim.Player2.X = Math.Clamp(sim.Player1.X + awayDir * 2.0, 1.5, 26.5);
            for (int i = 0; i < 240; i++)
            {
                bool tug = sim.GhostPhase == VillaGhostPhase.TrappedTugOfWar;
                if (tug)
                {
                    sim.Player1.RoomId = sim.GhostRoomId;
                    sim.Player1.X = Math.Clamp(sim.GhostX + awayDir * 5.0, 1.8, 26.2);
                }
                sim.StepFixed(new VillaV2FrameInput(new VillaV2PlayerInput(AimX: tug ? sim.GhostX : gs.X, AimY: tug ? sim.GhostY : 1.3, HasAim: true, BeamHeld: true), default));
                if (tug && sim.TugEngaged && sim.TugProgressSec > 1.8) break;
            }
        }
        else if (capturePhase == 18)
        {
            SaveShot("08_rope_of_light_tug.png");
            File.WriteAllLines(Path.Combine(captureDir!, "capture_log.txt"), captureLog);
            Console.WriteLine("CAPTURE_MANOR_OK");
            exitPending = true;
            GetTree().Quit(0);
        }
    }

    private void SaveShot(string filename)
    {
        var img = GetViewport().GetTexture().GetImage();
        img.SavePng(Path.Combine(captureDir!, filename));
        captureLog.Add($"saved {filename} roomP1={sim.Player1.RoomId} split={sim.IsSplitScreen} art={art.LoadedCount}");
    }

    // -------------------------------------------------------------------------
    // Drawing: Exterior (with falling snow + gruss.txt letter), Rooms, Split-Screen, Map & HUD
    // -------------------------------------------------------------------------

    private Vector2 ComputeShakeOffset()
    {
        if (sim.ScreenShakeTimer <= 0.001) return Vector2.Zero;
        float mag = (float)(sim.ScreenShakeTimer / 0.38) * 10f;
        return new Vector2((float)Math.Sin(sim.Time * 75.0) * mag, (float)Math.Cos(sim.Time * 61.0) * mag * 0.7f);
    }

    private void DrawFullView(CanvasItem canvas)
    {
        if (inExterior)
        {
            exteriorRenderer.Draw(canvas, exterior, interpAlpha, showDebug, fpsDisplay);
            DrawSnowfall(canvas, exterior.Time);
            if (showGreetingLetter) DrawGreetingLetterOverlay(canvas);
            return;
        }

        var vp = new Rect2(0, TopBarH, BaseW, BaseH - TopBarH);
        roomRenderer.DrawRoomViewport(canvas, sim, art, sim.Player1.RoomId, vp, interpAlpha, isSplitPane: false, "", sim.Player1.X, ComputeShakeOffset());
    }

    private void DrawSplitLeft(CanvasItem canvas)
    {
        var vp = new Rect2(0, 0, splitLeftPane.Size.X, splitLeftPane.Size.Y);
        roomRenderer.DrawRoomViewport(canvas, sim, art, sim.Player1.RoomId, vp, interpAlpha, isSplitPane: true, "Spieler 1 (Leuchter)", sim.Player1.X, ComputeShakeOffset());
    }

    private void DrawSplitRight(CanvasItem canvas)
    {
        var vp = new Rect2(0, 0, splitRightPane.Size.X, splitRightPane.Size.Y);
        roomRenderer.DrawRoomViewport(canvas, sim, art, sim.Player2.RoomId, vp, interpAlpha, isSplitPane: true, "Spieler 2 (Tüftler)", sim.Player2.X, ComputeShakeOffset());
    }

    private static void DrawSnowfall(CanvasItem canvas, double t)
    {
        for (int i = 0; i < 64; i++)
        {
            float sx = (((i * 197f) + (float)Math.Sin(t * (0.7 + (i % 5) * 0.2) + i) * 38f + (float)t * (12f + (i % 3) * 8f)) % (BaseW + 60f)) - 30f;
            if (sx < 0) sx += BaseW;
            float sy = (((i * 93f) + (float)t * (48f + (i % 4) * 18f)) % (BaseH + 40f)) - 20f;
            float r = 2.0f + (i % 3) * 1.1f;
            canvas.DrawCircle(new Vector2(sx, sy), r, new Color(0.92f, 0.96f, 1.0f, 0.55f + (i % 3) * 0.14f));
        }
    }

    private void DrawGreetingLetterOverlay(CanvasItem canvas)
    {
        canvas.DrawRect(new Rect2(0, 0, BaseW, BaseH), new Color(0.02f, 0.03f, 0.06f, 0.52f), true);
        var card = new Rect2(BaseW * 0.5f - 390f, BaseH * 0.5f - 220f, 780f, 440f);
        // Warm antique parchment letter!
        canvas.DrawRect(card, new Color(0.95f, 0.90f, 0.78f, 0.97f), true);
        canvas.DrawRect(card, new Color(0.56f, 0.36f, 0.20f, 1f), false, 4f);
        canvas.DrawRect(new Rect2(card.Position.X + 12f, card.Position.Y + 12f, card.Size.X - 24f, card.Size.Y - 24f), new Color(0.74f, 0.58f, 0.36f, 0.75f), false, 1.5f);

        // Red wax seal accent
        var seal = new Vector2(card.End.X - 58f, card.Position.Y + 52f);
        canvas.DrawCircle(seal, 24f, new Color(0.72f, 0.16f, 0.14f));
        canvas.DrawArc(seal, 24f, 0, (float)(Math.PI * 2.0), 20, new Color(0.92f, 0.72f, 0.42f), 2f);

        string[] lines = greetingText.Split('\n');
        float y = card.Position.Y + 72f;
        for (int i = 0; i < lines.Length && i < 10; i++)
        {
            int sz = i == 0 ? 28 : 21;
            canvas.DrawString(ThemeDB.FallbackFont, new Vector2(card.Position.X + 44f, y), lines[i].TrimEnd('\r'),
                HorizontalAlignment.Left, -1, sz, new Color(0.16f, 0.11f, 0.08f));
            y += i == 0 ? 44f : 31f;
        }

        var btn = new Rect2(BaseW * 0.5f - 175f, card.End.Y - 68f, 350f, 44f);
        canvas.DrawRect(btn, new Color(0.20f, 0.32f, 0.24f), true);
        canvas.DrawRect(btn, new Color(0.92f, 0.80f, 0.42f), false, 2f);
        canvas.DrawString(ThemeDB.FallbackFont, btn.Position + new Vector2(28f, 30f), "Los geht's!  [Leertaste / Klick]",
            HorizontalAlignment.Left, -1, 20, new Color(1.0f, 0.96f, 0.84f));
    }

    private void DrawHudOverlay(CanvasItem canvas)
    {
        if (inExterior) return;

        // Brass center divider when Split-Screen is active
        if (sim.IsSplitScreen)
        {
            canvas.DrawRect(new Rect2(BaseW * 0.5f - 3f, TopBarH, 6f, BaseH - TopBarH), new Color(0.84f, 0.74f, 0.42f, 0.95f), true);
        }

        // Top HUD bar (high contrast, large text — Block G #32!)
        canvas.DrawRect(new Rect2(0, 0, BaseW, TopBarH), new Color(0.055f, 0.064f, 0.090f, 0.96f), true);
        canvas.DrawLine(new Vector2(0, TopBarH), new Vector2(BaseW, TopBarH), new Color(0.82f, 0.72f, 0.42f, 0.85f), 2f);

        // 5 Lantern Flames
        for (int i = 0; i < sim.Settings.MaxFlames; i++)
        {
            var fp = new Vector2(34f + i * 32f, 34f);
            bool alive = i < sim.Flames;
            canvas.DrawCircle(fp, 11f, alive ? new Color(1.0f, 0.80f, 0.32f) : new Color(0.20f, 0.22f, 0.28f));
            if (alive) canvas.DrawCircle(fp + new Vector2(0, -3f), 5.5f, new Color(1.0f, 0.96f, 0.78f));
        }

        int trapsSet = sim.Spots.Count(s => s.HasTrap);
        int stars = sim.CollectedStars.Count(x => x);
        string roomName = sim.Rooms[sim.Player1.RoomId].NameDe;
        canvas.DrawString(ThemeDB.FallbackFont, new Vector2(204f, 42f),
            $"{roomName}  |  Fallen: {sim.TrapsCarried} ({trapsSet} scharf)  |  ★ {stars}/{sim.Rooms.Length}",
            HorizontalAlignment.Left, -1, 19, new Color(0.92f, 0.92f, 0.96f));

        // Goal line
        string goal = sim.GetGoalLineDe();
        var gCol = sim.Outcome == VillaRoundOutcome.Won ? new Color(0.62f, 0.96f, 0.68f)
                 : sim.Outcome == VillaRoundOutcome.Lost ? new Color(1.0f, 0.68f, 0.56f)
                 : sim.GhostPhase == VillaGhostPhase.Hunting ? new Color(1.0f, 0.58f, 0.50f)
                 : new Color(0.98f, 0.94f, 0.78f);
        canvas.DrawString(ThemeDB.FallbackFont, new Vector2(675f, 42f), goal, HorizontalAlignment.Left, -1, 19, gCol);

        string mode = sim.IsSplitScreen ? "2S · Geteilt" : sim.Player2Active ? "2S · Gemeinsam" : (sim.PartnerWaiting ? "1S · Partner WARTET" : "1S · Partner FOLGT");
        canvas.DrawString(ThemeDB.FallbackFont, new Vector2(BaseW - 228f, 42f), mode, HorizontalAlignment.Left, -1, 17, new Color(0.74f, 0.82f, 0.94f));

        // Stereo sound-edge visual ripple + direction symbol (Block E #22: always show small picture for direction!)
        DrawSoundDirectionRipple(canvas);

        // Feedback toast (sits below split-pane titles when split-screen is active)
        if (sim.LastFeedbackTimer > 0.05 && !string.IsNullOrEmpty(sim.LastFeedbackDe))
        {
            float a = (float)Math.Clamp(sim.LastFeedbackTimer / 0.6, 0, 1);
            float w = Math.Clamp(sim.LastFeedbackDe.Length * 9.6f + 44f, 420f, 1140f);
            float toastY = sim.IsSplitScreen ? TopBarH + 56f : TopBarH + 14f;
            var r = new Rect2((BaseW - w) * 0.5f, toastY, w, 40f);
            canvas.DrawRect(r, sim.LastFeedbackWarning ? new Color(0.24f, 0.10f, 0.09f, 0.92f * a) : new Color(0.08f, 0.11f, 0.16f, 0.92f * a), true);
            canvas.DrawRect(r, sim.LastFeedbackWarning ? new Color(1.0f, 0.56f, 0.44f, a) : new Color(0.98f, 0.88f, 0.46f, a), false, 2f);
            canvas.DrawString(ThemeDB.FallbackFont, r.Position + new Vector2(18f, 27f), sim.LastFeedbackDe, HorizontalAlignment.Left, -1, 18, new Color(1.0f, 0.95f, 0.82f, a));
        }

        // Toggleable German Help Card [H]
        if (!paused && !showMap && sim.Outcome == VillaRoundOutcome.InProgress)
            DrawGermanHelpCard(canvas);

        // Old-House Hand-Drawn Map [Tab] (NEVER shows the ghost!)
        if (showMap) DrawOldHouseMap(canvas);

        // Catch Album Page OR Mild Loss Screen ("Fast geschafft!")
        if (sim.Outcome == VillaRoundOutcome.Won) DrawGhostAlbumVictory(canvas);
        else if (sim.Outcome == VillaRoundOutcome.Lost) DrawMildLossOverlay(canvas);

        // Pointer reticle
        if (!smokeTest && captureDir == null && !paused && !showMap)
        {
            var mp = inputLayer.MouseScreenPos;
            canvas.DrawArc(mp, sim.Player1.BeamHeld ? 9f : 6f, 0, (float)(Math.PI * 2.0), 16,
                sim.Player1.BeamHeld ? new Color(1.0f, 0.90f, 0.52f, 0.92f) : new Color(0.90f, 0.92f, 0.96f, 0.65f), 2f);
        }

        if (showDebug)
        {
            canvas.DrawString(ThemeDB.FallbackFont, new Vector2(18f, BaseH - 18f),
                $"MANOR | FPS {fpsDisplay:F0} | C# {sim.LastStepMs:F3}ms | Art {art.LoadedCount} | Split {sim.IsSplitScreen}",
                HorizontalAlignment.Left, -1, 16, new Color(0.76f, 0.96f, 0.80f));
        }
    }

    private void DrawSoundDirectionRipple(CanvasItem canvas)
    {
        var snd = sim.LastSound;
        if (snd.Kind == VillaSignKind.None) return;
        double age = sim.Time - snd.Time;
        if (age < 0 || age > 3.2) return;
        float alpha = (float)Math.Clamp(1.0 - age / 3.2, 0.0, 1.0) * (float)Math.Clamp(snd.Loudness + 0.25, 0.45, 1.0);
        var col = snd.Kind == VillaSignKind.DoorSlam ? new Color(1.0f, 0.56f, 0.44f, alpha)
                : snd.Kind == VillaSignKind.LampBlowout ? new Color(1.0f, 0.80f, 0.42f, alpha)
                : new Color(0.68f, 0.92f, 1.0f, alpha);

        int vert = sim.LastSoundVertical; // -1 below, 0 same floor, +1 above
        float rx = snd.Pan < -0.10 ? 72f : snd.Pan > 0.10 ? BaseW - 72f : BaseW * 0.5f;
        float ry = vert > 0 ? TopBarH + 54f : vert < 0 ? BaseH - 58f : BaseH * 0.52f;
        if (vert != 0 && Math.Abs(snd.Pan) > 0.14)
            rx = snd.Pan < 0 ? BaseW * 0.26f : BaseW * 0.74f;

        float r = 22f + (float)age * 36f;
        canvas.DrawArc(new Vector2(rx, ry), r, 0, (float)(Math.PI * 2.0), 24, col, 3.0f);
        canvas.DrawArc(new Vector2(rx, ry), r * 0.58f, 0, (float)(Math.PI * 2.0), 20, new Color(col.R, col.G, col.B, col.A * 0.65f), 2.0f);

        string sym = (vert, snd.Pan < -0.10, snd.Pan > 0.10) switch
        {
            (> 0, true, false) => "↖ ♪",
            (> 0, false, true) => "♪ ↗",
            (> 0, _, _) => "▲ ♪",
            (< 0, true, false) => "↙ ♪",
            (< 0, false, true) => "♪ ↘",
            (< 0, _, _) => "▼ ♪",
            (0, true, false) => "◄ ♪",
            (0, false, true) => "♪ ►",
            _ => "● ♪"
        };
        canvas.DrawString(ThemeDB.FallbackFont, new Vector2(rx - 20f, ry + 7f), sym, HorizontalAlignment.Left, -1, 20, col);

        // Readable German directional audio pill at bottom-center so sound locating works on speakers & headphones alike!
        if (!string.IsNullOrEmpty(sim.LastSoundLabelDe))
        {
            string lbl = sim.LastSoundLabelDe;
            float w = Math.Clamp(lbl.Length * 9.2f + 32f, 240f, 520f);
            var pill = new Rect2((BaseW - w) * 0.5f, BaseH - 50f, w, 34f);
            canvas.DrawRect(pill, new Color(0.05f, 0.07f, 0.11f, 0.88f * alpha), true);
            canvas.DrawRect(pill, col, false, 1.8f);
            canvas.DrawString(ThemeDB.FallbackFont, pill.Position + new Vector2(14f, 23f), lbl, HorizontalAlignment.Left, -1, 16, new Color(0.95f, 0.96f, 1.0f, alpha));
        }
    }

    private void DrawGermanHelpCard(CanvasItem canvas)
    {
        if (!showHelpCard)
        {
            var pill = new Rect2(BaseW - 220f, TopBarH + 14f, 200f, 32f);
            canvas.DrawRect(pill, new Color(0.06f, 0.07f, 0.11f, 0.82f), true);
            canvas.DrawRect(pill, new Color(0.55f, 0.60f, 0.68f, 0.85f), false, 1.5f);
            canvas.DrawString(ThemeDB.FallbackFont, pill.Position + new Vector2(12f, 22f), "[H] Hilfe  [Tab] Karte", HorizontalAlignment.Left, -1, 15, new Color(0.90f, 0.92f, 0.96f));
            return;
        }

        int active = sim.GhostPhase == VillaGhostPhase.TrappedTugOfWar ? 4
            : sim.Spots.Any(s => s.HasTrap) ? 3
            : (sim.Player1.InstrumentHeld && sim.ThermometerStep >= 3) ? 2 : 1;

        var card = new Rect2(BaseW - 446f, TopBarH + 14f, 426f, 154f);
        canvas.DrawRect(card, new Color(0.055f, 0.065f, 0.10f, 0.86f), true);
        canvas.DrawRect(card, new Color(0.84f, 0.74f, 0.44f, 0.88f), false, 1.8f);
        canvas.DrawString(ThemeDB.FallbackFont, card.Position + new Vector2(14f, 24f), "SO FÄNGST DU DEN GEIST", HorizontalAlignment.Left, -1, 15, new Color(1.0f, 0.90f, 0.54f));
        canvas.DrawString(ThemeDB.FallbackFont, card.Position + new Vector2(card.Size.X - 82f, 24f), "[H] zu", HorizontalAlignment.Left, -1, 14, new Color(0.68f, 0.72f, 0.80f));

        string[] steps =
        [
            "1. Rechtsklick halten — Geist horchen & finden",
            "2. [E] am NACHBAR-Versteck — Falle stellen",
            "3. Auf ANDERE Seite gehen — Linksklick scheucht",
            "4. Zugeschnappt! Linksklick halten & gegenhalten"
        ];
        for (int i = 0; i < steps.Length; i++)
        {
            bool cur = (i + 1) == active;
            float y = card.Position.Y + 54f + i * 25f;
            if (cur) canvas.DrawRect(new Rect2(card.Position.X + 8f, y - 17f, card.Size.X - 16f, 23f), new Color(1.0f, 0.86f, 0.36f, 0.18f), true);
            canvas.DrawString(ThemeDB.FallbackFont, new Vector2(card.Position.X + 14f, y), (cur ? "▸ " : "  ") + steps[i],
                HorizontalAlignment.Left, -1, 15, cur ? new Color(1.0f, 0.96f, 0.76f) : new Color(0.80f, 0.84f, 0.90f));
        }
    }

    private void DrawOldHouseMap(CanvasItem canvas)
    {
        canvas.DrawRect(new Rect2(0, TopBarH, BaseW, BaseH - TopBarH), new Color(0.02f, 0.03f, 0.05f, 0.65f), true);
        var paper = new Rect2(BaseW * 0.5f - 460f, BaseH * 0.5f - 280f, 920f, 560f);
        // Aged sepia architectural parchment!
        canvas.DrawRect(paper, new Color(0.92f, 0.86f, 0.72f, 0.97f), true);
        canvas.DrawRect(paper, new Color(0.42f, 0.28f, 0.16f), false, 4f);
        canvas.DrawString(ThemeDB.FallbackFont, paper.Position + new Vector2(32f, 44f), "HAUSKARTE DER SPUKVILLA  (Tab zum Schließen)", HorizontalAlignment.Left, -1, 24, new Color(0.18f, 0.12f, 0.08f));

        // Draw each room box on the cutaway grid (NEVER shows the ghost!)
        float cellW = 340f, cellH = 165f;
        float ox = paper.Position.X + 110f;
        float oyTop = paper.Position.Y + 95f;

        Vector2 RoomCenter(int id)
        {
            var r = sim.Rooms[id];
            float rx = ox + r.MapX * (cellW + 50f) + cellW * 0.5f;
            float ry = oyTop + (2 - r.MapY) * (cellH + 45f) + cellH * 0.5f;
            return new Vector2(rx, ry);
        }

        // Draw links (doors, stairs, discovered secret passages)
        foreach (var l in sim.Links)
        {
            if (l.Kind == "SecretPassage" && !l.IsOpen) continue;
            var a = RoomCenter(l.RoomA);
            var b = RoomCenter(l.RoomB);
            var col = l.Kind == "SecretPassage" ? new Color(0.16f, 0.52f, 0.28f)
                    : l.Kind == "Stairs" ? new Color(0.38f, 0.26f, 0.16f)
                    : (l.IsOpen ? new Color(0.22f, 0.55f, 0.24f) : new Color(0.68f, 0.24f, 0.20f));
            canvas.DrawLine(a, b, col, l.Kind == "SecretPassage" ? 4f : 6f);
        }

        foreach (var r in sim.Rooms)
        {
            var c = RoomCenter(r.Id);
            var box = new Rect2(c.X - cellW * 0.5f, c.Y - cellH * 0.5f, cellW, cellH);
            bool visited = sim.VisitedRooms[r.Id];
            canvas.DrawRect(box, visited ? new Color(0.96f, 0.92f, 0.82f) : new Color(0.80f, 0.74f, 0.62f), true);
            canvas.DrawRect(box, new Color(0.24f, 0.16f, 0.10f), false, 3f);

            string title = visited ? r.NameDe : "??? (noch unentdeckt)";
            canvas.DrawString(ThemeDB.FallbackFont, box.Position + new Vector2(14f, 30f), title, HorizontalAlignment.Left, -1, 19, new Color(0.16f, 0.11f, 0.08f));

            if (visited)
            {
                int lit = sim.Lamps.Count(l => l.RoomId == r.Id && l.Lit);
                int traps = sim.Spots.Count(s => s.RoomId == r.Id && s.HasTrap);
                string info = $"Lampen: {lit}/{r.Lamps.Length}   Fallen: {traps}" + (sim.CollectedStars[r.Id] ? "   ★" : "");
                canvas.DrawString(ThemeDB.FallbackFont, box.Position + new Vector2(14f, 60f), info, HorizontalAlignment.Left, -1, 15, new Color(0.32f, 0.24f, 0.16f));

                // Draw armed traps on map
                foreach (var s in sim.Spots.Where(sp => sp.RoomId == r.Id && sp.HasTrap))
                {
                    float tx = box.Position.X + (float)(s.X / sim.Layout.RoomWidth) * box.Size.X;
                    canvas.DrawCircle(new Vector2(tx, box.End.Y - 26f), 10f, new Color(0.88f, 0.64f, 0.10f));
                    canvas.DrawString(ThemeDB.FallbackFont, new Vector2(tx - 6f, box.End.Y - 21f), "F", HorizontalAlignment.Left, -1, 14, new Color(0.12f, 0.08f, 0.04f));
                }
            }

            // Draw both children on the map!
            if (sim.Player1.RoomId == r.Id)
            {
                float px = box.Position.X + (float)(sim.Player1.X / sim.Layout.RoomWidth) * box.Size.X;
                canvas.DrawCircle(new Vector2(px, box.End.Y - 52f), 13f, new Color(0.86f, 0.56f, 0.16f));
                canvas.DrawString(ThemeDB.FallbackFont, new Vector2(px - 5f, box.End.Y - 46f), "1", HorizontalAlignment.Left, -1, 16, Colors.White);
            }
            if (sim.Player2.RoomId == r.Id)
            {
                float px = box.Position.X + (float)(sim.Player2.X / sim.Layout.RoomWidth) * box.Size.X;
                canvas.DrawCircle(new Vector2(px, box.End.Y - 52f), 13f, new Color(0.22f, 0.48f, 0.66f));
                canvas.DrawString(ThemeDB.FallbackFont, new Vector2(px - 5f, box.End.Y - 46f), "2", HorizontalAlignment.Left, -1, 16, Colors.White);
            }
        }

        canvas.DrawString(ThemeDB.FallbackFont, new Vector2(paper.Position.X + 32f, paper.End.Y - 22f),
            "Legende:  1/2 = Geisterjäger   F = Falle   Grün = offene Tür / Geheimgang   Rot = geschlossene Tür   (Geist bleibt unsichtbar!)",
            HorizontalAlignment.Left, -1, 14, new Color(0.28f, 0.20f, 0.14f));
    }

    private void DrawGhostAlbumVictory(CanvasItem canvas)
    {
        canvas.DrawRect(new Rect2(0, TopBarH, BaseW, BaseH - TopBarH), new Color(0.02f, 0.03f, 0.06f, 0.62f), true);
        var page = new Rect2(BaseW * 0.5f - 380f, BaseH * 0.5f - 230f, 760f, 460f);
        canvas.DrawRect(page, new Color(0.95f, 0.90f, 0.78f, 0.98f), true);
        canvas.DrawRect(page, new Color(0.76f, 0.58f, 0.24f), false, 4f);

        canvas.DrawString(ThemeDB.FallbackFont, page.Position + new Vector2(36f, 52f), $"GEISTER-ALBUM · NACHT {sim.CurrentNight.NightNumber}", HorizontalAlignment.Left, -1, 26, new Color(0.22f, 0.14f, 0.08f));
        var gTex = art.Get("ghost_" + sim.CurrentNight.GhostKey) ?? art.Get("ghost_dustwick");
        if (gTex != null)
            canvas.DrawTextureRect(gTex, new Rect2(page.Position.X + 52f, page.Position.Y + 95f, 180f, 210f), false);

        canvas.DrawString(ThemeDB.FallbackFont, page.Position + new Vector2(268f, 145f), sim.CurrentNight.GhostNameDe, HorizontalAlignment.Left, -1, 32, new Color(0.16f, 0.22f, 0.34f));
        canvas.DrawString(ThemeDB.FallbackFont, page.Position + new Vector2(268f, 195f), sim.CurrentNight.AlbumQuoteDe, HorizontalAlignment.Left, 450f, 20, new Color(0.24f, 0.18f, 0.14f));
        int stars = sim.CollectedStars.Count(x => x);
        canvas.DrawString(ThemeDB.FallbackFont, page.Position + new Vector2(268f, 285f), $"Zeit: {sim.Time:F0} s   ·   Sterne: ★ {stars}/{sim.Rooms.Length}", HorizontalAlignment.Left, -1, 20, new Color(0.46f, 0.32f, 0.12f));
        canvas.DrawString(ThemeDB.FallbackFont, page.Position + new Vector2(268f, 345f), "Der Weihnachtsbaum in der Halle leuchtet heller!", HorizontalAlignment.Left, -1, 18, new Color(0.18f, 0.44f, 0.24f));

        var btn = new Rect2(BaseW * 0.5f - 190f, page.End.Y - 68f, 380f, 44f);
        canvas.DrawRect(btn, new Color(0.18f, 0.36f, 0.24f), true);
        canvas.DrawString(ThemeDB.FallbackFont, btn.Position + new Vector2(36f, 29f), "Noch einmal spielen  [R / Leertaste]", HorizontalAlignment.Left, -1, 20, Colors.White);
    }

    private void DrawMildLossOverlay(CanvasItem canvas)
    {
        canvas.DrawRect(new Rect2(0, TopBarH, BaseW, BaseH - TopBarH), new Color(0.02f, 0.03f, 0.07f, 0.72f), true);
        var card = new Rect2(BaseW * 0.5f - 340f, BaseH * 0.5f - 140f, 680f, 280f);
        canvas.DrawRect(card, new Color(0.09f, 0.11f, 0.16f, 0.96f), true);
        canvas.DrawRect(card, new Color(0.92f, 0.78f, 0.42f), false, 3f);

        canvas.DrawString(ThemeDB.FallbackFont, card.Position + new Vector2(40f, 68f), "Fast geschafft!", HorizontalAlignment.Left, -1, 34, new Color(1.0f, 0.90f, 0.54f));
        canvas.DrawString(ThemeDB.FallbackFont, card.Position + new Vector2(40f, 122f), "Die Laternen sind ausgegangen — aber beim nächsten Versuch\nbekommt ihr einen Extra-Tipp von eurem Partner!", HorizontalAlignment.Left, -1, 20, new Color(0.88f, 0.90f, 0.96f));
        canvas.DrawString(ThemeDB.FallbackFont, card.Position + new Vector2(40f, 224f), "Drücke [R] oder [Leertaste] für den nächsten Versuch!", HorizontalAlignment.Left, -1, 22, new Color(0.70f, 0.94f, 0.76f));
    }

    private sealed partial class PaneCanvas : Control
    {
        public event Action<CanvasItem>? OnDraw;
        public override void _Draw() => OnDraw?.Invoke(this);
    }

    private sealed partial class HudOverlayCanvas : Control
    {
        public event Action<CanvasItem>? OnDraw;
        public override void _Draw() => OnDraw?.Invoke(this);
    }
}
