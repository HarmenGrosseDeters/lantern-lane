using g3;
using LanternLane.Vigil.Core.Combat;
using LanternLane.Vigil.Core.Geometry;

namespace LanternLane.Vigil.Core.World;

public sealed record RoomZoneDef(string Id, string Title, AxisAlignedBox2d Bounds, string AmbientHint);

public sealed record WorldBlueprint(
    Polygon2d OuterBoundary,
    Vector2d PlayerSpawn,
    List<LevelObstacle> Obstacles,
    List<GhostEntity> Ghosts,
    List<ShrineEntity> Shrines,
    List<ShortcutLeverEntity> Levers,
    List<WorldPickup> Pickups,
    List<MirrorPrismEntity> PermanentMirrors,
    List<RoomZoneDef> Rooms);

/// <summary>
/// Hand-built 4-area vertical slice ("Die Alte Kapelle"):
///   1. Vorhof-Schrein (Safe Shrine checkpoint, brittle gravestone hiding a relic, locked Shortcut Gate)
///   2. Verfallenes Kirchenschiff (Brittle colonnade pillars, Lantern Stalker + armored Chain Warden)
///   3. Spiegel-Kreuzgang (Permanent brass mirror + Mirror Prism pickup, two ethereal Mirror Wraiths)
///   4. Glocken-Sanktuarium (Shortcut Lever back to Shrine, 4 brittle boss pillars, Der Küster von St. Grauen)
/// </summary>
public static class ChapelLayout
{
    public const int ShortcutGateObstacleId = 109;

    public static WorldBlueprint BuildFullChapel()
    {
        var outer = new Polygon2d(Rect(0.0, 0.0, 48.0, 34.0));
        int nextObsId = 100;
        var obstacles = new List<LevelObstacle>
        {
            // Structural dividing walls (clean overlaps merged via Clipper2 Difference)
            VigilLevelGeometry.CreateObstacle(nextObsId++, "Nordwest-Mauer", ObstacleKind.SolidWall, Rect(0.0, 15.2, 6.5, 16.8), extrudeHeight: 2.6, integrity: 999),
            VigilLevelGeometry.CreateObstacle(nextObsId++, "Mittel-Trennwand", ObstacleKind.SolidWall, Rect(11.5, 15.2, 26.8, 16.8), extrudeHeight: 2.6, integrity: 999),
            VigilLevelGeometry.CreateObstacle(nextObsId++, "Kreuzgang-Südwand-West", ObstacleKind.SolidWall, Rect(26.0, 15.2, 34.5, 16.8), extrudeHeight: 2.6, integrity: 999),
            VigilLevelGeometry.CreateObstacle(nextObsId++, "Kreuzgang-Südwand-Ost", ObstacleKind.SolidWall, Rect(40.5, 15.2, 48.0, 16.8), extrudeHeight: 2.6, integrity: 999),
            VigilLevelGeometry.CreateObstacle(nextObsId++, "Schiff-Ostwand-Süd", ObstacleKind.SolidWall, Rect(25.2, 16.4, 26.8, 22.5), extrudeHeight: 2.6, integrity: 999),
            VigilLevelGeometry.CreateObstacle(nextObsId++, "Schiff-Ostwand-Nord", ObstacleKind.SolidWall, Rect(25.2, 27.5, 26.8, 34.0), extrudeHeight: 2.6, integrity: 999),
            VigilLevelGeometry.CreateObstacle(nextObsId++, "Vorhof-Ostwand-Süd", ObstacleKind.SolidWall, Rect(15.2, 0.0, 16.8, 6.5), extrudeHeight: 2.6, integrity: 999),
            VigilLevelGeometry.CreateObstacle(nextObsId++, "Vorhof-Ostwand-Nord", ObstacleKind.SolidWall, Rect(15.2, 10.5, 16.8, 15.6), extrudeHeight: 2.6, integrity: 999),

            // Altar divider inside Mirror Cloister
            VigilLevelGeometry.CreateObstacle(nextObsId++, "Spiegel-Altarwand", ObstacleKind.SolidWall, Rect(34.8, 21.5, 37.2, 27.8), extrudeHeight: 2.2, integrity: 999),

            // Locked Soulslite Shortcut Gate (id 109) connecting Sanctuary directly back to Courtyard Shrine
            VigilLevelGeometry.CreateObstacle(ShortcutGateObstacleId, "Eisen-Abkürzungstor", ObstacleKind.ShortcutGate, Rect(15.4, 6.5, 16.6, 10.5), extrudeHeight: 2.3, integrity: 999),

            // Courtyard brittle gravestone (introductory Voronoi smash target!)
            VigilLevelGeometry.CreateObstacle(200, "Brüchiger Grabstein", ObstacleKind.BrittlePillar, Octagon(11.4, 4.2, 0.95), extrudeHeight: 1.5, integrity: 1),

            // Ruined Nave pillars (3 brittle + 1 solid)
            VigilLevelGeometry.CreateObstacle(201, "Kirchenschiff-Säule SW", ObstacleKind.BrittlePillar, Octagon(7.5, 21.8, 0.92), extrudeHeight: 1.9, integrity: 1),
            VigilLevelGeometry.CreateObstacle(202, "Kirchenschiff-Säule SO", ObstacleKind.BrittlePillar, Octagon(15.5, 21.8, 0.92), extrudeHeight: 1.9, integrity: 1),
            VigilLevelGeometry.CreateObstacle(203, "Kirchenschiff-Säule NO", ObstacleKind.BrittlePillar, Octagon(15.5, 28.6, 0.92), extrudeHeight: 1.9, integrity: 1),
            VigilLevelGeometry.CreateObstacle(204, "Kirchenschiff-Säule NW", ObstacleKind.SolidPillar, Octagon(7.5, 28.6, 0.92), extrudeHeight: 2.2, integrity: 999),

            // Bell Sanctuary boss arena brittle pillars (smashable by Heavy Attacks or Boss swings!)
            VigilLevelGeometry.CreateObstacle(210, "Sanktuarium-Säule SW", ObstacleKind.BrittlePillar, Octagon(26.5, 4.4, 0.90), extrudeHeight: 2.0, integrity: 1),
            VigilLevelGeometry.CreateObstacle(211, "Sanktuarium-Säule NW", ObstacleKind.BrittlePillar, Octagon(26.5, 11.6, 0.90), extrudeHeight: 2.0, integrity: 1),
            VigilLevelGeometry.CreateObstacle(212, "Sanktuarium-Säule SO", ObstacleKind.BrittlePillar, Octagon(39.5, 4.4, 0.90), extrudeHeight: 2.0, integrity: 1),
            VigilLevelGeometry.CreateObstacle(213, "Sanktuarium-Säule NO", ObstacleKind.BrittlePillar, Octagon(39.5, 11.6, 0.90), extrudeHeight: 2.0, integrity: 1),
        };

        var ghosts = new List<GhostEntity>
        {
            new(1, "Laternen-Schleicher", GhostArchetype.LanternStalker, new Vector2d(11.8, 25.4)),
            new(2, "Ketten-Wächter", GhostArchetype.ChainWarden, new Vector2d(20.6, 25.0)),
            new(3, "Spiegel-Schemen I", GhostArchetype.MirrorWraith, new Vector2d(41.8, 28.2)),
            new(4, "Spiegel-Schemen II", GhostArchetype.MirrorWraith, new Vector2d(41.2, 20.6)),
            new(5, "Der Küster von St. Grauen", GhostArchetype.SextonBoss, new Vector2d(33.2, 8.0))
        };

        var shrines = new List<ShrineEntity>
        {
            new() { Id = 1, Name = "Vorhof-Laterne", Position = new Vector2d(7.5, 8.0) }
        };

        var levers = new List<ShortcutLeverEntity>
        {
            new() { Id = 1, TargetGateObstacleId = ShortcutGateObstacleId, Position = new Vector2d(18.6, 8.5) }
        };

        var pickups = new List<WorldPickup>
        {
            new() { Id = 1, Position = new Vector2d(13.2, 3.0), Label = "Relikt: Salzschritt-Talisman", GrantsRelic = RelicKind.SaltStepCharm },
            new() { Id = 2, Position = new Vector2d(3.8, 30.8), Label = "Falle: Eisen-Ankerfalle", GrantsTrap = TrapKind.AnchorTrap },
            new() { Id = 3, Position = new Vector2d(22.6, 31.0), Label = "Relikt: Splitter-Wappen", GrantsRelic = RelicKind.ShatterGuardCrest },
            new() { Id = 4, Position = new Vector2d(29.2, 30.8), Label = "Falle: Spiegel-Prisma", GrantsTrap = TrapKind.MirrorPrism },
            new() { Id = 5, Position = new Vector2d(44.8, 30.8), Label = "Falle: Glocken-Köder", GrantsTrap = TrapKind.BellLure },
            new() { Id = 6, Position = new Vector2d(44.8, 19.2), Label = "Relikt: Echo-Linse", GrantsRelic = RelicKind.EchoLens },
            new() { Id = 7, Position = new Vector2d(20.2, 13.4), Label = "Relikt: Anker-Leiter", GrantsRelic = RelicKind.AnchorConduit }
        };

        var permanentMirrors = new List<MirrorPrismEntity>
        {
            // Angled sanctuary brass mirror bouncing light around the Mirror Cloister altar wall
            new()
            {
                Id = 9001,
                Position = new Vector2d(32.5, 31.4),
                Normal = new Vector2d(0.65, -0.76).Normalized,
                HalfWidth = 1.15,
                Permanent = true
            }
        };

        var rooms = new List<RoomZoneDef>
        {
            new("courtyard", "I · Vorhof-Schrein", new AxisAlignedBox2d(0, 0, 16, 16), "Ruhiger Schrein — [E] Rasten, Schwerer Hieb zerschmettert brüchigen Stein."),
            new("nave", "II · Verfallenes Kirchenschiff", new AxisAlignedBox2d(0, 16, 26, 34), "Laternenlicht manifestiert Geister. Perfekter Parry bricht Rüstung."),
            new("cloister", "III · Spiegel-Kreuzgang", new AxisAlignedBox2d(26, 16, 48, 34), "Lenke Laternenlicht über Spiegel-Prismen um die Altarwand."),
            new("sanctuary", "IV · Glocken-Sanktuarium", new AxisAlignedBox2d(16, 0, 48, 16), "Der Küster von St. Grauen — Abkürzungshebel im Westen.")
        };

        return new WorldBlueprint(outer, new Vector2d(4.4, 8.0), obstacles, ghosts, shrines, levers, pickups, permanentMirrors, rooms);
    }

    /// <summary>Compact 22x16 single-room duel arena for focused combat/geometry unit tests.</summary>
    public static WorldBlueprint BuildCombatTestArena()
    {
        var outer = new Polygon2d(Rect(0.0, 0.0, 22.0, 16.0));
        var obstacles = new List<LevelObstacle>
        {
            VigilLevelGeometry.CreateObstacle(301, "Arena-Säule West", ObstacleKind.BrittlePillar, Octagon(8.0, 8.0, 1.0), extrudeHeight: 1.8, integrity: 1),
            VigilLevelGeometry.CreateObstacle(302, "Arena-Säule Ost", ObstacleKind.SolidPillar, Octagon(14.0, 8.0, 1.0), extrudeHeight: 2.0, integrity: 999)
        };
        var ghosts = new List<GhostEntity>
        {
            new(10, "Ketten-Wächter", GhostArchetype.ChainWarden, new Vector2d(17.5, 8.0))
        };
        var shrines = new List<ShrineEntity>
        {
            new() { Id = 1, Name = "Arena-Laterne", Position = new Vector2d(2.4, 8.0) }
        };
        var rooms = new List<RoomZoneDef>
        {
            new("arena", "Kampf-Arena", new AxisAlignedBox2d(0, 0, 22, 16), "Übungsarena")
        };
        return new WorldBlueprint(outer, new Vector2d(4.2, 8.0), obstacles, ghosts, shrines,
            new List<ShortcutLeverEntity>(), new List<WorldPickup>(), new List<MirrorPrismEntity>(), rooms);
    }

    private static Vector2d[] Rect(double x0, double y0, double x1, double y1) =>
        new[]
        {
            new Vector2d(x0, y0),
            new Vector2d(x1, y0),
            new Vector2d(x1, y1),
            new Vector2d(x0, y1)
        };

    private static Vector2d[] Octagon(double cx, double cy, double r)
    {
        var pts = new Vector2d[8];
        for (int i = 0; i < 8; i++)
        {
            double a = (Math.PI * 2.0 * i / 8.0) + Math.PI / 8.0;
            pts[i] = new Vector2d(cx + Math.Cos(a) * r, cy + Math.Sin(a) * r);
        }
        return pts;
    }
}
