using System.Diagnostics;
using Godot;
using LanternLane.Hunt.Core;

namespace LanternLane.Hunt.Godot;

/// <summary>
/// Villa Hunt v2 (grey test) Godot 4.8 .NET host.
/// Plays alongside v1 (switchable via Esc pause menu) with diagonal W/S stairs,
/// 2 purposeful jump spots (broken floorboards & climbable trunk under high lamp),
/// light-blocking open/close room doors (ghost passes & audibly slams),
/// 2 looping back rooms (W), 1 unlatchable trapdoor, and 2 slide-aside secret passages (1.5 s).
/// </summary>
public sealed partial class VillaV2GameRoot : Node2D
{
    private const float BaseW = 1920f;
    private const float BaseH = 1080f;
    private const float TopBarH = 68f;

    private VillaV2Simulation sim = null!;
    private VillaExteriorState exterior = null!;
    private readonly VillaExteriorRenderer exteriorRenderer = new();
    private bool inExterior = true;
    private double interiorFadeInTimer;
    private VillaV2ControlsConfig controls = null!;
    private VillaV2InputLayer inputLayer = null!;
    private VillaAudio audio = null!;
    private readonly VillaListeningTest listeningTest = new();

    private double accumulator;
    private double interpAlpha = 1.0;
    private bool paused;
    private bool showDebug;
    private bool showCatchGuide = true;
    private string toastText = "";
    private double toastTimer;
    private bool toastIsWarning;
    private VillaGhostPhase prevGhostPhase = VillaGhostPhase.Calm;
    private int currentSeed = 4012;

    // Camera / projection
    private float pxPerUnit = 68.0f;
    private float viewBottomY = 1044f;
    private double camCenterX = 14.0;
    private Vector2 mouseWorld = new(12f, 2f);

    // Performance metrics (hidden unless F3 or --debug)
    private double frameMsAvg = 16.67;
    private double frameMsWorst;
    private double lastClickToDrawMs;
    private long lastFrameTicks;
    private double fpsDisplay = 60.0;

    // Minimal Esc pause menu (includes All / Ghost / Room volume sliders & v1/v2 switch)
    private CanvasLayer pauseLayer = null!;

    // Headless verification modes
    private bool smokeTest;
    private string? smokeOutputPath;
    private bool perfCanary;
    private int perfFrames;
    private double perfSumMs, perfMaxMs, perfStepSumMs, perfStepMaxMs, perfClickSumMs;
    private int perfClickSamples;
    private string? captureDir;
    private int capturePhase;
    private string? recordDir;
    private int recordTick;
    private int recordSavedFrames;
    private int recordStride = 3; // 20 fps PNG sequence
    private double recordMinSec;
    private double recordPostCatchTimer;
    private readonly List<short> recordStereoPcm = new();
    private double recordSampleFrac;
    private readonly float[] recordMixScratch = new float[512 * 2];
    private readonly List<string> captureLog = new();
    private bool exitPending;

    // Instrument-only recorder bot state (strictly VillaV2SensorView!)
    private double[] botScores = Array.Empty<double>();
    private double botLastSoundTime = -1;
    private double botListenUntil;
    private int botState;
    private int botTargetGhostSpot = -1;
    private int botTrapSpot = -1;
    private double botApproachX;
    private double botFrightCooldown;
    private double botStateTimer;

    public override void _Ready()
    {
        controls = VillaV2ControlsConfig.Load();
        inputLayer = new VillaV2InputLayer(controls);
        audio = new VillaAudio();
        AddChild(audio);

        ParseArgs();
        sim = new VillaV2Simulation(seed: currentSeed);
        exterior = new VillaExteriorState(seed: currentSeed, settings: sim.Settings);
        ManorUi.Init();
        var art = new ManorArtLibrary();
        art.LoadAll();
        exteriorRenderer.LoadAssets(art);
        inExterior = true;
        interiorFadeInTimer = 0.0;
        audio.ResetAudio(currentSeed);
        InitLayout();
        BuildPauseMenu();
        ResetRecorderBot();

        camCenterX = ClampCamX(sim.Player1.X);
        lastFrameTicks = Stopwatch.GetTimestamp();
        DisplayServer.WindowSetTitle("Lantern Lane — Villa Hunt v2");
    }

    private void ParseArgs()
    {
        foreach (string arg in OS.GetCmdlineUserArgs())
        {
            if (arg == "--debug") showDebug = true;
            else if (arg == "--perf-canary") perfCanary = true;
            else if (arg == "--smoke-test") smokeTest = true;
            else if (arg.StartsWith("--smoke-test=", StringComparison.Ordinal)) { smokeTest = true; smokeOutputPath = arg[13..]; }
            else if (arg.StartsWith("--seed=", StringComparison.Ordinal) && int.TryParse(arg[7..], out int s)) currentSeed = s;
            else if (arg.StartsWith("--capture-villa-v2=", StringComparison.Ordinal)) captureDir = arg[19..];
            else if (arg.StartsWith("--record-villa-v2=", StringComparison.Ordinal)) recordDir = arg[18..];
            else if (arg.StartsWith("--record-stride=", StringComparison.Ordinal) && int.TryParse(arg[16..], out int st)) recordStride = Math.Max(1, st);
            else if (arg.StartsWith("--record-min-sec=", StringComparison.Ordinal) && double.TryParse(arg[17..], System.Globalization.CultureInfo.InvariantCulture, out double ms)) recordMinSec = Math.Max(0.0, ms);
        }
    }

    private void InitLayout()
    {
        float availW = BaseW;
        float availH = BaseH - TopBarH - 28f;
        pxPerUnit = Math.Min(availW / (float)sim.Settings.CameraWidthUnits, availH / (float)sim.Room.Height);
        float worldH = (float)sim.Room.Height * pxPerUnit;
        viewBottomY = TopBarH + (BaseH - TopBarH + worldH) * 0.5f;
    }

    private double ClampCamX(double cx)
    {
        if (sim.Player1.Layer != 0)
        {
            var br = GetBackRoom(sim.Player1.Layer);
            return br.Width * 0.5;
        }
        double halfView = (BaseW / pxPerUnit) * 0.5;
        return Math.Clamp(cx, halfView, Math.Max(halfView, sim.Room.TotalWidth - halfView));
    }

    private BackRoomData GetBackRoom(int layer) =>
        sim.Room.BackRooms.First(b => b.Id == layer);

    private Vector2 ToScreen(double wx, double wy) =>
        new(BaseW * 0.5f + (float)(wx - camCenterX) * pxPerUnit, viewBottomY - (float)wy * pxPerUnit);

    private Vector2 ToWorld(Vector2 screen) =>
        new((float)camCenterX + (screen.X - BaseW * 0.5f) / pxPerUnit, (viewBottomY - screen.Y) / pxPerUnit);

    private void BuildPauseMenu()
    {
        pauseLayer = new CanvasLayer { Layer = 10, Visible = false };
        AddChild(pauseLayer);

        pauseLayer.AddChild(new ColorRect { Color = new Color(0.02f, 0.025f, 0.035f, 0.75f), AnchorRight = 1f, AnchorBottom = 1f });
        var center = new CenterContainer { AnchorRight = 1f, AnchorBottom = 1f };
        pauseLayer.AddChild(center);

        var card = new PanelContainer { CustomMinimumSize = new Vector2(420, 0) };
        card.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.13f, 0.14f, 0.16f, 0.96f),
            BorderColor = new Color(0.46f, 0.48f, 0.52f, 1f),
            BorderWidthLeft = 2, BorderWidthRight = 2, BorderWidthTop = 2, BorderWidthBottom = 2,
            CornerRadiusTopLeft = 10, CornerRadiusTopRight = 10, CornerRadiusBottomLeft = 10, CornerRadiusBottomRight = 10,
            ContentMarginLeft = 28, ContentMarginRight = 28, ContentMarginTop = 24, ContentMarginBottom = 24
        });
        center.AddChild(card);

        var vb = new VBoxContainer();
        vb.AddThemeConstantOverride("separation", 10);
        card.AddChild(vb);

        var title = new Label { Text = "VILLA HUNT v2", HorizontalAlignment = HorizontalAlignment.Center };
        title.AddThemeFontSizeOverride("font_size", 26);
        vb.AddChild(title);

        vb.AddChild(MakePauseButton("Resume (Esc)", () => SetPaused(false)));
        vb.AddChild(MakePauseButton("Restart (R)", RestartRun));
        vb.AddChild(MakePauseButton("Listening Test (F4)", StartListeningTest));
        vb.AddChild(MakePauseButton("Switch to Villa v1", () => GetTree().ChangeSceneToFile("res://Scenes/VillaMain.tscn")));
        vb.AddChild(MakePauseButton("Fullscreen (F11)", ToggleFullscreen));

        // Volume sliders: All, Ghost, Room
        var volHdr = new Label { Text = "Volume", HorizontalAlignment = HorizontalAlignment.Center };
        volHdr.AddThemeFontSizeOverride("font_size", 18);
        vb.AddChild(volHdr);
        vb.AddChild(MakeVolumeSlider("All", audio.Engine.MasterVolume, v => audio.Engine.MasterVolume = v));
        vb.AddChild(MakeVolumeSlider("Ghost", audio.Engine.GhostVolume, v => audio.Engine.GhostVolume = v));
        vb.AddChild(MakeVolumeSlider("Room", audio.Engine.RoomVolume, v => audio.Engine.RoomVolume = v));

        vb.AddChild(MakePauseButton("Quit", () => GetTree().Quit()));
    }

    private static HBoxContainer MakeVolumeSlider(string label, double initial, Action<double> onChanged)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 10);
        var lbl = new Label { Text = label, CustomMinimumSize = new Vector2(76, 0) };
        lbl.AddThemeFontSizeOverride("font_size", 18);
        var valLbl = new Label { Text = $"{Math.Round(initial * 100)}%", CustomMinimumSize = new Vector2(52, 0), HorizontalAlignment = HorizontalAlignment.Right };
        valLbl.AddThemeFontSizeOverride("font_size", 17);
        var slider = new HSlider { MinValue = 0.0, MaxValue = 1.0, Step = 0.05, Value = initial, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        slider.ValueChanged += v => { onChanged(v); valLbl.Text = $"{Math.Round(v * 100)}%"; };
        row.AddChild(lbl);
        row.AddChild(slider);
        row.AddChild(valLbl);
        return row;
    }

    private static Button MakePauseButton(string text, Action onClick)
    {
        var b = new Button { Text = text, CustomMinimumSize = new Vector2(0, 44) };
        b.AddThemeFontSizeOverride("font_size", 20);
        b.Pressed += onClick;
        return b;
    }

    private void StartListeningTest()
    {
        SetPaused(false);
        listeningTest.Start(sim, audio);
    }

    private void SetPaused(bool value)
    {
        paused = value;
        pauseLayer.Visible = paused;
        if (paused) inputLayer.ClearLatches();
    }

    private void RestartRun()
    {
        currentSeed = (currentSeed + 1) & 0x7FFF;
        sim.Reset(currentSeed);
        exterior.Reset(currentSeed);
        inExterior = true;
        interiorFadeInTimer = 0.0;
        toastText = "";
        toastTimer = 0.0;
        prevGhostPhase = VillaGhostPhase.Calm;
        audio.ResetAudio(currentSeed);
        inputLayer.ResetMatchState();
        accumulator = 0;
        interpAlpha = 1.0;
        camCenterX = ClampCamX(sim.Player1.X);
        SetPaused(false);
    }

    private void ToggleFullscreen()
    {
        var mode = DisplayServer.WindowGetMode();
        if (mode == DisplayServer.WindowMode.Fullscreen || mode == DisplayServer.WindowMode.ExclusiveFullscreen)
            DisplayServer.WindowSetMode(DisplayServer.WindowMode.Windowed);
        else
            DisplayServer.WindowSetMode(DisplayServer.WindowMode.Fullscreen);
    }

    public override void _Input(InputEvent @event)
    {
        if (smokeTest || perfCanary || captureDir != null || recordDir != null) return;

        if (@event is InputEventKey ke && ke.Pressed && !ke.Echo && ke.Keycode == Key.F4)
        {
            if (listeningTest.IsActive)
            {
                listeningTest.Cancel();
                sim.Reset(currentSeed);
                audio.ResetAudio(currentSeed);
            }
            else
            {
                StartListeningTest();
            }
            return;
        }

        if (listeningTest.IsActive)
        {
            if (@event is InputEventKey lke)
            {
                listeningTest.HandleKey(lke, sim, audio);
                if (!listeningTest.IsActive)
                {
                    sim.Reset(currentSeed);
                    audio.ResetAudio(currentSeed);
                    return;
                }
            }
            if (listeningTest.CurrentStage == VillaListeningTest.Stage.PartBPlay)
                inputLayer.HandleEvent(@event);
            return;
        }

        if (!inExterior && !paused && @event is InputEventKey hke && hke.Pressed && !hke.Echo && hke.Keycode == Key.H)
        {
            showCatchGuide = !showCatchGuide;
            return;
        }

        inputLayer.HandleEvent(@event);

        if (inputLayer.FullscreenRequested) { inputLayer.FullscreenRequested = false; ToggleFullscreen(); }
        if (inputLayer.PauseRequested) { inputLayer.PauseRequested = false; SetPaused(!paused); }
        if (inputLayer.RestartRequested) { inputLayer.RestartRequested = false; RestartRun(); }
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

        if (smokeTest)
        {
            // Verify exterior forest approach + front door entry
            for (int i = 0; i < 400 && !exterior.EnteredVilla; i++)
            {
                var extIn = new VillaV2FrameInput(
                    new VillaV2PlayerInput(
                        MoveX: exterior.NearDoor ? 0.0 : 1.0,
                        AimX: VillaExteriorState.DoorX,
                        AimY: 2.5,
                        HasAim: true,
                        UsePressed: exterior.NearDoor && !exterior.EnteringDoor),
                    default);
                exterior.StepFixed(extIn);
                audio.StepSimulationAudio(exterior.BuildSoundFrameState());
            }

            // Verify interior Villa Hunt v2 simulation + 32-voice spatial audio
            double stepSum = 0;
            for (int i = 0; i < 30; i++)
            {
                sim.StepFixed(new VillaV2FrameInput(
                    new VillaV2PlayerInput(MoveX: 1.0, AimX: 12.0, AimY: 2.0, HasAim: true, BeamHeld: true, InstrumentHeld: true),
                    default));
                audio.StepSimulationAudio(sim.BuildSoundFrameState());
                stepSum += sim.LastStepMs;
            }
            string msg = $"SMOKE_OK villa_v2 ticks={sim.Tick} spots={sim.Spots.Length} doors={sim.Doors.Length} backRooms={sim.Room.BackRooms.Length} secrets={sim.SecretPassages.Length} visVerts={sim.CurrentVisibility.VertexCount} loadedClips={audio.LoadedClips} maxVoices={VillaSoundEngine.MaxVoices} exteriorArtLoaded={(exteriorRenderer.BackdropLoaded ? 1 : 0)} exteriorEntered={(exterior.EnteredVilla ? 1 : 0)} avgStepMs={stepSum / 30.0:F3} controls={controls.SourcePath}";
            Console.WriteLine(msg);
            if (!string.IsNullOrEmpty(smokeOutputPath))
                System.IO.File.WriteAllText(smokeOutputPath, msg + System.Environment.NewLine);
            exitPending = true;
            GetTree().Quit(0);
            return;
        }

        if (perfCanary)
        {
            inExterior = false;
            StepPerfCanary(delta, frameMs);
            QueueRedraw();
            return;
        }

        if (captureDir != null)
        {
            StepCaptureMode();
            QueueRedraw();
            return;
        }

        if (recordDir != null)
        {
            StepRecordMode();
            QueueRedraw();
            return;
        }

        if (listeningTest.IsActive)
        {
            double clamped = Math.Clamp(delta, 0.0, 0.1);
            accumulator += clamped;
            double fixedDt = sim.Settings.FixedDt;
            int safety = 0;
            while (accumulator >= fixedDt && safety < 8)
            {
                var frameInput = listeningTest.CurrentStage == VillaListeningTest.Stage.PartBPlay
                    ? inputLayer.ConsumeFixedStepInput(sim.Player1.X + 8.0, sim.Player1.Y + 1.0)
                    : default;
                listeningTest.StepFixed(fixedDt, sim, audio, frameInput);
                accumulator -= fixedDt;
                safety++;
            }
            QueueRedraw();
            return;
        }

        if (inputLayer.HasMouseMoved)
            mouseWorld = inExterior ? VillaExteriorRenderer.ToWorld(inputLayer.MouseScreenPos) : ToWorld(inputLayer.MouseScreenPos);

        if (!paused)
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
                        interiorFadeInTimer = 0.42;
                        camCenterX = ClampCamX(sim.Player1.X);
                        sim.RecomputeVisibility();
                    }
                }
                else
                {
                    sim.StepFixed(frameInput, computeRenderVisibility: false);
                    audio.StepSimulationAudio(sim.BuildSoundFrameState());
                    UpdateCatchFeedbackToast(fixedDt);
                }
                accumulator -= fixedDt;
                safety++;
            }
            if (!inExterior)
            {
                sim.RecomputeVisibility();
                if (interiorFadeInTimer > 0.0)
                    interiorFadeInTimer = Math.Max(0.0, interiorFadeInTimer - clamped);
            }
            interpAlpha = Math.Clamp(accumulator / fixedDt, 0.0, 1.0);
        }

        if (!inExterior)
            UpdateCamera(delta);
        QueueRedraw();

        if (inputLayer.PendingInputLatencyMeasure)
        {
            lastClickToDrawMs = (Stopwatch.GetTimestamp() - inputLayer.LastInputTimestampTicks) * 1000.0 / Stopwatch.Frequency;
            inputLayer.PendingInputLatencyMeasure = false;
        }
    }

    private void UpdateCatchFeedbackToast(double dt)
    {
        if (toastTimer > 0.0) toastTimer = Math.Max(0.0, toastTimer - dt);

        int ev = 0;
        foreach (var ae in sim.TickAudioEvents) ev |= ae.EventBit;
        if ((ev & VillaV2Simulation.EventTrapSet) != 0)
        {
            toastText = "Trap armed! Go to the OTHER side of the ghost and hold LMB to drive it into this trap.";
            toastIsWarning = false;
            toastTimer = 5.0;
        }
        else if ((ev & VillaV2Simulation.EventTrapSnap) != 0)
        {
            toastText = "TRAP SNAPPED! Hold LMB on the ghost for 12 s and walk AGAINST its lunge (A / D)!";
            toastIsWarning = false;
            toastTimer = 5.0;
        }
        else if ((ev & VillaV2Simulation.EventFlameLost) != 0)
        {
            if (prevGhostPhase == VillaGhostPhase.TrappedTugOfWar)
            {
                toastText = "It broke free! Keep the narrow beam (LMB) continuously on the ghost (max 0.8 s gap).";
                toastIsWarning = true;
                toastTimer = 5.5;
            }
            else if (prevGhostPhase == VillaGhostPhase.Fleeing)
            {
                toastText = "Missed — it fled to an untrapped spot! Trap the NEXT spot first, then shine LMB from the other side.";
                toastIsWarning = true;
                toastTimer = 6.0;
            }
        }
        else if ((ev & VillaV2Simulation.EventGhostCaught) != 0)
        {
            toastText = "Ghost caught! Press R for a new round.";
            toastIsWarning = false;
            toastTimer = 6.0;
            showCatchGuide = false;
        }

        prevGhostPhase = sim.GhostPhase;
    }

    private void UpdateCamera(double delta)
    {
        if (sim.Player1.Layer != 0)
        {
            camCenterX = GetBackRoom(sim.Player1.Layer).Width * 0.5;
            return;
        }
        double p1x = LerpLayer(sim.PrevP1Layer, sim.PrevP1X, sim.Player1.Layer, sim.Player1.X, interpAlpha);
        double targetX = p1x;
        if (sim.Player2Active && sim.Player2.Layer == 0)
        {
            double p2x = LerpLayer(sim.PrevP2Layer, sim.PrevP2X, sim.Player2.Layer, sim.Player2.X, interpAlpha);
            targetX = (p1x + p2x) * 0.5;
        }
        double desired = ClampCamX(targetX);
        double k = Math.Clamp(delta * 8.5, 0.05, 1.0);
        camCenterX = camCenterX + (desired - camCenterX) * k;
    }

    private static double Lerp(double a, double b, double t) => a + (b - a) * t;
    private static double LerpLayer(int prevLayer, double prevVal, int curLayer, double curVal, double t) =>
        prevLayer == curLayer ? prevVal + (curVal - prevVal) * t : curVal;

    // -------------------------------------------------------------------------
    // Headless perf canary, screenshot capture, and full-round recorder
    // -------------------------------------------------------------------------

    private void StepPerfCanary(double delta, double frameMs)
    {
        perfFrames++;
        long clickStart = Stopwatch.GetTimestamp();
        double angle = perfFrames * 0.04;
        var inp = new VillaV2FrameInput(
            new VillaV2PlayerInput(
                MoveX: Math.Sin(perfFrames * 0.025) > 0 ? 1.0 : -1.0,
                AimX: sim.Player1.X + Math.Cos(angle) * 10.0,
                AimY: sim.Player1.Y + 1.2 + Math.Sin(angle) * 3.0,
                HasAim: true,
                BeamHeld: (perfFrames % 90) < 55,
                InstrumentHeld: (perfFrames % 90) >= 55),
            default);
        sim.StepFixed(inp, computeRenderVisibility: true);
        interpAlpha = 1.0;
        UpdateCamera(delta);

        if (perfFrames > 20)
        {
            perfSumMs += frameMs;
            if (frameMs > perfMaxMs) perfMaxMs = frameMs;
            perfStepSumMs += sim.LastStepMs;
            if (sim.LastStepMs > perfStepMaxMs) perfStepMaxMs = sim.LastStepMs;
            if (perfFrames % 10 == 0)
            {
                perfClickSumMs += (Stopwatch.GetTimestamp() - clickStart) * 1000.0 / Stopwatch.Frequency;
                perfClickSamples++;
            }
        }

        if (perfFrames >= 620)
        {
            int n = perfFrames - 20;
            double avgFrame = perfSumMs / n;
            double avgFps = 1000.0 / Math.Max(0.1, avgFrame);
            double avgStep = perfStepSumMs / n;
            double avgClick = perfClickSamples > 0 ? perfClickSumMs / perfClickSamples : 0;
            Console.WriteLine($"PERF_VILLA_V2_OK frames={n} avgFps={avgFps:F1} avgFrameMs={avgFrame:F2} worstFrameMs={perfMaxMs:F2} avgStepMs={avgStep:F3} worstStepMs={perfStepMaxMs:F3} clickToDrawMs={avgClick:F3}");
            exitPending = true;
            GetTree().Quit(0);
        }
    }

    private void StepCaptureMode()
    {
        System.IO.Directory.CreateDirectory(captureDir!);
        capturePhase++;

        if (capturePhase == 2)
        {
            // Shot 0a: Nocturnal forest-sunken villa start (outside on mossy brick path, focused lantern beam on giant arched window!)
            exterior.Reset(4012);
            inExterior = true;
            for (int i = 0; i < 65; i++)
                exterior.StepFixed(new VillaV2FrameInput(
                    new VillaV2PlayerInput(MoveX: i < 42 ? 1.0 : 0.0, AimX: VillaExteriorState.WindowCenterX, AimY: VillaExteriorState.WindowCenterY, HasAim: true, BeamHeld: true),
                    default));
            interpAlpha = 1.0;
        }
        else if (capturePhase == 4)
        {
            SaveShot("v2_00a_exterior_forest_start.png");
            captureLog.Add($"shot0a: exterior p1=({exterior.Player1.X:F2},{exterior.Player1.Y:F2}) p2={exterior.Player2.X:F2} artLoaded={exteriorRenderer.BackdropLoaded}");

            // Shot 0b: At the stone steps & arched wooden front door with [E / W] Enter Villa prompt + instruments!
            for (int i = 0; i < 240 && !exterior.NearDoor; i++)
                exterior.StepFixed(new VillaV2FrameInput(
                    new VillaV2PlayerInput(MoveX: 1.0, AimX: VillaExteriorState.DoorX, AimY: 2.5, HasAim: true),
                    default));
            for (int i = 0; i < 70; i++)
                exterior.StepFixed(new VillaV2FrameInput(
                    new VillaV2PlayerInput(AimX: VillaExteriorState.DoorX, AimY: 2.8, HasAim: true, InstrumentHeld: true),
                    default));
            interpAlpha = 1.0;
        }
        else if (capturePhase == 6)
        {
            SaveShot("v2_00b_exterior_front_door.png");
            captureLog.Add($"shot0b: exterior nearDoor={exterior.NearDoor} p1={exterior.Player1.X:F2} p2={exterior.Player2.X:F2}");

            // Shot 1: Main villa interior — diagonal stair 0, closed Door 0 visibly blocking beam, scratched wardrobe (Secret 0), Thermometer + Ear bubble!
            inExterior = false;
            interiorFadeInTimer = 0.0;
            sim.Reset(4012);
            sim.Player1.Layer = 0; sim.Player1.X = 36.0; sim.Player1.Y = 0.0;
            sim.Player2.Layer = 0; sim.Player2.X = 32.0; sim.Player2.Y = 0.0;
            for (int i = 0; i < 75; i++)
                sim.StepFixed(new VillaV2FrameInput(
                    new VillaV2PlayerInput(AimX: 48.0, AimY: 1.5, HasAim: true, BeamHeld: true, InstrumentHeld: true),
                    default), computeRenderVisibility: i == 74);
            camCenterX = ClampCamX(35.0);
            interpAlpha = 1.0;
        }
        else if (capturePhase == 8)
        {
            SaveShot("v2_01_stairs_door_scratches.png");
            captureLog.Add($"shot1: door0Open={sim.Doors[0].IsOpen} visVerts={sim.CurrentVisibility.VertexCount} thermo={sim.ThermometerStep} ear={sim.EarReading}");

            // Shot 2: Inside Back Room B1 showing marked loop doors (R1 / R2) + partner!
            sim.Player1.Layer = 1; sim.Player1.X = 9.0; sim.Player1.Y = 0.0;
            sim.Player2.Layer = 1; sim.Player2.X = 14.0; sim.Player2.Y = 0.0;
            sim.BackRoomLampLit[0] = true;
            sim.StepFixed(new VillaV2FrameInput(
                new VillaV2PlayerInput(AimX: 18.0, AimY: 1.8, HasAim: true, BeamHeld: true, InstrumentHeld: true),
                default), computeRenderVisibility: true);
            camCenterX = ClampCamX(sim.Player1.X);
            interpAlpha = 1.0;
        }
        else if (capturePhase == 10)
        {
            SaveShot("v2_02_backroom_loop.png");
            captureLog.Add($"shot2: layer={sim.Player1.Layer} backRoom={GetBackRoom(1).Name}");

            // Shot 3: Slid-aside secret wardrobe (S1→) + trap snapped + tug-of-war + broken gap/trapdoor visible!
            sim.Reset(4012);
            sim.SecretPassages[0].Opened = true;
            sim.SecretPassages[0].SlideFraction = 1.0;
            sim.Doors[0].IsOpen = true;
            int gSpot = sim.CurrentSpotId;
            var gs = sim.Spots[gSpot];
            int trapSpotId = gs.Neighbors.FirstOrDefault(n => sim.Spots[n].Floor == gs.Floor);
            if (trapSpotId == 0 && !gs.Neighbors.Contains(0)) trapSpotId = gs.Neighbors[0];
            sim.Spots[trapSpotId].HasTrap = true;
            double approachX = sim.Spots[trapSpotId].X > gs.X ? Math.Max(3.0, gs.X - 6.0) : Math.Min(132.0, gs.X + 6.0);
            sim.Player1.Layer = 0; sim.Player1.X = approachX; sim.Player1.Y = gs.Y;
            sim.Player2.Layer = 0; sim.Player2.X = Math.Clamp(approachX - 2.5, 2.0, 132.0); sim.Player2.Y = gs.Y;
            for (int i = 0; i < 240; i++)
            {
                bool tug = sim.GhostPhase == VillaGhostPhase.TrappedTugOfWar;
                double aimX = tug ? sim.GhostX : gs.X;
                double aimY = tug ? sim.GhostY : gs.Y + 1.15;
                sim.StepFixed(new VillaV2FrameInput(
                    new VillaV2PlayerInput(AimX: aimX, AimY: aimY, HasAim: true, BeamHeld: true),
                    default), computeRenderVisibility: i == 239);
                if (tug && sim.TugProgressSec > 3.5 && sim.TugLungeState >= 1) break;
            }
            sim.RecomputeVisibility();
            camCenterX = ClampCamX((sim.Player1.X + sim.GhostX) * 0.5);
            interpAlpha = 1.0;
        }
        else if (capturePhase == 12)
        {
            SaveShot("v2_03_secret_open_tug.png");
            captureLog.Add($"shot3: phase={sim.GhostPhase} tug={sim.TugProgressSec:F2}s lunge={sim.TugLungeState}");

            // Shot 4: Pause menu showing Switch to Villa v1!
            SetPaused(true);
        }
        else if (capturePhase == 14)
        {
            SaveShot("v2_04_pause_sliders.png");
            captureLog.Add("shot4: pause menu with All/Ghost/Room volume sliders + Switch to Villa v1");
            SetPaused(false);
            listeningTest.Start(sim, audio);
        }
        else if (capturePhase == 16)
        {
            SaveShot("v2_05_listening_test_f4.png");
            captureLog.Add("shot5: F4 headphone listening test black screen");
            listeningTest.Cancel();
            System.IO.File.WriteAllLines(System.IO.Path.Combine(captureDir!, "capture_log.txt"), captureLog);
            Console.WriteLine("CAPTURE_VILLA_V2_OK");
            exitPending = true;
            GetTree().Quit(0);
        }
    }

    private void SaveShot(string filename)
    {
        var img = GetViewport().GetTexture().GetImage();
        img.SavePng(System.IO.Path.Combine(captureDir!, filename));
    }

    // -------------------------------------------------------------------------
    // Full-round recorder WITH SYNCHRONIZED STEREO AUDIO (VillaSoundMixer!)
    // -------------------------------------------------------------------------

    private void ResetRecorderBot()
    {
        botScores = new double[sim.Spots.Length];
        Array.Fill(botScores, 1.0);
        botLastSoundTime = -1;
        botListenUntil = 0;
        botState = 0;
        botTargetGhostSpot = -1;
        botTrapSpot = -1;
        botApproachX = 0;
        botFrightCooldown = 0;
        botStateTimer = 0;
    }

    private void StepRecordMode()
    {
        System.IO.Directory.CreateDirectory(recordDir!);
        int steps = Math.Max(1, recordStride);
        for (int s = 0; s < steps; s++)
        {
            if (inExterior)
            {
                // Walk from the forest clearing past the glowing arched window to the front door and enter!
                bool pauseAtWindow = exterior.Time >= 1.2 && exterior.Time < 2.6;
                bool focusWindow = exterior.Time >= 1.4 && exterior.Time < 2.5;
                double aimX = focusWindow ? VillaExteriorState.WindowCenterX : VillaExteriorState.DoorX;
                double aimY = focusWindow ? VillaExteriorState.WindowCenterY : 2.6;
                double mv = (pauseAtWindow || exterior.NearDoor) ? 0.0 : 1.0;
                bool openDoor = exterior.NearDoor && !exterior.EnteringDoor && exterior.Time >= 4.2;
                var extIn = new VillaV2FrameInput(
                    new VillaV2PlayerInput(MoveX: mv, AimX: aimX, AimY: aimY, HasAim: true, BeamHeld: focusWindow, UsePressed: openDoor),
                    default);
                exterior.StepFixed(extIn);
                audio.StepSimulationAudio(exterior.BuildSoundFrameState());
                if (exterior.EnteredVilla)
                {
                    inExterior = false;
                    interiorFadeInTimer = 0.42;
                    camCenterX = ClampCamX(sim.Player1.X);
                    sim.RecomputeVisibility();
                }
            }
            else
            {
                var p1 = ComputeRecorderBotInput();
                sim.StepFixed(new VillaV2FrameInput(p1, default), computeRenderVisibility: s == steps - 1);
                audio.StepSimulationAudio(sim.BuildSoundFrameState());
                if (interiorFadeInTimer > 0.0)
                    interiorFadeInTimer = Math.Max(0.0, interiorFadeInTimer - sim.Settings.FixedDt);
            }

            double exactSamples = VillaSoundMixer.SampleRate * sim.Settings.FixedDt + recordSampleFrac;
            int nFrames = (int)Math.Floor(exactSamples);
            recordSampleFrac = exactSamples - nFrames;
            if (nFrames > 0 && nFrames * 2 <= recordMixScratch.Length)
            {
                audio.MixFramesOffline(recordMixScratch.AsSpan(0, nFrames * 2), nFrames);
                for (int i = 0; i < nFrames * 2; i++)
                    recordStereoPcm.Add((short)Math.Clamp((int)Math.Round(recordMixScratch[i] * 32767f), -32768, 32767));
            }

            UpdateCamera(sim.Settings.FixedDt * 4.0);
            recordTick++;

            double totalRecordedSec = recordTick * sim.Settings.FixedDt;
            if (sim.Outcome != VillaRoundOutcome.InProgress)
            {
                recordPostCatchTimer += sim.Settings.FixedDt;
                if (recordPostCatchTimer >= 2.0)
                {
                    if (totalRecordedSec < recordMinSec)
                    {
                        currentSeed++;
                        sim.Reset(currentSeed);
                        audio.ResetAudio(currentSeed);
                        ResetRecorderBot();
                        camCenterX = ClampCamX(sim.Player1.X);
                        recordPostCatchTimer = 0;
                    }
                    else
                    {
                        FinishRecording(totalRecordedSec);
                        return;
                    }
                }
            }
            if (totalRecordedSec >= Math.Max(128.0, recordMinSec + 8.0))
            {
                FinishRecording(totalRecordedSec);
                return;
            }
        }

        interpAlpha = 1.0;
        var img = GetViewport().GetTexture().GetImage();
        img.SavePng(System.IO.Path.Combine(recordDir!, $"frame_{recordSavedFrames:D5}.png"));
        recordSavedFrames++;
    }

    private void FinishRecording(double totalRecordedSec)
    {
        WriteStereoWav(System.IO.Path.Combine(recordDir!, "audio.wav"), recordStereoPcm, VillaSoundMixer.SampleRate);
        Console.WriteLine($"RECORD_VILLA_V2_OK seed={sim.Seed} outcome={sim.Outcome} totalSec={totalRecordedSec:F2}s frames={recordSavedFrames} audioSamples={recordStereoPcm.Count / 2} loadedClips={audio.LoadedClips} voicesStarted={audio.Engine.TotalStartedCount}");
        exitPending = true;
        GetTree().Quit(0);
    }

    private static void WriteStereoWav(string path, List<short> interleaved, int sampleRate)
    {
        int dataBytes = interleaved.Count * 2;
        using var fs = System.IO.File.Create(path);
        using var bw = new System.IO.BinaryWriter(fs);
        bw.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));
        bw.Write(36 + dataBytes);
        bw.Write(System.Text.Encoding.ASCII.GetBytes("WAVE"));
        bw.Write(System.Text.Encoding.ASCII.GetBytes("fmt "));
        bw.Write(16);
        bw.Write((short)1); // PCM
        bw.Write((short)2); // Stereo
        bw.Write(sampleRate);
        bw.Write(sampleRate * 4);
        bw.Write((short)4);
        bw.Write((short)16);
        bw.Write(System.Text.Encoding.ASCII.GetBytes("data"));
        bw.Write(dataBytes);
        foreach (short s in interleaved) bw.Write(s);
    }

    private VillaV2PlayerInput ComputeRecorderBotInput()
    {
        var view = sim.GetSensorView();
        var room = sim.Room;
        var spots = room.Spots;
        double dt = sim.Settings.FixedDt;
        botStateTimer += dt;
        if (botFrightCooldown > 0) botFrightCooldown -= dt;

        if (view.Outcome != VillaRoundOutcome.InProgress) return default;

        if (view.GhostInTugOfWar && view.GhostVisibleNow)
        {
            double gx = view.VisibleGhostX, gy = view.VisibleGhostY;
            double targetFloorY = gy > 4.0 ? room.UpperFloorY : 0.0;
            double dist = Math.Sqrt(Math.Pow(view.PlayerX - gx, 2) + Math.Pow(view.PlayerY - gy, 2));
            int bd = view.PlayerLayer == 0 ? FindClosedDoorBetween(room, view.DoorOpenStates, view.PlayerY, view.PlayerX, gx) : -1;
            if (bd >= 0)
            {
                var d = room.RoomDoors[bd];
                if (Math.Abs(view.PlayerX - d.X) <= 2.0)
                    return new VillaV2PlayerInput(UsePressed: recordTick % 4 == 0, AimX: gx, AimY: gy, HasAim: true, BeamHeld: true);
                var navD = SteerPulse(0, d.X, d.Y);
                return navD with { AimX = gx, AimY = gy, HasAim = true, BeamHeld = true };
            }
            if (view.PlayerLayer != 0 || Math.Abs(view.PlayerY - targetFloorY) > 1.5 || dist > 11.0)
            {
                double standX = Math.Clamp(gx + (view.PlayerX <= gx ? -6.5 : 6.5), 2.0, room.TotalWidth - 2.0);
                var nav = SteerPulse(0, standX, targetFloorY);
                return nav with { AimX = gx, AimY = gy, HasAim = true, BeamHeld = true };
            }
            double mv = view.TugLungeState == 2 ? -view.TugLungeDir : 0.0;
            if (Math.Abs(view.PlayerX - gx) > 10.5) mv = Math.Sign(gx - view.PlayerX);
            return new VillaV2PlayerInput(MoveX: mv, AimX: gx, AimY: gy, HasAim: true, BeamHeld: true);
        }

        if (view.GhostHuntingNow)
        {
            var safeLamp = room.Lamps.OrderBy(l => Math.Abs(l.X - view.PlayerX) + Math.Abs((l.Floor == 0 ? 0.0 : room.UpperFloorY) - view.PlayerY) * 2.5 + (l.Id == 1 ? 15.0 : 0.0) + (view.LitLampIds.Contains(l.Id) ? 0.0 : 8.0)).First();
            double ly = safeLamp.Floor == 0 ? 0.0 : room.UpperFloorY;
            bool atLamp = view.PlayerLayer == 0 && Math.Abs(view.PlayerX - safeLamp.X) < 1.8 && Math.Abs(view.PlayerY - ly) < 1.5;
            botState = 0; botStateTimer = 0;
            return atLamp
                ? new VillaV2PlayerInput(UsePressed: !view.LitLampIds.Contains(safeLamp.Id) && (recordTick % 8 == 0))
                : SteerPulse(0, safeLamp.X, ly);
        }

        if (view.IsSlidingSecret)
            return new VillaV2PlayerInput(InstrumentHeld: true);

        for (int i = 0; i < spots.Length; i++) botScores[i] = botScores[i] * 0.996 + 0.004;
        var effP1 = sim.GetEffectiveMainPos(sim.Player1);
        var effP2 = sim.GetEffectiveMainPos(sim.Player2);

        if (view.LastSound.Kind != VillaSignKind.None && view.LastSound.Time > botLastSoundTime + 1e-6)
        {
            botLastSoundTime = view.LastSound.Time;
            double expDist = (1.0 - view.LastSound.Loudness) * 70.0;
            for (int i = 0; i < spots.Length; i++)
            {
                double dx = spots[i].X - effP1.X;
                bool panOk = Math.Abs(view.LastSound.Pan) < 0.12 || Math.Sign(dx) == Math.Sign(view.LastSound.Pan);
                double d = Math.Sqrt(dx * dx + Math.Pow(spots[i].Y + 1.0 - effP1.Y, 2));
                botScores[i] *= (panOk ? 1.9 : 0.45) * (Math.Abs(d - expDist) < 28.0 ? 1.8 : 0.7);
            }
        }
        if (view.ThermometerStep >= 0)
        {
            for (int i = 0; i < spots.Length; i++)
            {
                double d = Math.Sqrt(Math.Pow(spots[i].X - effP1.X, 2) + Math.Pow((spots[i].Y + 1.15 - (effP1.Y + 0.9)) * sim.Settings.ThermoFloorPenalty, 2));
                int pred = d <= sim.Settings.ThermoStep3MaxDist ? 3 : d <= sim.Settings.ThermoStep2MaxDist ? 2 : d <= sim.Settings.ThermoStep1MaxDist ? 1 : 0;
                botScores[i] *= pred == view.ThermometerStep ? 1.45 : Math.Abs(pred - view.ThermometerStep) == 1 ? 0.85 : 0.35;
            }
        }
        if (view.EarReady && view.EarReading != EarDirection.None)
        {
            for (int i = 0; i < spots.Length; i++)
            {
                var pred = PredictEarDir(effP2.X, effP2.Y, spots[i].X, spots[i].Y + 1.15);
                botScores[i] *= pred == view.EarReading ? 1.9 : 0.65;
            }
        }
        double mx = botScores.Max();
        if (mx > 1e-9) for (int i = 0; i < spots.Length; i++) botScores[i] /= mx;

        // Open nearby secret passage or trapdoor!
        if (view.PlayerLayer == 0 && !view.IsSettingTrap)
        {
            if (!view.TrapdoorOpen && Math.Abs(view.PlayerY - room.Trapdoor.TopY) < 0.7 && Math.Abs(view.PlayerX - room.Trapdoor.X) <= 1.8)
                return new VillaV2PlayerInput(UsePressed: recordTick % 4 == 0, InstrumentHeld: true);
            for (int p = 0; p < room.SecretPassages.Length; p++)
            {
                if (view.SecretPassageOpened[p]) continue;
                var sp = room.SecretPassages[p];
                if ((Math.Abs(view.PlayerY - sp.EntryY) < 0.8 && Math.Abs(view.PlayerX - sp.EntryX) <= 2.0) ||
                    (Math.Abs(view.PlayerY - sp.ExitY) < 0.8 && Math.Abs(view.PlayerX - sp.ExitX) <= 2.0))
                    return new VillaV2PlayerInput(UsePressed: recordTick % 4 == 0, InstrumentHeld: true);
            }
        }

        int bestSpot = 0;
        double bestM = double.NegativeInfinity;
        for (int i = 0; i < spots.Length; i++)
        {
            double dp = Math.Sqrt(Math.Pow(effP1.X - spots[i].X, 2) + Math.Pow(effP1.Y - spots[i].Y, 2));
            double m = botScores[i] - dp * 0.0008;
            if (m > bestM) { bestM = m; bestSpot = i; }
        }

        if (botState == 0)
        {
            if (view.Time < botListenUntil) return new VillaV2PlayerInput(InstrumentHeld: true);
            var cand = spots[bestSpot];
            double dCand = Math.Sqrt(Math.Pow(effP1.X - cand.X, 2) + Math.Pow(effP1.Y - cand.Y, 2));
            if (view.PlayerLayer == 0 && dCand <= 6.5 && Math.Abs(view.PlayerY - cand.Y) < 1.2 && view.ThermometerStep == 3 && botFrightCooldown <= 0)
            {
                botTargetGhostSpot = bestSpot;
                var hN = cand.Neighbors.Where(n => spots[n].Floor == cand.Floor).ToArray();
                if (hN.Length >= 2)
                {
                    int l = hN.OrderBy(n => spots[n].X).First(), r = hN.OrderBy(n => spots[n].X).Last();
                    bool right = view.PlayerX <= cand.X;
                    botTrapSpot = right ? r : l;
                    botApproachX = right ? cand.X - 6.5 : cand.X + 6.5;
                }
                else
                {
                    botTrapSpot = hN.Length == 1 ? hN[0] : cand.Neighbors[0];
                    botApproachX = spots[botTrapSpot].X > cand.X ? Math.Max(2.5, cand.X - 5.0) : Math.Min(132.5, cand.X + 5.0);
                }
                botState = view.TrappedSpotIds.Contains(botTrapSpot) ? 4 : (view.TrapsCarried == 0 && view.TrappedSpotIds.Length > 0 ? 2 : 3);
                botStateTimer = 0;
                return new VillaV2PlayerInput(InstrumentHeld: true);
            }
            if ((dCand <= 3.5 && view.ThermometerStep < 3 && !view.EarReady) || (botStateTimer > 5.0 && !view.EarReady))
            {
                botListenUntil = view.Time + 1.15; botStateTimer = 0;
            }
            return SteerPulse(0, cand.X, cand.Y) with { InstrumentHeld = true };
        }

        if (botState == 2)
        {
            if (view.TrapsCarried > 0 || view.TrappedSpotIds.Length == 0) { botState = 3; botStateTimer = 0; return default; }
            var old = spots[view.TrappedSpotIds[0]];
            bool near = view.PlayerLayer == 0 && Math.Abs(view.PlayerX - old.X) < 1.6 && Math.Abs(view.PlayerY - old.Y) < 1.2;
            if (botStateTimer > 18.0) { botState = 0; botStateTimer = 0; }
            return near ? new VillaV2PlayerInput(UsePressed: recordTick % 8 == 0, InstrumentHeld: true) : SteerPulse(0, old.X, old.Y) with { InstrumentHeld = true };
        }

        if (botState == 3)
        {
            if (view.TrappedSpotIds.Contains(botTrapSpot)) { botState = 4; botStateTimer = 0; return default; }
            var ts = spots[botTrapSpot];
            bool near = view.PlayerLayer == 0 && Math.Abs(view.PlayerX - ts.X) < 1.4 && Math.Abs(view.PlayerY - ts.Y) < 1.2;
            if (botStateTimer > 18.0) { botState = 0; botStateTimer = 0; }
            return near ? new VillaV2PlayerInput(UsePressed: !view.IsSettingTrap && (recordTick % 10 == 0), InstrumentHeld: true) : SteerPulse(0, ts.X, ts.Y) with { InstrumentHeld = true };
        }

        var gs = spots[botTargetGhostSpot];
        if (view.PlayerLayer != 0 || Math.Abs(view.PlayerX - botApproachX) >= 2.2 || Math.Abs(view.PlayerY - gs.Y) >= 1.2)
        {
            if (botStateTimer > 16.0) { botState = 0; botStateTimer = 0; }
            return SteerPulse(0, botApproachX, gs.Y) with { InstrumentHeld = true };
        }
        int blk = FindClosedDoorBetween(room, view.DoorOpenStates, view.PlayerY, view.PlayerX, gs.X);
        if (blk >= 0)
        {
            var d = room.RoomDoors[blk];
            return Math.Abs(view.PlayerX - d.X) <= 2.0
                ? new VillaV2PlayerInput(UsePressed: recordTick % 4 == 0, InstrumentHeld: true)
                : SteerPulse(0, d.X, d.Y) with { InstrumentHeld = true };
        }
        if (view.ThermometerStep >= 0 && view.ThermometerStep < 3) { botState = 0; botStateTimer = 0; botListenUntil = view.Time + 1.1; return default; }
        if (view.GhostVisibleNow || botStateTimer > 16.0) { botFrightCooldown = 1.5; botState = 0; botStateTimer = 0; botListenUntil = view.Time + 1.1; }
        return new VillaV2PlayerInput(AimX: gs.X, AimY: gs.Y + 1.15, HasAim: true, BeamHeld: true, InstrumentHeld: true);
    }

    private VillaV2PlayerInput SteerPulse(int targetLayer, double tx, double ty)
    {
        var inp = sim.SteerChildTo(sim.Player1, targetLayer, tx, ty, allowSecretShortcuts: true, sim.Settings.FixedDt, out _, out _, out _);
        if (recordTick % 2 == 1)
            inp = inp with { UpPressed = false, DownPressed = false, UsePressed = false };
        return inp;
    }

    private static int FindClosedDoorBetween(VillaV2RoomData room, bool[] doorOpen, double y, double x1, double x2)
    {
        double lo = Math.Min(x1, x2), hi = Math.Max(x1, x2);
        for (int i = 0; i < room.RoomDoors.Length; i++)
        {
            if (doorOpen[i]) continue;
            var d = room.RoomDoors[i];
            if (Math.Abs(d.Y - y) < 1.2 && d.X > lo && d.X < hi) return i;
        }
        return -1;
    }

    private static EarDirection PredictEarDir(double px, double py, double sx, double sy)
    {
        double dx = sx - px, dy = sy - (py + 0.9);
        if (Math.Sqrt(dx * dx + dy * dy) <= 4.5) return EarDirection.Here;
        int ex = Math.Abs(dx) > 4.2 ? Math.Sign(dx) : 0;
        int ey = Math.Abs(dy) > 2.6 ? Math.Sign(dy) : 0;
        return (ex, ey) switch
        {
            (0, > 0) => EarDirection.Up, (0, < 0) => EarDirection.Down,
            (> 0, 0) => EarDirection.Right, (< 0, 0) => EarDirection.Left,
            (> 0, > 0) => EarDirection.UpRight, (< 0, > 0) => EarDirection.UpLeft,
            (> 0, < 0) => EarDirection.DownRight, (< 0, < 0) => EarDirection.DownLeft,
            _ => EarDirection.Here
        };
    }

    // -------------------------------------------------------------------------
    // Plain grey procedural drawing (Main Villa OR Back Room A / B)
    // -------------------------------------------------------------------------

    public override void _Draw()
    {
        if (listeningTest.IsActive)
        {
            listeningTest.Draw(this, BaseW, BaseH);
            return;
        }

        if (inExterior)
        {
            exteriorRenderer.Draw(this, exterior, interpAlpha, showHints: true);
            if (!smokeTest && !perfCanary && captureDir == null && recordDir == null && !paused)
            {
                var mp = inputLayer.MouseScreenPos;
                DrawArc(mp, exterior.Player1.BeamHeld ? 9f : 6f, 0, (float)(Math.PI * 2.0), 16,
                    exterior.Player1.BeamHeld ? new Color(1.0f, 0.90f, 0.55f, 0.9f) : new Color(0.88f, 0.90f, 0.95f, 0.6f), 2f);
            }
            return;
        }

        double a = interpAlpha;
        double p1x = LerpLayer(sim.PrevP1Layer, sim.PrevP1X, sim.Player1.Layer, sim.Player1.X, a);
        double p1y = LerpLayer(sim.PrevP1Layer, sim.PrevP1Y, sim.Player1.Layer, sim.Player1.Y, a);
        double p1a = Lerp(sim.PrevP1Aim, sim.Player1.AimAngleRad, a);
        double p2x = LerpLayer(sim.PrevP2Layer, sim.PrevP2X, sim.Player2.Layer, sim.Player2.X, a);
        double p2y = LerpLayer(sim.PrevP2Layer, sim.PrevP2Y, sim.Player2.Layer, sim.Player2.Y, a);
        double gx = Lerp(sim.PrevGhostX, sim.GhostX, a);
        double gy = Lerp(sim.PrevGhostY, sim.GhostY, a);
        double hx = Lerp(sim.PrevHookX, sim.HookTipX, a);
        double hy = Lerp(sim.PrevHookY, sim.HookTipY, a);

        // Backdrop
        DrawRect(new Rect2(0, 0, BaseW, BaseH), new Color(0.032f, 0.035f, 0.044f), true);

        if (sim.Player1.Layer == 0)
            DrawMainVilla(p1x, p1y, p1a, p2x, p2y, gx, gy, hx, hy);
        else
            DrawBackRoom(sim.Player1.Layer, p1x, p1y, p1a, p2x, p2y);

        // Thermometer beside Player 1 when RMB held
        if (sim.Player1.InstrumentHeld)
            DrawThermometer(p1x, p1y);

        // Partner Ear Trumpet bubble (when on same layer)
        if (sim.Player2.Layer == sim.Player1.Layer)
            DrawPartnerEarBubble(p2x, p2y);

        // Left/right edge stereo sound ripple
        DrawSoundEdgeRipple();

        // Top HUD bar
        DrawTopHud();

        // Contextual feedback toast (missed fright / trap armed / trap snapped / broke free)
        if (toastTimer > 0.01 && !string.IsNullOrEmpty(toastText))
            DrawCatchToast();

        // Compact toggleable [H] How to Catch 4-step guide card
        if (!paused && !smokeTest && !perfCanary)
            DrawCatchGuideCard();

        // Pointer reticle
        if (!smokeTest && !perfCanary && captureDir == null && recordDir == null && !paused)
        {
            var mp = inputLayer.MouseScreenPos;
            DrawArc(mp, sim.Player1.BeamHeld ? 9f : 6f, 0, (float)(Math.PI * 2.0), 16,
                sim.Player1.BeamHeld ? new Color(1.0f, 0.90f, 0.55f, 0.9f) : new Color(0.88f, 0.90f, 0.95f, 0.6f), 2f);
        }

        if (showDebug)
        {
            string dbg = $"v2 | FPS {fpsDisplay:F1} | frame {frameMsAvg:F2}/{frameMsWorst:F2}ms | C# {sim.LastStepMs:F3}ms | click→draw {lastClickToDrawMs:F2}ms | L{sim.Player1.Layer} | phase {sim.GhostPhase} | signGap {sim.MaxSignGapSec:F1}s";
            DrawRect(new Rect2(16, BaseH - 40, 1140, 30), new Color(0, 0, 0, 0.68f), true);
            DrawString(ThemeDB.FallbackFont, new Vector2(24, BaseH - 19), dbg, HorizontalAlignment.Left, -1, 17, new Color(0.92f, 0.95f, 0.98f));
        }

        if (interiorFadeInTimer > 0.001)
        {
            float alpha = (float)Math.Clamp(interiorFadeInTimer / 0.42, 0.0, 1.0);
            DrawRect(new Rect2(0, 0, BaseW, BaseH), new Color(0.02f, 0.025f, 0.04f, alpha), true);
        }
    }

    private void DrawMainVilla(double p1x, double p1y, double p1a, double p2x, double p2y, double gx, double gy, double hx, double hy)
    {
        var villaTL = ToScreen(0, sim.Room.Height);
        var villaBR = ToScreen(sim.Room.TotalWidth, 0);
        DrawRect(new Rect2(villaTL.X, villaTL.Y, villaBR.X - villaTL.X, villaBR.Y - villaTL.Y), new Color(0.095f, 0.102f, 0.115f), true);

        // Room numbers on far back wall
        for (int r = 0; r < sim.Room.RoomCount; r++)
        {
            var p = ToScreen(r * sim.Room.RoomWidth + 22.5, 11.8);
            DrawString(ThemeDB.FallbackFont, p, $"R{r + 1}", HorizontalAlignment.Center, -1, 26, new Color(0.25f, 0.27f, 0.30f, 0.45f));
        }

        // Back-room entrance doors on back wall (with destination marks B1 / B2!)
        foreach (var br in sim.Room.BackRooms)
        {
            DrawBackDoorPortal(br.LeftMainX, br.MainFloorY, br.Name, isNear: sim.Player1.Layer == 0 && Math.Abs(sim.Player1.X - br.LeftMainX) < 1.9 && Math.Abs(sim.Player1.Y - br.MainFloorY) < 0.8);
            DrawBackDoorPortal(br.RightMainX, br.MainFloorY, br.Name, isNear: sim.Player1.Layer == 0 && Math.Abs(sim.Player1.X - br.RightMainX) < 1.9 && Math.Abs(sim.Player1.Y - br.MainFloorY) < 0.8);
        }

        // Secret passage portals + floor scratches + sliding furniture!
        foreach (var sp in sim.SecretPassages)
        {
            DrawSecretEnd(sp, sp.EntryX, sp.EntryY, sp.MarkA, drawSlidingFurniture: true);
            DrawSecretEnd(sp, sp.ExitX, sp.ExitY, sp.MarkB, drawSlidingFurniture: false);
        }

        // Warm lit lamp halos
        foreach (var l in sim.Lamps)
        {
            if (!l.Lit) continue;
            var lp = ToScreen(l.X, l.Y);
            float lr = (float)sim.Settings.LampSafeRadius * pxPerUnit;
            DrawCircle(lp, lr, new Color(1.0f, 0.80f, 0.38f, 0.08f));
            DrawCircle(lp, lr * 0.62f, new Color(1.0f, 0.82f, 0.42f, 0.12f));
            DrawCircle(lp, lr * 0.32f, new Color(1.0f, 0.88f, 0.52f, 0.16f));
        }

        // Warm ray-clipped lantern visibility polygon (visibly blocked by closed room doors!)
        DrawVisibilityLight(p1x, p1y);

        // Platforms (ground, upper floor with broken-floorboard gap, climbable trunk, chamber)
        foreach (var p in sim.MainPlatforms)
        {
            DrawWorldRect(p.X, p.Y, p.W, p.H, p.OneWay ? new Color(0.32f, 0.34f, 0.37f) : new Color(0.24f, 0.26f, 0.29f));
            DrawLine(ToScreen(p.X, p.Y + p.H), ToScreen(p.X + p.W, p.Y + p.H), new Color(0.50f, 0.52f, 0.56f), 2f);
        }

        // Broken-floorboard jagged gap ends (Jump Spot #1)
        DrawBrokenGapDetails();

        // Climbable Steamer Trunk trim under High Lamp 1 (Jump Spot #2)
        DrawClimbTrunkDetails();

        // Trapdoor on upper floor (latchable with E, drops with S)
        DrawTrapdoor();

        // Walkable Diagonal Stairs (W up, S down)
        foreach (var st in sim.Room.DiagonalStairs)
            DrawDiagonalStair(st);

        // Room divider lintels & openable/closable Swinging Doors
        DrawDividerLintelsAndDoors();

        // Outer walls & ceiling
        double wt = sim.Room.WallThickness;
        DrawWorldRect(0, 0, wt, sim.Room.Height, new Color(0.22f, 0.23f, 0.26f));
        DrawWorldRect(sim.Room.TotalWidth - wt, 0, wt, sim.Room.Height, new Color(0.22f, 0.23f, 0.26f));
        DrawWorldRect(0, sim.Room.Height - wt, sim.Room.TotalWidth, wt, new Color(0.22f, 0.23f, 0.26f));

        // 18 ghost spot shapes + armed traps + trap coverage neighbour arrows + [E] prompts
        VillaSpotState? nearestPromptSpot = null;
        double nearestPromptDist = sim.Settings.TrapInteractRange;
        if (sim.Player1.Layer == 0 && sim.SettingTrapSpotId < 0 && sim.GhostPhase != VillaGhostPhase.TrappedTugOfWar)
        {
            foreach (var s in sim.Spots)
            {
                if (Math.Abs(sim.Player1.Y - s.Y) > 1.2) continue;
                double d = Math.Abs(sim.Player1.X - s.X);
                if (d <= nearestPromptDist && (s.HasTrap || sim.TrapsCarried > 0))
                {
                    nearestPromptDist = d;
                    nearestPromptSpot = s;
                }
            }
        }

        // Draw dashed golden coverage arrows from neighbouring spots -> armed trap (static room topology only, zero ghost leak!)
        foreach (var s in sim.Spots)
        {
            if (s.HasTrap)
                DrawTrapCoverageArrows(s, isPreview: false);
            else if (nearestPromptSpot == s && sim.TrapsCarried > 0)
                DrawTrapCoverageArrows(s, isPreview: true);
        }

        foreach (var s in sim.Spots)
        {
            DrawSpotSilhouette(s);
            if (s.HasTrap) DrawArmedTrap(s.X, s.Y);
            if (sim.SettingTrapSpotId == s.Id)
            {
                float frac = (float)Math.Clamp(sim.SettingTrapTimer / sim.Settings.TrapSetSec, 0.0, 1.0);
                var cp = ToScreen(s.X, s.Y + 0.4);
                DrawArc(cp, 26f, -(float)(Math.PI * 0.5), -(float)(Math.PI * 0.5) + frac * (float)(Math.PI * 2.0), 28, new Color(0.95f, 0.84f, 0.42f), 4f);
            }
            else if (nearestPromptSpot == s)
            {
                var topPos = ToScreen(s.X, s.Y + s.H);
                string lbl = s.HasTrap ? "[E] Pick up trap" : "[E] Set trap";
                float bw = s.HasTrap ? 142f : 112f;
                var pill = new Rect2(topPos.X - bw * 0.5f, topPos.Y - 34f, bw, 26f);
                DrawRect(pill, new Color(0.08f, 0.10f, 0.14f, 0.90f), true);
                DrawRect(pill, new Color(0.96f, 0.86f, 0.46f, 0.92f), false, 1.8f);
                DrawString(ThemeDB.FallbackFont, pill.Position + new Vector2(10f, 19f), lbl, HorizontalAlignment.Left, -1, 15, new Color(1.0f, 0.94f, 0.72f));
            }
        }

        // Locked chamber puzzle above Room 3
        DrawChamberPuzzle();

        // 6 Lamps (Lamp 1 is hung high above the climbable trunk!)
        foreach (var l in sim.Lamps)
        {
            var lp = ToScreen(l.X, l.Y);
            double ceilY = l.Floor == 0 ? sim.Room.UpperFloorY - 0.4 : sim.Room.Height - wt;
            DrawLine(ToScreen(l.X, ceilY), lp, new Color(0.36f, 0.38f, 0.42f), 2f);
            DrawCircle(lp, 12f, l.Lit ? new Color(1.0f, 0.88f, 0.46f) : new Color(0.26f, 0.28f, 0.32f));
            DrawArc(lp, 12f, 0, (float)(Math.PI * 2.0), 20, l.Lit ? new Color(1.0f, 0.96f, 0.75f) : new Color(0.50f, 0.53f, 0.58f), 2f);
        }

        // Fresh footprints (fade over 20 s, visible ONLY in light)
        foreach (var fp in sim.Footprints)
        {
            if (!sim.IsPointLitByAnyLight(fp.X, fp.Y)) continue;
            float alpha = (float)Math.Clamp(1.0 - fp.Age / fp.MaxAge, 0.0, 1.0);
            var p = ToScreen(fp.X, fp.Y + (fp.IsLeft ? 0.04 : -0.02));
            var col = new Color(0.68f, 0.88f, 1.0f, alpha * 0.85f);
            DrawCircle(p, 5f, col);
            DrawLine(p, p + new Vector2((float)fp.DirX * 10f, 0f), col, 2.5f);
        }

        // Ghost (INVISIBLE while Calm)
        bool ghostVisible = sim.GhostPhase is VillaGhostPhase.Fleeing or VillaGhostPhase.Hunting or VillaGhostPhase.TrappedTugOfWar or VillaGhostPhase.Caught
                            || sim.GhostRevealFlashTimer > 0;
        if (ghostVisible)
            DrawGhost(gx, gy);

        // Hook line
        if (sim.HookState != VillaHookState.Idle && sim.Player2.Layer == 0)
        {
            var hand = ToScreen(p2x, p2y + sim.Settings.PlayerHeight * 0.62);
            var tip = ToScreen(hx, hy);
            DrawLine(hand, tip, new Color(0.86f, 0.90f, 0.96f), 3f, true);
            DrawCircle(tip, 6f, sim.HookState == VillaHookState.HoldingLever ? new Color(0.95f, 0.84f, 0.42f) : new Color(0.88f, 0.90f, 0.94f));
        }

        // Partner puff cloud
        if (sim.PartnerPuffTimer > 0 && sim.PartnerPuffLayer == 0)
            DrawPuff(sim.PartnerPuffX, sim.PartnerPuffY);

        // Children on Layer 0
        if (sim.Player2.Layer == 0) DrawChild(p2x, p2y, sim.Player2.AimAngleRad, isP1: false);
        DrawChild(p1x, p1y, p1a, isP1: true);
    }

    private void DrawBackRoom(int layer, double p1x, double p1y, double p1a, double p2x, double p2y)
    {
        var br = GetBackRoom(layer);
        var tl = ToScreen(0, br.Height);
        var brc = ToScreen(br.Width, 0);
        // Slightly deeper cozy grey interior so entering a back room is unmistakable
        DrawRect(new Rect2(tl.X, tl.Y, brc.X - tl.X, brc.Y - tl.Y), new Color(0.078f, 0.085f, 0.102f), true);

        // Room title mark on back wall
        DrawString(ThemeDB.FallbackFont, ToScreen(br.Width * 0.5, br.Height - 2.0), $"BACK ROOM {br.Name}",
            HorizontalAlignment.Center, -1, 28, new Color(0.35f, 0.39f, 0.46f, 0.65f));

        // Back-room lamp halo & fixture
        int idx = Array.FindIndex(sim.Room.BackRooms, b => b.Id == layer);
        bool lit = idx >= 0 && sim.BackRoomLampLit[idx];
        var lp = ToScreen(br.LampX, br.LampY);
        if (lit)
        {
            float lr = 4.2f * pxPerUnit;
            DrawCircle(lp, lr, new Color(1.0f, 0.80f, 0.38f, 0.09f));
            DrawCircle(lp, lr * 0.55f, new Color(1.0f, 0.85f, 0.45f, 0.15f));
        }
        DrawLine(ToScreen(br.LampX, br.Height - 0.4), lp, new Color(0.36f, 0.38f, 0.42f), 2f);
        DrawCircle(lp, 12f, lit ? new Color(1.0f, 0.88f, 0.46f) : new Color(0.26f, 0.28f, 0.32f));
        DrawArc(lp, 12f, 0, (float)(Math.PI * 2.0), 20, lit ? new Color(1.0f, 0.96f, 0.75f) : new Color(0.50f, 0.53f, 0.58f), 2f);

        // Two exit doors with destination marks (e.g. R1 / R2 or R2↑ / R3↑)
        DrawBackDoorPortal(br.LeftBackX, 0.0, br.LeftMark, isNear: Math.Abs(sim.Player1.X - br.LeftBackX) < 1.9);
        DrawBackDoorPortal(br.RightBackX, 0.0, br.RightMark, isNear: Math.Abs(sim.Player1.X - br.RightBackX) < 1.9);

        // Lantern light clipped to back room walls
        DrawVisibilityLight(p1x, p1y);

        // Floor, ceiling, and side walls
        DrawWorldRect(0, -0.5, br.Width, 0.5, new Color(0.24f, 0.26f, 0.30f));
        DrawLine(ToScreen(0, 0), ToScreen(br.Width, 0), new Color(0.52f, 0.55f, 0.60f), 2f);
        DrawWorldRect(0, 0, 0.4, br.Height, new Color(0.22f, 0.24f, 0.28f));
        DrawWorldRect(br.Width - 0.4, 0, 0.4, br.Height, new Color(0.22f, 0.24f, 0.28f));
        DrawWorldRect(0, br.Height - 0.4, br.Width, 0.4, new Color(0.22f, 0.24f, 0.28f));

        if (sim.PartnerPuffTimer > 0 && sim.PartnerPuffLayer == layer)
            DrawPuff(sim.PartnerPuffX, sim.PartnerPuffY);

        if (sim.Player2.Layer == layer) DrawChild(p2x, p2y, sim.Player2.AimAngleRad, isP1: false);
        DrawChild(p1x, p1y, p1a, isP1: true);
    }

    private void DrawVisibilityLight(double p1x, double p1y)
    {
        var vis = sim.CurrentVisibility;
        if (vis.VertexCount < 3) return;
        double dlx = p1x - sim.Player1.X;
        double dly = p1y - sim.Player1.Y;
        var pts = new Vector2[vis.VertexCount];
        for (int i = 0; i < vis.VertexCount; i++)
            pts[i] = ToScreen(vis[i].x + dlx, vis[i].y + dly);
        var fill = sim.Player1.BeamHeld
            ? new Color(1.0f, 0.86f, 0.48f, 0.26f)
            : new Color(1.0f, 0.82f, 0.44f, 0.15f);
        DrawColoredPolygon(pts, fill);
        var edge = sim.Player1.BeamHeld
            ? new Color(1.0f, 0.92f, 0.64f, 0.42f)
            : new Color(1.0f, 0.82f, 0.48f, 0.16f);
        for (int i = 0; i < pts.Length; i++)
            DrawLine(pts[i], pts[(i + 1) % pts.Length], edge, sim.Player1.BeamHeld ? 2f : 1f, true);
    }

    private void DrawDiagonalStair(DiagonalStairData st)
    {
        var b = ToScreen(st.BottomX, st.BottomY);
        var t = ToScreen(st.TopX, st.TopY);
        // Sloped stringer beam
        DrawLine(b, t, new Color(0.46f, 0.48f, 0.53f), 6f, true);
        // Handrail above stair
        var railOff = new Vector2(0f, -pxPerUnit * 1.05f);
        DrawLine(b + railOff, t + railOff, new Color(0.40f, 0.42f, 0.47f, 0.85f), 2.5f, true);
        // Individual treads
        int steps = 10;
        for (int i = 1; i < steps; i++)
        {
            float f = i / (float)steps;
            var p = b.Lerp(t, f);
            DrawLine(p - new Vector2(10f, 0), p + new Vector2(10f, 0), new Color(0.62f, 0.65f, 0.70f), 3f);
            if (i % 3 == 0) DrawLine(p, p + railOff, new Color(0.36f, 0.38f, 0.43f, 0.7f), 1.5f);
        }
        // Subtle W/S cue when child stands near landing
        if (sim.Player1.Layer == 0 && sim.Player1.OnStairId < 0)
        {
            if (Math.Abs(sim.Player1.Y - st.BottomY) < 0.5 && Math.Abs(sim.Player1.X - st.BottomX) < 2.2)
                DrawString(ThemeDB.FallbackFont, b + new Vector2(-14, -22), "W↑", HorizontalAlignment.Left, -1, 16, new Color(0.92f, 0.88f, 0.62f));
            if (Math.Abs(sim.Player1.Y - st.TopY) < 0.5 && Math.Abs(sim.Player1.X - st.TopX) < 2.2)
                DrawString(ThemeDB.FallbackFont, t + new Vector2(-14, -22), "S↓", HorizontalAlignment.Left, -1, 16, new Color(0.92f, 0.88f, 0.62f));
        }
    }

    private void DrawBrokenGapDetails()
    {
        var gap = sim.Room.BrokenGap;
        var l = ToScreen(gap.X, gap.FloorY);
        var r = ToScreen(gap.X + gap.Width, gap.FloorY);
        var col = new Color(0.56f, 0.48f, 0.42f);
        // Jagged splintered board ends on both sides of the gap
        DrawLine(l, l + new Vector2(12, 8), col, 3f);
        DrawLine(l + new Vector2(0, 12), l + new Vector2(16, 18), col, 2.5f);
        DrawLine(r, r + new Vector2(-12, 9), col, 3f);
        DrawLine(r + new Vector2(0, 12), r + new Vector2(-15, 19), col, 2.5f);
    }

    private void DrawClimbTrunkDetails()
    {
        var tr = sim.Room.ClimbTrunk;
        var tl = ToScreen(tr.X, tr.Y + tr.H);
        var rect = new Rect2(tl.X, tl.Y, (float)tr.W * pxPerUnit, (float)tr.H * pxPerUnit);
        DrawRect(rect, new Color(0.36f, 0.34f, 0.32f), true);
        DrawRect(rect, new Color(0.62f, 0.58f, 0.48f), false, 2.5f);
        DrawLine(new Vector2(rect.Position.X, rect.Position.Y + rect.Size.Y * 0.35f), new Vector2(rect.End.X, rect.Position.Y + rect.Size.Y * 0.35f), new Color(0.62f, 0.58f, 0.48f), 2f);
        DrawRect(new Rect2(rect.Position.X + rect.Size.X * 0.45f, rect.Position.Y + rect.Size.Y * 0.25f, rect.Size.X * 0.10f, 14f), new Color(0.86f, 0.78f, 0.46f), true);
    }

    private void DrawDividerLintelsAndDoors()
    {
        // Lintels above room doorways at x=45 and x=90
        for (int r = 1; r < sim.Room.RoomCount; r++)
        {
            double wx = r * sim.Room.RoomWidth;
            DrawWorldRect(wx - 0.22, 3.8, 0.44, 2.3, new Color(0.24f, 0.25f, 0.28f));
            DrawWorldRect(wx - 0.22, 10.3, 0.44, 3.25, new Color(0.24f, 0.25f, 0.28f));
        }

        // 4 openable / closable doors
        foreach (var d in sim.Doors)
        {
            bool slamming = d.SlamTimer > 0;
            float jiggle = slamming ? (float)Math.Sin(sim.Time * 70.0) * 6f : 0f;
            var tl = ToScreen(d.X - d.W * 0.5, d.Y + d.H) + new Vector2(jiggle, 0);
            float wPx = (float)d.W * pxPerUnit;
            float hPx = (float)d.H * pxPerUnit;

            if (!d.IsOpen)
            {
                var fill = slamming ? new Color(0.74f, 0.42f, 0.38f) : new Color(0.46f, 0.44f, 0.40f);
                var border = slamming ? new Color(1.0f, 0.65f, 0.55f) : new Color(0.74f, 0.72f, 0.66f);
                DrawRect(new Rect2(tl.X, tl.Y, wPx, hPx), fill, true);
                DrawRect(new Rect2(tl.X, tl.Y, wPx, hPx), border, false, 2.5f);
                // Door handle dot
                DrawCircle(new Vector2(tl.X + wPx * 0.5f, tl.Y + hPx * 0.55f), 4f, new Color(0.92f, 0.84f, 0.52f));
            }
            else
            {
                // Open doorway frame (dashed/hollow, beam passes straight through!)
                DrawRect(new Rect2(tl.X, tl.Y, wPx, hPx), new Color(0.32f, 0.36f, 0.42f, 0.45f), false, 2f);
                DrawRect(new Rect2(tl.X + wPx, tl.Y + 6f, 10f, hPx - 12f), new Color(0.36f, 0.36f, 0.38f, 0.55f), true);
            }

            if (sim.Player1.Layer == 0 && Math.Abs(sim.Player1.Y - d.Y) < 1.2 && Math.Abs(sim.Player1.X - d.X) <= sim.Settings.DoorInteractRange)
            {
                DrawString(ThemeDB.FallbackFont, tl + new Vector2(-10, -10), d.IsOpen ? "E close" : "E open",
                    HorizontalAlignment.Left, -1, 15, new Color(0.94f, 0.88f, 0.58f));
            }
        }
    }

    private void DrawBackDoorPortal(double wx, double wy, string mark, bool isNear)
    {
        var tl = ToScreen(wx - 0.85, wy + 2.8);
        float wPx = 1.7f * pxPerUnit;
        float hPx = 2.8f * pxPerUnit;
        var fill = isNear ? new Color(0.18f, 0.21f, 0.26f) : new Color(0.14f, 0.16f, 0.20f);
        var border = isNear ? new Color(0.86f, 0.82f, 0.56f) : new Color(0.45f, 0.48f, 0.54f);
        DrawRect(new Rect2(tl.X, tl.Y, wPx, hPx), fill, true);
        DrawRect(new Rect2(tl.X, tl.Y, wPx, hPx), border, false, 2.5f);
        // Small destination mark plaque above door!
        var plaque = new Rect2(tl.X + wPx * 0.5f - 24f, tl.Y - 26f, 48f, 22f);
        DrawRect(plaque, new Color(0.18f, 0.20f, 0.24f, 0.92f), true);
        DrawRect(plaque, border, false, 1.5f);
        DrawString(ThemeDB.FallbackFont, new Vector2(plaque.Position.X + 8f, plaque.Position.Y + 16f), mark,
            HorizontalAlignment.Left, -1, 15, new Color(0.90f, 0.92f, 0.96f));
        if (isNear)
            DrawString(ThemeDB.FallbackFont, new Vector2(tl.X + wPx * 0.5f - 12f, tl.Y + 26f), "W", HorizontalAlignment.Left, -1, 18, new Color(0.98f, 0.88f, 0.48f));
    }

    private void DrawTrapdoor()
    {
        var td = sim.Room.Trapdoor;
        var l = ToScreen(td.X - td.W * 0.5, td.TopY);
        float wPx = (float)td.W * pxPerUnit;
        if (!sim.TrapdoorOpen)
        {
            DrawRect(new Rect2(l.X, l.Y - 6f, wPx, 16f), new Color(0.46f, 0.43f, 0.36f), true);
            DrawRect(new Rect2(l.X, l.Y - 6f, wPx, 16f), new Color(0.80f, 0.74f, 0.52f), false, 2f);
            DrawCircle(new Vector2(l.X + wPx * 0.72f, l.Y + 2f), 4f, new Color(0.96f, 0.86f, 0.44f));
            if (sim.Player1.Layer == 0 && Math.Abs(sim.Player1.Y - td.TopY) < 0.8 && Math.Abs(sim.Player1.X - td.X) <= 2.0)
                DrawString(ThemeDB.FallbackFont, l + new Vector2(12, -16), "E unlatch", HorizontalAlignment.Left, -1, 15, new Color(0.96f, 0.88f, 0.52f));
        }
        else
        {
            // Open trapdoor cutout + hinged lid upright
            DrawRect(new Rect2(l.X, l.Y, wPx, 28f), new Color(0.08f, 0.09f, 0.11f), true);
            DrawLine(l, l + new Vector2(-14f, -wPx * 0.7f), new Color(0.76f, 0.72f, 0.56f), 5f);
            DrawString(ThemeDB.FallbackFont, l + new Vector2(wPx * 0.5f - 10f, -12f), "S↓", HorizontalAlignment.Left, -1, 16, new Color(0.92f, 0.86f, 0.52f));
        }
    }

    private void DrawSecretEnd(SecretPassageState sp, double wx, double wy, string mark, bool drawSlidingFurniture)
    {
        // Hidden doorway behind the sliding wardrobe/bookcase
        var tl = ToScreen(wx - 0.8, wy + 2.7);
        float wPx = 1.6f * pxPerUnit;
        float hPx = 2.7f * pxPerUnit;

        if (sp.Opened || sp.SlideFraction > 0.05)
        {
            DrawRect(new Rect2(tl.X, tl.Y, wPx, hPx), new Color(0.05f, 0.06f, 0.08f), true);
            DrawRect(new Rect2(tl.X, tl.Y, wPx, hPx), new Color(0.66f, 0.78f, 0.68f, 0.85f), false, 2f);
            if (sp.Opened)
                DrawString(ThemeDB.FallbackFont, new Vector2(tl.X + 10f, tl.Y - 8f), mark, HorizontalAlignment.Left, -1, 15, new Color(0.76f, 0.90f, 0.78f));
        }

        // Subtle scratches on the floor hinting that furniture can slide aside!
        var fl = ToScreen(wx - 0.6, wy);
        var scratchCol = new Color(0.54f, 0.52f, 0.46f, 0.72f);
        for (int k = 0; k < 4; k++)
        {
            float sx = fl.X + k * 24f;
            DrawLine(new Vector2(sx, fl.Y + 4f), new Vector2(sx + 18f, fl.Y + 7f), scratchCol, 2f);
            DrawLine(new Vector2(sx + 4f, fl.Y + 9f), new Vector2(sx + 20f, fl.Y + 12f), scratchCol, 1.5f);
        }

        // Sliding wardrobe/bookcase (shifts right as SlideFraction goes 0 -> 1!)
        if (drawSlidingFurniture || !sp.Opened)
        {
            double shiftX = sp.SlideFraction * 1.9;
            var ftl = ToScreen(wx - 0.95 + shiftX, wy + 3.0);
            var fRect = new Rect2(ftl.X, ftl.Y, 1.9f * pxPerUnit, 3.0f * pxPerUnit);
            DrawRect(fRect, new Color(0.28f, 0.27f, 0.26f, 0.94f), true);
            DrawRect(fRect, new Color(0.50f, 0.49f, 0.46f), false, 2f);
            if (sp.FurnitureShape == "bookshelf")
            {
                for (int s = 1; s <= 3; s++)
                    DrawLine(new Vector2(fRect.Position.X, fRect.Position.Y + fRect.Size.Y * s * 0.25f),
                             new Vector2(fRect.End.X, fRect.Position.Y + fRect.Size.Y * s * 0.25f), new Color(0.52f, 0.50f, 0.46f), 2f);
            }
            else
            {
                DrawLine(new Vector2(fRect.Position.X + fRect.Size.X * 0.5f, fRect.Position.Y),
                         new Vector2(fRect.Position.X + fRect.Size.X * 0.5f, fRect.End.Y), new Color(0.52f, 0.50f, 0.46f), 2f);
            }
        }

        // Progress ring while sliding (1.5 s)
        if (sim.SlidingSecretId == sp.Id)
        {
            var cp = ToScreen(wx, wy + 1.5);
            DrawArc(cp, 26f, -(float)(Math.PI * 0.5), -(float)(Math.PI * 0.5) + (float)sp.SlideFraction * (float)(Math.PI * 2.0), 28,
                new Color(0.95f, 0.84f, 0.42f), 4f);
        }
        else if (sim.Player1.Layer == 0 && Math.Abs(sim.Player1.Y - wy) < 0.9 && Math.Abs(sim.Player1.X - wx) <= 2.1)
        {
            DrawString(ThemeDB.FallbackFont, tl + new Vector2(4, -26), sp.Opened ? "W passage" : "E slide",
                HorizontalAlignment.Left, -1, 15, new Color(0.95f, 0.88f, 0.52f));
        }
    }

    private void DrawPuff(double wx, double wy)
    {
        float pFrac = (float)(sim.PartnerPuffTimer / Math.Max(0.05, sim.Settings.PuffDurationSec));
        var pp = ToScreen(wx, wy);
        float r = (1f - pFrac) * 44f + 14f;
        DrawCircle(pp, r, new Color(0.82f, 0.86f, 0.92f, pFrac * 0.45f));
        DrawArc(pp, r, 0, (float)(Math.PI * 2.0), 24, new Color(0.92f, 0.95f, 1.0f, pFrac * 0.7f), 2.5f);
    }

    private void DrawWorldRect(double x, double y, double w, double h, Color col)
    {
        var tl = ToScreen(x, y + h);
        DrawRect(new Rect2(tl.X, tl.Y, (float)w * pxPerUnit, (float)h * pxPerUnit), col, true);
    }

    private void DrawSpotSilhouette(VillaSpotState s)
    {
        var baseFill = new Color(0.24f, 0.255f, 0.285f, 0.92f);
        var trim = new Color(0.42f, 0.44f, 0.48f, 0.90f);
        var tl = ToScreen(s.X - s.W * 0.5, s.Y + s.H);
        var rect = new Rect2(tl.X, tl.Y, (float)s.W * pxPerUnit, (float)s.H * pxPerUnit);

        switch (s.Shape)
        {
            case "wardrobe":
                DrawRect(rect, baseFill, true); DrawRect(rect, trim, false, 2f);
                DrawLine(new Vector2(rect.Position.X + rect.Size.X * 0.5f, rect.Position.Y), new Vector2(rect.Position.X + rect.Size.X * 0.5f, rect.End.Y), trim, 2f);
                break;
            case "clock":
                DrawRect(rect, baseFill, true); DrawRect(rect, trim, false, 2f);
                var face = new Vector2(rect.Position.X + rect.Size.X * 0.5f, rect.Position.Y + rect.Size.Y * 0.24f);
                DrawCircle(face, rect.Size.X * 0.34f, new Color(0.36f, 0.38f, 0.42f));
                DrawArc(face, rect.Size.X * 0.34f, 0, (float)(Math.PI * 2.0), 16, trim, 2f);
                break;
            case "curtain":
                DrawRect(rect, baseFill, true);
                for (int k = 1; k <= 3; k++)
                    DrawLine(new Vector2(rect.Position.X + rect.Size.X * k * 0.25f, rect.Position.Y), new Vector2(rect.Position.X + rect.Size.X * k * 0.25f, rect.End.Y), trim, 1.5f);
                DrawLine(new Vector2(rect.Position.X - 6, rect.Position.Y), new Vector2(rect.End.X + 6, rect.Position.Y), trim, 4f);
                break;
            case "bed":
                DrawRect(new Rect2(rect.Position.X, rect.Position.Y + rect.Size.Y * 0.4f, rect.Size.X, rect.Size.Y * 0.6f), baseFill, true);
                DrawRect(new Rect2(rect.Position.X, rect.Position.Y, rect.Size.X * 0.16f, rect.Size.Y), trim, true);
                DrawRect(rect, trim, false, 1.5f);
                break;
            case "bookshelf":
                DrawRect(rect, baseFill, true); DrawRect(rect, trim, false, 2f);
                for (int k = 1; k <= 3; k++)
                    DrawLine(new Vector2(rect.Position.X, rect.Position.Y + rect.Size.Y * k * 0.25f), new Vector2(rect.End.X, rect.Position.Y + rect.Size.Y * k * 0.25f), trim, 2f);
                break;
            case "mirror":
                DrawRect(rect, baseFill, true);
                DrawRect(new Rect2(rect.Position.X + 8, rect.Position.Y + 8, rect.Size.X - 16, rect.Size.Y - 16), new Color(0.35f, 0.39f, 0.44f), true);
                DrawRect(rect, trim, false, 2.5f);
                break;
            case "piano":
                DrawRect(rect, baseFill, true);
                DrawRect(new Rect2(rect.Position.X + 6, rect.Position.Y + rect.Size.Y * 0.42f, rect.Size.X - 12, 10f), new Color(0.60f, 0.62f, 0.66f), true);
                DrawRect(rect, trim, false, 2f);
                break;
            case "fireplace":
                DrawRect(rect, baseFill, true);
                DrawRect(new Rect2(rect.Position.X + rect.Size.X * 0.22f, rect.Position.Y + rect.Size.Y * 0.45f, rect.Size.X * 0.56f, rect.Size.Y * 0.55f), new Color(0.11f, 0.12f, 0.14f), true);
                DrawLine(new Vector2(rect.Position.X - 6, rect.Position.Y), new Vector2(rect.End.X + 6, rect.Position.Y), trim, 5f);
                DrawRect(rect, trim, false, 2f);
                break;
            case "chandelier":
                var top = ToScreen(s.X, sim.Room.Height - sim.Room.WallThickness);
                var mid = new Vector2(rect.Position.X + rect.Size.X * 0.5f, rect.Position.Y + 12f);
                DrawLine(top, mid, trim, 2f);
                DrawLine(new Vector2(rect.Position.X, mid.Y + 18f), new Vector2(rect.End.X, mid.Y + 18f), trim, 3f);
                DrawCircle(new Vector2(rect.Position.X + 8, mid.Y + 14f), 6f, trim);
                DrawCircle(new Vector2(rect.End.X - 8, mid.Y + 14f), 6f, trim);
                break;
            case "armor":
                var head = new Vector2(rect.Position.X + rect.Size.X * 0.5f, rect.Position.Y + 16f);
                DrawCircle(head, 14f, baseFill); DrawArc(head, 14f, 0, (float)(Math.PI * 2.0), 16, trim, 2f);
                DrawRect(new Rect2(rect.Position.X + rect.Size.X * 0.2f, rect.Position.Y + 32f, rect.Size.X * 0.6f, rect.Size.Y - 32f), baseFill, true);
                DrawRect(new Rect2(rect.Position.X + rect.Size.X * 0.2f, rect.Position.Y + 32f, rect.Size.X * 0.6f, rect.Size.Y - 32f), trim, false, 2f);
                break;
            case "globe":
                var gc = new Vector2(rect.Position.X + rect.Size.X * 0.5f, rect.Position.Y + rect.Size.X * 0.45f);
                DrawCircle(gc, rect.Size.X * 0.38f, baseFill); DrawArc(gc, rect.Size.X * 0.38f, 0, (float)(Math.PI * 2.0), 18, trim, 2f);
                DrawLine(new Vector2(gc.X, gc.Y + rect.Size.X * 0.38f), new Vector2(gc.X, rect.End.Y), trim, 3f);
                break;
            case "canopy_bed":
                DrawRect(new Rect2(rect.Position.X, rect.Position.Y + rect.Size.Y * 0.62f, rect.Size.X, rect.Size.Y * 0.38f), baseFill, true);
                DrawLine(new Vector2(rect.Position.X + 4, rect.Position.Y), new Vector2(rect.Position.X + 4, rect.End.Y), trim, 3f);
                DrawLine(new Vector2(rect.End.X - 4, rect.Position.Y), new Vector2(rect.End.X - 4, rect.End.Y), trim, 3f);
                DrawLine(new Vector2(rect.Position.X, rect.Position.Y), new Vector2(rect.End.X, rect.Position.Y), trim, 4f);
                break;
            default:
                DrawRect(rect, baseFill, true); DrawRect(rect, trim, false, 2f);
                DrawLine(new Vector2(rect.Position.X, rect.Position.Y + rect.Size.Y * 0.35f), new Vector2(rect.End.X, rect.Position.Y + rect.Size.Y * 0.35f), trim, 1.5f);
                break;
        }
    }

    private void DrawTrapCoverageArrows(VillaSpotState trapSpot, bool isPreview)
    {
        float pulse = 0.78f + 0.22f * (float)Math.Sin(sim.Time * 3.6);
        float alpha = isPreview ? 0.50f * pulse : 0.78f * pulse;
        var col = isPreview
            ? new Color(0.98f, 0.90f, 0.54f, alpha)
            : new Color(1.0f, 0.85f, 0.34f, alpha);
        var dst = ToScreen(trapSpot.X, trapSpot.Y + 1.35);

        foreach (int nid in trapSpot.Neighbors)
        {
            var nb = sim.Spots[nid];
            var src = ToScreen(nb.X, nb.Y + 1.35);
            Vector2 delta = dst - src;
            float len = delta.Length();
            if (len < 40f) continue;
            Vector2 dir = delta / len;

            // Trim endpoints cleanly so arrows sit between furniture pieces
            Vector2 p0 = src + dir * 48f;
            Vector2 p1 = dst - dir * 48f;
            DrawDashedLine(p0, p1, col, isPreview ? 2.2f : 3.0f, 16f, 10f);

            // Arrowhead pointing into the trap spot
            Vector2 perp = new(-dir.Y, dir.X);
            float headLen = isPreview ? 13f : 16f;
            DrawLine(p1, p1 - dir * headLen + perp * (headLen * 0.52f), col, isPreview ? 2.4f : 3.0f);
            DrawLine(p1, p1 - dir * headLen - perp * (headLen * 0.52f), col, isPreview ? 2.4f : 3.0f);

            // Subtle source marker ring on the neighbouring furniture spot
            DrawArc(src, 16f, 0, (float)(Math.PI * 2.0), 16, new Color(col.R, col.G, col.B, alpha * 0.85f), 2.0f);
        }
    }

    private void DrawDashedLine(Vector2 a, Vector2 b, Color col, float width, float dashLen, float gapLen)
    {
        Vector2 d = b - a;
        float total = d.Length();
        if (total < 1f) return;
        Vector2 dir = d / total;
        float dist = 0f;
        while (dist < total)
        {
            float segEnd = Math.Min(total, dist + dashLen);
            DrawLine(a + dir * dist, a + dir * segEnd, col, width);
            dist += dashLen + gapLen;
        }
    }

    private void DrawArmedTrap(double wx, double wy)
    {
        var p = ToScreen(wx, wy + 0.14);
        DrawRect(new Rect2(p.X - 24f, p.Y - 7f, 48f, 12f), new Color(0.76f, 0.72f, 0.42f), true);
        DrawLine(new Vector2(p.X - 20f, p.Y - 7f), new Vector2(p.X - 12f, p.Y - 17f), new Color(0.98f, 0.88f, 0.48f), 2.5f);
        DrawLine(new Vector2(p.X + 20f, p.Y - 7f), new Vector2(p.X + 12f, p.Y - 17f), new Color(0.98f, 0.88f, 0.48f), 2.5f);
        DrawCircle(p + new Vector2(0, -2f), 5f, new Color(1.0f, 0.90f, 0.45f));
        DrawString(ThemeDB.FallbackFont, p + new Vector2(-18f, 18f), "TRAP", HorizontalAlignment.Left, -1, 13, new Color(1.0f, 0.90f, 0.50f, 0.92f));
    }

    private void DrawChamberPuzzle()
    {
        var ch = sim.Room.Chamber;
        var lv = ToScreen(ch.LeverX, ch.LeverY);
        DrawCircle(lv, 11f, sim.HookState == VillaHookState.HoldingLever ? new Color(0.96f, 0.86f, 0.44f) : new Color(0.55f, 0.58f, 0.64f));
        float ang = sim.HookState == VillaHookState.HoldingLever ? -0.7f : 0.7f;
        DrawLine(lv, lv + new Vector2((float)Math.Sin(ang) * 24f, -(float)Math.Cos(ang) * 24f), new Color(0.86f, 0.88f, 0.92f), 3.5f);

        if (!sim.GateOpen)
        {
            DrawWorldRect(ch.GateX, ch.GateY, ch.GateW, ch.GateH, new Color(0.56f, 0.58f, 0.64f));
            var tl = ToScreen(ch.GateX, ch.GateY + ch.GateH);
            DrawRect(new Rect2(tl.X, tl.Y, (float)ch.GateW * pxPerUnit, (float)ch.GateH * pxPerUnit), new Color(0.84f, 0.86f, 0.90f), false, 2f);
        }
        else
        {
            DrawWorldRect(ch.GateX, ch.GateY + ch.GateH - 0.55, ch.GateW, 0.55, new Color(0.45f, 0.52f, 0.48f));
        }

        var bp = ToScreen(ch.BoltX, ch.BoltY + 0.8);
        DrawRect(new Rect2(bp.X - 10, bp.Y - 10, 20, 20), sim.GateBoltedOpen ? new Color(0.50f, 0.85f, 0.58f) : new Color(0.55f, 0.58f, 0.62f), true);

        if (!sim.ChamberTrapTaken)
            DrawArmedTrap(ch.TrapPickupX, ch.TrapPickupY);
    }

    private void DrawGhost(double gx, double gy)
    {
        var gp = ToScreen(gx, gy);
        float gr = (float)sim.Settings.GhostRadius * pxPerUnit;
        bool hunting = sim.GhostPhase == VillaGhostPhase.Hunting;
        var haloCol = hunting ? new Color(1.0f, 0.35f, 0.32f, 0.28f) : new Color(0.45f, 0.80f, 1.0f, 0.25f);
        var bodyCol = hunting ? new Color(1.0f, 0.58f, 0.54f, 0.94f) : new Color(0.72f, 0.90f, 1.0f, 0.94f);
        DrawCircle(gp, gr * 1.95f, haloCol);
        DrawCircle(gp, gr, bodyCol);
        DrawCircle(gp + new Vector2(-gr * 0.28f, -gr * 0.14f), gr * 0.14f, new Color(0.08f, 0.10f, 0.16f));
        DrawCircle(gp + new Vector2(gr * 0.28f, -gr * 0.14f), gr * 0.14f, new Color(0.08f, 0.10f, 0.16f));

        if (sim.GhostPhase == VillaGhostPhase.TrappedTugOfWar)
        {
            DrawArmedTrap(gx, gy - 1.15);
            float frac = (float)Math.Clamp(sim.TugProgressSec / Math.Max(0.1, sim.Settings.TugDurationSec), 0.0, 1.0);
            DrawArc(gp, gr * 1.32f, -(float)(Math.PI * 0.5), -(float)(Math.PI * 0.5) + frac * (float)(Math.PI * 2.0), 32, new Color(0.98f, 0.88f, 0.42f), 5f);
            if (sim.TugLungeState == 1)
            {
                DrawArc(gp, gr * 1.62f, 0, (float)(Math.PI * 2.0), 28, new Color(1.0f, 0.50f, 0.30f, 0.95f), 4f);
                DrawString(ThemeDB.FallbackFont, gp + new Vector2(sim.TugLungeDir * (gr + 24f) - 10f, 10f),
                    sim.TugLungeDir > 0 ? "→" : "←", HorizontalAlignment.Center, -1, 32, new Color(1.0f, 0.55f, 0.32f));
            }
            else if (sim.TugLungeState == 2)
            {
                DrawArc(gp, gr * 1.72f, 0, (float)(Math.PI * 2.0), 28, new Color(1.0f, 0.26f, 0.26f, 0.92f), 5f);
            }
            if (sim.TugEngaged && sim.TugBeamLostTimer > 0.01)
            {
                float rem = (float)Math.Clamp(1.0 - sim.TugBeamLostTimer / sim.Settings.TugBeamGraceSec, 0.0, 1.0);
                DrawArc(gp, gr * 1.92f, -(float)(Math.PI * 0.5), -(float)(Math.PI * 0.5) + rem * (float)(Math.PI * 2.0), 24,
                    new Color(1.0f, 0.68f, 0.28f, 0.85f), 3.5f);
            }

            // Clear action badge right above the trapped ghost
            string cue = !sim.GhostInBeam
                ? "HOLD LMB ON GHOST!"
                : sim.TugLungeState >= 1
                    ? (sim.TugLungeDir > 0 ? "← HOLD A  +  LMB" : "HOLD D →  +  LMB")
                    : $"HOLD LMB ({Math.Max(0.0, sim.Settings.TugDurationSec - sim.TugProgressSec):F1} s)";
            var badgeCol = !sim.GhostInBeam ? new Color(1.0f, 0.45f, 0.35f)
                         : sim.TugLungeState >= 1 ? new Color(1.0f, 0.78f, 0.34f)
                         : new Color(0.96f, 0.92f, 0.62f);
            var badge = new Rect2(gp.X - 102f, gp.Y - gr - 54f, 204f, 28f);
            DrawRect(badge, new Color(0.06f, 0.07f, 0.10f, 0.92f), true);
            DrawRect(badge, badgeCol, false, 2.0f);
            DrawString(ThemeDB.FallbackFont, badge.Position + new Vector2(12f, 20f), cue, HorizontalAlignment.Left, -1, 16, badgeCol);
        }
    }

    private void DrawChild(double wx, double wy, double aimRad, bool isP1)
    {
        float hw = (float)sim.Settings.PlayerHalfWidth * pxPerUnit;
        float h = (float)sim.Settings.PlayerHeight * pxPerUnit;
        var bl = ToScreen(wx - sim.Settings.PlayerHalfWidth, wy);
        var rect = new Rect2(bl.X, bl.Y - h, hw * 2f, h);

        var fill = isP1 ? new Color(0.76f, 0.72f, 0.62f) : new Color(0.56f, 0.62f, 0.70f);
        DrawRect(rect, fill, true);
        DrawRect(rect, isP1 || sim.Player2Active ? new Color(0.96f, 0.96f, 0.98f) : new Color(0.38f, 0.42f, 0.48f), false, 3f);

        var eye = ToScreen(wx, wy + sim.Settings.PlayerHeight * 0.65);
        if (isP1)
        {
            var dir = new Vector2((float)Math.Cos(aimRad), -(float)Math.Sin(aimRad));
            DrawCircle(eye + dir * (hw * 1.15f), 7f, new Color(1.0f, 0.86f, 0.45f));
        }
        else if (sim.PartnerWaiting)
        {
            DrawString(ThemeDB.FallbackFont, new Vector2(rect.Position.X + rect.Size.X * 0.5f - 7f, rect.Position.Y - 8f), "II", HorizontalAlignment.Left, -1, 16, new Color(0.95f, 0.85f, 0.45f));
        }
        DrawString(ThemeDB.FallbackFont, new Vector2(rect.Position.X + rect.Size.X * 0.5f - 6f, rect.Position.Y + 24f),
            isP1 ? "1" : "2", HorizontalAlignment.Left, -1, 18, new Color(0.10f, 0.11f, 0.14f));
    }

    private void DrawThermometer(double p1x, double p1y)
    {
        var p = ToScreen(p1x - 1.1, p1y + 1.4);
        var bg = new Rect2(p.X - 12, p.Y - 46, 24, 58);
        DrawRect(bg, new Color(0.10f, 0.12f, 0.16f, 0.92f), true);
        DrawRect(bg, new Color(0.65f, 0.70f, 0.78f), false, 2f);
        Color[] stepCols = [new(0.62f, 0.60f, 0.54f), new(0.55f, 0.76f, 0.92f), new(0.34f, 0.72f, 1.0f), new(0.20f, 0.90f, 1.0f)];
        for (int i = 0; i < 4; i++)
        {
            bool lit = i <= sim.ThermometerStep;
            var r = new Rect2(bg.Position.X + 4, bg.End.Y - 12 - i * 12, 16, 9);
            DrawRect(r, lit ? stepCols[i] : new Color(0.20f, 0.22f, 0.26f), true);
        }
    }

    private void DrawPartnerEarBubble(double p2x, double p2y)
    {
        if (!sim.EarReady && sim.Player2.StillTimer < 0.25) return;
        var p = ToScreen(p2x, p2y + sim.Settings.PlayerHeight + 1.05);
        var bubble = new Rect2(p.X - 28, p.Y - 24, 56, 40);
        DrawRect(bubble, new Color(0.12f, 0.14f, 0.18f, 0.92f), true);
        DrawRect(bubble, sim.EarReady ? new Color(0.70f, 0.88f, 1.0f) : new Color(0.45f, 0.48f, 0.55f), false, 2f);
        if (!sim.EarReady)
        {
            float frac = (float)Math.Clamp(sim.Player2.StillTimer / sim.Settings.EarTrumpetStillSec, 0.0, 1.0);
            DrawRect(new Rect2(bubble.Position.X + 6, bubble.End.Y - 9, (bubble.Size.X - 12) * frac, 4), new Color(0.75f, 0.82f, 0.92f), true);
            DrawString(ThemeDB.FallbackFont, new Vector2(p.X - 10, p.Y + 2), "...", HorizontalAlignment.Left, -1, 18, new Color(0.76f, 0.80f, 0.86f));
        }
        else
        {
            string sym = sim.EarReading switch
            {
                EarDirection.Left => "←", EarDirection.Right => "→",
                EarDirection.Up => "↑", EarDirection.Down => "↓",
                EarDirection.UpLeft => "↖", EarDirection.UpRight => "↗",
                EarDirection.DownLeft => "↙", EarDirection.DownRight => "↘",
                EarDirection.Here => "●", _ => "?"
            };
            DrawString(ThemeDB.FallbackFont, new Vector2(p.X - 11, p.Y + 6), sym, HorizontalAlignment.Left, -1, 26, new Color(0.72f, 0.92f, 1.0f));
        }
    }

    private void DrawSoundEdgeRipple()
    {
        var snd = sim.LastSound;
        if (snd.Kind == VillaSignKind.None) return;
        double age = sim.Time - snd.Time;
        if (age < 0 || age > 2.2) return;
        float alpha = (float)(1.0 - age / 2.2) * (float)Math.Clamp(snd.Loudness, 0.2, 1.0);
        var col = snd.Kind == VillaSignKind.DoorSlam ? new Color(0.95f, 0.55f, 0.45f, alpha)
                : snd.Kind == VillaSignKind.LampBlowout ? new Color(1.0f, 0.78f, 0.42f, alpha)
                : new Color(0.65f, 0.86f, 1.0f, alpha);
        float edgeX = snd.Pan < -0.08 ? 42f : snd.Pan > 0.08 ? BaseW - 42f : BaseW * 0.5f;
        float r = 18f + (float)age * 46f;
        DrawArc(new Vector2(edgeX, BaseH * 0.54f), r, 0, (float)(Math.PI * 2.0), 28, col, 3f);
    }

    private void DrawTopHud()
    {
        DrawRect(new Rect2(0, 0, BaseW, TopBarH), new Color(0.06f, 0.068f, 0.082f, 0.96f), true);
        DrawLine(new Vector2(0, TopBarH), new Vector2(BaseW, TopBarH), new Color(0.28f, 0.30f, 0.36f), 2f);

        // 5 Lantern Flames
        for (int i = 0; i < sim.Settings.MaxFlames; i++)
        {
            var fp = new Vector2(36f + i * 32f, 34f);
            bool alive = i < sim.Flames;
            DrawCircle(fp, 10f, alive ? new Color(1.0f, 0.80f, 0.34f) : new Color(0.20f, 0.22f, 0.26f));
            if (alive) DrawCircle(fp + new Vector2(0, -3f), 5f, new Color(1.0f, 0.96f, 0.75f));
        }

        // Traps & Location badge
        string loc = sim.Player1.Layer == 0
            ? $"R{Math.Clamp((int)(sim.Player1.X / sim.Room.RoomWidth) + 1, 1, sim.Room.RoomCount)}"
            : GetBackRoom(sim.Player1.Layer).Name;
        int trapsPlaced = sim.Spots.Count(s => s.HasTrap);
        DrawString(ThemeDB.FallbackFont, new Vector2(215f, 41f), $"v2  |  Traps: {sim.TrapsCarried} ({trapsPlaced} set)  |  {loc}",
            HorizontalAlignment.Left, -1, 20, new Color(0.84f, 0.86f, 0.90f));

        // Short goal line centered
        string goal = sim.GetGoalLine();
        var goalCol = sim.Outcome == VillaRoundOutcome.Won ? new Color(0.60f, 0.95f, 0.68f)
                    : sim.Outcome == VillaRoundOutcome.Lost ? new Color(1.0f, 0.56f, 0.52f)
                    : sim.GhostPhase == VillaGhostPhase.Hunting ? new Color(1.0f, 0.60f, 0.52f)
                    : new Color(0.95f, 0.92f, 0.78f);
        DrawString(ThemeDB.FallbackFont, new Vector2(BaseW * 0.30f, 41f), goal, HorizontalAlignment.Left, -1, 20, goalCol);

        string modeTag = sim.Player2Active ? "2P" : (sim.PartnerWaiting ? "1P · Partner WAIT" : "1P · Partner FOLLOW");
        DrawString(ThemeDB.FallbackFont, new Vector2(BaseW - 255f, 41f), modeTag, HorizontalAlignment.Left, -1, 18, new Color(0.68f, 0.74f, 0.82f));
    }

    private void DrawCatchToast()
    {
        float alpha = (float)Math.Clamp(toastTimer / 0.6, 0.0, 1.0);
        float w = Math.Clamp(toastText.Length * 9.8f + 44f, 420f, 1180f);
        var rect = new Rect2((BaseW - w) * 0.5f, TopBarH + 14f, w, 40f);
        var bg = toastIsWarning
            ? new Color(0.24f, 0.10f, 0.09f, 0.90f * alpha)
            : new Color(0.11f, 0.14f, 0.18f, 0.90f * alpha);
        var border = toastIsWarning
            ? new Color(1.0f, 0.56f, 0.44f, 0.94f * alpha)
            : new Color(0.98f, 0.88f, 0.48f, 0.94f * alpha);
        var txtCol = toastIsWarning
            ? new Color(1.0f, 0.86f, 0.78f, alpha)
            : new Color(1.0f, 0.96f, 0.78f, alpha);
        DrawRect(rect, bg, true);
        DrawRect(rect, border, false, 2f);
        DrawString(ThemeDB.FallbackFont, rect.Position + new Vector2(18f, 27f), toastText, HorizontalAlignment.Left, -1, 18, txtCol);
    }

    private void DrawCatchGuideCard()
    {
        if (!showCatchGuide)
        {
            var pill = new Rect2(BaseW - 186f, TopBarH + 14f, 166f, 30f);
            DrawRect(pill, new Color(0.06f, 0.07f, 0.10f, 0.80f), true);
            DrawRect(pill, new Color(0.45f, 0.48f, 0.54f, 0.85f), false, 1.5f);
            DrawString(ThemeDB.FallbackFont, pill.Position + new Vector2(12f, 21f), "[H] How to Catch", HorizontalAlignment.Left, -1, 15, new Color(0.84f, 0.88f, 0.94f));
            return;
        }

        // Determine active step strictly from public player/sensor state (zero hidden ghost access!)
        int activeStep = sim.GhostPhase == VillaGhostPhase.TrappedTugOfWar ? 4
            : sim.Spots.Any(s => s.HasTrap) ? 3
            : (sim.Player1.InstrumentHeld && sim.ThermometerStep >= 3) ? 2
            : 1;

        var card = new Rect2(BaseW - 434f, TopBarH + 14f, 414f, 146f);
        DrawRect(card, new Color(0.055f, 0.064f, 0.085f, 0.84f), true);
        DrawRect(card, new Color(0.42f, 0.46f, 0.54f, 0.88f), false, 1.8f);

        DrawString(ThemeDB.FallbackFont, card.Position + new Vector2(14f, 24f), "HOW TO CATCH  (calm ghosts avoid traps)",
            HorizontalAlignment.Left, -1, 15, new Color(0.96f, 0.88f, 0.56f));
        DrawString(ThemeDB.FallbackFont, card.Position + new Vector2(card.Size.X - 64f, 24f), "[H] hide",
            HorizontalAlignment.Left, -1, 13, new Color(0.60f, 0.65f, 0.72f));

        string[] steps =
        [
            "1. Hold RMB — locate ghost (Thermo + Ear)",
            "2. Press E at NEXT spot — trap its escape",
            "3. Flank OTHER side — hold LMB to drive it in",
            "4. Snapped! Hold LMB 12 s & walk vs lunge"
        ];
        for (int i = 0; i < steps.Length; i++)
        {
            bool cur = (i + 1) == activeStep;
            float y = card.Position.Y + 52f + i * 24f;
            if (cur)
                DrawRect(new Rect2(card.Position.X + 8f, y - 16f, card.Size.X - 16f, 22f), new Color(0.96f, 0.84f, 0.40f, 0.16f), true);
            DrawString(ThemeDB.FallbackFont, new Vector2(card.Position.X + 14f, y), (cur ? "▸ " : "  ") + steps[i],
                HorizontalAlignment.Left, -1, 15, cur ? new Color(1.0f, 0.95f, 0.74f) : new Color(0.74f, 0.78f, 0.84f));
        }
    }
}
