using System.Text;
using System.Text.Json;

namespace LanternLane.Vigil.Core.World;

public sealed record KeyBindChangeResult(
    bool Accepted,
    bool RejectedReserved,
    string? SwappedWithActionId,
    string? SwappedWithLabel,
    string? SwappedOldKey,
    string Message);

/// <summary>
/// Pure keybinding rules shared between core unit tests and the Godot settings/input layer:
/// reserves fixed system keys, swaps conflicting bindings with a clear message, and repairs
/// invalid/duplicate entries per-action without resetting unrelated settings.
/// </summary>
public static class VigilKeyBindings
{
    public static readonly (string ActionId, string DisplayLabel, string DefaultKey)[] BindableActions =
    {
        ("MoveUp", "Bewegen: Hoch", "W"),
        ("MoveDown", "Bewegen: Runter", "S"),
        ("MoveLeft", "Bewegen: Links", "A"),
        ("MoveRight", "Bewegen: Rechts", "D"),
        ("LightAttack", "Leichter Hieb", "J"),
        ("HeavyAttack", "Schwerer Hieb", "K"),
        ("Parry", "Parieren", "L"),
        ("Dodge", "Ausweich-Dash", "Space"),
        ("LanternFlash", "Laternen-Blitz", "F"),
        ("UseTrap", "Falle nutzen", "Q"),
        ("CycleTrap", "Falle wechseln", "Tab"),
        ("Interact", "Interagieren", "E")
    };

    private static readonly HashSet<string> ReservedKeyNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "None",
        "Escape",
        "R",
        "H",
        "F2",
        "F3",
        "F4",
        "F11",
        "Key1",
        "Key2",
        "Key3",
        "Key4",
        "Enter",
        "KpEnter",
        "Up",
        "Down",
        "Left",
        "Right",
        "Shift",
        "Alt",
        "Ctrl",
        "Meta"
    };

    public static bool IsReservedKey(string? keyName) =>
        string.IsNullOrWhiteSpace(keyName) || ReservedKeyNames.Contains(keyName.Trim());

    public static Dictionary<string, string> CreateDefaultBindings()
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (id, _, defKey) in BindableActions)
            map[id] = defKey;
        return map;
    }

    public static string GetDisplayLabel(string actionId)
    {
        foreach (var (id, label, _) in BindableActions)
            if (id.Equals(actionId, StringComparison.OrdinalIgnoreCase))
                return label;
        return actionId;
    }

    public static string GetDefaultKey(string actionId)
    {
        foreach (var (id, _, defKey) in BindableActions)
            if (id.Equals(actionId, StringComparison.OrdinalIgnoreCase))
                return defKey;
        return "None";
    }

    public static KeyBindChangeResult TryRebind(
        IDictionary<string, string> bindings,
        string actionId,
        string newKeyName,
        Func<string, string>? formatKey = null)
    {
        formatKey ??= k => k;
        if (!BindableActions.Any(a => a.ActionId.Equals(actionId, StringComparison.OrdinalIgnoreCase)))
        {
            return new KeyBindChangeResult(false, false, null, null, null, $"Unbekannte Aktion „{actionId}“.");
        }

        if (IsReservedKey(newKeyName))
        {
            return new KeyBindChangeResult(
                false,
                true,
                null,
                null,
                null,
                $"Taste [{formatKey(newKeyName)}] ist fest reserviert und kann nicht belegt werden.");
        }

        string oldKey = bindings.TryGetValue(actionId, out var existing) && !IsReservedKey(existing)
            ? existing
            : GetDefaultKey(actionId);

        if (string.Equals(oldKey, newKeyName, StringComparison.OrdinalIgnoreCase))
        {
            bindings[actionId] = newKeyName;
            return new KeyBindChangeResult(
                true,
                false,
                null,
                null,
                null,
                $"Taste für „{GetDisplayLabel(actionId)}“ bleibt [{formatKey(newKeyName)}].");
        }

        // Check if another action already uses newKeyName -> swap both cleanly!
        string? conflictingId = null;
        foreach (var (id, _, _) in BindableActions)
        {
            if (id.Equals(actionId, StringComparison.OrdinalIgnoreCase)) continue;
            if (bindings.TryGetValue(id, out var otherKey) && string.Equals(otherKey, newKeyName, StringComparison.OrdinalIgnoreCase))
            {
                conflictingId = id;
                break;
            }
        }

        bindings[actionId] = newKeyName;
        if (conflictingId != null)
        {
            bindings[conflictingId] = oldKey;
            string otherLabel = GetDisplayLabel(conflictingId);
            return new KeyBindChangeResult(
                true,
                false,
                conflictingId,
                otherLabel,
                oldKey,
                $"Taste [{formatKey(newKeyName)}] belegt · „{otherLabel}“ getauscht auf [{formatKey(oldKey)}].");
        }

        return new KeyBindChangeResult(
            true,
            false,
            null,
            null,
            null,
            $"Taste für „{GetDisplayLabel(actionId)}“ gespeichert: [{formatKey(newKeyName)}].");
    }

    /// <summary>
    /// Cleans a loaded bindings map so every action has a valid, non-reserved, unique key
    /// without resetting valid bindings when only one entry is bad.
    /// </summary>
    public static Dictionary<string, string> Sanitize(
        IDictionary<string, string>? rawBindings,
        Func<string, bool>? isRecognizedKey = null)
    {
        isRecognizedKey ??= k => !string.IsNullOrWhiteSpace(k);
        var clean = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // Pass 1: preserve every valid, non-reserved, non-duplicate binding
        if (rawBindings != null)
        {
            foreach (var (id, _, _) in BindableActions)
            {
                if (rawBindings.TryGetValue(id, out var k)
                    && !string.IsNullOrWhiteSpace(k)
                    && isRecognizedKey(k)
                    && !IsReservedKey(k)
                    && used.Add(k))
                {
                    clean[id] = k;
                }
            }
        }

        // Pass 2: fill any missing/corrupt/duplicate action with its default (or a free fallback key)
        string[] extraFallbackKeys = { "Z", "X", "C", "V", "B", "N", "M", "G", "T", "Y", "U", "I", "O", "P" };
        foreach (var (id, _, defKey) in BindableActions)
        {
            if (clean.ContainsKey(id)) continue;
            if (used.Add(defKey))
            {
                clean[id] = defKey;
                continue;
            }
            string? free = extraFallbackKeys.FirstOrDefault(k => isRecognizedKey(k) && !IsReservedKey(k) && used.Add(k));
            clean[id] = free ?? defKey;
        }

        return clean;
    }

    /// <summary>
    /// Resilient per-field JSON parser for settings: a single invalid value falls back only that field
    /// rather than wiping the entire settings file.
    /// </summary>
    public static (float Master, float Sfx, float Ambience, bool Fullscreen, Dictionary<string, string> Bindings) ParseSettingsResilient(
        string? json,
        Func<string, bool>? isRecognizedKey = null)
    {
        float master = 0.85f;
        float sfx = 0.90f;
        float amb = 0.70f;
        bool fullscreen = false;
        Dictionary<string, string>? rawBindings = null;

        if (!string.IsNullOrWhiteSpace(json))
        {
            try
            {
                using var doc = JsonDocument.Parse(json);
                if (doc.RootElement.ValueKind == JsonValueKind.Object)
                {
                    foreach (var prop in doc.RootElement.EnumerateObject())
                    {
                        if (prop.Name.Equals("masterVolume", StringComparison.OrdinalIgnoreCase) && prop.Value.ValueKind == JsonValueKind.Number && prop.Value.TryGetSingle(out float mv) && float.IsFinite(mv))
                            master = Math.Clamp(mv, 0f, 1f);
                        else if (prop.Name.Equals("sfxVolume", StringComparison.OrdinalIgnoreCase) && prop.Value.ValueKind == JsonValueKind.Number && prop.Value.TryGetSingle(out float sv) && float.IsFinite(sv))
                            sfx = Math.Clamp(sv, 0f, 1f);
                        else if (prop.Name.Equals("ambienceVolume", StringComparison.OrdinalIgnoreCase) && prop.Value.ValueKind == JsonValueKind.Number && prop.Value.TryGetSingle(out float av) && float.IsFinite(av))
                            amb = Math.Clamp(av, 0f, 1f);
                        else if (prop.Name.Equals("fullscreen", StringComparison.OrdinalIgnoreCase) && (prop.Value.ValueKind == JsonValueKind.True || prop.Value.ValueKind == JsonValueKind.False))
                            fullscreen = prop.Value.GetBoolean();
                        else if (prop.Name.Equals("keyBindings", StringComparison.OrdinalIgnoreCase) && prop.Value.ValueKind == JsonValueKind.Object)
                        {
                            rawBindings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                            foreach (var kb in prop.Value.EnumerateObject())
                            {
                                if (kb.Value.ValueKind == JsonValueKind.String)
                                {
                                    string? val = kb.Value.GetString();
                                    if (!string.IsNullOrWhiteSpace(val))
                                        rawBindings[kb.Name] = val;
                                }
                            }
                        }
                    }
                }
            }
            catch
            {
                // Corrupt JSON falls back cleanly to defaults
            }
        }

        var cleanBindings = Sanitize(rawBindings, isRecognizedKey);
        return (master, sfx, amb, fullscreen, cleanBindings);
    }
}

/// <summary>
/// Evaluates rising key edges against the previous frame's state once per frame so multiple queries
/// of the same key during one frame always observe the same edge.
/// </summary>
public sealed class KeyEdgeTracker<TKey> where TKey : notnull
{
    private readonly Dictionary<TKey, bool> prevDown = new();
    private readonly Dictionary<TKey, bool> frameDown = new();

    public void BeginFrame() => frameDown.Clear();

    public bool IsJustPressed(TKey key, bool isDownNow)
    {
        frameDown[key] = isDownNow;
        prevDown.TryGetValue(key, out bool wasDown);
        return isDownNow && !wasDown;
    }

    public void EndFrame()
    {
        foreach (var (k, down) in frameDown)
            prevDown[k] = down;
        frameDown.Clear();
    }

    public void Reset()
    {
        prevDown.Clear();
        frameDown.Clear();
    }
}
