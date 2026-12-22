using System.Text.Json;
using Godot;

namespace LanternLane.Vigil.Godot;

/// <summary>
/// Persistent user settings (audio volumes, fullscreen toggle, and remappable keyboard bindings)
/// saved to <c>user://vigil_settings.json</c>.
/// </summary>
public sealed class VigilSettings
{
    public const string SettingsFilePath = "user://vigil_settings.json";

    public static readonly (string ActionId, string DisplayLabel, Key DefaultKey)[] BindableActions =
    {
        ("MoveUp", "Bewegen: Hoch", Key.W),
        ("MoveDown", "Bewegen: Runter", Key.S),
        ("MoveLeft", "Bewegen: Links", Key.A),
        ("MoveRight", "Bewegen: Rechts", Key.D),
        ("LightAttack", "Leichter Hieb", Key.J),
        ("HeavyAttack", "Schwerer Hieb", Key.K),
        ("Parry", "Parieren", Key.L),
        ("Dodge", "Ausweich-Dash", Key.Space),
        ("LanternFlash", "Laternen-Blitz", Key.F),
        ("UseTrap", "Falle nutzen", Key.Q),
        ("CycleTrap", "Falle wechseln", Key.Tab),
        ("Interact", "Interagieren", Key.E)
    };

    public float MasterVolume { get; set; } = 0.85f;
    public float SfxVolume { get; set; } = 0.90f;
    public float AmbienceVolume { get; set; } = 0.70f;
    public bool Fullscreen { get; set; }
    public Dictionary<string, string> KeyBindings { get; set; } = CreateDefaultBindings();

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public static Dictionary<string, string> CreateDefaultBindings()
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (id, _, key) in BindableActions)
            map[id] = key.ToString();
        return map;
    }

    public void EnsureComplete()
    {
        MasterVolume = Math.Clamp(MasterVolume, 0f, 1f);
        SfxVolume = Math.Clamp(SfxVolume, 0f, 1f);
        AmbienceVolume = Math.Clamp(AmbienceVolume, 0f, 1f);
        KeyBindings ??= CreateDefaultBindings();
        foreach (var (id, _, defKey) in BindableActions)
        {
            if (!KeyBindings.TryGetValue(id, out var raw) || !Enum.TryParse<Key>(raw, ignoreCase: true, out _))
                KeyBindings[id] = defKey.ToString();
        }
    }

    public void ResetDefaults()
    {
        MasterVolume = 0.85f;
        SfxVolume = 0.90f;
        AmbienceVolume = 0.70f;
        Fullscreen = false;
        KeyBindings = CreateDefaultBindings();
    }

    public Key GetKey(string actionId)
    {
        if (KeyBindings.TryGetValue(actionId, out var raw) && Enum.TryParse<Key>(raw, ignoreCase: true, out var k))
            return k;
        foreach (var (id, _, defKey) in BindableActions)
            if (id.Equals(actionId, StringComparison.OrdinalIgnoreCase))
                return defKey;
        return Key.None;
    }

    public void SetKey(string actionId, Key key)
    {
        if (key == Key.None || key == Key.Escape) return;
        KeyBindings[actionId] = key.ToString();
    }

    public string FormatKey(string actionId)
    {
        var k = GetKey(actionId);
        return k switch
        {
            Key.Space => "Leertaste",
            Key.Tab => "Tab",
            Key.Shift => "Shift",
            Key.Ctrl => "Strg",
            _ => OS.GetKeycodeString(k)
        };
    }

    public void ApplyDisplayMode(bool allowWindowResize)
    {
        if (!allowWindowResize || DisplayServer.GetName() == "headless") return;
        var mode = Fullscreen ? DisplayServer.WindowMode.Fullscreen : DisplayServer.WindowMode.Windowed;
        if (DisplayServer.WindowGetMode() != mode)
            DisplayServer.WindowSetMode(mode);
    }

    public void Save()
    {
        try
        {
            EnsureComplete();
            using var f = global::Godot.FileAccess.Open(SettingsFilePath, global::Godot.FileAccess.ModeFlags.Write);
            f?.StoreString(JsonSerializer.Serialize(this, JsonOpts));
        }
        catch
        {
            // Keep running cleanly if sandbox blocks writes
        }
    }

    public static VigilSettings LoadOrDefault()
    {
        try
        {
            if (global::Godot.FileAccess.FileExists(SettingsFilePath))
            {
                using var f = global::Godot.FileAccess.Open(SettingsFilePath, global::Godot.FileAccess.ModeFlags.Read);
                string? json = f?.GetAsText();
                if (!string.IsNullOrWhiteSpace(json))
                {
                    var loaded = JsonSerializer.Deserialize<VigilSettings>(json, JsonOpts);
                    if (loaded != null)
                    {
                        loaded.EnsureComplete();
                        return loaded;
                    }
                }
            }
        }
        catch
        {
            // Fall back to clean defaults
        }

        var defaults = new VigilSettings();
        defaults.EnsureComplete();
        return defaults;
    }
}
