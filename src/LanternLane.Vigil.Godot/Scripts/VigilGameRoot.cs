using Godot;
using g3;
using LanternLane.Vigil.Core.Combat;
using LanternLane.Vigil.Core.World;

namespace LanternLane.Vigil.Godot;

/// <summary>
/// Standalone Godot 4.8 .NET 10 entry node for Lantern Lane — Vigil.
/// Wires the pure deterministic <see cref="VigilSimulation"/> to <see cref="VigilPolygonRenderer"/>,
/// <see cref="VigilCamera2d"/>, <see cref="VigilAudio"/>, <see cref="VigilHud"/>, and combat screen FX.
/// </summary>
public partial class VigilGameRoot : Node2D
{
    private VigilSimulation sim = null!;
    private VigilPolygonRenderer renderer = null!;
    private VigilCamera2d cam = null!;
    private VigilAudio audio = null!;
    private VigilHud hud = null!;
    private VigilInputLayer inputLayer = new();

    private CanvasLayer fxLayer = null!;
    private ShaderMaterial vignetteMat = null!;
    private float parryFlashFx;
    private float nearMissFx;
    private float hurtFlashFx;

    private double accumulator;
    private bool captureMode;
    private int captureWaitFrames;

    public override void _Ready()
    {
        sim = new VigilSimulation(ChapelLayout.BuildFullChapel());

        renderer = new VigilPolygonRenderer { Sim = sim };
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
    }

    public override void _Input(InputEvent @event)
    {
        inputLayer.HandleFreehandInput(@event, ScreenToWorld);
    }

    public override void _Process(double delta)
    {
        if (captureMode)
        {
            sim.Step(new VigilInput(new Vector2d(1, 0), new Vector2d(1, 0.2)));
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
        }
        if (inputLayer.HelpTogglePressed)
            hud.ShowHelp = !hud.ShowHelp;
        if (inputLayer.RestartPressed)
            RestartRun();

        double fixedDt = sim.Config.FixedDt;
        bool consumedEdge = false;
        while (accumulator >= fixedDt)
        {
            accumulator -= fixedDt;
            var stepInput = consumedEdge
                ? new VigilInput(input.Move, input.AimDir)
                : input;
            consumedEdge = true;

            sim.Step(stepInput);
            DispatchFrameEvents();
        }

        SyncVisuals(clamped);
    }

    private void RestartRun()
    {
        sim = new VigilSimulation(ChapelLayout.BuildFullChapel());
        renderer.Sim = sim;
        hud.Sim = sim;
        cam.TargetPos = VigilPolygonRenderer.WorldToPx(sim.Player.Position);
        cam.SnapToTarget();
    }

    private void DispatchFrameEvents()
    {
        var events = sim.FrameEvents;
        for (int i = 0; i < events.Count; i++)
        {
            var ev = events[i];
            audio.PlayEvent(ev.Kind);
            switch (ev.Kind)
            {
                case VigilEventKind.PerfectParry:
                case VigilEventKind.ProjectileReflected:
                    parryFlashFx = 1.0f;
                    cam.AddTrauma(0.55f);
                    cam.AddZoomPunch(0.08f);
                    break;
                case VigilEventKind.RiposteStrike:
                case VigilEventKind.ArmorShattered:
                case VigilEventKind.PillarShattered:
                case VigilEventKind.GhostBanished:
                    cam.AddTrauma(0.62f);
                    cam.AddZoomPunch(0.06f);
                    break;
                case VigilEventKind.NearMissDodge:
                    nearMissFx = 1.0f;
                    cam.AddZoomPunch(0.04f);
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
            }
        }
    }

    private void SyncVisuals(double dt)
    {
        float fdt = (float)dt;
        parryFlashFx = MathF.Max(0f, parryFlashFx - fdt * 3.8f);
        nearMissFx = MathF.Max(0f, nearMissFx - fdt * 3.2f);
        hurtFlashFx = MathF.Max(0f, hurtFlashFx - fdt * 3.5f);

        vignetteMat.SetShaderParameter("parry_flash", parryFlashFx);
        vignetteMat.SetShaderParameter("nearmiss_echo", nearMissFx);
        vignetteMat.SetShaderParameter("hurt_flash", hurtFlashFx);

        var lookAhead = sim.Player.AimDir * 1.85;
        cam.TargetPos = VigilPolygonRenderer.WorldToPx(sim.Player.Position + lookAhead);

        renderer.PreviewSaltStroke = inputLayer.PreviewSaltStroke;
        renderer.SyncLightNodes();
        renderer.QueueRedraw();
        hud.Refresh();
    }

    private Vector2d ScreenToWorld(Vector2 screenPos)
    {
        var worldPx = GetViewport().GetCanvasTransform().AffineInverse() * screenPos;
        return VigilPolygonRenderer.PxToWorld(worldPx);
    }
}
