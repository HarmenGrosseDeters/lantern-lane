using System.Diagnostics;
using Godot;
using LanternLane.Hunt.Core;

namespace LanternLane.Hunt.Godot;

/// <summary>
/// Villa Hunt (grey test) Godot 4.8 .NET host.
/// Reads VillaSimulation directly at fixed 1/60 s with smooth 120/144 Hz interpolation,
/// ~28-unit scrolling camera across three 45x14 rooms, 18 distinct grey prop silhouettes,
/// clipped warm lantern visibility polygon, Thermometer + Partner Ear Trumpet speech bubble,
/// locked chamber lever puzzle, and 12 s tug-of-war catch.
/// </summary>
public sealed partial class VillaGameRoot : Node2D
{
    private const float BaseW = 1920f;
    private const float BaseH = 1080f;
    private const float TopBarH = 68f;

    private VillaSimulation sim = null!;
    private VillaControlsConfig controls = null!;
    private VillaInputLayer inputLayer = null!;
    private VillaAudio audio = null!;

    private double accumulator;
    private double interpAlpha = 1.0;
    private bool paused;
    private bool showDebug;
    private int currentSeed = 4007;

    // Scrolling camera (shows ~28 units horizontally, full 14-unit height)
    private float pxPerUnit = 68.0f;
    private float viewBottomY = 1044f;
    private double camCenterX = 14.0;
    private Vector2 mouseWorld = new(12f, 2f);

    // Performance metrics (visible only when F3 or --debug is toggled)
    private double frameMsAvg = 16.67;
    private double frameMsWorst;
    private double lastClickToDrawMs;
    private long lastFrameTicks;
    private double fpsDisplay = 60.0;

    // Minimal Esc pause menu
    private CanvasLayer pauseLayer = null!;

    // Optional headless verification modes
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
    private int recordStride = 3; // 20 fps PNG sequence for compact full-round MP4
    private readonly List<string> captureLog = new();
    private bool exitPending;

    // Recorder bot state (strictly instrument-only VillaSensorView!)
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
        controls = VillaControlsConfig.Load();
        inputLayer = new VillaInputLayer(controls);
        audio = new VillaAudio();
        AddChild(audio);

        ParseArgs();
        sim = new VillaSimulation(seed: currentSeed);
        InitLayout();
        BuildPauseMenu();
        ResetRecorderBot();

        camCenterX = ClampCamX(sim.Player1.X);
        lastFrameTicks = Stopwatch.GetTimestamp();
        DisplayServer.WindowSetTitle("Lantern Lane — Villa Hunt");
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
            else if (arg.StartsWith("--capture-villa=", StringComparison.Ordinal)) captureDir = arg[16..];
            else if (arg.StartsWith("--record-villa=", StringComparison.Ordinal)) recordDir = arg[15..];
            else if (arg.StartsWith("--record-stride=", StringComparison.Ordinal) && int.TryParse(arg[16..], out int st)) recordStride = Math.Max(1, st);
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
        double halfView = (BaseW / pxPerUnit) * 0.5;
        return Math.Clamp(cx, halfView, Math.Max(halfView, sim.Room.TotalWidth - halfView));
    }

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

        var card = new PanelContainer { CustomMinimumSize = new Vector2(360, 0) };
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
        vb.AddThemeConstantOverride("separation", 12);
        card.AddChild(vb);

        var title = new Label { Text = "VILLA HUNT v1", HorizontalAlignment = HorizontalAlignment.Center };
        title.AddThemeFontSizeOverride("font_size", 26);
        vb.AddChild(title);

        vb.AddChild(MakePauseButton("Resume (Esc)", () => SetPaused(false)));
        vb.AddChild(MakePauseButton("Restart (R)", RestartRun));
        vb.AddChild(MakePauseButton("Switch to Villa v2", () => GetTree().ChangeSceneToFile("res://Scenes/VillaV2Main.tscn")));
        vb.AddChild(MakePauseButton("Fullscreen (F11)", ToggleFullscreen));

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
            double stepSum = 0;
            for (int i = 0; i < 30; i++)
            {
                sim.StepFixed(new VillaFrameInput(
                    new VillaPlayerInput(MoveX: 1.0, AimX: 12.0, AimY: 2.0, HasAim: true, BeamHeld: true, InstrumentHeld: true),
                    default));
                stepSum += sim.LastStepMs;
            }
            string msg = $"SMOKE_OK villa ticks={sim.Tick} spots={sim.Spots.Length} visVerts={sim.CurrentVisibility.VertexCount} avgStepMs={stepSum / 30.0:F3} controls={controls.SourcePath}";
            Console.WriteLine(msg);
            if (!string.IsNullOrEmpty(smokeOutputPath))
                System.IO.File.WriteAllText(smokeOutputPath, msg + System.Environment.NewLine);
            exitPending = true;
            GetTree().Quit(0);
            return;
        }

        if (perfCanary)
        {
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

        if (inputLayer.HasMouseMoved)
            mouseWorld = ToWorld(inputLayer.MouseScreenPos);

        if (!paused)
        {
            double clamped = Math.Clamp(delta, 0.0, 0.1);
            accumulator += clamped;
            double fixedDt = sim.Settings.FixedDt;
            int safety = 0;
            while (accumulator >= fixedDt && safety < 8)
            {
                var frameInput = inputLayer.ConsumeFixedStepInput(mouseWorld.X, mouseWorld.Y);
                sim.StepFixed(frameInput, computeRenderVisibility: false);
                audio.StepSimulationAudio(sim.BuildSoundFrameState());
                accumulator -= fixedDt;
                safety++;
            }
            sim.RecomputeVisibility();
            interpAlpha = Math.Clamp(accumulator / fixedDt, 0.0, 1.0);
        }

        UpdateCamera(delta);

        if (inputLayer.PendingInputLatencyMeasure)
        {
            lastClickToDrawMs = (Stopwatch.GetTimestamp() - inputLayer.LastInputTimestampTicks) * 1000.0 / Stopwatch.Frequency;
            inputLayer.PendingInputLatencyMeasure = false;
        }

        QueueRedraw();
    }

    private void UpdateCamera(double delta)
    {
        double p1x = Lerp(sim.PrevP1X, sim.Player1.X, interpAlpha);
        double p2x = Lerp(sim.PrevP2X, sim.Player2.X, interpAlpha);
        double desired = sim.Player2Active ? (p1x + p2x) * 0.5 : p1x;
        double clamped = ClampCamX(desired);
        double blend = 1.0 - Math.Exp(-8.5 * Math.Clamp(delta, 0.0, 0.1));
        camCenterX += (clamped - camCenterX) * blend;
    }

    private void StepPerfCanary(double delta, double frameMs)
    {
        long clickT0 = Stopwatch.GetTimestamp();
        accumulator += Math.Clamp(delta, 0.0, 0.05);
        while (accumulator >= sim.Settings.FixedDt)
        {
            double mv = Math.Sin(perfFrames * 0.05);
            sim.StepFixed(new VillaFrameInput(
                new VillaPlayerInput(MoveX: mv, AimX: sim.Player1.X + 10.0, AimY: 2.2, HasAim: true, BeamHeld: true, InstrumentHeld: true),
                default), computeRenderVisibility: false);
            perfStepSumMs += sim.LastStepMs;
            if (sim.LastStepMs > perfStepMaxMs) perfStepMaxMs = sim.LastStepMs;
            accumulator -= sim.Settings.FixedDt;
        }
        sim.RecomputeVisibility();
        interpAlpha = Math.Clamp(accumulator / sim.Settings.FixedDt, 0.0, 1.0);
        camCenterX = ClampCamX(sim.Player1.X);

        if (perfFrames >= 20)
        {
            perfSumMs += frameMs;
            if (frameMs > perfMaxMs) perfMaxMs = frameMs;
            if (perfFrames % 10 == 0)
            {
                perfClickSumMs += (Stopwatch.GetTimestamp() - clickT0) * 1000.0 / Stopwatch.Frequency;
                perfClickSamples++;
            }
        }
        perfFrames++;
        if (perfFrames >= 220)
        {
            int n = perfFrames - 20;
            double avgF = perfSumMs / n;
            Console.WriteLine($"PERF_CANARY villa frames={n} fps={1000.0 / avgF:F1} frameAvgMs={avgF:F2} frameWorstMs={perfMaxMs:F2} csharpAvgMs={perfStepSumMs / perfFrames:F3} csharpWorstMs={perfStepMaxMs:F3} clickToDrawAvgMs={(perfClickSamples > 0 ? perfClickSumMs / perfClickSamples : 0):F3}");
            exitPending = true;
            GetTree().Quit(0);
        }
    }

    private void StepCaptureMode()
    {
        System.IO.Directory.CreateDirectory(captureDir!);
        if (capturePhase == 0)
        {
            // Shot 1: Exploring Room 1 in the dark, holding RMB (Thermometer) + Partner Ear Trumpet speech bubble!
            sim.Reset(4007);
            sim.Player1.X = 18.0; sim.Player1.Y = 0.0;
            sim.Player2.X = 15.6; sim.Player2.Y = 0.0;
            sim.Lamps[0].Lit = true;
            for (int i = 0; i < 75; i++)
                sim.StepFixed(new VillaFrameInput(new VillaPlayerInput(AimX: 25.0, AimY: 2.0, HasAim: true, InstrumentHeld: true), default), computeRenderVisibility: false);
            sim.RecomputeVisibility();
            camCenterX = ClampCamX(sim.Player1.X);
            interpAlpha = 1.0;
            capturePhase = 1;
            return;
        }
        if (capturePhase == 1)
        {
            SavePng(System.IO.Path.Combine(captureDir!, "villa_01_explore_instruments.png"));
            // Shot 2: Locked chamber puzzle above Room 3 — Partner hooking lever while Player approaches open gate!
            sim.Reset(4007);
            var ch = sim.Room.Chamber;
            sim.Player1.X = ch.GateX - 1.2; sim.Player1.Y = ch.FloorY;
            sim.Player2.X = ch.LeverX - 1.2; sim.Player2.Y = sim.Room.UpperFloorY;
            sim.Lamps[5].Lit = true;
            sim.StepFixed(new VillaFrameInput(new VillaPlayerInput(UsePressed: true, AimX: ch.GateX + 4.0, AimY: ch.FloorY + 1.0, HasAim: true), default), computeRenderVisibility: false);
            for (int i = 0; i < 60 && !sim.GateOpen; i++)
                sim.StepFixed(new VillaFrameInput(new VillaPlayerInput(AimX: ch.GateX + 5.0, AimY: ch.FloorY + 1.0, HasAim: true, BeamHeld: true), default), computeRenderVisibility: false);
            sim.RecomputeVisibility();
            camCenterX = ClampCamX(ch.GateX - 2.0);
            interpAlpha = 1.0;
            capturePhase = 2;
            return;
        }
        if (capturePhase == 2)
        {
            SavePng(System.IO.Path.Combine(captureDir!, "villa_02_chamber_puzzle.png"));
            // Shot 3: Real Tug-of-War catch mid-lean using instrument-only bot!
            sim.Reset(4007);
            ResetRecorderBot();
            for (int t = 0; t < 18000 && sim.GhostPhase != VillaGhostPhase.TrappedTugOfWar; t++)
            {
                var inp = StepRecorderBot();
                sim.StepFixed(inp, computeRenderVisibility: false);
            }
            for (int t = 0; t < 240 && !(sim.GhostPhase == VillaGhostPhase.TrappedTugOfWar && sim.TugEngaged && sim.TugLungeState == 1); t++)
            {
                var inp = StepRecorderBot();
                sim.StepFixed(inp, computeRenderVisibility: false);
            }
            sim.RecomputeVisibility();
            camCenterX = ClampCamX((sim.Player1.X + sim.GhostX) * 0.5);
            interpAlpha = 1.0;
            captureLog.Add($"Tug shot: phase={sim.GhostPhase}, engaged={sim.TugEngaged}, lunge={sim.TugLungeState}, prog={sim.TugProgressSec:F2}/{sim.Settings.TugDurationSec}, spot={sim.LastCatchTrapSpotId}");
            capturePhase = 3;
            return;
        }
        if (capturePhase == 3)
        {
            SavePng(System.IO.Path.Combine(captureDir!, "villa_03_tug_of_war.png"));
            SetPaused(true);
            capturePhase = 4;
            return;
        }
        if (capturePhase == 4)
        {
            SavePng(System.IO.Path.Combine(captureDir!, "villa_04_pause.png"));
            System.IO.File.WriteAllLines(System.IO.Path.Combine(captureDir!, "capture_log.txt"), captureLog);
            exitPending = true;
            GetTree().Quit(0);
        }
    }

    private void StepRecordMode()
    {
        System.IO.Directory.CreateDirectory(recordDir!);
        if (recordTick == 0)
        {
            sim.Reset(currentSeed);
            ResetRecorderBot();
            camCenterX = ClampCamX(sim.Player1.X);
        }

        var inp = StepRecorderBot();
        sim.StepFixed(inp, computeRenderVisibility: false);
        bool saveNow = (recordTick % recordStride == 0);
        if (saveNow)
        {
            sim.RecomputeVisibility();
            double targetCam = sim.GhostPhase == VillaGhostPhase.TrappedTugOfWar
                ? (sim.Player1.X + sim.GhostX) * 0.5
                : sim.Player1.X;
            camCenterX += (ClampCamX(targetCam) - camCenterX) * 0.25;
            interpAlpha = 1.0;
            SavePng(System.IO.Path.Combine(recordDir!, $"frame_{recordSavedFrames:D5}.png"));
            recordSavedFrames++;
        }
        recordTick++;

        bool done = (sim.Outcome != VillaRoundOutcome.InProgress && recordTick > 60 && (recordTick % 90 == 0))
                    || recordTick >= 60 * 180;
        if (done)
        {
            System.IO.File.WriteAllText(
                System.IO.Path.Combine(recordDir!, "record_meta.txt"),
                $"seed={currentSeed}\nticks={recordTick}\nsavedFrames={recordSavedFrames}\nstride={recordStride}\noutcome={sim.Outcome}\nflames={sim.Flames}\ncatchSpot={sim.LastCatchTrapSpotId}\nsimTime={sim.Time:F2}\n");
            exitPending = true;
            GetTree().Quit(0);
        }
    }

    private void SavePng(string path)
    {
        RenderingServer.ForceDraw();
        var img = GetViewport().GetTexture().GetImage();
        img.SavePng(path);
    }

    // -------------------------------------------------------------------------
    // Rendering (Plain grey shapes, dark scrolling rooms, warm/cold lighting)
    // -------------------------------------------------------------------------

    public override void _Draw()
    {
        double a = interpAlpha;
        double p1x = Lerp(sim.PrevP1X, sim.Player1.X, a);
        double p1y = Lerp(sim.PrevP1Y, sim.Player1.Y, a);
        double p1a = LerpAngle(sim.PrevP1Aim, sim.Player1.AimAngleRad, a);
        double p2x = Lerp(sim.PrevP2X, sim.Player2.X, a);
        double p2y = Lerp(sim.PrevP2Y, sim.Player2.Y, a);
        double gx = Lerp(sim.PrevGhostX, sim.GhostX, a);
        double gy = Lerp(sim.PrevGhostY, sim.GhostY, a);
        double hx = Lerp(sim.PrevHookX, sim.HookTipX, a);
        double hy = Lerp(sim.PrevHookY, sim.HookTipY, a);

        // Backdrop
        DrawRect(new Rect2(0, 0, BaseW, BaseH), new Color(0.035f, 0.038f, 0.046f), true);

        // Villa dark room interior
        var villaTL = ToScreen(0, sim.Room.Height);
        var villaBR = ToScreen(sim.Room.TotalWidth, 0);
        var villaRect = new Rect2(villaTL.X, villaTL.Y, villaBR.X - villaTL.X, villaBR.Y - villaTL.Y);
        DrawRect(villaRect, new Color(0.095f, 0.102f, 0.115f), true);

        // Room divider pillars & subtle room boundary frames (at x=45 and x=90)
        for (int r = 1; r < sim.Room.RoomCount; r++)
        {
            double wx = r * sim.Room.RoomWidth;
            bool slamming = sim.DoorSlamTimer > 0 && Math.Abs(sim.DoorSlamX - wx) < 1.0;
            float jiggle = slamming ? (float)Math.Sin(sim.Time * 65.0) * 6f : 0f;
            var col = slamming ? new Color(0.65f, 0.45f, 0.42f) : new Color(0.24f, 0.25f, 0.28f);

            // Ground lintel (y=4.0..6.1) & Upper lintel (y=10.5..13.55)
            DrawWorldRect(wx - 0.22 + jiggle * 0.01, 4.0, 0.44, 2.1, col);
            DrawWorldRect(wx - 0.22 + jiggle * 0.01, 10.5, 0.44, 3.05, col);
            // Subtle open doorway trim lines
            var dTop0 = ToScreen(wx, 4.0); var dBot0 = ToScreen(wx, 0.0);
            var dTop1 = ToScreen(wx, 10.5); var dBot1 = ToScreen(wx, sim.Room.UpperFloorY);
            DrawLine(dTop0, dBot0, new Color(0.22f, 0.24f, 0.28f, 0.35f), 2f);
            DrawLine(dTop1, dBot1, new Color(0.22f, 0.24f, 0.28f, 0.35f), 2f);
        }

        // Subtle room numbers (1, 2, 3) on far back wall
        for (int r = 0; r < sim.Room.RoomCount; r++)
        {
            var p = ToScreen(r * sim.Room.RoomWidth + 22.5, 11.8);
            DrawString(ThemeDB.FallbackFont, p, $"R{r + 1}", HorizontalAlignment.Center, -1, 26, new Color(0.25f, 0.27f, 0.30f, 0.45f));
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

        // Warm ray-clipped lantern visibility polygon from LanternLane.Core
        var vis = sim.CurrentVisibility;
        if (vis.VertexCount >= 3)
        {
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

        // Platforms (ground, upper floor slabs, 5 stairs, chamber mezzanine)
        foreach (var p in sim.Platforms)
        {
            DrawWorldRect(p.X, p.Y, p.W, p.H, p.OneWay ? new Color(0.32f, 0.34f, 0.37f) : new Color(0.24f, 0.26f, 0.29f));
            var tl = ToScreen(p.X, p.Y + p.H);
            var tr = ToScreen(p.X + p.W, p.Y + p.H);
            DrawLine(tl, tr, new Color(0.50f, 0.52f, 0.56f), 2f);
        }

        // Outer walls & ceiling border
        double wt = sim.Room.WallThickness;
        DrawWorldRect(0, 0, wt, sim.Room.Height, new Color(0.22f, 0.23f, 0.26f));
        DrawWorldRect(sim.Room.TotalWidth - wt, 0, wt, sim.Room.Height, new Color(0.22f, 0.23f, 0.26f));
        DrawWorldRect(0, sim.Room.Height - wt, sim.Room.TotalWidth, wt, new Color(0.22f, 0.23f, 0.26f));

        // 18 distinct grey ghost spot shapes + armed traps + 2s setting progress
        foreach (var s in sim.Spots)
        {
            DrawSpotSilhouette(s);
            if (s.HasTrap)
                DrawArmedTrap(s.X, s.Y);
            if (sim.SettingTrapSpotId == s.Id)
            {
                float frac = (float)Math.Clamp(sim.SettingTrapTimer / sim.Settings.TrapSetSec, 0.0, 1.0);
                var cp = ToScreen(s.X, s.Y + 0.4);
                DrawArc(cp, 26f, -(float)(Math.PI * 0.5), -(float)(Math.PI * 0.5) + frac * (float)(Math.PI * 2.0), 28, new Color(0.95f, 0.84f, 0.42f), 4f);
            }
        }

        // Locked chamber elements above Room 3 (lever, gate, bolt, 2nd trap pickup)
        DrawChamberPuzzle();

        // 6 Lamps
        foreach (var l in sim.Lamps)
        {
            var lp = ToScreen(l.X, l.Y);
            double ceilY = l.Floor == 0 ? sim.Room.UpperFloorY - 0.4 : sim.Room.Height - wt;
            DrawLine(ToScreen(l.X, ceilY), lp, new Color(0.36f, 0.38f, 0.42f), 2f);
            DrawCircle(lp, 12f, l.Lit ? new Color(1.0f, 0.88f, 0.46f) : new Color(0.26f, 0.28f, 0.32f));
            DrawArc(lp, 12f, 0, (float)(Math.PI * 2.0), 20, l.Lit ? new Color(1.0f, 0.96f, 0.75f) : new Color(0.50f, 0.53f, 0.58f), 2f);
        }

        // Fresh footprints (fade over 20 s, visible ONLY in light!)
        foreach (var fp in sim.Footprints)
        {
            if (!sim.IsPointLitByAnyLight(fp.X, fp.Y)) continue;
            float alpha = (float)Math.Clamp(1.0 - fp.Age / fp.MaxAge, 0.0, 1.0);
            var p = ToScreen(fp.X, fp.Y + (fp.IsLeft ? 0.04 : -0.02));
            var col = new Color(0.68f, 0.88f, 1.0f, alpha * 0.85f);
            DrawCircle(p, 5f, col);
            DrawLine(p, p + new Vector2((float)fp.DirX * 10f, 0f), col, 2.5f);
        }

        // Ghost (INVISIBLE while Calm! Visible when Fleeing, Hunting, TrappedTugOfWar, Caught, or flash)
        bool ghostVisible = sim.GhostPhase is VillaGhostPhase.Fleeing or VillaGhostPhase.Hunting or VillaGhostPhase.TrappedTugOfWar or VillaGhostPhase.Caught
                            || sim.GhostRevealFlashTimer > 0;
        if (ghostVisible)
            DrawGhost(gx, gy);

        // Hook line (Partner / P2)
        if (sim.HookState != VillaHookState.Idle)
        {
            var hand = ToScreen(p2x, p2y + sim.Settings.PlayerHeight * 0.62);
            var tip = ToScreen(hx, hy);
            DrawLine(hand, tip, new Color(0.86f, 0.90f, 0.96f), 3f, true);
            DrawCircle(tip, 6f, sim.HookState == VillaHookState.HoldingLever ? new Color(0.95f, 0.84f, 0.42f) : new Color(0.88f, 0.90f, 0.94f));
        }

        // Partner puff cloud when hopping over
        if (sim.PartnerPuffTimer > 0)
        {
            float pFrac = (float)(sim.PartnerPuffTimer / Math.Max(0.05, sim.Settings.PuffDurationSec));
            var pp = ToScreen(sim.PartnerPuffX, sim.PartnerPuffY);
            float r = (1f - pFrac) * 44f + 14f;
            DrawCircle(pp, r, new Color(0.82f, 0.86f, 0.92f, pFrac * 0.45f));
            DrawArc(pp, r, 0, (float)(Math.PI * 2.0), 24, new Color(0.92f, 0.95f, 1.0f, pFrac * 0.7f), 2.5f);
        }

        // Children
        DrawChild(p2x, p2y, sim.Player2.AimAngleRad, isP1: false);
        DrawChild(p1x, p1y, p1a, isP1: true);

        // Thermometer gauge beside Player 1 when RMB held (distance in 4 steps, NO direction!)
        if (sim.Player1.InstrumentHeld)
            DrawThermometer(p1x, p1y);

        // Partner Ear Trumpet speech bubble (direction ONLY after 1 s still!)
        DrawPartnerEarBubble(p2x, p2y);

        // Subtle left/right edge sound ripple cue matching stereo pan & loudness
        DrawSoundEdgeRipple();

        // Top header bar (flames, traps, room index, short goal line)
        DrawTopHud();

        // Pointer reticle
        if (!smokeTest && !perfCanary && captureDir == null && recordDir == null && !paused)
        {
            var mp = inputLayer.MouseScreenPos;
            DrawArc(mp, sim.Player1.BeamHeld ? 9f : 6f, 0, (float)(Math.PI * 2.0), 16,
                sim.Player1.BeamHeld ? new Color(1.0f, 0.90f, 0.55f, 0.9f) : new Color(0.88f, 0.90f, 0.95f, 0.6f), 2f);
        }

        if (showDebug)
        {
            string dbg = $"FPS {fpsDisplay:F1} | frame {frameMsAvg:F2}/{frameMsWorst:F2}ms | C# {sim.LastStepMs:F3}ms | click→draw {lastClickToDrawMs:F2}ms | phase {sim.GhostPhase} | signGap {sim.MaxSignGapSec:F1}s";
            DrawRect(new Rect2(16, BaseH - 40, 1020, 30), new Color(0, 0, 0, 0.68f), true);
            DrawString(ThemeDB.FallbackFont, new Vector2(24, BaseH - 19), dbg, HorizontalAlignment.Left, -1, 17, new Color(0.92f, 0.95f, 0.98f));
        }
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
        double x = s.X - s.W * 0.5;
        double y = s.Y;
        var tl = ToScreen(x, y + s.H);
        var rect = new Rect2(tl.X, tl.Y, (float)s.W * pxPerUnit, (float)s.H * pxPerUnit);

        switch (s.Shape)
        {
            case "wardrobe":
                DrawRect(rect, baseFill, true);
                DrawRect(rect, trim, false, 2f);
                DrawLine(new Vector2(rect.Position.X + rect.Size.X * 0.5f, rect.Position.Y), new Vector2(rect.Position.X + rect.Size.X * 0.5f, rect.End.Y), trim, 2f);
                DrawCircle(new Vector2(rect.Position.X + rect.Size.X * 0.42f, rect.Position.Y + rect.Size.Y * 0.52f), 3f, trim);
                DrawCircle(new Vector2(rect.Position.X + rect.Size.X * 0.58f, rect.Position.Y + rect.Size.Y * 0.52f), 3f, trim);
                break;
            case "clock":
                DrawRect(rect, baseFill, true);
                DrawRect(rect, trim, false, 2f);
                var face = new Vector2(rect.Position.X + rect.Size.X * 0.5f, rect.Position.Y + rect.Size.Y * 0.24f);
                DrawCircle(face, rect.Size.X * 0.34f, new Color(0.36f, 0.38f, 0.42f));
                DrawArc(face, rect.Size.X * 0.34f, 0, (float)(Math.PI * 2.0), 16, trim, 2f);
                DrawLine(face, face + new Vector2(0, -rect.Size.X * 0.22f), trim, 2f);
                DrawLine(face, face + new Vector2(rect.Size.X * 0.16f, 0), trim, 2f);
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
                DrawRect(new Rect2(rect.End.X - rect.Size.X * 0.12f, rect.Position.Y + rect.Size.Y * 0.25f, rect.Size.X * 0.12f, rect.Size.Y * 0.75f), trim, true);
                DrawRect(rect, trim, false, 1.5f);
                break;
            case "bookshelf":
                DrawRect(rect, baseFill, true);
                DrawRect(rect, trim, false, 2f);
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
            case "armchair":
                DrawRect(new Rect2(rect.Position.X, rect.Position.Y, rect.Size.X * 0.30f, rect.Size.Y), baseFill, true);
                DrawRect(new Rect2(rect.Position.X, rect.Position.Y + rect.Size.Y * 0.45f, rect.Size.X, rect.Size.Y * 0.55f), baseFill, true);
                DrawRect(rect, trim, false, 2f);
                break;
            case "chandelier":
                var top = ToScreen(s.X, sim.Room.Height - sim.Room.WallThickness);
                var mid = new Vector2(rect.Position.X + rect.Size.X * 0.5f, rect.Position.Y + 12f);
                DrawLine(top, mid, trim, 2f);
                DrawLine(new Vector2(rect.Position.X, mid.Y + 18f), new Vector2(rect.End.X, mid.Y + 18f), trim, 3f);
                DrawCircle(new Vector2(rect.Position.X + 8, mid.Y + 14f), 6f, trim);
                DrawCircle(new Vector2(rect.End.X - 8, mid.Y + 14f), 6f, trim);
                DrawCircle(mid + new Vector2(0, 14f), 7f, trim);
                break;
            case "trunk":
                DrawRect(rect, baseFill, true);
                DrawRect(rect, trim, false, 2f);
                DrawLine(new Vector2(rect.Position.X, rect.Position.Y + rect.Size.Y * 0.35f), new Vector2(rect.End.X, rect.Position.Y + rect.Size.Y * 0.35f), trim, 2f);
                DrawRect(new Rect2(rect.Position.X + rect.Size.X * 0.44f, rect.Position.Y + rect.Size.Y * 0.28f, rect.Size.X * 0.12f, 12f), trim, true);
                break;
            case "portrait":
                var fr = new Rect2(rect.Position.X, rect.Position.Y, rect.Size.X, rect.Size.Y * 0.72f);
                DrawRect(fr, baseFill, true);
                DrawRect(fr, trim, false, 3f);
                DrawCircle(new Vector2(fr.Position.X + fr.Size.X * 0.5f, fr.Position.Y + fr.Size.Y * 0.38f), fr.Size.X * 0.22f, new Color(0.36f, 0.38f, 0.42f));
                break;
            case "table":
                DrawRect(new Rect2(rect.Position.X, rect.Position.Y, rect.Size.X, 14f), baseFill, true);
                DrawRect(new Rect2(rect.Position.X + 10, rect.Position.Y + 14, 10f, rect.Size.Y - 14), baseFill, true);
                DrawRect(new Rect2(rect.End.X - 20, rect.Position.Y + 14, 10f, rect.Size.Y - 14), baseFill, true);
                DrawRect(new Rect2(rect.Position.X, rect.Position.Y, rect.Size.X, 14f), trim, false, 2f);
                break;
            case "armor":
                var head = new Vector2(rect.Position.X + rect.Size.X * 0.5f, rect.Position.Y + 16f);
                DrawCircle(head, 14f, baseFill);
                DrawArc(head, 14f, 0, (float)(Math.PI * 2.0), 16, trim, 2f);
                DrawRect(new Rect2(rect.Position.X + rect.Size.X * 0.2f, rect.Position.Y + 32f, rect.Size.X * 0.6f, rect.Size.Y - 32f), baseFill, true);
                DrawRect(new Rect2(rect.Position.X + rect.Size.X * 0.2f, rect.Position.Y + 32f, rect.Size.X * 0.6f, rect.Size.Y - 32f), trim, false, 2f);
                break;
            case "globe":
                var gCenter = new Vector2(rect.Position.X + rect.Size.X * 0.5f, rect.Position.Y + rect.Size.X * 0.45f);
                DrawCircle(gCenter, rect.Size.X * 0.38f, baseFill);
                DrawArc(gCenter, rect.Size.X * 0.38f, 0, (float)(Math.PI * 2.0), 18, trim, 2f);
                DrawLine(new Vector2(gCenter.X, gCenter.Y + rect.Size.X * 0.38f), new Vector2(gCenter.X, rect.End.Y), trim, 3f);
                DrawLine(new Vector2(rect.Position.X + 12, rect.End.Y - 2), new Vector2(rect.End.X - 12, rect.End.Y - 2), trim, 4f);
                break;
            case "canopy_bed":
                DrawRect(new Rect2(rect.Position.X, rect.Position.Y + rect.Size.Y * 0.62f, rect.Size.X, rect.Size.Y * 0.38f), baseFill, true);
                DrawLine(new Vector2(rect.Position.X + 4, rect.Position.Y), new Vector2(rect.Position.X + 4, rect.End.Y), trim, 3f);
                DrawLine(new Vector2(rect.End.X - 4, rect.Position.Y), new Vector2(rect.End.X - 4, rect.End.Y), trim, 3f);
                DrawLine(new Vector2(rect.Position.X, rect.Position.Y), new Vector2(rect.End.X, rect.Position.Y), trim, 4f);
                break;
            default: // cabinet / desk
                DrawRect(rect, baseFill, true);
                DrawRect(rect, trim, false, 2f);
                DrawLine(new Vector2(rect.Position.X, rect.Position.Y + rect.Size.Y * 0.35f), new Vector2(rect.End.X, rect.Position.Y + rect.Size.Y * 0.35f), trim, 1.5f);
                break;
        }
    }

    private void DrawArmedTrap(double wx, double wy)
    {
        var p = ToScreen(wx, wy + 0.14);
        DrawRect(new Rect2(p.X - 24f, p.Y - 7f, 48f, 12f), new Color(0.76f, 0.72f, 0.42f), true);
        DrawLine(new Vector2(p.X - 20f, p.Y - 7f), new Vector2(p.X - 12f, p.Y - 17f), new Color(0.98f, 0.88f, 0.48f), 2.5f);
        DrawLine(new Vector2(p.X + 20f, p.Y - 7f), new Vector2(p.X + 12f, p.Y - 17f), new Color(0.98f, 0.88f, 0.48f), 2.5f);
        DrawCircle(p + new Vector2(0, -2f), 5f, new Color(1.0f, 0.90f, 0.45f));
    }

    private void DrawChamberPuzzle()
    {
        var ch = sim.Room.Chamber;
        // Lever outside/below chamber
        var lv = ToScreen(ch.LeverX, ch.LeverY);
        DrawCircle(lv, 11f, sim.HookState == VillaHookState.HoldingLever ? new Color(0.96f, 0.86f, 0.44f) : new Color(0.55f, 0.58f, 0.64f));
        float ang = sim.HookState == VillaHookState.HoldingLever ? -0.7f : 0.7f;
        DrawLine(lv, lv + new Vector2((float)Math.Sin(ang) * 24f, -(float)Math.Cos(ang) * 24f), new Color(0.86f, 0.88f, 0.92f), 3.5f);

        // Chamber gate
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

        // Bolt inside gate
        var bp = ToScreen(ch.BoltX, ch.BoltY + 0.8);
        DrawRect(new Rect2(bp.X - 10, bp.Y - 10, 20, 20), sim.GateBoltedOpen ? new Color(0.50f, 0.85f, 0.58f) : new Color(0.55f, 0.58f, 0.62f), true);

        // Second trap pickup inside chamber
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
            // Snapped trap below ghost
            DrawArmedTrap(gx, gy - 1.15);
            // Progress ring
            float frac = (float)Math.Clamp(sim.TugProgressSec / Math.Max(0.1, sim.Settings.TugDurationSec), 0.0, 1.0);
            DrawArc(gp, gr * 1.32f, -(float)(Math.PI * 0.5), -(float)(Math.PI * 0.5) + frac * (float)(Math.PI * 2.0), 32,
                new Color(0.98f, 0.88f, 0.42f), 5f);

            // 0.6 s lean warning & lunge arrow!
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

            // Beam loss grace ring
            if (sim.TugEngaged && sim.TugBeamLostTimer > 0.01)
            {
                float rem = (float)Math.Clamp(1.0 - sim.TugBeamLostTimer / sim.Settings.TugBeamGraceSec, 0.0, 1.0);
                DrawArc(gp, gr * 1.92f, -(float)(Math.PI * 0.5), -(float)(Math.PI * 0.5) + rem * (float)(Math.PI * 2.0), 24,
                    new Color(1.0f, 0.68f, 0.28f, 0.85f), 3.5f);
            }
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

        Color[] stepCols =
        [
            new(0.62f, 0.60f, 0.54f),
            new(0.56f, 0.72f, 0.84f),
            new(0.42f, 0.80f, 0.98f),
            new(0.68f, 0.94f, 1.0f)
        ];
        int step = sim.ThermometerStep;
        for (int i = 0; i < 4; i++)
        {
            var bar = new Rect2(bg.Position.X + 4, bg.End.Y - 12 - i * 13, 16, 10);
            DrawRect(bar, i <= step ? stepCols[step] : new Color(0.20f, 0.22f, 0.26f), true);
        }
    }

    private void DrawPartnerEarBubble(double p2x, double p2y)
    {
        var top = ToScreen(p2x, p2y + sim.Settings.PlayerHeight + 0.55);
        if (!sim.EarReady)
        {
            if (sim.Player2.StillTimer > 0.15)
            {
                float frac = (float)Math.Clamp(sim.Player2.StillTimer / sim.Settings.EarTrumpetStillSec, 0.0, 1.0);
                DrawArc(top, 14f, -(float)(Math.PI * 0.5), -(float)(Math.PI * 0.5) + frac * (float)(Math.PI * 2.0), 20,
                    new Color(0.70f, 0.82f, 0.94f, 0.75f), 2.5f);
            }
            return;
        }

        string sym = sim.EarReading switch
        {
            EarDirection.Here => "●",
            EarDirection.Left => "←",
            EarDirection.Right => "→",
            EarDirection.Up => "↑",
            EarDirection.Down => "↓",
            EarDirection.UpLeft => "↖",
            EarDirection.UpRight => "↗",
            EarDirection.DownLeft => "↙",
            EarDirection.DownRight => "↘",
            _ => "?"
        };

        var bubble = new Rect2(top.X - 24f, top.Y - 38f, 48f, 34f);
        DrawRect(bubble, new Color(0.14f, 0.16f, 0.20f, 0.94f), true);
        DrawRect(bubble, new Color(0.74f, 0.84f, 0.94f), false, 2f);
        DrawString(ThemeDB.FallbackFont, new Vector2(bubble.Position.X + 14f, bubble.Position.Y + 25f), sym, HorizontalAlignment.Left, -1, 24, new Color(0.92f, 0.96f, 1.0f));
    }

    private void DrawSoundEdgeRipple()
    {
        if (sim.LastSound.Kind == VillaSignKind.None) return;
        double age = sim.Time - sim.LastSound.Time;
        if (age > 1.5 || age < 0) return;

        float fade = (float)(1.0 - age / 1.5);
        float loud = (float)Math.Clamp(sim.LastSound.Loudness, 0.2, 1.0);
        bool right = sim.LastSound.Pan >= 0;
        float ex = right ? BaseW - 24f : 24f;
        float ey = TopBarH + (BaseH - TopBarH) * 0.45f;
        float rad = (18f + (float)age * 55f) * loud;
        var col = sim.LastSound.Kind is VillaSignKind.LampBlowout or VillaSignKind.DoorSlam
            ? new Color(1.0f, 0.65f, 0.42f, fade * 0.85f)
            : new Color(0.68f, 0.84f, 0.96f, fade * 0.72f * loud);

        float startA = right ? (float)(Math.PI * 0.65) : -(float)(Math.PI * 0.35);
        float endA = right ? (float)(Math.PI * 1.35) : (float)(Math.PI * 0.35);
        DrawArc(new Vector2(ex, ey), rad, startA, endA, 18, col, 3.5f);
        DrawArc(new Vector2(ex, ey), rad * 0.62f, startA, endA, 14, col, 2.5f);
    }

    private void DrawTopHud()
    {
        DrawRect(new Rect2(0, 0, BaseW, TopBarH), new Color(0.06f, 0.068f, 0.082f, 0.94f), true);
        DrawLine(new Vector2(0, TopBarH), new Vector2(BaseW, TopBarH), new Color(0.24f, 0.26f, 0.30f), 2f);

        // 5 lantern flames (top-left)
        for (int i = 0; i < sim.Settings.MaxFlames; i++)
        {
            var fp = new Vector2(36f + i * 32f, 34f);
            bool lit = i < sim.Flames;
            DrawCircle(fp, 10f, lit ? new Color(1.0f, 0.82f, 0.36f) : new Color(0.20f, 0.22f, 0.26f));
            DrawArc(fp, 10f, 0, (float)(Math.PI * 2.0), 16, lit ? new Color(1.0f, 0.95f, 0.72f) : new Color(0.36f, 0.38f, 0.42f), 2f);
        }

        // Traps carried + Room indicator
        int roomNum = Math.Clamp((int)(sim.Player1.X / sim.Room.RoomWidth) + 1, 1, sim.Room.RoomCount);
        DrawString(ThemeDB.FallbackFont, new Vector2(216, 42), $"Traps: {sim.TrapsCarried}   Room {roomNum}/3", HorizontalAlignment.Left, -1, 20, new Color(0.78f, 0.82f, 0.86f));

        // Short goal line centered at top
        string goal = sim.GetGoalLine();
        DrawString(ThemeDB.FallbackFont, new Vector2(460, 42), goal, HorizontalAlignment.Center, 1000, 22, new Color(0.94f, 0.95f, 0.97f));

        // Compact controls reminder top-right (key symbols only)
        string keys = sim.Player2Active ? "1P: A/D Space E LMB RMB | 2P: Arrows Enter RShift" : "A/D Space E LMB RMB Q | Esc";
        DrawString(ThemeDB.FallbackFont, new Vector2(BaseW - 440, 41), keys, HorizontalAlignment.Right, 420, 16, new Color(0.58f, 0.62f, 0.68f));
    }

    private static double Lerp(double a, double b, double t) => a + (b - a) * t;

    private static double LerpAngle(double a, double b, double t)
    {
        double diff = b - a;
        while (diff > Math.PI) diff -= Math.PI * 2.0;
        while (diff < -Math.PI) diff += Math.PI * 2.0;
        return a + diff * t;
    }

    // -------------------------------------------------------------------------
    // Instrument-only recorder bot (strictly VillaSensorView, zero ghost cheats!)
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
        botFrightCooldown = 0;
        botStateTimer = 0;
    }

    private VillaFrameInput StepRecorderBot()
    {
        var view = sim.GetSensorView();
        var room = sim.Room;
        var spots = room.Spots;
        var lamps = room.Lamps;
        double dt = sim.Settings.FixedDt;
        botStateTimer += dt;
        if (botFrightCooldown > 0) botFrightCooldown -= dt;

        if (view.Outcome != VillaRoundOutcome.InProgress)
            return default;

        if (view.GhostInTugOfWar && view.GhostVisibleNow)
        {
            double gx = view.VisibleGhostX, gy = view.VisibleGhostY;
            double tfy = gy > 4.0 ? room.UpperFloorY : 0.0;
            double d = Math.Sqrt(Math.Pow(view.PlayerX - gx, 2) + Math.Pow(view.PlayerY - gy, 2));
            if (Math.Abs(view.PlayerY - tfy) > 1.5 || d > 11.0)
            {
                double sx = Math.Clamp(gx + (view.PlayerX <= gx ? -6.5 : 6.5), 2.0, room.TotalWidth - 2.0);
                return new VillaFrameInput(BotNav(room, view.PlayerX, view.PlayerY, sx, tfy) with { AimX = gx, AimY = gy, HasAim = true, BeamHeld = true }, default);
            }
            double mv = view.TugLungeState == 2 ? -view.TugLungeDir : 0.0;
            if (Math.Abs(view.PlayerX - gx) > 10.5) mv = Math.Sign(gx - view.PlayerX);
            return new VillaFrameInput(new VillaPlayerInput(MoveX: mv, AimX: gx, AimY: gy, HasAim: true, BeamHeld: true), default);
        }

        if (view.GhostHuntingNow)
        {
            var safe = lamps.OrderBy(l => Math.Abs(l.X - view.PlayerX) + Math.Abs((l.Floor == 0 ? 0.0 : room.UpperFloorY) - view.PlayerY) * 2.5 + (view.LitLampIds.Contains(l.Id) ? 0 : 8)).First();
            double ly = safe.Floor == 0 ? 0.0 : room.UpperFloorY;
            bool at = Math.Abs(view.PlayerX - safe.X) < 1.8 && Math.Abs(view.PlayerY - ly) < 1.5;
            botState = 0; botStateTimer = 0;
            return new VillaFrameInput(at ? new VillaPlayerInput(UsePressed: !view.LitLampIds.Contains(safe.Id) && (recordTick % 8 == 0)) : BotNav(room, view.PlayerX, view.PlayerY, safe.X, ly), default);
        }

        for (int i = 0; i < spots.Length; i++) botScores[i] = botScores[i] * 0.996 + 0.004;
        if (view.LastSound.Kind != VillaSignKind.None && view.LastSound.Time > botLastSoundTime + 1e-6)
        {
            botLastSoundTime = view.LastSound.Time;
            double expD = (1.0 - view.LastSound.Loudness) * 70.0;
            for (int i = 0; i < spots.Length; i++)
            {
                double dx = spots[i].X - view.PlayerX;
                bool panOk = Math.Abs(view.LastSound.Pan) < 0.12 || Math.Sign(dx) == Math.Sign(view.LastSound.Pan);
                double d = Math.Sqrt(dx * dx + Math.Pow(spots[i].Y + 1.0 - view.PlayerY, 2));
                botScores[i] *= (panOk ? 1.9 : 0.45) * (Math.Abs(d - expD) < 28.0 ? 1.8 : 0.7);
            }
        }
        if (view.ThermometerStep >= 0)
        {
            for (int i = 0; i < spots.Length; i++)
            {
                double dx = spots[i].X - view.PlayerX;
                double dy = (spots[i].Y + 1.15 - (view.PlayerY + 0.9)) * sim.Settings.ThermoFloorPenalty;
                double d = Math.Sqrt(dx * dx + dy * dy);
                int pred = d <= sim.Settings.ThermoStep3MaxDist ? 3 : d <= sim.Settings.ThermoStep2MaxDist ? 2 : d <= sim.Settings.ThermoStep1MaxDist ? 1 : 0;
                botScores[i] *= pred == view.ThermometerStep ? 1.45 : Math.Abs(pred - view.ThermometerStep) == 1 ? 0.85 : 0.35;
            }
        }
        if (view.EarReady && view.EarReading != EarDirection.None)
        {
            for (int i = 0; i < spots.Length; i++)
            {
                double edx = spots[i].X - view.PartnerX, edy = spots[i].Y + 1.15 - (view.PartnerY + 0.9);
                EarDirection pred = Math.Sqrt(edx * edx + edy * edy) <= 4.5 ? EarDirection.Here :
                    (Math.Abs(edx) > 4.2 ? Math.Sign(edx) : 0, Math.Abs(edy) > 2.6 ? Math.Sign(edy) : 0) switch
                    {
                        (0, > 0) => EarDirection.Up, (0, < 0) => EarDirection.Down, (> 0, 0) => EarDirection.Right, (< 0, 0) => EarDirection.Left,
                        (> 0, > 0) => EarDirection.UpRight, (< 0, > 0) => EarDirection.UpLeft, (> 0, < 0) => EarDirection.DownRight, (< 0, < 0) => EarDirection.DownLeft,
                        _ => EarDirection.Here
                    };
                botScores[i] *= pred == view.EarReading ? 1.9 : 0.55;
            }
        }
        double mx = botScores.Max();
        if (mx > 1e-9) for (int i = 0; i < spots.Length; i++) botScores[i] /= mx;

        int best = 0; double bestM = double.NegativeInfinity;
        for (int i = 0; i < spots.Length; i++)
        {
            double m = botScores[i] - Math.Sqrt(Math.Pow(view.PlayerX - spots[i].X, 2) + Math.Pow(view.PlayerY - spots[i].Y, 2)) * 0.0008;
            if (m > bestM) { bestM = m; best = i; }
        }

        if (botState == 0)
        {
            if (view.Time < botListenUntil)
                return new VillaFrameInput(new VillaPlayerInput(InstrumentHeld: true), default);
            var cand = spots[best];
            double dCand = Math.Sqrt(Math.Pow(view.PlayerX - cand.X, 2) + Math.Pow(view.PlayerY - cand.Y, 2));
            if (dCand <= 6.5 && Math.Abs(view.PlayerY - cand.Y) < 1.2 && view.ThermometerStep == 3 && botFrightCooldown <= 0)
            {
                botTargetGhostSpot = best;
                var horiz = cand.Neighbors.Where(n => spots[n].Floor == cand.Floor).ToArray();
                if (horiz.Length >= 2)
                {
                    int lId = horiz.OrderBy(n => spots[n].X).First();
                    int rId = horiz.OrderBy(n => spots[n].X).Last();
                    bool right = view.PlayerX <= cand.X;
                    botTrapSpot = right ? rId : lId;
                    botApproachX = right ? cand.X - 6.5 : cand.X + 6.5;
                }
                else
                {
                    botTrapSpot = horiz.Length == 1 ? horiz[0] : cand.Neighbors[0];
                    botApproachX = spots[botTrapSpot].X > cand.X ? Math.Max(2.0, cand.X - 4.8) : Math.Min(133.0, cand.X + 4.8);
                }
                botState = view.TrappedSpotIds.Contains(botTrapSpot) ? 4 : (view.TrapsCarried == 0 && view.TrappedSpotIds.Length > 0 ? 2 : 3);
                botStateTimer = 0;
                return new VillaFrameInput(new VillaPlayerInput(InstrumentHeld: true), default);
            }
            if ((dCand <= 3.5 && view.ThermometerStep < 3 && !view.EarReady) || (botStateTimer > 5.0 && !view.EarReady))
            {
                botListenUntil = view.Time + 1.15;
                botStateTimer = 0;
            }
            bool lightLamp = lamps.Any(l => !view.LitLampIds.Contains(l.Id) && Math.Abs(view.PlayerX - l.X) < 1.5 && Math.Abs(view.PlayerY - (l.Floor == 0 ? 0.0 : room.UpperFloorY)) < 1.2) && (recordTick % 10 == 0);
            return new VillaFrameInput(BotNav(room, view.PlayerX, view.PlayerY, cand.X, cand.Y) with { InstrumentHeld = true, UsePressed = lightLamp }, default);
        }
        if (botState == 2)
        {
            if (view.TrapsCarried > 0 || view.TrappedSpotIds.Length == 0) { botState = 3; botStateTimer = 0; return default; }
            var old = spots[view.TrappedSpotIds[0]];
            bool near = Math.Abs(view.PlayerX - old.X) < 1.6 && Math.Abs(view.PlayerY - old.Y) < 1.2;
            if (botStateTimer > 18.0) { botState = 0; botStateTimer = 0; }
            return new VillaFrameInput(near ? new VillaPlayerInput(UsePressed: recordTick % 8 == 0, InstrumentHeld: true) : BotNav(room, view.PlayerX, view.PlayerY, old.X, old.Y) with { InstrumentHeld = true }, default);
        }
        if (botState == 3)
        {
            if (view.TrappedSpotIds.Contains(botTrapSpot)) { botState = 4; botStateTimer = 0; return default; }
            var ts = spots[botTrapSpot];
            bool near = Math.Abs(view.PlayerX - ts.X) < 1.4 && Math.Abs(view.PlayerY - ts.Y) < 1.2;
            if (botStateTimer > 18.0) { botState = 0; botStateTimer = 0; }
            return new VillaFrameInput(near ? new VillaPlayerInput(UsePressed: !view.IsSettingTrap && (recordTick % 10 == 0), InstrumentHeld: true) : BotNav(room, view.PlayerX, view.PlayerY, ts.X, ts.Y) with { InstrumentHeld = true }, default);
        }

        // State 4: approach opposite side & shine beam!
        var gs = spots[botTargetGhostSpot];
        if (Math.Abs(view.PlayerX - botApproachX) >= 2.2 || Math.Abs(view.PlayerY - gs.Y) >= 1.2)
        {
            if (botStateTimer > 14.0) { botState = 0; botStateTimer = 0; }
            return new VillaFrameInput(BotNav(room, view.PlayerX, view.PlayerY, botApproachX, gs.Y) with { InstrumentHeld = true }, default);
        }
        if (view.ThermometerStep >= 0 && view.ThermometerStep < 3)
        {
            botState = 0; botStateTimer = 0; botListenUntil = view.Time + 1.1;
            return new VillaFrameInput(new VillaPlayerInput(InstrumentHeld: true), default);
        }
        if (view.GhostVisibleNow || botStateTimer > 16.0)
        {
            botFrightCooldown = 1.5; botState = 0; botStateTimer = 0; botListenUntil = view.Time + 1.1;
        }
        return new VillaFrameInput(new VillaPlayerInput(AimX: gs.X, AimY: gs.Y + 1.15, HasAim: true, BeamHeld: true, InstrumentHeld: true), default);
    }

    private static VillaPlayerInput BotNav(VillaRoomData room, double px, double py, double tx, double ty)
    {
        double navX = tx;
        bool jump = false, jumpHeld = false, dropDown = false;
        bool grounded = Math.Abs(py) < 0.15 || Math.Abs(py - room.UpperFloorY) < 0.15 || Math.Abs(py - 1.65) < 0.15 || Math.Abs(py - 3.30) < 0.15 || Math.Abs(py - 4.95) < 0.15;
        int curF = py > 5.2 ? 1 : 0;
        int dstF = ty > 5.2 ? 1 : 0;
        if (dstF > curF)
        {
            var st = room.Stairs.OrderBy(s => Math.Abs(s.X - px) + 0.35 * Math.Abs(s.X - tx)).First();
            if (py < 4.5) { navX = st.X; if (Math.Abs(px - st.X) < 1.6) { jump = grounded; jumpHeld = true; } }
            else { navX = tx >= st.X ? st.X + 2.6 : st.X - 2.6; jump = grounded; jumpHeld = true; }
        }
        else if (dstF < curF)
        {
            var st = room.Stairs.OrderBy(s => Math.Abs(s.X - px) + 0.35 * Math.Abs(s.X - tx)).First();
            navX = st.X;
            if (Math.Abs(px - st.X) < 1.35) dropDown = true;
        }
        else if (curF == 1)
        {
            double dir = Math.Sign(tx - px);
            foreach (var st in room.Stairs)
            {
                double ahead = (st.X - px) * dir;
                if (ahead > 0.6 && ahead < 2.6) { jump = grounded; jumpHeld = true; break; }
            }
            if (!grounded) jumpHeld = true;
        }
        else if (curF == 0 && py > 0.3 && ty < 0.5) dropDown = true;

        double dx = navX - px;
        return new VillaPlayerInput(Math.Abs(dx) < 0.25 ? 0.0 : Math.Sign(dx), jump, jumpHeld, dropDown);
    }
}
