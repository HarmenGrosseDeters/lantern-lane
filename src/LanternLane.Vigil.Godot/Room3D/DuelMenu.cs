using Godot;
using LanternLane.Vigil.Core.Duel;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>The pause: go on, begin again, choose a room, change the keys, the picture. Works with the mouse or with arrows and Enter.</summary>
public sealed partial class DuelMenu : Control
{
    public DuelProfile Profile = null!;
    public Action? Resume, Restart, Changed;
    /// <summary>To the gate of the villa, from where one walks in.</summary>
    public Action? ToVilla;
    /// <summary>A number in the list of rooms, its length for the verger, one more for the verger with lessons.</summary>
    public Action<int>? Choose;

    private enum Page { Main, Rooms, Keys }
    private Page page;
    private int row;
    private DuelAction? asks;
    private string? wants;
    private string says = "";
    private double clock;
    private Font font = null!;
    private readonly List<(string Text, string Value, Action Do)> rows = new();

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        font = ThemeDB.FallbackFont;
        Visible = false;
    }

    public void Open()
    {
        Visible = true;
        Turn(Page.Main);
    }

    private void Turn(Page to, int at = 0)
    {
        (page, row, asks, wants, says) = (to, at, null, null, "");
        rows.Clear();
        switch (page)
        {
            case Page.Main:
                rows.Add(("Weiter", "", () => Resume!()));
                rows.Add(("Diesen Raum neu beginnen", "", () => Restart!()));
                rows.Add(("Raum wählen", "", () => Turn(Page.Rooms, Math.Min(Profile.Room, DuelRooms.All.Count))));
                rows.Add(("Tasten ändern", "", () => Turn(Page.Keys)));
                rows.Add(("Grafik", Picture.Name(Picture.Level) + (Profile.Picture == null ? ", vom Spiel vorgeschlagen" : ""), () => { Profile.Picture = Picture.Level.Next(); Changed!(); Turn(Page.Main, 4); }));
                rows.Add(("Vollbild", FullScreen ? "an" : "aus", () => { SwitchFullScreen(); Turn(Page.Main, 5); }));
                rows.Add(("Blitze", Profile.SoftFlashes ? "schwach" : "normal", () => { Profile.SoftFlashes = !Profile.SoftFlashes; Changed!(); Turn(Page.Main, 6); }));
                rows.Add(("Spiel beenden", "", () => GetTree().Quit()));
                break;
            case Page.Rooms:
                for (int i = 0; i < DuelRooms.All.Count; i++)
                {
                    int k = i;
                    rows.Add(($"{i + 1}  {DuelRooms.All[i].Name}", i < Profile.Farthest ? "geschafft" : "", () => Choose!(k)));
                }
                rows.Add(($"{DuelRooms.All.Count + 1}  Der Küster", "", () => Choose!(DuelRooms.All.Count)));
                rows.Add(($"{DuelRooms.All.Count + 1}  Der Küster, mit Erklärungen im Kampf", "", () => Choose!(DuelRooms.All.Count + 1)));
                rows.Add(($"{DuelRooms.All.Count + 2}  Die Gruft — Die Glöcknerin", "", () => Choose!(DuelRooms.All.Count + 2)));
                rows.Add(($"{DuelRooms.All.Count + 3}  Der Heizkeller — eine Wand zum Zerschneiden", "", () => Choose!(DuelRooms.All.Count + 3)));
                rows.Add(("Die Villa Venn, vom Tor an", "", () => ToVilla!()));
                rows.Add(("Zurück", "", () => Turn(Page.Main, 2)));
                break;
            default:
                foreach (var (a, name, _) in DuelKeys.Defaults) rows.Add((name, Name(Profile.Keys[a]), () => { asks = a; wants = null; says = ""; }));
                rows.Add(("Salz und Laterne", Profile.Keys.Hold ? "an, solange die Taste unten ist" : "einmal drücken: an, noch einmal: aus", () => { Profile.Keys.Hold = !Profile.Keys.Hold; Changed!(); Turn(Page.Keys, row); }));
                rows.Add(("Alle auf Anfang setzen", "", () => { Profile.Keys.Reset(); Changed!(); Turn(Page.Keys, row); says = "Alle Tasten sind wie am Anfang."; }));
                rows.Add(("Zurück", "", () => Turn(Page.Main, 3)));
                break;
        }
    }

    public static bool FullScreen => DisplayServer.WindowGetMode() is DisplayServer.WindowMode.Fullscreen or DisplayServer.WindowMode.ExclusiveFullscreen;
    public static void SwitchFullScreen() => DisplayServer.WindowSetMode(FullScreen ? DisplayServer.WindowMode.Windowed : DisplayServer.WindowMode.Fullscreen);

    /// <summary>The name under which a press is stored, or null for anything else than a press.</summary>
    public static string? Pressed(InputEvent e) => e switch
    {
        InputEventMouseButton { Pressed: true } m => "Mouse:" + m.ButtonIndex,
        InputEventKey { Pressed: true, Echo: false } k => k.PhysicalKeycode.ToString(),
        _ => null
    };

    public static bool Held(string key) => key.StartsWith("Mouse:", StringComparison.Ordinal)
        ? Enum.TryParse<MouseButton>(key[6..], out var m) && Input.IsMouseButtonPressed(m)
        : Enum.TryParse<Key>(key, out var k) && Input.IsPhysicalKeyPressed(k);

    /// <summary>What is printed on the key, in German, also on a keyboard where Y and Z have changed places.</summary>
    public static string Name(string key)
    {
        switch (key)
        {
            case "Mouse:Left": return "Linke Maustaste";
            case "Mouse:Right": return "Rechte Maustaste";
            case "Mouse:Middle": return "Mittlere Maustaste";
            case "Mouse:Xbutton1": return "Vierte Maustaste";
            case "Mouse:Xbutton2": return "Fünfte Maustaste";
            case "Space": return "Leertaste";
            case "Shift": return "Umschalt";
            case "Ctrl": return "Strg";
            case "Capslock": return "Feststelltaste";
            case "Enter": return "Eingabe";
            case "Backspace": return "Rücktaste";
            case "Delete": return "Entf";
            case "Insert": return "Einfg";
            case "Home": return "Pos1";
            case "End": return "Ende";
            case "Pageup": return "Bild hoch";
            case "Pagedown": return "Bild runter";
            case "Up": return "Pfeil hoch";
            case "Down": return "Pfeil runter";
            case "Left": return "Pfeil links";
            case "Right": return "Pfeil rechts";
        }
        if (!Enum.TryParse<Key>(key, out var k)) return key;
        var printed = DisplayServer.GetName() == "headless" ? k : DisplayServer.KeyboardGetLabelFromPhysical(k);
        string s = OS.GetKeycodeString(printed == Key.None ? k : printed);
        return s.StartsWith("Kp ", StringComparison.Ordinal) ? "Ziffernblock " + s[3..] : s;
    }

    public void Handle(InputEvent e)
    {
        if (asks is { } action) { Take(action, e); return; }
        if (e is InputEventMouseMotion { Relative: var by } && by != Vector2.Zero && RowAt(GetLocalMousePosition()) is { } over) row = over;
        if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } && RowAt(GetLocalMousePosition()) is { } hit) { row = hit; rows[hit].Do(); return; }
        if (e is not InputEventKey { Pressed: true } k) return;
        switch (k.PhysicalKeycode)
        {
            case Key.Up: row = (row + rows.Count - 1) % rows.Count; break;
            case Key.Down: row = (row + 1) % rows.Count; break;
            case Key.Enter or Key.KpEnter when !k.Echo: rows[row].Do(); break;
            case Key.Escape when !k.Echo:
                if (page == Page.Main) Resume!(); else rows[^1].Do();
                break;
        }
    }

    private void Take(DuelAction action, InputEvent e)
    {
        if (Pressed(e) is not { } key) return;
        if (key == "Escape") { Turn(Page.Keys, row); return; }
        if (!DuelKeys.CanUse(key)) { (wants, says) = (null, "Diese Taste geht nicht. Nimm eine andere, oder Esc zum Abbrechen."); return; }
        if (Profile.Keys.TakenBy(key, action) is { } other && wants != key)
        {
            wants = key;
            says = $"{Name(key)} ist schon vergeben an: {DuelKeys.Defaults.First(d => d.Action == other).Name}. Noch einmal drücken tauscht die beiden.";
            return;
        }
        Profile.Keys.Set(action, key, swap: true);
        Changed!();
        Turn(Page.Keys, row);
    }

    private const float High = 38;
    private float Top => page == Page.Main ? 200 : 128;

    private int? RowAt(Vector2 p)
    {
        int i = (int)Math.Floor((p.Y - Top) / High);
        return i >= 0 && i < rows.Count && Math.Abs(p.X - Size.X / 2) < 400 ? i : null;
    }

    public override void _Process(double delta)
    {
        Size = GetViewportRect().Size;
        clock += delta;
        if (Visible) QueueRedraw();
    }

    public override void _Draw()
    {
        Color pale = new(0.90f, 0.90f, 0.96f), gold = new(1f, 0.80f, 0.42f);
        DrawRect(new Rect2(Vector2.Zero, Size), new Color(0, 0, 0.02f, 0.74f));
        Text(page switch { Page.Main => "Pause", Page.Rooms => "Raum wählen", _ => "Tasten ändern" }, new Vector2(Size.X / 2, Top - 36), 32, pale, 0.5f);
        for (int i = 0; i < rows.Count; i++)
        {
            float y = Top + i * High;
            bool here = i == row;
            if (here) DrawRect(new Rect2(Size.X / 2 - 400, y + 1, 800, High - 2), new Color(gold.R, gold.G, gold.B, 0.16f));
            bool two = page != Page.Main || rows[i].Value != "";
            Text(rows[i].Text, new Vector2(two ? Size.X / 2 - 380 : Size.X / 2, y + 26), 19, here ? gold : pale, two ? 0 : 0.5f);
            string value = here && asks != null ? "Drück eine Taste" : rows[i].Value;
            var c = here && asks != null ? new Color(gold.R, gold.G, gold.B, 0.6f + 0.4f * MathF.Sin((float)clock * 7)) : gold;
            if (value != "") Text(value, new Vector2(Size.X / 2 + 380, y + 26), 19, c, 1);
        }
        string foot = says != "" ? says : page == Page.Keys ? "Auswählen, dann die neue Taste oder Maustaste drücken. Esc bricht ab." : "";
        Text(foot, new Vector2(Size.X / 2, Top + rows.Count * High + 34), 17, says != "" ? gold : new Color(0.75f, 0.76f, 0.82f), 0.5f);
    }

    private void Text(string s, Vector2 at, int size, Color c, float along)
    {
        at.X -= font.GetStringSize(s, HorizontalAlignment.Left, -1, size).X * along;
        DrawString(font, at + new Vector2(1.5f, 1.5f), s, HorizontalAlignment.Left, -1, size, new Color(0, 0, 0, 0.8f * c.A));
        DrawString(font, at, s, HorizontalAlignment.Left, -1, size, c);
    }
}
