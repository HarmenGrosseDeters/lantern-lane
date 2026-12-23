using Godot;
using g3;
using LanternLane.Vigil.Core.Duel;
using LanternLane.Vigil.Core.Villa;
using LanternLane.Vigil.Godot.Room3D;

namespace LanternLane.Vigil.Godot.Villa;

/// <summary>
/// Measures each of the six Villa rooms under <see cref="Eye.High"/> and <see cref="Eye.Low"/>
/// over whole fights of the practice player (matching <see cref="EyeCheck"/>).
/// Start: godot --headless res://Villa/VillaRoom3D.tscn -- --check-views=15
/// </summary>
public static class VillaEyeCheck
{
    private static readonly VillaRoomId[] AllRooms =
    {
        VillaRoomId.EntranceHall,
        VillaRoomId.Conservatory,
        VillaRoomId.Library,
        VillaRoomId.Kitchen,
        VillaRoomId.Gallery,
        VillaRoomId.HouseChapel
    };

    public static Vector2d RoomEntryPoint(VillaRoomId room, VillaLayout layout) => room switch
    {
        VillaRoomId.EntranceHall => layout.HunterStart,
        VillaRoomId.Conservatory => new Vector2d(17.6, 14.6),
        VillaRoomId.Library => new Vector2d(9.8, 21.8),
        VillaRoomId.Kitchen => new Vector2d(42.4, 14.6),
        VillaRoomId.Gallery => new Vector2d(50.2, 21.8),
        _ => new Vector2d(22.2, 33.6)
    };

    public static void Run(int fights, Camera3D cam, Func<VillaSimulation, Vector2d> middle, bool diag = false)
    {
        foreach (var eye in new[] { Eye.High, Eye.Low })
        {
            (cam.Fov, cam.KeepAspect) = (eye.Lens, Camera3D.KeepAspectEnum.Height);
            foreach (var roomId in AllRooms)
            {
                double time = 0, hunterOut = 0, bossOut = 0, otherOut = 0, hunterHid = 0, bossHid = 0, strikeOut = 0, longest = 0;
                List<double> error = new(), plain = new();
                string roomLabel = roomId.ToString();
                var ghostAttacks = new Dictionary<int, (string Kind, int Windups, int Attacks)>();

                for (uint seed = 1; seed <= fights; seed++)
                {
                    var sim = new VillaSimulation(seed: seed, lightMode: VillaLightMode.TwoLights);
                    roomLabel = sim.Layout.GetRoom(roomId).DisplayName;
                    sim.Hunter = RoomEntryPoint(roomId, sim.Layout);

                    // Isolate this room's combat encounter cleanly
                    foreach (var g in sim.Ghosts)
                    {
                        if (g.Spawn.Room == roomId)
                        {
                            g.Awake = true;
                            if (!ghostAttacks.ContainsKey(g.Spawn.Id))
                                ghostAttacks[g.Spawn.Id] = (g.Spawn.Archetype, 0, 0);
                        }
                        else
                        {
                            g.Awake = false;
                            g.Ghost.Mood = GhostMood.Gone;
                        }
                    }

                    var prevMood = sim.Ghosts.Where(g => g.Spawn.Room == roomId).ToDictionary(g => g.Spawn.Id, g => g.Ghost.Mood);

                    // Step once so CurrentRoom & light field initialize to roomId
                    sim.Step(new DuelInput(Vector2d.Zero, sim.Layout.GetRoom(roomId).Center), computeDarkPolygons: false);

                    var waypoints = new[] { sim.Layout.GetRoom(roomId).Center };
                    int wpIndex = 0, cutPhase = 0;
                    Vector2d cutStart = Vector2d.Zero, cutEnd = Vector2d.Zero;
                    Vector2d look = middle(sim);
                    double run = 0;
                    int count = 0;
                    int maxTicks = (int)(90.0 / VillaSimulation.Dt);

                    for (int t = 0; t < maxTicks && !sim.Lost && sim.Ghosts.Any(g => g.Spawn.Room == roomId && g.Ghost.Alive); t++)
                    {
                        var inp = VillaBots.StepRouteAgent(sim, waypoints, ref wpIndex, cutChandelier: false, ref cutPhase, ref cutStart, ref cutEnd);
                        sim.Step(inp, computeDarkPolygons: false);

                        foreach (var st in sim.Ghosts)
                        {
                            if (st.Spawn.Room != roomId) continue;
                            var m = st.Ghost.Mood;
                            if (m != prevMood[st.Spawn.Id])
                            {
                                var cur = ghostAttacks[st.Spawn.Id];
                                if (m == GhostMood.Windup) ghostAttacks[st.Spawn.Id] = (cur.Kind, cur.Windups + 1, cur.Attacks);
                                else if (m == GhostMood.Attack) ghostAttacks[st.Spawn.Id] = (cur.Kind, cur.Windups, cur.Attacks + 1);
                                prevMood[st.Spawn.Id] = m;
                            }
                        }

                        var targetMid = middle(sim);
                        look += (targetMid - look) * (1 - Math.Exp(-3.0 * VillaSimulation.Dt));
                        eye.Aim(cam, look);
                        var view = (cam.GlobalPosition, cam.GlobalBasis.Inverse(), eye.Lens);

                        if (count++ % 4 != 0) continue;
                        const double dt = 4 * VillaSimulation.Dt;
                        time += dt;

                        if (!Shown(view, sim.Hunter)) hunterOut += dt;
                        bool hid = Covered(sim, roomId, cam.GlobalPosition, sim.Hunter, eye.Deep);
                        if (hid) hunterHid += dt;
                        run = hid ? run + dt : 0;
                        longest = Math.Max(longest, run);

                        foreach (var st in sim.Ghosts)
                        {
                            if (st.Spawn.Room != roomId || !st.Ghost.Alive) continue;
                            var g = st.Ghost;
                            bool there = Shown(view, g.Position);
                            bool primary = g.Kind == GhostKind.Warden;
                            if (!there) { if (primary) bossOut += dt; else otherOut += dt; }
                            if (!there && g.Mood == GhostMood.Windup)
                            {
                                strikeOut += dt;
                                if (diag && eye == Eye.Low)
                                {
                                    var rel = g.Position - sim.Hunter;
                                    var off = look - sim.Hunter;
                                    GD.Print($"  [WINDUP_OUT] {roomLabel} seed={seed} t={sim.Time:0.00}s ghost={st.Spawn.Archetype}#{st.Spawn.Id} " +
                                             $"camMid=({look.x:0.00},{look.y:0.00}) targetMid=({targetMid.x:0.00},{targetMid.y:0.00}) " +
                                             $"hunter=({sim.Hunter.x:0.00},{sim.Hunter.y:0.00}) ghostPos=({g.Position.x:0.00},{g.Position.y:0.00}) " +
                                             $"dGhost=({rel.x:+0.00;-0.00},{rel.y:+0.00;-0.00} |{rel.Length:0.00}m|) camOff=({off.x:+0.00;-0.00},{off.y:+0.00;-0.00})");
                                }
                            }
                            if (primary && Covered(sim, roomId, cam.GlobalPosition, g.Position, eye.Deep)) bossHid += dt;

                            double far = (g.Position - sim.Hunter).Length;
                            if (far is < 0.8 or > 3.5) continue;
                            foreach (double h in new[] { 0.3, 1.5 })
                            {
                                var ray = (MeshBin.ToGodot(g.Position, h) - cam.GlobalPosition).Normalized();
                                var aim = Eye.Mouse(cam.GlobalPosition, ray, sim.Duel) - sim.Hunter;
                                plain.Add(Math.Abs(Turn(Stage.MouseAt(cam.GlobalPosition, ray) - sim.Hunter, g.Position - sim.Hunter)));
                                error.Add(Math.Abs(Turn(aim, g.Position - sim.Hunter)));
                            }
                        }
                    }
                }

                error.Sort();
                plain.Sort();
                double medErr = error.Count > 0 ? error[error.Count / 2] : 0;
                double p95Err = error.Count > 0 ? error[(int)(error.Count * 0.95)] : 0;
                double medPlain = plain.Count > 0 ? plain[plain.Count / 2] : 0;
                double p95Plain = plain.Count > 0 ? plain[(int)(plain.Count * 0.95)] : 0;
                GD.Print($"villa view {(eye == Eye.Low ? "low " : "high")} {roomLabel,-14} of {time:0} s: outside the picture hunter {hunterOut / Math.Max(time, 1e-6):0.0%}, primary {bossOut / Math.Max(time, 1e-6):0.0%}, secondary {otherOut / Math.Max(time, 1e-6):0.0%}, while winding up {strikeOut / Math.Max(time, 1e-6):0.0%}; behind stone hunter {hunterHid / Math.Max(time, 1e-6):0.0%} (longest {longest:0.0} s), primary {bossHid / Math.Max(time, 1e-6):0.0%}; aim at feet or head off by {medErr:0.0} degrees, one in twenty {p95Err:0.0} (on a plane {medPlain:0.0}, {p95Plain:0.0})");
                if (diag && eye == Eye.Low)
                {
                    foreach (var (id, info) in ghostAttacks.OrderBy(kv => kv.Key))
                        GD.Print($"  [ATTACKS] {roomLabel} {info.Kind}#{id}: windups={info.Windups} ({info.Windups / (double)fights:0.00}/fight), attacks={info.Attacks} ({info.Attacks / (double)fights:0.00}/fight)");
                }
            }
        }
    }

    private static double Turn(Vector2d a, Vector2d b) => Math.Atan2(a.x * b.y - a.y * b.x, a.Dot(b)) * 180 / Math.PI;

    private static bool Shown((Vector3 At, Basis Turn, float Lens) view, Vector2d p)
    {
        foreach (double h in new[] { 0.1, 1.5 })
        {
            var v = view.Turn * (MeshBin.ToGodot(p, h) - view.At);
            double t = Math.Tan(view.Lens * Math.PI / 360), y = v.Y / -v.Z / t, x = v.X / -v.Z / t * 9 / 16;
            if (v.Z > 0 || Math.Abs(x) > 0.98 || Math.Abs(y) > 0.98) return false;
        }
        return true;
    }

    private static bool IsSouthDividerOf(VillaObstacleDef def, VillaRoomId room) =>
        (room == VillaRoomId.Library && def.Name is "WallConsLibWest" or "WallConsLibEast") ||
        (room == VillaRoomId.Gallery && def.Name is "WallKitGalWest" or "WallKitGalEast") ||
        (room == VillaRoomId.HouseChapel && def.Name is "WallHallChapelWest" or "WallHallChapelEast");

    private static bool Covered(VillaSimulation s, VillaRoomId room, Vector3 camera, Vector2d p, bool deep)
    {
        Vector2d c = MeshBin.ToGame(camera), d = p - c;
        double far = d.Length;
        if (far < 0.3) return false;

        // Walk ray from camera to chest (0.9 m) checking any opaque solid obstacle whose visible height exceeds the ray height
        double start = Math.Clamp((camera.Y - 3.6) / (camera.Y - 0.9), 0.05, 0.95);
        for (double t = start; t < 1 - 0.2 / far; t += 0.05 / far)
        {
            double rayZ = camera.Y + (0.9 - camera.Y) * t;
            var q = c + d * t;
            foreach (var o in s.Geometry.Obstacles)
            {
                if (!o.Active || !o.Def.BlocksLight) continue;
                double visH = deep && IsSouthDividerOf(o.Def, room) ? 0.48 : o.Def.Height;
                if (visH < rayZ) continue;
                if (o.Geometry.Polygon.Outer.Contains(q)) return true;
            }
        }
        return false;
    }
}
