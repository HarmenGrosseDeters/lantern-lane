using g3;

namespace LanternLane.Core.World;

/// <summary>
/// Hand-built procedural 5-room villa floor for the Lantern Lane MVP:
/// Front Hallway (safe zone), Parlor, Kitchen (spilled flour), Conservatory, and Study.
/// Connected in loops so barring a door forces the Dustwick to reroute via the rebuilt CDT navmesh.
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
            // Outer shell
            new("ext_south", new RectBox(0.0, 0.0, W, T), true),
            new("ext_north", new RectBox(0.0, H - T, W, H), true),
            new("ext_west", new RectBox(0.0, T, T, H - T), true),
            new("ext_east", new RectBox(W - T, T, W, H - T), true),

            // Vertical divider between Parlor/Kitchen and Hallway/Conservatory (x = 8.0..8.4)
            new("div_pw_lower", new RectBox(8.0, 0.4, 8.4, 2.8), false),   // gap y: 2.8..5.0 (D_HP)
            new("div_pw_mid", new RectBox(8.0, 5.0, 8.4, 10.6), false),    // gap y: 10.6..12.8 (D_KC)
            new("div_pw_top", new RectBox(8.0, 12.8, 8.4, 15.6), false),

            // Vertical divider between Conservatory and Study (x = 15.6..16.0)
            new("div_cs_lower", new RectBox(15.6, 7.6, 16.0, 10.6), false), // gap y: 10.6..12.8 (D_CS)
            new("div_cs_top", new RectBox(15.6, 12.8, 16.0, 15.6), false),

            // Horizontal divider between lower and upper floors (y = 7.2..7.6)
            new("div_h_pk_left", new RectBox(0.4, 7.2, 3.1, 7.6), false),   // gap x: 3.1..5.3 (D_PK)
            new("div_h_pk_right", new RectBox(5.3, 7.2, 10.9, 7.6), false), // gap x: 10.9..13.1 (D_HC)
            new("div_h_mid", new RectBox(13.1, 7.2, 18.7, 7.6), false),     // gap x: 18.7..20.9 (D_HS)
            new("div_h_east", new RectBox(20.9, 7.2, 23.6, 7.6), false)
        };

        // Doors are positioned inside the exact wall gaps; when barred they become solid wall/nav/light occluders.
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
            // Hallway
            new("hall_bench", "bench", new RectBox(20.8, 1.0, 22.8, 2.0), BlocksLight: false, BlocksSight: false, BlocksNav: true),
            new("hall_fern", "planter", new RectBox(9.2, 0.9, 10.1, 1.8), BlocksLight: false, BlocksSight: false, BlocksNav: true),

            // Parlor
            new("parlor_table", "table", new RectBox(3.4, 2.4, 5.4, 3.6), BlocksLight: false, BlocksSight: false, BlocksNav: true),
            new("parlor_cabinet", "pillar", new RectBox(6.1, 5.0, 7.1, 6.2), BlocksLight: true, BlocksSight: true, BlocksNav: true),

            // Kitchen
            new("kitchen_island", "counter", new RectBox(3.4, 11.2, 5.8, 12.7), BlocksLight: false, BlocksSight: false, BlocksNav: true),
            new("kitchen_pantry", "cabinet", new RectBox(0.6, 12.8, 2.0, 14.9), BlocksLight: true, BlocksSight: true, BlocksNav: true),

            // Conservatory (tall planter columns split light beams!)
            new("cons_planter_w", "pillar", new RectBox(10.0, 11.2, 11.2, 12.4), BlocksLight: true, BlocksSight: true, BlocksNav: true),
            new("cons_planter_e", "pillar", new RectBox(12.8, 11.2, 14.0, 12.4), BlocksLight: true, BlocksSight: true, BlocksNav: true),
            new("cons_bench", "bench", new RectBox(10.8, 14.2, 13.2, 15.1), BlocksLight: false, BlocksSight: false, BlocksNav: true),

            // Study
            new("study_desk", "desk", new RectBox(18.6, 12.0, 21.4, 13.3), BlocksLight: false, BlocksSight: false, BlocksNav: true),
            new("study_bookshelf", "cabinet", new RectBox(22.1, 8.2, 23.3, 10.4), BlocksLight: true, BlocksSight: true, BlocksNav: true)
        };

        // Hiding spots are carved OUT of the ghost's visibility polygon via Clipper2Polygons.Difference.
        var hidingSpots = new List<HidingSpotDef>
        {
            new("hide_wardrobe", "Wardrobe", new RectBox(0.55, 2.2, 1.95, 4.4), new Vector2d(2.45, 3.3)),
            new("hide_under_desk", "Under Desk", new RectBox(19.0, 13.45, 21.0, 14.85), new Vector2d(18.1, 13.9))
        };

        // Spilled flour covers the Kitchen south lane and spills toward the Conservatory door.
        var flourPatches = new List<FlourPatchDef>
        {
            new("flour_main", new RectBox(1.8, 8.2, 6.8, 10.5)),
            new("flour_trail", new RectBox(5.8, 10.5, 7.8, 13.0))
        };

        // Patrol loop visiting Kitchen (flour!), Conservatory, Study, and Parlor without entering Hallway safe rug.
        var patrol = new List<Vector2d>
        {
            new(4.2, 9.3),   // Kitchen flour main
            new(6.8, 11.7),  // Kitchen flour trail
            new(12.0, 10.1), // Conservatory south
            new(12.0, 13.4), // Conservatory north
            new(17.5, 11.7), // Study entry
            new(19.8, 9.5),  // Study center (near trap spot)
            new(17.5, 11.7), // Study exit
            new(12.0, 9.2),  // Back to Conservatory
            new(6.8, 11.7),  // Back through Kitchen flour
            new(4.2, 9.3),   // Kitchen south
            new(4.2, 5.4),   // Parlor north
            new(2.8, 3.4),   // Parlor near Wardrobe!
            new(4.2, 5.4)    // Return toward Kitchen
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
}
