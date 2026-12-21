using g3;

namespace LanternLane.Core.World;

/// <summary>
/// Hand-built procedural villa layouts for Lantern Lane:
/// - CreateLanternLane14(): classic 5-room MVP layout (kept intact for baseline tests).
/// - CreateFullVilla(): expanded 8-room manor with Attic, Library, Basement, mirrors, UV runes,
///   pushable crates, secret book passage, fuse cable puzzle, crooked painting, and battery charger.
/// </summary>
public static class VillaLayout
{
    public const double WorldWidth = 24.0;
    public const double WorldHeight = 16.0;
    public const double WallThickness = 0.4;

    public static FloorPlan CreateLanternLane14()
    {
        const double W = WorldWidth;
        const double H = WorldHeight;
        const double T = WallThickness;

        var rooms = new List<RoomDef>
        {
            new("hallway", "Front Hallway", new RectBox(8.4, 0.4, 23.6, 7.2), "hallway"),
            new("parlor", "Parlor", new RectBox(0.4, 0.4, 8.0, 7.2), "parlor"),
            new("kitchen", "Kitchen", new RectBox(0.4, 7.6, 8.0, 15.6), "kitchen"),
            new("conservatory", "Conservatory", new RectBox(8.4, 7.6, 15.6, 15.6), "conservatory"),
            new("study", "Study", new RectBox(16.0, 7.6, 23.6, 15.6), "study")
        };

        var walls = new List<WallDef>
        {
            new("ext_south", new RectBox(0.0, 0.0, W, T), true),
            new("ext_north", new RectBox(0.0, H - T, W, H), true),
            new("ext_west", new RectBox(0.0, T, T, H - T), true),
            new("ext_east", new RectBox(W - T, T, W, H - T), true),

            new("div_pw_lower", new RectBox(8.0, 0.4, 8.4, 2.8), false),
            new("div_pw_mid", new RectBox(8.0, 5.0, 8.4, 10.6), false),
            new("div_pw_top", new RectBox(8.0, 12.8, 8.4, 15.6), false),

            new("div_cs_lower", new RectBox(15.6, 7.6, 16.0, 10.6), false),
            new("div_cs_top", new RectBox(15.6, 12.8, 16.0, 15.6), false),

            new("div_h_pk_left", new RectBox(0.4, 7.2, 3.1, 7.6), false),
            new("div_h_pk_right", new RectBox(5.3, 7.2, 10.9, 7.6), false),
            new("div_h_mid", new RectBox(13.1, 7.2, 18.7, 7.6), false),
            new("div_h_east", new RectBox(20.9, 7.2, 23.6, 7.6), false)
        };

        var doors = new List<DoorDef>
        {
            new("door_hp", "Parlor Arch", new RectBox(8.0, 2.8, 8.4, 5.0), Barrable: true),
            new("door_pk", "Pantry Door", new RectBox(3.1, 7.2, 5.3, 7.6), Barrable: true),
            new("door_kc", "Garden Gate", new RectBox(8.0, 10.6, 8.4, 12.8), Barrable: true),
            new("door_hc", "Glass Door", new RectBox(10.9, 7.2, 13.1, 7.6), Barrable: true),
            new("door_cs", "Study Door", new RectBox(15.6, 10.6, 16.0, 12.8), Barrable: true),
            new("door_hs", "Hall-Study Door", new RectBox(18.7, 7.2, 20.9, 7.6), Barrable: true)
        };

        var furniture = new List<FurnitureDef>
        {
            new("hall_bench", "bench", new RectBox(20.8, 1.0, 22.8, 2.0), false, false, true),
            new("hall_fern", "planter", new RectBox(9.2, 0.9, 10.1, 1.8), false, false, true),
            new("parlor_table", "table", new RectBox(3.4, 2.4, 5.4, 3.6), false, false, true),
            new("parlor_cabinet", "pillar", new RectBox(6.1, 5.0, 7.1, 6.2), true, true, true),
            new("kitchen_island", "counter", new RectBox(3.4, 11.2, 5.8, 12.7), false, false, true),
            new("kitchen_pantry", "cabinet", new RectBox(0.6, 12.8, 2.0, 14.9), true, true, true),
            new("cons_planter_w", "pillar", new RectBox(10.0, 11.2, 11.2, 12.4), true, true, true),
            new("cons_planter_e", "pillar", new RectBox(12.8, 11.2, 14.0, 12.4), true, true, true),
            new("cons_bench", "bench", new RectBox(10.8, 14.2, 13.2, 15.1), false, false, true),
            new("study_desk", "desk", new RectBox(18.6, 12.0, 21.4, 13.3), false, false, true),
            new("study_bookshelf", "cabinet", new RectBox(22.1, 8.2, 23.3, 10.4), true, true, true)
        };

        var hidingSpots = new List<HidingSpotDef>
        {
            new("hide_wardrobe", "Wardrobe", new RectBox(0.55, 2.2, 1.95, 4.4), new Vector2d(2.45, 3.3)),
            new("hide_under_desk", "Under Desk", new RectBox(19.0, 13.45, 21.0, 14.85), new Vector2d(18.1, 13.9))
        };

        var flourPatches = new List<FlourPatchDef>
        {
            new("flour_main", new RectBox(1.8, 8.2, 6.8, 10.5)),
            new("flour_trail", new RectBox(5.8, 10.5, 7.8, 13.0))
        };

        var patrol = new List<Vector2d>
        {
            new(4.2, 9.3), new(6.8, 11.7), new(12.0, 10.1), new(12.0, 13.4),
            new(17.5, 11.7), new(19.8, 9.5), new(17.5, 11.7), new(12.0, 9.2),
            new(6.8, 11.7), new(4.2, 9.3), new(4.2, 5.4), new(2.8, 3.4), new(4.2, 5.4)
        };

        return new FloorPlan(
            name: "Lantern Lane No. 14",
            width: W,
            height: H,
            walkableBounds: new RectBox(T, T, W - T, H - T),
            safeZone: new RectBox(11.4, 0.8, 19.4, 4.2),
            lighterSpawn: new Vector2d(13.6, 2.5),
            tinkererSpawn: new Vector2d(16.6, 2.5),
            ghostSpawn: new Vector2d(4.2, 9.3),
            recommendedTrapSpot: new Vector2d(18.0, 9.8),
            rooms: rooms,
            walls: walls,
            doors: doors,
            furniture: furniture,
            hidingSpots: hidingSpots,
            flourPatches: flourPatches,
            patrolWaypoints: patrol);
    }

    /// <summary>
    /// Expanded widescreen 8-room manor (34m x 18m, 1.89:1 aspect to fill 16:9 screens):
    /// Hallway, Parlor, Kitchen, Conservatory, Study, Attic, Library (secret wall passage),
    /// and Basement (fuse cable puzzle), richly furnished with clear 2.2m doorways.
    /// </summary>
    public static FloorPlan CreateFullVilla()
    {
        const double W = 34.0;
        const double H = 18.0;
        const double T = 0.4;

        var rooms = new List<RoomDef>
        {
            new("hallway", "Front Hallway", new RectBox(11.6, 0.4, 33.6, 6.0), "hallway"),
            new("parlor", "Parlor", new RectBox(0.4, 0.4, 11.2, 6.0), "parlor"),
            new("kitchen", "Kitchen", new RectBox(0.4, 6.4, 11.2, 11.6), "kitchen"),
            new("conservatory", "Conservatory", new RectBox(11.6, 6.4, 22.4, 11.6), "conservatory"),
            new("study", "Study", new RectBox(22.8, 6.4, 33.6, 11.6), "study"),
            new("attic", "Attic", new RectBox(0.4, 12.0, 11.2, 17.6), "attic"),
            new("library", "Library", new RectBox(11.6, 12.0, 22.4, 17.6), "library"),
            new("basement", "Basement", new RectBox(22.8, 12.0, 33.6, 17.6), "basement")
        };

        var walls = new List<WallDef>
        {
            // Outer shell
            new("ext_south", new RectBox(0.0, 0.0, W, T), true),
            new("ext_north", new RectBox(0.0, H - T, W, H), true),
            new("ext_west", new RectBox(0.0, T, T, H - T), true),
            new("ext_east", new RectBox(W - T, T, W, H - T), true),

            // Vertical divider A (x = 11.2..11.6)
            new("div_a_0", new RectBox(11.2, 0.4, 11.6, 2.1), false),   // gap D_HP: 2.1..4.3
            new("div_a_1", new RectBox(11.2, 4.3, 11.6, 7.9), false),   // gap D_KC: 7.9..10.1
            new("div_a_2", new RectBox(11.2, 10.1, 11.6, 13.7), false), // gap D_AL: 13.7..15.9
            new("div_a_3", new RectBox(11.2, 15.9, 11.6, 17.6), false),

            // Vertical divider B (x = 22.4..22.8, open in Front Hallway!)
            new("div_b_0", new RectBox(22.4, 6.4, 22.8, 7.9), false),   // gap D_CS: 7.9..10.1
            new("div_b_1", new RectBox(22.4, 10.1, 22.8, 13.7), false), // gap SECRET_LB: 13.7..15.9
            new("div_b_2", new RectBox(22.4, 15.9, 22.8, 17.6), false),

            // Horizontal divider 1 (y = 6.0..6.4)
            new("div_h1_0", new RectBox(0.4, 6.0, 4.7, 6.4), false),    // gap D_PK: 4.7..6.9
            new("div_h1_1", new RectBox(6.9, 6.0, 15.9, 6.4), false),   // gap D_HC: 15.9..18.1
            new("div_h1_2", new RectBox(18.1, 6.0, 27.1, 6.4), false),  // gap D_HS: 27.1..29.3
            new("div_h1_3", new RectBox(29.3, 6.0, 33.6, 6.4), false),

            // Horizontal divider 2 (y = 11.6..12.0)
            new("div_h2_0", new RectBox(0.4, 11.6, 4.7, 12.0), false),   // gap D_KA: 4.7..6.9
            new("div_h2_1", new RectBox(6.9, 11.6, 15.9, 12.0), false),  // gap D_CL: 15.9..18.1
            new("div_h2_2", new RectBox(18.1, 11.6, 27.1, 12.0), false), // gap D_SB: 27.1..29.3
            new("div_h2_3", new RectBox(29.3, 11.6, 33.6, 12.0), false)
        };

        var doors = new List<DoorDef>
        {
            new("door_hp", "Parlor Arch", new RectBox(11.2, 2.1, 11.6, 4.3), Barrable: true),
            new("door_pk", "Pantry Door", new RectBox(4.7, 6.0, 6.9, 6.4), Barrable: true),
            new("door_kc", "Garden Gate", new RectBox(11.2, 7.9, 11.6, 10.1), Barrable: true),
            new("door_hc", "Glass Door", new RectBox(15.9, 6.0, 18.1, 6.4), Barrable: true),
            new("door_cs", "Study Door", new RectBox(22.4, 7.9, 22.8, 10.1), Barrable: true),
            new("door_hs", "Hall-Study Door", new RectBox(27.1, 6.0, 29.3, 6.4), Barrable: true, RequiresUvUnlock: true),
            new("door_ka", "Attic Hatch", new RectBox(4.7, 11.6, 6.9, 12.0), Barrable: true),
            new("door_cl", "Library Arch", new RectBox(15.9, 11.6, 18.1, 12.0), Barrable: true),
            new("door_sb", "Cellar Stairs", new RectBox(27.1, 11.6, 29.3, 12.0), Barrable: true),
            new("door_al", "Rafter Door", new RectBox(11.2, 13.7, 11.6, 15.9), Barrable: true),
            new("secret_lb", "Secret Bookcase Wall", new RectBox(22.4, 13.7, 22.8, 15.9), Barrable: false, IsSecret: true)
        };

        var furniture = new List<FurnitureDef>
        {
            // Hallway (spacious foyer; benches tucked flush against south wall facing north)
            new("hall_bench_w", "bench", new RectBox(12.1, 0.55, 14.5, 1.65), false, false, true),
            new("hall_bench", "bench", new RectBox(29.8, 0.55, 32.6, 1.70), false, false, true),
            new("hall_fern", "planter", new RectBox(12.0, 4.45, 13.3, 5.75), false, false, true),
            new("hall_fern_e", "planter", new RectBox(31.9, 4.45, 33.2, 5.75), false, false, true),
            new("hall_globe", "globe", new RectBox(30.4, 2.55, 31.8, 3.95), false, false, true),

            // Parlor (cozy Victorian salon: >= 1.05m clearances around table & seating so doors connect freely)
            new("parlor_sofa", "sofa", new RectBox(4.1, 0.52, 7.0, 1.62), false, false, true),
            new("parlor_table", "table", new RectBox(4.35, 2.68, 6.65, 3.88), false, false, true),
            new("parlor_armchair", "armchair", new RectBox(7.75, 2.68, 8.95, 3.88), false, false, true),
            new("parlor_trunk", "trunk", new RectBox(8.7, 0.52, 10.55, 1.58), false, false, true),
            new("parlor_cabinet", "pillar", new RectBox(9.5, 4.82, 10.75, 5.82), true, true, true),
            new("parlor_fern", "planter", new RectBox(0.7, 4.5, 1.95, 5.75), false, false, true),

            // Kitchen (bustling hearth & pantry: wide open cross-paths connecting Pantry, Attic & Conservatory doors)
            new("kitchen_island", "counter", new RectBox(4.45, 8.25, 6.85, 9.50), false, false, true),
            new("kitchen_stove", "stove", new RectBox(0.55, 6.75, 2.1, 8.3), false, false, true),
            new("kitchen_pantry", "cabinet", new RectBox(0.55, 9.3, 2.0, 11.25), true, true, true),
            new("kitchen_bench", "bench", new RectBox(2.35, 10.58, 4.05, 11.48), false, false, true),
            new("kitchen_barrels", "barrels", new RectBox(7.85, 10.48, 10.45, 11.45), false, false, true),

            // Conservatory (symmetrical Victorian glasshouse: wide doorways into Kitchen & Study + clear courtyard)
            new("cons_planter_w", "pillar", new RectBox(14.1, 8.60, 15.2, 9.70), true, true, true),
            new("cons_planter_e", "pillar", new RectBox(18.8, 8.60, 19.9, 9.70), true, true, true),
            new("cons_bench_w", "bench", new RectBox(12.15, 6.58, 14.45, 7.52), false, false, true),
            new("cons_bench_e", "bench", new RectBox(19.55, 6.58, 21.85, 7.52), false, false, true),
            new("cons_palm_nw", "planter", new RectBox(11.9, 10.25, 13.15, 11.45), false, false, true),
            new("cons_palm_ne", "planter", new RectBox(20.85, 10.25, 22.1, 11.45), false, false, true),

            // Study (scholar's office: shelves flush against east & south walls, armchair angled toward desk)
            new("study_desk", "desk", new RectBox(27.4, 8.2, 30.2, 9.75), false, false, true),
            new("study_bookshelf", "cabinet", new RectBox(32.48, 6.9, 33.48, 10.9), true, true, true),
            new("study_bookshelf_s", "cabinet", new RectBox(23.3, 6.52, 26.2, 7.17), true, true, true),
            new("study_armchair", "armchair", new RectBox(24.3, 10.0, 25.55, 11.25), false, false, true),
            new("study_globe", "globe", new RectBox(30.8, 10.05, 32.1, 11.35), false, false, true),

            // Attic (dusty treasures & tinker nook; trunk clears DACHBODEN header label)
            new("attic_trunk", "cabinet", new RectBox(0.85, 15.1, 3.0, 16.65), true, true, true),
            new("attic_post", "pillar", new RectBox(7.4, 14.55, 8.5, 15.65), true, true, true),
            new("attic_workbench", "workbench", new RectBox(7.8, 16.12, 10.7, 17.46), false, false, true),
            new("attic_globe", "globe", new RectBox(9.1, 12.25, 10.4, 13.55), false, false, true),

            // Library (symmetrical reading hall: chairs neatly flank and face the reading table)
            new("lib_shelf_w", "cabinet", new RectBox(12.1, 16.52, 15.8, 17.45), true, true, true),
            new("lib_shelf_e", "cabinet", new RectBox(18.2, 16.52, 21.9, 17.45), true, true, true),
            new("lib_table", "table", new RectBox(15.5, 13.55, 18.5, 15.0), false, false, true),
            new("lib_armchair_w", "armchair", new RectBox(13.7, 13.65, 14.95, 14.9), false, false, true),
            new("lib_armchair_e", "armchair", new RectBox(19.05, 13.65, 20.3, 14.9), false, false, true),
            new("lib_globe", "globe", new RectBox(16.35, 16.05, 17.65, 17.35), false, false, true),

            // Basement (cellar workshop & boiler: barrels & workbench flush against south wall facing north)
            new("base_boiler", "boiler", new RectBox(30.4, 15.0, 33.25, 17.2), true, true, true),
            new("base_pipe_col", "pillar", new RectBox(24.9, 15.5, 26.15, 16.75), true, true, true),
            new("base_barrels", "barrels", new RectBox(23.3, 12.15, 26.15, 13.35), false, false, true),
            new("base_workbench", "workbench", new RectBox(30.2, 12.15, 33.15, 13.55), false, false, true),
            new("base_crate_deco", "crate", new RectBox(23.3, 16.2, 24.4, 17.3), true, true, true)
        };

        var hidingSpots = new List<HidingSpotDef>
        {
            new("hide_wardrobe", "Wardrobe", new RectBox(0.6, 2.0, 2.0, 4.2), new Vector2d(2.65, 3.1)),
            new("hide_under_desk", "Under Desk", new RectBox(27.8, 9.9, 29.8, 11.2), new Vector2d(26.75, 10.5)),
            new("hide_attic_bed", "Under Bed", new RectBox(0.7, 12.5, 3.3, 14.5), new Vector2d(3.95, 13.5))
        };

        var flourPatches = new List<FlourPatchDef>
        {
            new("flour_kitchen", new RectBox(2.8, 6.75, 9.2, 8.5)),
            new("flour_trail", new RectBox(8.4, 8.5, 10.6, 10.3))
        };

        var mirrors = new List<MirrorDef>
        {
            new("mirror_parlor", "Parlor Mirror", new Vector2d(6.8, 4.85), HalfWidth: 0.72, InitialAngleRad: -Math.PI * 0.25),
            new("mirror_cons", "Conservatory Mirror", new Vector2d(17.0, 10.35), HalfWidth: 0.78, InitialAngleRad: -Math.PI * 0.5),
            new("mirror_attic", "Attic Mirror", new Vector2d(6.2, 14.95), HalfWidth: 0.72, InitialAngleRad: -Math.PI * 0.15)
        };

        var uvRunes = new List<UvRuneDef>
        {
            new("rune_cons", new Vector2d(17.0, 11.15), "I·II·III", "Book Order Hint"),
            new("rune_attic", new Vector2d(5.8, 16.95), "☽✦", "Ghost Glyph"),
            new("rune_study", new Vector2d(28.2, 6.85), "KEY", "UV Bolt Lock")
        };

        var books = new List<BookSwitchDef>
        {
            new("book_ruby", "Ruby", new Vector2d(14.1, 15.7)),
            new("book_moss", "Moss", new Vector2d(17.0, 15.45)),
            new("book_amber", "Amber", new Vector2d(19.9, 15.7))
        };

        var crates = new List<CrateSpawnDef>
        {
            new("crate_kitchen", 1.1, 1.1, new Vector2d(9.6, 7.15)),
            new("crate_basement", 1.1, 1.1, new Vector2d(27.0, 14.6))
        };

        var batteries = new List<BatteryPickupDef>
        {
            new("bat_parlor", new Vector2d(1.5, 1.0)),
            new("bat_basement", new Vector2d(29.3, 15.2)),
            new("bat_attic", new Vector2d(9.9, 14.7))
        };

        var patrol = new List<Vector2d>
        {
            new(5.8, 7.4),   // Kitchen flour
            new(9.2, 9.0),   // Kitchen -> Conservatory
            new(17.0, 7.6),  // Conservatory south
            new(17.0, 9.4),  // Conservatory center
            new(24.8, 9.0),  // Study entry
            new(27.5, 7.4),  // Study trap pad area
            new(28.6, 14.6), // Basement center
            new(19.1, 12.8), // Library east (through secret door when open!)
            new(17.0, 12.8), // Library south
            new(9.2, 14.2),  // Attic east (clear of attic_post)
            new(5.8, 13.4),  // Attic south
            new(5.8, 7.4),   // Back to Kitchen flour
            new(5.8, 4.8),   // Parlor center
            new(3.0, 3.1),   // Parlor near Wardrobe
            new(5.8, 4.8)
        };

        var poweredLights = new List<Vector2d>
        {
            new(22.5, 3.2),  // Front Hallway grand chandelier
            new(17.0, 14.5), // Library reading lamp
            new(28.2, 14.6)  // Basement work bulb
        };

        return new FloorPlan(
            name: "Lantern Lane Manor (8 Rooms)",
            width: W,
            height: H,
            walkableBounds: new RectBox(T, T, W - T, H - T),
            safeZone: new RectBox(15.0, 0.85, 29.0, 4.35),
            lighterSpawn: new Vector2d(19.2, 2.6),
            tinkererSpawn: new Vector2d(23.6, 2.6),
            ghostSpawn: new Vector2d(5.8, 7.6),
            recommendedTrapSpot: new Vector2d(25.0, 8.6),
            rooms: rooms,
            walls: walls,
            doors: doors,
            furniture: furniture,
            hidingSpots: hidingSpots,
            flourPatches: flourPatches,
            patrolWaypoints: patrol,
            mirrors: mirrors,
            uvRunes: uvRunes,
            books: books,
            crates: crates,
            batteries: batteries,
            chargingStation: new Vector2d(16.1, 1.85),
            fuseBoxPosition: new Vector2d(28.6, 16.75),
            crookedPainting: new PaintingDef("paint_parlor", "Founder's Portrait", new Vector2d(3.0, 0.8), InitialTiltDeg: 18.0),
            musicBoxSpawn: new Vector2d(4.4, 16.6),
            secretDoorId: "secret_lb",
            poweredLights: poweredLights);
    }
}
