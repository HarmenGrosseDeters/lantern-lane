using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Godot;

namespace LanternLane.Hunt.Godot;

/// <summary>
/// Loads all illustrated storybook rooms, animated hero sprites, ghost sprites, and furniture/props
/// from Art/ next to the executable first (for clean Windows exports), falling back to res://Art/.
/// </summary>
public sealed class ManorArtLibrary
{
    private readonly Dictionary<string, Texture2D> textures = new(StringComparer.OrdinalIgnoreCase);

    // Self-made door, stair and gift pictures; counted apart because the Windows build checks LoadedCount.
    private readonly Dictionary<string, Texture2D> extras = new(StringComparer.OrdinalIgnoreCase);

    public int LoadedCount => textures.Count;
    public int ExtraCount => extras.Count;

    public void LoadAll()
    {
        textures.Clear();
        extras.Clear();

        Load("villa_exterior_night", "villa_exterior_night.jpg");

        // All 9 illustrated rooms
        Load("bg_foyer", "rooms/bg_foyer.jpg");
        Load("bg_kitchen", "rooms/bg_kitchen.jpg");
        Load("bg_gallery", "rooms/bg_gallery.jpg");
        Load("bg_library", "rooms/bg_library.jpg");
        Load("bg_conservatory", "rooms/bg_conservatory.jpg");
        Load("bg_bedroom", "rooms/bg_bedroom.jpg");
        Load("bg_cellar", "rooms/bg_cellar.jpg");
        Load("bg_clockloft", "rooms/bg_clockloft.jpg");
        Load("bg_belfry", "rooms/bg_belfry.jpg");

        // Animated storybook hero & the ghosts of the first five nights
        Load("hero_lighter_idle", "sprites/hero_lighter_idle.png");
        Load("hero_lighter_run", "sprites/hero_lighter_run.png");
        Load("hero_lighter_action", "sprites/hero_lighter_action.png");
        Load("hero_tinkerer_idle", "sprites/hero_tinkerer_idle.png");
        Load("hero_tinkerer_run", "sprites/hero_tinkerer_run.png");
        Load("hero_tinkerer_action", "sprites/hero_tinkerer_action.png");
        Load("ghost_dustwick", "sprites/ghost_dustwick.png");
        Load("ghost_clatterkin", "sprites/ghost_clatterkin.png");
        Load("ghost_frostbell", "sprites/ghost_frostbell.png");
        Load("ghost_emberwisp", "sprites/ghost_emberwisp.png");
        Load("ghost_hushmire", "sprites/ghost_hushmire.png");

        // Traps, lamps, props & furniture
        Load("trap_bellnet", "props/trap_bellnet.png");
        Load("prop_brass_sconce", "props/prop_brass_sconce.png");
        Load("prop_chandelier", "props/prop_chandelier.png");
        Load("prop_antique_mirror", "props/prop_antique_mirror.png");
        Load("prop_painting", "props/prop_painting.png");
        Load("furn_bookshelf", "props/furn_bookshelf.png");
        Load("furn_wardrobe", "props/furn_wardrobe.png");
        Load("furn_trunk", "props/furn_trunk.png");
        Load("furn_armchair", "props/furn_armchair.png");
        Load("furn_desk", "props/furn_desk.png");
        Load("furn_table", "props/furn_table.png");
        Load("furn_kitchen_stove", "props/furn_kitchen_stove.png");
        Load("fg_stone_pillar", "props/fg_stone_pillar.png");

        foreach (string key in new[] { "dumbwaiter", "dumbwaiter_car", "trapdoor", "trapdoor_open", "walkway", "gift", "sign", "sign_dark", "boards", "lampstand", "witch_doll", "witch_broom" })
            Load(key, $"manor/{key}.png", extras);

        Load("ghost_witch", "manor/ghost_witch.png", extras); // the smoke test counts the pictures above

        // The room paintings with their doors, arches and stairs built in (tools/villa_art/compose_rooms.py).
        foreach (string key in new[] { "foyer", "kitchen", "gallery", "library", "conservatory", "bedroom", "cellar", "clockloft", "belfry" })
            Load("room_" + key, $"manor/room_{key}.jpg", extras);
        LoadPortals();
        foreach (string key in new[] { "sign", "sign_dark" })
            if (Get(key) is { } board) ManorUi.Boards[key] = board;
    }

    /// <summary>A door leaf or an opened secret, with its place in the 1920x1080 painting.</summary>
    public sealed record Portal(Texture2D Tex, Rect2 Rect, string Hinge, bool Closed);

    private readonly Dictionary<(int Link, int Room), Portal> portals = new();
    private readonly Dictionary<(int Link, int Room), Vector2> signs = new();

    public Portal? PortalOf(int link, int room) => portals.GetValueOrDefault((link, room));
    public Vector2? SignOf(int link, int room) => signs.TryGetValue((link, room), out var p) ? p : null;

    private void LoadPortals()
    {
        portals.Clear();
        signs.Clear();
        string? path = Candidates("manor/portals.json").FirstOrDefault(File.Exists);
        string json = path != null ? File.ReadAllText(path) : global::Godot.FileAccess.GetFileAsString("res://Art/manor/portals.json");
        if (string.IsNullOrEmpty(json)) return;
        static (int, int) Key(string s) { var k = s.Split('_'); return (int.Parse(k[0]), int.Parse(k[1])); }
        using var doc = JsonDocument.Parse(json);
        foreach (var e in doc.RootElement.GetProperty("parts").EnumerateObject())
        {
            Load("p_" + e.Name, $"manor/p_{e.Name}.png", extras);
            if (Get("p_" + e.Name) is not { } tex) continue;
            float N(string n) => e.Value.GetProperty(n).GetSingle();
            portals[Key(e.Name)] = new Portal(tex, new Rect2(N("x"), N("y"), N("w"), N("h")), e.Value.GetProperty("hinge").GetString() ?? "l", e.Value.GetProperty("closed").GetBoolean());
        }
        foreach (var e in doc.RootElement.GetProperty("signs").EnumerateObject())
            signs[Key(e.Name)] = new Vector2(e.Value[0].GetSingle(), e.Value[1].GetSingle());
    }

    private static string[] Candidates(string relPath) =>
    [
        Path.Combine(Path.GetDirectoryName(OS.GetExecutablePath()) ?? "", "Art", relPath),
        Path.Combine(AppContext.BaseDirectory, "Art", relPath),
        ProjectSettings.GlobalizePath("res://Art/" + relPath),
    ];

    public Texture2D? Get(string key) =>
        textures.TryGetValue(key, out var tex) || extras.TryGetValue(key, out tex) ? tex : null;

    private void Load(string key, string relPath, Dictionary<string, Texture2D>? into = null)
    {
        into ??= textures;
        foreach (string path in Candidates(relPath))
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) continue;
            var img = new Image();
            if (img.Load(path) == Error.Ok)
            {
                img.GenerateMipmaps();
                into[key] = ImageTexture.CreateFromImage(img);
                return;
            }
        }

        string resPath = "res://Art/" + relPath;
        if (ResourceLoader.Exists(resPath))
        {
            var res = GD.Load<Texture2D>(resPath);
            if (res != null) into[key] = res;
        }
    }
}
