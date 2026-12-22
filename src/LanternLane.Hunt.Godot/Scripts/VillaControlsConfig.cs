using System.Text.Json;
using Godot;

namespace LanternLane.Hunt.Godot;

public sealed class VillaControlsJson
{
    public string Left { get; set; } = "A";
    public string Right { get; set; } = "D";
    public string Jump { get; set; } = "Space";
    public string DropDown { get; set; } = "S";
    public string Use { get; set; } = "E";
    public string PartnerToggle { get; set; } = "Q";
    public string P2Left { get; set; } = "Left";
    public string P2Right { get; set; } = "Right";
    public string P2Jump { get; set; } = "Up";
    public string P2DropDown { get; set; } = "Down";
    public string P2Hook { get; set; } = "Enter";
    public string P2Use { get; set; } = "RightShift";
    public string Fullscreen { get; set; } = "F11";
    public string Pause { get; set; } = "Escape";
    public string Restart { get; set; } = "R";
}

public sealed class VillaControlsConfig
{
    public Key Left { get; init; } = Key.A;
    public Key Right { get; init; } = Key.D;
    public Key Jump { get; init; } = Key.Space;
    public Key DropDown { get; init; } = Key.S;
    public Key Use { get; init; } = Key.E;
    public Key PartnerToggle { get; init; } = Key.Q;
    public Key P2Left { get; init; } = Key.Left;
    public Key P2Right { get; init; } = Key.Right;
    public Key P2Jump { get; init; } = Key.Up;
    public Key P2DropDown { get; init; } = Key.Down;
    public Key P2Hook { get; init; } = Key.Enter;
    public Key P2Use { get; init; } = Key.Shift;
    public bool P2UseRequiresRightShift { get; init; } = true;
    public Key Fullscreen { get; init; } = Key.F11;
    public Key Pause { get; init; } = Key.Escape;
    public Key Restart { get; init; } = Key.R;
    public string SourcePath { get; init; } = "defaults";

    public static VillaControlsConfig Load()
    {
        var raw = new VillaControlsJson();
        string source = "defaults";

        string exeDir = System.IO.Path.GetDirectoryName(OS.GetExecutablePath()) ?? "";
        string nextToExe = System.IO.Path.Combine(exeDir, "villa_controls.json");
        string nextToExeData = System.IO.Path.Combine(exeDir, "Data", "villa_controls.json");

        string? json = null;
        if (System.IO.File.Exists(nextToExe))
        {
            json = System.IO.File.ReadAllText(nextToExe);
            source = nextToExe;
        }
        else if (System.IO.File.Exists(nextToExeData))
        {
            json = System.IO.File.ReadAllText(nextToExeData);
            source = nextToExeData;
        }
        else if (global::Godot.FileAccess.FileExists("res://Data/villa_controls.json"))
        {
            using var f = global::Godot.FileAccess.Open("res://Data/villa_controls.json", global::Godot.FileAccess.ModeFlags.Read);
            if (f != null) { json = f.GetAsText(); source = "res://Data/villa_controls.json"; }
        }

        if (!string.IsNullOrWhiteSpace(json))
        {
            try
            {
                var parsed = JsonSerializer.Deserialize<VillaControlsJson>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                if (parsed != null) raw = parsed;
            }
            catch (Exception ex)
            {
                GD.PushWarning($"villa_controls.json parse failed ({source}): {ex.Message}");
            }
        }

        bool p2RightShift = string.Equals(raw.P2Use?.Trim(), "RightShift", StringComparison.OrdinalIgnoreCase);

        return new VillaControlsConfig
        {
            Left = ParseKey(raw.Left, Key.A),
            Right = ParseKey(raw.Right, Key.D),
            Jump = ParseKey(raw.Jump, Key.Space),
            DropDown = ParseKey(raw.DropDown, Key.S),
            Use = ParseKey(raw.Use, Key.E),
            PartnerToggle = ParseKey(raw.PartnerToggle, Key.Q),
            P2Left = ParseKey(raw.P2Left, Key.Left),
            P2Right = ParseKey(raw.P2Right, Key.Right),
            P2Jump = ParseKey(raw.P2Jump, Key.Up),
            P2DropDown = ParseKey(raw.P2DropDown, Key.Down),
            P2Hook = ParseKey(raw.P2Hook, Key.Enter),
            P2Use = p2RightShift ? Key.Shift : ParseKey(raw.P2Use, Key.Shift),
            P2UseRequiresRightShift = p2RightShift,
            Fullscreen = ParseKey(raw.Fullscreen, Key.F11),
            Pause = ParseKey(raw.Pause, Key.Escape),
            Restart = ParseKey(raw.Restart, Key.R),
            SourcePath = source
        };
    }

    private static Key ParseKey(string? name, Key fallback)
    {
        if (string.IsNullOrWhiteSpace(name)) return fallback;
        string n = name.Trim();
        if (string.Equals(n, "RightShift", StringComparison.OrdinalIgnoreCase) || string.Equals(n, "LeftShift", StringComparison.OrdinalIgnoreCase)) return Key.Shift;
        if (string.Equals(n, "Return", StringComparison.OrdinalIgnoreCase)) return Key.Enter;
        if (string.Equals(n, "Esc", StringComparison.OrdinalIgnoreCase)) return Key.Escape;
        Key k = OS.FindKeycodeFromString(n);
        if (k != Key.None) return k;
        return Enum.TryParse<Key>(n, ignoreCase: true, out var ek) ? ek : fallback;
    }
}
