namespace LanternLane.Core.Simulation;

public enum GameLanguage
{
    En,
    De
}

/// <summary>
/// Centralized EN/DE display strings for Lantern Lane so the simulation logic and IDs
/// stay language-independent while every player-visible label can switch live.
/// </summary>
public static class GameText
{
    public static GameLanguage Parse(string? code) =>
        string.Equals(code?.Trim(), "de", StringComparison.OrdinalIgnoreCase)
            ? GameLanguage.De
            : GameLanguage.En;

    public static string Code(GameLanguage lang) => lang == GameLanguage.De ? "de" : "en";

    public static string ClueName(ClueType clue, GameLanguage lang) => lang == GameLanguage.De
        ? clue switch
        {
            ClueType.UvRunes => "UV-Runen",
            ClueType.FreezingBreath => "Eisiger Atem",
            ClueType.EmfSpike => "EMF-Stufe 5",
            ClueType.FlourTrail => "Mehl- / Salzspur",
            ClueType.AcousticEcho => "Akustisches Echo",
            _ => clue.ToString()
        }
        : clue switch
        {
            ClueType.UvRunes => "UV Runes",
            ClueType.FreezingBreath => "Freezing Breath",
            ClueType.EmfSpike => "EMF Level 5",
            ClueType.FlourTrail => "Flour / Salt Trail",
            ClueType.AcousticEcho => "Acoustic Echo",
            _ => clue.ToString()
        };

    public static string TrapName(TrapKind kind, GameLanguage lang) => lang == GameLanguage.De
        ? kind switch
        {
            TrapKind.BellNet => "Glockennetz",
            TrapKind.PrismLight => "Prismen-Lichtfalle",
            TrapKind.ChimeJar => "Klangglas",
            _ => kind.ToString()
        }
        : kind switch
        {
            TrapKind.BellNet => "Bell-Net Trap",
            TrapKind.PrismLight => "Prism Light Trap",
            TrapKind.ChimeJar => "Chime Jar",
            _ => kind.ToString()
        };

    public static string TrapInPhrase(TrapKind kind, GameLanguage lang) => lang == GameLanguage.De
        ? kind switch
        {
            TrapKind.BellNet => "im Glockennetz",
            TrapKind.PrismLight => "in der Prismen-Lichtfalle",
            TrapKind.ChimeJar => "im Klangglas",
            _ => $"in {TrapName(kind, lang)}"
        }
        : $"in the {TrapName(kind, lang)}";

    public static string GhostName(GhostArchetype ghost, GameLanguage lang) => lang == GameLanguage.De
        ? ghost.Id switch
        {
            "dustwick" => "Staubwicht",
            "hushmire" => "Stillmoor",
            "clatterkin" => "Klapperknirps",
            "frostbell" => "Frostglock",
            "inkwell" => "Tintenfeder",
            "emberwisp" => "Glutfunke",
            _ => ghost.Name
        }
        : ghost.Name;

    public static string GhostPersonality(GhostArchetype ghost, GameLanguage lang) => lang == GameLanguage.De
        ? ghost.Id switch
        {
            "dustwick" => "Schwebender Papierlaternen-Geist",
            "hushmire" => "Lichtscheuer Schattengeist",
            "clatterkin" => "Lauter Unfug-Geist",
            "frostbell" => "Eisiger Dachboden-Klanggeist",
            "inkwell" => "Bücherliebender Bibliotheksschatten",
            "emberwisp" => "Unruhiger Laternenfunke",
            _ => ghost.Personality
        }
        : ghost.Personality;

    public static string PlayerName(PlayerRole role, GameLanguage lang) => lang == GameLanguage.De
        ? (role == PlayerRole.Lighter ? "Leuchter" : "Tüftler")
        : (role == PlayerRole.Lighter ? "Lighter" : "Tinkerer");

    public static string FloorName(string floorName, GameLanguage lang) => lang == GameLanguage.De
        ? floorName switch
        {
            "Lantern Lane Manor (8 Rooms)" => "Villa Laternenweg (8 Räume)",
            "Lantern Lane Manor" => "Villa Laternenweg",
            "Lantern Lane No. 14" => "Laternenweg Nr. 14",
            _ => floorName
        }
        : floorName;

    public static string RoomName(string id, string fallback, GameLanguage lang) => lang == GameLanguage.De
        ? id switch
        {
            "hallway" => "Eingangshalle",
            "parlor" => "Salon",
            "kitchen" => "Küche",
            "conservatory" => "Wintergarten",
            "study" => "Arbeitszimmer",
            "attic" => "Dachboden",
            "library" => "Bibliothek",
            "basement" => "Keller",
            _ => fallback
        }
        : fallback;

    public static string DoorLabel(string id, string fallback, GameLanguage lang) => lang == GameLanguage.De
        ? id switch
        {
            "door_hp" => "Salonbogen",
            "door_pk" => "Speisekammertür",
            "door_kc" => "Gartentor",
            "door_hc" => "Glastür",
            "door_cs" => "Arbeitszimmertür",
            "door_hs" => "Flur-Arbeitszimmer-Tür",
            "door_ka" => "Dachbodenluke",
            "door_cl" => "Bibliotheksbogen",
            "door_sb" => "Kellertreppe",
            "door_al" => "Balkentür",
            "secret_lb" => "Geheime Bücherwand",
            "door_hl" => "Bibliothekstür",
            "door_hl_east" => "Ostbogen",
            "door_kp" => "Küchentür",
            "door_ps" => "Arbeitszimmertür",
            _ => fallback
        }
        : fallback;

    public static string HidingSpotLabel(string id, string fallback, GameLanguage lang) => lang == GameLanguage.De
        ? id switch
        {
            "hide_wardrobe" => "Kleiderschrank",
            "hide_under_desk" => "Unterm Schreibtisch",
            "hide_attic_bed" => "Unterm Bett",
            "hide_pantry" => "Speisekammer",
            "hide_bed" => "Unterm Bett",
            _ => fallback
        }
        : fallback;

    public static string MirrorLabel(string id, string fallback, GameLanguage lang) => lang == GameLanguage.De
        ? id switch
        {
            "mirror_parlor" => "Salonspiegel",
            "mirror_cons" => "Wintergartenspiegel",
            "mirror_attic" => "Dachbodenspiegel",
            _ => fallback
        }
        : fallback;

    public static string PaintingLabel(string fallback, GameLanguage lang) =>
        lang == GameLanguage.De ? "Schiefes Porträt" : fallback;

    public static string BookColor(string colorName, GameLanguage lang) => lang == GameLanguage.De
        ? colorName switch
        {
            "Ruby" => "Rubin",
            "Moss" => "Moos",
            "Amber" => "Bernstein",
            _ => colorName
        }
        : colorName;

    public static string BookOrderSymbol(IReadOnlyList<string> order, GameLanguage lang) =>
        string.Join("·", order.Select(c => BookColor(c, lang)[0]));

    public static string BookOrderHint(IReadOnlyList<string> order, GameLanguage lang)
    {
        var names = order.Select(c => BookColor(c, lang));
        return lang == GameLanguage.De
            ? $"Buchreihenfolge: {string.Join(" → ", names)}"
            : $"Book Order: {string.Join(" → ", names)}";
    }

    public static string RuneSymbol(string id, string fallback, IReadOnlyList<string> targetBookOrder, GameLanguage lang)
    {
        if (id == "rune_cons" && targetBookOrder.Count > 0)
            return BookOrderSymbol(targetBookOrder, lang);
        if (lang == GameLanguage.De && id == "rune_study")
            return "CODE";
        return fallback;
    }

    public static string RuneHint(string id, string fallback, IReadOnlyList<string> targetBookOrder, GameLanguage lang)
    {
        if (id == "rune_cons" && targetBookOrder.Count > 0)
            return BookOrderHint(targetBookOrder, lang);
        if (lang == GameLanguage.De)
        {
            return id switch
            {
                "rune_cons" => "Hinweis zur Buchreihenfolge",
                "rune_attic" => "Geisterzeichen",
                "rune_study" => "UV-Riegelschloss",
                _ => fallback
            };
        }
        return fallback;
    }

    public static string ClueDiscovered(ClueType clue, string englishFallback, GameLanguage lang)
    {
        if (lang != GameLanguage.De) return englishFallback;
        return clue switch
        {
            ClueType.FlourTrail => "Beweis: Mehl- / Salzspur!",
            ClueType.UvRunes => "Beweis: UV-Runen entdeckt!",
            ClueType.FreezingBreath => "Beweis: Eisiger Atem!",
            ClueType.EmfSpike => "Beweis: EMF-Stufe 5!",
            ClueType.AcousticEcho => "Beweis: Akustisches Echo!",
            _ => englishFallback
        };
    }
}
