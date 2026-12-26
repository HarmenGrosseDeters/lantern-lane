using Godot;
using g3;
using LanternLane.Vigil.Core.Staff;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// Spacious, warmly lit 18 x 12 m vaulted cloister arena for the Staff &amp; Friendly-Fire prototype.
/// Only four clean cutaway stone pillars keep sightlines wide open for fast movement and clear telegraphs.
/// </summary>
public sealed partial class StaffPlace : Node3D
{
    private readonly List<OmniLight3D> braziers = new();

    private static readonly Color SlateA = new(0.54f, 0.57f, 0.62f);
    private static readonly Color SlateB = new(0.47f, 0.50f, 0.56f);
    private static readonly Color StoneCol = new(0.38f, 0.37f, 0.42f);
    private static readonly Color DarkIron = new(0.22f, 0.23f, 0.27f);
    private static readonly Color Brass = new(0.84f, 0.63f, 0.28f);

    public StaffPlace(StaffFight fight)
    {
        BuildFloor();
        BuildWalls();
        BuildPillars(fight);
        BuildBraziers();
    }

    public void UpdateLights(double clock)
    {
        for (int i = 0; i < braziers.Count; i++)
            braziers[i].LightEnergy = (float)(1.35 + 0.10 * Math.Sin(clock * 7.5 + i * 2.1));
    }

    private void Put(MeshBin bin, Material mat, GeometryInstance3D.ShadowCastingSetting shadow)
    {
        var mesh = new ArrayMesh();
        bin.Commit(mesh);
        AddChild(new MeshInstance3D { Mesh = mesh, MaterialOverride = mat, CastShadow = shadow });
    }

    private static GeneralPolygon2d Rect(double x0, double y0, double x1, double y1) =>
        new(new Polygon2d(new Vector2d[] { new(x0, y0), new(x1, y0), new(x1, y1), new(x0, y1) }));

    private void BuildFloor()
    {
        double w = StaffFight.Width, d = StaffFight.Depth;
        var floor = new MeshBin();
        var trim = new MeshBin();

        // Crisp flat tiled cloister slabs (very subtle relief so floor telegraphs sit cleanly at z = 0.05 without z-fighting!)
        const int cols = 12, rows = 8;
        double cw = w / cols, ch = d / rows;
        for (int ix = 0; ix < cols; ix++)
        {
            for (int iy = 0; iy < rows; iy++)
            {
                double x0 = ix * cw + 0.02, y0 = iy * ch + 0.02;
                double x1 = (ix + 1) * cw - 0.02, y1 = (iy + 1) * ch - 0.02;
                var c = ((ix + iy) % 2 == 0 ? SlateA : SlateB);
                double tone = 0.94 + 0.10 * Math.Sin(ix * 1.9 + iy * 3.1);
                var col = new Color((float)(c.R * tone), (float)(c.G * tone), (float)(c.B * tone));
                Vector3d a = new(x0, y0, 0.0), b = new(x1, y0, 0.0), c2 = new(x1, y1, 0.0), d2 = new(x0, y1, 0.0);
                floor.Tri(a, b, c2, Vector3d.AxisZ, col);
                floor.Tri(a, c2, d2, Vector3d.AxisZ, col);
            }
        }

        // Subtle inlaid brass arena center ring (visual landmark for spacing & speed sense)
        var mid = new Vector2d(w * 0.5, d * 0.5);
        for (int i = 0; i < 32; i++)
        {
            double a0 = i * Math.PI * 2 / 32, a1 = (i + 1) * Math.PI * 2 / 32;
            var p0 = new Vector3d(mid.x + Math.Cos(a0) * 3.4, mid.y + Math.Sin(a0) * 3.4, 0.008);
            var p1 = new Vector3d(mid.x + Math.Cos(a1) * 3.4, mid.y + Math.Sin(a1) * 3.4, 0.008);
            Hunter3D.Ring(trim, p0, p1, 0.035, 0.035, Brass * 0.75f, 4);
        }

        Put(floor, Surfaces.Of("floor-slabs", wet: 0.14f), GeometryInstance3D.ShadowCastingSetting.Off);
        Put(trim, Surfaces.Of("brass"), GeometryInstance3D.ShadowCastingSetting.Off);
    }

    private void BuildWalls()
    {
        double w = StaffFight.Width, d = StaffFight.Depth;
        var walls = new MeshBin();
        int seed = 101;

        void WallStrip(double x0, double y0, double x1, double y1, double h)
        {
            int layers = Math.Max(1, (int)Math.Round(h / 0.95));
            for (int l = 0; l < layers; l++)
            {
                double z0 = h * l / layers, z1 = h * (l + 1) / layers - 0.012;
                StoneMason.Block(walls, Rect(x0, y0, x1, y1), z0, z1, StoneCol,
                    new StoneMason.Cut { Bevel = 0.035, Relief = 0.018, Grain = 0.35, MaxArea = 0.25, AllSides = true }, seed++);
            }
        }

        WallStrip(-0.65, -0.35, w + 0.65, 0.0, 0.32);   // Low south curb
        WallStrip(-0.65, d, w + 0.65, d + 0.70, 4.6);   // North cloister wall
        WallStrip(-0.65, 0.0, 0.0, d, 4.2);             // West wall
        WallStrip(w, 0.0, w + 0.65, d, 4.2);            // East wall

        // Decorative pilasters along north wall
        foreach (double x in new[] { 3.2, 9.0, 14.8 })
            StoneMason.Block(walls, Rect(x - 0.30, d - 0.14, x + 0.30, d + 0.30), 0, 4.5, StoneCol * 0.92f,
                new StoneMason.Cut { Bevel = 0.03, Relief = 0.014, MaxArea = 0.20, AllSides = true }, seed++);

        Put(walls, Surfaces.Of("wall-stone", wet: 0.08f), GeometryInstance3D.ShadowCastingSetting.On);
    }

    private void BuildPillars(StaffFight fight)
    {
        var pillars = new MeshBin();
        var iron = new MeshBin();
        var brass = new MeshBin();
        int seed = 401;

        foreach (var (at, rad) in fight.Pillars)
        {
            var oct = new GeneralPolygon2d(new Polygon2d(Enumerable.Range(0, 8).Select(i =>
                at + new Vector2d(Math.Cos((i + 0.5) * Math.PI / 4), Math.Sin((i + 0.5) * Math.PI / 4)) * rad * 1.04)));
            StoneMason.Block(pillars, oct, 0, 2.35, new Color(0.56f, 0.55f, 0.60f),
                new StoneMason.Cut { Bevel = 0.04, Relief = 0.016, Grain = 0.35, MaxArea = 0.14, AllSides = true }, seed++);
            // Iron base ring + brass mid band (reads cleanly as a solid wall-slam target!)
            Hunter3D.Ring(iron, new(at.x, at.y, 0.02), new(at.x, at.y, 0.16), rad + 0.04, rad + 0.02, DarkIron, 12);
            Hunter3D.Ring(brass, new(at.x, at.y, 1.12), new(at.x, at.y, 1.24), rad + 0.03, rad + 0.03, Brass, 12);
        }

        Put(pillars, Surfaces.Of("wall-stone-plain", wet: 0.10f, cutaway: true), GeometryInstance3D.ShadowCastingSetting.On);
        Put(iron, Surfaces.Of("iron", cutaway: true), GeometryInstance3D.ShadowCastingSetting.Off);
        Put(brass, Surfaces.Of("brass", cutaway: true), GeometryInstance3D.ShadowCastingSetting.Off);
    }

    private void BuildBraziers()
    {
        double w = StaffFight.Width, d = StaffFight.Depth;
        var iron = new MeshBin();
        var glow = new MeshBin();

        var spots = new[]
        {
            new Vector3d(4.8, d - 0.35, 1.85),
            new Vector3d(13.2, d - 0.35, 1.85),
            new Vector3d(0.35, d * 0.5, 1.85),
            new Vector3d(w - 0.35, d * 0.5, 1.85)
        };

        foreach (var s in spots)
        {
            Hunter3D.Ring(iron, s - new Vector3d(0, 0, 0.25), s, 0.12, 0.26, DarkIron, 10);
            Hunter3D.Ring(glow, s + new Vector3d(0, 0, 0.02), s + new Vector3d(0, 0, 0.24), 0.22, 0.08, new Color(1.4f, 0.72f, 0.22f), 8);
            var light = new OmniLight3D
            {
                Position = MeshBin.ToGodot(new Vector2d(s.x, s.y), s.z + 0.45),
                LightColor = new Color(1.0f, 0.76f, 0.46f),
                LightEnergy = 1.35f,
                OmniRange = 14.0f,
                OmniAttenuation = 1.0f,
                ShadowEnabled = false
            };
            AddChild(light);
            braziers.Add(light);
        }

        Put(iron, Surfaces.Of("iron"), GeometryInstance3D.ShadowCastingSetting.Off);
        var gMat = Stage.Shade("glow");
        gMat.SetShaderParameter("strength", 1.3f);
        Put(glow, gMat, GeometryInstance3D.ShadowCastingSetting.Off);
    }
}
