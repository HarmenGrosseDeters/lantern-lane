using Godot;
using g3;
using LanternLane.Vigil.Core.Armour;
using Part = LanternLane.Vigil.Core.Exact.Part;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// The sheet of one part of the guard's armour, in the part's own measure (x and y across the bone, z along it): the shape of the rules with its bands and
/// edges, pressed in where blades landed and open where it is torn.
/// </summary>
public static class BeatenPlate
{
    public readonly record struct Facet(Vector3d A, Vector3d B, Vector3d C, Vector3d Out, Color Colour);

    // alpha 1: hammered sheet, 0: smooth (see iron.gdshader)
    private static readonly Color Steel = new(0.33f, 0.35f, 0.42f), Dull = new(0.24f, 0.26f, 0.32f), Gold = new(0.60f, 0.42f, 0.17f, 0), Dark = new(0.02f, 0.03f, 0.05f, 0), Bare = new(1.10f, 1.12f, 1.20f, 0),
        Inside = new(0.07f, 0.12f, 0.20f), Fresh = new(1.6f, 1.0f, 0.55f, 0);
    private const int Around = 28;

    /// <summary>Bones that point down have their front on the other side.</summary>
    public static double Front(Part part) => part <= Part.Head ? Math.PI / 2 : -Math.PI / 2;

    /// <summary>How far bands, ribs and overlapping lames stand out of the plain shape.</summary>
    private static double Relief(Part part, double z, double turn)
    {
        double ahead = Math.IEEERemainder(turn - Front(part), Math.PI * 2);
        static double Lames(double z, double each, double high) { double t = z / each; return high * (1 - (t - Math.Floor(t))); }
        return part switch
        {
            Part.Pelvis => Lames(z + 0.17, 0.070, 0.012) + 0.006 * Math.Cos(turn * 7),
            Part.Belly => Lames(z, 0.045, 0.007),
            Part.Chest => 0.016 * Math.Exp(-ahead * ahead / 0.05) + 0.005 * Math.Cos(ahead * 6) * Math.Clamp(z / 0.1, 0, 1),
            Part.Head => 0.014 * Math.Exp(-ahead * ahead / 0.018) * Math.Clamp((0.12 - z) / 0.05, 0, 1) + (z > 0.10 ? 0.010 * Math.Exp(-Math.Pow(Math.Sin(ahead) / 0.16, 2)) : 0),
            Part.UpperArmL or Part.UpperArmR when z < 0.10 => Lames(z + 0.07, 0.048, 0.010),
            Part.ShinL or Part.ShinR => 0.010 * Math.Exp(-ahead * ahead / 0.06) + (z < 0.05 ? 0.010 * Math.Exp(-ahead * ahead / 0.5) : 0),
            _ => 0
        };
    }

    private static Color Paint(Part part, double z, double turn)
    {
        var rings = PlateShapes.Of(part);
        double low = z - rings[0].Z, high = rings[^1].Z - z, ahead = Math.Abs(Math.IEEERemainder(turn - Front(part), Math.PI * 2));
        float k = (float)(1 + 0.10 * StoneMason.Noise(turn * 3 + (int)part, z * 26, 4));
        Color Of(Color c) => new(c.R * k, c.G * k, c.B * k, c.A);
        switch (part)
        {
            case Part.Head:
                // the slit for the eyes, and a brass cross round it
                if (z is > 0.058 and < 0.080 && ahead < 0.85 && ahead > 0.07) return Dark;
                if (z is > 0.044 and < 0.094 && ahead < 1.0 || ahead < 0.085 && z < 0.13) return Of(Gold);
                if (z < 0.036 && ahead is > 0.2 and < 0.62 && Math.Sin(z * 420) > 0.2 && Math.Sin(ahead * 42) > 0) return Dark;
                return Of(low < 0.012 ? Gold : Steel);
            case Part.Neck: return Of(low < 0.014 ? Gold : Dull);
            case Part.Chest:
                if (low < 0.014 || high < 0.016) return Of(Gold);
                // a collar that comes to a point on the breast
                return Of(ahead < 1.2 && Math.Abs(z - (0.115 + 0.075 * ahead)) < 0.008 ? Gold : Steel);
            case Part.Pelvis: return Of(low < 0.014 || high < 0.012 ? Gold : (int)Math.Floor((z + 0.17) / 0.070) % 2 == 0 ? Steel : Dull);
            case Part.Belly: return Of(Dull);
            case Part.UpperArmL or Part.UpperArmR: return Of(z is > -0.052 and < -0.038 || z is > 0.082 and < 0.098 ? Gold : z < 0.10 ? Steel : Dull);
            case Part.ForearmL or Part.ForearmR: return Of(high < 0.014 || z is > 0.036 and < 0.050 ? Gold : Steel);
            case Part.ShinL or Part.ShinR: return Of(high < 0.014 || z is > 0.036 and < 0.050 ? Gold : Steel);
            case Part.ThighL or Part.ThighR: return Of(high < 0.014 ? Gold : Dull);
            default: return Of(Dull);
        }
    }

    private const double TearLong = 0.085, TearWide = 0.028;
    private const double DentLong = 0.080, DentWide = 0.034;

    /// <summary>Lying along the blade and across it, seen from a dent.</summary>
    private static (double Along, double Across) From(in Dent d, Vector3d p)
    {
        var q = p - d.At;
        double along = q.Dot(d.Along);
        return (along, (q - d.Along * along).Length);
    }

    private static Vector3d Beaten(Vector3d p, List<Dent> dents)
    {
        double deep = 0;
        foreach (var d in dents)
        {
            var (a, c) = From(d, p);
            double fade = Math.Exp(-(a * a) / (DentLong * DentLong));
            // iron that is pressed in is pushed up beside the groove
            deep += 0.034 * d.Deep * fade * (Math.Exp(-(c * c) / (DentWide * DentWide)) - 0.32 * Math.Exp(-Math.Pow((c - 2.0 * DentWide) / (0.8 * DentWide), 2)));
        }
        double r = Math.Sqrt(p.x * p.x + p.y * p.y);
        if (r < 1e-6) return p;
        double k = Math.Max(0.35, 1 - Math.Min(deep, 0.060) / r);
        return new Vector3d(p.x * k, p.y * k, p.z);
    }

    /// <summary>Inside the tear that a blade has left in a plate that is torn.</summary>
    private static bool Open(Vector3d p, List<Dent> dents)
    {
        foreach (var d in dents)
        {
            var (a, c) = From(d, p);
            double ragged = 0.005 * StoneMason.Noise(p.x * 60 + p.y * 40, p.z * 60, 5);
            if (Math.Abs(a) < TearLong * d.Deep && c + ragged < TearWide * d.Deep * (1 - Math.Pow(a / (TearLong * d.Deep), 2))) return true;
        }
        return false;
    }

    public static List<Facet> Build(Part part, IReadOnlyList<Dent> all, bool torn)
    {
        var dents = all.Where(d => d.Part == part).ToList();
        var into = new List<Facet>();
        var rings = PlateShapes.Of(part);
        double z0 = rings[0].Z, z1 = rings[^1].Z;
        // rows at every ring of the rules, so that no edge is cut off, and finer ones between
        var rows = new List<double>();
        for (int i = 0; i + 1 < rings.Count; i++)
        {
            int n = Math.Max(1, (int)Math.Ceiling((rings[i + 1].Z - rings[i].Z) / 0.016));
            for (int k = 0; k < n; k++) rows.Add(rings[i].Z + (rings[i + 1].Z - rings[i].Z) * k / n);
        }
        rows.Add(z1);
        Vector3d On(double z, double turn)
        {
            var p = PlateShapes.Surface(part, z, turn);
            double r = Math.Sqrt(p.x * p.x + p.y * p.y), k = r > 1e-6 ? 1 + Relief(part, z, turn) / r : 1;
            return new Vector3d(p.x * k, p.y * k, z);
        }
        for (int i = 0; i + 1 < rows.Count; i++)
            for (int j = 0; j < Around; j++)
            {
                double a = Math.PI * 2 * j / Around, b = Math.PI * 2 * (j + 1) / Around, za = rows[i], zb = rows[i + 1];
                var colour = Paint(part, (za + zb) / 2, (a + b) / 2);
                Piece(On(za, a), On(za, b), On(zb, b), colour, 0);
                Piece(On(za, a), On(zb, b), On(zb, a), colour, 0);
            }
        return into;

        void Piece(Vector3d a, Vector3d b, Vector3d c, Color colour, int depth)
        {
            var mid = (a + b + c) / 3;
            double nearest = double.MaxValue, groove = double.MaxValue;
            foreach (var d in dents)
            {
                var (along, across) = From(d, mid);
                nearest = Math.Min(nearest, Math.Max(Math.Abs(along) - 0.10, across));
                if (Math.Abs(along) < 0.085) groove = Math.Min(groove, across);
            }
            double longest = Math.Max((a - b).Length, Math.Max((b - c).Length, (c - a).Length));
            if (nearest < 0.060 && longest > (nearest < 0.045 && torn ? 0.009 : 0.016) && depth < 4)
            {
                Vector3d ab = (a + b) / 2, bc = (b + c) / 2, ca = (c + a) / 2;
                Piece(a, ab, ca, colour, depth + 1);
                Piece(ab, b, bc, colour, depth + 1);
                Piece(ca, bc, c, colour, depth + 1);
                Piece(ab, bc, ca, colour, depth + 1);
                return;
            }
            if (torn && Open(mid, dents)) return;
            // bare metal where the edge has scraped, bright at the rim of a tear
            if (groove < 0.007) colour = Bare;
            else if (torn && groove < 0.060 && dents.Any(d => { var (al, ac) = From(d, mid); return Math.Abs(al) < 1.08 * TearLong * d.Deep && ac < 1.3 * TearWide * d.Deep; })) colour = Fresh;
            else if (groove < 0.028) colour = new Color(colour.R * 0.55f, colour.G * 0.55f, colour.B * 0.58f, 0);
            var out_ = new Vector3d(mid.x, mid.y, 0);
            Vector3d p = Beaten(a, dents), q = Beaten(b, dents), r = Beaten(c, dents);
            into.Add(new(p, q, r, out_, colour));
            Vector3d In(Vector3d v) => new(v.x * 0.94, v.y * 0.94, v.z);
            into.Add(new(In(p), In(q), In(r), -out_, Inside));
        }
    }

    public static void Put(MeshBin bin, IEnumerable<Facet> facets)
    {
        foreach (var f in facets) bin.Tri(f.A, f.B, f.C, f.Out, f.Colour);
    }

    /// <summary>
    /// Both halves of a sheet that a blade has gone through, along the plane through <paramref name="at"/>. The fresh edge shines.
    /// </summary>
    public static (List<Facet> Over, List<Facet> Under) Halve(List<Facet> sheet, Vector3d at, Vector3d normal)
    {
        var halves = (Over: new List<Facet>(), Under: new List<Facet>());
        foreach (var f in sheet)
        {
            foreach (double side in new[] { 1.0, -1.0 })
            {
                var into = side > 0 ? halves.Over : halves.Under;
                var ring = new List<Vector3d>();
                var corners = new[] { f.A, f.B, f.C };
                for (int i = 0; i < 3; i++)
                {
                    Vector3d p = corners[i], q = corners[(i + 1) % 3];
                    double hp = side * (p - at).Dot(normal), hq = side * (q - at).Dot(normal);
                    if (hp >= 0) ring.Add(p);
                    if (hp >= 0 != hq >= 0) ring.Add(p + (q - p) * (hp / (hp - hq)));
                }
                bool edge = Math.Abs(((f.A + f.B + f.C) / 3 - at).Dot(normal)) < 0.010;
                for (int i = 1; i + 1 < ring.Count; i++) into.Add(new(ring[0], ring[i], ring[i + 1], f.Out, edge ? Fresh : f.Colour));
            }
        }
        return halves;
    }
}
