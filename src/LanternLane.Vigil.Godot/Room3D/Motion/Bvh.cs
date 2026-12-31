using System.Globalization;
using g3;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// A recording in the BVH format (Biovision hierarchy): joints with offsets to their parents, and for every frame the values of their
/// channels. Positions come out as (right, forward, up) of a figure that faces BVH's +Z with its left towards +X and +Y up, in the units
/// of the file. Godot-free.
/// </summary>
public sealed class Bvh
{
    public sealed record Joint(string Name, int Parent, Vector3d Offset, string[] Channels, int First);

    public IReadOnlyList<Joint> Joints { get; }
    public IReadOnlyList<double[]> Frames { get; }
    public double FrameTime { get; }

    private Bvh(List<Joint> joints, List<double[]> frames, double frameTime) => (Joints, Frames, FrameTime) = (joints, frames, frameTime);

    public int Index(string name)
    {
        for (int i = 0; i < Joints.Count; i++) if (Joints[i].Name == name) return i;
        throw new InvalidDataException($"no joint {name} in the recording");
    }

    public static Bvh Parse(TextReader text)
    {
        var words = text.ReadToEnd().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        int at = 0, values = 0;
        string Next() => at < words.Length ? words[at++] : throw new InvalidDataException("the recording ends too soon");
        double Number() => double.Parse(Next(), CultureInfo.InvariantCulture);
        void Expect(string word)
        {
            var got = Next();
            if (got != word) throw new InvalidDataException($"expected {word}, found {got}");
        }

        var joints = new List<Joint>();
        void Read(int parent, string name)
        {
            Expect("{");
            Expect("OFFSET");
            var offset = new Vector3d(Number(), Number(), Number());
            var channels = Array.Empty<string>();
            if (at < words.Length && words[at] == "CHANNELS")
            {
                at++;
                channels = new string[int.Parse(Next(), CultureInfo.InvariantCulture)];
                for (int i = 0; i < channels.Length; i++) channels[i] = Next();
            }
            int self = joints.Count;
            joints.Add(new Joint(name, parent, offset, channels, values));
            values += channels.Length;
            for (var word = Next(); word != "}"; word = Next())
            {
                if (word == "JOINT") Read(self, Next());
                else if (word == "End") { Expect("Site"); Read(self, name + "End"); }
                else throw new InvalidDataException($"unexpected {word}");
            }
        }

        Expect("HIERARCHY");
        Expect("ROOT");
        Read(-1, Next());
        Expect("MOTION");
        Expect("Frames:");
        int count = int.Parse(Next(), CultureInfo.InvariantCulture);
        Expect("Frame");
        Expect("Time:");
        double time = Number();
        var frames = new List<double[]>(count);
        for (int f = 0; f < count; f++)
        {
            var frame = new double[values];
            for (int i = 0; i < values; i++) frame[i] = Number();
            frames.Add(frame);
        }
        return new Bvh(joints, frames, time);
    }

    /// <summary>Where every joint is in frame <paramref name="f"/>.</summary>
    public Vector3d[] Positions(int f)
    {
        var values = Frames[f];
        var at = new Vector3d[Joints.Count];
        var turn = new Matrix3d[Joints.Count];
        for (int j = 0; j < Joints.Count; j++)
        {
            var joint = Joints[j];
            var move = joint.Offset;
            var own = Matrix3d.Identity;
            for (int c = 0; c < joint.Channels.Length; c++)
            {
                double v = values[joint.First + c];
                var name = joint.Channels[c];
                int axis = name[0] - 'X';
                if (axis < 0 || axis > 2) throw new InvalidDataException($"channel {name}");
                if (name.EndsWith("position", StringComparison.Ordinal)) move[axis] = joint.Offset[axis] * (joint.Parent < 0 ? 0 : 1) + v;
                else own = own * Turn(axis, v * Math.PI / 180);
            }
            if (joint.Parent < 0) (at[j], turn[j]) = (move, own);
            else (at[j], turn[j]) = (at[joint.Parent] + turn[joint.Parent] * move, turn[joint.Parent] * own);
        }
        for (int j = 0; j < at.Length; j++) at[j] = new Vector3d(-at[j].x, at[j].z, at[j].y);
        return at;
    }

    private static Matrix3d Turn(int axis, double a)
    {
        double c = Math.Cos(a), s = Math.Sin(a);
        return axis switch
        {
            0 => new Matrix3d(1, 0, 0, 0, c, -s, 0, s, c),
            1 => new Matrix3d(c, 0, s, 0, 1, 0, -s, 0, c),
            _ => new Matrix3d(c, -s, 0, s, c, 0, 0, 0, 1),
        };
    }
}
