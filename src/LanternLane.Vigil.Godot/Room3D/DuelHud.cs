using Godot;
using LanternLane.Vigil.Core.Duel;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>Two candles for life and salt, a line per ghost, keys until they have been used, and the end of the fight.</summary>
public sealed partial class DuelHud : Control
{
    public DuelSimulation Sim = null!;
    public bool Paused;
    public bool Quiet;
    private readonly HashSet<string> used = new();
    private string note = "";
    private double noteAge = 99, shownHp = 100, clock, time;
    private readonly Dictionary<string, double> said = new();
    private Font font = null!;

    private static readonly (string Id, string Key, string What)[] Keys =
    {
        ("move", "WASD", "gehen"), ("strike", "Linke Maustaste", "Hieb"), ("cut", "Rechte Maustaste halten und ziehen", "Schnitt durch Eisen und Stein"),
        ("dodge", "Leertaste", "ausweichen"), ("parry", "E", "parieren"), ("salt", "Umschalt halten und laufen", "Salz streuen, Ring schließen"), ("shutter", "Q halten", "Laterne schließen")
    };

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        font = ThemeDB.FallbackFont;
    }

    public void Used(string id) => used.Add(id);

    public void Tell(DuelEvent e)
    {
        string? s = e.Kind switch
        {
            DuelEventKind.LearnedHabit => (Habit)(int)e.Amount switch
            {
                Habit.Parry => "Er wartet auf deine Parade",
                Habit.DodgeLeft or Habit.DodgeRight => "Er kennt deine Seite",
                _ => "Er weiß, dass du zurückweichst"
            },
            DuelEventKind.LurkerCame => "Etwas ist in den Schatten",
            DuelEventKind.Pinned => "Vom Schatten zerdrückt",
            DuelEventKind.Swallowed => "Der Schatten hält ihn",
            DuelEventKind.SealClosed => e.Amount > 0.6 ? "Enger Ring: starkes Siegel" : "Weiter Ring: schwaches Siegel",
            DuelEventKind.ArmourFell => "Die Rüstung fällt",
            _ => null
        };
        if (s == null || said.TryGetValue(s, out double at) && time - at < 12) return;
        said[s] = time;
        note = s;
        noteAge = 0;
    }

    public void Begin(DuelSimulation sim)
    {
        Sim = sim;
        noteAge = 99;
        shownHp = DuelSimulation.FullHp;
        said.Clear();
    }

    /// <summary>Runs with the steps of the rules, so that a film shows the same as the game.</summary>
    public void Step(double dt)
    {
        time += dt;
        noteAge += dt;
        shownHp += (Sim.Hp - shownHp) * (1 - Math.Exp(-6 * dt));
    }

    public override void _Process(double delta)
    {
        Size = GetViewportRect().Size;
        clock += delta;
        QueueRedraw();
    }

    public override void _Draw()
    {
        var size = Size;
        Color wax = new(0.93f, 0.84f, 0.66f), dim = new(0.02f, 0.02f, 0.04f, 0.72f), pale = new(0.90f, 0.90f, 0.96f);
        Candle(new Vector2(34, size.Y - 40), 260, (float)(Math.Max(0, Sim.Hp) / DuelSimulation.FullHp), (float)(Math.Max(0, shownHp) / DuelSimulation.FullHp), wax, new Color(1f, 0.62f, 0.22f));
        Candle(new Vector2(34, size.Y - 20), 170, (float)(Sim.Salt / DuelSimulation.SaltFull), 0, new Color(0.80f, 0.86f, 0.95f), null);

        float y = 26;
        foreach (var g in Sim.Ghosts.Where(g => g.Alive))
        {
            string name = g.Kind == GhostKind.Warden ? "Der Küster" : "Der Lauernde";
            float w = g.Kind == GhostKind.Warden ? 380 : 180, x = size.X / 2 - w / 2;
            Text(name, new Vector2(size.X / 2, y), 15, pale, true);
            DrawRect(new Rect2(x, y + 7, w, 5), dim);
            DrawRect(new Rect2(x, y + 7, w * (float)(g.Hp / g.MaxHp), 5), new Color(0.45f, 0.82f, 1f));
            y += 36;
        }
        if (noteAge < 2.4 && !Sim.Won && !Sim.Lost)
            Text(note, new Vector2(size.X / 2, size.Y * 0.80f), 21, new Color(1f, 0.86f, 0.60f, (float)Math.Clamp((2.4 - noteAge) * 2, 0, 1)), true);

        if (!Quiet && !Paused)
        {
            float ky = size.Y - 22;
            foreach (var (id, key, what) in Keys.Reverse())
                if (!used.Contains(id))
                {
                    float w = font.GetStringSize(key + "  " + what, HorizontalAlignment.Left, -1, 14).X;
                    Text(key, new Vector2(size.X - 28 - w, ky), 14, new Color(1f, 0.80f, 0.48f), false);
                    Text(what, new Vector2(size.X - 28 - w + font.GetStringSize(key + "  ", HorizontalAlignment.Left, -1, 14).X, ky), 14, new Color(0.86f, 0.87f, 0.93f), false);
                    ky -= 21;
                }
        }
        if (Paused)
        {
            DrawRect(new Rect2(Vector2.Zero, size), new Color(0, 0, 0.02f, 0.62f));
            Text("Pause", new Vector2(size.X / 2, 150), 34, pale, true);
            float ky = 210;
            foreach (var (_, key, what) in Keys)
            {
                Text(key + ":  " + what, new Vector2(size.X / 2, ky), 18, pale, true);
                ky += 32;
            }
            Text("Esc: weiter     R: neu beginnen     F11: Vollbild     Entf: Spiel beenden", new Vector2(size.X / 2, ky + 34), 16, new Color(1f, 0.80f, 0.48f), true);
        }
        else if (Sim.Won || Sim.Lost)
        {
            DrawRect(new Rect2(0, size.Y * 0.36f, size.X, 128), new Color(0, 0, 0.02f, 0.66f));
            Text(Sim.Won ? "Im Chor ist es still" : "Das Licht ist aus", new Vector2(size.X / 2, size.Y * 0.36f + 58), 38, Sim.Won ? new Color(1f, 0.85f, 0.55f) : new Color(0.62f, 0.78f, 1f), true);
            Text($"{Sim.Time:0} Sekunden, {Sim.HitsTaken} Treffer eingesteckt.   R: noch einmal", new Vector2(size.X / 2, size.Y * 0.36f + 98), 18, pale, true);
        }
    }

    private void Candle(Vector2 at, float length, float full, float late, Color wax, Color? flame)
    {
        DrawRect(new Rect2(at.X - 2, at.Y - 6, length + 4, 12), new Color(0.02f, 0.02f, 0.04f, 0.72f));
        if (late > full) DrawRect(new Rect2(at.X, at.Y - 4, length * late, 8), new Color(0.75f, 0.16f, 0.12f));
        DrawRect(new Rect2(at.X, at.Y - 4, length * full, 8), wax);
        if (flame == null || full <= 0) return;
        float x = at.X + length * full, f = 1 + 0.15f * MathF.Sin((float)clock * 11);
        DrawColoredPolygon(new[] { new Vector2(x, at.Y - 5), new Vector2(x + 7, at.Y - 3), new Vector2(x + 17 * f, at.Y), new Vector2(x + 7, at.Y + 3), new Vector2(x, at.Y + 5) }, flame.Value);
    }

    private void Text(string s, Vector2 at, int size, Color c, bool centre)
    {
        if (centre) at.X -= font.GetStringSize(s, HorizontalAlignment.Left, -1, size).X / 2;
        DrawString(font, at + new Vector2(1.5f, 1.5f), s, HorizontalAlignment.Left, -1, size, new Color(0, 0, 0, 0.8f * c.A));
        DrawString(font, at, s, HorizontalAlignment.Left, -1, size, c);
    }
}
