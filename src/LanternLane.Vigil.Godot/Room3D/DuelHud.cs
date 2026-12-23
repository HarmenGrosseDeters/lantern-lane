using Godot;
using g3;
using LanternLane.Vigil.Core.Duel;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>Two candles for life and salt, a line per ghost, the lesson, a reason where a blow landed, and the end of the fight.</summary>
public sealed partial class DuelHud : Control
{
    public DuelSimulation Sim = null!;
    public bool Paused;
    public bool Quiet;
    /// <summary>Where a place in the room appears on the screen, at a height in metres.</summary>
    public Func<Vector2d, double, Vector2>? OnScreen;
    private readonly List<(string Text, Vector2d At, double Age)> reasons = new();
    private string praise = "";
    private double praiseAge = 99, cardAge;
    private string card = "";
    private string note = "";
    private double noteAge = 99, shownHp = 100, clock, time;
    private readonly Dictionary<string, double> said = new();
    private Font font = null!;

    private static readonly (string Key, string What)[] Keys =
    {
        ("WASD", "gehen"), ("Linke Maustaste", "Hieb, trifft nur, wo keine Platte ist"), ("Linke Maustaste halten und ziehen", "Schnitt durch Platte und Pfeiler"),
        ("Rechte Maustaste (oder E)", "abwehren, öffnet ihn"), ("Leertaste und Richtung", "ausweichen"), ("Umschalt halten und laufen", "Salz streuen: ein geschlossener Ring hält ihn"),
        ("Q antippen", "Blitz, wenn die Laterne geladen ist (jedes Abwehren lädt sie)"), ("Q halten", "Laterne schließen: leise schleichen, dicht bei ihm öffnen erschreckt ihn")
    };

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        font = ThemeDB.FallbackFont;
    }

    public void Tell(DuelEvent e)
    {
        if (e.Kind == DuelEventKind.Learned && e.Amount > 0)
        {
            praise = Sim.Lessons!.Over ? "Das ist alles. Jetzt kämpft er ernst." : "Gut!";
            praiseAge = 0;
        }
        if (DuelReasons.For(e, Sim) is { } why && !reasons.Any(o => o.Text == why && o.Age < 0.7))
        {
            reasons.RemoveAll(o => o.Text == why);
            reasons.Add((why, e.At, 0));
        }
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
        reasons.Clear();
        praiseAge = 99;
    }

    /// <summary>Runs with the steps of the rules, so that a film shows the same as the game.</summary>
    public void Step(double dt)
    {
        time += dt;
        noteAge += dt;
        praiseAge += dt;
        for (int i = 0; i < reasons.Count; i++) reasons[i] = reasons[i] with { Age = reasons[i].Age + dt };
        reasons.RemoveAll(o => o.Age > 1.3);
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

        // the charge of the lantern: one flame for each parry
        for (int i = 0; i < DuelSimulation.FullCharge; i++)
        {
            var at = new Vector2(330 + i * 24, size.Y - 32);
            bool on = i < Sim.Charge, full = Sim.Charge >= DuelSimulation.FullCharge;
            float h = on ? 13 + (full ? 3 * MathF.Sin((float)clock * 8 + i) : 0) : 10;
            DrawCircle(at, 11, dim);
            DrawColoredPolygon(new[] { at + new Vector2(-6, 3), at + new Vector2(0, -h), at + new Vector2(6, 3), at + new Vector2(0, 8) }, on ? new Color(1f, full ? 0.90f : 0.72f, full ? 0.55f : 0.30f) : new Color(0.32f, 0.33f, 0.40f));
        }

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
            Text(note, new Vector2(size.X / 2, size.Y * 0.70f), 21, new Color(1f, 0.86f, 0.60f, (float)Math.Clamp((2.4 - noteAge) * 2, 0, 1)), true);

        if (!Paused && !Sim.Won && !Sim.Lost && OnScreen != null)
            for (int i = 0; i < reasons.Count; i++)
            {
                // a newer reason at the same place pushes the older one up
                var (text, at, age) = reasons[i];
                int newer = reasons.Skip(i + 1).Count(o => (o.At - at).Length < 1.2);
                Text(text, OnScreen(at, 2.3) - new Vector2(0, (float)age * 26 + 24 * newer), 20, new Color(1f, 0.93f, 0.78f, (float)Math.Clamp((1.3 - age) * 3, 0, 1)), true);
            }
        if (!Quiet && !Paused && !Sim.Won && !Sim.Lost) DrawLesson(size);
        if (Paused)
        {
            DrawRect(new Rect2(Vector2.Zero, size), new Color(0, 0, 0.02f, 0.62f));
            Text("Pause", new Vector2(size.X / 2, 150), 34, pale, true);
            float ky = 210;
            foreach (var (key, what) in Keys)
            {
                Text(key + ":  " + what, new Vector2(size.X / 2, ky), 18, pale, true);
                ky += 32;
            }
            Text("Esc: weiter     R: neu beginnen     L: Einführung     F11: Vollbild     Entf: Spiel beenden", new Vector2(size.X / 2, ky + 34), 16, new Color(1f, 0.80f, 0.48f), true);
        }
        else if (Sim.Won || Sim.Lost)
        {
            DrawRect(new Rect2(0, size.Y * 0.36f, size.X, 128), new Color(0, 0, 0.02f, 0.66f));
            Text(Sim.Won ? "Im Chor ist es still" : "Das Licht ist aus", new Vector2(size.X / 2, size.Y * 0.36f + 58), 38, Sim.Won ? new Color(1f, 0.85f, 0.55f) : new Color(0.62f, 0.78f, 1f), true);
            Text($"{Sim.Time:0} Sekunden, {Sim.HitsTaken} Treffer eingesteckt.   R: noch einmal", new Vector2(size.X / 2, size.Y * 0.36f + 98), 18, pale, true);
        }
    }

    /// <summary>One thing at a time: the key in a frame and what to do with it. While the fight waits, the frame beats.</summary>
    private void DrawLesson(Vector2 size)
    {
        float y = size.Y * 0.83f;
        if (praiseAge < 1.6) Text(praise, new Vector2(size.X / 2, y - 46), 22, new Color(1f, 0.82f, 0.42f, (float)Math.Clamp((1.6 - praiseAge) * 3, 0, 1)), true);
        var shown = Sim.Lessons?.Shown(Sim);
        if (shown == null)
        {
            string k = "Esc: Tasten und Pause";
            Text(k, new Vector2(size.X - 28 - font.GetStringSize(k, HorizontalAlignment.Left, -1, 14).X, size.Y - 22), 14, new Color(0.86f, 0.87f, 0.93f, 0.7f), false);
            return;
        }
        var (key, text) = shown.Value;
        if (text != card) (card, cardAge) = (text, 0);
        cardAge += GetProcessDeltaTime();
        bool waits = Sim.Lessons!.Waiting;
        int big = waits ? 30 : 22;
        float beat = waits ? 0.5f + 0.5f * MathF.Sin((float)clock * 9) : 0, wKey = font.GetStringSize(key, HorizontalAlignment.Left, -1, big).X, wText = font.GetStringSize(text, HorizontalAlignment.Left, -1, big).X;
        float x = size.X / 2 - (wKey + wText + 54) / 2;
        var gold = new Color(1f, 0.80f, 0.42f);
        DrawRect(new Rect2(x - 14, y - big - 12, wKey + wText + 82, big + 32), new Color(0.02f, 0.02f, 0.05f, 0.78f));
        DrawRect(new Rect2(x, y - big - 4, wKey + 24, big + 16), new Color(gold.R, gold.G, gold.B, 0.12f + 0.45f * beat));
        DrawRect(new Rect2(x, y - big - 4, wKey + 24, big + 16), gold, false, 2);
        Text(key, new Vector2(x + 12, y), big, gold, false);
        Text(text, new Vector2(x + wKey + 42, y), big, new Color(0.97f, 0.96f, 0.93f, (float)Math.Clamp(0.3 + cardAge * 4, 0, 1)), false);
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
