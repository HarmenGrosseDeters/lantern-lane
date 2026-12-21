using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using LanternLane.Hunt.Core;

namespace LanternLane.Hunt.Web;

/// <summary>
/// Binary JS interop bridge for the side-view ghost hunt iPad measurement probe.
/// Sends each frame from C# to JavaScript as a single contiguous float32 MemoryView block (no JSON).
/// </summary>
[SupportedOSPlatform("browser")]
public static partial class HuntBridge
{
    private static readonly HuntScene Scene = new();

    [JSImport("globalThis.huntReceiveFrame")]
    internal static partial void PushFrame([JSMarshalAs<JSType.MemoryView>] ArraySegment<byte> frameBytes);

    [JSExport]
    public static void StepAndPush(double dtSeconds, double aimX, double aimY, bool hasAim)
    {
        if (hasAim)
            Scene.SetAimPoint(aimX, aimY);

        Scene.Step(dtSeconds);
        PushFrame(Scene.PackBinaryFrame());
    }
}
