using Godot;
using g3;
using LanternLane.Vigil.Core.Combat;
using LanternLane.Vigil.Core.World;

namespace LanternLane.Vigil.Godot;

/// <summary>
/// Standalone Godot 4.8 .NET 10 entry node for Lantern Lane — Vigil.
/// Wires <see cref="VigilSimulation"/> to <see cref="VigilPolygonRenderer"/>,
/// <see cref="VigilShardPhysics2d"/> (<see cref="PhysicsServer2D"/> convex shards),
/// <see cref="VigilVfxSystem"/> (geometric sparks &amp; dash afterimages),
/// <see cref="VigilAudio"/> (spatial stereo + directional ghost whispers),
/// <see cref="VigilCamera2d"/>, <see cref="VigilHud"/>, and automatic JSON Savegames.
/// </summary>
public partial class VigilGameRoot : Node2D
{
    private const string SaveFilePath = "user://vigil_save.json";

    private VigilSimulation sim = null!;
    private VigilPolygonRenderer renderer = null!;
    private VigilShardPhysics2d shardPhysics = null!;
    private VigilVfxSystem vfx = new();
    private VigilCamera2d cam = null!;
    private VigilAudio audio = null!;
    private VigilHud hud = null!;
    private VigilInputLayer inputLayer = new();
    private readonly VigilInputLatch inputLatch = new();

    private CanvasLayer fxLayer = null!;
    private ShaderMaterial vignetteMat = null!;
    private float parryFlashFx;
    private float nearMissFx;
    private float hurtFlashFx;
    private float saveToastTimer;

    private double accumulator;
    private bool captureMode;
    private int captureWaitFrames;
    private bool arenaPracticeMode;

    public override void _Ready()
    {
        sim = new VigilSimulation(ChapelLayout.BuildFullChapel());

        shardPhysics = new VigilShardPhysics2d();
        AddChild(shardPhysics);

        renderer = new VigilPolygonRenderer
        {
            Sim = sim,
            ShardPhysics = shardPhysics,
            Vfx = vfx
        };
        AddChild(renderer);

        cam = new VigilCamera2d { TargetPos = VigilPolygonRenderer.WorldToPx(sim.Player.Position) };
        AddChild(cam);
        cam.MakeCurrent();
        cam.SnapToTarget();

        audio = new VigilAudio();
        AddChild(audio);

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

        hud = new VigilHud { Sim = sim };
        AddChild(hud);

        string[] args = OS.GetCmdlineUserArgs();
        if (args.Contains("--capture-vigil"))
        {
            captureMode = true;
            captureWaitFrames = 6;
            renderer.ShowDebug = true;
            hud.ShowDebug = true;
        }
        else
        {
            TryLoadSaveFile();
        }
    }

    public override void _Input(InputEvent @event)
    {
        inputLayer.HandleFreehandInput(@event, ScreenToWorld);
        if (@event is InputEventKey ke && ke.Pressed && !ke.Echo && ke.Keycode == Key.F4)
        {
            arenaPracticeMode = !arenaPracticeMode;
            RestartRun(resetSave: false);
        }
    }

    public override void _Process(double delta)
    {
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
            RestartRun(resetSave: Input.IsKeyPressed(Key.Shift));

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

        shardPhysics.Sync(sim);
        audio.UpdateSpatialAmbience(sim);
        SyncVisuals(clamped);
    }

    private void RestartRun(bool resetSave)
    {
        if (resetSave && global::Godot.FileAccess.FileExists(SaveFilePath))
            DirAccess.RemoveAbsolute(ProjectSettings.GlobalizePath(SaveFilePath));

        inputLatch.Clear();
        vfx.Clear();
        shardPhysics.ClearAllShards();
        renderer.ResetGhostVisualPool();

        var bp = arenaPracticeMode ? ChapelLayout.BuildCombatTestArena() : ChapelLayout.BuildFullChapel();
        sim = new VigilSimulation(bp);
        if (!arenaPracticeMode && !resetSave)
            TryLoadSaveFile();

        renderer.Sim = sim;
        hud.Sim = sim;
        cam.TargetPos = VigilPolygonRenderer.WorldToPx(sim.Player.Position);
        cam.SnapToTarget();
        sim.SetBanner(arenaPracticeMode ? "Duell-Arena (Parry-Training) · [F4] Zurück zur Kapelle" : "Die Alte Kapelle · [F4] Duell-Arena", 3.0);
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
                    if (!arenaPracticeMode)
                    {
                        WriteSaveFile();
                        saveToastTimer = 2.4f;
                    }
                    break;
            }
        }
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

    private void TryLoadSaveFile()
    {
        try
        {
            if (!global::Godot.FileAccess.FileExists(SaveFilePath)) return;
            using var f = global::Godot.FileAccess.Open(SaveFilePath, global::Godot.FileAccess.ModeFlags.Read);
            string? json = f?.GetAsText();
            if (!string.IsNullOrWhiteSpace(json) && sim.ApplySaveJson(json))
                sim.SetBanner("Spielstand geladen · [Shift+R] Neuer Durchlauf", 3.2);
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
        hud.SaveIndicatorAlpha = MathF.Min(1f, saveToastTimer);
        hud.Refresh();
    }

    private Vector2d ScreenToWorld(Vector2 screenPos)
    {
        var worldPx = GetViewport().GetCanvasTransform().AffineInverse() * screenPos;
        return VigilPolygonRenderer.PxToWorld(worldPx);
    }
}
