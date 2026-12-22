using System.Text.Json;
using Godot;

namespace LanternLane.Hunt.Godot;

public sealed class ControlsJson
{
    public string Left { get; set; } = "A";
    public string Right { get; set; } = "D";
    public string Jump { get; set; } = "Space";
    public string Use { get; set; } = "E";
    public string Swap { get; set; } = "Q";
    public bool MouseWheelSwaps { get; set; } = true;
    public string P2Left { get; set; } = "Left";
    public string P2Right { get; set; } = "Right";
    public string P2Jump { get; set; } = "Up";
    public string P2Hook { get; set; } = "Enter";
    public string P2Use { get; set; } = "RightShift";
    public string Fullscreen { get; set; } = "F11";
    public string Pause { get; set; } = "Escape";
    public string Restart { get; set; } = "R";
}

public sealed class ControlsConfig
{
    public Key Left { get; init; } = Key.A;
    public Key Right { get; init; } = Key.D;
    public Key Jump { get; init; } = Key.Space;
    public Key Use { get; init; } = Key.E;
    public Key Swap { get; init; } = Key.Q;
    public bool MouseWheelSwaps { get; init; } = true;
    public Key P2Left { get; init; } = Key.Left;
    public Key P2Right { get; init; } = Key.Right;
    public Key P2Jump { get; init; } = Key.Up;
    public Key P2Hook { get; init; } = Key.Enter;
    public Key P2Use { get; init; } = Key.Shift;
    public Key Fullscreen { get; init; } = Key.F11;
    public Key Pause { get; init; } = Key.Escape;
    public Key Restart { get; init; } = Key.R;
    public string SourcePath { get; init; } = "defaults";

    public bool P2UseRequiresRightShift { get; init; } = true;

    public static ControlsConfig Load()
    {
        var raw = new ControlsJson();
        string source = "defaults";

        // 1. Check next to the executable (so Windows players can edit controls.json directly).
        string exeDir = System.IO.Path.GetDirectoryName(OS.GetExecutablePath()) ?? "";
        string nextToExe = System.IO.Path.Combine(exeDir, "controls.json");
        string nextToExeData = System.IO.Path.Combine(exeDir, "Data", "controls.json");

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
        else if (global::Godot.FileAccess.FileExists("res://Data/controls.json"))
        {
            using var f = global::Godot.FileAccess.Open("res://Data/controls.json", global::Godot.FileAccess.ModeFlags.Read);
            if (f != null)
            {
                json = f.GetAsText();
                source = "res://Data/controls.json";
            }
        }

        if (!string.IsNullOrWhiteSpace(json))
        {
            try
            {
                var parsed = JsonSerializer.Deserialize<ControlsJson>(json, new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true
                });
                if (parsed != null) raw = parsed;
            }
            catch (Exception ex)
            {
                GD.PushWarning($"controls.json parse failed ({source}): {ex.Message}");
            }
        }

        bool p2RightShift = string.Equals(raw.P2Use?.Trim(), "RightShift", StringComparison.OrdinalIgnoreCase);

        return new ControlsConfig
        {
            Left = ParseKey(raw.Left, Key.A),
            Right = ParseKey(raw.Right, Key.D),
            Jump = ParseKey(raw.Jump, Key.Space),
            Use = ParseKey(raw.Use, Key.E),
            Swap = ParseKey(raw.Swap, Key.Q),
            MouseWheelSwaps = raw.MouseWheelSwaps,
            P2Left = ParseKey(raw.P2Left, Key.Left),
            P2Right = ParseKey(raw.P2Right, Key.Right),
            P2Jump = ParseKey(raw.P2Jump, Key.Up),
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
        if (string.Equals(n, "RightShift", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(n, "LeftShift", StringComparison.OrdinalIgnoreCase))
            return Key.Shift;
        if (string.Equals(n, "Return", StringComparison.OrdinalIgnoreCase))
            return Key.Enter;
        if (string.Equals(n, "Esc", StringComparison.OrdinalIgnoreCase))
            return Key.Escape;
        if (string.Equals(n, "UpArrow", StringComparison.OrdinalIgnoreCase)) return Key.Up;
        if (string.Equals(n, "DownArrow", StringComparison.OrdinalIgnoreCase)) return Key.Down;
        if (string.Equals(n, "LeftArrow", StringComparison.OrdinalIgnoreCase)) return Key.Left;
        if (string.Equals(n, "RightArrow", StringComparison.OrdinalIgnoreCase)) return Key.Right;

        Key k = OS.FindKeycodeFromString(n);
        if (k != Key.None) return k;
        return Enum.TryParse<Key>(n, ignoreCase: true, out var ek) ? ek : fallback;
    }
}
