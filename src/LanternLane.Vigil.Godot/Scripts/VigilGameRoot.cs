using Godot;
using g3;
using LanternLane.Vigil.Core.Combat;
using LanternLane.Vigil.Core.World;

namespace LanternLane.Vigil.Godot;

/// <summary>
/// Standalone Godot 4.8 .NET 10 entry node for Lantern Lane — Vigil.
/// Wires <see cref="VigilSimulation"/> to <see cref="VigilPolygonRenderer"/>,
/// <see cref="VigilWorldOverlay"/> (level exits), <see cref="VigilShardPhysics2d"/>,
/// <see cref="VigilVfxSystem"/>, <see cref="VigilAudio"/> (polyphonic mixer),
/// <see cref="VigilCamera2d"/>, <see cref="VigilHud"/>, <see cref="VigilFrameUi"/>
/// (Title, Pause, Confirm Restart, Settings, Ending), and JSON saves/settings.
/// </summary>
public partial class VigilGameRoot : Node2D
{
    private const string SaveFilePath = "user://vigil_save.json";

    private VigilSimulation sim = null!;
    private VigilPolygonRenderer renderer = null!;
    private VigilWorldOverlay worldOverlay = null!;
    private VigilShardPhysics2d shardPhysics = null!;
    private VigilVfxSystem vfx = new();
    private VigilCamera2d cam = null!;
    private VigilAudio audio = null!;
    private VigilHud hud = null!;
    private VigilFrameUi frameUi = null!;
    private VigilSettings settings = null!;
    private readonly VigilInputLayer inputLayer = new();
    private readonly VigilInputLatch inputLatch = new();

    private CanvasLayer fxLayer = null!;
    private ShaderMaterial vignetteMat = null!;
    private float parryFlashFx;
    private float nearMissFx;
    private float hurtFlashFx;
    private float saveToastTimer;

    private double accumulator;
    private string activeLevelId = "chapel";
    private int runPerfectParries;
    private bool endingShownForCurrentRun;
    private float pendingEndingDelay = -1f;
    private GameScreenMode settingsReturnMode = GameScreenMode.Title;
    private GameScreenMode confirmReturnMode = GameScreenMode.Playing;
    private bool pendingRestartResetSave;

    // Headless / automated verification screenshot harness
    private bool captureMode;
    private int captureWaitFrames;
    private string? captureScreensDir;
    private int captureScreenStage;
    private int captureStageWait;

    public override void _Ready()
    {
        settings = VigilSettings.LoadOrDefault();
        inputLayer.Settings = settings;

        sim = new VigilSimulation(LevelLoader.LoadEmbedded("chapel"));

        shardPhysics = new VigilShardPhysics2d();
        AddChild(shardPhysics);

        renderer = new VigilPolygonRenderer
        {
            Sim = sim,
            ShardPhysics = shardPhysics,
            Vfx = vfx
        };
        AddChild(renderer);

        worldOverlay = new VigilWorldOverlay { Sim = sim };
        AddChild(worldOverlay);

        cam = new VigilCamera2d { TargetPos = VigilPolygonRenderer.WorldToPx(sim.Player.Position) };
        AddChild(cam);
        cam.MakeCurrent();
        cam.SnapToTarget();

        audio = new VigilAudio();
        AddChild(audio);
        audio.ApplySettings(settings);

        // Full-screen atmospheric vignette + combat flash shader
        fxLayer = new CanvasLayer { Layer = 8 };
        var vigShader = GD.Load<Shader>("res://Shaders/fog_vignette.gdshader");
        vignetteMat = new ShaderMaterial { Shader = vigShader };
        var vigRect = new ColorRect
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Material = vignetteMat
        };
        vigRect.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        fxLayer.AddChild(vigRect);
        AddChild(fxLayer);

        hud = new VigilHud { Sim = sim, Settings = settings };
        AddChild(hud);

        frameUi = new VigilFrameUi();
        AddChild(frameUi);
        frameUi.BindSettings(settings);
        WireFrameUiEvents();

        string[] args = OS.GetCmdlineUserArgs();
        string? multiDirArg = args.FirstOrDefault(a => a.StartsWith("--capture-screens=", StringComparison.Ordinal));
        if (!string.IsNullOrWhiteSpace(multiDirArg))
        {
            captureScreensDir = multiDirArg["--capture-screens=".Length..].Trim();
            captureScreenStage = 0;
            captureStageWait = 6;
            frameUi.UpdateTitleSaveSummary(ReadSaveData());
            EnterMode(GameScreenMode.Title);
            return;
        }

        if (args.Contains("--capture-vigil"))
        {
            captureMode = true;
            captureWaitFrames = 6;
            renderer.ShowDebug = true;
            hud.ShowDebug = true;
            EnterMode(GameScreenMode.Playing);
            return;
        }

        settings.ApplyDisplayMode(allowWindowResize: true);
        frameUi.UpdateTitleSaveSummary(ReadSaveData());
        EnterMode(GameScreenMode.Title);
    }

    private void WireFrameUiEvents()
    {
        frameUi.ContinueRequested += () =>
        {
            audio.PlayUiChime(true);
            var save = ReadSaveData();
            string levelId = !string.IsNullOrWhiteSpace(save?.LevelId) ? save!.LevelId : "chapel";
            LoadLevel(levelId, applySave: true, resetSaveFile: false);
            EnterMode(GameScreenMode.Playing);
        };

        frameUi.StartNewLevelRequested += levelId =>
        {
            audio.PlayUiChime(true);
            LoadLevel(levelId, applySave: false, resetSaveFile: false);
            EnterMode(GameScreenMode.Playing);
        };

        frameUi.ResumeRequested += () =>
        {
            audio.PlayUiChime(true);
            EnterMode(GameScreenMode.Playing);
        };

        frameUi.OpenSettingsRequested += () =>
        {
            audio.PlayUiChime(true);
            settingsReturnMode = frameUi.Mode;
            EnterMode(GameScreenMode.Settings);
        };

        frameUi.CloseSettingsRequested += () =>
        {
            audio.PlayUiChime(true);
            settings.Save();
            audio.ApplySettings(settings);
            settings.ApplyDisplayMode(allowWindowResize: captureScreensDir == null && !captureMode);
            EnterMode(settingsReturnMode);
        };

        frameUi.RequestRestartConfirm += () =>
        {
            audio.PlayUiChime(false);
            OpenRestartConfirm(returnMode: GameScreenMode.Paused, resetSave: false);
        };

        frameUi.ConfirmRestartYes += () =>
        {
            audio.PlayUiChime(true);
            LoadLevel(activeLevelId, applySave: false, resetSaveFile: pendingRestartResetSave);
            EnterMode(GameScreenMode.Playing);
        };

        frameUi.ConfirmRestartNo += () =>
        {
            audio.PlayUiChime(false);
            EnterMode(confirmReturnMode);
        };

        frameUi.ReturnToTitleRequested += () =>
        {
            audio.PlayUiChime(false);
            frameUi.UpdateTitleSaveSummary(ReadSaveData());
            EnterMode(GameScreenMode.Title);
        };

        frameUi.ContinueExploringRequested += () =>
        {
            audio.PlayUiChime(true);
            EnterMode(GameScreenMode.Playing);
        };

        frameUi.QuitRequested += () => GetTree().Quit();

        frameUi.SettingsChanged += () =>
        {
            audio.ApplySettings(settings);
            settings.ApplyDisplayMode(allowWindowResize: captureScreensDir == null && !captureMode);
            hud.Refresh();
        };

        frameUi.PreviewSoundRequested += () => audio.PlayPolyphonicPreviewChord();
    }

    public override void _Input(InputEvent @event)
    {
        if (captureMode || captureScreensDir != null) return;

        // Key rebinding capture takes top priority inside Settings
        if (frameUi.TryHandleKeyCapture(@event))
        {
            GetViewport().SetInputAsHandled();
            return;
        }

        if (@event is InputEventKey ke && ke.Pressed && !ke.Echo)
        {
            if (ke.Keycode == Key.Escape)
            {
                HandleEscapeKey();
                GetViewport().SetInputAsHandled();
                return;
            }

            if (frameUi.Mode == GameScreenMode.ConfirmRestart && (ke.Keycode == Key.Enter || ke.Keycode == Key.KpEnter))
            {
                audio.PlayUiChime(true);
                LoadLevel(activeLevelId, applySave: false, resetSaveFile: pendingRestartResetSave);
                EnterMode(GameScreenMode.Playing);
                GetViewport().SetInputAsHandled();
                return;
            }

            if (frameUi.Mode == GameScreenMode.Paused && ke.Keycode == Key.R)
            {
                OpenRestartConfirm(returnMode: GameScreenMode.Paused, resetSave: Input.IsKeyPressed(Key.Shift));
                GetViewport().SetInputAsHandled();
                return;
            }

            if (frameUi.Mode == GameScreenMode.Playing && ke.Keycode == Key.F4)
            {
                string next = activeLevelId == "combat_test_arena" ? "chapel" : "combat_test_arena";
                LoadLevel(next, applySave: false, resetSaveFile: false);
                GetViewport().SetInputAsHandled();
                return;
            }
        }

        if (frameUi.Mode == GameScreenMode.Playing)
            inputLayer.HandleFreehandInput(@event, ScreenToWorld);
    }

    private void HandleEscapeKey()
    {
        switch (frameUi.Mode)
        {
            case GameScreenMode.Playing:
                audio.PlayUiChime(false);
                frameUi.UpdatePauseContext(sim.LevelTitle, sim.CurrentRoom.Title);
                EnterMode(GameScreenMode.Paused);
                break;

            case GameScreenMode.Paused:
                audio.PlayUiChime(true);
                EnterMode(GameScreenMode.Playing);
                break;

            case GameScreenMode.ConfirmRestart:
                audio.PlayUiChime(false);
                EnterMode(confirmReturnMode);
                break;

            case GameScreenMode.Settings:
                audio.PlayUiChime(true);
                settings.Save();
                audio.ApplySettings(settings);
                EnterMode(settingsReturnMode);
                break;

            case GameScreenMode.Ending:
                audio.PlayUiChime(false);
                frameUi.UpdateTitleSaveSummary(ReadSaveData());
                EnterMode(GameScreenMode.Title);
                break;
        }
    }

    private void OpenRestartConfirm(GameScreenMode returnMode, bool resetSave)
    {
        confirmReturnMode = returnMode;
        pendingRestartResetSave = resetSave;
        frameUi.UpdateConfirmContext(sim.LevelTitle, resetSave);
        EnterMode(GameScreenMode.ConfirmRestart);
    }

    private void EnterMode(GameScreenMode mode)
    {
        frameUi.SetMode(mode);
        hud.Visible = mode == GameScreenMode.Playing || mode == GameScreenMode.Paused || mode == GameScreenMode.ConfirmRestart;
        inputLatch.Clear();
        inputLayer.ResetEdgeState();
        accumulator = 0.0;
    }

    public override void _Process(double delta)
    {
        if (captureScreensDir != null)
        {
            StepMultiScreenCapture(delta);
            return;
        }

        if (captureMode)
        {
            sim.Step(new VigilInput(new Vector2d(1, 0), new Vector2d(1, 0.2)));
            vfx.Update(sim.Config.FixedDt, sim);
            shardPhysics.Sync(sim);
            SyncVisuals(delta);
            if (--captureWaitFrames <= 0)
            {
                var img = GetViewport().GetTexture().GetImage();
                img.SavePng("user://vigil_capture.png");
                GetTree().Quit();
            }
            return;
        }

        double clamped = Math.Min(delta, 0.05);

        if (frameUi.Mode != GameScreenMode.Playing)
        {
            audio.UpdateSpatialAmbience(sim, quietMenuMode: true);
            SyncVisuals(clamped);
            return;
        }

        accumulator += clamped;

        var mouseWorld = ScreenToWorld(GetViewport().GetMousePosition());
        var input = inputLayer.Poll(sim.Player.Position, mouseWorld, hasMouseAim: true);

        if (inputLayer.DebugTogglePressed)
        {
            renderer.ShowDebug = !renderer.ShowDebug;
            hud.ShowDebug = renderer.ShowDebug;
            audio.PlayUiChime(renderer.ShowDebug);
        }
        if (inputLayer.HelpTogglePressed)
        {
            hud.ShowHelp = !hud.ShowHelp;
            audio.PlayUiChime(hud.ShowHelp);
        }
        if (input.CycleTrapPressed || input.SwapRelicIndex >= 0 || input.ToggleDifficultyPressed)
            audio.PlayUiChime(true);

        if (inputLayer.RestartPressed)
        {
            audio.PlayUiChime(false);
            OpenRestartConfirm(returnMode: GameScreenMode.Playing, resetSave: Input.IsKeyPressed(Key.Shift));
            return;
        }

        // Above 60 fps some frames run no simulation step: the latch keeps their presses for the next one
        inputLatch.Add(input);

        double fixedDt = sim.Config.FixedDt;
        while (accumulator >= fixedDt)
        {
            accumulator -= fixedDt;
            sim.Step(inputLatch.TakeForStep());
            vfx.Update(fixedDt, sim);
            DispatchFrameEvents();
        }

        if (pendingEndingDelay >= 0f)
        {
            pendingEndingDelay -= (float)clamped;
            if (pendingEndingDelay <= 0f)
            {
                pendingEndingDelay = -1f;
                ShowEndingScreen();
            }
        }

        shardPhysics.Sync(sim);
        audio.UpdateSpatialAmbience(sim, quietMenuMode: false);
        SyncVisuals(clamped);
    }

    private void StepMultiScreenCapture(double delta)
    {
        // Deterministic 8-screen capture sequence for visual verification of every new screen
        if (captureScreenStage == 1 || captureScreenStage == 5 || captureScreenStage == 6)
        {
            sim.Step(new VigilInput(new Vector2d(1, 0), new Vector2d(1, 0.15)));
            vfx.Update(sim.Config.FixedDt, sim);
            shardPhysics.Sync(sim);
        }
        SyncVisuals(Math.Min(delta, 0.05));

        if (--captureStageWait > 0) return;

        string dir = captureScreensDir!;
        System.IO.Directory.CreateDirectory(dir);
        var img = GetViewport().GetTexture().GetImage();

        switch (captureScreenStage)
        {
            case 0:
                img.SavePng(System.IO.Path.Combine(dir, "01_title.png"));
                LoadLevel("chapel", applySave: false, resetSaveFile: false);
                EnterMode(GameScreenMode.Playing);
                captureStageWait = 6;
                break;

            case 1:
                img.SavePng(System.IO.Path.Combine(dir, "02_chapel_gameplay.png"));
                frameUi.UpdatePauseContext(sim.LevelTitle, sim.CurrentRoom.Title);
                EnterMode(GameScreenMode.Paused);
                captureStageWait = 4;
                break;

            case 2:
                img.SavePng(System.IO.Path.Combine(dir, "03_pause.png"));
                OpenRestartConfirm(GameScreenMode.Paused, resetSave: false);
                captureStageWait = 4;
                break;

            case 3:
                img.SavePng(System.IO.Path.Combine(dir, "04_confirm_restart.png"));
                settingsReturnMode = GameScreenMode.Paused;
                EnterMode(GameScreenMode.Settings);
                captureStageWait = 4;
                break;

            case 4:
                img.SavePng(System.IO.Path.Combine(dir, "05_settings.png"));
                LoadLevel("crypt_trial", applySave: false, resetSaveFile: false);
                EnterMode(GameScreenMode.Playing);
                captureStageWait = 6;
                break;

            case 5:
                img.SavePng(System.IO.Path.Combine(dir, "06_test_room.png"));
                // Open the Crypt Gate and inspect Glockengruft with Boss Bar + data-only Boss + Exit Portal
                sim.Level.OpenShortcutGate(309);
                sim.Player.Position = new Vector2d(30.5, 7.0);
                sim.Player.AimDir = new Vector2d(1, 0);
                sim.Player.Rig.TeleportReset(sim.Player.Position, sim.Player.AimDir);
                cam.TargetPos = VigilPolygonRenderer.WorldToPx(sim.Player.Position + new Vector2d(2.0, 0));
                cam.SnapToTarget();
                captureStageWait = 6;
                break;

            case 6:
                img.SavePng(System.IO.Path.Combine(dir, "06b_test_room_boss_exit.png"));
                // Capture the real Ending screen after victory
                LoadLevel("chapel", applySave: false, resetSaveFile: false);
                runPerfectParries = 7;
                sim.Player.CollectRelic(RelicKind.SaltStepCharm);
                sim.Player.CollectRelic(RelicKind.ShatterGuardCrest);
                var boss = sim.Ghosts.FirstOrDefault(g => g.IsBoss);
                if (boss != null)
                {
                    boss.Hp = 0;
                    boss.State = GhostAiState.Banished;
                }
                ShowEndingScreen(winSavedOverride: true);
                captureStageWait = 4;
                break;

            case 7:
                img.SavePng(System.IO.Path.Combine(dir, "07_ending.png"));
                GetTree().Quit();
                return;
        }

        captureScreenStage++;
    }

    private void LoadLevel(string levelId, bool applySave, bool resetSaveFile)
    {
        if (resetSaveFile && global::Godot.FileAccess.FileExists(SaveFilePath))
            DirAccess.RemoveAbsolute(ProjectSettings.GlobalizePath(SaveFilePath));

        activeLevelId = levelId;
        runPerfectParries = 0;
        endingShownForCurrentRun = false;
        pendingEndingDelay = -1f;

        inputLatch.Clear();
        inputLayer.ResetEdgeState();
        vfx.Clear();
        shardPhysics.ClearAllShards();
        renderer.ResetGhostVisualPool();

        WorldBlueprint bp;
        try
        {
            bp = LevelLoader.LoadEmbedded(levelId);
        }
        catch
        {
            activeLevelId = "chapel";
            bp = ChapelLayout.BuildFullChapel();
        }

        sim = new VigilSimulation(bp);
        if (applySave && !resetSaveFile && activeLevelId != "combat_test_arena")
            TryLoadSaveFile();

        endingShownForCurrentRun = sim.VictoryAchieved;
        renderer.Sim = sim;
        worldOverlay.Sim = sim;
        hud.Sim = sim;
        cam.TargetPos = VigilPolygonRenderer.WorldToPx(sim.Player.Position);
        cam.SnapToTarget();
    }

    private void DispatchFrameEvents()
    {
        var events = sim.FrameEvents;
        var listener = sim.Player.Position;
        for (int i = 0; i < events.Count; i++)
        {
            var ev = events[i];
            audio.PlayEventAt(ev.Kind, ev.Position, listener);
            vfx.OnEvent(ev);

            switch (ev.Kind)
            {
                case VigilEventKind.PerfectParry:
                    runPerfectParries++;
                    parryFlashFx = 1.0f;
                    cam.AddTrauma(0.58f);
                    cam.AddZoomPunch(0.09f);
                    break;
                case VigilEventKind.ProjectileReflected:
                    parryFlashFx = 1.0f;
                    cam.AddTrauma(0.58f);
                    cam.AddZoomPunch(0.09f);
                    break;
                case VigilEventKind.RiposteStrike:
                case VigilEventKind.ArmorShattered:
                case VigilEventKind.PillarShattered:
                case VigilEventKind.GhostBanished:
                case VigilEventKind.BossPhase2:
                    cam.AddTrauma(0.65f);
                    cam.AddZoomPunch(0.07f);
                    break;
                case VigilEventKind.NearMissDodge:
                    nearMissFx = 1.0f;
                    cam.AddZoomPunch(0.05f);
                    break;
                case VigilEventKind.PlayerHurt:
                case VigilEventKind.PlayerDefeated:
                    hurtFlashFx = 1.0f;
                    cam.AddTrauma(0.75f);
                    break;
                case VigilEventKind.PartialDeflect:
                case VigilEventKind.HitGhost:
                    cam.AddTrauma(0.24f);
                    break;
                case VigilEventKind.GameSaved:
                    if (activeLevelId != "combat_test_arena")
                    {
                        WriteSaveFile();
                        saveToastTimer = 2.4f;
                    }
                    break;
                case VigilEventKind.Victory:
                    if (!endingShownForCurrentRun)
                    {
                        endingShownForCurrentRun = true;
                        if (activeLevelId != "combat_test_arena")
                        {
                            WriteSaveFile();
                            saveToastTimer = 2.6f;
                        }
                        pendingEndingDelay = 1.35f;
                    }
                    break;
            }
        }
    }

    private void ShowEndingScreen(bool? winSavedOverride = null)
    {
        string epilogue = activeLevelId switch
        {
            "chapel" =>
                "Der Küster von St. Grauen ist zu Staub zerfallen. Die Glocken der Alten Kapelle schweigen wieder, und dein warmes Laternenlicht vertreibt den letzten Nebel über dem Vorhof.",
            "crypt_trial" =>
                "Der Glockenhüter der Gruft ist gebannt. Hinter dem eisernen Gittertor öffnet sich der Weg hinaus in den stillen Mondhof — das Prüfungsgewölbe liegt im Frieden.",
            _ =>
                $"Alle Schatten in „{sim.LevelTitle}“ sind gewichen. Deine Laterne brennt ruhig in der befreiten Halle."
        };

        int banished = sim.Ghosts.Count(g => !g.IsAlive);
        int totalRelics = Math.Max(sim.Player.CollectedRelics.Count, sim.Pickups.Count(p => p.GrantsRelic.HasValue));
        bool winSaved = winSavedOverride ?? (activeLevelId != "combat_test_arena");

        frameUi.UpdateEnding(new EndingSummary(
            LevelId: sim.LevelId,
            LevelTitle: sim.LevelTitle,
            Epilogue: epilogue,
            ElapsedSec: Math.Max(sim.SimTime, 1.0),
            GhostsBanished: banished,
            TotalGhosts: sim.Ghosts.Count,
            PerfectParries: runPerfectParries,
            RelicsCollected: sim.Player.CollectedRelics.Count,
            TotalRelics: Math.Max(1, totalRelics),
            Difficulty: sim.Difficulty,
            WinSaved: winSaved));
        frameUi.UpdateTitleSaveSummary(ReadSaveData());
        EnterMode(GameScreenMode.Ending);
    }

    private void WriteSaveFile()
    {
        try
        {
            using var f = global::Godot.FileAccess.Open(SaveFilePath, global::Godot.FileAccess.ModeFlags.Write);
            f?.StoreString(sim.ExportSaveJson());
        }
        catch
        {
            // Keep game uninterrupted if sandbox blocks user:// writes
        }
    }

    private static VigilSaveData? ReadSaveData()
    {
        try
        {
            if (!global::Godot.FileAccess.FileExists(SaveFilePath)) return null;
            using var f = global::Godot.FileAccess.Open(SaveFilePath, global::Godot.FileAccess.ModeFlags.Read);
            string? json = f?.GetAsText();
            return string.IsNullOrWhiteSpace(json) ? null : VigilSaveData.FromJson(json);
        }
        catch
        {
            return null;
        }
    }

    private void TryLoadSaveFile()
    {
        try
        {
            if (!global::Godot.FileAccess.FileExists(SaveFilePath)) return;
            using var f = global::Godot.FileAccess.Open(SaveFilePath, global::Godot.FileAccess.ModeFlags.Read);
            string? json = f?.GetAsText();
            if (!string.IsNullOrWhiteSpace(json) && sim.ApplySaveJson(json))
                sim.SetBanner("Spielstand geladen · [R] Neustart · [Esc] Menü", 3.2);
        }
        catch
        {
            // Ignore corrupt/unreadable save
        }
    }

    private void SyncVisuals(double dt)
    {
        float fdt = (float)dt;
        parryFlashFx = MathF.Max(0f, parryFlashFx - fdt * 3.8f);
        nearMissFx = MathF.Max(0f, nearMissFx - fdt * 3.2f);
        hurtFlashFx = MathF.Max(0f, hurtFlashFx - fdt * 3.5f);
        if (saveToastTimer > 0f) saveToastTimer = MathF.Max(0f, saveToastTimer - fdt);

        vignetteMat.SetShaderParameter("parry_flash", parryFlashFx);
        vignetteMat.SetShaderParameter("nearmiss_echo", nearMissFx);
        vignetteMat.SetShaderParameter("hurt_flash", hurtFlashFx);

        var lookAhead = sim.Player.AimDir * 1.85;
        cam.TargetPos = VigilPolygonRenderer.WorldToPx(sim.Player.Position + lookAhead);

        renderer.PreviewSaltStroke = inputLayer.PreviewSaltStroke;
        renderer.SyncDynamicNodes();
        renderer.QueueRedraw();
        worldOverlay.QueueRedraw();
        hud.SaveIndicatorAlpha = MathF.Min(1f, saveToastTimer);
        hud.Refresh();
    }

    private Vector2d ScreenToWorld(Vector2 screenPos)
    {
        var worldPx = GetViewport().GetCanvasTransform().AffineInverse() * screenPos;
        return VigilPolygonRenderer.PxToWorld(worldPx);
    }
}
