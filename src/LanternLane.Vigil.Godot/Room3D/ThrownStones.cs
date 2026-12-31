using Godot;
using g3;
using LanternLane.Vigil.Core.Duel;
using static LanternLane.Vigil.Godot.Study.StudyGeometry;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// The blocks a fallen pillar leaves: they tumble off it, lie about, hang over the head of the verger, fly, and break into chips. Where a block is on
/// the floor or lands comes from the rules, the height is added here.
/// </summary>
public sealed partial class ThrownStones : Node3D
{
    private sealed class Block
    {
        public double From = 2.8;
        public required LooseStone Stone;
        public required Node3D Node;
        public required MeshInstance3D Rim;
        public double Seen, Lifted;
        public Vector3d At;
        public Quaternion Turn = Quaternion.Identity;
    }

    private sealed class Chip
    {
        public required Node3D Node;
        public Vector3d At, Speed;
        public Vector3 Axis;
        public double Lies;
    }

    private const double Rests = 0.20;
    private readonly Material stone;
    private readonly Dictionary<int, Block> blocks = new();
    private readonly List<Chip> chips = new();
    private readonly Random dice = new(41);

    /// <summary>All forms are cut while the room is built: cutting nine chips at the moment a block breaks took longer than a picture.</summary>
    private readonly Node3D[] blockForms, chipForms;
    private const double ChipSize = 0.115;
    /// <summary>Of the chips on the floor the oldest make way.</summary>
    private const int MostChips = 108;

    /// <summary>His cold light round the block he holds: stone in front of a stone pillar cannot be seen otherwise.</summary>
    private readonly StandardMaterial3D cold = new()
    {
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, CullMode = BaseMaterial3D.CullModeEnum.Front, AlbedoColor = new Color(0.45f, 0.80f, 1.0f)
    };

    public ThrownStones(Material stone)
    {
        this.stone = stone;
        blockForms = Enumerable.Range(0, 6).Select(i => Make(DuelSimulation.BlockRadius * 0.95, i)).ToArray();
        chipForms = Enumerable.Range(0, 9).Select(i => Make(ChipSize, 100 + i)).ToArray();
        // they lie below the floor and are drawn there, so that the first lift does not wait for its shader
        foreach (var form in blockForms.Concat(chipForms)) form.Position = new Vector3(10, -2, 7);
        Rim(Another(blockForms[0], new Vector3(10, -2, 7))).Visible = true;
    }

    /// <summary>A copy that shares the mesh of the form.</summary>
    private Node3D Another(Node3D form, Vector3 at = default)
    {
        var node = (Node3D)form.Duplicate();
        node.Position = at;
        AddChild(node);
        return node;
    }

    private MeshInstance3D Rim(Node3D block)
    {
        var body = block as MeshInstance3D ?? block.FindChildren("*", nameof(MeshInstance3D), true, false).OfType<MeshInstance3D>().First();
        var rim = new MeshInstance3D
        {
            Mesh = body.Mesh, MaterialOverride = cold, Scale = Vector3.One * 1.16f, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false
        };
        body.AddChild(rim);
        return rim;
    }

    /// <summary>A rough block, or a chip of it.</summary>
    private Node3D Make(double size, int seed)
    {
        var form = new Random(seed * 17 + 3);
        var ring = Poly(Enumerable.Range(0, 6).Select(i =>
        {
            double a = -(i + 0.5 * form.NextDouble()) * Math.PI / 3, r = size * (0.85 + 0.25 * form.NextDouble());
            return new Vector2d(Math.Cos(a), -Math.Sin(a)) * r;
        }).ToArray());
        var bin = new MeshBin();
        StoneMason.Block(bin, ring, -size * 0.62, size * 0.62, new Color(0.84f, 0.76f, 0.67f), new StoneMason.Cut { Bevel = size * 0.16, Relief = size * 0.05, MaxArea = size * size * 0.12, AllSides = true }, 9000 + seed);
        var node = bin.Node(stone, castsShadow: true);
        AddChild(node);
        return node;
    }

    public void Step(double dt, DuelSimulation s, Func<DuelGhost, Vector3d?> hands)
    {
        foreach (var l in s.Stones.Concat(s.Flying.Select(f => f.Stone)))
        {
            if (blocks.ContainsKey(l.Id)) continue;
            var node = Another(blockForms[l.Id % blockForms.Length]);
            blocks[l.Id] = new Block { Stone = l, Node = node, Rim = Rim(node) };
        }
        // a block that is gone breaks where it was last seen, so this comes before the others move
        foreach (var id in blocks.Keys.Where(k => s.Stones.All(l => l.Id != k) && s.Flying.All(f => f.Stone.Id != k)).ToList())
        {
            Shatter(blocks[id].At);
            blocks[id].Node.QueueFree();
            blocks.Remove(id);
        }
        foreach (var b in blocks.Values)
        {
            b.Seen += dt;
            if (s.Flying.FirstOrDefault(f => f.Stone == b.Stone) is { } fly)
            {
                double u = Math.Clamp(fly.Age / fly.Flight, 0, 1);
                var p = fly.From + (fly.To - fly.From) * u;
                double from = b.From, to = fly.Into == null ? Rests : 1.2;
                b.At = new Vector3d(p.x, p.y, from + (to - from) * u + 3.0 * u * (1 - u));
                b.Rim.Visible = true;
                b.Turn = new Quaternion(MeshBin.ToGodot((fly.To - fly.From).Normalized.Perp), (float)(-u * 5.5));
                continue;
            }
            var by = s.Ghosts.FirstOrDefault(g => g.Fetches == b.Stone && g is { Mood: GhostMood.Windup, Attack.Shape: AttackShape.Throw });
            b.Lifted = by == null ? 0 : Math.Clamp((by.Timer - 0.15) / (DuelSimulation.Heaved - 0.15), 0, 1);
            b.Rim.Visible = b.Lifted > 0;
            // it falls with the rest of the pillar, jumps once and lies still
            double t = Math.Min(1, b.Seen / 0.5), hop = b.Seen is > 0.5 and < 0.75 ? 0.10 * Math.Sin((b.Seen - 0.5) / 0.25 * Math.PI) : 0;
            var lies = b.Stone.From + (b.Stone.At - b.Stone.From) * t;
            b.At = new Vector3d(lies.x, lies.y, Rests + 1.3 * (1 - t * t) + hop);
            b.Turn = new Quaternion(new Vector3(0.7f, 0, 0.7f).Normalized(), (float)(3 * (1 - t))) * new Quaternion(Vector3.Up, b.Stone.Id * 1.3f);
            if (by != null && hands(by) is { } up)
            {
                double u = b.Lifted * b.Lifted * (3 - 2 * b.Lifted);
                b.At += (up - b.At) * u;
                // the throw starts where his hands had it
                if (b.Lifted > 0) b.From = b.At.z;
            }
        }
        foreach (var c in chips)
        {
            if (c.At.z <= c.Lies && c.Speed.z <= 0) continue;
            c.Speed += new Vector3d(0, 0, -9.8 * dt);
            c.At += c.Speed * dt;
            c.Node.Rotate(c.Axis, (float)(7 * dt));
            if (c.At.z >= c.Lies) continue;
            // one jump, then it lies
            c.At = new Vector3d(c.At.x, c.At.y, c.Lies);
            c.Speed = c.Speed.z < -1.5 ? new Vector3d(c.Speed.x * 0.4, c.Speed.y * 0.4, -c.Speed.z * 0.3) : Vector3d.Zero;
        }
    }

    private void Shatter(Vector3d at)
    {
        for (int i = 0; i < 9; i++)
        {
            double size = 0.07 + 0.09 * dice.NextDouble(), a = i * 0.7 + dice.NextDouble(), v = 1.2 + 2.6 * dice.NextDouble();
            if (chips.Count == MostChips)
            {
                chips[0].Node.QueueFree();
                chips.RemoveAt(0);
            }
            var node = Another(chipForms[i]);
            node.Scale = Vector3.One * (float)(size / ChipSize);
            chips.Add(new Chip
            {
                Node = node, At = at + new Vector3d(Math.Cos(a), Math.Sin(a), 0.5) * 0.12, Speed = new Vector3d(Math.Cos(a) * v, Math.Sin(a) * v, 1 + 2 * dice.NextDouble()),
                Axis = new Vector3((float)dice.NextDouble() - 0.5f, 0.2f, (float)dice.NextDouble() - 0.5f).Normalized(), Lies = 0.06 + size * 0.45
            });
        }
    }

    public void Draw()
    {
        foreach (var b in blocks.Values) (b.Node.Position, b.Node.Quaternion) = (Stage.At(new Vector2d(b.At.x, b.At.y), b.At.z), b.Turn);
        foreach (var c in chips) c.Node.Position = Stage.At(new Vector2d(c.At.x, c.At.y), c.At.z);
    }
}
