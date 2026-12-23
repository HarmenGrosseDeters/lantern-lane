using g3;
using LanternLane.Vigil.Core.Duel;
using LanternLane.Vigil.Core.Geometry;

namespace LanternLane.Vigil.Core.Villa;

public enum VillaRoomId
{
    EntranceHall,
    Conservatory,
    Library,
    Kitchen,
    Gallery,
    HouseChapel
}

public enum VillaPropKind
{
    Wall,
    GlassWall,
    Pillar,
    ShortcutGate,
    ChandelierAnchor,
    Bookshelf,
    ReadingDesk,
    StairStub,
    GrandfatherClock,
    CoatRack,
    SpruceAndChest,
    Hearth,
    DiningTable,
    PantryShelf,
    Planter,
    PlantStand,
    ChevalMirror,
    Balustrade,
    ArmchairTable,
    AltarRail
}

public sealed record VillaObstacleDef(
    int Id,
    string Name,
    VillaRoomId Room,
    VillaPropKind PropKind,
    ObstacleKind GeometryKind,
    IReadOnlyList<Vector2d> Ring,
    double Height,
    bool BlocksMovement,
    bool BlocksLight,
    bool Cuttable = false);

public sealed record VillaRoomDef(
    VillaRoomId Id,
    string DisplayName,
    AxisAlignedBox2d Bounds,
    AxisAlignedBox2d FightClearing,
    Vector2d Center,
    bool HasCombat);

public enum VillaLightKind
{
    Chandelier,
    Moonlight,
    Hearth,
    GalleryCandle,
    WallLamp,
    ChapelCandle
}

public sealed record VillaRoomLightDef(
    int Id,
    string Name,
    VillaRoomId Room,
    VillaLightKind Kind,
    Vector2d Origin,
    double Range,
    double Height,
    int SequenceOrder = 0,
    bool IsSwitchable = true,
    bool DefaultOn = true,
    bool AffectsRules = true);

/// <summary>A dark recessed way out for the Kuester in the Entrance Hall and Gallery (geometry/marker only; no boss behaviour).</summary>
public sealed record VillaDarkExit(
    string Name,
    VillaRoomId Room,
    Vector2d Position,
    Vector2d Facing,
    AxisAlignedBox2d RecessBounds);

public sealed record VillaGhostSpawn(
    int Id,
    VillaRoomId Room,
    string Archetype,
    Vector2d Position,
    Vector2d PatrolTarget);

/// <summary>
/// Full 60 x 40 m single-floor connected Villa floor plan with six rooms,
/// two routes to the House Chapel (West: Conservatory -> Library; East: Kitchen -> Gallery),
/// one behind-only shortcut gate from the House Chapel back to the Entrance Hall,
/// dark exits in Entrance Hall and Gallery for future Kuester encounters,
/// switchable on/off states for every candle and lamp,
/// and guaranteed >= 9 x 9 m combat clearings in every combat room.
/// </summary>
public sealed class VillaLayout
{
    public const double Width = 60.0;
    public const double Depth = 40.0;

    public Polygon2d OuterBoundary { get; }
    public IReadOnlyList<VillaRoomDef> Rooms { get; }
    public IReadOnlyList<VillaObstacleDef> Obstacles { get; }
    public IReadOnlyList<VillaRoomLightDef> RoomLights { get; }
    public IReadOnlyList<VillaDarkExit> KuesterDarkExits { get; }
    public IReadOnlyList<VillaGhostSpawn> GhostSpawns { get; }

    public Vector2d HunterStart { get; }
    public Vector2d ChandelierPos { get; }
    public int ChandelierAnchorId { get; }
    public int ChandelierLightId { get; }
    public int ShortcutGateId { get; }
    public Vector2d ShortcutLatchPos { get; }
    public double ShortcutLatchRadius { get; }
    public Vector2d KuesterDoorPos { get; }

    private VillaLayout(
        Polygon2d outer,
        IReadOnlyList<VillaRoomDef> rooms,
        IReadOnlyList<VillaObstacleDef> obstacles,
        IReadOnlyList<VillaRoomLightDef> roomLights,
        IReadOnlyList<VillaDarkExit> kuesterDarkExits,
        IReadOnlyList<VillaGhostSpawn> ghostSpawns,
        Vector2d hunterStart,
        Vector2d chandelierPos,
        int chandelierAnchorId,
        int chandelierLightId,
        int shortcutGateId,
        Vector2d shortcutLatchPos,
        double shortcutLatchRadius,
        Vector2d kuesterDoorPos)
    {
        OuterBoundary = outer;
        Rooms = rooms;
        Obstacles = obstacles;
        RoomLights = roomLights;
        KuesterDarkExits = kuesterDarkExits;
        GhostSpawns = ghostSpawns;
        HunterStart = hunterStart;
        ChandelierPos = chandelierPos;
        ChandelierAnchorId = chandelierAnchorId;
        ChandelierLightId = chandelierLightId;
        ShortcutGateId = shortcutGateId;
        ShortcutLatchPos = shortcutLatchPos;
        ShortcutLatchRadius = shortcutLatchRadius;
        KuesterDoorPos = kuesterDoorPos;
    }

    public VillaRoomDef? RoomAt(Vector2d p)
    {
        for (int i = 0; i < Rooms.Count; i++)
        {
            if (Rooms[i].Bounds.Contains(p))
                return Rooms[i];
        }
        // Fallback to nearest room center if standing directly inside a doorway threshold
        VillaRoomDef? best = null;
        double bestDistSq = double.PositiveInfinity;
        for (int i = 0; i < Rooms.Count; i++)
        {
            double dSq = (Rooms[i].Center - p).LengthSquared;
            if (dSq < bestDistSq)
            {
                bestDistSq = dSq;
                best = Rooms[i];
            }
        }
        return best;
    }

    public VillaRoomDef GetRoom(VillaRoomId id) => Rooms.First(r => r.Id == id);

    public static VillaLayout CreateDefault()
    {
        var outer = new Polygon2d(new[]
        {
            new Vector2d(0, 0),
            new Vector2d(Width, 0),
            new Vector2d(Width, Depth),
            new Vector2d(0, Depth)
        });

        var rooms = new List<VillaRoomDef>
        {
            new(
                VillaRoomId.EntranceHall,
                "Eingangshalle",
                new AxisAlignedBox2d(new Vector2d(20.5, 0.0), new Vector2d(39.5, 26.5)),
                new AxisAlignedBox2d(new Vector2d(24.8, 7.5), new Vector2d(35.4, 19.5)),
                new Vector2d(30.0, 14.5),
                HasCombat: true),
            new(
                VillaRoomId.Conservatory,
                "Wintergarten",
                new AxisAlignedBox2d(new Vector2d(0.0, 0.0), new Vector2d(19.5, 19.0)),
                new AxisAlignedBox2d(new Vector2d(4.8, 4.2), new Vector2d(15.2, 15.0)),
                new Vector2d(10.0, 9.6),
                HasCombat: true),
            new(
                VillaRoomId.Library,
                "Bibliothek",
                new AxisAlignedBox2d(new Vector2d(0.0, 20.0), new Vector2d(19.5, 40.0)),
                new AxisAlignedBox2d(new Vector2d(4.4, 23.0), new Vector2d(15.2, 34.8)),
                new Vector2d(9.8, 29.0),
                HasCombat: true),
            new(
                VillaRoomId.Kitchen,
                "Küche",
                new AxisAlignedBox2d(new Vector2d(40.5, 0.0), new Vector2d(60.0, 19.0)),
                new AxisAlignedBox2d(new Vector2d(45.2, 4.8), new Vector2d(55.6, 14.6)),
                new Vector2d(50.4, 9.8),
                HasCombat: true),
            new(
                VillaRoomId.Gallery,
                "Galerie",
                new AxisAlignedBox2d(new Vector2d(40.5, 20.0), new Vector2d(60.0, 40.0)),
                new AxisAlignedBox2d(new Vector2d(44.5, 24.0), new Vector2d(55.5, 36.0)),
                new Vector2d(50.0, 30.0),
                HasCombat: true),
            new(
                VillaRoomId.HouseChapel,
                "Hauskapelle",
                new AxisAlignedBox2d(new Vector2d(20.5, 27.5), new Vector2d(39.5, 40.0)),
                new AxisAlignedBox2d(new Vector2d(24.5, 28.5), new Vector2d(35.5, 38.8)),
                new Vector2d(30.0, 33.6),
                HasCombat: true)
        };

        var obstacles = new List<VillaObstacleDef>();
        int nextId = 1;

        int AddRect(
            string name,
            VillaRoomId room,
            VillaPropKind prop,
            ObstacleKind kind,
            double x0,
            double y0,
            double x1,
            double y1,
            double height,
            bool blocksMovement = true,
            bool blocksLight = true,
            bool cuttable = false)
        {
            int id = nextId++;
            obstacles.Add(new VillaObstacleDef(
                id,
                name,
                room,
                prop,
                kind,
                new[]
                {
                    new Vector2d(x0, y0),
                    new Vector2d(x1, y0),
                    new Vector2d(x1, y1),
                    new Vector2d(x0, y1)
                },
                height,
                blocksMovement,
                blocksLight,
                cuttable));
            return id;
        }

        int AddOctagon(
            string name,
            VillaRoomId room,
            VillaPropKind prop,
            ObstacleKind kind,
            double cx,
            double cy,
            double radius,
            double height,
            bool blocksMovement = true,
            bool blocksLight = true,
            bool cuttable = false)
        {
            int id = nextId++;
            var pts = new Vector2d[8];
            for (int k = 0; k < 8; k++)
            {
                double a = Math.PI / 8.0 + k * Math.PI / 4.0;
                pts[k] = new Vector2d(cx + Math.Cos(a) * radius, cy + Math.Sin(a) * radius);
            }
            obstacles.Add(new VillaObstacleDef(
                id,
                name,
                room,
                prop,
                kind,
                pts,
                height,
                blocksMovement,
                blocksLight,
                cuttable));
            return id;
        }

        // ---------------- Partition walls (1.0 m thick, 3.6 m wide doorways) ----------------

        // West spine wall X: 19.5..20.5
        // Doorway EntranceHall <-> Conservatory: Y 12.8..16.4
        // Doorway Library <-> HouseChapel:     Y 31.8..35.4
        AddRect("WallWestSouth", VillaRoomId.EntranceHall, VillaPropKind.Wall, ObstacleKind.SolidWall, 19.5, 0.0, 20.5, 12.8, 3.6);
        AddRect("WallWestMid", VillaRoomId.EntranceHall, VillaPropKind.Wall, ObstacleKind.SolidWall, 19.5, 16.4, 20.5, 31.8, 3.6);
        AddRect("WallWestNorth", VillaRoomId.HouseChapel, VillaPropKind.Wall, ObstacleKind.SolidWall, 19.5, 35.4, 20.5, 40.0, 3.6);

        // East spine wall X: 39.5..40.5
        // Doorway EntranceHall <-> Kitchen:    Y 12.8..16.4
        // Doorway Gallery <-> HouseChapel:     Y 31.8..35.4
        AddRect("WallEastSouth", VillaRoomId.EntranceHall, VillaPropKind.Wall, ObstacleKind.SolidWall, 39.5, 0.0, 40.5, 12.8, 3.6);
        AddRect("WallEastMid", VillaRoomId.EntranceHall, VillaPropKind.Wall, ObstacleKind.SolidWall, 39.5, 16.4, 40.5, 31.8, 3.6);
        AddRect("WallEastNorth", VillaRoomId.HouseChapel, VillaPropKind.Wall, ObstacleKind.SolidWall, 39.5, 35.4, 40.5, 40.0, 3.6);

        // Conservatory <-> Library dividing wall Y: 19.0..20.0 (doorway X 8.0..11.6)
        AddRect("WallConsLibWest", VillaRoomId.Conservatory, VillaPropKind.Wall, ObstacleKind.SolidWall, 0.0, 19.0, 8.0, 20.0, 3.6);
        AddRect("WallConsLibEast", VillaRoomId.Conservatory, VillaPropKind.Wall, ObstacleKind.SolidWall, 11.6, 19.0, 19.5, 20.0, 3.6);

        // Kitchen <-> Gallery dividing wall Y: 19.0..20.0 (doorway X 48.4..52.0)
        AddRect("WallKitGalWest", VillaRoomId.Kitchen, VillaPropKind.Wall, ObstacleKind.SolidWall, 40.5, 19.0, 48.4, 20.0, 3.6);
        AddRect("WallKitGalEast", VillaRoomId.Kitchen, VillaPropKind.Wall, ObstacleKind.SolidWall, 52.0, 19.0, 60.0, 20.0, 3.6);

        // EntranceHall <-> HouseChapel dividing wall Y: 26.5..27.5 (shortcut doorway X 28.2..31.8)
        AddRect("WallHallChapelWest", VillaRoomId.EntranceHall, VillaPropKind.Wall, ObstacleKind.SolidWall, 20.5, 26.5, 28.2, 27.5, 3.6);
        AddRect("WallHallChapelEast", VillaRoomId.EntranceHall, VillaPropKind.Wall, ObstacleKind.SolidWall, 31.8, 26.5, 39.5, 27.5, 3.6);

        int shortcutGateId = AddRect(
            "ShortcutGateChapel",
            VillaRoomId.HouseChapel,
            VillaPropKind.ShortcutGate,
            ObstacleKind.ShortcutGate,
            28.2, 26.55, 31.8, 27.45,
            2.9,
            blocksMovement: true,
            blocksLight: true);

        // ---------------- Entrance Hall (room_foyer.jpg) ----------------
        // Clear combat square: X 24.8..35.4, Y 7.5..19.5 (10.6 x 12.0 m)
        AddRect("FoyerStairWest", VillaRoomId.EntranceHall, VillaPropKind.StairStub, ObstacleKind.SolidWall, 21.4, 22.8, 26.8, 26.0, 2.3);
        AddRect("FoyerStairEast", VillaRoomId.EntranceHall, VillaPropKind.StairStub, ObstacleKind.SolidWall, 33.2, 22.8, 38.6, 26.0, 2.3);
        AddRect("FoyerGrandfatherClock", VillaRoomId.EntranceHall, VillaPropKind.GrandfatherClock, ObstacleKind.SolidWall, 37.6, 17.8, 39.0, 19.2, 2.5);
        AddOctagon("FoyerCoatRack", VillaRoomId.EntranceHall, VillaPropKind.CoatRack, ObstacleKind.SolidPillar, 38.1, 20.8, 0.45, 2.0);
        AddRect("FoyerSpruceAndChest", VillaRoomId.EntranceHall, VillaPropKind.SpruceAndChest, ObstacleKind.SolidWall, 21.2, 17.6, 23.0, 21.2, 2.0);

        int chandelierAnchorId = AddOctagon(
            "ChandelierChainAnchor",
            VillaRoomId.EntranceHall,
            VillaPropKind.ChandelierAnchor,
            ObstacleKind.BrittlePillar,
            24.1, 20.5, 0.48,
            2.1,
            blocksMovement: true,
            blocksLight: true,
            cuttable: true);

        // ---------------- Conservatory (room_conservatory.jpg) ----------------
        // Clear combat square: X 4.8..15.2, Y 4.2..15.0 (10.4 x 10.8 m)
        // Glass walls: BlocksMovement = true, BlocksLight = false (south glass kept low so camera side stays open)
        AddRect("GlassScreenWest", VillaRoomId.Conservatory, VillaPropKind.GlassWall, ObstacleKind.SolidWall, 2.3, 4.8, 2.7, 13.8, 3.1, blocksMovement: true, blocksLight: false);
        AddRect("GlassScreenSouth", VillaRoomId.Conservatory, VillaPropKind.GlassWall, ObstacleKind.SolidWall, 4.6, 2.3, 12.6, 2.7, 1.15, blocksMovement: true, blocksLight: false);
        AddRect("GlassScreenEast", VillaRoomId.Conservatory, VillaPropKind.GlassWall, ObstacleKind.SolidWall, 16.0, 3.4, 16.4, 11.4, 3.1, blocksMovement: true, blocksLight: false);
        AddRect("GlassScreenNorthWest", VillaRoomId.Conservatory, VillaPropKind.GlassWall, ObstacleKind.SolidWall, 4.4, 15.8, 7.2, 16.2, 3.1, blocksMovement: true, blocksLight: false);
        AddRect("GlassScreenNorthEast", VillaRoomId.Conservatory, VillaPropKind.GlassWall, ObstacleKind.SolidWall, 12.4, 15.8, 15.6, 16.2, 3.1, blocksMovement: true, blocksLight: false);

        // 3 recognisable Conservatory props (low planter on SW, tall plant stands tucked on north corners away from camera)
        AddRect("ConservatoryPlanterSW", VillaRoomId.Conservatory, VillaPropKind.Planter, ObstacleKind.SolidWall, 0.6, 0.6, 3.2, 2.2, 0.72);
        AddOctagon("ConservatoryPlantStandNW", VillaRoomId.Conservatory, VillaPropKind.PlantStand, ObstacleKind.SolidPillar, 2.1, 17.2, 0.75, 1.9);
        AddOctagon("ConservatoryPlantStandSE", VillaRoomId.Conservatory, VillaPropKind.PlantStand, ObstacleKind.SolidPillar, 17.8, 17.2, 0.75, 1.9);

        // ---------------- Library (room_library.jpg — FINISHED STYLE SAMPLE) ----------------
        // Clear combat square: X 4.4..15.2, Y 23.0..34.8 (10.8 x 11.8 m)
        // Tall arched oak bookcases forming narrow dark aisles along west and east flanks
        AddRect("LibraryShelfW1", VillaRoomId.Library, VillaPropKind.Bookshelf, ObstacleKind.SolidWall, 2.9, 22.8, 3.8, 29.0, 3.0);
        AddRect("LibraryShelfW2", VillaRoomId.Library, VillaPropKind.Bookshelf, ObstacleKind.SolidWall, 2.9, 31.6, 3.8, 37.2, 3.0);
        AddRect("LibraryShelfE1", VillaRoomId.Library, VillaPropKind.Bookshelf, ObstacleKind.SolidWall, 15.7, 22.8, 16.6, 29.0, 3.0);
        AddRect("LibraryShelfE2", VillaRoomId.Library, VillaPropKind.Bookshelf, ObstacleKind.SolidWall, 15.7, 36.4, 18.6, 37.3, 3.0);

        // Study desks with open tomes and globe tucked cleanly into the side bays
        AddRect("LibraryDeskWest", VillaRoomId.Library, VillaPropKind.ReadingDesk, ObstacleKind.SolidWall, 0.8, 29.6, 2.0, 31.0, 1.2);
        AddRect("LibraryDeskEast", VillaRoomId.Library, VillaPropKind.ReadingDesk, ObstacleKind.SolidWall, 17.5, 29.5, 18.8, 30.9, 1.2);

        // Two gothic nave piers framing the north moonlit window bay (brittle so player can cut them)
        AddOctagon("LibraryPillarNW", VillaRoomId.Library, VillaPropKind.Pillar, ObstacleKind.BrittlePillar, 5.4, 36.6, 0.65, 3.1, cuttable: true);
        AddOctagon("LibraryPillarNE", VillaRoomId.Library, VillaPropKind.Pillar, ObstacleKind.BrittlePillar, 14.1, 36.6, 0.65, 3.1, cuttable: true);

        // ---------------- Kitchen (room_kitchen.jpg) ----------------
        // Clear combat square: X 45.2..55.6, Y 4.8..14.6 (10.4 x 9.8 m)
        // Tall pantry relocated to north wall away from flat camera; south dining table kept low (< 0.85 m)
        AddRect("KitchenHearth", VillaRoomId.Kitchen, VillaPropKind.Hearth, ObstacleKind.SolidWall, 57.6, 7.6, 59.8, 12.4, 3.2);
        AddRect("KitchenPantryNorth", VillaRoomId.Kitchen, VillaPropKind.PantryShelf, ObstacleKind.SolidWall, 41.2, 17.0, 46.8, 18.5, 2.4);
        AddRect("KitchenDiningTable", VillaRoomId.Kitchen, VillaPropKind.DiningTable, ObstacleKind.SolidWall, 49.4, 1.2, 55.2, 3.1, 0.82);
        // Two kitchen columns positioned outside the 9x9 clearing to cast crisp two-direction shadows from Hearth + Lantern
        AddOctagon("KitchenPillarSW", VillaRoomId.Kitchen, VillaPropKind.Pillar, ObstacleKind.BrittlePillar, 43.8, 5.2, 0.62, 2.9, cuttable: true);
        AddOctagon("KitchenPillarNE", VillaRoomId.Kitchen, VillaPropKind.Pillar, ObstacleKind.BrittlePillar, 54.0, 15.8, 0.62, 2.9, cuttable: true);

        // ---------------- Gallery (room_gallery.jpg) ----------------
        // Clear combat square: X 44.5..55.5, Y 24.0..36.0 (11.0 x 12.0 m)
        // South balustrade kept low (0.52 m); east column shifted north off camera-side edge
        AddRect("GalleryBalustrade", VillaRoomId.Gallery, VillaPropKind.Balustrade, ObstacleKind.SolidWall, 41.4, 21.2, 46.8, 22.3, 0.52);
        AddRect("GalleryChevalMirror", VillaRoomId.Gallery, VillaPropKind.ChevalMirror, ObstacleKind.SolidWall, 57.4, 28.8, 58.8, 31.2, 2.3);
        AddRect("GalleryArmchairTable", VillaRoomId.Gallery, VillaPropKind.ArmchairTable, ObstacleKind.SolidWall, 56.2, 35.8, 58.8, 38.4, 1.4);
        AddOctagon("GalleryPillarSW", VillaRoomId.Gallery, VillaPropKind.Pillar, ObstacleKind.BrittlePillar, 43.2, 26.8, 0.58, 3.0, cuttable: true);
        AddOctagon("GalleryPillarSE", VillaRoomId.Gallery, VillaPropKind.Pillar, ObstacleKind.BrittlePillar, 56.6, 27.6, 0.58, 3.0, cuttable: true);

        // ---------------- House Chapel (Door to the Kuester) ----------------
        // Clear combat square: X 24.5..35.5, Y 28.5..38.8 (11.0 x 10.3 m)
        AddOctagon("ChapelPillarWest", VillaRoomId.HouseChapel, VillaPropKind.Pillar, ObstacleKind.BrittlePillar, 23.2, 33.8, 0.65, 3.0, cuttable: true);
        AddOctagon("ChapelPillarEast", VillaRoomId.HouseChapel, VillaPropKind.Pillar, ObstacleKind.BrittlePillar, 36.8, 33.8, 0.65, 3.0, cuttable: true);
        AddRect("ChapelAltarWest", VillaRoomId.HouseChapel, VillaPropKind.AltarRail, ObstacleKind.SolidWall, 21.2, 37.8, 24.2, 38.8, 1.1);
        AddRect("ChapelAltarEast", VillaRoomId.HouseChapel, VillaPropKind.AltarRail, ObstacleKind.SolidWall, 35.8, 37.8, 38.8, 38.8, 1.1);

        // ---------------- Room Light Fixtures (every candle & lamp has an explicit on/off state) ----------------
        // Decorative lamps outside the fighting floor stay weak and short-range (3.5 - 4.8 m)
        const int chandelierLightId = 1;
        var roomLights = new List<VillaRoomLightDef>
        {
            // Entrance Hall: cuttable chandelier + two wall lamps
            new(chandelierLightId, "FoyerChandelier", VillaRoomId.EntranceHall, VillaLightKind.Chandelier, new Vector2d(30.0, 14.5), 11.5, 3.1, IsSwitchable: true, DefaultOn: true, AffectsRules: true),
            new(20, "FoyerLampWest", VillaRoomId.EntranceHall, VillaLightKind.WallLamp, new Vector2d(21.4, 10.5), 4.5, 2.0, IsSwitchable: true, DefaultOn: true, AffectsRules: false),
            new(21, "FoyerLampEast", VillaRoomId.EntranceHall, VillaLightKind.WallLamp, new Vector2d(38.6, 10.5), 4.5, 2.0, IsSwitchable: true, DefaultOn: true, AffectsRules: false),

            // Conservatory: entry wall lamp
            new(22, "ConservatoryLamp", VillaRoomId.Conservatory, VillaLightKind.WallLamp, new Vector2d(18.2, 14.6), 4.5, 2.0, IsSwitchable: true, DefaultOn: true, AffectsRules: false),

            // Library: natural moonlight window (not a candle/lamp) + two desk candles + four hanging brass lanterns
            new(2, "LibraryMoonlight", VillaRoomId.Library, VillaLightKind.Moonlight, new Vector2d(9.8, 38.6), 12.0, 2.8, IsSwitchable: false, DefaultOn: true, AffectsRules: true),
            new(23, "LibraryDeskLampWest", VillaRoomId.Library, VillaLightKind.WallLamp, new Vector2d(2.6, 31.2), 4.2, 1.2, IsSwitchable: true, DefaultOn: true, AffectsRules: false),
            new(24, "LibraryDeskLampEast", VillaRoomId.Library, VillaLightKind.WallLamp, new Vector2d(18.2, 31.2), 4.2, 1.2, IsSwitchable: true, DefaultOn: true, AffectsRules: false),
            new(26, "LibraryLanternSW", VillaRoomId.Library, VillaLightKind.WallLamp, new Vector2d(4.6, 25.5), 4.6, 3.35, IsSwitchable: true, DefaultOn: true, AffectsRules: false),
            new(27, "LibraryLanternSE", VillaRoomId.Library, VillaLightKind.WallLamp, new Vector2d(15.0, 25.5), 4.6, 3.35, IsSwitchable: true, DefaultOn: true, AffectsRules: false),
            new(28, "LibraryLanternNW", VillaRoomId.Library, VillaLightKind.WallLamp, new Vector2d(4.6, 34.5), 4.6, 3.35, IsSwitchable: true, DefaultOn: true, AffectsRules: false),
            new(29, "LibraryLanternNE", VillaRoomId.Library, VillaLightKind.WallLamp, new Vector2d(15.0, 34.5), 4.6, 3.35, IsSwitchable: true, DefaultOn: true, AffectsRules: false),

            // Kitchen: active second-light hearth + wall lamp
            new(3, "KitchenHearth", VillaRoomId.Kitchen, VillaLightKind.Hearth, new Vector2d(56.8, 10.0), 14.5, 1.2, IsSwitchable: true, DefaultOn: true, AffectsRules: true),
            new(25, "KitchenLamp", VillaRoomId.Kitchen, VillaLightKind.WallLamp, new Vector2d(41.8, 14.6), 4.5, 2.0, IsSwitchable: true, DefaultOn: true, AffectsRules: false),

            // Gallery: 5 sequential wind-snuffed wall candles
            new(10, "GalleryCandle1", VillaRoomId.Gallery, VillaLightKind.GalleryCandle, new Vector2d(58.4, 22.8), 6.2, 1.8, SequenceOrder: 0, IsSwitchable: true, DefaultOn: true, AffectsRules: true),
            new(11, "GalleryCandle2", VillaRoomId.Gallery, VillaLightKind.GalleryCandle, new Vector2d(42.0, 26.4), 6.2, 1.8, SequenceOrder: 1, IsSwitchable: true, DefaultOn: true, AffectsRules: true),
            new(12, "GalleryCandle3", VillaRoomId.Gallery, VillaLightKind.GalleryCandle, new Vector2d(58.4, 30.2), 6.2, 1.8, SequenceOrder: 2, IsSwitchable: true, DefaultOn: true, AffectsRules: true),
            new(13, "GalleryCandle4", VillaRoomId.Gallery, VillaLightKind.GalleryCandle, new Vector2d(42.0, 34.0), 6.2, 1.8, SequenceOrder: 3, IsSwitchable: true, DefaultOn: true, AffectsRules: true),
            new(14, "GalleryCandle5", VillaRoomId.Gallery, VillaLightKind.GalleryCandle, new Vector2d(58.4, 37.4), 6.2, 1.8, SequenceOrder: 4, IsSwitchable: true, DefaultOn: true, AffectsRules: true),

            // House Chapel: two altar candles beside the Door to the Kuester
            new(30, "ChapelAltarCandleWest", VillaRoomId.HouseChapel, VillaLightKind.ChapelCandle, new Vector2d(24.0, 38.2), 4.6, 1.5, IsSwitchable: true, DefaultOn: true, AffectsRules: false),
            new(31, "ChapelAltarCandleEast", VillaRoomId.HouseChapel, VillaLightKind.ChapelCandle, new Vector2d(36.0, 38.2), 4.6, 1.5, IsSwitchable: true, DefaultOn: true, AffectsRules: false)
        };

        // ---------------- Dark ways out for future Kuester encounters (Entrance Hall & Gallery, no boss behaviour) ----------------
        var kuesterDarkExits = new List<VillaDarkExit>
        {
            // Shadowed under-stair alcove in the Entrance Hall (outside the 9x9+ fighting clearing)
            new(
                "EntranceHallDarkExit",
                VillaRoomId.EntranceHall,
                Position: new Vector2d(21.6, 22.0),
                Facing: new Vector2d(1.0, -0.35).Normalized,
                RecessBounds: new AxisAlignedBox2d(new Vector2d(20.6, 21.3), new Vector2d(22.6, 22.7))),
            // Shadowed north service alcove at the far end of the Gallery (outside the 9x9+ fighting clearing)
            new(
                "GalleryDarkExit",
                VillaRoomId.Gallery,
                Position: new Vector2d(53.4, 38.8),
                Facing: new Vector2d(0.0, -1.0),
                RecessBounds: new AxisAlignedBox2d(new Vector2d(52.0, 38.2), new Vector2d(54.8, 39.9)))
        };

        // ---------------- Existing Ghost Spawns (Warden, Guard, Lurker, Shade) ----------------
        var spawns = new List<VillaGhostSpawn>
        {
            // Entrance Hall: awake from start so standing still never wins
            new(1, VillaRoomId.EntranceHall, "guard", new Vector2d(30.0, 14.5), new Vector2d(30.0, 5.2)),
            new(2, VillaRoomId.EntranceHall, "shade", new Vector2d(26.5, 11.5), new Vector2d(30.0, 5.2)),

            // Conservatory (Route A)
            new(3, VillaRoomId.Conservatory, "lurker", new Vector2d(7.5, 7.2), new Vector2d(12.0, 11.0)),
            new(4, VillaRoomId.Conservatory, "shade", new Vector2d(12.5, 12.2), new Vector2d(10.0, 9.6)),

            // Library (Route A)
            new(5, VillaRoomId.Library, "guard", new Vector2d(9.8, 30.5), new Vector2d(9.8, 25.0)),
            new(6, VillaRoomId.Library, "lurker", new Vector2d(5.6, 26.0), new Vector2d(9.8, 28.0)),

            // Kitchen (Route B): bright two-light hearth duel against the Guard (a Shade here fled to far corners with 0 attacks/fight)
            new(7, VillaRoomId.Kitchen, "guard", new Vector2d(49.0, 10.8), new Vector2d(46.0, 12.0)),

            // Gallery (Route B)
            new(9, VillaRoomId.Gallery, "guard", new Vector2d(50.0, 31.2), new Vector2d(50.0, 26.0)),
            new(10, VillaRoomId.Gallery, "lurker", new Vector2d(46.8, 27.5), new Vector2d(50.0, 30.0)),

            // House Chapel (Final Guardian before the Door to the Kuester)
            new(11, VillaRoomId.HouseChapel, "warden", new Vector2d(30.0, 34.8), new Vector2d(30.0, 31.5))
        };

        return new VillaLayout(
            outer,
            rooms,
            obstacles,
            roomLights,
            kuesterDarkExits,
            spawns,
            hunterStart: new Vector2d(30.0, 4.2),
            chandelierPos: new Vector2d(30.0, 14.5),
            chandelierAnchorId: chandelierAnchorId,
            chandelierLightId: chandelierLightId,
            shortcutGateId: shortcutGateId,
            shortcutLatchPos: new Vector2d(30.0, 29.0),
            shortcutLatchRadius: 2.1,
            kuesterDoorPos: new Vector2d(30.0, 39.4));
    }

    public static DuelGhost SpawnGhost(VillaGhostSpawn spawn, VillaRoomDef? room = null)
    {
        var g = spawn.Archetype switch
        {
            "warden" => DuelGhost.Warden(spawn.Position, spawn.PatrolTarget, spawn.Id),
            "lurker" => DuelGhost.Lurker(spawn.Position, spawn.PatrolTarget, spawn.Id),
            "shade" => DuelGhost.Shade(spawn.Position, spawn.Id),
            _ => DuelGhost.Guard(spawn.Position, spawn.PatrolTarget, spawn.Id, firm: false)
        };
        g.HomeBounds = room?.Bounds;
        g.Asleep = spawn.Room != VillaRoomId.EntranceHall;
        return g;
    }
}
