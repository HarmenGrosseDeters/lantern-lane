using Godot;
using g3;
using LanternLane.Vigil.Core.Village;
using LanternLane.Vigil.Godot.Room3D;
using static LanternLane.Vigil.Godot.Village.Props.PropKit;

namespace LanternLane.Vigil.Godot.Village.Props;

/// <summary>
/// Churchyard props: old tomb slabs with a cracked sunken lid, leaning carved crosses,
/// and an open grave with shoring boards, a fresh earth mound and an upright spade.
/// </summary>
public static class ChurchyardProps
{
    public static void Build(VillageLayout lane, MeshBin stoneBin, MeshBin woodBin, MeshBin ironBin)
    {
        foreach (var o in lane.Level.Obstacles)
        {
            switch (o.Name)
            {
                case "Tomb":
                    SunkenTomb(stoneBin, o.Center, -20 * Math.PI / 180);
                    break;
                case "Stone A":
                    LeaningCross(stoneBin, o.Center, 12 * Math.PI / 180, leanDeg: 9, tall: 1.55);
                    break;
                case "Stone B":
                    LeaningCross(stoneBin, o.Center, -9 * Math.PI / 180, leanDeg: -11, tall: 1.48);
                    break;
                case "Stone C":
                    LeaningCross(stoneBin, o.Center, 4 * Math.PI / 180, leanDeg: 7, tall: 1.72);
                    break;
                case "OpenGrave":
                    OpenGrave(stoneBin, woodBin, ironBin, o.Center, 6 * Math.PI / 180);
                    break;
            }
        }
    }

    /// <summary>A weathered box tomb whose heavy cracked ledger slab has slid sideways and sunken into one end.</summary>
    public static void SunkenTomb(MeshBin stone, Vector2d center, double yaw)
    {
        var dx = Dir(yaw);
        var dy = Perp(yaw);
        var up = new Vector3d(0, 0, 1);
        Vector3d At(double lx, double ly, double lz) => new Vector3d(center.x, center.y, 0) + dx * lx + dy * ly + up * lz;

        // stepped base plinth
        OrientedBox(stone, At(0, 0, 0.08), dx * 1.06, dy * 0.56, up * 0.08, StoneDark);
        // hollow box walls (open at top so the sunken lid reveals dark shadow inside)
        foreach (double sy in new[] { -0.42, 0.42 })
            OrientedBox(stone, At(0, sy, 0.44), dx * 0.96, dy * 0.09, up * 0.28, StoneMid);
        foreach (double sx in new[] { -0.87, 0.87 })
            OrientedBox(stone, At(sx, 0, 0.44), dx * 0.09, dy * 0.48, up * 0.28, StoneMid);
        // dark interior recess
        OrientedBox(stone, At(0, 0, 0.34), dx * 0.78, dy * 0.33, up * 0.16, new Color(0.06f, 0.06f, 0.08f));

        // heavy broken lid in two pieces: west half shifted crooked, east half cracked and sunken inward!
        double tiltW = 4 * Math.PI / 180;
        var dxW = (dx * Math.Cos(tiltW) + up * Math.Sin(tiltW)).Normalized;
        var upW = dxW.Cross(dy).Normalized;
        OrientedBox(stone, At(-0.44, 0.06, 0.79), dxW * 0.54, dy * 0.52, upW * 0.075, StonePale);

        double tiltE = -16 * Math.PI / 180;
        var dxE = (dx * Math.Cos(tiltE) + up * Math.Sin(tiltE)).Normalized;
        var upE = dxE.Cross(dy).Normalized;
        OrientedBox(stone, At(0.45, -0.04, 0.64), dxE * 0.48, dy * 0.49, upE * 0.07, Shade(StoneMid, 0.92f));

        // mossy stone corner tufts
        Rock(stone, At(-0.94, -0.44, 0.0), 0.20, 0.16, 0.12, 41, Moss);
        Rock(stone, At(0.92, 0.40, 0.0), 0.22, 0.18, 0.10, 43, Moss);
    }

    /// <summary>A weathered leaning stone cross on a bevelled plinth with a small sunken footstone.</summary>
    public static void LeaningCross(MeshBin stone, Vector2d center, double yaw, double leanDeg, double tall)
    {
        var dx = Dir(yaw);
        var dy = Perp(yaw);
        var up = new Vector3d(0, 0, 1);
        Vector3d At(double lx, double ly, double lz) => new Vector3d(center.x, center.y, 0) + dx * lx + dy * ly + up * lz;

        // stepped plinth
        OrientedBox(stone, At(0, 0, 0.09), dx * 0.42, dy * 0.24, up * 0.09, StoneDark);
        OrientedBox(stone, At(0, 0, 0.22), dx * 0.31, dy * 0.18, up * 0.05, StoneMid);

        // tilted shaft and crossarm
        double lean = leanDeg * Math.PI / 180;
        var shaftUp = (up * Math.Cos(lean) + dx * Math.Sin(lean)).Normalized;
        var shaftX = dy.Cross(shaftUp).Normalized;
        var baseP = At(0, 0, 0.24);
        OrientedBox(stone, baseP + shaftUp * (tall * 0.5), shaftX * 0.11, dy * 0.09, shaftUp * (tall * 0.5), StonePale);
        // carved arms
        OrientedBox(stone, baseP + shaftUp * (tall * 0.72), shaftX * 0.36, dy * 0.085, shaftUp * 0.09, StoneMid);
        // small mossy base boulder
        Rock(stone, At(0.28, -0.14, 0.0), 0.15, 0.12, 0.09, (int)(center.x * 13), Moss);
    }

    /// <summary>An open grave with timber shoring, a heaped mound of dug earth and an iron spade stuck upright in the mound.</summary>
    public static void OpenGrave(MeshBin stone, MeshBin wood, MeshBin iron, Vector2d center, double yaw)
    {
        var dx = Dir(yaw);
        var dy = Perp(yaw);
        var up = new Vector3d(0, 0, 1);
        Vector3d At(double lx, double ly, double lz) => new Vector3d(center.x, center.y, 0) + dx * lx + dy * ly + up * lz;

        // dark open grave pit rimmed with low weathered timber shoring planks
        OrientedBox(stone, At(-0.08, 0, 0.015), dx * 0.42, dy * 0.96, up * 0.015, new Color(0.04f, 0.04f, 0.05f));
        foreach (double sy in new[] { -0.98, 0.98 })
            OrientedBox(wood, At(-0.08, sy, 0.06), dx * 0.48, dy * 0.04, up * 0.06, WoodDark);
        foreach (double sx in new[] { -0.52, 0.36 })
            OrientedBox(wood, At(sx, 0, 0.06), dx * 0.04, dy * 1.02, up * 0.06, WoodDark);

        // fresh dug earth mound piled along the east edge (inside the obstacle outline)
        var soil = new Color(0.36f, 0.29f, 0.22f);
        Rock(stone, At(0.46, -0.45, 0.0), 0.38, 0.55, 0.44, 51, soil);
        Rock(stone, At(0.48, 0.18, 0.0), 0.40, 0.58, 0.52, 57, Shade(soil, 1.12f));
        Rock(stone, At(0.42, 0.68, 0.0), 0.32, 0.44, 0.34, 61, Shade(soil, 0.90f));

        // iron spade plunged at a slant into the top of the earth mound
        var bladeP = At(0.45, 0.15, 0.48);
        var handleDir = (up * 0.92 - dx * 0.28 + dy * 0.18).Normalized;
        OrthonormalBasis(handleDir, out var hu, out var hv);
        // iron blade
        OrientedBox(iron, bladeP + handleDir * 0.08, hu * 0.12, hv * 0.014, handleDir * 0.15, new Color(0.44f, 0.46f, 0.52f));
        // ash shaft + T-grip handle
        var topH = bladeP + handleDir * 1.10;
        Cylinder(wood, bladeP + handleDir * 0.16, topH, 0.025, 0.022, 5, new Color(0.62f, 0.52f, 0.38f));
        Cylinder(wood, topH - hu * 0.12, topH + hu * 0.12, 0.022, 0.022, 5, WoodPale);
    }
}
