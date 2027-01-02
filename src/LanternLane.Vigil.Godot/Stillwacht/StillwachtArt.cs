using Godot;
using LanternLane.Vigil.Godot.Side2D;

namespace LanternLane.Vigil.Godot.Stillwacht;

/// <summary>
/// Central mipmapped texture cache for all 28 bespoke hand-painted Stillwacht 2D assets
/// ("Tusche &amp; Laternenlicht": 10 unique Act 1/2 stages, 6 heroes, 8 enemies, 4 alley props).
/// </summary>
public sealed class StillwachtArt
{
    private readonly Dictionary<string, Texture2D> textures = new(StringComparer.Ordinal);

    public Texture2D BgAlley { get; private set; } = null!;
    public Texture2D BgBelfry { get; private set; } = null!;

    public void LoadAll()
    {
        string[] venues =
        [
            "alley", "canal_bridge", "market_square", "sewer_vault", "watchhouse",
            "foundry", "cloister", "rooftops", "clockworks", "belfry"
        ];
        foreach (string v in venues) LoadBackdrop($"bg_{v}");

        BgAlley = textures["bg_alley"];
        BgBelfry = textures["bg_belfry"];

        string[] sprites =
        [
            "hero_bellringer", "hero_nightblade", "hero_ashwitch", "hero_reaper", "hero_scout", "hero_gunner",
            "enemy_guard", "enemy_scout", "enemy_hound", "enemy_crossbow", "enemy_torch", "enemy_ringer",
            "enemy_boss1", "enemy_boss2",
            "prop_tar", "prop_lantern", "prop_rats", "prop_steam"
        ];
        foreach (string id in sprites) LoadSprite(id);
    }

    public Texture2D GetVenueBackdrop(string? venueId)
        => !string.IsNullOrEmpty(venueId) && textures.TryGetValue($"bg_{venueId}", out var tex) ? tex : BgAlley;

    public Texture2D? TryGetHero(string heroId) => textures.GetValueOrDefault($"hero_{heroId}");
    public Texture2D? TryGetEnemy(string enemyKind) => textures.GetValueOrDefault($"enemy_{enemyKind}");
    public Texture2D? TryGetProp(string propId) => textures.GetValueOrDefault(propId);

    private Texture2D LoadBackdrop(string key)
    {
        if (textures.TryGetValue(key, out var existing)) return existing;
        var image = GD.Load<Texture2D>($"res://Stillwacht/Art/{key}.jpg").GetImage();
        if (image.IsCompressed()) image.Decompress();
        image.GenerateMipmaps();
        var tex = ImageTexture.CreateFromImage(image);
        textures[key] = tex;
        return tex;
    }

    private Texture2D LoadSprite(string key)
    {
        if (textures.TryGetValue(key, out var existing)) return existing;
        var tex = PuppetArt.Smooth($"res://Stillwacht/Art/{key}.png");
        textures[key] = tex;
        return tex;
    }
}
