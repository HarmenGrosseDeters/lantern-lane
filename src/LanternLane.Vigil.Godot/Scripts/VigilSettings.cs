using System.Text;
using System.Text.Json;
using Godot;
using LanternLane.Vigil.Core.World;

namespace LanternLane.Vigil.Godot;

/// <summary>
/// Persistent user settings (audio volumes, fullscreen toggle, and conflict-free remappable
/// keyboard bindings) saved atomically to <c>user://vigil_settings.json</c>.
/// </summary>
public sealed class VigilSettings
{
    public const string SettingsFilePath = "user://vigil_settings.json";

    public static readonly (string ActionId, string DisplayLabel, string DefaultKey)[] BindableActions =
        VigilKeyBindings.BindableActions;

    public float MasterVolume { get; set; } = 0.85f;
    public float SfxVolume { get; set; } = 0.90f;
    public float AmbienceVolume { get; set; } = 0.70f;
    public bool Fullscreen { get; set; }
    public Dictionary<string, string> KeyBindings { get; set; } = VigilKeyBindings.CreateDefaultBindings();

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private static bool IsValidGodotKeyName(string keyName) =>
        Enum.TryParse<Key>(keyName, ignoreCase: true, out var k) && k != Key.None;

    public void EnsureComplete()
    {
        MasterVolume = float.IsFinite(MasterVolume) ? Math.Clamp(MasterVolume, 0f, 1f) : 0.85f;
        SfxVolume = float.IsFinite(SfxVolume) ? Math.Clamp(SfxVolume, 0f, 1f) : 0.90f;
        AmbienceVolume = float.IsFinite(AmbienceVolume) ? Math.Clamp(AmbienceVolume, 0f, 1f) : 0.70f;
        KeyBindings = VigilKeyBindings.Sanitize(KeyBindings, IsValidGodotKeyName);
    }

    public void ResetDefaults()
    {
        MasterVolume = 0.85f;
        SfxVolume = 0.90f;
        AmbienceVolume = 0.70f;
        Fullscreen = false;
        KeyBindings = VigilKeyBindings.CreateDefaultBindings();
    }

    public Key GetKey(string actionId)
    {
        if (KeyBindings.TryGetValue(actionId, out var raw) && Enum.TryParse<Key>(raw, ignoreCase: true, out var k))
            return k;
        string defName = VigilKeyBindings.GetDefaultKey(actionId);
        return Enum.TryParse<Key>(defName, ignoreCase: true, out var dk) ? dk : Key.None;
    }

    public KeyBindChangeResult TrySetKey(string actionId, Key key)
    {
        if (key == Key.None)
            return new KeyBindChangeResult(false, true, null, null, null, "Ungültige Taste.");

        return VigilKeyBindings.TryRebind(KeyBindings, actionId, key.ToString(), FormatKeyName);
    }

    public string FormatKey(string actionId) => FormatKeyName(GetKey(actionId).ToString());

    public static string FormatKeyName(string keyName)
    {
        if (!Enum.TryParse<Key>(keyName, ignoreCase: true, out var k))
            return keyName;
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
            string globalPath = ProjectSettings.GlobalizePath(SettingsFilePath);
            string? dir = Path.GetDirectoryName(globalPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            string tmpPath = globalPath + ".tmp";
            File.WriteAllText(tmpPath, JsonSerializer.Serialize(this, JsonOpts), new UTF8Encoding(false));
            File.Move(tmpPath, globalPath, overwrite: true);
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
            string globalPath = ProjectSettings.GlobalizePath(SettingsFilePath);
            if (File.Exists(globalPath))
            {
                string json = File.ReadAllText(globalPath, Encoding.UTF8);
                var (master, sfx, amb, fs, bindings) = VigilKeyBindings.ParseSettingsResilient(json, IsValidGodotKeyName);
                return new VigilSettings
                {
                    MasterVolume = master,
                    SfxVolume = sfx,
                    AmbienceVolume = amb,
                    Fullscreen = fs,
                    KeyBindings = bindings
                };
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
