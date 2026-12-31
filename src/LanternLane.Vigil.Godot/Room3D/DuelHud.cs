using Godot;
using g3;
using LanternLane.Vigil.Core.Duel;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>Two candles for life and salt, a line per ghost, the lesson, a reason where a blow landed, and the end of the fight.</summary>
public sealed partial class DuelHud : Control
{
    public DuelSimulation Sim = null!;
    public bool Paused;
    public DuelProfile Profile = null!;
    /// <summary>The name of the small room, or empty in the choir.</summary>
    public string Place = "";
    /// <summary>1 is black: between two rooms.</summary>
    public double Black;
    public bool Quiet;
    /// <summary>The hunter can go on walking after the fight: the words about its end are not in the way for long.</summary>
    public bool WalksOn;
    /// <summary>For a room of the villa: what is said after the victory, or nothing.</summary>
    public Func<DuelSimulation, (string Title, string Next)?>? Over;
    /// <summary>A room's own names for its ghosts.</summary>
    public Func<DuelGhost, string?>? Named;
    private double overAge;
    /// <summary>Where a place in the room appears on the screen, at a height in metres.</summary>
    public Func<Vector2d, double, Vector2>? OnScreen;
    private readonly List<(string Text, Vector2d At, double Age)> reasons = new();
    private string praise = "";
    private int thrown;
    private double praiseAge = 99, cardAge, exampleFrom;
    private string card = "";
    private string note = "";
    private double noteAge = 99, shownHp = 100, clock, time;
    private readonly Dictionary<string, double> said = new();
    private Font font = null!;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        font = ThemeDB.FallbackFont;
    }

    public void Tell(DuelEvent e)
    {
        if (e.Kind == DuelEventKind.Learned && e.Amount > 0)
        {
            praise = !Sim.Lessons!.Over ? "Gut!" : Place != "" ? "Geschafft!" : "Das ist alles. Jetzt kämpft er ernst.";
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
                Habit.Glare => "Er rechnet mit deinem Licht",
                Habit.DodgeLeft or Habit.DodgeRight => "Er kennt deine Seite",
                Habit.DodgeThrough => "Sie erwartet deinen Sprung",
                Habit.BehindPillar => "Sie sucht dich hinter dem Pfeiler",
                Habit.KeepDistance => "Sie hält dich auf Abstand",
                Habit.BackCut => "Sie rechnet mit dem Schnitt von hinten",
                _ => "Er weiß, dass du zurückweichst"
            },
            DuelEventKind.PoleStuck when Sim.Ghosts.All(g => g.Pole >= DuelSimulation.WholePole) => "Die Stange steckt fest: schneide sie durch",
            DuelEventKind.PoleCut => "Er reicht nicht mehr so weit",
            DuelEventKind.MindsStone => "Er schlägt nicht mehr neben dem Stein",
            DuelEventKind.LurkerCame => "Etwas ist in den Schatten",
            DuelEventKind.Pinned => "Vom Schatten zerdrückt",
            DuelEventKind.Swallowed when Sim.Lessons?.Current != Lesson.Cut => "Der Schatten hält ihn",
            DuelEventKind.SealClosed => Sim.Seal?.HunterShield == true ? "Salzring schützt vor dem Klang" : e.Amount > 0.6 ? "Enger Ring: starkes Siegel" : "Weiter Ring: schwaches Siegel",
            DuelEventKind.SoundBlocked => "Der Salzring schluckt den Klang",
            DuelEventKind.BackstabStun => "Von hinten getroffen — offen",
            DuelEventKind.Fled => "Er flieht!",
            DuelEventKind.PlateTaken => $"Ein Stück seiner Platte: Treffer tun {Math.Round(100 * e.Amount)} % weniger weh",
            DuelEventKind.ArmourFell => "Die Rüstung fällt",
            DuelEventKind.StoneLifted => thrown++ > 0 ? "Er wirft!"
                : Sim != null && (Sim.Hunter - e.At).Length < DuelSimulation.GlareReach - 0.3 ? "Er wirft! Raus aus dem Schatten, oder blende ihn" : "Er wirft! Raus aus dem Schatten",
            _ => null
        };
        if (s == null || said.TryGetValue(s, out double at) && time - at < 12) return;
        said[s] = time;
        note = s;
        noteAge = 0;
    }

    public void Say(string text) => (note, noteAge) = (text, 0);

    public void Begin(DuelSimulation sim)
    {
        Sim = sim;
        noteAge = 99;
        shownHp = DuelSimulation.FullHp;
        said.Clear();
        thrown = 0;
        reasons.Clear();
        praiseAge = 99;
        // nobody was there from the start: nothing ends
        overAge = sim.Ghosts.Count == 0 ? 99 : 0;
    }

    /// <summary>Runs with the steps of the rules, so that a film shows the same as the game.</summary>
    public void Step(double dt)
    {
        time += dt;
        noteAge += dt;
        praiseAge += dt;
        if (Sim.Won) overAge += dt;
        for (int i = 0; i < reasons.Count; i++) reasons[i] = reasons[i] with { Age = reasons[i].Age + dt };
        reasons.RemoveAll(o => o.Age > 1.3);
        shownHp += (Sim.Hp - shownHp) * (1 - Math.Exp(-6 * dt));
    }

    /// <summary>Viewport-edge position and 0..1 strength for a faint cool mist glow when the Bell-Ringer is off-screen.</summary>
    public Vector2? BellEdgeAt;
    public float BellEdgeStrength;

    public override void _Process(double delta)
    {
        Size = GetViewportRect().Size;
        clock += delta;
        QueueRedraw();
    }

    public override void _Draw()
    {
        var size = Size;
        DrawBellEdgeGlow(size);
        Color wax = new(0.93f, 0.84f, 0.66f), dim = new(0.02f, 0.02f, 0.04f, 0.72f), pale = new(0.90f, 0.90f, 0.96f);
        Candle(new Vector2(34, size.Y - 40), 260, (float)(Math.Max(0, Sim.Hp) / DuelSimulation.FullHp), (float)(Math.Max(0, shownHp) / DuelSimulation.FullHp), wax, new Color(1f, 0.62f, 0.22f));
        Candle(new Vector2(34, size.Y - 20), 170, (float)(Sim.Salt / DuelSimulation.SaltFull), 0, new Color(0.80f, 0.86f, 0.95f), null);

        // the charge of the lantern: one flame for each good glare
        for (int i = 0; i < DuelSimulation.FullCharge; i++)
        {
            var at = new Vector2(330 + i * 24, size.Y - 32);
            bool on = i < Sim.Charge, full = Sim.Charge >= DuelSimulation.FullCharge;
            float h = on ? 13 + (full ? 3 * MathF.Sin((float)clock * 8 + i) : 0) : 10;
            DrawCircle(at, 11, dim);
            DrawColoredPolygon(new[] { at + new Vector2(-6, 3), at + new Vector2(0, -h), at + new Vector2(6, 3), at + new Vector2(0, 8) }, on ? new Color(1f, full ? 0.90f : 0.72f, full ? 0.55f : 0.30f) : new Color(0.32f, 0.33f, 0.40f));
        }

        bool isCrypt = Sim.Ghosts.Any(g => g.Kind == GhostKind.BellRinger);
        float y = 26;
        foreach (var g in Sim.Ghosts.Where(g => g.Alive && !g.Asleep))
        {
            // in the small rooms their health decides nothing, except in the Low Crypt boss room
            if (Place != "" && !isCrypt) continue;
            string name = Named?.Invoke(g) ?? (g.Kind == GhostKind.BellRinger ? "Die Glöcknerin" : Place != "" && !isCrypt ? "Der Wächter" : g.Kind == GhostKind.Warden ? "Der Küster" : g.Kind == GhostKind.Drowned ? "Der Ertrunkene" : g.Kind == GhostKind.Moth ? "Der Falter" : "Der Lauernde");
            float w = g.Kind is GhostKind.Warden or GhostKind.BellRinger ? 380 : 180, x = size.X / 2 - w / 2;
            Text(name, new Vector2(size.X / 2, y), 15, pale, true);
            DrawRect(new Rect2(x, y + 7, w, 5), dim);
            DrawRect(new Rect2(x, y + 7, w * (float)(g.Hp / g.MaxHp), 5), g.Kind == GhostKind.BellRinger ? new Color(0.92f, 0.74f, 0.38f) : new Color(0.45f, 0.82f, 1f));
            y += 36;
        }
        if (Place != "" && !Paused)
        {
            Text(Place, new Vector2(28, 38), 19, new Color(0.90f, 0.90f, 0.96f, 0.85f), false);
            if (Sim.Lessons?.Progress is { } p)
                for (int i = 0; i < p.Of; i++)
                {
                    DrawCircle(new Vector2(38 + i * 26, 62), 9, dim);
                    DrawCircle(new Vector2(38 + i * 26, 62), 6, i < p.Done ? new Color(1f, 0.78f, 0.36f) : new Color(0.32f, 0.33f, 0.40f));
                }
        }
        if (noteAge < (WalksOn ? 3.6 : 2.4) && (!Sim.Won || WalksOn) && !Sim.Lost)
            Text(note, new Vector2(size.X / 2, size.Y * 0.70f), 21, new Color(1f, 0.86f, 0.60f, (float)Math.Clamp(((WalksOn ? 3.6 : 2.4) - noteAge) * 2, 0, 1)), true);

        if (!Paused && !Sim.Won && !Sim.Lost && OnScreen != null)
            for (int i = 0; i < reasons.Count; i++)
            {
                // a newer reason at the same place pushes the older one up
                var (text, at, age) = reasons[i];
                int newer = reasons.Skip(i + 1).Count(o => (o.At - at).Length < 1.2);
                Text(text, OnScreen(at, 2.3) - new Vector2(0, (float)age * 26 + 24 * newer), 20, new Color(1f, 0.93f, 0.78f, (float)Math.Clamp((1.3 - age) * 3, 0, 1)), true);
            }
        // what was switched on with one press and goes on by itself
        // also after a fight in the villa: in the dark nobody finds the way out
        if (!Paused && (!Sim.Won || WalksOn) && !Sim.Lost && !Profile.Keys.Hold && !Quiet)
        {
            string on = Sim.Strewing ? Profile.Keys.Fill("Salz läuft, {salt}: aus", DuelMenu.Name) : Sim.ClosedFor > 0.6 ? Profile.Keys.Fill("Laterne zu, {lantern}: auf", DuelMenu.Name) : "";
            if (on != "") Text(on, new Vector2(420, size.Y - 24), 21, new Color(0.85f, 0.92f, 1f, 0.88f + 0.12f * MathF.Sin((float)clock * 5)), false);
        }
        // in the villa a lesson can go on after the ghost: a locked door
        if (!Quiet && !Paused && (!Sim.Won || WalksOn && Sim.Lessons?.Says(Sim) != null) && !Sim.Lost) { DrawExample(); DrawLesson(size); }
        if (Black > 0) DrawRect(new Rect2(Vector2.Zero, size), new Color(0, 0, 0.01f, (float)Math.Min(1, Black)));
        var over = Over?.Invoke(Sim);
        if (!Paused && (Sim.Lost || Sim.Won && (Place == "" || isCrypt) && !(WalksOn && (over == null || overAge > 5))))
        {
            DrawRect(new Rect2(0, size.Y * 0.36f, size.X, 128), new Color(0, 0, 0.02f, 0.66f));
            Text(Sim.Won ? (isCrypt ? "In der Gruft ist es still" : over?.Title ?? "Im Chor ist es still") : "Das Licht ist aus", new Vector2(size.X / 2, size.Y * 0.36f + 58), 38, Sim.Won ? new Color(1f, 0.85f, 0.55f) : new Color(0.62f, 0.78f, 1f), true);
            Text($"{Sim.Time:0} Sekunden, {Sim.HitsTaken} Treffer eingesteckt.   {(Sim.Won ? over?.Next : null) ?? "R: noch einmal   Esc: Raum wählen"}", new Vector2(size.X / 2, size.Y * 0.36f + 98), 18, pale, true);
        }
    }

    /// <summary>
    /// How a cut is drawn, without words: a mouse comes, its left button goes down, it moves across and a line follows it, the button comes
    /// up. Over and over until the hunter has done it.
    /// </summary>
    private void DrawExample()
    {
        bool busy = Sim.State is HunterState.DrawCut or HunterState.Cut;
        if (Sim.Lessons?.Example(Sim) is not { } way || OnScreen == null || busy) { exampleFrom = Sim.Time; return; }
        // a new room starts its clock anew
        exampleFrom = Math.Min(exampleFrom, Sim.Time);
        double t = (Sim.Time - exampleFrom) % 2.8, u = Math.Clamp((t - 0.7) / 0.9, 0, 1);
        u = u * u * (3 - 2 * u);
        bool down = t is > 0.45 and < 1.75;
        float seen = (float)(Math.Clamp(t * 4, 0, 1) * Math.Clamp((2.6 - t) * 3, 0, 1));
        Vector2 a = OnScreen(way.From, 1.0), b = OnScreen(way.To, 1.0), at = a.Lerp(b, (float)u);
        var gold = new Color(1f, 0.80f, 0.42f, seen);
        for (int i = 0; i < 14; i++) DrawLine(a.Lerp(b, i / 14f), a.Lerp(b, (i + 0.5f) / 14), new Color(1, 1, 1, 0.28f * seen), 2);
        if (t > 0.45)
        {
            float after = t > 1.75 ? 1 : 0;
            DrawLine(a, at, new Color(gold.R, gold.G, gold.B, seen * (0.35f + 0.4f * after)), 11 + 5 * after);
            DrawLine(a, at, new Color(1, 0.97f, 0.88f, seen), 4);
        }
        DrawArc(a, 9, 0, MathF.Tau, 20, gold, 2.5f, true);
        // the mouse hangs below its own point, so that it covers nothing
        var m = at + new Vector2(6, 8);
        const float w = 30, h = 44;
        var body = new List<Vector2>();
        for (int i = 0; i < 24; i++)
        {
            float g = i / 24f * MathF.Tau, c = MathF.Cos(g), s = MathF.Sin(g);
            body.Add(m + new Vector2(w / 2, h / 2) + new Vector2(MathF.Sign(c) * MathF.Pow(MathF.Abs(c), 0.7f) * w / 2, MathF.Sign(s) * MathF.Pow(MathF.Abs(s), 0.7f) * h / 2));
        }
        DrawColoredPolygon(body.ToArray(), new Color(0.05f, 0.05f, 0.09f, 0.88f * seen));
        if (down)
        {
            var left = body.Where(p => p.Y <= m.Y + h * 0.42f && p.X <= m.X + w / 2).Append(m + new Vector2(w / 2, h * 0.42f)).ToArray();
            DrawColoredPolygon(left, gold);
            DrawArc(at, 14 + 3 * MathF.Sin((float)clock * 14), 0, MathF.Tau, 24, gold, 2, true);
        }
        DrawPolyline(body.Append(body[0]).ToArray(), new Color(1, 1, 1, seen), 2, true);
        DrawLine(m + new Vector2(w / 2, 0), m + new Vector2(w / 2, h * 0.42f), new Color(1, 1, 1, seen), 1.5f);
        DrawLine(m + new Vector2(1, h * 0.42f), m + new Vector2(w - 1, h * 0.42f), new Color(1, 1, 1, seen), 1.5f);
    }

    /// <summary>One thing at a time: the key in a frame and what to do with it. While the fight waits, the frame beats.</summary>
    private void DrawLesson(Vector2 size)
    {
        float y = size.Y * 0.905f; // clear of the three flames
        if (praiseAge < 1.6) Text(praise, new Vector2(size.X / 2, y - 46), 22, new Color(1f, 0.82f, 0.42f, (float)Math.Clamp((1.6 - praiseAge) * 3, 0, 1)), true);
        var shown = Sim.Lessons?.Says(Sim);
        if (shown == null)
        {
            string k = "Esc: Tasten und Pause";
            Text(k, new Vector2(size.X - 28 - font.GetStringSize(k, HorizontalAlignment.Left, -1, 14).X, size.Y - 22), 14, new Color(0.86f, 0.87f, 0.93f, 0.7f), false);
            return;
        }
        var (raw, text) = shown.Value;
        string key = Profile.Keys.Fill(raw, DuelMenu.Name);
        if (text != card) (card, cardAge) = (text, 0);
        cardAge += GetProcessDeltaTime();
        bool waits = Sim.Lessons!.Waiting;
        int big = waits ? 21 : 16;
        float beat = waits ? 0.5f + 0.5f * MathF.Sin((float)clock * 9) : 0, wKey = font.GetStringSize(key, HorizontalAlignment.Left, -1, big).X, wText = font.GetStringSize(text, HorizontalAlignment.Left, -1, big).X;
        float x = size.X / 2 - (wKey + wText + 34) / 2;
        var gold = new Color(1f, 0.80f, 0.42f);
        // small and at the lower edge: the fight is what one should look at
        DrawRect(new Rect2(x - 8, y - big - 6, wKey + wText + 50, big + 18), new Color(0.02f, 0.02f, 0.05f, waits ? 0.72f : 0.50f));
        DrawRect(new Rect2(x, y - big - 1, wKey + 16, big + 8), new Color(gold.R, gold.G, gold.B, 0.10f + 0.45f * beat));
        DrawRect(new Rect2(x, y - big - 1, wKey + 16, big + 8), gold, false, 1);
        Text(key, new Vector2(x + 8, y), big, gold, false);
        Text(text, new Vector2(x + wKey + 28, y), big, new Color(0.97f, 0.96f, 0.93f, (float)Math.Clamp(0.3 + cardAge * 4, 0, 1)), false);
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

    /// <summary>
    /// Faint cool pale-silver glow along the screen edge toward an off-screen Bell-Ringer.
    /// Deliberately soft, wide, and cool-toned with no icons or urgent pulses so it never reads as an attack warning.
    /// </summary>
    private void DrawBellEdgeGlow(Vector2 size)
    {
        if (BellEdgeAt is not { } edge || BellEdgeStrength <= 0.01f || Paused || Sim.Won || Sim.Lost) return;
        var center = size * 0.5f;
        var inward = (center - edge).Normalized();
        var tangent = new Vector2(-inward.Y, inward.X);
        float breath = 0.84f + 0.16f * MathF.Sin((float)clock * 2.2f);
        var origin = edge - inward * 18f;

        const int layers = 7;
        const int steps = 24;
        var pts = new Vector2[steps];
        for (int k = 0; k < layers; k++)
        {
            float t = (k + 1f) / layers;
            float along = Mathf.Lerp(72f, 225f, t);
            float reach = Mathf.Lerp(26f, 96f, t);
            float alpha = 0.032f * (1.15f - 0.55f * t) * BellEdgeStrength * breath;
            var col = new Color(0.64f, 0.76f, 0.90f, alpha);
            for (int i = 0; i < steps; i++)
            {
                float a = i * MathF.Tau / steps;
                pts[i] = origin + tangent * (MathF.Cos(a) * along) + inward * (MathF.Sin(a) * reach);
            }
            DrawColoredPolygon(pts, col);
        }
    }

    private void Text(string s, Vector2 at, int size, Color c, bool centre)
    {
        if (centre) at.X -= font.GetStringSize(s, HorizontalAlignment.Left, -1, size).X / 2;
        // a dark edge all around: these words also stand on the bright cone of a glare
        DrawStringOutline(font, at, s, HorizontalAlignment.Left, -1, size, 7, new Color(0.02f, 0.02f, 0.05f, 0.85f * c.A));
        DrawString(font, at, s, HorizontalAlignment.Left, -1, size, c);
    }
}
