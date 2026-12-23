using Godot;
using LanternLane.Vigil.Core.Duel;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// How long the graphics card needs for a picture, in the corner after F3 or with --frames. The pictures per second alone say little:
/// they stop at what the screen can show.
/// </summary>
public sealed partial class FrameTimes : Label
{
    private readonly List<double> cards = new(), pictures = new();
    private double since;

    public override void _Ready()
    {
        AddThemeFontSizeOverride("font_size", 13);
        AddThemeColorOverride("font_outline_color", Colors.Black);
        AddThemeConstantOverride("outline_size", 5);
        Position = new Vector2(20, 640);
        Visible = OS.GetCmdlineUserArgs().Contains("--frames");
        RenderingServer.ViewportSetMeasureRenderTime(GetViewport().GetViewportRid(), Visible);
        Text = "…";
    }

    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (e is not InputEventKey { Pressed: true, Echo: false, Keycode: Key.F3 }) return;
        Visible = !Visible;
        RenderingServer.ViewportSetMeasureRenderTime(GetViewport().GetViewportRid(), Visible);
    }

    public override void _Process(double delta)
    {
        if (!Visible) return;
        cards.Add(RenderingServer.ViewportGetMeasuredRenderTimeGpu(GetViewport().GetViewportRid()));
        pictures.Add(delta * 1000);
        since += delta;
        if (since < 1) return;
        var size = GetViewport().GetVisibleRect().Size * GetViewport().GetStretchTransform().Scale;
        string card = cards.Max() > 0 ? $"Grafikkarte {cards.Average():0.0} ms, längstes {cards.Max():0.0} ms" : "Grafikkarte nicht messbar";
        Text = $"Grafik {Picture.Name(Picture.Level)}{(StrongLight.Runs ? "" : " (einfacher Zeichenweg)")}, {size.X:0} x {size.Y:0}: {card}; {pictures.Count / since:0} Bilder je Sekunde, längstes {pictures.Max():0.0} ms\n{RenderingServer.GetVideoAdapterName()}{(Picture.Card == CardKind.Integrated ? " (eingebaute Grafik)" : "")}, {RenderingServer.GetCurrentRenderingMethod()} über {RenderingServer.GetCurrentRenderingDriverName()}";
        if (OS.GetCmdlineUserArgs().Contains("--log")) GD.Print($"frames: {Text}");
        cards.Clear();
        pictures.Clear();
        since = 0;
    }
}
