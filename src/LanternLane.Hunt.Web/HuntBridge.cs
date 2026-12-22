using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using LanternLane.Hunt.Core;

namespace LanternLane.Hunt.Web;

/// <summary>
/// Step 1 binary JS interop bridge for the side-view ghost hunt.
/// Runs fixed 1/60 s simulation steps and sends each frame as one binary float32 MemoryView block (no JSON).
/// </summary>
[SupportedOSPlatform("browser")]
public static partial class HuntBridge
{
    private static HuntSimulation Sim = new(1);

    [JSImport("globalThis.huntReceiveFrame")]
    internal static partial void PushFrame([JSMarshalAs<JSType.MemoryView>] ArraySegment<byte> frameBytes);

    [JSExport]
    public static void Reset(int seed)
    {
        Sim = new HuntSimulation(seed);
        PushFrame(Sim.PackBinaryFrame());
    }

    [JSExport]
    public static void StepFixedAndPush(
        double lMoveX, bool lJumpPressed, bool lJumpHeld, double lAimX, double lAimY, bool lHasAim, bool lFocusHeld, bool lActionPressed,
        double tMoveX, bool tJumpPressed, bool tJumpHeld, double tAimX, double tAimY, bool tHasAim, bool tActionPressed,
        bool swapPressed, bool player2Active)
    {
        var input = new HuntFrameInput(
            new PlayerInput(lMoveX, lJumpPressed, lJumpHeld, lAimX, lAimY, lHasAim, lFocusHeld, lActionPressed),
            new PlayerInput(tMoveX, tJumpPressed, tJumpHeld, tAimX, tAimY, tHasAim, false, tActionPressed),
            swapPressed,
            player2Active);
        Sim.StepFixed(input);
        PushFrame(Sim.PackBinaryFrame());
    }
}
