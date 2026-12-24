using System.Text.Json;

namespace LanternLane.Vigil.Core.Duel;

public enum DuelAction { Up, Down, Left, Right, Blade, Glare, Dodge, Salt, Lantern }

/// <summary>
/// Which key does what. Keys go by their place on the keyboard and by the names Godot gives them ("W", "Space", "Mouse:Right"). No key
/// does two things: giving an action a key that is taken needs a second yes and then swaps the two.
/// </summary>
public sealed class DuelKeys
{
    public static readonly IReadOnlyList<(DuelAction Action, string Name, string Key)> Defaults = new[]
    {
        (DuelAction.Up, "nach oben gehen", "W"), (DuelAction.Left, "nach links gehen", "A"), (DuelAction.Down, "nach unten gehen", "S"), (DuelAction.Right, "nach rechts gehen", "D"),
        (DuelAction.Blade, "Klinge: antippen Hieb, ziehen Schnitt", "Mouse:Left"), (DuelAction.Glare, "blenden", "Mouse:Right"), (DuelAction.Dodge, "ausweichen", "Space"),
        (DuelAction.Salt, "Salz streuen", "E"), (DuelAction.Lantern, "Laterne schließen und öffnen, geladen: Blitz", "Q")
    };

    /// <summary>These work as well, as long as nobody gives them something else to do.</summary>
    private static readonly (string Key, DuelAction Action)[] also =
    {
        ("Up", DuelAction.Up), ("Down", DuelAction.Down), ("Left", DuelAction.Left), ("Right", DuelAction.Right), ("Shift", DuelAction.Salt)
    };

    /// <summary>Pause and full screen keep their keys, so that nobody locks themselves out.</summary>
    private static readonly string[] kept = { "Escape", "F11", "None" };

    private readonly Dictionary<DuelAction, string> keys = new();

    public DuelKeys() => Reset();

    /// <summary>Salt runs and the lantern stays closed only while their keys are down, instead of from one press to the next.</summary>
    public bool Hold { get; set; }

    public string this[DuelAction a] => keys[a];

    public void Reset()
    {
        foreach (var (a, _, k) in Defaults) keys[a] = k;
        Hold = false;
    }

    public static bool CanUse(string? key) => !string.IsNullOrWhiteSpace(key) && !kept.Contains(key) && !key.StartsWith("Mouse:Wheel", StringComparison.Ordinal);

    public DuelAction? For(string key)
    {
        foreach (var (a, k) in keys) if (k == key) return a;
        foreach (var (k, a) in also) if (k == key) return a;
        return null;
    }

    /// <summary>All keys that trigger an action now.</summary>
    public IEnumerable<string> All(DuelAction a) =>
        also.Where(o => o.Action == a && !keys.ContainsValue(o.Key)).Select(o => o.Key).Prepend(keys[a]);

    /// <summary>Who has this key already, other than the action itself.</summary>
    public DuelAction? TakenBy(string key, DuelAction asks)
    {
        foreach (var (a, k) in keys) if (k == key && a != asks) return a;
        return null;
    }

    /// <summary>Gives the action the key. If another one has it, nothing happens unless <paramref name="swap"/> is set; then that one gets the old key.</summary>
    public bool Set(DuelAction a, string key, bool swap = false)
    {
        if (!CanUse(key)) return false;
        if (TakenBy(key, a) is { } other)
        {
            if (!swap) return false;
            keys[other] = keys[a];
        }
        keys[a] = key;
        return true;
    }

    /// <summary>Puts the player's own keys into a hint: "{dodge} und Richtung" becomes "Leertaste und Richtung".</summary>
    public string Fill(string text, Func<string, string> name)
    {
        if (!text.Contains('{')) return text;
        var way = new[] { DuelAction.Up, DuelAction.Left, DuelAction.Down, DuelAction.Right }.Select(a => name(keys[a])).ToArray();
        return text.Replace("{move}", string.Join(way.All(w => w.Length == 1) ? " " : ", ", way)).Replace("{blade}", name(keys[DuelAction.Blade])).Replace("{glare}", name(keys[DuelAction.Glare]))
            .Replace("{dodge}", name(keys[DuelAction.Dodge])).Replace("{salt}", name(keys[DuelAction.Salt])).Replace("{lantern}", name(keys[DuelAction.Lantern]))
            .Replace("{hold}", Hold ? " halten" : "").Replace("{release}", Hold ? " loslassen" : "");
    }

    internal Dictionary<string, string> Save() => keys.ToDictionary(k => k.Key.ToString(), k => k.Value);

    /// <summary>Takes over what makes sense. If that leaves one key with two jobs, everything goes back to the start.</summary>
    /// <param name="old">From before 23 December, when salt was on Shift. Whoever left it there gets the new key, unless they use it for something else; Shift goes on working as well.</param>
    internal static DuelKeys Load(JsonElement from, bool old)
    {
        var r = new DuelKeys();
        if (from.ValueKind != JsonValueKind.Object) return r;
        foreach (var (a, _, _) in Defaults)
            if ((from.TryGetProperty(a.ToString(), out var v) || a == DuelAction.Glare && from.TryGetProperty("Parry", out v)) && v.ValueKind == JsonValueKind.String && CanUse(v.GetString())) r.keys[a] = v.GetString()!;
        if (old && r.keys[DuelAction.Salt] == "Shift" && r.TakenBy("E", DuelAction.Salt) == null) r.keys[DuelAction.Salt] = "E";
        if (r.keys.Values.Distinct().Count() < r.keys.Count) r.Reset();
        return r;
    }
}

/// <summary>What is kept between two evenings: the keys, how far the player has come, and how fine the picture is.</summary>
public sealed class DuelProfile
{
    public DuelKeys Keys { get; private init; } = new();
    /// <summary>The place to go on: a number in <see cref="DuelRooms.All"/>, or its length for the verger.</summary>
    public int Room { get; set; }
    /// <summary>The farthest place reached; everything before it can be chosen.</summary>
    public int Farthest { get; set; }
    /// <summary>What the player chose for the picture; null as long as the game suggests it from the graphics card.</summary>
    public PictureLevel? Picture { get; set; }
    /// <summary>Whether the game goes on in the villa. Null: nobody has chosen yet, then the villa follows once the small rooms are done.</summary>
    public bool? Villa { get; set; }
    /// <summary>Lightning as one slow, weak swell, for players whom flashes trouble.</summary>
    public bool SoftFlashes { get; set; }
    public bool StartsInVilla => Villa ?? Farthest >= DuelRooms.All.Count;

    /// <summary>A room outside the villa was chosen: the game goes on there. Whoever has not finished the small rooms still finds the villa after them.</summary>
    public void LeaveVilla() => Villa = Farthest >= DuelRooms.All.Count ? false : null;

    public string ToJson() => JsonSerializer.Serialize(new { Version = 2, Keys = Keys.Save(), Keys.Hold, Room, Farthest, Picture = Picture?.ToString(), Villa, SoftFlashes }, new JsonSerializerOptions { WriteIndented = true });

    /// <summary>A damaged or foreign file never stops the game: whatever cannot be read stays as at the start.</summary>
    public static DuelProfile FromJson(string? json)
    {
        try
        {
            using var d = JsonDocument.Parse(json ?? "");
            var o = d.RootElement;
            if (o.ValueKind != JsonValueKind.Object) return new DuelProfile();
            int far = Math.Max(Number("Farthest"), Number("Room"));
            var keys = o.TryGetProperty("Keys", out var k) ? DuelKeys.Load(k, old: !o.TryGetProperty("Version", out _)) : new DuelKeys();
            keys.Hold = o.TryGetProperty("Hold", out var h) && h.ValueKind == JsonValueKind.True;
            return new DuelProfile
            {
                Keys = keys, Room = Number("Room"), Farthest = far,
                SoftFlashes = o.TryGetProperty("SoftFlashes", out var calm) && calm.ValueKind == JsonValueKind.True,
                Villa = o.TryGetProperty("Villa", out var villa) && villa.ValueKind is JsonValueKind.True or JsonValueKind.False ? villa.GetBoolean() : null,
                // files from before knew only "fine" or not
                Picture = o.TryGetProperty("Picture", out var p) && p.ValueKind == JsonValueKind.String ? PictureLevels.Read(p.GetString())
                    : o.TryGetProperty("Fine", out var f) && f.ValueKind == JsonValueKind.False ? PictureLevel.Low : null
            };
            int Number(string name) => o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out int n) ? Math.Clamp(n, 0, DuelRooms.All.Count) : 0;
        }
        catch (JsonException) { return new DuelProfile(); }
    }
}
