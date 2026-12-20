using Godot;
using g3;
using LanternLane.Core.Simulation;
using LanternLane.Core.Snapshots;
using LanternLane.Core.World;

namespace LanternLane.Godot;

/// <summary>
/// Thin Godot host wiring fixed-timestep GameSimulation, InputAdapter, AudioSynth, and WorldRenderer.
/// Supports --capture-mvp to save deterministic rendered PNG screenshots.
/// </summary>
public partial class GameRoot : Node2D
{
    private const double FixedDt = 1.0 / 60.0;

    private GameSimulation sim = null!;
    private InputAdapter input = null!;
    private AudioSynth audio = null!;
    private WorldRenderer renderer = null!;

    private double accumulator;
    private bool showNavDebug;
    private int lastEventCount;

    private bool captureMode;
    private int captureStage;
    private int captureWaitFrames;

    public override void _Ready()
    {
        sim = new GameSimulation(VillaLayout.CreateFullVilla(), seed: 2026, shuffleGhost: true);
        input = new InputAdapter();
        renderer = GetNode<WorldRenderer>("WorldRenderer");
        audio = new AudioSynth();
        AddChild(audio);

        string[] args = OS.GetCmdlineUserArgs();
        captureMode = args.Contains("--capture-mvp");
        if (captureMode)
            SetupCaptureStage(0);

        renderer.SetSnapshot(sim.BuildSnapshot(), showNavDebug);
    }

    public override void _Process(double delta)
    {
        if (captureMode)
        {
            ProcessCapture();
            return;
        }

        var (p0, p1) = input.Poll();
        if (input.DebugTogglePressed)
            showNavDebug = !showNavDebug;
        if (input.RestartPressed)
        {
            sim.Reset();
            lastEventCount = 0;
        }

        accumulator += Math.Min(delta, 0.1);
        while (accumulator >= FixedDt)
        {
            sim.Step(FixedDt, p0, p1);
            accumulator -= FixedDt;
        }

        WorldSnapshot snap = sim.BuildSnapshot();
        if (snap.RecentEvents.Count > lastEventCount && snap.RecentEvents.Count > 0)
        {
            audio.PlayForEvent(snap.RecentEvents[^1].Kind);
        }
        lastEventCount = snap.RecentEvents.Count;

        renderer.SetSnapshot(snap, showNavDebug);
    }

    private void SetupCaptureStage(int stage)
    {
        sim.Reset();
        showNavDebug = stage is 2 or 3;
        switch (stage)
        {
            case 0: // Kitchen flour footprints + clipped flashlight beam
                sim.SetGhostPoseForScenario(new Vector2d(3.2, 9.3), Vector2d.AxisX);
                sim.SetPlayerPoseForScenario(0, new Vector2d(2.0, 9.1), new Vector2d(0.95, 0.12), true);
                sim.SetPlayerPoseForScenario(1, new Vector2d(12.0, 8.6), new Vector2d(0.0, 1.0), true);
                for (int i = 0; i < 110; i++)
                    sim.Step(FixedDt, PlayerInput.Empty, PlayerInput.Empty);
                break;
            case 1: // Hiding in Wardrobe with ghost sight polygon carved out
                sim.SetGhostPoseForScenario(new Vector2d(4.4, 3.3), new Vector2d(-1.0, 0.0));
                sim.SetPlayerPoseForScenario(0, sim.Floor.HidingSpots[0].Bounds.Center, Vector2d.AxisX, true, hidden: true, spotId: "hide_wardrobe");
                sim.SetPlayerPoseForScenario(1, new Vector2d(11.8, 5.2), new Vector2d(-0.9, -0.2), true);
                sim.Step(FixedDt, PlayerInput.Empty, PlayerInput.Empty);
                break;
            case 2: // Barred door triggers live CDT navmesh rebuild & reroute through Conservatory
                sim.SetGhostPoseForScenario(new Vector2d(19.8, 9.5), new Vector2d(0.0, -1.0));
                sim.SetPlayerPoseForScenario(1, new Vector2d(19.8, 6.2), new Vector2d(0.0, 1.0), true);
                sim.SetDoorBarred("door_hs", true);
                break;
            case 3: // Ghost caught in Brass Bell-Net Trap
                sim.PlaceTrap(new Vector2d(18.0, 9.8));
                sim.SetGhostPoseForScenario(new Vector2d(17.5, 9.8), Vector2d.AxisX);
                sim.SetPlayerPoseForScenario(0, new Vector2d(16.6, 8.8), new Vector2d(0.8, 0.6), true);
                sim.SetPlayerPoseForScenario(1, new Vector2d(19.8, 8.8), new Vector2d(-0.7, 0.7), true);
                sim.Step(FixedDt, PlayerInput.Empty, PlayerInput.Empty);
                break;
        }
        renderer.SetSnapshot(sim.BuildSnapshot(), showNavDebug);
        captureWaitFrames = 4;
    }

    private void ProcessCapture()
    {
        if (--captureWaitFrames > 0)
            return;

        string dir = ProjectSettings.GlobalizePath("res://../../screenshots");
        DirAccess.MakeDirRecursiveAbsolute(dir);
        string name = captureStage switch
        {
            0 => "01_flashlight_and_flour.png",
            1 => "02_hiding_cutout.png",
            2 => "03_barred_door_navmesh_rebuild.png",
            3 => "04_dustwick_caught.png",
            _ => $"shot_{captureStage}.png"
        };
        GetViewport().GetTexture().GetImage().SavePng(Path.Combine(dir, name));

        captureStage++;
        if (captureStage >= 4)
            GetTree().Quit();
        else
            SetupCaptureStage(captureStage);
    }
}
