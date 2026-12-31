using g3;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// A recording carried onto the bones of a figure of other proportions. Every bone takes the direction it has in the recording, seen from
/// the way the recorded walker goes (so that the turns of hips and shoulders stay), and keeps the figure's own length; the height, the
/// sway to the side and the travel of the hips are measured in leg lengths. Neck and head keep only their movement, not their mean,
/// so that a figure looks where it goes. A stride of
/// a walk or run is cut out from one setting down of the left foot to the next, so that it can be played by the distance covered.
/// </summary>
public sealed class Recorded
{
    public const int Count = 17;

    /// <summary>A pose: head and tail of every bone as (right, forward, up), the hips over the origin, and which feet stand.</summary>
    public readonly record struct Pose((Vector3d Head, Vector3d Tail)[] Bones, bool LeftDown, bool RightDown);

    /// <summary>The joints of the recording between which each bone's direction is read. The default is the naming of 100STYLE.</summary>
    public static readonly (string From, string To)[] Joints =
    {
        ("Hips", "Chest2"), ("Chest2", "Chest4"), ("Chest4", "Neck"), ("Neck", "Head"), ("Head", "HeadEnd"),
        ("LeftShoulder", "LeftElbow"), ("LeftElbow", "LeftWrist"), ("LeftWrist", "LeftWristEnd"),
        ("LeftHip", "LeftKnee"), ("LeftKnee", "LeftAnkle"), ("LeftAnkle", "LeftToe"),
        ("RightShoulder", "RightElbow"), ("RightElbow", "RightWrist"), ("RightWrist", "RightWristEnd"),
        ("RightHip", "RightKnee"), ("RightKnee", "RightAnkle"), ("RightAnkle", "RightToe"),
    };

    private readonly Vector3d[][] directions;
    private readonly double[] height, travelled, aside;
    // the mean direction of neck and head, which gives way to the figure's own
    private readonly Vector3d meanNeck, meanHead;
    private readonly Vector3d[] acrossHips, acrossShoulders;
    private readonly bool[][] down;

    public double FrameTime { get; }
    public int Frames => height.Length;
    /// <summary>The way covered from the first frame to the last, in leg lengths.</summary>
    public double Length => travelled[^1];
    public double Seconds => (Frames - 1) * FrameTime;

    private Recorded(Vector3d[][] directions, double[] height, double[] travelled, double[] aside, Vector3d[] hips, Vector3d[] shoulders, bool[][] down, double frameTime)
    {
        (this.directions, this.height, this.travelled, this.aside, acrossHips, acrossShoulders, this.down, FrameTime) =
            (directions, height, travelled, aside, hips, shoulders, down, frameTime);
        Vector3d Mean(HumanBone b) => directions.Aggregate(Vector3d.Zero, (sum, d) => sum + d[(int)b]).Normalized;
        (meanNeck, meanHead) = (Mean(HumanBone.Neck), Mean(HumanBone.Head));
    }

    public static Recorded From(Bvh bvh, int first, int last, (string From, string To)[]? names = null)
    {
        names ??= Joints;
        var index = names.Select(n => (From: bvh.Index(n.From), To: bvh.Index(n.To))).ToArray();
        int leftHip = index[(int)HumanBone.LeftThigh].From, rightHip = index[(int)HumanBone.RightThigh].From;
        int leftArm = index[(int)HumanBone.LeftUpperArm].From, rightArm = index[(int)HumanBone.RightUpperArm].From;
        int[] ankles = { index[(int)HumanBone.LeftFoot].From, index[(int)HumanBone.RightFoot].From };

        int n = last - first + 1;
        var at = new Vector3d[n][];
        for (int f = 0; f < n; f++) at[f] = bvh.Positions(first + f);
        var (thigh, shin) = (index[(int)HumanBone.LeftThigh], index[(int)HumanBone.LeftShin]);
        double leg = at[0][thigh.From].Distance(at[0][thigh.To]) + at[0][shin.From].Distance(at[0][shin.To]);
        double floor = at.Min(p => Math.Min(p[ankles[0]].z, p[ankles[1]].z));

        var directions = new Vector3d[n][];
        var height = new double[n];
        var travelled = new double[n];
        var hips = new Vector3d[n];
        var shoulders = new Vector3d[n];
        var down = new bool[n][];

        // the way ahead: from where the hips start to where they end; standing still, where the hips face
        Vector3d Flat(Vector3d v) => new Vector3d(v.x, v.y, 0);
        var faced = Vector3d.Zero;
        foreach (var p in at) faced += Vector3d.AxisZ.Cross(Flat(p[rightHip] - p[leftHip]).Normalized);
        faced.Normalize();
        Vector3d Middle(Vector3d[] p) => (p[leftHip] + p[rightHip]) * 0.5;
        var whole = Flat(Middle(at[n - 1]) - Middle(at[0]));
        var forward = whole.Length > 0.3 * leg && Math.Abs(whole.Normalized.Dot(faced)) > 0.7 ? whole.Normalized : faced;
        if (forward.Dot(faced) < 0) forward = -forward;
        var right = forward.Cross(Vector3d.AxisZ);
        var aside = new double[n];
        for (int f = 0; f < n; f++)
        {
            var p = at[f];
            // beside the straight way from start to end
            aside[f] = (Middle(p) - Middle(at[0]) - whole * (f / (double)Math.Max(1, n - 1))).Dot(right) / leg;
            Vector3d Seen(Vector3d v) => new(v.Dot(right), v.Dot(forward), v.z);
            directions[f] = index.Select(b => Seen(p[b.To] - p[b.From]).Normalized).ToArray();
            hips[f] = Seen(p[rightHip] - p[leftHip]).Normalized;
            shoulders[f] = Seen(p[rightArm] - p[leftArm]).Normalized;
            height[f] = ((p[leftHip].z + p[rightHip].z) / 2 - floor) / leg;
            if (f > 0)
            {
                var step = (p[0] - at[f - 1][0]) / leg;
                travelled[f] = travelled[f - 1] + new Vector2d(step.x, step.y).Length;
            }
            // a foot stands while its ankle is low and hardly moves over the floor
            down[f] = ankles.Select(a =>
            {
                var (before, after) = (at[Math.Max(0, f - 1)][a], at[Math.Min(n - 1, f + 1)][a]);
                double speed = before.xy.Distance(after.xy) / leg / (bvh.FrameTime * (Math.Min(n - 1, f + 1) - Math.Max(0, f - 1)));
                return (p[a].z - floor) / leg < 0.17 && speed < 0.7;
            }).ToArray();
        }
        double mid = aside.Average();
        for (int f = 0; f < n; f++) aside[f] -= mid;
        return new Recorded(directions, height, travelled, aside, hips, shoulders, down, bvh.FrameTime);
    }

    /// <summary>One stride out of a longer walk or run: from a setting down of the left foot to the next, the one of middle length.</summary>
    public static Recorded Stride(Bvh bvh, (string From, string To)[]? names = null, (int First, int Last)? range = null)
    {
        var (first, last) = range ?? (0, bvh.Frames.Count - 1);
        var all = From(bvh, first, last, names);
        var sets = new List<int>();
        for (int f = 1; f < all.Frames; f++)
            // a flicker of contact is no new step
            if (all.down[f][0] && !all.down[f - 1][0] && (sets.Count == 0 || (f - sets[^1]) * all.FrameTime > 0.35)) sets.Add(f);
        if (sets.Count < 2) throw new InvalidDataException("no stride in the recording: the left foot is set down less than twice");
        var spans = Enumerable.Range(0, sets.Count - 1).Select(i => (From: sets[i], To: sets[i + 1])).OrderBy(s => s.To - s.From).ToArray();
        // of those about as long as the middle one, the straightest: recordings walk in rounds, and a stride in a bend is no good to go by
        var middle = spans[spans.Length / 2];
        double usual = middle.To - middle.From;
        double Bent((int From, int To) s)
        {
            double Yaw(int f) => Math.IEEERemainder(Math.Atan2(all.acrossHips[f].y, all.acrossHips[f].x) - Math.Atan2(all.acrossHips[s.From].y, all.acrossHips[s.From].x), Math.PI * 2);
            var yaws = Enumerable.Range(s.From, s.To - s.From + 1).Select(Yaw).ToArray();
            return yaws.Max() - yaws.Min();
        }
        var (from, to) = spans.Where(s => Math.Abs(s.To - s.From - usual) <= 0.12 * usual).OrderBy(Bent).First();
        return From(bvh, first + from, first + to, names);
    }

    /// <summary>A stride as the game keeps it: the directions and no more.</summary>
    public void Write(BinaryWriter w)
    {
        w.Write(Frames);
        w.Write(FrameTime);
        void Point(Vector3d v) { w.Write((float)v.x); w.Write((float)v.y); w.Write((float)v.z); }
        for (int f = 0; f < Frames; f++)
        {
            foreach (var d in directions[f]) Point(d);
            Point(acrossHips[f]);
            Point(acrossShoulders[f]);
            w.Write((float)height[f]);
            w.Write((float)travelled[f]);
            w.Write((float)aside[f]);
            w.Write(down[f][0]);
            w.Write(down[f][1]);
        }
    }

    public static Recorded Read(BinaryReader r)
    {
        int n = r.ReadInt32();
        double time = r.ReadDouble();
        Vector3d Point() => new(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
        var directions = new Vector3d[n][];
        var (hips, shoulders) = (new Vector3d[n], new Vector3d[n]);
        var (height, travelled, aside) = (new double[n], new double[n], new double[n]);
        var down = new bool[n][];
        for (int f = 0; f < n; f++)
        {
            directions[f] = new Vector3d[Count];
            for (int i = 0; i < Count; i++) directions[f][i] = Point();
            hips[f] = Point();
            shoulders[f] = Point();
            height[f] = r.ReadSingle();
            travelled[f] = r.ReadSingle();
            aside[f] = r.ReadSingle();
            down[f] = new[] { r.ReadBoolean(), r.ReadBoolean() };
        }
        return new Recorded(directions, height, travelled, aside, hips, shoulders, down, time);
    }

    /// <summary>
    /// The figure with the bones <paramref name="rest"/> at <paramref name="t"/> (0 to 1) of the recording. With <paramref name="loop"/>
    /// the end runs over into the beginning.
    /// </summary>
    public Pose Sample(double t, IReadOnlyList<(Vector3d Head, Vector3d Tail)> rest, bool loop = true)
    {
        if (rest.Count != Count) throw new ArgumentException($"a figure has {Count} bones", nameof(rest));
        int n = Frames;
        t = loop ? t - Math.Floor(t) : Math.Clamp(t, 0, 1);
        double x = t * (n - 1);
        int a = Math.Min((int)x, n - 2), b = a + 1;
        double u = x - a;
        // over the last tenth a stride is bent towards its own beginning, so that it closes
        double closing = loop ? Math.Clamp((t - 0.9) / 0.1, 0, 1) : 0;
        Vector3d Dir(Func<int, Vector3d> of)
        {
            var v = Vector3d.Lerp(of(a), of(b), u);
            if (closing > 0) v = Vector3d.Lerp(v, of(0), closing * closing * (3 - 2 * closing));
            return v.Normalized;
        }

        double Length(HumanBone bone) => rest[(int)bone].Head.Distance(rest[(int)bone].Tail);
        double leg = Length(HumanBone.LeftThigh) + Length(HumanBone.LeftShin);
        double ankle = rest[(int)HumanBone.LeftShin].Tail.z;
        double high = height[a] + (height[b] - height[a]) * u;
        if (closing > 0) high += (height[0] - high) * closing;

        double beside = aside[a] + (aside[b] - aside[a]) * u;
        if (closing > 0) beside += (aside[0] - beside) * closing;

        var bones = new (Vector3d Head, Vector3d Tail)[Count];
        var hipsRest = rest[(int)HumanBone.Hips].Head;
        double hipJoint = (rest[(int)HumanBone.LeftThigh].Head.z + rest[(int)HumanBone.RightThigh].Head.z) / 2;
        // the hip joints as high as in the recording, over the figure's own ankles
        var hips = new Vector3d(beside * leg, 0, ankle + high * leg + (hipsRest.z - hipJoint));
        Vector3d Way(HumanBone bone)
        {
            var d = Dir(f => directions[f][(int)bone]);
            if (bone is not (HumanBone.Neck or HumanBone.Head)) return d;
            var own = (rest[(int)bone].Tail - rest[(int)bone].Head).Normalized;
            return (own + d - (bone == HumanBone.Neck ? meanNeck : meanHead)).Normalized;
        }
        void Place(HumanBone bone, Vector3d head) => bones[(int)bone] = (head, head + Way(bone) * Length(bone));

        Place(HumanBone.Hips, hips);
        Place(HumanBone.Spine, bones[(int)HumanBone.Hips].Tail);
        Place(HumanBone.Chest, bones[(int)HumanBone.Spine].Tail);
        Place(HumanBone.Neck, bones[(int)HumanBone.Chest].Tail);
        Place(HumanBone.Head, bones[(int)HumanBone.Neck].Tail);

        var across = Dir(f => acrossShoulders[f]);
        var hipLine = Dir(f => acrossHips[f]);
        foreach (var side in new[] { HumanBone.LeftUpperArm, HumanBone.RightUpperArm })
        {
            // the shoulder keeps its place on the chest and turns with the shoulder line
            var off = rest[(int)side].Head - rest[(int)HumanBone.Chest].Tail;
            var head = bones[(int)HumanBone.Chest].Tail + across * off.x + Vector3d.AxisZ.Cross(across).Normalized * off.y + Vector3d.AxisZ * off.z;
            Place(side, head);
            Place(side + 1, bones[(int)side].Tail);
            Place(side + 2, bones[(int)side + 1].Tail);
        }
        foreach (var side in new[] { HumanBone.LeftThigh, HumanBone.RightThigh })
        {
            var off = rest[(int)side].Head - hipsRest;
            var head = hips + hipLine * off.x + Vector3d.AxisZ.Cross(hipLine).Normalized * off.y + Vector3d.AxisZ * off.z;
            Place(side, head);
            Place(side + 1, bones[(int)side].Tail);
            Place(side + 2, bones[(int)side + 1].Tail);
        }
        int near = u < 0.5 ? a : b;
        return new Pose(bones, down[near][0], down[near][1]);
    }
}
