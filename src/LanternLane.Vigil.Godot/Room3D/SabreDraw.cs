using Godot;
using g3;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// The hunting sabre: polished steel, slightly curved, a flat side towards whoever looks. Its curve and width come from
/// whoever draws it, so that another blade can be given another shape.
/// </summary>
public static class SabreDraw
{
    private const int Pieces = 8;

    /// <summary>The grip and the round guard; <paramref name="fist"/> is the middle of the hand that holds it.</summary>
    public static void Hilt(MeshBin bin, Vector3d fist, Vector3d way)
    {
        Hunter3D.Ring(bin, fist - way * 0.10, fist + way * 0.06, 0.020, 0.022, new Color(0.14f, 0.09f, 0.07f), 6);
        Hunter3D.Ring(bin, fist + way * 0.055, fist + way * 0.075, 0.048, 0.048, new Color(0.62f, 0.48f, 0.22f), 8);
    }

    /// <summary>
    /// The steel along <paramref name="blade"/> (0 at the guard, 1 the point), <paramref name="side"/> across it: a darker back
    /// half and a bright edge half on both faces.
    /// </summary>
    public static void Blade(MeshBin bin, Func<double, Vector3d> blade, Vector3d side, Vector3d way, double half, Color steel)
    {
        var out_ = way.Cross(side).Normalized;
        for (int i = 0; i < Pieces; i++)
        {
            Vector3d a = blade((double)i / Pieces), b = blade((i + 1.0) / Pieces);
            double x = i + 1 == Pieces ? half * 0.25 : half;
            foreach (double face in new[] { 1.0, -1.0 })
            {
                var lift = out_ * (face * 0.004);
                bin.Tri(a + side * half + lift, b + side * x + lift, b + lift, out_ * face, steel.Darkened(0.25f));
                bin.Tri(a + side * half + lift, b + lift, a + lift, out_ * face, steel.Darkened(0.25f));
                bin.Tri(a + lift, b + lift, b - side * x, out_ * face, steel);
                bin.Tri(a + lift, b - side * x, a - side * half, out_ * face, steel);
            }
        }
    }

    /// <summary>Light lying along the edge.</summary>
    public static void Edge(MeshBin bin, Func<double, Vector3d> blade, Vector3d side, double half, Color light)
    {
        for (int i = 0; i < Pieces; i++)
        {
            double x = i + 1 == Pieces ? half * 0.25 : half;
            Hunter3D.Ring(bin, blade((double)i / Pieces) - side * half, blade((i + 1.0) / Pieces) - side * x, 0.007, 0.007, light, 4);
        }
    }
}
