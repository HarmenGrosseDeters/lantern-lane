using Godot;
using g3;
using LanternLane.Vigil.Core.Duel;
using LanternLane.Vigil.Core.Geometry;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// Measures how well a fight can be followed from each <see cref="Eye"/>: whole fights of the practice players, without drawing them.
/// Start: godot --headless res://Room3D/DuelRoom3D.tscn -- --check-views=20, with --loft only the fights on the stairs to the organ loft, with --library only those in the library.
/// </summary>
public static class EyeCheck
{
    public static void Run(int fights, Camera3D cam, Func<DuelSimulation, Vector2d> middle, bool library = false)
    {
        foreach (var eye in new[] { Eye.High, Eye.Low })
            foreach (var (name, play) in library ? InTheLibrary() : new (string, Action<uint, Action<DuelSimulation>>)[]
            {
                ("adapting", (seed, watch) => DuelBots.Play(DuelBots.Adapting, seed, 120, (s, _) => watch(s))),
                ("salter", (seed, watch) => DuelBots.Play(DuelBots.Salter, seed, 120, (s, _) => watch(s))),
                ("always back", (seed, watch) => DuelBots.Play(DuelBots.Always(Habit.DodgeBack), seed, 120, (s, _) => watch(s))),
                ("crypt adapt", (seed, watch) => DuelBots.Play(BellRingerBots.BellAdapting, seed, 120, (s, _) => watch(s), fight: s => DuelSimulation.LowCrypt(seed: s, withLurker: true))),
                ("crypt lure", (seed, watch) => DuelBots.Play(BellRingerBots.LureAndMix, seed, 120, (s, _) => watch(s), fight: s => DuelSimulation.LowCrypt(seed: s, withLurker: true))),
                ("hall", (seed, watch) => DuelBots.Play(DuelBots.Adapting, seed, 120, (s, _) => watch(s), k => new DuelSimulation(EntranceHall.Room(), k))),
                ("hall, back", (seed, watch) => DuelBots.Play(DuelBots.Always(Habit.DodgeBack), seed, 120, (s, _) => watch(s), k => new DuelSimulation(EntranceHall.Room(), k)))
            }.Concat(Enumerable.Range(0, DuelRooms.All.Count).Select(k => ($"room {k + 1}", (Action<uint, Action<DuelSimulation>>)((seed, watch) => DuelPupil.Play(k, seed, watch: (s, _) => watch(s)))))).Where(_ => Stage.Loft == null).Concat(Stage.Loft == null ? [] : OnTheStairs()))
            {
                (cam.Fov, cam.KeepAspect) = (eye.Lens, Camera3D.KeepAspectEnum.Height);
                double time = 0, hunterOut = 0, wardenOut = 0, lurkerOut = 0, hunterHid = 0, closed = 0, wardenHid = 0, opened = 0, strikeOut = 0, longest = 0;
                List<double> error = new(), plain = new();
                for (uint seed = 1; seed <= fights; seed++)
                {
                    Vector2d look = default;
                    double run = 0, rise = 0;
                    bool started = false;
                    int count = 0;
                    play(seed, s =>
                    {
                        look = started ? look + (middle(s) - look) * (1 - Math.Exp(-3.0 * DuelSimulation.Dt)) : middle(s);
                        double ground = 0.8 * Stage.Ground(s.Hunter);
                        rise = started ? rise + (ground - rise) * (1 - Math.Exp(-3.0 * DuelSimulation.Dt)) : ground;
                        started = true;
                        eye.Aim(cam, look, rise);
                        var view = (cam.GlobalPosition, cam.GlobalBasis.Inverse(), eye.Lens);
                        // every fourth step is enough
                        if (count++ % 4 != 0) return;
                        const double dt = 4 * DuelSimulation.Dt;
                        time += dt;
                        if (!Shown(view, s.Hunter)) hunterOut += dt;
                        bool hid = Covered(s, cam.GlobalPosition, s.Hunter);
                        if (hid) hunterHid += dt;
                        if (hid && Covered(s, cam.GlobalPosition, s.Hunter, name.StartsWith("hall") ? 0.3 : 0.7)) closed += dt;
                        run = hid ? run + dt : 0;
                        if (eye.Deep && s.Level.Obstacles.Any(o => o.Active && o.Kind == ObstacleKind.BrittlePillar && Sight.Hides(MeshBin.ToGame(cam.GlobalPosition), cam.GlobalPosition.Y, VigilLevelGeometry.ComputeCentroid(o.Polygon.Outer), ChoirPlace.Reach(o), ChoirPlace.Foot, s.Hunter, 0.9) > 0.5)) opened += dt;
                        longest = Math.Max(longest, run);
                        foreach (var g in s.Ghosts.Where(g => g.Alive))
                        {
                            bool there = Shown(view, g.Position), warden = g.Kind is GhostKind.Warden or GhostKind.BellRinger;
                            if (!there) { if (warden) wardenOut += dt; else lurkerOut += dt; }
                            if (!there && g.Mood == GhostMood.Windup) strikeOut += dt;
                            if (warden && Covered(s, cam.GlobalPosition, g.Position)) wardenHid += dt;
                            double far = (g.Position - s.Hunter).Length;
                            if (far is < 0.8 or > 3.5) continue;
                            foreach (double h in new[] { 0.3, 1.5 })
                            {
                                var ray = (Stage.At(g.Position, h) - cam.GlobalPosition).Normalized();
                                var aim = Eye.Mouse(cam.GlobalPosition, ray, s) - s.Hunter;
                                plain.Add(Math.Abs(Turn(Stage.MouseAt(cam.GlobalPosition, ray, 0.9 + Stage.Ground(s.Hunter)) - s.Hunter, g.Position - s.Hunter)));
                                error.Add(Math.Abs(Turn(aim, g.Position - s.Hunter)));
                            }
                        }
                    });
                }
                error.Sort();
                plain.Sort();
                GD.Print($"view {(eye == Eye.Low ? "low " : "high")} {name,-11} of {time:0} s: outside the picture hunter {hunterOut / time:0.0%}, warden {wardenOut / time:0.0%}, lurker {lurkerOut / time:0.0%}, while winding up {strikeOut / time:0.0%}; behind stone hunter {hunterHid / time:0.0%} (longest {longest:0.0} s, of it behind stone that stays closed {closed / time:0.0%}), warden {wardenHid / time:0.0%}; hunter behind an opened shaft {opened / time:0.0%}; aim at feet or head off by {error[error.Count / 2]:0.0} degrees, one in twenty {error[(int)(error.Count * 0.95)]:0.0} (on a plane {plain[plain.Count / 2]:0.0}, {plain[(int)(plain.Count * 0.95)]:0.0})");
            }
    }

    private static IEnumerable<(string, Action<uint, Action<DuelSimulation>>)> InTheLibrary() =>
        from who in new[] { ("adapting", DuelBots.Adapting), ("always back", DuelBots.Always(Habit.DodgeBack)), ("always left", DuelBots.Always(Habit.DodgeLeft)) }
        select ($"library {who.Item1}", (Action<uint, Action<DuelSimulation>>)((seed, watch) =>
            DuelBots.Play(who.Item2, seed, 120, (s, _) => watch(s), n => Core.Villa.Library.Fight(n))));

    /// <summary>The same players at the foot of the stairs, half way up and at the top.</summary>
    private static IEnumerable<(string, Action<uint, Action<DuelSimulation>>)> OnTheStairs() =>
        from place in new[] { ("foot", -1.1), ("half way", -0.4), ("top", 0.5) }
        select ($"loft {place.Item1}", (Action<uint, Action<DuelSimulation>>)((seed, watch) =>
            DuelBots.Play(DuelBots.UpThere(DuelBots.Adapting, place.Item2), seed, 120, (s, _) => watch(s), n => new DuelSimulation(DuelRoom.ChoirWithLoft(), n))));

    private static double Turn(Vector2d a, Vector2d b) => Math.Atan2(a.x * b.y - a.y * b.x, a.Dot(b)) * 180 / Math.PI;

    /// <summary>Feet and head are in the picture, for a screen of 16 by 9.</summary>
    private static bool Shown((Vector3 At, Basis Turn, float Lens) view, Vector2d p)
    {
        foreach (double h in new[] { 0.1, 1.5 })
        {
            var v = view.Turn * (Stage.At(p, h) - view.At);
            double t = Math.Tan(view.Lens * Math.PI / 360), y = v.Y / -v.Z / t, x = v.X / -v.Z / t * 9 / 16;
            if (v.Z > 0 || Math.Abs(x) > 0.98 || Math.Abs(y) > 0.98) return false;
        }
        return true;
    }

    /// <summary>
    /// The breast of a figure is behind a pillar, which the shader then opens around it. With <paramref name="clear"/>: behind one that stays
    /// closed, because its face is less than that much nearer to the camera.
    /// </summary>
    private static bool Covered(DuelSimulation s, Vector3 camera, Vector2d p, double clear = 0)
    {
        Vector2d c = MeshBin.ToGame(camera), d = p - c;
        double far = d.Length;
        // where the line of sight comes below the top of the pillars
        double below = (camera.Y - ChoirPlace.Foot) / (camera.Y - 0.9);
        for (double t = below; t < 1 - 0.2 / far; t += 0.05 / far)
            if (s.Level.Obstacles.Any(o => o.Active && o.Polygon.Outer.Contains(c + d * t))) return clear == 0 || far * (1 - t) < clear;
        return false;
    }
}
