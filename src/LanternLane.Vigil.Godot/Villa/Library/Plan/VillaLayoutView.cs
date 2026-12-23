using System;
using System.Collections.Generic;
using System.Linq;
using g3;
using LanternLane.Vigil.Core.Villa;

namespace LanternLane.Vigil.Godot.Villa.Furnish;

/// <summary>
/// The obstacles of the rules, seen as things a piece of furniture can stand against. It only reads the layout: nothing about
/// the rules, the obstacles or the clearings changes.
/// </summary>
public sealed class VillaLayoutView
{
    private sealed record Anchor(int Id, bool Cuttable, Vector2d[] Ring);

    private readonly AxisAlignedBox2d outer;
    private readonly List<Anchor> anchors = new();

    public VillaLayout Layout { get; }

    public VillaLayoutView(VillaLayout layout)
    {
        Layout = layout;
        outer = layout.OuterBoundary.Bounds;
        foreach (var o in layout.Obstacles)
            if (o.BlocksMovement)
                anchors.Add(new Anchor(o.Id, o.Cuttable, o.Ring.ToArray()));
    }

    public VillaObstacleDef Obstacle(string name) => Layout.Obstacles.First(o => o.Name == name);

    /// <summary>
    /// The distance from <paramref name="p"/> to the nearest thing it can stand against: the outer wall, or an obstacle that
    /// blocks movement. A point inside an obstacle, or outside the outer wall, is outside the floor people can walk on: 0.
    /// A cuttable obstacle counts only for the pieces bound to it (they vanish with it).
    /// </summary>
    public double DistanceToNearestAnchor(Vector2d p, int boundTo)
    {
        if (p.x < outer.Min.x || p.x > outer.Max.x || p.y < outer.Min.y || p.y > outer.Max.y) return 0;
        double best = Math.Min(Math.Min(p.x - outer.Min.x, outer.Max.x - p.x), Math.Min(p.y - outer.Min.y, outer.Max.y - p.y));
        foreach (var a in anchors)
        {
            if (a.Cuttable && a.Id != boundTo) continue;
            if (LibraryRules.Inside(a.Ring, p)) return 0;
            best = Math.Min(best, LibraryRules.DistanceToRing(a.Ring, p));
        }
        return best;
    }
}
