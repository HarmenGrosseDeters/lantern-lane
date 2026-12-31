using Godot;

namespace LanternLane.Vigil.Godot.Side2D.Bend;

/// <summary>Which hunter is which, the keys, and the line of a cut.</summary>
public sealed partial class BendHud : Control
{
    private static readonly Color Pale = new(0.96f, 0.93f, 0.82f), Dim = new(0.80f, 0.78f, 0.70f, 0.85f), Ink = new(0.03f, 0.03f, 0.04f);
    private Font font = null!;
    private Vector2 old, fresh;
    private (Vector2 From, Vector2 To) flash;
    private float flashed = 9, done = 9, time;
    private int parted;

    public bool Paused { get; set; }
    public bool Slow { get; set; }
    public string Bare { get; set; } = "";
    public (Vector2 From, Vector2 To)? Line { get; set; }

    public override void _Ready()
    {
        Size = SideStage.Screen;
        MouseFilter = MouseFilterEnum.Ignore;
        font = new SystemFont { FontNames = ["Georgia", "Palatino Linotype", "DejaVu Serif", "serif"], FontWeight = 600 };
    }

    public void At(Vector2 left, Vector2 right) => (old, fresh) = (left, right);
    public void Flash(Vector2 from, Vector2 to) => (flash, flashed) = ((from, to), 0);
    public void Done(int triangles) => (parted, done) = (triangles, 0);

    public void Pass(float dt)
    {
        time += dt;
        flashed += dt;
        done += dt;
        QueueRedraw();
    }

    public override void _Draw()
    {
        Name(old, "Bisher: steife Teile");
        Name(fresh, "Neu: biegt sich");
        const string keys = "A/D gehen    Rechte Maustaste halten: Laterne heben    Linke Maustaste: schlagen    Links halten und ziehen: Umhang schneiden";
        const string more = "R: Umhang ganz    M: Dreiecke und Knochen    T: Zeitlupe    Esc: Pause";
        DrawRect(new Rect2(0, 668, 1280, 52), Ink with { A = 0.62f });
        DrawString(font, new Vector2(0, 690), keys, HorizontalAlignment.Center, 1280, 15, Pale);
        DrawString(font, new Vector2(0, 710), more, HorizontalAlignment.Center, 1280, 14, Dim);
        if (Slow) DrawString(font, new Vector2(24, 38), "Zeitlupe", HorizontalAlignment.Left, -1, 18, Pale);
        if (Bare.Length > 0) DrawString(font, new Vector2(0, 38), Bare, HorizontalAlignment.Right, 1256, 16, Pale);

        if (Line is { } l)
        {
            DrawLine(l.From, l.To, new Color(0, 0, 0, 0.5f), 4, true);
            DrawLine(l.From, l.To, new Color(0.85f, 0.95f, 1, 0.9f), 1.6f, true);
            DrawCircle(l.From, 3.5f, new Color(0.85f, 0.95f, 1));
        }
        if (flashed < 0.16f)
        {
            float k = 1 - flashed / 0.16f;
            var across = (flash.To - flash.From).Orthogonal().Normalized() * 5 * k;
            var middle = (flash.From + flash.To) / 2;
            DrawColoredPolygon([flash.From, middle + across, flash.To, middle - across], new Color(0.92f, 0.98f, 1, k));
        }
        if (!Paused) return;
        DrawRect(new Rect2(Vector2.Zero, Size), Ink with { A = 0.7f });
        DrawString(font, new Vector2(0, 320), "Pause", HorizontalAlignment.Center, 1280, 46, Pale);
        DrawString(font, new Vector2(0, 366), "Esc: weiter    X: beenden", HorizontalAlignment.Center, 1280, 20, Dim);
    }

    private void Name(Vector2 at, string what)
    {
        float wide = font.GetStringSize(what, HorizontalAlignment.Left, -1, 17).X;
        DrawRect(new Rect2(at.X - wide / 2 - 10, at.Y - 1, wide + 20, 26), Ink with { A = 0.62f });
        DrawString(font, new Vector2(at.X - wide / 2, at.Y + 18), what, HorizontalAlignment.Left, -1, 17, Pale);
    }
}
