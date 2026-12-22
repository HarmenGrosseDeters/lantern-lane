using Godot;
using g3;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>Two sockets, a mouth and two sparks for eyes, laid on the front of a skull.</summary>
public static class GhostFace
{
    public static readonly Color Calm = new(0.75f, 1.0f, 1.0f), Knowing = new(1.0f, 0.62f, 0.12f), Pained = new(1f, 0.92f, 0.75f);

    /// <param name="face">Turns (forward, left, up) into a direction of the room.</param>
    /// <param name="look">How far the sparks have moved to the left, -1 to 1.</param>
    /// <param name="open">How far the mouth is open, 1 is normal.</param>
    public static void Draw(MeshBin dark, MeshBin eyes, Vector3d skull, double size, Func<double, double, double, Vector3d> face, Color spark, double look = 0, double open = 1, double blaze = 1)
    {
        var black = new Color(0.004f, 0.012f, 0.03f);
        Socket(0.088, 0.03, 0.058, 0.080);
        Socket(-0.088, 0.03, 0.054, 0.076);
        Socket(0.0, -0.14, 0.055, 0.100 * open);

        void Socket(double left, double up, double rx, double rz)
        {
            Vector3d On(double l, double u, double r)
            {
                double y = left + l, z = up + u;
                double x = Math.Sqrt(Math.Max(0.001, 0.0484 - Math.Min(y * y + z * z * 0.6, 0.046)));
                return skull + face(x + r, y, z) * size;
            }
            const int n = 10;
            double e = 0.014 * blaze, m = look * 0.030;
            for (int i = 0; i < n; i++)
            {
                double a = Math.PI * 2 * i / n, b = Math.PI * 2 * (i + 1) / n;
                dark.Tri(On(0, 0, 0.055), On(Math.Cos(a) * rx, Math.Sin(a) * rz, 0.045), On(Math.Cos(b) * rx, Math.Sin(b) * rz, 0.045), face(1, 0, 0), black);
                if (up > 0) eyes.Tri(On(m, -0.01, 0.07), On(m + Math.Cos(a) * e, -0.01 + Math.Sin(a) * e * 1.3, 0.07), On(m + Math.Cos(b) * e, -0.01 + Math.Sin(b) * e * 1.3, 0.07), face(1, 0, 0), spark);
            }
        }
    }

    /// <summary>A frame that looks along <paramref name="heading"/>, turned a little towards the camera so that the face can be read.</summary>
    public static Func<double, double, double, Vector3d> Frame(double heading, double nod = 0.30, double toCamera = 0.42)
    {
        double a = heading + Math.IEEERemainder(-Math.PI / 2 - heading, Math.PI * 2) * toCamera;
        double c = Math.Cos(a), s = Math.Sin(a), cn = Math.Cos(nod), sn = Math.Sin(nod);
        return (forward, left, up) =>
        {
            double f = forward * cn - up * sn, u = forward * sn + up * cn;
            return new Vector3d(c * f - s * left, s * f + c * left, u);
        };
    }
}
