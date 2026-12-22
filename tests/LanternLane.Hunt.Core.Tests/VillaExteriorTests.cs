using System;
using System.IO;
using LanternLane.Hunt.Core;
using Xunit;
using Xunit.Abstractions;

namespace LanternLane.Hunt.Core.Tests;

public sealed class VillaExteriorTests
{
    private readonly ITestOutputHelper output;

    public VillaExteriorTests(ITestOutputHelper output) => this.output = output;

    [Fact]
    public void HuntersStartInFrontOfVillaWalkToDoorAndEnter()
    {
        var ext = new VillaExteriorState(seed: 4012);
        Assert.False(ext.EnteredVilla);
        Assert.False(ext.NearDoor);
        Assert.True(ext.Player1.X < VillaExteriorState.DoorX - 5.0);
        Assert.True(ext.Player2.X < ext.Player1.X);

        // Walk right toward the arched front door
        int walkTicks = 0;
        while (!ext.NearDoor && walkTicks < 600)
        {
            ext.StepFixed(new VillaV2FrameInput(
                new VillaV2PlayerInput(MoveX: 1.0, AimX: VillaExteriorState.DoorX, AimY: 2.5, HasAim: true),
                default));
            walkTicks++;
        }

        Assert.True(ext.NearDoor, $"Player 1 should reach the front door within 10s (x={ext.Player1.X:F2}).");
        Assert.True(ext.Player2.X > 10.0, $"Partner should follow toward the villa (p2.X={ext.Player2.X:F2}).");

        // Press E at the front door to enter
        ext.StepFixed(new VillaV2FrameInput(new VillaV2PlayerInput(UsePressed: true), default));
        Assert.True(ext.EnteringDoor);
        Assert.True(ext.TickDoorOpen);

        for (int i = 0; i < 60 && !ext.EnteredVilla; i++)
            ext.StepFixed(default);

        Assert.True(ext.EnteredVilla, "Transition into the villa should complete after opening the front door.");
        output.WriteLine($"Reached door in {walkTicks} ticks ({walkTicks / 60.0:F2}s), p1={ext.Player1.X:F2}, p2={ext.Player2.X:F2}, entered={ext.EnteredVilla}");
    }

    [Fact]
    public void ExteriorSupportsWKeyEntryAndFocusedBeamSpooksWindowWisp()
    {
        var ext = new VillaExteriorState(seed: 77);
        // Walk near the big arched window and focus the narrow beam onto it
        bool spooked = false;
        for (int i = 0; i < 240; i++)
        {
            ext.StepFixed(new VillaV2FrameInput(
                new VillaV2PlayerInput(
                    MoveX: ext.Player1.X < VillaExteriorState.WindowCenterX - 2.0 ? 1.0 : 0.0,
                    AimX: VillaExteriorState.WindowCenterX,
                    AimY: VillaExteriorState.WindowCenterY,
                    HasAim: true,
                    BeamHeld: true),
                default));
            if (ext.WindowWispSpookTimer > 0.0)
            {
                spooked = true;
                break;
            }
        }
        Assert.True(spooked, "Focusing the lantern beam on the giant arched window should spook the ghostly wisp inside.");

        // Continue to door and enter via W (UpPressed)
        for (int i = 0; i < 360 && !ext.NearDoor; i++)
            ext.StepFixed(new VillaV2FrameInput(new VillaV2PlayerInput(MoveX: 1.0), default));
        Assert.True(ext.NearDoor);

        ext.StepFixed(new VillaV2FrameInput(new VillaV2PlayerInput(UpPressed: true), default));
        Assert.True(ext.EnteringDoor);
    }

    [Fact]
    public void ExteriorIsDeterministicAndBackdropArtExists()
    {
        var a = new VillaExteriorState(seed: 1234);
        var b = new VillaExteriorState(seed: 1234);

        for (int i = 0; i < 180; i++)
        {
            var inp = new VillaV2FrameInput(
                new VillaV2PlayerInput(
                    MoveX: i < 120 ? 1.0 : -0.5,
                    JumpPressed: i == 30,
                    AimX: 13.0 + Math.Sin(i * 0.05) * 4.0,
                    AimY: 3.5,
                    HasAim: true,
                    BeamHeld: i % 40 < 20),
                default);
            a.StepFixed(inp);
            b.StepFixed(inp);
        }

        Assert.Equal(a.Player1.X, b.Player1.X);
        Assert.Equal(a.Player1.Y, b.Player1.Y);
        Assert.Equal(a.Player2.X, b.Player2.X);
        Assert.Equal(a.WindowWispOffsetX, b.WindowWispOffsetX);
        Assert.Equal(a.WindowWispAlpha, b.WindowWispAlpha);

        // Verify the stylized nocturnal forest villa backdrop exists in Godot Art/
        string repoRoot = FindRepoRoot();
        string artPath = Path.Combine(repoRoot, "src", "LanternLane.Hunt.Godot", "Art", "villa_exterior_night.jpg");
        Assert.True(File.Exists(artPath), $"Missing exterior backdrop art: {artPath}");
        Assert.True(new FileInfo(artPath).Length > 50_000, "Exterior backdrop image should be non-trivial.");
        output.WriteLine($"Verified exterior determinism and art asset ({new FileInfo(artPath).Length / 1024} KB).");
    }

    private static string FindRepoRoot()
    {
        string dir = AppContext.BaseDirectory;
        for (int i = 0; i < 10; i++)
        {
            if (Directory.Exists(Path.Combine(dir, "src", "LanternLane.Hunt.Godot")))
                return dir;
            dir = Directory.GetParent(dir)?.FullName ?? dir;
        }
        throw new DirectoryNotFoundException("Could not locate repository root.");
    }
}
