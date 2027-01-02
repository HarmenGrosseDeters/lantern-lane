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
/// <see cref="VigilCamera2d"/>, <see cref="VigilHud"/>, <see cref="VigilFrameUi"/>,
/// per-room <see cref="VigilSaveStore"/>, and <see cref="VigilSettings"/>.
/// </summary>
public partial class VigilGameRoot : Node2D
{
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
    private VigilSaveStore saveStore = null!;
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
    private bool debugArenaSwitchEnabled;
    private GameScreenMode settingsReturnMode = GameScreenMode.Title;
    private GameScreenMode confirmReturnMode = GameScreenMode.Playing;
    private bool pendingRestartFullReset;
    private string pendingNewGameLevelId = "chapel";
    private GameScreenMode overwriteReturnMode = GameScreenMode.Title;

    // Headless / automated verification capture & real-Godot playtest harness
    private bool captureMode;
    private int captureWaitFrames;
    private string? captureScreensDir;
    private int captureScreenStage;
    private int captureStageWait;
    private string? livePlaytestOutDir;
    private int livePlaytestRoomIdx;
    private int livePlaytestTick;
    private int liveFlashCd, liveAttackCd, liveParryCd, liveInteractCd, liveStuckTicks;
    private Vector2d liveLastAnchor;
    private readonly List<string> livePlaytestLog = new();

    public override void _Ready()
    {
        string[] args = OS.GetCmdlineUserArgs();
        if (args.Contains("--stillwacht"))
        {
            SetProcess(false);
            SetPhysicsProcess(false);
            SetProcessUnhandledInput(false);
            GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://Stillwacht/StillwachtScene.tscn");
            return;
        }
        debugArenaSwitchEnabled = args.Contains("--debug-arena");

        string? saveDirArg = args.FirstOrDefault(a => a.StartsWith("--save-dir=", StringComparison.Ordinal));
        string saveDir = !string.IsNullOrWhiteSpace(saveDirArg)
            ? saveDirArg["--save-dir=".Length..].Trim()
            : ProjectSettings.GlobalizePath("user://");
        saveStore = new VigilSaveStore(saveDir);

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

        string? livePlayArg = args.FirstOrDefault(a => a.StartsWith("--play-both-rooms=", StringComparison.Ordinal));
        if (!string.IsNullOrWhiteSpace(livePlayArg))
        {
            livePlaytestOutDir = livePlayArg["--play-both-rooms=".Length..].Trim();
            System.IO.Directory.CreateDirectory(livePlaytestOutDir);
            StartLivePlaytestRoom(0);
            return;
        }

        string? multiDirArg = args.FirstOrDefault(a => a.StartsWith("--capture-screens=", StringComparison.Ordinal));
        if (!string.IsNullOrWhiteSpace(multiDirArg))
        {
            captureScreensDir = multiDirArg["--capture-screens=".Length..].Trim();
            captureScreenStage = 0;
            captureStageWait = 6;
            RefreshTitleSaveSummary();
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
        RefreshTitleSaveSummary();
        EnterMode(GameScreenMode.Title);
    }

    private void WireFrameUiEvents()
    {
        frameUi.ContinueRequested += () =>
        {
            audio.PlayUiChime(true);
            if (saveStore.TryGetContinueSave(out string lvlId, out _, out _))
                LoadLevel(lvlId, applySave: true, resetSaveFile: false);
            else
                LoadLevel("chapel", applySave: false, resetSaveFile: false);
            EnterMode(GameScreenMode.Playing);
        };

        frameUi.StartNewLevelRequested += levelId =>
        {
            var status = saveStore.InspectLevelSave(levelId);
            if (status == SaveLoadStatus.NewerVersion || status == SaveLoadStatus.ReadError)
            {
                audio.PlayUiChime(false);
                pendingNewGameLevelId = levelId;
                overwriteReturnMode = frameUi.Mode;
                var blockReason = status == SaveLoadStatus.NewerVersion
                    ? SaveMutationStatus.BlockedByNewerVersion
                    : SaveMutationStatus.BlockedByLockedFile;
                frameUi.UpdateSaveBlockedContext(ResolveLevelTitle(levelId), blockReason);
                EnterMode(GameScreenMode.ConfirmNewGame);
            }
            else if (status == SaveLoadStatus.Loaded)
            {
                audio.PlayUiChime(false);
                pendingNewGameLevelId = levelId;
                overwriteReturnMode = frameUi.Mode;
                frameUi.UpdateOverwriteContext(ResolveLevelTitle(levelId));
                EnterMode(GameScreenMode.ConfirmNewGame);
            }
            else
            {
                audio.PlayUiChime(true);
                LoadLevel(levelId, applySave: false, resetSaveFile: false);
                EnterMode(GameScreenMode.Playing);
            }
        };

        frameUi.ConfirmNewGameYes += () =>
        {
            var deleteStatus = saveStore.DeleteLevelSave(pendingNewGameLevelId);
            if (deleteStatus == SaveMutationStatus.BlockedByNewerVersion || deleteStatus == SaveMutationStatus.BlockedByLockedFile)
            {
                audio.PlayUiChime(false);
                frameUi.UpdateSaveBlockedContext(ResolveLevelTitle(pendingNewGameLevelId), deleteStatus);
                EnterMode(GameScreenMode.ConfirmNewGame);
                return;
            }
            audio.PlayUiChime(true);
            LoadLevel(pendingNewGameLevelId, applySave: false, resetSaveFile: false);
            EnterMode(GameScreenMode.Playing);
        };

        frameUi.ConfirmNewGameNo += () =>
        {
            audio.PlayUiChime(false);
            EnterMode(overwriteReturnMode);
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
            settings.ApplyDisplayMode(allowWindowResize: captureScreensDir == null && !captureMode && livePlaytestOutDir == null);
            EnterMode(settingsReturnMode);
        };

        frameUi.RequestRestartConfirm += () =>
        {
            audio.PlayUiChime(false);
            OpenRestartConfirm(returnMode: GameScreenMode.Paused, fullReset: false);
        };

        frameUi.RequestFullResetConfirm += () =>
        {
            audio.PlayUiChime(false);
            OpenRestartConfirm(returnMode: GameScreenMode.Paused, fullReset: true);
        };

        frameUi.ConfirmRestartYes += () =>
        {
            if (pendingRestartFullReset)
            {
                // Full reset explicitly deletes this room's save unless locked or from a newer version
                var deleteStatus = activeLevelId != "combat_test_arena"
                    ? saveStore.DeleteLevelSave(activeLevelId)
                    : SaveMutationStatus.Succeeded;
                if (deleteStatus == SaveMutationStatus.BlockedByNewerVersion || deleteStatus == SaveMutationStatus.BlockedByLockedFile)
                {
                    audio.PlayUiChime(false);
                    overwriteReturnMode = confirmReturnMode;
                    frameUi.UpdateSaveBlockedContext(sim.LevelTitle, deleteStatus);
                    EnterMode(GameScreenMode.ConfirmNewGame);
                    return;
                }
                audio.PlayUiChime(true);
                LoadLevel(activeLevelId, applySave: false, resetSaveFile: false);
            }
            else
            {
                audio.PlayUiChime(true);
                // Plain restart reloads the last saved state of this room (or starts fresh if unsaved)
                var status = saveStore.InspectLevelSave(activeLevelId);
                bool hasSave = status == SaveLoadStatus.Loaded;
                LoadLevel(activeLevelId, applySave: hasSave, resetSaveFile: false);
                if (status == SaveLoadStatus.NewerVersion)
                    sim.SetBanner("Spielstand aus neuerer Version — unverändert gelassen", 4.2);
                else if (status == SaveLoadStatus.ReadError)
                    sim.SetBanner("Spielstand-Datei ist gesperrt — unverändert gelassen", 4.2);
            }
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
            RefreshTitleSaveSummary();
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
            settings.ApplyDisplayMode(allowWindowResize: captureScreensDir == null && !captureMode && livePlaytestOutDir == null);
            hud.Refresh();
        };

        frameUi.PreviewSoundRequested += () => audio.PlayPolyphonicPreviewChord();
    }

    public override void _Input(InputEvent @event)
    {
        if (captureMode || captureScreensDir != null || livePlaytestOutDir != null) return;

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

            if (frameUi.Mode == GameScreenMode.Paused && ke.Keycode == Key.R)
            {
                OpenRestartConfirm(returnMode: GameScreenMode.Paused, fullReset: Input.IsKeyPressed(Key.Shift));
                GetViewport().SetInputAsHandled();
                return;
            }

            // F4 test-arena toggle is strictly gated behind debug mode ([F3] or --debug-arena)
            if (frameUi.Mode == GameScreenMode.Playing && ke.Keycode == Key.F4 && (renderer.ShowDebug || debugArenaSwitchEnabled))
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

            case GameScreenMode.ConfirmNewGame:
                audio.PlayUiChime(false);
                EnterMode(overwriteReturnMode);
                break;

            case GameScreenMode.Settings:
                audio.PlayUiChime(true);
                settings.Save();
                audio.ApplySettings(settings);
                EnterMode(settingsReturnMode);
                break;

            case GameScreenMode.Ending:
                audio.PlayUiChime(false);
                RefreshTitleSaveSummary();
                EnterMode(GameScreenMode.Title);
                break;
        }
    }

    private void OpenRestartConfirm(GameScreenMode returnMode, bool fullReset)
    {
        confirmReturnMode = returnMode;
        pendingRestartFullReset = fullReset;
        var status = saveStore.InspectLevelSave(activeLevelId);
        if (fullReset && (status == SaveLoadStatus.NewerVersion || status == SaveLoadStatus.ReadError))
        {
            overwriteReturnMode = returnMode;
            var blockReason = status == SaveLoadStatus.NewerVersion
                ? SaveMutationStatus.BlockedByNewerVersion
                : SaveMutationStatus.BlockedByLockedFile;
            frameUi.UpdateSaveBlockedContext(sim.LevelTitle, blockReason);
            EnterMode(GameScreenMode.ConfirmNewGame);
            return;
        }

        frameUi.UpdateConfirmContext(sim.LevelTitle, fullReset, status == SaveLoadStatus.Loaded);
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
        if (livePlaytestOutDir != null)
        {
            StepLivePlaytest(delta);
            return;
        }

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
            OpenRestartConfirm(returnMode: GameScreenMode.Playing, fullReset: Input.IsKeyPressed(Key.Shift));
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

    private void StartLivePlaytestRoom(int roomIdx)
    {
        livePlaytestRoomIdx = roomIdx;
        string levelId = roomIdx == 0 ? "chapel" : "crypt_trial";
        LoadLevel(levelId, applySave: false, resetSaveFile: true);
        EnterMode(GameScreenMode.Playing);
        livePlaytestTick = 0;
        liveFlashCd = liveAttackCd = liveParryCd = liveInteractCd = liveStuckTicks = 0;
        liveLastAnchor = sim.Player.Position;
    }

    private void StepLivePlaytest(double delta)
    {
        // Run up to 24 simulation steps per visual frame so full real-Godot playthrough of BOTH rooms
        // finishes in seconds while exercising real Godot rendering, physics shards, VFX, audio, HUD, and saves!
        const int stepsPerFrame = 24;
        const int maxTicksPerRoom = 60 * 240;

        for (int s = 0; s < stepsPerFrame && !sim.VictoryAchieved && livePlaytestTick < maxTicksPerRoom; s++)
        {
            livePlaytestTick++;
            var input = ComputeLivePlaytestBotInput();
            sim.Step(input);
            vfx.Update(sim.Config.FixedDt, sim);
            DispatchFrameEvents();
        }

        shardPhysics.Sync(sim);
        audio.UpdateSpatialAmbience(sim, quietMenuMode: false);
        SyncVisuals(Math.Min(delta, 0.05));

        if (sim.VictoryAchieved || livePlaytestTick >= maxTicksPerRoom)
        {
            string tag = livePlaytestRoomIdx == 0 ? "live_chapel_ending" : "live_crypt_trial_ending";
            ShowEndingScreen();
            SyncVisuals(0.016);
            var img = GetViewport().GetTexture().GetImage();
            img.SavePng(System.IO.Path.Combine(livePlaytestOutDir!, $"{tag}.png"));
            livePlaytestLog.Add(
                $"room={sim.LevelId} victory={sim.VictoryAchieved} bossDefeated={sim.BossDefeated} " +
                $"ticks={livePlaytestTick} parries={runPerfectParries} hp={sim.Player.Hp} " +
                $"saveExists={saveStore.HasLevelSave(sim.LevelId)}");

            if (livePlaytestRoomIdx == 0)
            {
                StartLivePlaytestRoom(1);
            }
            else
            {
                var profile = saveStore.LoadProfile(out _);
                livePlaytestLog.Add($"profileCompleted={string.Join(",", profile.CompletedLevelIds)}");
                livePlaytestLog.Add($"chapelSaveStillExists={saveStore.HasLevelSave("chapel")}");
                livePlaytestLog.Add($"cryptSaveStillExists={saveStore.HasLevelSave("crypt_trial")}");
                File.WriteAllLines(System.IO.Path.Combine(livePlaytestOutDir!, "live_playtest_report.txt"), livePlaytestLog);
                GetTree().Quit();
            }
        }
    }

    private VigilInput ComputeLivePlaytestBotInput()
    {
        if (liveFlashCd > 0) liveFlashCd--;
        if (liveAttackCd > 0) liveAttackCd--;
        if (liveParryCd > 0) liveParryCd--;
        if (liveInteractCd > 0) liveInteractCd--;

        var p = sim.Player;
        var pos = p.Position;
        if ((pos - liveLastAnchor).Length > 0.35) { liveLastAnchor = pos; liveStuckTicks = 0; }
        else if (p.Action == PlayerActionState.Free) liveStuckTicks++;

        if (p.Action == PlayerActionState.ShrineMenu)
            return new VigilInput(new Vector2d(1, 0), p.AimDir, InteractPressed: true);

        bool parry = false, dodge = false, light = false, heavy = false, flash = false, interact = false;
        Vector2d move = Vector2d.Zero, aim = p.AimDir;

        var proj = sim.Projectiles.Where(pr => !pr.ReflectedByPlayer).OrderBy(pr => (pr.Position - pos).LengthSquared).FirstOrDefault();
        if (proj != null && (proj.Position - pos).Length < 2.2 && proj.Velocity.Dot(pos - proj.Position) > 0.0)
        {
            aim = (proj.Position - pos).Normalized;
            if (liveParryCd <= 0 && p.Action == PlayerActionState.Free) { parry = true; liveParryCd = 14; }
        }

        GhostEntity? threat = null;
        double bestThreatD = double.PositiveInfinity;
        foreach (var g in sim.Ghosts)
        {
            if (!g.IsAlive || g.CurrentAttack == null || g.CurrentAttack.FiresProjectile) continue;
            double d = (g.Position - pos).Length;
            if (d <= g.CurrentAttack.Range + 1.5)
            {
                bool timing = (g.State == GhostAiState.Windup && g.CurrentAttack.WindupSec - g.StateTimer <= 0.12)
                              || (g.State == GhostAiState.ActiveStrike && !g.HitPlayerThisAttack);
                if (timing && d < bestThreatD) { bestThreatD = d; threat = g; }
            }
        }
        if (threat != null)
        {
            var toT = threat.Position - pos;
            if (toT.LengthSquared > 1e-6) aim = toT.Normalized;
            if (!parry && liveParryCd <= 0 && (p.Action == PlayerActionState.Free || p.Action == PlayerActionState.LightAttack || p.Action == PlayerActionState.HeavyAttack))
            {
                parry = true; liveParryCd = 15;
            }
            else if (!parry && p.Action == PlayerActionState.Free)
            {
                dodge = true; move = new Vector2d(-aim.y, aim.x);
            }
        }

        var target = sim.Ghosts
            .Where(g => g.IsAlive && (g.Position - pos).Length <= 9.0 && sim.Level.WalkableMesh.TryLocate(g.Position, out _))
            .OrderBy(g => (g.Position - pos).LengthSquared)
            .FirstOrDefault();

        if (target != null)
        {
            var toG = target.Position - pos;
            double dist = toG.Length;
            if (toG.LengthSquared > 1e-6) aim = toG.Normalized;
            bool los = sim.Level.HasLineOfSight(pos, target.Position);

            if (target.State == GhostAiState.Staggered && dist <= 2.55)
            {
                if (dist > 1.8) move = BotNavStep(pos, target.Position);
                if (liveAttackCd <= 0 && !parry) { light = true; liveAttackCd = 18; }
            }
            else if (!target.IsManifested && los && dist <= 8.5 && p.OilCharges > 0 && liveFlashCd <= 0 && !parry)
            {
                flash = true; liveFlashCd = 45;
            }
            else if (!target.IsManifested && los && dist <= 7.5)
            {
                if (dist > 4.2) move = BotNavStep(pos, target.Position);
                else if (dist < 2.6) move = -aim;
            }
            else if (target.IsManifested && dist <= 2.35 && los)
            {
                if (!parry && !dodge && liveAttackCd <= 0 && p.Action == PlayerActionState.Free)
                {
                    if (target.HasArmorShell) { heavy = true; liveAttackCd = 28; }
                    else { light = true; liveAttackCd = 16; }
                }
            }
            else move = BotNavStep(pos, target.Position);
        }
        else
        {
            var (goal, doInteract) = PickLiveBotGoal(pos);
            if (doInteract && (goal - pos).Length <= 1.85 && liveInteractCd <= 0)
            {
                interact = true; liveInteractCd = 25;
            }
            else
            {
                move = BotNavStep(pos, goal);
                if (move.LengthSquared > 1e-6) aim = move.Normalized;
            }
        }

        if (liveStuckTicks > 35 && move.LengthSquared > 1e-6)
        {
            double sgn = ((livePlaytestTick / 35) % 2 == 0) ? 1.0 : -1.0;
            move = (move + new Vector2d(-move.y, move.x) * (0.75 * sgn)).Normalized;
            if (liveStuckTicks > 70) { dodge = true; liveStuckTicks = 0; }
        }

        int swapRelic = -1;
        if (p.CollectedRelics.Contains(RelicKind.ShatterGuardCrest) && !p.HasRelic(RelicKind.ShatterGuardCrest) && p.EquippedRelics.Count < PlayerState.MaxRelicSockets)
            swapRelic = p.CollectedRelics.IndexOf(RelicKind.ShatterGuardCrest);
        else if (p.CollectedRelics.Contains(RelicKind.EchoLens) && !p.HasRelic(RelicKind.EchoLens) && p.EquippedRelics.Count < PlayerState.MaxRelicSockets)
            swapRelic = p.CollectedRelics.IndexOf(RelicKind.EchoLens);

        return new VigilInput(move, aim, light, heavy, parry, dodge, flash, InteractPressed: interact, SwapRelicIndex: swapRelic);
    }

    private (Vector2d Goal, bool Interact) PickLiveBotGoal(Vector2d pos)
    {
        var exit = sim.Exits.FirstOrDefault(e => e.CompletesGame && sim.IsExitUnlocked(e) && sim.Level.WalkableMesh.TryLocate(e.Position, out _));
        if (exit != null) return (exit.Position, false);

        var relic = sim.Pickups
            .Where(pk => !pk.Collected && (pk.GrantsRelic == RelicKind.ShatterGuardCrest || pk.GrantsRelic == RelicKind.EchoLens))
            .Where(pk => sim.Level.WalkableMesh.TryLocate(pk.Position, out _) && (pk.Position - pos).Length < 14.0)
            .OrderBy(pk => (pk.Position - pos).LengthSquared).FirstOrDefault();
        if (relic != null) return (relic.Position, false);

        var lever = sim.Levers
            .Where(lv => !lv.Pulled && sim.Level.WalkableMesh.TryLocate(lv.Position, out _))
            .OrderBy(lv => (lv.Position - pos).LengthSquared).FirstOrDefault();
        if (lever != null) return (lever.Position, true);

        var ghost = sim.Ghosts
            .Where(g => g.IsAlive && sim.Level.WalkableMesh.TryLocate(g.Position, out _))
            .OrderBy(g => g.IsBoss ? 1 : 0)
            .ThenBy(g => (g.Position - pos).LengthSquared)
            .FirstOrDefault();
        if (ghost != null) return (ghost.Position, false);

        return sim.Exits.Count > 0 ? (sim.Exits[0].Position, false) : (pos, false);
    }

    private Vector2d BotNavStep(Vector2d from, Vector2d to)
    {
        var nav = sim.Level.FindNavPath(from, to);
        if (nav.Ok && nav.Path.Count >= 2)
        {
            for (int i = 1; i < nav.Path.Count; i++)
            {
                var d = nav.Path[i] - from;
                if (d.Length > 0.35) return d.Normalized;
            }
        }
        var direct = to - from;
        return direct.LengthSquared > 1e-6 ? direct.Normalized : Vector2d.Zero;
    }

    private void StepMultiScreenCapture(double delta)
    {
        if (captureScreenStage == 1 || captureScreenStage == 6 || captureScreenStage == 7)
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
        var focused = GetViewport().GuiGetFocusOwner();
        string focusLine = $"stage={captureScreenStage} mode={frameUi.Mode} focused={(focused is Button fb ? fb.Text : focused?.Name.ToString() ?? "<none>")}";
        File.AppendAllText(System.IO.Path.Combine(dir, "focus_report.txt"), focusLine + "\n");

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
                OpenRestartConfirm(GameScreenMode.Paused, fullReset: false);
                captureStageWait = 4;
                break;

            case 3:
                img.SavePng(System.IO.Path.Combine(dir, "04_confirm_restart.png"));
                frameUi.UpdateOverwriteContext("Die Alte Kapelle");
                EnterMode(GameScreenMode.ConfirmNewGame);
                captureStageWait = 4;
                break;

            case 4:
                img.SavePng(System.IO.Path.Combine(dir, "04b_confirm_overwrite.png"));
                settingsReturnMode = GameScreenMode.Paused;
                EnterMode(GameScreenMode.Settings);
                captureStageWait = 4;
                break;

            case 5:
                img.SavePng(System.IO.Path.Combine(dir, "05_settings.png"));
                LoadLevel("crypt_trial", applySave: false, resetSaveFile: false);
                EnterMode(GameScreenMode.Playing);
                captureStageWait = 6;
                break;

            case 6:
                img.SavePng(System.IO.Path.Combine(dir, "06_test_room.png"));
                sim.Level.OpenShortcutGate(309);
                sim.Player.Position = new Vector2d(30.5, 7.0);
                sim.Player.AimDir = new Vector2d(1, 0);
                sim.Player.Rig.TeleportReset(sim.Player.Position, sim.Player.AimDir);
                cam.TargetPos = VigilPolygonRenderer.WorldToPx(sim.Player.Position + new Vector2d(2.0, 0));
                cam.SnapToTarget();
                captureStageWait = 6;
                break;

            case 7:
                img.SavePng(System.IO.Path.Combine(dir, "06b_test_room_boss_exit.png"));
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

            case 8:
                img.SavePng(System.IO.Path.Combine(dir, "07_ending.png"));
                GetTree().Quit();
                return;
        }

        captureScreenStage++;
    }

    private void LoadLevel(string levelId, bool applySave, bool resetSaveFile)
    {
        if (resetSaveFile && levelId != "combat_test_arena")
            saveStore.DeleteLevelSave(levelId);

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
        var profile = saveStore.LoadProfile(out _);
        sim.MergeCompletedLevels(profile.CompletedLevelIds);

        if (applySave && !resetSaveFile && activeLevelId != "combat_test_arena")
        {
            TryLoadLevelSave(activeLevelId);
            sim.MergeCompletedLevels(profile.CompletedLevelIds);
        }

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
                        if (WriteCurrentLevelSave())
                            saveToastTimer = 2.4f;
                    }
                    break;
                case VigilEventKind.Victory:
                    if (!endingShownForCurrentRun)
                    {
                        endingShownForCurrentRun = true;
                        if (activeLevelId != "combat_test_arena")
                        {
                            if (WriteCurrentLevelSave())
                                saveToastTimer = 2.6f;
                        }
                        if (livePlaytestOutDir == null)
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
        bool winSaved = winSavedOverride ?? (activeLevelId != "combat_test_arena" && lastSaveSucceeded);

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
        RefreshTitleSaveSummary();
        EnterMode(GameScreenMode.Ending);
    }

    private bool lastSaveSucceeded = true;

    private bool WriteCurrentLevelSave()
    {
        try
        {
            if (saveStore.SaveLevel(activeLevelId, sim.ExportSaveJson(), out var status, sim.CompletedLevelIds))
            {
                lastSaveSucceeded = true;
                return true;
            }

            lastSaveSucceeded = false;
            if (status == SaveMutationStatus.BlockedByNewerVersion)
                sim.SetBanner("Nicht gespeichert: Spielstand stammt aus neuerer Version (unverändert)", 4.2);
            else if (status == SaveMutationStatus.BlockedByLockedFile)
                sim.SetBanner("Nicht gespeichert: Spielstand-Datei ist gesperrt (unverändert)", 4.2);
            return false;
        }
        catch
        {
            lastSaveSucceeded = false;
            return false;
        }
    }

    private void TryLoadLevelSave(string levelId)
    {
        try
        {
            var status = saveStore.LoadLevelSave(levelId, out _, out string? cleanJson);
            if (status == SaveLoadStatus.Loaded
                && !string.IsNullOrWhiteSpace(cleanJson)
                && sim.ApplySaveJson(cleanJson))
            {
                sim.SetBanner("Spielstand geladen · [R] Zum Schrein · [Esc] Menü", 3.2);
            }
            else if (status == SaveLoadStatus.NewerVersion)
            {
                sim.SetBanner("Spielstand aus neuerer Version — unverändert gelassen", 4.2);
            }
            else if (status == SaveLoadStatus.ReadError)
            {
                sim.SetBanner("Spielstand-Datei ist gesperrt — unverändert gelassen", 4.2);
            }
            else if (status == SaveLoadStatus.CorruptBackedUp)
            {
                sim.SetBanner("Beschädigter Spielstand als .bak gesichert · Neuer Lauf gestartet", 4.0);
            }
        }
        catch
        {
            // Ignore unreadable save
        }
    }

    private void RefreshTitleSaveSummary()
    {
        string? blockedNote = BuildBlockedSaveTitleNote();
        if (saveStore.TryGetContinueSave(out string lvlId, out var save, out var profile))
            frameUi.UpdateTitleSaveSummary(lvlId, save, profile, blockedNote);
        else
            frameUi.UpdateTitleSaveSummary(null, null, profile, blockedNote);
    }

    private string? BuildBlockedSaveTitleNote()
    {
        var notes = new List<string>();
        foreach (string id in new[] { "chapel", "crypt_trial" })
        {
            var st = saveStore.InspectLevelSave(id);
            if (st == SaveLoadStatus.NewerVersion)
                notes.Add($"{ResolveLevelTitle(id)}: Spielstand aus neuerer Version (unverändert)");
            else if (st == SaveLoadStatus.ReadError)
                notes.Add($"{ResolveLevelTitle(id)}: Spielstand gesperrt (unverändert)");
        }
        return notes.Count > 0 ? string.Join(" · ", notes) : null;
    }

    private static string ResolveLevelTitle(string levelId)
    {
        try { return LevelLoader.LoadEmbeddedDocument(levelId).Title; }
        catch { return levelId; }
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
