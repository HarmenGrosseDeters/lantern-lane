using System.Text.Json;
using Godot;

namespace LanternLane.Hunt.Godot;

public sealed class VillaV2ControlsJson
{
    public string Left { get; set; } = "A";
    public string Right { get; set; } = "D";
    public string Up { get; set; } = "W";
    public string Down { get; set; } = "S";
    public string Jump { get; set; } = "Space";
    public string Use { get; set; } = "E";
    public string Trap { get; set; } = "T";
    public string PartnerToggle { get; set; } = "Q";
    public string P2Left { get; set; } = "Left";
    public string P2Right { get; set; } = "Right";
    public string P2Up { get; set; } = "Up";
    public string P2Down { get; set; } = "Down";
    public string P2Jump { get; set; } = "RightControl";
    public string P2Hook { get; set; } = "Enter";
    public string P2Use { get; set; } = "RightShift";
    public string P2Trap { get; set; } = "N";
    public string Fullscreen { get; set; } = "F11";
    public string Pause { get; set; } = "Escape";
    public string Restart { get; set; } = "R";
}

public sealed class VillaV2ControlsConfig
{
    public Key Left { get; init; } = Key.A;
    public Key Right { get; init; } = Key.D;
    public Key Up { get; init; } = Key.W;
    public Key Down { get; init; } = Key.S;
    public Key Jump { get; init; } = Key.Space;
    public Key Use { get; init; } = Key.E;
    public Key Trap { get; init; } = Key.T;
    public Key PartnerToggle { get; init; } = Key.Q;
    public Key P2Left { get; init; } = Key.Left;
    public Key P2Right { get; init; } = Key.Right;
    public Key P2Up { get; init; } = Key.Up;
    public Key P2Down { get; init; } = Key.Down;
    public Key P2Jump { get; init; } = Key.Ctrl;
    public bool P2JumpRequiresRightCtrl { get; init; } = true;
    public Key P2Hook { get; init; } = Key.Enter;
    public Key P2Use { get; init; } = Key.Shift;
    public bool P2UseRequiresRightShift { get; init; } = true;
    public Key P2Trap { get; init; } = Key.N;
    public Key Fullscreen { get; init; } = Key.F11;
    public Key Pause { get; init; } = Key.Escape;
    public Key Restart { get; init; } = Key.R;
    public string SourcePath { get; init; } = "defaults";

    public static VillaV2ControlsConfig Load()
    {
        var raw = new VillaV2ControlsJson();
        string source = "defaults";

        string exeDir = System.IO.Path.GetDirectoryName(OS.GetExecutablePath()) ?? "";
        string nextToExe = System.IO.Path.Combine(exeDir, "villa_v2_controls.json");
        string nextToExeData = System.IO.Path.Combine(exeDir, "Data", "villa_v2_controls.json");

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
        else if (global::Godot.FileAccess.FileExists("res://Data/villa_v2_controls.json"))
        {
            using var f = global::Godot.FileAccess.Open("res://Data/villa_v2_controls.json", global::Godot.FileAccess.ModeFlags.Read);
            if (f != null) { json = f.GetAsText(); source = "res://Data/villa_v2_controls.json"; }
        }

        if (!string.IsNullOrWhiteSpace(json))
        {
            try
            {
                var parsed = JsonSerializer.Deserialize<VillaV2ControlsJson>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                if (parsed != null) raw = parsed;
            }
            catch (Exception ex)
            {
                GD.PushWarning($"villa_v2_controls.json parse failed ({source}): {ex.Message}");
            }
        }

        bool p2RightShift = string.Equals(raw.P2Use?.Trim(), "RightShift", StringComparison.OrdinalIgnoreCase);
        bool p2RightCtrl = string.Equals(raw.P2Jump?.Trim(), "RightControl", StringComparison.OrdinalIgnoreCase);

        return new VillaV2ControlsConfig
        {
            Left = ParseKey(raw.Left, Key.A),
            Right = ParseKey(raw.Right, Key.D),
            Up = ParseKey(raw.Up, Key.W),
            Down = ParseKey(raw.Down, Key.S),
            Jump = ParseKey(raw.Jump, Key.Space),
            Use = ParseKey(raw.Use, Key.E),
            Trap = ParseKey(raw.Trap, Key.T),
            PartnerToggle = ParseKey(raw.PartnerToggle, Key.Q),
            P2Left = ParseKey(raw.P2Left, Key.Left),
            P2Right = ParseKey(raw.P2Right, Key.Right),
            P2Up = ParseKey(raw.P2Up, Key.Up),
            P2Down = ParseKey(raw.P2Down, Key.Down),
            P2Jump = p2RightCtrl ? Key.Ctrl : ParseKey(raw.P2Jump, Key.Ctrl),
            P2JumpRequiresRightCtrl = p2RightCtrl,
            P2Hook = ParseKey(raw.P2Hook, Key.Enter),
            P2Use = p2RightShift ? Key.Shift : ParseKey(raw.P2Use, Key.Shift),
            P2UseRequiresRightShift = p2RightShift,
            P2Trap = ParseKey(raw.P2Trap, Key.N),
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
        if (string.Equals(n, "RightControl", StringComparison.OrdinalIgnoreCase) || string.Equals(n, "LeftControl", StringComparison.OrdinalIgnoreCase)) return Key.Ctrl;
        if (string.Equals(n, "Return", StringComparison.OrdinalIgnoreCase)) return Key.Enter;
        if (string.Equals(n, "Esc", StringComparison.OrdinalIgnoreCase)) return Key.Escape;
        Key k = OS.FindKeycodeFromString(n);
        if (k != Key.None) return k;
        return Enum.TryParse<Key>(n, ignoreCase: true, out var ek) ? ek : fallback;
    }
}
