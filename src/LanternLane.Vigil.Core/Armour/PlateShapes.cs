using g3;
using LanternLane.Vigil.Core.Exact;

namespace LanternLane.Vigil.Core.Armour;

/// <summary>What of the guard comes off in one piece, and holds one share of his light.</summary>
public enum Plate { Helm, Breast, Belt, ArmL, ArmR, LegL, LegR }

/// <summary>
/// The shapes of the guard, plate and ghost: rings around every bone, in the measure of a body of size 1. The rules sweep the blade against
/// exactly these meshes and the display draws them.
/// </summary>
public static class PlateShapes
{
    public const int Plates = 7, Sides = 14;

    /// <summary>A ring around the bone: how far along it, and how far it reaches across to the side and to the front.</summary>
    public readonly record struct Ring(double Z, double X, double Y);

    private static readonly Ring[][] Iron =
    {
        /* pelvis: a short skirt of plate */ new Ring[] { new(-0.17, 0.235, 0.205), new(-0.06, 0.205, 0.178), new(0.06, 0.178, 0.152), new(0.185, 0.163, 0.138) },
        /* belly */ new Ring[] { new(-0.01, 0.160, 0.134), new(0.06, 0.153, 0.128), new(0.13, 0.166, 0.139) },
        /* chest */ new Ring[] { new(-0.01, 0.172, 0.142), new(0.07, 0.195, 0.168), new(0.15, 0.203, 0.162), new(0.21, 0.165, 0.130), new(0.245, 0.100, 0.096) },
        /* neck */ new Ring[] { new(-0.02, 0.102, 0.098), new(0.03, 0.090, 0.088), new(0.08, 0.086, 0.088) },
        /* head */ new Ring[] { new(-0.05, 0.090, 0.098), new(0.00, 0.100, 0.116), new(0.06, 0.104, 0.122), new(0.12, 0.097, 0.108), new(0.165, 0.068, 0.076), new(0.190, 0.020, 0.024) },
        Upper(), Fore(), Fist(), Upper(), Fore(), Fist(), Thigh(), Shin(), Foot(), Thigh(), Shin(), Foot()
    };

    private static Ring[] Upper() => new Ring[] { new(-0.070, 0.040, 0.042), new(-0.050, 0.084, 0.090), new(0.005, 0.100, 0.106), new(0.065, 0.094, 0.100), new(0.100, 0.066, 0.069), new(0.190, 0.059, 0.062), new(0.238, 0.056, 0.058) };
    private static Ring[] Fore() => new Ring[] { new(-0.01, 0.059, 0.060), new(0.05, 0.062, 0.065), new(0.16, 0.050, 0.052), new(0.212, 0.066, 0.068), new(0.240, 0.062, 0.064) };
    private static Ring[] Fist() => new Ring[] { new(-0.01, 0.042, 0.046), new(0.03, 0.050, 0.055), new(0.08, 0.044, 0.050) };
    private static Ring[] Thigh() => new Ring[] { new(0.00, 0.086, 0.092), new(0.10, 0.090, 0.096), new(0.25, 0.076, 0.081), new(0.335, 0.070, 0.075) };
    private static Ring[] Shin() => new Ring[] { new(-0.02, 0.074, 0.083), new(0.04, 0.070, 0.077), new(0.12, 0.066, 0.073), new(0.28, 0.050, 0.055), new(0.35, 0.058, 0.062) };
    private static Ring[] Foot() => new Ring[] { new(-0.06, 0.044, 0.048), new(0.00, 0.052, 0.055), new(0.10, 0.050, 0.043), new(0.17, 0.035, 0.029), new(0.20, 0.012, 0.012) };

    public static IReadOnlyList<Ring> Of(Part part) => Iron[(int)part];

    /// <summary>How much slimmer the ghost is than its armour.</summary>
    public const double Ghost = 0.80;

    public static Plate On(Part p) => p switch
    {
        Part.Head or Part.Neck => Plate.Helm,
        Part.Chest => Plate.Breast,
        Part.Belly or Part.Pelvis => Plate.Belt,
        <= Part.HandL => Plate.ArmL,
        <= Part.HandR => Plate.ArmR,
        <= Part.FootL => Plate.LegL,
        _ => Plate.LegR
    };

    /// <summary>The point of a part's surface at this place along the bone and this turn around it.</summary>
    public static Vector3d Surface(Part part, double z, double turn, double wide = 1)
    {
        var rings = Iron[(int)part];
        z = Math.Clamp(z, rings[0].Z, rings[^1].Z);
        int i = 1;
        while (i < rings.Length - 1 && z > rings[i].Z) i++;
        var (a, b) = (rings[i - 1], rings[i]);
        double t = (z - a.Z) / (b.Z - a.Z);
        return new Vector3d(Math.Cos(turn) * (a.X + (b.X - a.X) * t) * wide, Math.Sin(turn) * (a.Y + (b.Y - a.Y) * t) * wide, z);
    }

    /// <summary>The closed mesh of a part, coarse: what the blade is swept against.</summary>
    public static DMesh3 Mesh(Part part, bool ghost)
    {
        var rings = Iron[(int)part];
        double wide = ghost ? Ghost : 1;
        var m = new DMesh3();
        var at = rings.Select(r => Enumerable.Range(0, Sides).Select(j => m.AppendVertex(Surface(part, r.Z, Math.PI * 2 * j / Sides, wide))).ToArray()).ToArray();
        int low = m.AppendVertex(new Vector3d(0, 0, rings[0].Z)), high = m.AppendVertex(new Vector3d(0, 0, rings[^1].Z));
        for (int j = 0; j < Sides; j++)
        {
            int k = (j + 1) % Sides;
            m.AppendTriangle(low, at[0][k], at[0][j]);
            m.AppendTriangle(high, at[^1][j], at[^1][k]);
            for (int i = 0; i + 1 < at.Length; i++)
            {
                m.AppendTriangle(at[i][j], at[i][k], at[i + 1][k]);
                m.AppendTriangle(at[i][j], at[i + 1][k], at[i + 1][j]);
            }
        }
        return m;
    }
}
