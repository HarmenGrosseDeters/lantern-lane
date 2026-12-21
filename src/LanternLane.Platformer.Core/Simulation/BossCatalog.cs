using LanternLane.Platformer.Core.Simulation;

namespace LanternLane.Platformer.Core.Simulation;

public sealed record BossSpec(
    string Id,
    string NameEn,
    string NameDe,
    string ArenaEn,
    string ArenaDe,
    string TrapKind,
    string TrapEn,
    string TrapDe,
    string AccentHex,
    string FloorTex,
    string BackdropImg,
    string SigilChar,
    string SkyTopHex,
    string SkyBottomHex,
    int BaseHp,
    bool HasCarveBarrier,
    bool HasGlassPane,
    bool SlipperyFloor,
    bool HasBells,
    bool HasMovingBooks,
    bool HasStealthDecoys,
    bool HasValves,
    bool UsesMetaballs,
    bool UsesShieldHull);

/// <summary>
/// All 6 shared Lantern Lane ghosts plus the 7th finale boss (The Bell-Tower Collector),
/// each with a unique painted parallax backdrop, floor texture, PolygonFont2d sigil, and mechanics.
/// </summary>
public static class BossCatalog
{
    public static readonly IReadOnlyList<BossSpec> All = new[]
    {
        new BossSpec(
            Id: "dustwick",
            NameEn: "Dustwick", NameDe: "Staubwicht",
            ArenaEn: "Moonlit Courtyard", ArenaDe: "Mondhof",
            TrapKind: "BellNet", TrapEn: "Bell Net", TrapDe: "Glockennetz",
            AccentHex: "#fbbf24", FloorTex: "floor_stone.jpg", BackdropImg: "bg_rooftops.jpg", SigilChar: "D",
            SkyTopHex: "#0b1026", SkyBottomHex: "#1e2749",
            BaseHp: 12,
            HasCarveBarrier: true, HasGlassPane: true, SlipperyFloor: false,
            HasBells: false, HasMovingBooks: false, HasStealthDecoys: false,
            HasValves: false, UsesMetaballs: false, UsesShieldHull: false),

        new BossSpec(
            Id: "frostbell",
            NameEn: "Frostbell", NameDe: "Frostglock",
            ArenaEn: "Clock Tower", ArenaDe: "Uhrturm",
            TrapKind: "ChimeJar", TrapEn: "Chime Jar", TrapDe: "Klangglas",
            AccentHex: "#67e8f9", FloorTex: "floor_stone.jpg", BackdropImg: "bg_clocktower.jpg", SigilChar: "F",
            SkyTopHex: "#09182e", SkyBottomHex: "#1b3a5c",
            BaseHp: 14,
            HasCarveBarrier: false, HasGlassPane: true, SlipperyFloor: true,
            HasBells: true, HasMovingBooks: false, HasStealthDecoys: false,
            HasValves: false, UsesMetaballs: false, UsesShieldHull: true),

        new BossSpec(
            Id: "clatterkin",
            NameEn: "Clatterkin", NameDe: "Klapperknirps",
            ArenaEn: "Great Kitchen", ArenaDe: "Große Küche",
            TrapKind: "BellNet", TrapEn: "Bell Net", TrapDe: "Glockennetz",
            AccentHex: "#f59e0b", FloorTex: "floor_kitchen.jpg", BackdropImg: "bg_kitchen.jpg", SigilChar: "C",
            SkyTopHex: "#1c1224", SkyBottomHex: "#36222c",
            BaseHp: 14,
            HasCarveBarrier: true, HasGlassPane: false, SlipperyFloor: false,
            HasBells: false, HasMovingBooks: false, HasStealthDecoys: false,
            HasValves: false, UsesMetaballs: false, UsesShieldHull: true),

        new BossSpec(
            Id: "hushmire",
            NameEn: "Hushmire", NameDe: "Stillmoor",
            ArenaEn: "Glass Conservatory", ArenaDe: "Wintergarten",
            TrapKind: "PrismLight", TrapEn: "Prism Light", TrapDe: "Prismen-Lichtfalle",
            AccentHex: "#c084fc", FloorTex: "floor_conservatory.jpg", BackdropImg: "bg_conservatory.jpg", SigilChar: "H",
            SkyTopHex: "#0c1d21", SkyBottomHex: "#1a3834",
            BaseHp: 14,
            HasCarveBarrier: false, HasGlassPane: true, SlipperyFloor: false,
            HasBells: false, HasMovingBooks: false, HasStealthDecoys: true,
            HasValves: false, UsesMetaballs: true, UsesShieldHull: false),

        new BossSpec(
            Id: "inkwell",
            NameEn: "Inkwell", NameDe: "Tintenfeder",
            ArenaEn: "Tower Library", ArenaDe: "Turmbibliothek",
            TrapKind: "PrismLight", TrapEn: "Prism Light", TrapDe: "Prismen-Lichtfalle",
            AccentHex: "#818cf8", FloorTex: "floor_library.jpg", BackdropImg: "bg_library.jpg", SigilChar: "I",
            SkyTopHex: "#140e24", SkyBottomHex: "#2d1d3c",
            BaseHp: 15,
            HasCarveBarrier: false, HasGlassPane: false, SlipperyFloor: false,
            HasBells: false, HasMovingBooks: true, HasStealthDecoys: false,
            HasValves: false, UsesMetaballs: true, UsesShieldHull: false),

        new BossSpec(
            Id: "emberwisp",
            NameEn: "Emberwisp", NameDe: "Glutfunke",
            ArenaEn: "Boiler Cellar", ArenaDe: "Heizkeller",
            TrapKind: "ChimeJar", TrapEn: "Chime Jar", TrapDe: "Klangglas",
            AccentHex: "#fb923c", FloorTex: "floor_wood.jpg", BackdropImg: "bg_boiler.jpg", SigilChar: "E",
            SkyTopHex: "#1c0e10", SkyBottomHex: "#3b1c18",
            BaseHp: 16,
            HasCarveBarrier: true, HasGlassPane: true, SlipperyFloor: false,
            HasBells: false, HasMovingBooks: false, HasStealthDecoys: false,
            HasValves: true, UsesMetaballs: true, UsesShieldHull: true),

        new BossSpec(
            Id: "collector",
            NameEn: "The Collector", NameDe: "Der Sammler",
            ArenaEn: "Grand Belfry", ArenaDe: "Großer Glockenturm",
            TrapKind: "BellNet", TrapEn: "Bell Net", TrapDe: "Glockennetz",
            AccentHex: "#fde047", FloorTex: "floor_stone.jpg", BackdropImg: "bg_belfry.jpg", SigilChar: "K",
            SkyTopHex: "#0f1028", SkyBottomHex: "#2a2352",
            BaseHp: 20,
            HasCarveBarrier: true, HasGlassPane: true, SlipperyFloor: false,
            HasBells: true, HasMovingBooks: true, HasStealthDecoys: true,
            HasValves: true, UsesMetaballs: true, UsesShieldHull: true)
    };

    public static BossSpec Get(string? id)
    {
        if (!string.IsNullOrWhiteSpace(id))
        {
            for (int i = 0; i < All.Count; i++)
            {
                if (string.Equals(All[i].Id, id, StringComparison.OrdinalIgnoreCase))
                    return All[i];
            }
        }
        return All[0];
    }
}
