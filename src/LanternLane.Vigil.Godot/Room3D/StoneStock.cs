using System.Collections.Concurrent;
using g3;
using LanternLane.Vigil.Core.Duel;
using LanternLane.Vigil.Core.Geometry;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// Every way a pillar can break, worked out beside the game while its room opens. A blow bites at one of <see cref="StoneBreak.Places"/>
/// places and the next one fells the stump, so one outline has twice that many results, and pillars of the same outline share them.
/// All of it lies around the middle of the pillar. Without the stock each break would be computed in the middle of a blow, with several
/// of them at once in each other's way while the ghost still turns.
/// </summary>
public static class StoneStock
{
    private static readonly ConcurrentDictionary<string, Lazy<StoneSolid.Broken>> ready = new();
    private static readonly HashSet<string> begun = new();

    /// <summary>The name of an outline around its own middle.</summary>
    public static string Name(GeneralPolygon2d outline) => string.Join(' ', outline.Outer.Vertices.Select(Name));

    private static string Name(Vector2d v) => $"{(int)Math.Round(v.x * 100)},{(int)Math.Round(v.y * 100)}";

    /// <summary>The name of what a blow makes of the stone with that name.</summary>
    public static string Name(string stone, StoneBreak b)
    {
        if (b.Bite == null) return stone + "/fell";
        var at = b.Impact - VigilLevelGeometry.ComputeCentroid(b.Before.Outer);
        return $"{stone}/{Name(at)}";
    }

    public static Lazy<StoneSolid.Broken>? Find(string name) => ready.GetValueOrDefault(name);

    /// <summary>Starts on an outline the first time it is seen.</summary>
    public static void Fill(string name, GeneralPolygon2d outline, DMesh3[] drums)
    {
        if (!begun.Add(name)) return;
        var o = VigilLevelGeometry.CreateObstacle(0, "", ObstacleKind.BrittlePillar, outline.Outer.Vertices.ToArray(), 2);
        var order = new List<Lazy<StoneSolid.Broken>>();
        var falls = new List<Lazy<StoneSolid.Broken>>();
        for (int k = 0; k < StoneBreak.Places; k++)
        {
            double a = 2 * Math.PI * k / StoneBreak.Places;
            var d = new Vector2d(Math.Cos(a), Math.Sin(a));
            var b = StoneBreak.Of(o, d * (outline.Bounds.DiagonalLength / 2 + 0.3), -d);
            var bitten = Later(Name(name, b), () => StoneSolid.Break(b, drums, outline.Outer, 1));
            order.Add(bitten);
            if (b.Stays == null) continue;
            var stump = VigilLevelGeometry.CreateObstacle(0, "", ObstacleKind.BrittlePillar, b.Stays.Outer.Vertices.ToArray(), 2);
            falls.Add(Later(Name(name, b) + "/fell", () => StoneSolid.Break(StoneBreak.Whole(stump), bitten.Value.Rest, outline.Outer, 1)));
        }
        // one quiet thread: the fight has begun, and a blow that comes before its turn is worked out at once by whoever needs it
        new Thread(() =>
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            foreach (var l in order.Concat(falls))
                try { GC.KeepAlive(l.Value); }
                catch (Exception e) { global::Godot.GD.PushError($"a pillar cannot break: {e.Message}"); }
            global::Godot.GD.Print($"stock: {order.Count + falls.Count} breaks in {clock.ElapsedMilliseconds} ms");
        }) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "stone" }.Start();
    }

    private static Lazy<StoneSolid.Broken> Later(string name, Func<StoneSolid.Broken> work) => ready.GetOrAdd(name, _ => new Lazy<StoneSolid.Broken>(work));
}
