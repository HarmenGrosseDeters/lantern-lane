using System.Diagnostics;
using Godot;
using LanternLane.Hunt.Core;

namespace LanternLane.Hunt.Godot;

/// <summary>
/// Step 1b native Windows Godot 4.8 host for the grey-room ghost hunt.
/// Owns HuntSimulation directly (no binary block), steps at fixed 1/60 s,
/// and linearly interpolates positions/angles between steps for fluid 120/144 Hz display.
/// </summary>
public sealed partial class HuntGameRoot : Node2D
{
    private const float BaseW = 1920f;
    private const float BaseH = 1080f;

    private HuntSimulation sim = null!;
    private ControlsConfig controls = null!;
    private HuntInputLayer inputLayer = null!;
    private HuntAudio audio = null!;

    private double accumulator;
    private double interpAlpha;
    private bool paused;
    private bool showDebug;
    private int currentSeed = 3;

    // Room transform inside 1920x1080 base viewport
    private float roomScale = 64f;
    private Vector2 roomOrigin;

    // Hover hint & pointer state
    private HuntTargetHint hoverHint;
    private Vector2 mouseWorld = new(10f, 3f);

    // Performance metrics (visible only when F3 or --debug is toggled)
    private double frameMsAvg = 16.67;
    private double frameMsWorst;
    private double lastClickToPictureMs;
    private long lastFrameTicks;
    private double fpsDisplay = 60.0;

    // Minimal pause menu (Esc only)
    private CanvasLayer pauseLayer = null!;
    private PanelContainer pauseCard = null!;

    // Optional headless verification modes (--capture-hunt / --record-hunt / --perf-canary / --smoke-test)
    private string? captureDir;
    private string? recordDir;
    private bool perfCanary;
    private bool smokeTest;
    private string? smokeOutputPath;
    private int perfFrames;
    private double perfSumMs;
    private double perfMaxMs;
    private double perfStepSumMs;
    private double perfStepMaxMs;
    private double perfClickSumMs;
    private int perfClickSamples;
    private int capturePhase;
    private int recordTick;
    private int recordSavedFrames;
    private int recordFpsStride = 2; // 30 fps PNG sequence for compact encoding/inspection
    private readonly List<string> perfLog = new();
    private bool captureExitPending;

    public override void _Ready()
    {
        controls = ControlsConfig.Load();
        inputLayer = new HuntInputLayer(controls);
        audio = new HuntAudio();
        AddChild(audio);

        ParseArgs();
        sim = new HuntSimulation(seed: currentSeed);
        ComputeRoomTransform();
        BuildPauseMenu();

        lastFrameTicks = Stopwatch.GetTimestamp();
        if (captureDir != null || recordDir != null || perfCanary || smokeTest)
        {
            DisplayServer.WindowSetTitle("Lantern Lane Hunt (Verification)");
        }
        else
        {
            DisplayServer.WindowSetTitle("Lantern Lane Hunt");
        }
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
            else if (arg.StartsWith("--capture-hunt=", StringComparison.Ordinal)) captureDir = arg[15..];
            else if (arg == "--capture-hunt") captureDir = System.IO.Path.GetFullPath("screenshots_hunt");
            else if (arg.StartsWith("--record-hunt=", StringComparison.Ordinal)) recordDir = arg[14..];
            else if (arg.StartsWith("--record-stride=", StringComparison.Ordinal) && int.TryParse(arg[16..], out int st)) recordFpsStride = Math.Max(1, st);
        }
    }

    private void ComputeRoomTransform()
    {
        float marginX = 64f;
        float marginY = 64f;
        float availW = BaseW - marginX * 2f;
        float availH = BaseH - marginY * 2f;
        roomScale = Math.Min(availW / (float)sim.Room.Width, availH / (float)sim.Room.Height);
        float rw = (float)sim.Room.Width * roomScale;
        float rh = (float)sim.Room.Height * roomScale;
        // Origin is bottom-left corner of the room in screen coordinates (Y-up world -> Y-down screen).
        roomOrigin = new Vector2((BaseW - rw) * 0.5f, (BaseH + rh) * 0.5f);
    }

    private Vector2 ToScreen(double wx, double wy) =>
        new(roomOrigin.X + (float)wx * roomScale, roomOrigin.Y - (float)wy * roomScale);

    private Vector2 ToWorld(Vector2 screen) =>
        new((screen.X - roomOrigin.X) / roomScale, (roomOrigin.Y - screen.Y) / roomScale);

    private void BuildPauseMenu()
    {
        pauseLayer = new CanvasLayer { Layer = 10, Visible = false };
        AddChild(pauseLayer);

        var dim = new ColorRect
        {
            Color = new Color(0.03f, 0.035f, 0.045f, 0.72f),
            AnchorRight = 1f,
            AnchorBottom = 1f
        };
        pauseLayer.AddChild(dim);

        var center = new CenterContainer { AnchorRight = 1f, AnchorBottom = 1f };
        pauseLayer.AddChild(center);

        pauseCard = new PanelContainer { CustomMinimumSize = new Vector2(360, 0) };
        var style = new StyleBoxFlat
        {
            BgColor = new Color(0.14f, 0.15f, 0.17f, 0.96f),
            BorderColor = new Color(0.48f, 0.50f, 0.54f, 1f),
            BorderWidthLeft = 2, BorderWidthRight = 2, BorderWidthTop = 2, BorderWidthBottom = 2,
            CornerRadiusTopLeft = 10, CornerRadiusTopRight = 10, CornerRadiusBottomLeft = 10, CornerRadiusBottomRight = 10,
            ContentMarginLeft = 28, ContentMarginRight = 28, ContentMarginTop = 24, ContentMarginBottom = 24
        };
        pauseCard.AddThemeStyleboxOverride("panel", style);
        center.AddChild(pauseCard);

        var vb = new VBoxContainer();
        vb.AddThemeConstantOverride("separation", 12);
        pauseCard.AddChild(vb);

        var title = new Label
        {
            Text = "II",
            HorizontalAlignment = HorizontalAlignment.Center
        };
        title.AddThemeFontSizeOverride("font_size", 32);
        title.AddThemeColorOverride("font_color", new Color(0.90f, 0.91f, 0.94f));
        vb.AddChild(title);

        vb.AddChild(MakePauseButton("Resume (Esc)", () => SetPaused(false)));
        vb.AddChild(MakePauseButton("Restart (R)", RestartRun));
        vb.AddChild(MakePauseButton("Fullscreen (F11)", ToggleFullscreen));
        vb.AddChild(MakePauseButton("Quit", () => GetTree().Quit()));
    }

    private static Button MakePauseButton(string text, Action onClick)
    {
        var b = new Button
        {
            Text = text,
            CustomMinimumSize = new Vector2(0, 48)
        };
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
        inputLayer.ResetMatchState();
        accumulator = 0.0;
        interpAlpha = 0.0;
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
        if (captureDir != null || recordDir != null) return;
        inputLayer.HandleEvent(@event);

        if (inputLayer.FullscreenRequested)
        {
            inputLayer.FullscreenRequested = false;
            ToggleFullscreen();
        }
        if (inputLayer.PauseRequested)
        {
            inputLayer.PauseRequested = false;
            SetPaused(!paused);
        }
        if (inputLayer.RestartRequested)
        {
            inputLayer.RestartRequested = false;
            RestartRun();
        }
        if (inputLayer.DebugToggleRequested)
        {
            inputLayer.DebugToggleRequested = false;
            showDebug = !showDebug;
        }
    }

    public override void _Process(double delta)
    {
        if (captureExitPending) return;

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
                sim.StepFixed(new HuntFrameInput(
                    new PlayerInput(MoveX: 1.0, AimX: 9.0, AimY: 2.5, HasAim: true, FocusHeld: true),
                    default));
                stepSum += sim.LastStepMs;
            }
            var hint = sim.GetReachableTarget(sim.Lamps[0].X, sim.Lamps[0].Y);
            string msg = $"SMOKE_OK ticks={sim.Tick} visVerts={sim.CurrentVisibility.VertexCount} avgStepMs={stepSum / 30.0:F3} controls={controls.SourcePath} hint={hint.Kind}";
            Console.WriteLine(msg);
            if (!string.IsNullOrEmpty(smokeOutputPath))
                System.IO.File.WriteAllText(smokeOutputPath, msg + System.Environment.NewLine);
            captureExitPending = true;
            GetTree().Quit(0);
            return;
        }

        if (perfCanary)
        {
            long clickT0 = Stopwatch.GetTimestamp();
            double stepT = Math.Clamp(delta, 0.0, 0.05);
            accumulator += stepT;
            while (accumulator >= sim.Settings.FixedDt)
            {
                sim.StepFixed(new HuntFrameInput(
                    new PlayerInput(MoveX: Math.Sin(perfFrames * 0.06), AimX: 12 + Math.Cos(perfFrames * 0.08) * 6, AimY: 3 + Math.Sin(perfFrames * 0.08) * 2, HasAim: true, FocusHeld: true),
                    default));
                perfStepSumMs += sim.LastStepMs;
                if (sim.LastStepMs > perfStepMaxMs) perfStepMaxMs = sim.LastStepMs;
                accumulator -= sim.Settings.FixedDt;
            }
            interpAlpha = Math.Clamp(accumulator / sim.Settings.FixedDt, 0.0, 1.0);
            hoverHint = sim.GetReachableTarget(mouseWorld.X, mouseWorld.Y);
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
            QueueRedraw();
            if (perfFrames >= 220)
            {
                int n = perfFrames - 20;
                double avgF = perfSumMs / n;
                Console.WriteLine($"PERF_CANARY frames={n} fps={1000.0 / avgF:F1} frameAvgMs={avgF:F2} frameWorstMs={perfMaxMs:F2} csharpAvgMs={perfStepSumMs / perfFrames:F3} csharpWorstMs={perfStepMaxMs:F3} clickToDrawAvgMs={(perfClickSamples > 0 ? perfClickSumMs / perfClickSamples : 0):F3}");
                captureExitPending = true;
                GetTree().Quit();
            }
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
                var frameInput = inputLayer.ConsumeFixedStepInput(sim, mouseWorld.X, mouseWorld.Y, allowGamepad: true);
                sim.StepFixed(frameInput);
                audio.PlayEvents(sim.EventMask);
                accumulator -= fixedDt;
                safety++;
            }
            interpAlpha = Math.Clamp(accumulator / fixedDt, 0.0, 1.0);
        }

        hoverHint = sim.GetReachableTarget(mouseWorld.X, mouseWorld.Y);

        if (inputLayer.PendingInputLatencyMeasure)
        {
            lastClickToPictureMs = (Stopwatch.GetTimestamp() - inputLayer.LastInputTimestampTicks) * 1000.0 / Stopwatch.Frequency;
            inputLayer.PendingInputLatencyMeasure = false;
        }

        QueueRedraw();
    }

    private void StepCaptureMode()
    {
        System.IO.Directory.CreateDirectory(captureDir!);
        if (capturePhase == 0)
        {
            // Run 60 warmup ticks for real timing metrics.
            sim.Reset(3);
            double sumMs = 0, worstMs = 0;
            for (int i = 0; i < 60; i++)
            {
                long clickT0 = Stopwatch.GetTimestamp();
                sim.StepFixed(new HuntFrameInput(
                    new PlayerInput(MoveX: i < 20 ? 1.0 : 0.0, AimX: 9.0, AimY: 2.2, HasAim: true, FocusHeld: true),
                    default));
                double stepMs = sim.LastStepMs;
                sumMs += stepMs;
                if (stepMs > worstMs) worstMs = stepMs;
                lastClickToPictureMs = (Stopwatch.GetTimestamp() - clickT0) * 1000.0 / Stopwatch.Frequency;
            }
            perfLog.Add($"C# step avg/worst (60 ticks): {sumMs / 60.0:F3} ms / {worstMs:F3} ms");
            mouseWorld = new Vector2((float)sim.Lamps[0].X, (float)sim.Lamps[0].Y);
            hoverHint = sim.GetReachableTarget(mouseWorld.X, mouseWorld.Y);
            capturePhase = 1;
            return;
        }
        if (capturePhase == 1)
        {
            SaveViewportPng(System.IO.Path.Combine(captureDir!, "hunt1b_01_room.png"));
            // Move Lighter near Lamp 0 & hover Lamp 0 so highlight shows clearly.
            sim.Lighter.X = sim.Lamps[0].X - 0.6;
            sim.Lighter.Y = 0.0;
            sim.StepFixed(new HuntFrameInput(
                new PlayerInput(AimX: sim.Lamps[0].X, AimY: sim.Lamps[0].Y, HasAim: true, FocusHeld: true),
                default));
            mouseWorld = new Vector2((float)sim.Lamps[0].X, (float)sim.Lamps[0].Y);
            hoverHint = sim.GetReachableTarget(mouseWorld.X, mouseWorld.Y);
            capturePhase = 2;
            return;
        }
        if (capturePhase == 2)
        {
            SaveViewportPng(System.IO.Path.Combine(captureDir!, "hunt1b_02_hover_lamp.png"));
            // Stage cornered ghost on right ground sheet with door closed, all 3 lamps lit, and visible 0.4 s warning ring!
            sim.Reset(0);
            foreach (var l in sim.Lamps) l.Lit = true;
            // Drive bot with seed 0 (or until Cornered) so capture genuinely shows the cornered ghost & burst warning ring.
            for (int t = 0; t < 4800 && sim.GhostPhase != GhostPhase.Cornered; t++)
            {
                sim.StepFixed(ComputeBotInput(sim, twoPlayers: true, t));
            }
            for (int t = 0; t < 300 && sim.BurstState != 1; t++)
            {
                sim.StepFixed(ComputeBotInput(sim, twoPlayers: true, 4800 + t));
            }
            mouseWorld = new Vector2((float)sim.GhostX, (float)sim.GhostY);
            hoverHint = sim.GetReachableTarget(mouseWorld.X, mouseWorld.Y);
            perfLog.Add($"Cornered shot state: phase={sim.GhostPhase}, burstState={sim.BurstState}, door={sim.DoorClosed}, hidden={sim.HiddenSheetId}, G=({sim.GhostX:F1},{sim.GhostY:F1})");
            capturePhase = 3;
            return;
        }
        if (capturePhase == 3)
        {
            SaveViewportPng(System.IO.Path.Combine(captureDir!, "hunt1b_03_cornered_2p.png"));
            SetPaused(true);
            capturePhase = 4;
            return;
        }
        if (capturePhase == 4)
        {
            SaveViewportPng(System.IO.Path.Combine(captureDir!, "hunt1b_04_pause.png"));
            perfLog.Add($"Capture-run FPS (includes SavePng overhead): {fpsDisplay:F1}, last click-to-draw: {lastClickToPictureMs:F3} ms");
            System.IO.File.WriteAllLines(System.IO.Path.Combine(captureDir!, "perf_report.txt"), perfLog);
            captureExitPending = true;
            GetTree().Quit();
        }
    }

    private void StepRecordMode()
    {
        System.IO.Directory.CreateDirectory(recordDir!);
        if (recordTick == 0)
        {
            sim.Reset(currentSeed);
            showDebug = false;
        }

        // Advance simulation by 1 fixed tick per rendered frame during headless recording.
        var inp = ComputeBotInput(sim, twoPlayers: true, recordTick);
        sim.StepFixed(inp);
        mouseWorld = new Vector2((float)(sim.Lamps.FirstOrDefault(l => !l.Lit)?.X ?? sim.GhostX),
                                 (float)(sim.Lamps.FirstOrDefault(l => !l.Lit)?.Y ?? sim.GhostY));
        hoverHint = sim.GetReachableTarget(mouseWorld.X, mouseWorld.Y);
        interpAlpha = 1.0;

        if (recordTick % recordFpsStride == 0)
        {
            string name = System.IO.Path.Combine(recordDir!, $"frame_{recordSavedFrames:D5}.png");
            SaveViewportPng(name);
            recordSavedFrames++;
        }
        recordTick++;

        // Stop 2.5 s after Victory Complete (or cap at 120 s = 7200 ticks).
        if ((sim.GhostPhase == GhostPhase.Complete && recordTick > 60 * 35) || recordTick >= 60 * 120)
        {
            if (recordSavedFrames < 5 || recordTick >= 60 * 120 || sim.GhostPhase == GhostPhase.Complete)
            {
                if (recordTick % 90 == 0 || recordTick >= 60 * 120 || sim.GhostPhase == GhostPhase.Complete)
                {
                    System.IO.File.WriteAllText(
                        System.IO.Path.Combine(recordDir!, "record_meta.txt"),
                        $"seed={currentSeed}\nticks={recordTick}\nsavedFrames={recordSavedFrames}\nstride={recordFpsStride}\nphase={sim.GhostPhase}\ncatchCount={sim.CatchCount}\nsimTime={sim.Time:F2}\n");
                    captureExitPending = true;
                    GetTree().Quit();
                }
            }
        }
    }

    private void SaveViewportPng(string path)
    {
        RenderingServer.ForceDraw();
        var img = GetViewport().GetTexture().GetImage();
        img.SavePng(path);
    }

    private static double Lerp(double a, double b, double t) => a + (b - a) * t;

    private static double LerpAngle(double a, double b, double t)
    {
        double diff = b - a;
        while (diff > Math.PI) diff -= Math.PI * 2.0;
        while (diff < -Math.PI) diff += Math.PI * 2.0;
        return a + diff * t;
    }

    public override void _Draw()
    {
        double a = interpAlpha;
        float rw = (float)sim.Room.Width * roomScale;
        float rh = (float)sim.Room.Height * roomScale;
        var roomRect = new Rect2(roomOrigin.X, roomOrigin.Y - rh, rw, rh);

        // Background & room interior (plain grey shapes, whole room always visible).
        DrawRect(new Rect2(0, 0, BaseW, BaseH), new Color(0.055f, 0.06f, 0.072f), true);
        DrawRect(roomRect, new Color(0.165f, 0.172f, 0.188f), true);
        DrawRect(roomRect, new Color(0.32f, 0.335f, 0.365f), false, 3f);

        // Subtle wall thickness border
        float wt = (float)sim.Room.WallThickness * roomScale;
        var innerRect = new Rect2(roomRect.Position.X + wt, roomRect.Position.Y + wt * 0.7f, rw - wt * 2f, rh - wt * 0.7f);
        DrawRect(new Rect2(roomRect.Position.X, roomRect.Position.Y, wt, rh), new Color(0.24f, 0.25f, 0.27f), true);
        DrawRect(new Rect2(roomRect.End.X - wt, roomRect.Position.Y, wt, rh), new Color(0.24f, 0.25f, 0.27f), true);
        DrawRect(new Rect2(roomRect.Position.X, roomRect.Position.Y, rw, wt * 0.7f), new Color(0.24f, 0.25f, 0.27f), true);

        // Warm lamp pools (underneath entities).
        foreach (var lamp in sim.Lamps)
        {
            if (!lamp.Lit) continue;
            var lp = ToScreen(lamp.X, lamp.Y);
            float lr = (float)sim.Settings.LampLightRadius * roomScale;
            DrawCircle(lp, lr, new Color(1.0f, 0.78f, 0.34f, 0.09f));
            DrawCircle(lp, lr * 0.62f, new Color(1.0f, 0.80f, 0.38f, 0.12f));
            DrawCircle(lp, lr * 0.32f, new Color(1.0f, 0.86f, 0.48f, 0.16f));
        }

        // Interpolated Lighter & Tinkerer positions.
        double lx = Lerp(sim.PrevLighterX, sim.Lighter.X, a);
        double ly = Lerp(sim.PrevLighterY, sim.Lighter.Y, a);
        double la = LerpAngle(sim.PrevLighterAim, sim.Lighter.AimAngleRad, a);
        double tx = Lerp(sim.PrevTinkererX, sim.Tinkerer.X, a);
        double ty = Lerp(sim.PrevTinkererY, sim.Tinkerer.Y, a);
        double gx = Lerp(sim.PrevGhostX, sim.GhostX, a);
        double gy = Lerp(sim.PrevGhostY, sim.GhostY, a);
        double hx = Lerp(sim.PrevHookTipX, sim.HookTipX, a);
        double hy = Lerp(sim.PrevHookTipY, sim.HookTipY, a);

        // Warm ray-clipped lantern visibility polygon from LanternLane.Core (clipped inside room walls!).
        var vis = sim.CurrentVisibility;
        if (vis.VertexCount >= 3)
        {
            double dlx = lx - sim.Lighter.X;
            double dly = ly - sim.Lighter.Y;
            var rawPts = new Vector2[vis.VertexCount];
            for (int i = 0; i < vis.VertexCount; i++)
                rawPts[i] = ToScreen(vis[i].x + dlx, vis[i].y + dly);

            Vector2[] clipBox =
            [
                innerRect.Position,
                new Vector2(innerRect.End.X, innerRect.Position.Y),
                innerRect.End,
                new Vector2(innerRect.Position.X, innerRect.End.Y)
            ];
            var clipped = Geometry2D.IntersectPolygons(rawPts, clipBox);
            var fillCol = sim.Lighter.FocusHeld
                ? new Color(1.0f, 0.84f, 0.44f, sim.BeamAssistLocked ? 0.30f : 0.24f)
                : new Color(1.0f, 0.80f, 0.42f, 0.16f);
            var edgeCol = sim.Lighter.FocusHeld
                ? new Color(1.0f, 0.90f, 0.62f, sim.BeamAssistLocked ? 0.55f : 0.35f)
                : new Color(1.0f, 0.82f, 0.48f, 0.18f);

            foreach (var poly in clipped)
            {
                if (poly.Length < 3) continue;
                DrawColoredPolygon(poly, fillCol);
                for (int i = 0; i < poly.Length; i++)
                    DrawLine(poly[i], poly[(i + 1) % poly.Length], edgeCol, sim.Lighter.FocusHeld ? 2f : 1f, true);
            }
        }

        // Platforms (solid ground + one-way upper floor & steps).
        foreach (var p in sim.Room.Platforms)
        {
            var topLeft = ToScreen(p.X, p.Y + p.H);
            var rect = new Rect2(topLeft.X, topLeft.Y, (float)p.W * roomScale, (float)p.H * roomScale);
            DrawRect(rect, p.OneWay ? new Color(0.36f, 0.375f, 0.405f) : new Color(0.28f, 0.295f, 0.32f), true);
            DrawLine(new Vector2(rect.Position.X, rect.Position.Y), new Vector2(rect.End.X, rect.Position.Y),
                new Color(0.56f, 0.58f, 0.62f), 2f);
        }

        // Barred door.
        var door = sim.Room.Door;
        var dTop = ToScreen(door.X, door.Y + door.H);
        var dRect = new Rect2(dTop.X, dTop.Y, (float)door.W * roomScale, (float)door.H * roomScale);
        bool hoverDoor = hoverHint.Kind == HuntTargetKind.Door;
        if (sim.DoorClosed)
        {
            DrawRect(dRect, hoverDoor ? new Color(0.68f, 0.72f, 0.78f) : new Color(0.52f, 0.54f, 0.58f), true);
            DrawRect(dRect, hoverDoor ? new Color(1.0f, 0.94f, 0.74f) : new Color(0.75f, 0.78f, 0.82f), false, hoverDoor ? 3f : 2f);
        }
        else
        {
            DrawRect(dRect, new Color(0.35f, 0.37f, 0.40f, 0.22f), true);
            DrawRect(dRect, hoverDoor ? new Color(1.0f, 0.92f, 0.64f, 0.95f) : new Color(0.48f, 0.50f, 0.54f, 0.55f), false, hoverDoor ? 3f : 1.5f);
        }

        // 5 dust sheets (ONLY the ghost's sheet breathes).
        for (int i = 0; i < sim.Sheets.Length; i++)
        {
            var s = sim.Sheets[i];
            double pulled = Lerp(sim.PrevSheetPulled[i], s.PulledFraction, a);
            double breath = Lerp(sim.PrevSheetBreath[i], s.BreathOffset, a);
            bool hoverSheet = hoverHint.Kind == HuntTargetKind.Sheet && hoverHint.Index == s.Id;
            bool lit = sim.IsSheetLitByLamp(i);

            float sw = (float)s.W * roomScale;
            float sh = (float)s.H * roomScale;
            float shiftX = (float)pulled * sw * 0.78f;
            float bOff = (float)breath * roomScale;
            var tl = ToScreen(s.X, s.Y + s.H) + new Vector2(shiftX, -bOff);
            var sr = new Rect2(tl.X, tl.Y, sw * (float)(1.0 - pulled * 0.55), sh + bOff);

            var col = lit ? new Color(0.68f, 0.64f, 0.55f, 0.92f)
                    : hoverSheet ? new Color(0.62f, 0.64f, 0.68f, 0.94f)
                    : new Color(0.44f, 0.46f, 0.50f, 0.88f);
            DrawRect(sr, col, true);
            DrawRect(sr, hoverSheet ? new Color(1.0f, 0.94f, 0.70f) : new Color(0.62f, 0.64f, 0.68f), false, hoverSheet ? 3.5f : 1.5f);

            // Subtle breathing arch top when ghost hides inside.
            if (breath > 0.005)
                DrawArc(new Vector2(sr.Position.X + sr.Size.X * 0.5f, sr.Position.Y + 4f), sr.Size.X * 0.38f, (float)Math.PI, (float)(Math.PI * 2.0), 16, new Color(0.80f, 0.86f, 0.94f, 0.35f), 2f);
        }

        // 3 lamps.
        foreach (var lamp in sim.Lamps)
        {
            var lp = ToScreen(lamp.X, lamp.Y);
            bool hoverLamp = hoverHint.Kind == HuntTargetKind.Lamp && hoverHint.Index == lamp.Id;
            // Cord to ceiling/floor above
            var topY = lamp.Y < 5.0 ? ToScreen(lamp.X, 6.0) : ToScreen(lamp.X, sim.Room.Height - sim.Room.WallThickness);
            DrawLine(topY, lp, new Color(0.40f, 0.42f, 0.45f), 2f);
            if (hoverLamp)
                DrawCircle(lp, 26f, new Color(1.0f, 0.92f, 0.62f, 0.32f));
            DrawCircle(lp, 14f, lamp.Lit ? new Color(1.0f, 0.86f, 0.45f) : new Color(0.30f, 0.32f, 0.36f));
            DrawArc(lp, 14f, 0f, (float)(Math.PI * 2.0), 24,
                lamp.Lit ? new Color(1.0f, 0.95f, 0.72f) : (hoverLamp ? new Color(1.0f, 0.92f, 0.62f) : new Color(0.55f, 0.58f, 0.62f)),
                hoverLamp ? 3f : 2f);
        }

        // Ghost (cold glow, warning ring before bursts, struggle progress ring).
        if (sim.GhostPhase != GhostPhase.Hidden && sim.GhostPhase != GhostPhase.Complete)
        {
            var gp = ToScreen(gx, gy);
            float gr = (float)sim.Settings.GhostRadius * roomScale;
            bool hoverGhost = hoverHint.Kind == HuntTargetKind.Ghost;

            // Cold glow halo
            float haloA = sim.GhostPhase == GhostPhase.Tired ? 0.28f : 0.20f;
            DrawCircle(gp, gr * 1.9f, new Color(0.42f, 0.76f, 1.0f, haloA));
            if (hoverGhost)
                DrawArc(gp, gr * 1.45f, 0f, (float)(Math.PI * 2.0), 32, new Color(1.0f, 0.94f, 0.68f, 0.9f), 3.5f);

            // 0.4 s visible warning ring before burst!
            if (sim.BurstState == 1)
                DrawArc(gp, gr * 1.55f + (float)Math.Sin(Time.GetTicksMsec() * 0.04) * 4f, 0f, (float)(Math.PI * 2.0), 32, new Color(1.0f, 0.46f, 0.34f, 0.95f), 4f);
            else if (sim.BurstState == 2)
                DrawArc(gp, gr * 1.65f, 0f, (float)(Math.PI * 2.0), 32, new Color(1.0f, 0.25f, 0.25f, 0.85f), 5f);

            var bodyCol = sim.GhostPhase == GhostPhase.Tired ? new Color(0.62f, 0.82f, 0.96f, 0.85f)
                        : sim.GhostPhase == GhostPhase.Caught ? new Color(0.75f, 0.92f, 1.0f, 0.55f)
                        : new Color(0.72f, 0.88f, 1.0f, 0.94f);
            DrawCircle(gp, gr, bodyCol);
            // Simple eyes
            DrawCircle(gp + new Vector2(-gr * 0.28f, -gr * 0.14f), gr * 0.14f, new Color(0.08f, 0.12f, 0.18f));
            DrawCircle(gp + new Vector2(gr * 0.28f, -gr * 0.14f), gr * 0.14f, new Color(0.08f, 0.12f, 0.18f));

            // Struggle / tiredness arc around ghost
            if (sim.GhostPhase is GhostPhase.Cornered or GhostPhase.Tired)
            {
                float frac = sim.GhostPhase == GhostPhase.Tired ? 1f
                           : sim.StruggleTotalSec > 0 ? (float)Math.Clamp(sim.StruggleProgressSec / sim.StruggleTotalSec, 0.0, 1.0) : 0f;
                DrawArc(gp, gr * 1.24f, -(float)(Math.PI * 0.5), -(float)(Math.PI * 0.5) + frac * (float)(Math.PI * 2.0), 32,
                    sim.GhostPhase == GhostPhase.Tired ? new Color(0.98f, 0.88f, 0.42f) : new Color(0.45f, 0.82f, 1.0f), 4f);
            }

            // Faint grace timer arc when beam is lost
            if (sim.BeamLostTimer > 0.01 && sim.GhostPhase is GhostPhase.Cornered or GhostPhase.Tired)
            {
                float lost = (float)Math.Clamp(sim.BeamLostTimer / sim.Settings.GhostBeamGraceSec, 0.0, 1.0);
                DrawArc(gp, gr * 1.82f, -(float)(Math.PI * 0.5), -(float)(Math.PI * 0.5) + (1f - lost) * (float)(Math.PI * 2.0), 28,
                    new Color(1.0f, 0.65f, 0.30f, 0.75f), 3f);
            }
        }

        // Hook line (Tinkerer).
        if (sim.HookState != HookState.Idle)
        {
            var hand = ToScreen(tx, ty + sim.Settings.PlayerHeight * 0.62);
            var tip = ToScreen(hx, hy);
            DrawLine(hand, tip, new Color(0.86f, 0.90f, 0.96f, 0.95f), 3f, true);
            DrawCircle(tip, 7f, sim.HookState == HookState.LatchedGhost ? new Color(1.0f, 0.88f, 0.42f) : new Color(0.90f, 0.92f, 0.95f));
        }

        // Children (plain grey shapes with crisp active border and lock pip).
        DrawChild(lx, ly, la, isLighter: true, isActive: sim.Player2Active || sim.ActiveChild == 0, locked: sim.Lighter.HoldingLock);
        DrawChild(tx, ty, sim.Tinkerer.AimAngleRad, isLighter: false, isActive: sim.Player2Active || sim.ActiveChild == 1, locked: sim.Tinkerer.HoldingLock);

        // Minimal pointer dot when playing live.
        if (captureDir == null && recordDir == null && !paused)
        {
            var mp = inputLayer.MouseScreenPos;
            DrawArc(mp, hoverHint.Kind != HuntTargetKind.None ? 9f : 6f, 0f, (float)(Math.PI * 2.0), 16,
                hoverHint.Kind != HuntTargetKind.None ? new Color(1.0f, 0.92f, 0.58f, 0.95f) : new Color(0.90f, 0.92f, 0.96f, 0.65f), 2f);
        }

        // Optional minimal key symbols hint along bottom margin (no prose/menus).
        if (sim.GhostPhase == GhostPhase.Complete)
        {
            DrawString(ThemeDB.FallbackFont, new Vector2(BaseW * 0.5f - 24f, 44f), "★  R", HorizontalAlignment.Center, -1, 28, new Color(1.0f, 0.88f, 0.45f));
        }

        // Optional ?debug / F3 overlay (hidden by default).
        if (showDebug)
        {
            var f = ThemeDB.FallbackFont;
            string line = $"FPS {fpsDisplay:F1} | frame {frameMsAvg:F2}/{frameMsWorst:F2} ms | C# {sim.LastStepMs:F3} ms | click→draw {lastClickToPictureMs:F2} ms | alpha {interpAlpha:F2} | {sim.GhostPhase}";
            DrawRect(new Rect2(16, 12, 920, 32), new Color(0f, 0f, 0f, 0.65f), true);
            DrawString(f, new Vector2(24, 34), line, HorizontalAlignment.Left, -1, 18, new Color(0.92f, 0.95f, 0.98f));
        }
    }

    private void DrawChild(double wx, double wy, double aimRad, bool isLighter, bool isActive, bool locked)
    {
        float hw = (float)sim.Settings.PlayerHalfWidth * roomScale;
        float h = (float)sim.Settings.PlayerHeight * roomScale;
        var bl = ToScreen(wx - sim.Settings.PlayerHalfWidth, wy);
        var rect = new Rect2(bl.X, bl.Y - h, hw * 2f, h);

        var fill = isLighter ? new Color(0.76f, 0.72f, 0.62f) : new Color(0.56f, 0.62f, 0.68f);
        DrawRect(rect, fill, true);
        DrawRect(rect, isActive ? new Color(0.98f, 0.98f, 0.98f) : new Color(0.32f, 0.34f, 0.38f), false, isActive ? 3.5f : 1.5f);

        // Aim marker dot (lantern for Lighter, hook notch for Tinkerer).
        var eye = ToScreen(wx, wy + sim.Settings.PlayerHeight * 0.65);
        var dir = new Vector2((float)Math.Cos(aimRad), -(float)Math.Sin(aimRad));
        DrawCircle(eye + dir * (hw * 1.1f), isLighter ? 7f : 5f,
            isLighter ? new Color(1.0f, 0.86f, 0.45f) : new Color(0.84f, 0.88f, 0.94f));

        // Lock indicator dot when swapped away holding focus or hook line.
        if (locked)
            DrawCircle(new Vector2(rect.Position.X + rect.Size.X * 0.5f, rect.Position.Y - 12f), 5f, new Color(1.0f, 0.84f, 0.36f));

        // Single-letter button symbol only (L / T).
        DrawString(ThemeDB.FallbackFont, new Vector2(rect.Position.X + rect.Size.X * 0.5f - 6f, rect.Position.Y + 24f),
            isLighter ? "L" : "T", HorizontalAlignment.Left, -1, 18, new Color(0.10f, 0.11f, 0.14f));
    }

    private static HuntFrameInput ComputeBotInput(HuntSimulation sim, bool twoPlayers, int t)
    {
        if (sim.GhostPhase is GhostPhase.Caught or GhostPhase.Complete)
            return new HuntFrameInput(default, default, Player2Active: twoPlayers);

        var lTarget = sim.Lamps.FirstOrDefault(l => !l.Lit);
        bool needDoorClose = !sim.DoorClosed;
        double gx = sim.GhostX, gy = sim.GhostY;
        var hs = sim.Sheets[sim.HiddenSheetId];

        PlayerInput lIn;
        if (lTarget != null)
            lIn = BotSteer(sim.Lighter, lTarget.X, lTarget.Y - 2.0, lTarget.X, lTarget.Y, true, false, (t % 10 == 0), false);
        else
            lIn = BotSteer(sim.Lighter, Math.Clamp(gx - 3.6, 1.5, 25.5), hs.Y, gx, gy, true, true, false, false);

        PlayerInput tIn;
        if (needDoorClose)
        {
            double standX = sim.Room.Door.X - 2.4;
            bool atDoor = Math.Abs(sim.Tinkerer.X - standX) < 1.1;
            bool faceDoor = sim.Tinkerer.Facing > 0 && sim.Tinkerer.X < sim.Room.Door.X - 0.5;
            tIn = BotSteer(sim.Tinkerer, standX, 0.0, 0, 0, false, false, false, atDoor && faceDoor && sim.HookState == HookState.Idle && (t % 18 == 0));
            if (atDoor && !faceDoor) tIn = tIn with { MoveX = 1.0 };
        }
        else if (sim.GhostPhase == GhostPhase.Tired)
        {
            double standX = Math.Clamp(gx - 2.8, 1.5, 25.5);
            bool faceGhost = (gx >= sim.Tinkerer.X && sim.Tinkerer.Facing > 0) || (gx < sim.Tinkerer.X && sim.Tinkerer.Facing < 0);
            tIn = BotSteer(sim.Tinkerer, standX, hs.Y, 0, 0, false, false, false, faceGhost && sim.HookState == HookState.Idle && (t % 10 == 0));
            if (Math.Abs(sim.Tinkerer.X - standX) < 0.8 && !faceGhost) tIn = tIn with { MoveX = gx >= sim.Tinkerer.X ? 1.0 : -1.0 };
        }
        else if (sim.GhostPhase == GhostPhase.Hidden)
        {
            double standX = Math.Clamp(hs.CenterX - 2.6, 1.5, 25.5);
            bool inRange = sim.Tinkerer.Y >= hs.Y - 0.4 && Math.Abs(sim.Tinkerer.Y - hs.Y) < 1.5 && Math.Abs(sim.Tinkerer.X - hs.CenterX) < 5.2;
            bool faceSheet = (hs.CenterX >= sim.Tinkerer.X && sim.Tinkerer.Facing > 0) || (hs.CenterX < sim.Tinkerer.X && sim.Tinkerer.Facing < 0);
            tIn = BotSteer(sim.Tinkerer, standX, hs.Y, 0, 0, false, false, false, inRange && faceSheet && sim.HookState == HookState.Idle && (t % 16 == 0));
            if (inRange && !faceSheet) tIn = tIn with { MoveX = hs.CenterX >= sim.Tinkerer.X ? 1.0 : -1.0 };
        }
        else
            tIn = BotSteer(sim.Tinkerer, Math.Clamp(gx - 3.0, 1.5, 25.5), hs.Y, 0, 0, false, false, false, false);

        return new HuntFrameInput(lIn, tIn, SwapPressed: false, Player2Active: twoPlayers);
    }

    private static PlayerInput BotSteer(ChildState c, double tx, double ty, double aimX, double aimY, bool hasAim, bool focus, bool use, bool smartHook)
    {
        double navX = tx;
        bool jump = false, jumpHeld = false;
        if (ty > 5.0 && c.Y < 6.1)
        {
            if (c.Y < 3.9)
            {
                navX = 16.3;
                if (Math.Abs(c.X - 16.3) < 2.2) { jump = c.Grounded; jumpHeld = true; }
            }
            else
            {
                navX = tx < 16.0 ? 12.6 : 19.8;
                jump = c.Grounded; jumpHeld = true;
            }
        }
        else if (ty < 2.0 && c.Y > 2.2)
        {
            navX = c.Y > 5.5 ? (c.X < 16.0 ? 15.6 : 16.9) : (c.X < 16.3 ? 13.6 : 19.0);
        }
        double dx = navX - c.X;
        double mv = Math.Abs(dx) < 0.35 ? 0.0 : Math.Sign(dx);
        return new PlayerInput(mv, jump, jumpHeld, aimX, aimY, hasAim, focus, smartHook, use, smartHook);
    }
}
