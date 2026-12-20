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
    /// Expanded 8-room manor (28m x 19m): Hallway, Parlor, Kitchen, Conservatory, Study,
    /// Attic, Library (secret wall passage), and Basement (fuse cable puzzle).
    /// </summary>
    public static FloorPlan CreateFullVilla()
    {
        const double W = 28.0;
        const double H = 19.0;
        const double T = 0.4;

        var rooms = new List<RoomDef>
        {
            new("hallway", "Front Hallway", new RectBox(9.6, 0.4, 27.6, 6.6), "hallway"),
            new("parlor", "Parlor", new RectBox(0.4, 0.4, 9.2, 6.6), "parlor"),
            new("kitchen", "Kitchen", new RectBox(0.4, 7.0, 9.2, 12.6), "kitchen"),
            new("conservatory", "Conservatory", new RectBox(9.6, 7.0, 18.4, 12.6), "conservatory"),
            new("study", "Study", new RectBox(18.8, 7.0, 27.6, 12.6), "study"),
            new("attic", "Attic", new RectBox(0.4, 13.0, 9.2, 18.6), "attic"),
            new("library", "Library", new RectBox(9.6, 13.0, 18.4, 18.6), "library"),
            new("basement", "Basement", new RectBox(18.8, 13.0, 27.6, 18.6), "basement")
        };

        var walls = new List<WallDef>
        {
            // Outer shell
            new("ext_south", new RectBox(0.0, 0.0, W, T), true),
            new("ext_north", new RectBox(0.0, H - T, W, H), true),
            new("ext_west", new RectBox(0.0, T, T, H - T), true),
            new("ext_east", new RectBox(W - T, T, W, H - T), true),

            // Vertical divider A (x = 9.2..9.6)
            new("div_a_0", new RectBox(9.2, 0.4, 9.6, 2.4), false),   // gap D_HP: 2.4..4.6
            new("div_a_1", new RectBox(9.2, 4.6, 9.6, 8.8), false),   // gap D_KC: 8.8..11.0
            new("div_a_2", new RectBox(9.2, 11.0, 9.6, 14.6), false), // gap D_AL: 14.6..16.8
            new("div_a_3", new RectBox(9.2, 16.8, 9.6, 18.6), false),

            // Vertical divider B (x = 18.4..18.8, open in Front Hallway!)
            new("div_b_0", new RectBox(18.4, 7.0, 18.8, 8.8), false),  // gap D_CS: 8.8..11.0
            new("div_b_1", new RectBox(18.4, 11.0, 18.8, 14.6), false),// gap SECRET_LB: 14.6..16.8
            new("div_b_2", new RectBox(18.4, 16.8, 18.8, 18.6), false),

            // Horizontal divider 1 (y = 6.6..7.0)
            new("div_h1_0", new RectBox(0.4, 6.6, 3.7, 7.0), false),   // gap D_PK: 3.7..5.9
            new("div_h1_1", new RectBox(5.9, 6.6, 12.9, 7.0), false),  // gap D_HC: 12.9..15.1
            new("div_h1_2", new RectBox(15.1, 6.6, 22.1, 7.0), false), // gap D_HS: 22.1..24.3
            new("div_h1_3", new RectBox(24.3, 6.6, 27.6, 7.0), false),

            // Horizontal divider 2 (y = 12.6..13.0)
            new("div_h2_0", new RectBox(0.4, 12.6, 3.7, 13.0), false),   // gap D_KA: 3.7..5.9
            new("div_h2_1", new RectBox(5.9, 12.6, 12.9, 13.0), false),  // gap D_CL: 12.9..15.1
            new("div_h2_2", new RectBox(15.1, 12.6, 22.1, 13.0), false), // gap D_SB: 22.1..24.3
            new("div_h2_3", new RectBox(24.3, 12.6, 27.6, 13.0), false)
        };

        var doors = new List<DoorDef>
        {
            new("door_hp", "Parlor Arch", new RectBox(9.2, 2.4, 9.6, 4.6), Barrable: true),
            new("door_pk", "Pantry Door", new RectBox(3.7, 6.6, 5.9, 7.0), Barrable: true),
            new("door_kc", "Garden Gate", new RectBox(9.2, 8.8, 9.6, 11.0), Barrable: true),
            new("door_hc", "Glass Door", new RectBox(12.9, 6.6, 15.1, 7.0), Barrable: true),
            new("door_cs", "Study Door", new RectBox(18.4, 8.8, 18.8, 11.0), Barrable: true),
            new("door_hs", "Hall-Study Door", new RectBox(22.1, 6.6, 24.3, 7.0), Barrable: true, RequiresUvUnlock: true),
            new("door_ka", "Attic Hatch", new RectBox(3.7, 12.6, 5.9, 13.0), Barrable: true),
            new("door_cl", "Library Arch", new RectBox(12.9, 12.6, 15.1, 13.0), Barrable: true),
            new("door_sb", "Cellar Stairs", new RectBox(22.1, 12.6, 24.3, 13.0), Barrable: true),
            new("door_al", "Rafter Door", new RectBox(9.2, 14.6, 9.6, 16.8), Barrable: true),
            new("secret_lb", "Secret Bookcase Wall", new RectBox(18.4, 14.6, 18.8, 16.8), Barrable: false, IsSecret: true)
        };

        var furniture = new List<FurnitureDef>
        {
            // Hallway
            new("hall_bench", "bench", new RectBox(24.6, 0.9, 26.8, 1.9), false, false, true),
            new("hall_fern", "planter", new RectBox(10.3, 0.9, 11.3, 1.9), false, false, true),

            // Parlor
            new("parlor_table", "table", new RectBox(3.8, 2.2, 6.0, 3.6), false, false, true),
            new("parlor_cabinet", "pillar", new RectBox(7.2, 4.6, 8.2, 5.8), true, true, true),

            // Kitchen
            new("kitchen_island", "counter", new RectBox(4.0, 9.4, 6.4, 10.7), false, false, true),
            new("kitchen_pantry", "cabinet", new RectBox(0.7, 10.2, 2.0, 12.1), true, true, true),

            // Conservatory (tall fern pillars cast dramatic shadows!)
            new("cons_planter_w", "pillar", new RectBox(11.3, 9.3, 12.5, 10.5), true, true, true),
            new("cons_planter_e", "pillar", new RectBox(15.5, 9.3, 16.7, 10.5), true, true, true),

            // Study
            new("study_desk", "desk", new RectBox(22.2, 9.2, 25.0, 10.5), false, false, true),
            new("study_bookshelf", "cabinet", new RectBox(26.1, 7.6, 27.3, 9.8), true, true, true),

            // Attic
            new("attic_trunk", "cabinet", new RectBox(0.8, 16.8, 2.6, 18.0), true, true, true),
            new("attic_post", "pillar", new RectBox(6.8, 16.5, 7.8, 17.5), true, true, true),

            // Library
            new("lib_shelf_w", "cabinet", new RectBox(10.4, 16.8, 12.8, 18.1), true, true, true),
            new("lib_shelf_e", "cabinet", new RectBox(15.2, 16.8, 17.6, 18.1), true, true, true),
            new("lib_table", "table", new RectBox(12.8, 14.3, 15.2, 15.5), false, false, true),

            // Basement
            new("base_boiler", "cabinet", new RectBox(25.4, 15.8, 27.2, 18.0), true, true, true),
            new("base_pipe_col", "pillar", new RectBox(20.4, 16.2, 21.6, 17.4), true, true, true)
        };

        var hidingSpots = new List<HidingSpotDef>
        {
            new("hide_wardrobe", "Wardrobe", new RectBox(0.6, 2.2, 2.0, 4.4), new Vector2d(2.55, 3.3)),
            new("hide_under_desk", "Under Desk", new RectBox(22.6, 10.65, 24.6, 12.05), new Vector2d(21.7, 11.2)),
            new("hide_attic_bed", "Under Bed", new RectBox(0.7, 13.5, 2.7, 15.1), new Vector2d(3.25, 14.3))
        };

        var flourPatches = new List<FlourPatchDef>
        {
            new("flour_kitchen", new RectBox(2.2, 7.4, 7.6, 9.0)),
            new("flour_trail", new RectBox(7.0, 9.0, 8.8, 11.8))
        };

        var mirrors = new List<MirrorDef>
        {
            new("mirror_parlor", "Parlor Mirror", new Vector2d(5.2, 5.2), HalfWidth: 0.72, InitialAngleRad: -Math.PI * 0.25),
            new("mirror_cons", "Conservatory Mirror", new Vector2d(14.0, 11.4), HalfWidth: 0.75, InitialAngleRad: -Math.PI * 0.5),
            new("mirror_attic", "Attic Mirror", new Vector2d(5.4, 15.8), HalfWidth: 0.72, InitialAngleRad: -Math.PI * 0.15)
        };

        var uvRunes = new List<UvRuneDef>
        {
            new("rune_cons", new Vector2d(14.0, 12.1), "I·II·III", "Book Order Hint"),
            new("rune_attic", new Vector2d(4.8, 17.6), "☽✦", "Ghost Glyph"),
            new("rune_study", new Vector2d(24.0, 7.5), "KEY", "UV Bolt Lock")
        };

        var books = new List<BookSwitchDef>
        {
            new("book_ruby", "Ruby", new Vector2d(11.6, 16.2)),
            new("book_moss", "Moss", new Vector2d(14.0, 16.2)),
            new("book_amber", "Amber", new Vector2d(16.4, 16.2))
        };

        var crates = new List<CrateSpawnDef>
        {
            new("crate_kitchen", 1.1, 1.1, new Vector2d(7.4, 7.8)),
            new("crate_basement", 1.1, 1.1, new Vector2d(20.6, 13.8))
        };

        var batteries = new List<BatteryPickupDef>
        {
            new("bat_parlor", new Vector2d(1.6, 5.5)),
            new("bat_basement", new Vector2d(24.2, 17.2)),
            new("bat_attic", new Vector2d(8.1, 14.0))
        };

        var patrol = new List<Vector2d>
        {
            new(4.8, 8.2),   // Kitchen flour
            new(8.0, 10.0),  // Kitchen -> Conservatory
            new(14.0, 8.2),  // Conservatory south
            new(14.0, 11.4), // Conservatory north
            new(20.4, 9.8),  // Study entry
            new(23.2, 8.2),  // Study trap pad area
            new(23.2, 14.8), // Basement center
            new(16.0, 15.8), // Library east (through secret door when open!)
            new(14.0, 13.8), // Library south
            new(7.4, 15.5),  // Attic east
            new(4.8, 14.2),  // Attic south
            new(4.8, 8.2),   // Back to Kitchen flour
            new(4.8, 4.9),   // Parlor center
            new(2.8, 3.3),   // Parlor near Wardrobe
            new(4.8, 4.9)
        };

        var poweredLights = new List<Vector2d>
        {
            new(18.6, 3.5),  // Front Hallway east chandelier
            new(14.0, 15.8), // Library reading lamp
            new(23.2, 15.2)  // Basement work bulb
        };

        return new FloorPlan(
            name: "Lantern Lane Manor (8 Rooms)",
            width: W,
            height: H,
            walkableBounds: new RectBox(T, T, W - T, H - T),
            safeZone: new RectBox(12.2, 0.8, 22.8, 4.4),
            lighterSpawn: new Vector2d(15.2, 2.6),
            tinkererSpawn: new Vector2d(19.0, 2.6),
            ghostSpawn: new Vector2d(4.8, 8.2),
            recommendedTrapSpot: new Vector2d(20.8, 8.6),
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
            chargingStation: new Vector2d(13.2, 1.8),
            fuseBoxPosition: new Vector2d(24.0, 17.6),
            crookedPainting: new PaintingDef("paint_parlor", "Founder's Portrait", new Vector2d(4.8, 0.9), InitialTiltDeg: 18.0),
            musicBoxSpawn: new Vector2d(4.6, 17.5),
            secretDoorId: "secret_lb",
            poweredLights: poweredLights);
    }
}
