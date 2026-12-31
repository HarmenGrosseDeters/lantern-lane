using Godot;
using g3;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// What a fight throws into the air: puffs of stone dust, splinters that bounce and stay for a while, and the wisps a beaten ghost turns into.
/// Dust stays thin and below the chest, so that a wind-up and the markings on the floor are always seen through it. Two draw calls in all.
/// </summary>
public sealed partial class Motes : Node3D
{
    /// <summary>The thickest a single puff may be, and how high its middle may rise: a raised pole is above it.</summary>
    public const double Thickest = 0.34, Highest = 0.95;
    private const int MostPuffs = 140, MostChips = 200;

    private struct Puff { public Vector3d At, Speed; public double Age, Life, Size, Grows, Seed, Glow, Floor; public Color Colour; }
    private struct Chip { public Vector3d At, Speed; public double Age, Life, Size, Angle, Spin, Floor; public Vector3 Axis; public Color Colour; }

    private readonly List<Puff> puffs = new();
    private readonly List<Chip> chips = new();
    private readonly MultiMesh puffMesh, chipMesh;
    private readonly Random rng = new(11);

    private static readonly Color Stone = new(0.52f, 0.49f, 0.46f), Cold = new(0.30f, 0.62f, 0.80f);

    public Motes()
    {
        puffMesh = Many(new QuadMesh { Size = Vector2.One * 2 }, MostPuffs, custom: true);
        var puff = Stage.Shade("puff");
        // the markings on the floor are drawn after it
        puff.RenderPriority = -5;
        AddChild(new MultiMeshInstance3D { Multimesh = puffMesh, MaterialOverride = puff, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, CustomAabb = Everywhere });
        chipMesh = Many(Splinter(), MostChips, custom: false);
        AddChild(new MultiMeshInstance3D
        {
            Multimesh = chipMesh, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, CustomAabb = Everywhere,
            MaterialOverride = new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = 0.95f }
        });
    }

    private static readonly Aabb Everywhere = new(new Vector3(-60, -5, -60), new Vector3(120, 20, 120));

    private static MultiMesh Many(Mesh mesh, int most, bool custom) => new()
    {
        TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, UseCustomData = custom, Mesh = mesh, InstanceCount = most, VisibleInstanceCount = 0
    };

    /// <summary>A flat shard with no two edges alike.</summary>
    private static ArrayMesh Splinter()
    {
        Vector3d[] p = { new(-1, -0.45, 0), new(0.1, -0.7, 0.12), new(1.1, 0.05, -0.05), new(0.15, 0.62, 0.05), new(-0.1, -0.05, 0.48), new(0.12, 0.02, -0.40) };
        var bin = new MeshBin();
        for (int i = 0; i < 4; i++)
        {
            Vector3d a = p[i], b = p[(i + 1) % 4];
            bin.Tri(a, b, p[4], a + b + p[4], Colors.White, Colors.White, Colors.White);
            bin.Tri(a, b, p[5], a + b + p[5], Colors.White, Colors.White, Colors.White);
        }
        var mesh = new ArrayMesh();
        bin.Commit(mesh);
        return mesh;
    }

    private double Between(double a, double b) => a + (b - a) * rng.NextDouble();

    /// <summary>Stone has been hit: <paramref name="force"/> 1 is a blow on the floor.</summary>
    public void Struck(Vector2d at, double h, double force, bool splinters = true)
    {
        double floor = Stage.Ground(at);
        for (int i = 0; i < (int)(9 * force); i++)
        {
            double a = Between(0, 6.283), v = Between(0.5, 2.3) * Math.Sqrt(force);
            Vector2d d = new(Math.Cos(a), Math.Sin(a));
            Add(new Puff
            {
                At = new(at.x + d.x * 0.15, at.y + d.y * 0.15, floor + Math.Min(h + Between(0.05, 0.25), Highest)), Speed = new(d.x * v, d.y * v, Between(0.1, 0.5)),
                Life = Between(0.8, 1.7), Size = Between(0.16, 0.30), Grows = Between(0.45, 0.85), Seed = rng.NextDouble(), Floor = floor,
                Colour = new Color(Stone, (float)Between(0.20, Thickest))
            });
        }
        if (!splinters) return;
        for (int i = 0; i < (int)(14 * force); i++)
        {
            double a = Between(0, 6.283), v = Between(0.8, 3.6);
            float shade = (float)Between(0.55, 1.05);
            Add(new Chip
            {
                At = new(at.x, at.y, floor + h + 0.05), Speed = new(Math.Cos(a) * v, Math.Sin(a) * v, Between(1.2, 3.8)), Life = Between(2.5, 6), Floor = floor,
                // many crumbs, few big ones
                Size = 0.012 + 0.055 * Math.Pow(rng.NextDouble(), 3), Angle = Between(0, 6), Spin = Between(-22, 22),
                Axis = new Vector3((float)Between(-1, 1), (float)Between(-1, 1), (float)Between(-1, 1) + 0.01f).Normalized(),
                Colour = new Color(Stone.R * shade, Stone.G * shade, Stone.B * shade)
            });
        }
    }

    /// <summary>A beaten ghost does not fall: it comes apart from the feet up and is drawn away.</summary>
    public void Dissolve(Vector2d at, double tall)
    {
        double floor = Stage.Ground(at);
        int n = (int)(15 * tall);
        for (int i = 0; i < n; i++)
        {
            double u = i / (n - 1.0), a = Between(0, 6.283), r = Between(0, 0.38);
            Add(new Puff
            {
                // the higher ones start later: age below zero is waiting
                At = new(at.x + Math.Cos(a) * r, at.y + Math.Sin(a) * r, floor + 0.1 + tall * u), Speed = new(Math.Cos(a) * 0.25, Math.Sin(a) * 0.25, Between(0.35, 1.0)),
                Age = -0.45 * u, Life = Between(1.3, 2.4), Size = Between(0.14, 0.30), Grows = Between(0.10, 0.35), Seed = rng.NextDouble(), Glow = 0.12, Floor = floor - 1,
                Colour = new Color(Cold, (float)Between(0.10, 0.24))
            });
        }
    }

    private void Add(Puff p) { if (puffs.Count == MostPuffs) puffs.RemoveAt(0); puffs.Add(p); }
    private void Add(Chip c) { if (chips.Count == MostChips) chips.RemoveAt(0); chips.Add(c); }

    public void Step(double dt)
    {
        for (int i = puffs.Count - 1; i >= 0; i--)
        {
            var p = puffs[i];
            p.Age += dt;
            if (p.Age >= p.Life) { puffs.RemoveAt(i); continue; }
            if (p.Age > 0)
            {
                if (p.Glow > 0) p.Speed += new Vector3d(Math.Sin(p.Age * 5 + p.Seed * 40), Math.Cos(p.Age * 4 + p.Seed * 70), 0.5) * dt;
                else { p.Speed *= Math.Exp(-3.2 * dt); if (p.At.z - p.Floor > Highest) p.Speed.z = Math.Min(p.Speed.z, 0); }
                p.At += p.Speed * dt;
            }
            puffs[i] = p;
        }
        for (int i = chips.Count - 1; i >= 0; i--)
        {
            var c = chips[i];
            c.Age += dt;
            if (c.Age >= c.Life) { chips.RemoveAt(i); continue; }
            c.Speed.z -= 9.8 * dt;
            c.At += c.Speed * dt;
            c.Angle += c.Spin * dt;
            double rests = c.Floor + c.Size * 0.4;
            if (c.At.z < rests)
            {
                c.At.z = rests;
                c.Speed = Math.Abs(c.Speed.z) > 0.6 ? new(c.Speed.x * 0.5, c.Speed.y * 0.5, -c.Speed.z * 0.32) : Vector3d.Zero;
                c.Spin *= c.Speed.z > 0 ? 0.5 : 0;
            }
            chips[i] = c;
        }
    }

    public void Draw()
    {
        for (int i = 0; i < puffs.Count; i++)
        {
            var p = puffs[i];
            double u = Math.Max(p.Age / p.Life, 0), size = p.Size + p.Grows * (1 - (1 - u) * (1 - u));
            puffMesh.SetInstanceTransform(i, new Transform3D(Basis.Identity.Scaled(Vector3.One * (float)size), MeshBin.ToGodot(p.At)));
            puffMesh.SetInstanceColor(i, p.Colour);
            puffMesh.SetInstanceCustomData(i, new Color((float)u, (float)p.Seed, (float)p.Glow, (float)p.Floor));
        }
        puffMesh.VisibleInstanceCount = puffs.Count;
        for (int i = 0; i < chips.Count; i++)
        {
            var c = chips[i];
            double size = c.Size * Math.Min(1, (c.Life - c.Age) / 0.6);
            chipMesh.SetInstanceTransform(i, new Transform3D(new Basis(c.Axis, (float)c.Angle).Scaled(Vector3.One * (float)size), MeshBin.ToGodot(c.At)));
            chipMesh.SetInstanceColor(i, c.Colour);
        }
        chipMesh.VisibleInstanceCount = chips.Count;
    }

    /// <summary>Dust around the hunter, seen only where the lantern shines on it. Move it with them.</summary>
    public static CpuParticles3D AroundLantern()
    {
        var specks = new Gradient { Offsets = new[] { 0f, 0.2f, 0.8f, 1f }, Colors = new[] { new Color(1, 1, 1, 0), Colors.White, Colors.White, new Color(1, 1, 1, 0) } };
        // each speck has a red of its own, which the shader takes as its beat
        var beats = new Gradient { Offsets = new[] { 0f, 1f }, Colors = new[] { new Color(0.5f, 1, 1), new Color(1f, 1, 1) } };
        return Picture.Dust(new CpuParticles3D
        {
            Amount = 220, Lifetime = 5, Preprocess = 5, EmissionShape = CpuParticles3D.EmissionShapeEnum.Box, EmissionBoxExtents = new Vector3(3.6f, 1.0f, 3.6f),
            Gravity = new Vector3(0.01f, -0.012f, 0), InitialVelocityMin = 0.03f, InitialVelocityMax = 0.14f, Direction = new Vector3(1, 0.4f, 0.3f), Spread = 110,
            ScaleAmountMin = 0.5f, ScaleAmountMax = 1.3f, ColorRamp = specks, ColorInitialRamp = beats,
            Mesh = new QuadMesh { Size = Vector2.One * 0.016f }, MaterialOverride = Stage.Shade("mote"), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
    }
}
