using System;
using System.Linq;
using Godot;
using LanternLane.Hunt.Core;

namespace LanternLane.Hunt.Godot;

/// <summary>Everything that lies over the picture: status, the one line that says what to do next, map, album, letters.</summary>
public sealed partial class ManorGameRoot
{
    private string? ownAddress;
    private static readonly string[] NightWords = ["Erste", "Zweite", "Dritte", "Vierte", "Fünfte", "Sechste"];

    private void DrawHud(CanvasItem c)
    {
        if (guestPlaying && inExterior)
        {
            Shade(c, 0.55f);
            ManorUi.Text(c, new Vector2(BaseW * 0.5f, BaseH * 0.5f), "Verbunden. Gleich geht es los …", 54, ManorUi.Gold, true, ManorUi.Title, outline: true);
            if (TapMode) DrawTapSymbols(c); // only the menu out here
            else ManorUi.Rich(c, new Vector2(BaseW * 0.5f, BaseH * 0.5f + 70f), "[Esc] Menü", 24, ManorUi.Cream, centered: true);
            return;
        }
        if (inExterior)
        {
            if (showTitle) DrawTitle(c);
            else if (showGreetingLetter) DrawLetter(c, greetingText, "Los geht's!", gift: false);
            else if (!exterior.EnteringDoor && !exterior.NearDoor)
                DrawRibbon(c, TapMode ? "Tippt auf die Haustür." : "Geht mit [A] und [D] zur Haustür. Die Maus lenkt die Laterne.", ManorUi.Gold, 1f);
            if (!TapMode) DrawPointer(c);
            else if (!showTitle && !showGreetingLetter) DrawTapSymbols(c);
            return;
        }

        if (sim.IsSplitScreen)
        {
            c.DrawRect(new Rect2(BaseW * 0.5f - 5f, 0, 10f, BaseH), new Color(0.05f, 0.04f, 0.04f), true);
            c.DrawRect(new Rect2(BaseW * 0.5f - 2f, 0, 4f, BaseH), new Color(0.72f, 0.54f, 0.26f), true);
        }

        bool page = PageOpen;
        DrawStatus(c);
        if (!page && !paused)
        {
            DrawSoundDirection(c);
            bool tug = sim.GhostPhase == VillaGhostPhase.TrappedTugOfWar;
            bool card = nightCardAge < 5.0 && sim.Outcome == VillaRoundOutcome.InProgress;
            if (guestPlaying && hostPaused) DrawRibbon(c, Web ? "Das andere Gerät macht eine Pause." : "Der andere PC macht eine Pause.", ManorUi.Gold, 1f);
            else if (guestPlaying && hostHalted && !inExterior) DrawRibbon(c, Web ? "Das andere Gerät liest noch." : "Der andere PC liest noch.", ManorUi.Gold, 1f);
            else if (card) DrawNightCard(c);
            // One line for everything: fresh news replace the standing hint for a moment.
            else if (sim.LastFeedbackTimer > 0.05 && !tug && !string.IsNullOrEmpty(sim.LastFeedbackDe))
                DrawRibbon(c, sim.LastFeedbackDe, sim.LastFeedbackWarning ? new Color(1f, 0.52f, 0.40f) : new Color(0.62f, 0.90f, 0.70f), 1f);
            else if (guestPlaying && tug && sim.Player2.RoomId != sim.GhostRoomId) DrawRibbon(c, $"Er sitzt in der Falle! Komm zum Raum: {sim.Rooms[sim.GhostRoomId].NameDe}", ManorUi.Gold, 1f);
            else if (tug && (guestPlaying || sim.Player1.RoomId == sim.GhostRoomId)) { } // the advice stands right at the ghost
            else if (outcomeAge < 0.1 || sim.FreeRoam || sim.Outcome == VillaRoundOutcome.Won)
                DrawRibbon(c, sim.GetGoalLineDe(LocalPlayer == 0 ? null : LocalChild), sim.GhostPhase == VillaGhostPhase.Hunting ? new Color(1f, 0.46f, 0.36f) : ManorUi.Gold, 1f);
            if (!card) DrawRoles(c);
            DrawRestartHold(c);
            if (!TapMode) DrawPointer(c);
            else { DrawTapGoal(c); DrawTapDoor(c); DrawTapSymbols(c); }
        }

        if (showHelp) DrawHelp(c);
        else if (showMap) DrawMap(c);
        else if (showAlbum) DrawAlbum(c);
        else if (GiftPage) DrawLetter(c, giftText, "Schön!", gift: true);
        else if (VictoryPageOpen) DrawVictory(c);
        else if (LossPageOpen) DrawLoss(c);

        if (showDebug)
            ManorUi.Text(c, new Vector2(18f, BaseH - 14f),
                $"Nacht {sim.CurrentNight.NightNumber} | {fpsDisplay:F0} fps, schlechtestes Bild {frameMsWorst:F0} ms | Spiellogik {sim.LastStepMs:F2} ms | Bilder {art.LoadedCount}+{art.ExtraCount} | Klänge {audio.LoadedClips}+{audio.LoadedManorClips}",
                18, new Color(0.7f, 1f, 0.8f), outline: true);
    }

    private void DrawPointer(CanvasItem c)
    {
        if (IsScripted || paused || showTitle) return;
        var m = inputLayer.MouseScreenPos;
        bool beam = !inExterior && LocalChild.BeamHeld;
        c.DrawArc(m, beam ? 13f : 10f, 0, 6.2832f, 28, new Color(0.05f, 0.04f, 0.04f, 0.8f), 5f, true);
        c.DrawArc(m, beam ? 13f : 10f, 0, 6.2832f, 28, beam ? new Color(1f, 0.86f, 0.44f) : ManorUi.Cream, 2.5f, true);
        c.DrawCircle(m, 2.6f, ManorUi.Cream);
    }

    // ---------------------------------------------------------------- status and hints

    private void DrawStatus(CanvasItem c)
    {
        // A soft shadow keeps the symbols readable on every painting.
        c.DrawPolygon([new(0, 0), new(BaseW, 0), new(BaseW, 120f), new(0, 120f)],
            [new Color(0.01f, 0.01f, 0.03f, 0.80f), new Color(0.01f, 0.01f, 0.03f, 0.80f), new Color(0.01f, 0.01f, 0.03f, 0f), new Color(0.01f, 0.01f, 0.03f, 0f)]);

        for (int i = 0; i < sim.Settings.MaxFlames; i++)
            ManorUi.Flame(c, new Vector2(38f + i * 38f, 42f), 18f, i < sim.Flames, uiTime);

        float x = 252f;
        if (art.Get("trap_bellnet") is { } trap)
        {
            int total = Math.Max(1, sim.TrapsCarried + sim.Spots.Count(s => s.HasTrap));
            for (int i = 0; i < total; i++, x += 54f)
                c.DrawTextureRect(trap, new Rect2(x - 24f, 14f, 50f, 50f), false, i < sim.TrapsCarried ? Colors.White : new Color(0.55f, 0.60f, 0.80f, 0.45f));
        }
        x += 8f;
        ManorUi.Star(c, new Vector2(x, 39f), 17f, new Color(1f, 0.84f, 0.34f));
        ManorUi.Text(c, new Vector2(x + 25f, 48f), $"{sim.CollectedStars.Count(v => v)}/{sim.Rooms.Length}", 24, ManorUi.Cream, outline: true);

        const string keys = "[Tab] Karte   [B] Album   [H] Hilfe";
        if (!TapMode) // the symbols stand there for whoever taps
            ManorUi.Rich(c, new Vector2(BaseW - 24f - ManorUi.RichWidth(keys, 20), 38f), keys, 20, new Color(0.92f, 0.90f, 0.84f, 0.95f));
        if (netHost is { HasGuest: false })
            ManorUi.Text(c, new Vector2(24f, BaseH - 20f), Web ? "Netzwerkspiel offen, wartet auf das zweite Gerät. Adresse: " + WebLink.Address
                : "Netzwerkspiel offen, wartet auf den zweiten PC. Adresse: " + (ownAddress ??= NetFinder.OwnAddresses().FirstOrDefault() ?? "keine"), 20, ManorUi.Cream, outline: true);
    }

    private void DrawRibbon(CanvasItem c, string text, Color edge, float a)
    {
        const int size = 27;
        var lines = ManorUi.WrapEven(text, size, 860f);
        float w = Math.Max(340f, lines.Max(l => ManorUi.RichWidth(l, size)) + 64f), h = lines.Count * 40f + 20f;
        var r = new Rect2((BaseW - w) * 0.5f, 14f, w, h);
        ManorUi.Board(c, r.GrowIndividual(18f, 3f, 18f, 3f), "sign_dark", Colors.White.Lerp(edge, 0.25f) with { A = a });
        for (int i = 0; i < lines.Count; i++)
            ManorUi.Rich(c, new Vector2(BaseW * 0.5f, r.Position.Y + 10f + (i + 0.5f) * 40f), lines[i], size, ManorUi.Cream, centered: true);
    }

    private void DrawNightCard(CanvasItem c)
    {
        float a = ManorUi.Quantize((float)Math.Min(Math.Clamp(nightCardAge / 0.5, 0, 1), Math.Clamp((5.0 - nightCardAge) / 0.6, 0, 1)));
        var night = sim.CurrentNight;
        ManorUi.DrawGlow(c, new Vector2(BaseW * 0.5f, 210f), 940f, 260f, new Color(0.01f, 0.01f, 0.04f, 0.94f * a));
        ManorUi.DrawGlow(c, new Vector2(BaseW * 0.5f, 210f), 760f, 220f, new Color(0.01f, 0.01f, 0.04f, 0.8f * a));
        ManorUi.Text(c, new Vector2(BaseW * 0.5f, 128f), $"{NightWords[Math.Clamp(night.NightNumber - 1, 0, NightWords.Length - 1)]} Nacht", 34, new Color(0.86f, 0.84f, 0.78f, a), true, ManorUi.Title);
        ManorUi.Text(c, new Vector2(BaseW * 0.5f, 222f), night.GhostNameDe, 104, new Color(ManorUi.Gold.R, ManorUi.Gold.G, ManorUi.Gold.B, a), true, ManorUi.Title, outline: true);
        ManorUi.Text(c, new Vector2(BaseW * 0.5f, 284f), night.HabitHintDe, 28, new Color(0.99f, 0.95f, 0.84f, a), true);
        if (sim.HoldsNeeded > 1)
            ManorUi.Text(c, new Vector2(BaseW * 0.5f, 326f), sim.ForGhost($"Er ist stark: Ihr müsst ihn {(sim.HoldsNeeded == 2 ? "zweimal" : "dreimal")} festhalten."), 25, new Color(0.72f, 0.90f, 1f, a), true);
    }

    private void DrawRestartHold(CanvasItem c)
    {
        if (restartHold < 0.12) return;
        float f = (float)Math.Clamp(restartHold / 1.1, 0, 1);
        var m = new Vector2(BaseW * 0.5f, BaseH * 0.42f);
        ManorUi.Panel(c, new Rect2(m.X - 210f, m.Y - 50f, 420f, 100f), new Color(0.13f, 0.075f, 0.075f, 0.94f), ManorUi.Gold, 18, 3);
        ManorUi.Rich(c, m + new Vector2(0, -16f), "[R] halten: Nacht neu beginnen", 24, ManorUi.Cream, centered: true);
        c.DrawRect(new Rect2(m.X - 170f, m.Y + 18f, 340f, 12f), new Color(0.2f, 0.2f, 0.28f), true);
        c.DrawRect(new Rect2(m.X - 170f, m.Y + 18f, 340f * f, 12f), ManorUi.Gold, true);
    }

    /// <summary>Waves at the edge of the screen show where a sound came from, for children who cannot hear it well.</summary>
    private void DrawSoundDirection(CanvasItem c)
    {
        var snd = sim.LastSound;
        double age = sim.Time - snd.Time;
        if (snd.Kind == VillaSignKind.None || age < 0 || age > 2.6 || sim.FreeRoam || sim.GhostPhase == VillaGhostPhase.TrappedTugOfWar) return;
        float a = (float)Math.Clamp(1.3 * (1.0 - age / 2.6), 0, 1);
        var col = snd.Kind == VillaSignKind.DoorSlam ? new Color(1f, 0.62f, 0.44f, a) : snd.Kind == VillaSignKind.LampBlowout ? new Color(1f, 0.82f, 0.44f, a) : new Color(0.68f, 0.92f, 1f, a);

        bool here = snd.RoomIndex == LocalChild.RoomId;
        double pan = snd.Pan;
        int vertical = sim.LastSoundVertical;
        if (guestPlaying)
        {
            // The game notes the direction as player 1 hears it; work it out again from where player 2 stands.
            var (mx, my) = sim.ToGlobalPos(sim.Player2.RoomId, sim.Player2.X, sim.Player2.Y);
            var (sx, sy) = sim.ToGlobalPos(snd.RoomIndex, sim.GhostRoomId == snd.RoomIndex ? sim.GhostX : sim.Layout.RoomWidth * 0.5, 0);
            pan = Math.Clamp((sx - mx) / 28.0, -1.0, 1.0);
            vertical = sy - my > 3.0 ? 1 : sy - my < -3.0 ? -1 : 0;
        }
        float hx = pan < -0.05 ? -1f : pan > 0.05 ? 1f : 0f;
        float vy = here ? 0f : vertical > 0 ? -1f : vertical < 0 ? 1f : 0f;
        var dir = new Vector2(hx, vy);
        float right = sim.IsSplitScreen ? BaseW * 0.5f : BaseW;
        var m = new Vector2(right * 0.5f + hx * (right * 0.5f - 120f), vy < 0 ? (sim.Player2Active ? 330f : 190f) /* below the cards */ : vy > 0 ? BaseH - (TapMode ? 340f : 230f) /* above the symbols */ : BaseH * 0.48f);
        float ang = dir == Vector2.Zero ? 0f : dir.Angle();
        for (int k = 0; k < 3; k++)
        {
            float r = 26f + k * 17f + (float)age * 12f;
            float half = dir == Vector2.Zero ? (float)Math.PI : 0.85f;
            c.DrawArc(m - dir * 30f, r, ang - half, ang + half, 22, new Color(col.R, col.G, col.B, a * (1f - k * 0.25f)), 6f, true);
        }
        string what = sim.ForGhost(snd.Kind switch { VillaSignKind.DoorSlam => "Eine Tür knallt", VillaSignKind.LampBlowout => "Eine Lampe geht aus", _ => sim.LastSoundMood switch
        {
            GhostMood.Hum => "Er summt", GhostMood.Giggle => "Er kichert", GhostMood.Curious => "Hm?", GhostMood.Startled => "Er quiekt", GhostMood.Whisper => "Er flüstert",
            GhostMood.Tease => "Nä-nä-nä!", GhostMood.Yawn => "Er gähnt", GhostMood.Sneeze => "Hatschi!", GhostMood.Knock => "Es klopft",
            GhostMood.Cackle => "Hihihi!", GhostMood.Sweep => "Ein Besen fegt", GhostMood.Swish => "Ein Besen saust davon", _ => here ? "Ein Rascheln" : "Ein Seufzen"
        } });
        string where = here ? "hier im Raum" : (vy, hx) switch
        {
            ( < 0, < 0) => "oben links", ( < 0, > 0) => "oben rechts", ( < 0, _) => "über euch",
            ( > 0, < 0) => "unten links", ( > 0, > 0) => "unten rechts", ( > 0, _) => "unter euch",
            (_, < 0) => "nebenan links", (_, > 0) => "nebenan rechts", _ => "ganz nah"
        };
        float tw = Math.Max(ManorUi.Width(ManorUi.Body, what, 22), ManorUi.Width(ManorUi.Body, where, 22)) * 0.5f + 12f;
        float tx = Math.Clamp(m.X, tw, right - tw);
        ManorUi.Text(c, new Vector2(tx, m.Y + 96f), what, 22, new Color(1f, 0.97f, 0.90f, a), true, outline: true);
        ManorUi.Text(c, new Vector2(tx, m.Y + 124f), where, 22, col, true, outline: true);
    }

    // ---------------------------------------------------------------- pages

    private static void Shade(CanvasItem c, float a) => c.DrawRect(new Rect2(0, 0, BaseW, BaseH), new Color(0.015f, 0.018f, 0.04f, a), true);

    private void Continue(CanvasItem c, Vector2 mid, string text, string key = "Leertaste")
    {
        // The pages about the night are turned on the hosting PC.
        string s = guestPlaying && !showHelp && !showMap && !showAlbum && !GiftPage ? (Web ? "Das andere Gerät blättert weiter" : "Der andere PC blättert weiter") : TapMode ? text : $"{text}   [{key}]";
        float w = ManorUi.RichWidth(s, 27) + 64f;
        float grow = 2f * (float)Math.Sin(uiTime * 3.4);
        ManorUi.Panel(c, new Rect2(mid.X - w * 0.5f, mid.Y - 32f, w, 64f).Grow(grow), new Color(0.36f, 0.17f, 0.12f), new Color(0.16f, 0.07f, 0.05f), 16, 4);
        ManorUi.Rich(c, mid, s, 27, ManorUi.Cream, centered: true);
    }

    private void DrawTitle(CanvasItem c)
    {
        var m = new Vector2(BaseW * 0.27f, 250f);
        ManorUi.DrawGlow(c, m, 760f, 330f, new Color(0.01f, 0.015f, 0.05f, 0.92f));
        ManorUi.Text(c, m + new Vector2(0, 40f), "Die Spukvilla", 168, ManorUi.Gold, true, ManorUi.Title, outline: true);
        ManorUi.Text(c, m + new Vector2(0, 108f), KnownNights > 5 ? "Sechs Nächte, sechs freche Geister" : "Fünf Nächte, fünf freche Geister", 34, ManorUi.Cream, true, outline: true);

        int night = currentNightNumber;
        string start = saveData.CaughtGhostCount == 0 ? "Los geht's" : saveData.CaughtGhostCount >= sim.Layout.Nights.Length ? "Noch einmal spuken" : $"Weiter mit Nacht {night}";
        Continue(c, new Vector2(m.X, 500f), start);
        ManorUi.Rich(c, new Vector2(m.X, 572f), TapMode ? "Menü und Nächte (hier tippen)" : "[Esc] Menü und Nächte", 22, new Color(0.94f, 0.92f, 0.86f), centered: true);

        // Ghosts that were already caught float over the garden.
        for (int i = 0; i < KnownNights; i++)
        {
            var nd = sim.Layout.Nights[i];
            if (art.Get("ghost_" + nd.GhostKey) is not { } tex) continue;
            if (!saveData.IsNightCompleted(nd.NightNumber)) continue;
            float h = 126f, w = h * tex.GetWidth() / tex.GetHeight();
            var p = new Vector2(m.X + (i - (KnownNights - 1) * 0.5f) * (KnownNights > 5 ? 124f : 136f), 706f + (float)Math.Sin(uiTime * 1.7 + i) * 8f);
            c.DrawTextureRect(tex, new Rect2(p.X - w * 0.5f, p.Y - h * 0.5f, w, h), false, new Color(1f, 1f, 1f, 0.9f));
        }
    }

    private void DrawLetter(CanvasItem c, string text, string button, bool gift)
    {
        Shade(c, 0.55f);
        var lines = text.Replace("\r", "").Split('\n');
        string head = lines[0];
        var body = ManorUi.Wrap(string.Join('\n', lines.Skip(1)).Trim('\n'), 29, 850f);
        float h = Math.Max(480f, 250f + body.Count * 43f + 90f);
        var r = new Rect2(BaseW * 0.5f - 500f, (BaseH - h) * 0.5f - 10f, 1000f, h);
        ManorUi.Paper(c, r);
        ManorUi.Text(c, new Vector2(BaseW * 0.5f, r.Position.Y + 104f), head, 54, new Color(0.46f, 0.12f, 0.10f), true, ManorUi.Title);
        float y = r.Position.Y + 176f;
        foreach (string line in body) { ManorUi.Rich(c, new Vector2(BaseW * 0.5f, y), line, 29, ManorUi.PaperInk, centered: true, dark: true); y += 43f; }
        if (gift && art.Get("gift") is { } g) c.DrawTextureRect(g, new Rect2(r.End.X - 116f, r.Position.Y - 60f, 160f, 160f), false);
        else if (!gift)
        {
            var s = new Vector2(r.End.X - 82f, r.Position.Y + 74f);
            c.DrawCircle(s, 42f, new Color(0.34f, 0.06f, 0.06f));
            c.DrawCircle(s, 37f, new Color(0.66f, 0.14f, 0.12f));
            ManorUi.Star(c, s, 21f, new Color(0.88f, 0.34f, 0.26f));
        }
        Continue(c, new Vector2(BaseW * 0.5f, r.End.Y - 66f), button);
    }

    private void DrawHelp(CanvasItem c)
    {
        Shade(c, 0.72f);
        var r = new Rect2(BaseW * 0.5f - 850f, 70f, 1700f, 930f);
        ManorUi.Paper(c, r);
        ManorUi.Text(c, new Vector2(BaseW * 0.5f, r.Position.Y + 92f), "So fangt ihr einen Geist", 66, new Color(0.46f, 0.12f, 0.10f), true, ManorUi.Title);

        string[] heads = ["1. Suchen", "2. Falle stellen", "3. Erschrecken", "4. Festhalten"];
        string[] texts = TapMode
        ? [
            "Tippe auf das Ohr. Das Thermometer zeigt, wie nah er ist. Das Hörrohr zeigt, in welche Richtung.",
            "Eiskalt? Dann tippe auf die Falle. Er darf nicht gleich daneben sitzen: nimm das Versteck nebenan.",
            "Geh auf die andere Seite und halte den Finger auf ihn. Er flieht vor dir, mitten in die Falle.",
            "Halte den Finger auf ihm, bis der Kreis voll ist."
        ]
        : [
            "Halte [Rechtsklick]. Das Thermometer zeigt, wie nah er ist. Das Hörrohr zeigt, in welche Richtung.",
            "Eiskalt? Dann stell die Falle mit [T] an ein Versteck daneben, nicht auf ihn drauf.",
            "Geh auf die andere Seite und leuchte mit [Linksklick]. Er flieht vor dir, mitten in die Falle.",
            "Halte [Linksklick] auf ihn. Zieht er nach rechts, halte [A]. Zieht er nach links, halte [D]."
        ];
        float cw = 380f, gap = 24f, x0 = r.Position.X + (r.Size.X - 4 * cw - 3 * gap) * 0.5f;
        for (int i = 0; i < 4; i++)
        {
            var b = new Rect2(x0 + i * (cw + gap), r.Position.Y + 128f, cw, 500f);
            ManorUi.Panel(c, b, new Color(0.98f, 0.94f, 0.82f), new Color(0.50f, 0.34f, 0.18f), 12, 3);
            var pic = new Rect2(b.Position + new Vector2(14f, 14f), new Vector2(cw - 28f, 236f));
            DrawHelpPicture(c, pic, i);
            ManorUi.Text(c, new Vector2(b.GetCenter().X, pic.End.Y + 48f), heads[i], 38, new Color(0.46f, 0.12f, 0.10f), true, ManorUi.Title);
            var lines = ManorUi.Wrap(texts[i], 22, cw - 40f);
            for (int k = 0; k < lines.Count; k++)
                ManorUi.Rich(c, new Vector2(b.Position.X + 20f, pic.End.Y + 80f + k * 35f), lines[k], 22, ManorUi.PaperInk, dark: true);
        }

        float ky = r.Position.Y + 672f;
        if (TapMode)
            ManorUi.Rich(c, new Vector2(BaseW * 0.5f, ky), "Tippe, wohin du willst, auch auf Lampen und Sterne. Tür oder Treppe: zweimal antippen.     Finger halten: die Laterne leuchtet.", 22, ManorUi.PaperInk, true, true);
        else
            ManorUi.Rich(c, new Vector2(BaseW * 0.5f, ky), "[A] [D] laufen     [W] [S] Treppen     [E] Türen und Lampen     [Q] Partner wartet oder folgt", 22, ManorUi.PaperInk, true, true);
        if (!TapMode)
            ManorUi.Rich(c, new Vector2(BaseW * 0.5f, ky + 50f), LocalPlayer != 0 ? "Im Netzwerk spielen beide mit denselben Tasten und der Maus."
            : "Zu zweit (Tüftlerkind):  [←] [→] laufen     [↑] [↓] Treppen     [Enter] benutzen     [N] Falle     [Strg] rechts: horchen", 22, new Color(0.10f, 0.32f, 0.32f), true, true);
        ManorUi.Rich(c, new Vector2(BaseW * 0.5f, ky + 100f), "Ist der Geist wütend, stellt euch unter eine brennende Lampe. Dort kann er euch nichts tun.", 22, ManorUi.PaperInk, true, true);
        ManorUi.Rich(c, new Vector2(BaseW * 0.5f, ky + 140f), "Zu zweit: Das Laternenkind leuchtet und misst. Das Tüftlerkind horcht und stellt die Falle.", 22, new Color(0.10f, 0.32f, 0.32f), true, true);
        Continue(c, new Vector2(BaseW * 0.5f, r.End.Y - 58f), "Alles klar");
    }

    private void DrawHelpPicture(CanvasItem c, Rect2 r, int step)
    {
        if (art.Get("bg_gallery") is { } bg)
            c.DrawTextureRectRegion(bg, r, new Rect2(330f, 330f, 620f, 416f), new Color(0.52f, 0.54f, 0.70f));
        float floor = r.End.Y - 26f;
        void Hero(string key, float x, float h, bool flip) { if (art.Get(key) is { } t) ManorUi.DrawStanding(c, t, new Vector2(r.Position.X + x, floor), h, 0.5f, flip, Colors.White); }
        void Ghost(float x, float y, float h, float a)
        {
            if (art.Get("ghost_dustwick") is not { } t) return;
            float w = h * t.GetWidth() / t.GetHeight();
            ManorUi.DrawGlow(c, new Vector2(r.Position.X + x, r.Position.Y + y), h * 0.9f, new Color(0.50f, 0.82f, 1f, 0.45f * a));
            c.DrawTextureRect(t, new Rect2(r.Position.X + x - w * 0.5f, r.Position.Y + y - h * 0.5f, w, h), false, new Color(1, 1, 1, a));
        }
        void Trap(float x, bool flat, float s)
        {
            if (art.Get("trap_bellnet") is not { } t) return;
            c.DrawSetTransform(new Vector2(r.Position.X + x, flat ? floor - 4f : r.Position.Y + 104f), 0f, new Vector2(1f, flat ? 0.34f : 1f));
            c.DrawTextureRect(t, new Rect2(-s, -s, s * 2f, s * 2f), false);
            c.DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
        }
        var o = r.Position;
        switch (step)
        {
            case 0:
                Hero("hero_lighter_idle", 90f, 140f, false); Hero("hero_tinkerer_idle", 200f, 140f, false);
                Ghost(300f, 150f, 84f, 0.30f);
                ManorUi.Panel(c, new Rect2(o.X + 30f, o.Y + 14f, 118f, 44f), new Color(0.13f, 0.075f, 0.075f, 0.92f), ManorUi.Cold, 12, 3);
                ManorUi.Text(c, new Vector2(o.X + 89f, o.Y + 44f), "Eiskalt!", 22, ManorUi.Cold, true);
                ManorUi.Panel(c, new Rect2(o.X + 168f, o.Y + 14f, 70f, 44f), new Color(0.13f, 0.075f, 0.075f, 0.92f), ManorUi.Gold, 12, 3);
                ManorUi.Arrow(c, new Vector2(o.X + 203f, o.Y + 36f), Vector2.Right, 15f, ManorUi.Gold);
                break;
            case 1:
                Ghost(268f, 140f, 84f, 0.30f); Trap(110f, true, 74f); Hero("hero_lighter_idle", 118f, 140f, false);
                break;
            case 2:
                Trap(70f, true, 66f); Ghost(150f, 118f, 96f, 1f);
                ManorUi.DrawCone(c, new Vector2(o.X + 262f, floor - 74f), 2.95f, 210f, 0.28f, new Color(1f, 0.86f, 0.50f, 0.75f));
                Hero("hero_lighter_idle", 300f, 140f, true);
                ManorUi.Arrow(c, new Vector2(o.X + 82f, o.Y + 100f), Vector2.Left, 18f, ManorUi.Gold);
                break;
            default:
                Ghost(92f, 104f, 100f, 1f); Trap(92f, false, 82f);
                c.DrawLine(new Vector2(o.X + 262f, floor - 74f), new Vector2(o.X + 112f, o.Y + 108f), new Color(1f, 0.72f, 0.26f), 8f, true);
                c.DrawLine(new Vector2(o.X + 262f, floor - 74f), new Vector2(o.X + 112f, o.Y + 108f), new Color(1f, 0.98f, 0.84f), 3.5f, true);
                Hero("hero_lighter_idle", 300f, 140f, true);
                break;
        }
        c.DrawRect(r, new Color(0.30f, 0.19f, 0.10f), false, 4f);
    }

    private const float PlanCellW = 320f, PlanCellH = 172f, PlanGapY = 34f;

    /// <summary>Where a room stands on the house plan.</summary>
    private static Rect2 PlanCell(ManorRoomDef r) =>
        new(BaseW * 0.5f - 640f + 170f + r.MapX * (PlanCellW + 44f), 40f + 104f + (3 - r.MapY) * (PlanCellH + PlanGapY), PlanCellW, PlanCellH);

    private void DrawMap(CanvasItem c)
    {
        Shade(c, 0.62f);
        var paper = new Rect2(BaseW * 0.5f - 640f, 40f, 1280f, 1000f);
        ManorUi.Paper(c, paper);
        ManorUi.Text(c, new Vector2(paper.GetCenter().X, paper.Position.Y + 76f), "Plan der Villa", 58, new Color(0.46f, 0.12f, 0.10f), true, ManorUi.Title);

        const float cw = PlanCellW, ch = PlanCellH, gy = PlanGapY;
        float oy = paper.Position.Y + 104f;
        Rect2 Cell(ManorRoomDef r) => PlanCell(r);
        string[] floors = ["Dach", "Oben", "Unten", "Keller"];
        for (int i = 0; i < 4; i++)
            ManorUi.Text(c, new Vector2(paper.Position.X + 92f, oy + i * (ch + gy) + ch * 0.5f + 9f), floors[i], 30, new Color(0.42f, 0.29f, 0.17f), true, ManorUi.Title);

        foreach (var l in sim.Links)
        {
            if (l.Kind is "SecretPassage" or "Trapdoor" && !l.IsOpen) continue;
            if (!sim.IsRoomOpenThisNight(l.RoomA) || !sim.IsRoomOpenThisNight(l.RoomB)) continue;
            if (!sim.VisitedRooms[l.RoomA] && !sim.VisitedRooms[l.RoomB]) continue;
            var ca = Cell(sim.Rooms[l.RoomA]); var cb = Cell(sim.Rooms[l.RoomB]);
            var col = l.Kind switch { "SecretPassage" => new Color(0.16f, 0.50f, 0.30f), "Dumbwaiter" or "Trapdoor" => new Color(0.22f, 0.42f, 0.60f), _ => new Color(0.42f, 0.26f, 0.14f) };
            // Doors join the sides of two rooms, stairs join floor and ceiling at the place where they really are.
            float ax = ca.Position.X + (float)(l.XA / sim.Layout.RoomWidth) * cw, bx = cb.Position.X + (float)(l.XB / sim.Layout.RoomWidth) * cw;
            int dy = sim.Rooms[l.RoomA].MapY - sim.Rooms[l.RoomB].MapY;
            Vector2 a = new(ax, dy == 0 ? ca.GetCenter().Y : dy > 0 ? ca.End.Y : ca.Position.Y), b = new(bx, dy == 0 ? cb.GetCenter().Y : dy > 0 ? cb.Position.Y : cb.End.Y);
            c.DrawLine(a, b, col, l.Kind is "SideDoor" or "Stairs" or "BackDoor" or "BelfryGate" ? 9f : 6f, true);
        }

        foreach (var r in sim.Rooms)
        {
            var b = Cell(r);
            bool open = sim.IsRoomOpenThisNight(r.Id), seen = open && sim.VisitedRooms[r.Id];
            var tex = art.Get(r.ArtKey);
            if (seen && tex != null)
            {
                bool lit = sim.Lamps.Any(l => l.RoomId == r.Id && l.Lit);
                c.DrawTextureRect(tex, b, false, lit ? new Color(1.15f, 1.08f, 0.96f) : new Color(0.62f, 0.66f, 0.82f));
            }
            else c.DrawRect(b, open ? new Color(0.40f, 0.33f, 0.25f) : new Color(0.66f, 0.58f, 0.45f), true);
            c.DrawRect(b, new Color(0.24f, 0.15f, 0.08f), false, 5f);

            if (!open) { ManorUi.Lock(c, b.GetCenter() + new Vector2(0, -14f), 20f); ManorUi.Text(c, b.GetCenter() + new Vector2(0, 48f), "Heute zu", 22, new Color(0.30f, 0.21f, 0.13f), true); continue; }
            if (!seen) { ManorUi.Text(c, b.GetCenter() + new Vector2(0, 26f), "?", 76, new Color(0.80f, 0.70f, 0.52f), true, ManorUi.Title); continue; }

            c.DrawRect(new Rect2(b.Position + new Vector2(3f, 3f), new Vector2(cw - 6f, 36f)), new Color(0.05f, 0.04f, 0.06f, 0.72f), true);
            ManorUi.Text(c, b.Position + new Vector2(12f, 29f), r.NameDe, 22, ManorUi.Cream);
            if (sim.CollectedStars[r.Id]) ManorUi.Star(c, new Vector2(b.End.X - 24f, b.Position.Y + 21f), 13f, new Color(1f, 0.84f, 0.34f));
            float X(double x) => b.Position.X + 16f + (float)(x / sim.Layout.RoomWidth) * (cw - 32f);
            foreach (var s in sim.Spots)
                if (s.RoomId == r.Id && s.HasTrap && art.Get("trap_bellnet") is { } trap) c.DrawTextureRect(trap, new Rect2(X(s.X) - 22f, b.End.Y - 52f, 44f, 44f), false);
        }
        foreach (var (h, n, col) in new[] { (sim.Player2, "2", new Color(0.34f, 0.66f, 0.62f)), (sim.Player1, "1", new Color(0.94f, 0.66f, 0.24f)) })
        {
            var b = Cell(sim.Rooms[h.RoomId]);
            var p = new Vector2(b.Position.X + 16f + (float)(h.X / sim.Layout.RoomWidth) * (cw - 32f), b.End.Y - 80f + (float)Math.Abs(Math.Sin(uiTime * 3.0)) * -7f);
            c.DrawColoredPolygon([p + new Vector2(-10f, 12f), p + new Vector2(10f, 12f), p + new Vector2(0, 30f)], new Color(0.10f, 0.07f, 0.05f));
            c.DrawCircle(p, 19f, new Color(0.10f, 0.07f, 0.05f));
            c.DrawCircle(p, 15.5f, col);
            ManorUi.Text(c, p + new Vector2(0, 8f), n, 22, new Color(0.10f, 0.07f, 0.05f), true);
        }
        ManorUi.Rich(c, new Vector2(paper.GetCenter().X, paper.End.Y - 44f), sim.ForGhost("Den Geist zeigt der Plan nicht.") + (TapMode ? "   Tippe auf einen Raum, um hinzugehen." : "   [Tab] schließen"), 23, ManorUi.PaperInk, true, true);
    }

    private void DrawAlbum(CanvasItem c)
    {
        Shade(c, 0.70f);
        var book = new Rect2(BaseW * 0.5f - 830f, 60f, 1660f, 950f);
        ManorUi.Paper(c, book);
        int caught = saveData.CaughtGhostCount;
        ManorUi.Text(c, new Vector2(BaseW * 0.5f, book.Position.Y + 92f), caught >= sim.Layout.Nights.Length ? "Geister-Album: alle gefangen!" : "Geister-Album", 68, new Color(0.46f, 0.12f, 0.10f), true, ManorUi.Title);
        int cards = KnownNights;
        float w = cards > 5 ? 252f : 296f, gap = cards > 5 ? 15f : 20f;
        const float h = 520f;
        float x0 = BaseW * 0.5f - (cards * w + (cards - 1) * gap) * 0.5f;
        for (int i = 0; i < cards; i++)
        {
            var nd = sim.Layout.Nights[i];
            bool got = saveData.IsNightCompleted(nd.NightNumber);
            var r = new Rect2(x0 + i * (w + gap), book.Position.Y + 142f, w, h);
            c.DrawRect(new Rect2(r.Position + new Vector2(5f, 7f), r.Size), new Color(0, 0, 0, 0.25f), true);
            c.DrawRect(r, new Color(0.99f, 0.97f, 0.91f), true);
            var pic = new Rect2(r.Position + new Vector2(16f, 16f), new Vector2(w - 32f, 246f));
            c.DrawRect(pic, got ? new Color(0.17f, 0.22f, 0.36f) : new Color(0.44f, 0.42f, 0.42f), true);
            if (got) ManorUi.DrawGlow(c, pic.GetCenter(), 122f, new Color(0.50f, 0.78f, 1f, 0.55f));
            if (art.Get("ghost_" + nd.GhostKey) is { } tex)
            {
                float gh = Math.Min(206f, 206f * (w - 40f) / 206f * tex.GetHeight() / tex.GetWidth()), gw = gh * tex.GetWidth() / tex.GetHeight();
                var g = pic.GetCenter() + new Vector2(0, got ? (float)Math.Sin(uiTime * 1.8 + i) * 6f : 0f);
                c.DrawTextureRect(tex, new Rect2(g.X - gw * 0.5f, g.Y - gh * 0.5f, gw, gh), false, got ? Colors.White : new Color(0.16f, 0.15f, 0.17f));
            }
            ManorUi.Text(c, new Vector2(r.GetCenter().X, pic.End.Y + 48f), got ? nd.GhostNameDe : "Noch frei", 40, got ? new Color(0.20f, 0.26f, 0.46f) : new Color(0.46f, 0.42f, 0.38f), true, ManorUi.Title);
            ManorUi.Text(c, new Vector2(r.GetCenter().X, pic.End.Y + 80f), $"Nacht {nd.NightNumber}", 20, new Color(0.50f, 0.40f, 0.30f), true);
            var lines = ManorUi.Wrap(got ? nd.AlbumQuoteDe : "Wer spukt hier wohl?", 21, w - 40f);
            for (int k = 0; k < lines.Count; k++) ManorUi.Text(c, new Vector2(r.Position.X + 20f, pic.End.Y + 118f + k * 31f), lines[k], 21, ManorUi.PaperInk);
        }
        int stars = sim.CollectedStars.Count(v => v);
        float sy = book.Position.Y + 724f;
        for (int i = 0; i < sim.Rooms.Length; i++)
            ManorUi.Star(c, new Vector2(BaseW * 0.5f + (i - 4) * 56f, sy), 22f, sim.CollectedStars[i] ? new Color(1f, 0.80f, 0.28f) : new Color(0.78f, 0.70f, 0.56f));
        ManorUi.Text(c, new Vector2(BaseW * 0.5f, sy + 58f), sim.FunnyHatUnlocked ? "Alle Sterne gefunden! Dafür gibt es die lustigen Hüte." : $"{stars} von {sim.Rooms.Length} Sternen. In jedem Raum schwebt einer. Für alle gibt es eine Überraschung.", 24, ManorUi.PaperInk, true);
        Continue(c, new Vector2(BaseW * 0.5f, book.End.Y - 60f), "Zuklappen", "B");
    }

    private void DrawVictory(CanvasItem c)
    {
        float pop = (float)Math.Clamp((outcomeAge - 2.8) / 0.35, 0, 1);
        Shade(c, 0.60f * pop);
        pop = 1f - (1f - pop) * (1f - pop);
        bool finale = currentNightNumber >= sim.Layout.Nights.Length;
        bool surprise = currentNightNumber == 5 && !finale;
        var page = new Rect2(BaseW * 0.5f - 520f, BaseH * 0.5f - 290f + (1f - pop) * 500f, 1040f, 580f);
        ManorUi.Paper(c, page);
        ManorUi.Text(c, new Vector2(BaseW * 0.5f, page.Position.Y + 96f), finale ? "Alle Geister gefangen!" : surprise ? "Fünf Geister gefangen!" : "Gefangen!", 68, new Color(0.46f, 0.12f, 0.10f), true, ManorUi.Title);
        var pic = new Rect2(page.Position + new Vector2(60f, 140f), new Vector2(290f, 300f));
        c.DrawRect(pic.Grow(12f), new Color(0.99f, 0.97f, 0.91f), true);
        c.DrawRect(pic, new Color(0.17f, 0.22f, 0.36f), true);
        ManorUi.DrawGlow(c, pic.GetCenter(), 145f, new Color(0.50f, 0.78f, 1f, 0.6f));
        if (art.Get("ghost_" + sim.CurrentNight.GhostKey) is { } tex)
        {
            float gh = Math.Min(250f, 270f * tex.GetHeight() / tex.GetWidth()), gw = gh * tex.GetWidth() / tex.GetHeight();
            c.DrawTextureRect(tex, new Rect2(pic.GetCenter().X - gw * 0.5f, pic.GetCenter().Y - gh * 0.5f + (float)Math.Sin(uiTime * 2.0) * 7f, gw, gh), false);
        }
        float x = page.Position.X + 402f, y = page.Position.Y + 188f;
        ManorUi.Text(c, new Vector2(x, y), sim.CurrentNight.GhostNameDe, 58, new Color(0.20f, 0.26f, 0.46f), font: ManorUi.Title);
        y += 50f;
        foreach (string line in ManorUi.WrapEven(sim.CurrentNight.AlbumQuoteDe, 25, 570f)) { ManorUi.Text(c, new Vector2(x, y), line, 25, ManorUi.PaperInk); y += 37f; }
        y += 18f;
        int sec = (int)Math.Round(sim.Time);
        ManorUi.Text(c, new Vector2(x, y), sec < 60 ? $"In {sec} Sekunden" : $"In {sec / 60}:{sec % 60:D2} Minuten", 24, new Color(0.50f, 0.36f, 0.16f)); y += 40f;
        string tree = finale ? "Jetzt feiern alle zusammen unter dem Baum." : surprise ? "Aber horcht mal: Wer fegt denn da noch?" : "Am Weihnachtsbaum leuchten zwei Lichter mehr.";
        ManorUi.Text(c, new Vector2(x, y), tree, 24, new Color(0.16f, 0.42f, 0.24f));
        Continue(c, new Vector2(BaseW * 0.5f, page.End.Y - 66f), finale ? "Zum Fest" : $"Weiter zu Nacht {currentNightNumber + 1}");
    }

    private void DrawLoss(CanvasItem c)
    {
        Shade(c, 0.66f);
        var r = new Rect2(BaseW * 0.5f - 590f, BaseH * 0.5f - 210f, 1180f, 420f);
        ManorUi.Paper(c, r);
        ManorUi.Text(c, new Vector2(BaseW * 0.5f, r.Position.Y + 98f), "Fast geschafft!", 68, new Color(0.46f, 0.12f, 0.10f), true, ManorUi.Title);
        ManorUi.Text(c, new Vector2(BaseW * 0.5f, r.Position.Y + 172f), sim.ForGhost("Alle Flammen sind aus, der Geist kichert irgendwo."), 27, ManorUi.PaperInk, true);
        ManorUi.Text(c, new Vector2(BaseW * 0.5f, r.Position.Y + 216f), sim.ForGhost("Tipp: Stell die Falle neben sein Versteck. Dann leuchte von der anderen Seite."), 24, ManorUi.PaperInk, true);
        Continue(c, new Vector2(BaseW * 0.5f, r.End.Y - 76f), "Noch einmal");
    }
}
