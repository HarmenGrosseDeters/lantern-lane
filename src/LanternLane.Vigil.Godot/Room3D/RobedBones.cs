using g3;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// The legs and the skirt of a robed <see cref="SkinnedFigure"/>: the legs stand where <see cref="Gait"/> puts the feet, the skirt hangs on
/// strips of two bones, trails behind the walk, and a leg carries the cloth in front of it along. <paramref name="Size"/> is the figure's
/// height against a grown one and scales the reach of a leg into the cloth.
/// </summary>
public sealed record RobedBones((Vector3d Head, Vector3d Tail)[] Rest, int LegL, int LegR, int SkirtUpper, int SkirtLower, double[] Strips,
    double Waist, double Hem, double WaistRound, double HemRound, double Wide, double Deep, double Size)
{
    private (Vector3d Hip, Vector3d Knee, Vector3d Ankle) Leg(Gait gait, int i, Vector3d waist, double heading)
    {
        var (thigh, shin) = (Rest[i == 0 ? LegL : LegR], Rest[(i == 0 ? LegL : LegR) + 1]);
        var foot = gait[i];
        var ahead = new Vector3d(Math.Cos(heading), Math.Sin(heading), 0);
        var right = new Vector3d(ahead.y, -ahead.x, 0);
        var hip = waist + right * thigh.Head.x - new Vector3d(0, 0, Waist - thigh.Head.z);
        var ankle = new Vector3d(foot.At.x, foot.At.y, shin.Tail.z + foot.Lift);
        var knee = Hunter3D.Bend(hip, ankle, (thigh.Tail - thigh.Head).Length, (shin.Tail - shin.Head).Length,
            hip + ahead + right * (i == 0 ? -0.1 : 0.1) - new Vector3d(0, 0, 0.4));
        return (hip, knee, ankle);
    }

    public void Legs(SkinnedFigure body, Gait gait, Vector3d waist, double heading)
    {
        for (int i = 0; i < 2; i++)
        {
            int first = i == 0 ? LegL : LegR;
            var (hip, knee, ankle) = Leg(gait, i, waist, heading);
            var toe = new Vector3d(Math.Cos(gait[i].Heading), Math.Sin(gait[i].Heading), 0);
            body.Place(first, hip, knee, heading, true);
            body.Place(first + 1, knee, ankle, gait[i].Heading, true);
            body.Place(first + 2, ankle, ankle + toe * (0.15 * Size) - new Vector3d(0, 0, 0.05 * Size), gait[i].Heading);
        }
    }

    public void Skirt(SkinnedFigure body, Gait gait, Vector3d waist, double heading, Vector2d velocity, double spread)
    {
        var legs = new[] { Leg(gait, 0, waist, heading), Leg(gait, 1, waist, heading) };
        var f = new Vector2d(Math.Cos(heading), Math.Sin(heading));
        var r = new Vector2d(f.y, -f.x);
        double hemZ = Hem * waist.z / Waist;
        for (int s = 0; s < Strips.Length; s++)
        {
            var p = new Vector3d[3];
            for (int k = 0; k < 3; k++)
            {
                double t = k / 2.0, z = waist.z - (waist.z - hemZ) * t, a = Strips[s] * Math.PI;
                Vector2d at = waist.xy - velocity * (0.07 * t * t), way = r * (Math.Sin(a) * Wide) - f * (Math.Cos(a) * Deep);
                double far = WaistRound + (HemRound - WaistRound + spread) * t, push = 0;
                foreach (var (hip, knee, foot) in legs)
                {
                    Vector3d q = z > knee.z ? knee + (hip - knee) * Math.Clamp((z - knee.z) / Math.Max(0.05, hip.z - knee.z), 0, 1)
                                            : foot + (knee - foot) * Math.Clamp((z - foot.z) / Math.Max(0.05, knee.z - foot.z), 0, 1);
                    var d = q.xy - at;
                    double along = d.Dot(way), beside = Math.Abs(d.DotPerp(way));
                    push = Math.Max(push, (along + 0.09 * Size - far) * Math.Clamp(1.8 - beside / (0.13 * Size), 0, 1));
                }
                var o = at + way * (far + Math.Min(push, 0.28 * Size) * t);
                p[k] = new Vector3d(o.x, o.y, z);
            }
            body.Place(SkirtUpper + s, p[0], p[1], heading, true);
            body.Place(SkirtLower + s, p[1], p[2], heading, true);
        }
    }
}
