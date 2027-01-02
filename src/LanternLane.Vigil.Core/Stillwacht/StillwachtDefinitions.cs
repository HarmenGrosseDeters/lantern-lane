namespace LanternLane.Vigil.Core.Stillwacht;

public enum StillwachtScreen
{
    Select,
    Map,
    Combat,
    Reward,
    Talent,
    Mod,
    Quirk,
    Shop,
    Camp,
    Sabotage,
    Event,
    Victory,
    Defeat
}

public enum WeaponTarget
{
    Enemy,
    All,
    Self
}

public enum MapNodeKind
{
    Combat,
    Elite,
    Event,
    Shop,
    Camp,
    Sabotage,
    Boss,
    Warehouse,
    BlackMarket
}

public enum MapNodeStatus
{
    Calm,
    Patrol,
    Locked,
    Alert
}

public enum EnemyIntentKind
{
    Single,
    Aoe,
    Alarm,
    Rally,
    Surprised,
    SabotagedBell
}

public enum StillwachtVisualEventKind
{
    HeroAttack,
    EnemyAttack,
    PropTrigger,
    Reaction,
    Knockback,
    ChainIgnite,
    FriendlyFire,
    Spillover,
    Alarm,
    Dodge,
    Block,
    Swap,
    FloatText,
    SoundHint
}

public sealed record VenueDef(
    string Id,
    string Name,
    string Subtitle,
    int Act,
    bool IsBoss,
    bool IsIndoor);

public sealed record HeroDef(
    string Id,
    string Name,
    string Role,
    string AccentHex,
    int MaxHp,
    int Armor,
    string Upside,
    string Downside,
    string[] StartWeapons,
    string PassiveId);

public sealed record WeaponDef(
    string Id,
    string Name,
    int Cost,
    int Ap,
    int Noise,
    WeaponTarget Target,
    int Dmg,
    string[] Tags,
    string Desc,
    int BlockSelf = 0,
    int BlockParty = 0,
    int HealParty = 0,
    int DodgeSelf = 0,
    int DodgeBack = 0,
    int Bleed = 0,
    int Burn = 0,
    bool Oil = false,
    bool Mark = false,
    bool Stun = false,
    bool Pierce = false,
    bool BlackMarket = false);

public sealed record WeaponModDef(
    string Id,
    string Name,
    string Desc,
    string? AddTag = null,
    bool AddOil = false,
    bool AddMark = false,
    int NoiseDelta = 0,
    bool NeedsTarget = false,
    bool NeedsDmg = false,
    bool NeedsLoud = false);

public sealed record RelicDef(
    string Id,
    string Name,
    int Cost,
    string Desc,
    bool BlackMarket = false);

public sealed record TalentDef(
    string Id,
    string Name,
    string Desc);

public sealed record AlleyPropDef(
    string Id,
    string Code,
    string Name,
    string Desc);

public sealed record QuirkDef(
    string Id,
    string Name,
    string Upside,
    string Downside);

public sealed record SabotageChoiceDef(
    string Label,
    Func<StillwachtEngine, bool>? CanPick,
    Func<StillwachtEngine, string> Execute);

public sealed record SabotageDef(
    string Id,
    int Act,
    string ShortLabel,
    string Badge,
    string Title,
    string BossEffect,
    string Text,
    SabotageChoiceDef[] Choices);

public sealed record EventChoiceDef(
    string Label,
    Func<StillwachtEngine, string?> Execute);

public sealed record EventDef(
    string Id,
    string Title,
    string Text,
    EventChoiceDef[] Choices);

public sealed record EnemyArchetypeDef(
    string Kind,
    string Name,
    int Hp,
    int Atk,
    int Armor,
    bool IsBoss,
    string ColorHex,
    string[] Pattern);

/// <summary>
/// Canonical Stillwacht Revision 5 data tables (zero third-party names, clean German UI text without emoji dependency).
/// </summary>
public static class StillwachtCatalog
{
    public static readonly string[] PositionNames = ["Front", "Mitte", "Back"];

    public static readonly (string Name, string Desc)[] PositionPassives =
    [
        ("Schildwall", "+9 Block (Glöckner +13), fängt 1 Angriff ab -> blockt ein Treffer: Wucht-Ladung (+5 & 0 Lärm)!"),
        ("Schalldämpfer", "-1 Lärm (Aschenhexe -2, über Uhr-Boden & < 8) + markiert Ziel -> bei Senkung +4 Block!"),
        ("Ausweichschritt", "+1 Ausweichen (max. 2) & +2 HP -> bei Ausweichen: markiert Angreifer & +1 AP nächste Runde!")
    ];

    public static readonly IReadOnlyList<HeroDef> Heroes =
    [
        new("bellringer", "Der Glöckner", "Schildwall & Wucht", "#7aa8d4", 68, 2,
            "Front-Schildwall gibt +4 Extra-Block (13 statt 9)",
            "Glockenhammer macht +4 Lärm",
            ["muted_bash", "bell_hammer"], "iron_front"),
        new("nightblade", "Nachtklinge", "Lautloser Meuchelmord", "#c96862", 48, 0,
            "+4 Extraschaden bei jeder Meuchelschlag-Reaktion",
            "Wenig HP (48), braucht Markierungen oder Ausweichen",
            ["shadow_dagger", "smoke_vial"], "assassin"),
        new("ashwitch", "Aschenhexe", "Öl, Stichflamme & Dämpfer", "#e88b43", 46, 0,
            "Mitte-Schalldämpfer senkt Lärm um -2 statt -1",
            "Geringe HP, Feuer-Reaktion macht +2 Lärm",
            ["oil_flask", "ember_spark"], "hush_mid"),
        new("reaper", "Blutschnitter", "Blutung & Stilles Knebeln", "#d9534f", 56, 0,
            "Heilt +2 HP, wann immer ein Gegner durch Blutung leidet",
            "Braucht Blutung oder Markiert zum lautlosen Knebeln",
            ["silent_sickle", "garrote_cord"], "blood_mend"),
        new("scout", "Laternenjäger", "Markieren & Präzisionsbolzen", "#6ec488", 50, 0,
            "Startet jeden Kampf mit 1x sicherem Ausweichen",
            "Keine Rüstung, anfällig gegen Fackelträger & Fläche",
            ["spotter_lens", "silver_bolt"], "swift_start"),
        new("gunner", "Pulverschütze", "Kalkulierter Knall & Zünder", "#e0b85a", 54, 1,
            "Erste laute Waffe/Kampf -1 Lärm; eigene Reaktionen -1 Lärm; Pistole zählt als Feuer",
            "Schwarzpulver schlägt schnell auf die Lärm-Leiste",
            ["lead_pistol", "cloak_feint"], "muffled_shot")
    ];

    public static readonly IReadOnlyList<WeaponDef> Weapons =
    [
        new("muted_bash", "Stummer Stoß", 18, 1, 0, WeaponTarget.Enemy, 6, ["heavy"],
            "6 Schaden, +6 Block. Auf Öl: AUSGERUTSCHT (-1 Rüst., Rückstoß, legt Markiert)!", BlockSelf: 6),
        new("bell_hammer", "Glockenhammer", 24, 1, 4, WeaponTarget.Enemy, 13, ["heavy", "loud"],
            "Notfallknopf: 13 Schaden & BETÄUBT sofort — aber +4 Lärm!", Stun: true),
        new("shadow_dagger", "Schattendolch", 18, 1, 0, WeaponTarget.Enemy, 7, ["precise"],
            "0 Lärm. Auf Markiert: MEUCHELSCHLAG (2x, hinterlässt 3 Blutung)!"),
        new("smoke_vial", "Rauchkapsel", 20, 1, -2, WeaponTarget.Self, 0, ["quiet"],
            "-2 Lärm (über Uhr-Boden & < 8), +3 Party-Block & +1 Ausweichen für Back.", BlockParty: 3, DodgeBack: 1),
        new("oil_flask", "Ölphiole", 18, 1, 0, WeaponTarget.Enemy, 3, ["quiet"],
            "0 Lärm. 3 Schaden & tränkt Ziel mit Öl (Start für 3-Helden-Kette!).", Oil: true),
        new("ember_spark", "Aschenfunke", 20, 1, 2, WeaponTarget.Enemy, 7, ["fire"],
            "7 Schaden + 2 Brand. Auf Öl: STICHFLAMME (+9/+5 alle, +2 Lärm)!", Burn: 2),
        new("silent_sickle", "Stille Sichel", 18, 1, 1, WeaponTarget.Enemy, 5, ["precise"],
            "5 Schaden + 4 Blutung. Löst auf Markiert auch Meuchelschlag aus.", Bleed: 4),
        new("garrote_cord", "Würgeseil", 20, 1, 0, WeaponTarget.Enemy, 5, ["gag"],
            "0 Lärm. Auf Blutung oder Markiert: VERSTUMMT Gegner lautlos!"),
        new("spotter_lens", "Späherlinse", 18, 1, 0, WeaponTarget.Enemy, 4, ["quiet"],
            "0 Lärm. 4 Schaden, legt Markiert & +1 Ausweichen.", Mark: true, DodgeSelf: 1),
        new("silver_bolt", "Silberbolzen", 20, 1, 1, WeaponTarget.Enemy, 8, ["precise"],
            "Durchbricht Block & Rüstung. Auf Markiert: MEUCHELSCHLAG (2x + 3 Blutung)!", Pierce: true),
        new("lead_pistol", "Bleipistole", 22, 1, 3, WeaponTarget.Enemy, 14, ["fire", "loud"],
            "14 Schaden, durchbricht Block/Rüst., zählt als Feuer (zündet Öl!) — +3 Lärm.", Pierce: true),
        new("cloak_feint", "Mantelstich", 18, 1, 0, WeaponTarget.Enemy, 5, ["quiet", "precise"],
            "0 Lärm. 5 Schaden, +4 Block & +1 Ausweichen (löst auf Markiert Meuchelschlag aus).", BlockSelf: 4, DodgeSelf: 1),
        new("ash_salt", "Salzasche", 22, 1, 0, WeaponTarget.Enemy, 5, ["gag"],
            "0 Lärm. 5 Schaden + 2 Blutung. Knebelt blutende/markierte Ziele lautlos!", Bleed: 2),
        new("oil_censer", "Ölschwenker", 24, 1, 1, WeaponTarget.All, 3, ["quiet"],
            "3 Schaden & legt Öl auf ALLE Gegner (trifft auch gedeckte Späher).", Oil: true),
        new("thunder_bomb", "Donnerbombe", 30, 1, 4, WeaponTarget.All, 10, ["fire", "loud"],
            "10 Feuerschaden & BETÄUBT alle — aber +4 Lärm!", Stun: true),
        new("needle_fan", "Nadelwurf", 22, 1, 0, WeaponTarget.All, 4, ["quiet"],
            "0 Lärm. 4 Schaden & +3 Blutung an ALLE Gegner.", Bleed: 3),
        new("lantern_ward", "Wacht-Schild", 22, 1, 0, WeaponTarget.Self, 0, ["quiet"],
            "0 Lärm. +8 Block & +3 HP für die ganze Gruppe.", BlockParty: 8, HealParty: 3),
        new("heavy_cleaver", "Stiller Schlägel", 24, 1, 1, WeaponTarget.Enemy, 9, ["heavy"],
            "9 Schaden. Auf Öl: AUSGERUTSCHT (-1 Rüst., Rückstoß, legt Markiert)!"),
        new("hand_cannon", "Kanonenrohr", 34, 1, 4, WeaponTarget.Enemy, 22, ["fire", "heavy", "loud"],
            "Schwarzmarkt: 22 Schaden (Feuer+Wucht, ignoriert Block/Rüst.) — +4 Lärm!", Pierce: true, BlackMarket: true),
        new("shrapnel_mine", "Schrapnell-Mine", 36, 1, 4, WeaponTarget.All, 13, ["fire", "loud"],
            "Schwarzmarkt: 13 Feuerschaden + 4 Blutung an ALLE — +4 Lärm!", Bleed: 4, BlackMarket: true)
    ];

    public static readonly IReadOnlyList<WeaponModDef> WeaponMods =
    [
        new("mod_oil", "Öl-Beschichtung", "Legt zusätzlich Öl aufs Ziel.", AddOil: true, NeedsTarget: true),
        new("mod_gag", "Knebel-Haken", "Erhält Tag 'gag' (knebelt Blutung/Markiert lautlos).", AddTag: "gag", NeedsTarget: true),
        new("mod_precise", "Schattenschliff", "Erhält Tag 'precise' (Meuchelschlag 2x auf Markiert).", AddTag: "precise", NeedsDmg: true),
        new("mod_heavy", "Bleikern", "Erhält Tag 'heavy' (Ausgerutscht & Rückstoß auf Öl).", AddTag: "heavy", NeedsDmg: true),
        new("mod_mark", "Späher-Kerbe", "Legt zusätzlich Markiert aufs Ziel.", AddMark: true, NeedsTarget: true),
        new("mod_muffle", "Filz-Dämpfer", "Dauerhaft -1 Lärm auf diese Waffe.", NoiseDelta: -1, NeedsLoud: true)
    ];

    public static readonly IReadOnlyList<RelicDef> Relics =
    [
        new("oil_blade", "Öl-Klinge", 28, "Ketten-Umbau: Meuchelschlag hinterlässt zusätzlich Öl!"),
        new("shadow_spark", "Schattenfunke", 28, "Ketten-Umbau: Stichflamme legt Markiert auf alle Nebenziele!"),
        new("velvet_boots", "Samtstiefel", 26, "Erster Angriff jedes Kampfes erzeugt 0 Lärm."),
        new("shadow_ink", "Schattentinte", 28, "Meuchelschlag macht 2,5x statt 2x Schaden."),
        new("damp_cloak", "Filzumhang", 26, "Alle passiven Platz-Aktionen geben zusätzlich +3 Block."),
        new("oil_lamp", "Brennöl-Flakon", 28, "Stichflamme macht +5 Extraschaden und -1 Lärm."),
        new("night_watch", "Nachtspiegel", 30, "Passiver Back-Ausweichschritt gibt auch Mitte +1 Ausweichen."),
        new("hush_bell", "Stumme Glocke", 28, "Wenn du einen Gegner lautlos verstummst, sinkt Lärm um -2."),
        new("iron_buckler", "Stahlbeschlag", 24, "+2 Rüstung für den Front-Helden im Kampf."),
        new("blood_vial", "Sanguin-Phiole", 26, "Blutung verursacht +2 Extraschaden pro Runde."),
        new("ambush_horn", "Schleich-Kompass", 30, "Bei Hinterhalt starten alle Gegner bereits mit Markiert."),
        new("powder_wadding", "Pulver-Watte", 28, "Alle lauten Waffen machen -1 Lärm (mind. 1)."),
        new("bm_shockwave", "Schockwelle", 32, "Schwarzmarkt: Bei Lärm >= 8 betäubt jeder Kill sofort einen Nachbarn!", BlackMarket: true),
        new("bm_iron_nerves", "Glocken-Trotz", 32, "Schwarzmarkt: Bei Lärm >= 8 erhält die Party jede Runde +4 Block & +3 Waffenschaden!", BlackMarket: true)
    ];

    public static readonly IReadOnlyList<TalentDef> Talents =
    [
        new("t_chain_amp", "Kettenmeister", "Ab der zweiten Reaktion derselben Runde: +6 Extraschaden & 0 Extra-Lärm!"),
        new("t_chain_hush", "Kettenschweigen", "Verstummt senkt Lärm um -2 und überträgt +3 Blutung auf einen Nachbarn!"),
        new("t_brand_bash", "Brandwucht", "Ausgerutscht auf brennendem Ziel verdoppelt Brand & stößt +6 Schaden auf Nachbarn!"),
        new("t_quiet_heal", "Atem der Stille", "Bei Lärm <= 3 zur Lärm-Prüfung heilt jeder Held +3 HP."),
        new("t_mark_start", "Späher-Blick", "Zu Beginn jedes Kampfes ist der vorderste Gegner bereits Markiert."),
        new("t_front_thorns", "Dornenschildwall", "Hält Front passiv Schildwall, erleidet jeder Angreifer 6 Gegenschaden."),
        new("t_gag_dmg", "Kehlgriff", "Lautloses Verstummen verursacht sofort +8 Extraschaden."),
        new("t_slip_bleed", "Öl in der Wunde", "Ausgerutscht (Öl+Wucht) legt zusätzlich +4 Blutung auf das Ziel."),
        new("t_swap_block", "Schneller Wechsel", "Plätze tauschen im Kampf gibt beiden Helden +6 Block."),
        new("t_calm_road", "Spuren verwischen", "Jeder Sieg senkt die Stadt-Unruhe auf der Karte um 1 zusätzlich."),
        new("t_dodge_bleed", "Schattenstich", "Weicht ein Held sicher aus, erleidet der Angreifer 5 Schaden & +3 Blutung.")
    ];

    public static readonly IReadOnlyList<AlleyPropDef> AlleyProps =
    [
        new("prop_tar", "FASS", "Teerfass",
            "Treffer tränkt ALLE Gegner mit Öl. Feuer-Treffer sprengt sofortige Ketten-Stichflamme (+9/+3 Brand alle, +2 Lärm)!"),
        new("prop_lantern", "LATERNE", "Lockere Hängelaterne",
            "Stürzt bei Lärm >= 4 oder direktem Treffer auf den vordersten Gegner: 10 Schaden, 3 Brand & Betäubt!"),
        new("prop_rats", "KÄFIG", "Rattenkäfig",
            "Öffnet sich bei Treffer oder lauter Aktion (>= 3 Lärm): beißt jede Runde die schwächste Einheit (Gegner ODER Held!) für 6 + 3 Blutung."),
        new("prop_steam", "VENTIL", "Dampfventil",
            "Treffer hüllt die Gasse in Dampf: +1 Ausweichen für alle Helden, löscht alle Brände & erlischt Fackelträger!")
    ];

    public static readonly IReadOnlyList<QuirkDef> Quirks =
    [
        new("q_echo", "Glocken-Echo",
            "Reaktionen dieses Helden wirken doppelt (+Bonusschaden & Doppeleffekt)",
            "Jede ausgelöste Reaktion erzeugt +2 Extra-Lärm"),
        new("q_twitch", "Nervöser Abzug",
            "Feuert gratis 7 Schaden auf jeden Gegner, der Alarm/Sammelruf startet",
            "Jeder Reflex-Schuss erzeugt +1 Extra-Lärm"),
        new("q_oilhands", "Ölfinger",
            "Jeder Angriff tränkt Ziel UND nächsten Gegner rechts mit Öl",
            "Angriffe ohne Reaktion erzeugen +1 Extra-Lärm"),
        new("q_pyro_swap", "Brennende Spur",
            "Tausch geht 2x/Kampf: 4 Schaden + 3 Brand an ALLE (zündet Öl!)",
            "Beide getauschten Helden verlieren je 3 HP")
    ];

    public static readonly IReadOnlyDictionary<string, EnemyArchetypeDef> EnemyArchetypes =
        new Dictionary<string, EnemyArchetypeDef>(StringComparer.Ordinal)
        {
            ["scout"] = new("scout", "Gassenspäher", 17, 7, 0, false, "#e6b85c", ["front", "alarm", "front"]),
            ["hound"] = new("hound", "Wachhund", 18, 9, 0, false, "#c96862", ["bleed_front", "bark", "bleed_front"]),
            ["guard"] = new("guard", "Stadtwächter", 28, 11, 3, false, "#8db8de", ["front_guard", "front", "front_guard"]),
            ["crossbow"] = new("crossbow", "Armbrustschütze", 19, 11, 0, false, "#d98a4e", ["back", "mid", "back"]),
            ["torch"] = new("torch", "Fackelträger", 22, 9, 1, false, "#f09448", ["front", "aoe", "front"]),
            ["ringer"] = new("ringer", "Glockenläuter", 30, 10, 2, false, "#c49ae8", ["front", "bell_alarm", "aoe"]),
            ["boss1"] = new("boss1", "Wachthauptmann", 94, 16, 3, true, "#ffd166", ["front_guard", "rally", "aoe"]),
            ["boss2"] = new("boss2", "Hoher Glöckner", 136, 19, 3, true, "#ff7c70", ["aoe", "bell_alarm", "back"])
        };

    public static readonly IReadOnlyDictionary<string, SabotageDef> Sabotages =
        new Dictionary<string, SabotageDef>(StringComparer.Ordinal)
        {
            ["sab_horn"] = new("sab_horn", 1, "Sammelhorn", "Sammelhorn verstopft",
                "Sabotage: Das Sammelhorn des Hauptmanns",
                "Wachthauptmann kann bei SAMMELRUF keinen Späher rufen & erzeugt 0 Alarm-Lärm!",
                "Im Wachhaus liegt das Messinghorn des Wachthauptmanns auf einem Eichentisch. Zwei Wachen wechseln gleich die Schicht.",
                [
                    new("Lautlos mit Wachs verstopfen (-12 Gold -> Boss-Sabotage ohne Unruhe)",
                        e => e.State.Gold >= 12,
                        e => { e.State.Gold -= 12; e.AddActSabotage("sab_horn"); return "Sabotage geglückt! Das Sammelhorn ist stumm — der Wachthauptmann kann keine Verstärkung mehr rufen!"; }),
                    new("Horn gewaltsam zerschlagen (gratis, +2 Stadt-Unruhe -> Boss-Sabotage)",
                        null,
                        e => { e.State.Unrest = Math.Min(6, e.State.Unrest + 2); e.AddActSabotage("sab_horn"); return "Ein dumpfer Schlag (+2 Unruhe) — das Sammelhorn ist zerbeult! Der Boss ruft keine Späher mehr."; }),
                    new("Nur ausspähen (+14 Gold & Hinterhalt für nächsten Kampf)",
                        null,
                        e => { e.State.Gold += 14; e.State.NextAmbush = true; return "Ihr meidet das Risiko, nehmt +14 Gold mit und sichert euch einen Hinterhalt."; })
                ]),
            ["sab_armory"] = new("sab_armory", 1, "Rüstkammer", "Rüstkammer sabotiert",
                "Sabotage: Die Rüstkammer des Hauptmanns",
                "Wachthauptmann startet mit 0 Rüstung (max. 1) und in Öl getränkt!",
                "Hinter einer Seitentür hängt der schwere Brustpanzer des Wachthauptmanns neben Fässern voll Lampenöl.",
                [
                    new("Riemen anätzen & Ölfass lösen (-12 Gold -> Boss-Sabotage ohne Unruhe)",
                        e => e.State.Gold >= 12,
                        e => { e.State.Gold -= 12; e.AddActSabotage("sab_armory"); return "Sabotage geglückt! Der Wachthauptmann tritt ohne Rüstung (0/1) und voller Öl an!"; }),
                    new("Schloss aufstemmen & Panzer beschädigen (gratis, +2 Unruhe -> Boss-Sabotage)",
                        null,
                        e => { e.State.Unrest = Math.Min(6, e.State.Unrest + 2); e.AddActSabotage("sab_armory"); return "Metall klirrt (+2 Unruhe), doch der Panzer ist unbrauchbar — der Boss startet mit 0 Rüstung & Öl!"; }),
                    new("Vorräte mitnehmen (+14 Gold & +8 HP für alle)",
                        null,
                        e => { e.State.Gold += 14; e.HealPartyFlat(8); return "Ihr bedient euch an der Vorratskiste (+14 Gold & +8 HP für alle)."; })
                ]),
            ["sab_bellrope"] = new("sab_bellrope", 2, "Glockenseil", "Glockenseil gekappt",
                "Sabotage: Das Hauptseil der Sturmglocke",
                "Hoher Glöckner: STURMGLOCKE gibt 0 Lärm & 0 Team-Block; Lärm-Uhr startet 2 Runden später!",
                "Im engen Zwischenboden des Glockenturms läuft das dicke Hanfseil direkt zur großen Sturmglocke hinauf.",
                [
                    new("Seil lautlos ansägen (gratis bei Unruhe <= 2, sonst -16 Gold -> Boss-Sabotage)",
                        e => e.State.Unrest <= 2 || e.State.Gold >= 16,
                        e => { int cost = e.State.Unrest <= 2 ? 0 : 16; e.State.Gold -= cost; e.AddActSabotage("sab_bellrope"); return "Sabotage geglückt! Das Glockenseil ist gekappt — der Hohe Glöckner kann keinen Glockensturm mehr läuten!"; }),
                    new("Seil mit Gewalt durchhauen (gratis, +2 Stadt-Unruhe -> Boss-Sabotage)",
                        null,
                        e => { e.State.Unrest = Math.Min(6, e.State.Unrest + 2); e.AddActSabotage("sab_bellrope"); return "Das Seil peitscht gegen die Mauer (+2 Unruhe), aber die Sturmglocke bleibt stumm!"; }),
                    new("Turmkasse plündern (+18 Gold & +10 HP für alle)",
                        null,
                        e => { e.State.Gold += 18; e.HealPartyFlat(10); return "Ihr lasst das Seil hängen und nehmt +18 Gold sowie Verbandszeug (+10 HP) mit."; })
                ]),
            ["sab_torches"] = new("sab_torches", 2, "Fackelöl", "Fackelöl verwässert",
                "Sabotage: Das Fackel-Depot im Glockenturm",
                "Fackelträger-Begleitung erloschen (-40% HP, kein Lichtkegel); Boss-Immunität 3 Runden aus & startet mit Öl!",
                "Im Vorhof des Glockenturms stehen die Fackelkörbe und Salböle für das Gefolge des Hohen Glöckners.",
                [
                    new("Fässer still verwässern (gratis bei Unruhe <= 2, sonst -16 Gold -> Boss-Sabotage)",
                        e => e.State.Unrest <= 2 || e.State.Gold >= 16,
                        e => { int cost = e.State.Unrest <= 2 ? 0 : 16; e.State.Gold -= cost; e.AddActSabotage("sab_torches"); return "Sabotage geglückt! Die Turmfackeln erlöschen und der Hohe Glöckner startet verwirrt & voller Öl!"; }),
                    new("Fackelkörbe umstoßen (gratis, +2 Stadt-Unruhe -> Boss-Sabotage)",
                        null,
                        e => { e.State.Unrest = Math.Min(6, e.State.Unrest + 2); e.AddActSabotage("sab_torches"); return "Rauch steigt auf (+2 Unruhe) — der Fackelträger verliert seinen Lichtkegel und der Boss seine Immunität (3 Runden)!"; }),
                    new("Schmieröl & Proviant mitnehmen (+18 Gold & +10 HP für alle)",
                        null,
                        e => { e.State.Gold += 18; e.HealPartyFlat(10); return "Ihr sichert +18 Gold und +10 HP für die Gruppe."; })
                ])
        };

    public static readonly IReadOnlyList<EventDef> MysteryEvents =
    [
        new("ev_smuggler", "Die Schmuggler-Luke",
            "Unter einem losen Pflasterstein klopft ein Hehler. „Nur für Leute, die keine Stadtwache im Nacken haben.“",
            [
                new("Waren tauschen (benötigt Unruhe <= 2: gratis Relikt!)", e =>
                {
                    if (e.State.Unrest > 2) return "Der Hehler hört Schritte in der Gasse und schlägt die Luke zu (Unruhe zu hoch!).";
                    var r = e.PickUniqueRegularRelic();
                    if (r is not null) { e.State.Relics.Add(r); return $"Der Hehler reicht dir „{r.Name}“ ({r.Desc})."; }
                    e.State.Gold += 30;
                    return "Sein Lager ist leer, er drückt dir +30 Gold in die Hand.";
                }),
                new("Bestechungsgeld zahlen (-18 Gold, Stadt-Unruhe -3)", e =>
                {
                    if (e.State.Gold < 18) return "Nicht genug Gold — ihr zieht weiter.";
                    e.State.Gold -= 18;
                    e.State.Unrest = Math.Max(0, e.State.Unrest - 3);
                    return "Ein paar Münzen lenken die Patrouillen in ein anderes Viertel (Unruhe -3).";
                }),
                new("Leise weiterziehen (+8 HP für alle)", e =>
                {
                    e.HealPartyFlat(8);
                    return "Ihr bleibt im Schatten und versorgt kleine Wunden (+8 HP).";
                })
            ]),
        new("ev_belltower", "Der vergessene Glockenzug",
            "Ein verrostetes Seil hängt aus einem Seitenbogen. Daneben liegt das Bündel eines gefallenen Spähers.",
            [
                new("Seil kappen (nächster Kampf: 0 Start-Lärm & Unruhe -2)", e =>
                {
                    e.State.Unrest = Math.Max(0, e.State.Unrest - 2);
                    e.State.NextSilentBonus = true;
                    return "Der Klöppel fällt dumpf ins Moos. Die nächste Gasse bleibt still (Unruhe -2).";
                }),
                new("Bündel plündern (+28 Gold, aber Stadt-Unruhe +1)", e =>
                {
                    e.State.Gold += 28;
                    e.State.Unrest = Math.Min(6, e.State.Unrest + 1);
                    return "Ein loser Stein klappert — ihr schnappt euch +28 Gold und verschwindet (+1 Unruhe).";
                })
            ]),
        new("ev_tinker", "Die stille Werkstatt",
            "Ein blinder Büchsenmacher sitzt hinter verhangenen Fenstern. „Gib mir eine Klinge — ich feile sie um.“",
            [
                new("Kostenloser Waffen-Umbau (neues Tag/Effekt für eine Waffe!)", e =>
                {
                    e.OpenModPicker(StillwachtScreen.Event);
                    return null;
                }),
                new("Wundsalbe nehmen (+16 HP für alle Helden)", e =>
                {
                    e.HealPartyFlat(16);
                    return "Die Salbe schließt tiefe Schnitte (+16 HP für alle).";
                })
            ]),
        new("ev_lantern_watch", "Der schlafende Laternenwärter",
            "An einer Straßenkreuzung döst ein Laternenwärter neben seiner Ölkiste und einer verschlossenen Pulverkiste.",
            [
                new("Laterne lautlos löschen (Hinterhalt im nächsten Kampf & Unruhe -1)", e =>
                {
                    e.State.NextAmbush = true;
                    e.State.Unrest = Math.Max(0, e.State.Unrest - 1);
                    return "Die Gasse versinkt im Dunkel — ihr startet das nächste Gefecht im Hinterhalt (Unruhe -1).";
                }),
                new("Pulverkiste aufbrechen (+26 Gold, aber Stadt-Unruhe +1)", e =>
                {
                    e.State.Gold += 26;
                    e.State.Unrest = Math.Min(6, e.State.Unrest + 1);
                    return "Das Schloss knirscht, doch ihr entkommt mit +26 Gold (+1 Unruhe).";
                }),
                new("Im Schatten verschnaufen (+12 HP für alle)", e =>
                {
                    e.HealPartyFlat(12);
                    return "Niemand bemerkt euch im Torbogen (+12 HP für alle).";
                })
            ]),
        new("ev_sewer_grate", "Das Kanalgitter",
            "Ein verrosteter Einstieg führt unter den Wachposten hindurch. Unten schimmert eine vergessene Schmuggelkiste.",
            [
                new("Durch die Kloake abkürzen (alle -5 HP, Unruhe -3 & 0 Start-Lärm)", e =>
                {
                    foreach (var h in e.State.Party) h.Hp = Math.Max(1, h.Hp - 5);
                    e.State.Unrest = Math.Max(0, e.State.Unrest - 3);
                    e.State.NextSilentBonus = true;
                    return "Kaltes Brackwasser brennt in den Wunden (-5 HP), doch die Wachen verlieren eure Spur (Unruhe -3, nächster Kampf 0 Lärm).";
                }),
                new("Schmuggelkiste bergen (gratis Relikt, aber Stadt-Unruhe +2)", e =>
                {
                    e.State.Unrest = Math.Min(6, e.State.Unrest + 2);
                    var r = e.PickUniqueRegularRelic();
                    if (r is not null) { e.State.Relics.Add(r); return $"Das Gitter scheppert (+2 Unruhe), aber ihr bergt „{r.Name}“ ({r.Desc})!"; }
                    e.State.Gold += 30;
                    return "Das Gitter scheppert (+2 Unruhe) — in der Kiste liegen +30 Gold.";
                }),
                new("Am Einstieg rasten (+12 Gold & +8 HP für alle)", e =>
                {
                    e.State.Gold += 12;
                    e.HealPartyFlat(8);
                    return "Ihr sammelt verstreute Münzen (+12 Gold) und verbindet Wunden (+8 HP).";
                })
            ]),
        new("ev_deserter", "Der abtrünnige Stadtwächter",
            "Ein erschöpfter Wächter ohne Abzeichen lehnt in einer Nische. „Ich kenne die Wachwechsel — gegen Lohn oder Gnade.“",
            [
                new("Wachplan abkaufen (-16 Gold -> +20 XP & Hinterhalt!)", e =>
                {
                    if (e.State.Gold < 16) return "Nicht genug Gold — der Wächter schüttelt den Kopf.";
                    e.State.Gold -= 16;
                    e.State.NextAmbush = true;
                    e.GrantXp(20);
                    return "Ihr studiert seine Skizzen (+20 XP & Hinterhalt im nächsten Kampf)!";
                }),
                new("Schild-Drill (gratis bei Unruhe <= 1, sonst -20 Gold -> +6 Max-HP für alle)", e =>
                {
                    int cost = e.State.Unrest <= 1 ? 0 : 20;
                    if (e.State.Gold < cost) return "Nicht genug Gold für den Drill — ihr zieht weiter.";
                    e.State.Gold -= cost;
                    foreach (var h in e.State.Party) { h.MaxHp += 6; h.Hp = Math.Min(h.MaxHp, h.Hp + 6); }
                    return $"Er zeigt euch Deckungswinkel der Wache ({(cost > 0 ? "-20 Gold, " : "gratis bei Stille, ")}dauerhaft +6 Max-HP für alle)!";
                }),
                new("Laufen lassen (Unruhe -1 & +10 HP für alle)", e =>
                {
                    e.State.Unrest = Math.Max(0, e.State.Unrest - 1);
                    e.HealPartyFlat(10);
                    return "Er schickt die nächste Streife in die falsche Gasse (Unruhe -1 & +10 HP).";
                })
            ]),
        new("ev_apothecary", "Die Nacht-Apotheke",
            "Hinter einer vernagelten Tür flackert eine Ölfunzel. Gläser voll Blutwurz, Schlafkraut und Schleifharz stehen bereit.",
            [
                new("Blutwurz-Tinktur kaufen (-16 Gold -> +50% Max-HP für alle)", e =>
                {
                    if (e.State.Gold < 16) return "Nicht genug Gold — ihr lasst die Flaschen stehen.";
                    e.State.Gold -= 16;
                    foreach (var h in e.State.Party) h.Hp = Math.Min(h.MaxHp, h.Hp + (int)Math.Round(h.MaxHp * 0.5, MidpointRounding.AwayFromZero));
                    return "Die Tinktur wirkt sofort (+50% Max-HP für alle Helden).";
                }),
                new("Schlafkraut (gratis bei Unruhe <= 2, sonst -10 Gold -> alle Gegner starten Markiert)", e =>
                {
                    int cost = e.State.Unrest <= 2 ? 0 : 10;
                    if (e.State.Gold < cost) return "Nicht genug Gold für das Schlafkraut.";
                    e.State.Gold -= cost;
                    e.State.NextMarkAll = true;
                    return "Ihr verteilt das Kraut am Wachtposten — im nächsten Kampf starten ALLE Gegner mit Markiert!";
                }),
                new("Schleifharz einstecken (Front-Hauptwaffe dauerhaft +2 Schaden, Unruhe +1)", e =>
                {
                    e.State.Unrest = Math.Min(6, e.State.Unrest + 1);
                    var w0 = e.State.Party.Count > 0 && e.State.Party[0].Weapons.Count > 0 ? e.State.Party[0].Weapons[0] : null;
                    if (w0 is not null) w0.BonusDmg += 2;
                    return $"{(w0 is not null ? w0.Def.Name : "Frontwaffe")} geschärft (+2 Grundschaden dauerhaft, +1 Unruhe).";
                })
            ]),
        new("ev_whisper_doctor", "Der Gassen-Kurpfuscher",
            "In einem feuchten Gewölbe bietet ein maskierter Quacksalber fragwürdige Tinkturen an. „Macht dich unberechenbar — mit kleinem Haken.“",
            [
                new("Kostenlose Macke für einen Helden prägen (starker Regelbrecher mit Haken!)", e =>
                {
                    if (!e.State.Party.Any(h => h.QuirkId is null))
                        return "Alle Helden tragen bereits eine Macke — der Kurpfuscher winkt ab.";
                    e.OpenQuirkPicker(StillwachtScreen.Event);
                    return null;
                }),
                new("Aderlass-Handel (alle -5 HP -> +32 Gold & Stadt-Unruhe -1)", e =>
                {
                    foreach (var h in e.State.Party) h.Hp = Math.Max(1, h.Hp - 5);
                    e.State.Gold += 32;
                    e.State.Unrest = Math.Max(0, e.State.Unrest - 1);
                    return "Ihr bezahlt mit ein wenig Blut (-5 HP), erhaltet aber +32 Gold und einen ruhigen Seitenweg (Unruhe -1).";
                }),
                new("Kräutersud trinken (+16 HP für alle Helden)", e =>
                {
                    e.HealPartyFlat(16);
                    return "Bitter, aber wirksam (+16 HP für alle).";
                })
            ])
    ];

    public static readonly IReadOnlyList<VenueDef> Venues =
    [
        new("alley", "Die Laternengasse", "Nasses Kopfsteinpflaster im Laternennebel", 1, false, false),
        new("canal_bridge", "Die Nebelbrücke am Kanal", "Steinerne Uferbögen über schwarzem Wasser", 1, false, false),
        new("market_square", "Der Nachtmarkt am Pranger", "Verlassene Marktstände im feuchten Wind", 1, false, false),
        new("sewer_vault", "Das Schmuggler-Gewölbe", "Feuchte Kellerbögen unter dem Pflaster", 1, false, true),
        new("watchhouse", "Vorhof des Wachhauses", "Befestigtes Torhaus — Sitz des Wachthauptmanns", 1, true, false),
        new("foundry", "Die Alte Glockengießerei", "Glühende Essen unter riesigen Bronzeglocken", 2, false, true),
        new("cloister", "Der Regen-Kreuzgang", "Gotische Spitzbögen im fahlen Mondschein", 2, false, false),
        new("rooftops", "Dächer im Sturmwind", "Hoch über den Türmen der Nachtwache", 2, false, false),
        new("clockworks", "Die Große Uhrenstube", "Knarrendes Messingwerk hinter dem Zifferblatt", 2, false, true),
        new("belfry", "Hof des Glockenturms", "Unter der Sturmglocke — Reich des Hohen Glöckners", 2, true, false)
    ];

    public static HeroDef Hero(string id) => Heroes.First(h => h.Id == id);
    public static WeaponDef Weapon(string id) => Weapons.First(w => w.Id == id);
    public static WeaponModDef Mod(string id) => WeaponMods.First(m => m.Id == id);
    public static RelicDef Relic(string id) => Relics.First(r => r.Id == id);
    public static TalentDef Talent(string id) => Talents.First(t => t.Id == id);
    public static QuirkDef? FindQuirk(string? id) => id is null ? null : Quirks.FirstOrDefault(q => q.Id == id);
    public static VenueDef Venue(string id) => Venues.FirstOrDefault(v => v.Id == id) ?? Venues[0];
    public static IReadOnlyList<VenueDef> ActNonBossVenues(int act) => Venues.Where(v => v.Act == act && !v.IsBoss).ToList();
    public static VenueDef ActBossVenue(int act) => Venues.First(v => v.Act == act && v.IsBoss);
}
