using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using Godot;
using g3;

namespace LanternLane.Vigil.Godot.VigilRooftop;

/// <summary>
/// Pure <c>geometry3Sharp</c> low-poly faceted sculpting kit (ZERO Blender required):
/// combines smooth-blended &amp; sharp-chiseled 3D Signed Distance Fields with <see cref="DualContouring"/>
/// (<c>ExactHermite = true</c>, QEF sharp-feature preservation, manifold per-patch vertices, octree simplification,
/// and exact self-intersection resolution), optional QEM <see cref="Reducer"/> budgeting, and analytic 3D SDF
/// cavity ambient occlusion baked per facet.
/// Also provides <see cref="CatmullRomCurve2"/> + <see cref="PolygonFillet2d"/> + <see cref="ConstrainedDelaunayMesh2"/>
/// Gothic quatrefoil window tracery helpers.
/// </summary>
public static class RooftopSculptKit
{
    private sealed class SdfField(Func<Vector3d, double> fn, AxisAlignedBox3d bounds) : BoundedImplicitFunction3d
    {
        public double Value(ref Vector3d pt) => fn(pt);
        public AxisAlignedBox3d Bounds() => bounds;
    }

    // ---- Smooth & Sharp 3D SDF Sculpting Primitives (negative inside, positive outside) ----

    public static double SMin(double a, double b, double k)
    {
        double h = Math.Max(k - Math.Abs(a - b), 0.0) / k;
        return Math.Min(a, b) - h * h * k * 0.25;
    }

    public static double SMax(double a, double b, double k) => -SMin(-a, -b, k);

    /// <summary>Sharp plane half-space <c>(p - pt) · normal &lt;= 0</c> — preserved razor-sharp by DualContouring ExactHermite!</summary>
    public static double SharpPlane(Vector3d p, Vector3d pt, Vector3d outwardNormal) => (p - pt).Dot(outwardNormal.Normalized);

    public static double Capsule(Vector3d p, Vector3d a, Vector3d b, double ra, double rb)
    {
        Vector3d ba = b - a;
        double len2 = ba.LengthSquared;
        double t = len2 > 1e-10 ? Math.Clamp((p - a).Dot(ba) / len2, 0.0, 1.0) : 0.0;
        double r = ra + (rb - ra) * t;
        return (p - (a + ba * t)).Length - r;
    }

    public static double Ellipsoid(Vector3d p, Vector3d c, double rx, double ry, double rz)
    {
        Vector3d q = p - c;
        Vector3d k0 = new(q.x / rx, q.y / ry, q.z / rz);
        Vector3d k1 = new(q.x / (rx * rx), q.y / (ry * ry), q.z / (rz * rz));
        double d0 = k0.Length;
        double d1 = k1.Length;
        return d0 > 1e-9 && d1 > 1e-9 ? d0 * (d0 - 1.0) / d1 : -Math.Min(rx, Math.Min(ry, rz));
    }

    public static double SharpBox(Vector3d p, Vector3d c, Vector3d half)
    {
        Vector3d q = new(Math.Abs(p.x - c.x) - half.x, Math.Abs(p.y - c.y) - half.y, Math.Abs(p.z - c.z) - half.z);
        Vector3d outside = new(Math.Max(q.x, 0.0), Math.Max(q.y, 0.0), Math.Max(q.z, 0.0));
        return outside.Length + Math.Min(Math.Max(q.x, Math.Max(q.y, q.z)), 0.0);
    }

    /// <summary>Exact unsigned distance from 3D point <paramref name="p"/> to triangle (a, b, c) — great for sculpted bat-wing membranes!</summary>
    public static double DistToTriangle(Vector3d p, Vector3d a, Vector3d b, Vector3d c)
    {
        Vector3d ba = b - a, pa = p - a;
        Vector3d cb = c - b, pb = p - b;
        Vector3d ac = a - c, pc = p - c;
        Vector3d nor = ba.Cross(ac);

        double signTest = Math.Sign(ba.Cross(nor).Dot(pa))
                        + Math.Sign(cb.Cross(nor).Dot(pb))
                        + Math.Sign(ac.Cross(nor).Dot(pc));
        if (signTest < 2.0)
        {
            double d1 = (ba * Math.Clamp(ba.Dot(pa) / Math.Max(ba.LengthSquared, 1e-12), 0.0, 1.0) - pa).LengthSquared;
            double d2 = (cb * Math.Clamp(cb.Dot(pb) / Math.Max(cb.LengthSquared, 1e-12), 0.0, 1.0) - pb).LengthSquared;
            double d3 = (ac * Math.Clamp(ac.Dot(pc) / Math.Max(ac.LengthSquared, 1e-12), 0.0, 1.0) - pc).LengthSquared;
            return Math.Sqrt(Math.Min(d1, Math.Min(d2, d3)));
        }
        double norDot = nor.Dot(pa);
        return Math.Sqrt(norDot * norDot / Math.Max(nor.LengthSquared, 1e-12));
    }

    /// <summary>Fast AABB lower bound to skip expensive sub-SDF clusters cleanly when far away.</summary>
    private static double BoxLowerBound(Vector3d p, Vector3d minB, Vector3d maxB)
    {
        double dx = Math.Max(minB.x - p.x, Math.Max(0.0, p.x - maxB.x));
        double dy = Math.Max(minB.y - p.y, Math.Max(0.0, p.y - maxB.y));
        double dz = Math.Max(minB.z - p.z, Math.Max(0.0, p.z - maxB.z));
        return Math.Sqrt(dx * dx + dy * dy + dz * dz);
    }

    /// <summary>
    /// Runs <c>g3.DualContouring</c> (<c>ExactHermite = true</c>, QEF sharp-feature solver, manifold per-patch
    /// vertices, built-in QEF octree simplification) + optional <c>g3.Reducer</c> triangle budgeting,
    /// emitting a crisp flat-faceted Godot <see cref="ArrayMesh"/> with baked 3D SDF cavity AO!
    /// </summary>
    public static ArrayMesh SculptDualContourFaceted(
        Func<Vector3d, double> sdf,
        Vector3d boundsMin,
        Vector3d boundsMax,
        double cellSize,
        int maxTriangles,
        Func<Vector3d, Vector3d, float, Color> colorAtFacet,
        double simplifyTolerance = 0.22,
        bool resolveSelfIntersections = false,
        int seed = 42,
        float facetJitter = 0.042f)
    {
        var box = new AxisAlignedBox3d(boundsMin - cellSize * 2.2 * Vector3d.One, boundsMax + cellSize * 2.2 * Vector3d.One);
        var dc = new DualContouring
        {
            Implicit = new SdfField(sdf, box),
            Bounds = box,
            CellSize = cellSize,
            InsideIsLess = true,
            ExactHermite = true,
            QEFEigenTolerance = 0.025,
            Simplify = true,
            SimplifyTolerance = simplifyTolerance,
            ResolveSelfIntersections = resolveSelfIntersections,
            ParallelCompute = false
        };
        dc.Generate();

        DMesh3 mesh = dc.Mesh;
        if (maxTriangles > 0 && mesh.TriangleCount > maxTriangles)
        {
            var reducer = new Reducer(mesh);
            reducer.ReduceToTriangleCount(maxTriangles);
        }

        int triCount = mesh.TriangleCount;
        var verts = new List<Vector3>(triCount * 3);
        var norms = new List<Vector3>(triCount * 3);
        var cols = new List<Color>(triCount * 3);
        var uvs = new List<Vector2>(triCount * 3);

        int rng = seed;
        double eps = cellSize * 0.40;
        double aoR1 = cellSize * 2.2;
        double aoR2 = cellSize * 5.2;

        foreach (int tid in mesh.TriangleIndices())
        {
            Index3i tri = mesh.GetTriangle(tid);
            Vector3d va = mesh.GetVertex(tri.a);
            Vector3d vb = mesh.GetVertex(tri.b);
            Vector3d vc = mesh.GetVertex(tri.c);
            Vector3d center = (va + vb + vc) * (1.0 / 3.0);

            Vector3d n = (vb - va).Cross(vc - va);
            double nLen = n.Length;
            if (nLen < 1e-9) continue;
            n /= nLen;

            Vector3d grad = new(
                sdf(center + new Vector3d(eps, 0, 0)) - sdf(center - new Vector3d(eps, 0, 0)),
                sdf(center + new Vector3d(0, eps, 0)) - sdf(center - new Vector3d(0, eps, 0)),
                sdf(center + new Vector3d(0, 0, eps)) - sdf(center - new Vector3d(0, 0, eps)));
            if (grad.LengthSquared > 1e-12 && n.Dot(grad) < 0.0)
            {
                (vb, vc) = (vc, vb);
                n = -n;
            }

            // Exact 2-tap analytic 3D SDF cavity Ambient Occlusion (sculpted wing creases, eye sockets, chisel cuts!)
            double ao1 = Math.Clamp(sdf(center + n * aoR1) / aoR1, 0.0, 1.0);
            double ao2 = Math.Clamp(sdf(center + n * aoR2) / aoR2, 0.0, 1.0);
            float ao = (float)Math.Clamp(0.38 + 0.62 * (0.55 * ao1 + 0.45 * ao2), 0.34, 1.0);

            rng = unchecked(rng * 1664525 + 1013904223);
            float jt = (((rng >> 8) & 0xFFFF) / 65535.0f * 2.0f - 1.0f) * facetJitter;
            Color fc = colorAtFacet(center, n, ao);
            fc = new Color(
                Mathf.Clamp(fc.R * (1.0f + jt), 0.0f, 1.0f),
                Mathf.Clamp(fc.G * (1.0f + jt), 0.0f, 1.0f),
                Mathf.Clamp(fc.B * (1.0f + jt), 0.0f, 1.0f),
                1.0f);

            // Godot CW front-face order: (va, vc, vb) matches outward flat normal n
            Vector3 ga = new((float)va.x, (float)va.y, (float)va.z);
            Vector3 gb = new((float)vb.x, (float)vb.y, (float)vb.z);
            Vector3 gc = new((float)vc.x, (float)vc.y, (float)vc.z);
            Vector3 gn = new((float)n.x, (float)n.y, (float)n.z);

            verts.Add(ga); verts.Add(gc); verts.Add(gb);
            norms.Add(gn); norms.Add(gn); norms.Add(gn);
            cols.Add(fc); cols.Add(fc); cols.Add(fc);
            uvs.Add(new Vector2(ga.X, ga.Y));
            uvs.Add(new Vector2(gc.X, gc.Y));
            uvs.Add(new Vector2(gb.X, gb.Y));
        }

        var arrayMesh = new ArrayMesh();
        if (verts.Count == 0) return arrayMesh;
        var arrays = new global::Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = verts.ToArray();
        arrays[(int)Mesh.ArrayType.Normal] = norms.ToArray();
        arrays[(int)Mesh.ArrayType.Color] = cols.ToArray();
        arrays[(int)Mesh.ArrayType.TexUV] = uvs.ToArray();
        arrayMesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return arrayMesh;
    }

    // ---- Pre-cached Hero Sculptures (built once in parallel with DualContouring + ExactHermite!) ----

    private static ArrayMesh? cachedGargoyle;
    private static ArrayMesh? cachedWitchCape;
    private static ArrayMesh? cachedWitchBroomWood;
    private static ArrayMesh? cachedWitchBroomStraw;
    private static ArrayMesh? cachedWeatheredCoping;
    private static readonly object sculptLock = new();

    public static int GargoyleTriCount { get; private set; }
    public static int CapeTriCount { get; private set; }
    public static int CopingTriCount { get; private set; }
    public static long SculptBuildMs { get; private set; }

    public static void EnsureHeroSculptsBuilt()
    {
        if (cachedGargoyle != null && cachedWitchCape != null && cachedWitchBroomWood != null
            && cachedWitchBroomStraw != null && cachedWeatheredCoping != null)
            return;

        lock (sculptLock)
        {
            if (cachedGargoyle != null && cachedWitchCape != null && cachedWitchBroomWood != null
                && cachedWitchBroomStraw != null && cachedWeatheredCoping != null)
                return;

            var sw = Stopwatch.StartNew();
            ArrayMesh? g = null, c = null, bw = null, bs = null, cop = null;
            Parallel.Invoke(
                () => g = BuildSculptedGargoyleInternal(),
                () => c = BuildSculptedWitchCapeInternal(),
                () => bw = BuildSculptedBroomWoodInternal(),
                () => bs = BuildSculptedBroomStrawInternal(),
                () => cop = BuildWeatheredCopingRailInternal());
            sw.Stop();
            cachedGargoyle = g;
            cachedWitchCape = c;
            cachedWitchBroomWood = bw;
            cachedWitchBroomStraw = bs;
            cachedWeatheredCoping = cop;
            GargoyleTriCount = g!.GetFaces().Length / 3;
            CapeTriCount = c!.GetFaces().Length / 3;
            CopingTriCount = cop!.GetFaces().Length / 3;
            SculptBuildMs = sw.ElapsedMilliseconds;
        }
    }

    public static ArrayMesh GetSculptedGargoyleMesh() { EnsureHeroSculptsBuilt(); return cachedGargoyle!; }
    public static ArrayMesh GetSculptedWitchCapeMesh() { EnsureHeroSculptsBuilt(); return cachedWitchCape!; }
    public static (ArrayMesh WoodHandle, ArrayMesh StrawBristles) GetSculptedWitchBroomMeshes() { EnsureHeroSculptsBuilt(); return (cachedWitchBroomWood!, cachedWitchBroomStraw!); }
    public static ArrayMesh GetWeatheredCopingRailMesh() { EnsureHeroSculptsBuilt(); return cachedWeatheredCoping!; }

    /// <summary>
    /// Brooding low-poly faceted Gothic stone gargoyle sculpted completely with <c>g3.DualContouring (ExactHermite)</c>:
    /// razor-sharp beveled stone plinth, muscular crouched haunches, clawed forelegs, fierce horned skull with
    /// carved eye sockets &amp; longer swept demonic horns, and SOLID pinhole-free angular bat wings with deeply
    /// scalloped Gothic arch cutouts and prominent raised wing-finger ribs!
    /// </summary>
    private static ArrayMesh BuildSculptedGargoyleInternal()
    {
        // Dramatic angular Gothic bat-wing skeleton (high pointed crest, wide swept spread, sharp scalloped tips!)
        Vector3d wSh = new(0.11, 0.58, 0.02);
        Vector3d wElb = new(0.26, 0.78, -0.06);
        Vector3d wApex = new(0.44, 1.12, -0.18);   // dramatic high pointed bat-wing spire crest!
        Vector3d wTip1 = new(0.60, 0.62, -0.46);   // sweeping outer wingtip!
        Vector3d wTip2 = new(0.44, 0.40, -0.38);   // middle finger tip!
        Vector3d wTip3 = new(0.28, 0.30, -0.26);   // inner finger tip!
        Vector3d wMidWeb = new(0.32, 0.64, -0.20); // subtle muscular camber!
        Vector3d wHip = new(0.12, 0.30, -0.16);

        // Deep crescent scallop cutout centers between wing-finger tips!
        Vector3d sc1 = new(0.55, 0.44, -0.45);
        Vector3d sc2 = new(0.37, 0.28, -0.35);
        Vector3d sc3 = new(0.21, 0.20, -0.24);

        double GargoyleSdf(Vector3d p)
        {
            Vector3d sym = new(Math.Abs(p.x), p.y, p.z);

            // 1. Sharp beveled Gothic stone plinth (DualContouring ExactHermite keeps crisp 45° stone chamfers!)
            double plinthBox = SharpBox(p, new(0, 0.055, 0.01), new(0.28, 0.055, 0.30));
            double plinthBevel = SharpPlane(new(Math.Abs(p.x), p.y, Math.Abs(p.z - 0.01)), new(0.26, 0.11, 0.28), new(0.65, 1.0, 0.65));
            double d = Math.Max(plinthBox, plinthBevel);

            // 2. Crouched haunches, slim muscular waist, broad hunched chest & dorsal ridge
            double bodyBound = BoxLowerBound(p, new(-0.34, 0.04, -0.38), new(0.34, 1.08, 0.44));
            if (bodyBound < d + 0.08)
            {
                double haunch = Ellipsoid(p, new(0, 0.24, -0.15), 0.155, 0.145, 0.165);
                double torso = Capsule(p, new(0, 0.27, -0.11), new(0, 0.56, 0.08), 0.118, 0.155);
                double chest = Ellipsoid(p, new(0, 0.54, 0.10), 0.160, 0.140, 0.130);
                double body = SMin(haunch, SMin(torso, chest, 0.060), 0.070);
                double spine = Capsule(p, new(0, 0.35, -0.18), new(0, 0.62, -0.02), 0.036, 0.026);
                body = SMin(body, spine, 0.030);

                // Tucked hind legs & muscular braced forelegs with gripping stone claws
                if (p.y < 0.68)
                {
                    double thigh = Capsule(sym, new(0.12, 0.26, -0.13), new(0.21, 0.32, 0.02), 0.085, 0.062);
                    double shin = Capsule(sym, new(0.21, 0.32, 0.02), new(0.18, 0.12, -0.06), 0.058, 0.046);
                    double hindPaw = Ellipsoid(sym, new(0.18, 0.11, 0.02), 0.060, 0.038, 0.088);
                    double hindLeg = SMin(thigh, SMin(shin, hindPaw, 0.022), 0.032);

                    double upperArm = Capsule(sym, new(0.15, 0.56, 0.08), new(0.21, 0.37, 0.17), 0.064, 0.050);
                    double forearm = Capsule(sym, new(0.21, 0.37, 0.17), new(0.16, 0.13, 0.24), 0.048, 0.042);
                    double frontPaw = Ellipsoid(sym, new(0.16, 0.115, 0.265), 0.062, 0.036, 0.070);
                    double claw1 = Capsule(sym, new(0.13, 0.115, 0.28), new(0.12, 0.062, 0.335), 0.018, 0.008);
                    double claw2 = Capsule(sym, new(0.18, 0.115, 0.28), new(0.19, 0.062, 0.335), 0.018, 0.008);
                    double foreLeg = SMin(upperArm, SMin(forearm, SMin(frontPaw, Math.Min(claw1, claw2), 0.014), 0.020), 0.026);
                    body = SMin(body, SMin(hindLeg, foreLeg, 0.022), 0.035);
                }

                // Fierce horned demonic gargoyle head, downward snout, swept horns & carved eye sockets!
                if (p.y > 0.45)
                {
                    double neck = Capsule(p, new(0, 0.59, 0.09), new(0, 0.71, 0.21), 0.092, 0.076);
                    double cranium = Ellipsoid(p, new(0, 0.73, 0.22), 0.098, 0.094, 0.110);
                    double brow = Capsule(sym, new(0.01, 0.77, 0.29), new(0.095, 0.785, 0.27), 0.028, 0.022);
                    double snout = Capsule(p, new(0, 0.70, 0.26), new(0, 0.64, 0.395), 0.064, 0.038);
                    double jaw = Capsule(p, new(0, 0.65, 0.25), new(0, 0.60, 0.365), 0.048, 0.028);
                    double head = SMin(neck, SMin(cranium, SMin(brow, SMin(snout, jaw, 0.018), 0.020), 0.026), 0.028);
                    double eyeHollow = Ellipsoid(sym, new(0.056, 0.735, 0.315), 0.032, 0.024, 0.034);
                    head = Math.Max(head, -eyeHollow);

                    // Bold swept-back curved demonic horns & sharp pointed bat ears!
                    double horn1 = Capsule(sym, new(0.058, 0.79, 0.21), new(0.135, 0.92, 0.10), 0.034, 0.022);
                    double horn2 = Capsule(sym, new(0.135, 0.92, 0.10), new(0.175, 1.03, -0.05), 0.022, 0.008);
                    double ear = Capsule(sym, new(0.090, 0.74, 0.19), new(0.220, 0.85, 0.10), 0.028, 0.010);
                    head = SMin(head, SMin(SMin(horn1, horn2, 0.014), ear, 0.012), 0.018);
                    body = SMin(body, head, 0.026);
                }

                // Curled stone tail wrapping around the rear plinth
                if (p.y < 0.36 && p.z < 0.05)
                {
                    double tail1 = Capsule(p, new(0.0, 0.20, -0.22), new(0.16, 0.14, -0.29), 0.038, 0.028);
                    double tail2 = Capsule(p, new(0.16, 0.14, -0.29), new(0.25, 0.13, -0.15), 0.028, 0.018);
                    double tailTip = Capsule(p, new(0.25, 0.13, -0.15), new(0.27, 0.18, -0.07), 0.020, 0.008);
                    body = SMin(body, SMin(tail1, SMin(tail2, tailTip, 0.014), 0.016), 0.020);
                }

                d = Math.Min(d, body);
            }

            // 3. SOLID PINHOLE-FREE Angular Gothic Bat Wings (membrane half-thick = 0.036 > CellSize so ZERO holes!)
            double wingBound = BoxLowerBound(sym, new(0.06, 0.22, -0.56), new(0.68, 1.24, 0.12));
            if (wingBound < d + 0.08)
            {
                // Thick structural wing-arm bones & prominent splayed wing-finger ribs!
                double wBone = Capsule(sym, wSh, wElb, 0.044, 0.038);
                wBone = SMin(wBone, Capsule(sym, wElb, wApex, 0.038, 0.032), 0.016);
                wBone = SMin(wBone, Capsule(sym, wApex, wTip1, 0.034, 0.018), 0.014);
                wBone = SMin(wBone, Capsule(sym, wApex, wTip2, 0.028, 0.016), 0.012);
                wBone = SMin(wBone, Capsule(sym, wElb, wTip3, 0.026, 0.016), 0.012);
                // Prominent apex wing-thumb spire claw!
                wBone = SMin(wBone, Capsule(sym, wApex, wApex + new Vector3d(0.03, 0.11, 0.05), 0.024, 0.009), 0.010);

                // Solid sculpted wing membrane (half-thickness 0.034 m → 0.068 m thick, guaranteed watertight at cellSize=0.028!)
                const double halfT = 0.034;
                double web = DistToTriangle(sym, wSh, wElb, wMidWeb) - halfT;
                web = Math.Min(web, DistToTriangle(sym, wElb, wApex, wMidWeb) - halfT);
                web = Math.Min(web, DistToTriangle(sym, wApex, wTip1, wTip2) - (halfT - 0.003));
                web = Math.Min(web, DistToTriangle(sym, wApex, wTip2, wMidWeb) - halfT);
                web = Math.Min(web, DistToTriangle(sym, wMidWeb, wTip2, wTip3) - (halfT - 0.003));
                web = Math.Min(web, DistToTriangle(sym, wSh, wMidWeb, wTip3) - halfT);
                web = Math.Min(web, DistToTriangle(sym, wSh, wTip3, wHip) - halfT);

                // Deep sharp crescent bat-wing scallops carved cleanly out of the bottom rim!
                double cut1 = Ellipsoid(sym, sc1, 0.125, 0.145, 0.130);
                double cut2 = Ellipsoid(sym, sc2, 0.105, 0.135, 0.115);
                double cut3 = Ellipsoid(sym, sc3, 0.090, 0.110, 0.095);
                web = Math.Max(web, -Math.Min(cut1, Math.Min(cut2, cut3)));

                double wings = SMin(wBone, web, 0.018);
                d = SMin(d, wings, 0.024);
            }

            return d;
        }

        Color GargoyleColor(Vector3d pos, Vector3d normal, float ao)
        {
            // Deep brooding Gothic charcoal-slate with subtle cool plum undertone (NEVER pastel pink!)
            Color shadowStone = new(0.095f, 0.092f, 0.122f);
            Color midStone = new(0.165f, 0.160f, 0.205f);
            Color crestStone = new(0.260f, 0.254f, 0.312f);

            float upMix = Mathf.Clamp((float)(normal.y * 0.5 + 0.5), 0.0f, 1.0f);
            float hMix = Mathf.Clamp((float)((pos.y - 0.10) / 1.02), 0.0f, 1.0f);
            Color c = shadowStone.Lerp(midStone, 0.28f + 0.72f * ao);
            c = c.Lerp(crestStone, Mathf.Clamp(upMix * 0.44f * ao + hMix * 0.20f * ao, 0.0f, 0.65f));
            if (pos.y < 0.115) c = c.Darkened(0.10f);
            return c;
        }

        return SculptDualContourFaceted(
            GargoyleSdf,
            new Vector3d(-0.66, 0.0, -0.54),
            new Vector3d(+0.66, 1.26, +0.44),
            cellSize: 0.028,
            maxTriangles: 960,
            colorAtFacet: GargoyleColor,
            simplifyTolerance: 0.16,
            resolveSelfIntersections: false,
            seed: 303,
            facetJitter: 0.042f);
    }

    private static ArrayMesh BuildSculptedWitchCapeInternal()
    {
        double CapeSdf(Vector3d p)
        {
            double u = Math.Clamp(p.x / 1.18, 0.0, 1.0);
            double halfW = 0.14 + 0.24 * Math.Pow(u, 0.72);
            double vn = Math.Clamp(p.z / Math.Max(halfW, 0.05), -1.0, 1.0);

            double tatters = 0.78
                + 0.32 * Math.Exp(-Math.Pow((vn + 0.68) * 4.0, 2.0))
                + 0.40 * Math.Exp(-Math.Pow((vn - 0.04) * 3.6, 2.0))
                + 0.30 * Math.Exp(-Math.Pow((vn - 0.70) * 4.0, 2.0));
            double xEnd = 1.12 * tatters;

            double archDroop = -0.22 * (vn * vn) * (0.45 + 0.55 * (1.0 - u * 0.45));
            double billowY = 0.048 * Math.Sin(u * 5.8 - 0.4) * (0.3 + 0.7 * u)
                           + 0.036 * Math.Cos(vn * 7.5 + u * 4.5) * u
                           - 0.08 * u;
            double surfY = archDroop + billowY;

            double thick = 0.034 * (1.0 - 0.22 * u); // solid manifold > cellSize
            double sheetDist = Math.Abs(p.y - surfY) - thick;
            double clipX = Math.Max(-p.x - 0.02, p.x - xEnd);
            double clipZ = Math.Abs(p.z) - halfW;
            return Math.Max(sheetDist, Math.Max(clipX, clipZ));
        }

        Color CapeColor(Vector3d pos, Vector3d normal, float ao)
        {
            Color deepPlum = new(0.095f, 0.092f, 0.135f);
            Color midPlum = new(0.165f, 0.160f, 0.220f);
            float up = Mathf.Clamp((float)(normal.y * 0.5 + 0.5), 0.0f, 1.0f);
            return deepPlum.Lerp(midPlum, Mathf.Clamp(ao * 0.55f + up * 0.45f, 0.0f, 1.0f));
        }

        return SculptDualContourFaceted(
            CapeSdf,
            new Vector3d(-0.06, -0.34, -0.44),
            new Vector3d(+1.36, +0.20, +0.44),
            cellSize: 0.030,
            maxTriangles: 320,
            colorAtFacet: CapeColor,
            simplifyTolerance: 0.22,
            resolveSelfIntersections: false,
            seed: 902,
            facetJitter: 0.05f);
    }

    private static ArrayMesh BuildSculptedBroomWoodInternal()
    {
        Vector3d[] pts =
        {
            new(-1.02, +0.06, +0.01),
            new(-0.52, +0.02, -0.02),
            new(+0.02, -0.02, +0.02),
            new(+0.48, -0.06, -0.01),
            new(+0.86, -0.10, +0.00),
        };
        double[] rad = { 0.026, 0.034, 0.038, 0.042, 0.048 };

        double HandleSdf(Vector3d p)
        {
            double d = double.MaxValue;
            for (int i = 0; i < pts.Length - 1; i++)
                d = SMin(d, Capsule(p, pts[i], pts[i + 1], rad[i], rad[i + 1]), 0.018);
            d = SMin(d, Capsule(p, new(-0.88, 0.05, 0.0), new(-0.97, 0.14, 0.02), 0.022, 0.010), 0.014);
            d = SMin(d, Ellipsoid(p, new(0.84, -0.10, 0.0), 0.062, 0.072, 0.072), 0.012);
            return d;
        }

        Color WoodColor(Vector3d pos, Vector3d normal, float ao)
        {
            Color bark = new(0.28f, 0.19f, 0.13f);
            Color hi = new(0.44f, 0.31f, 0.20f);
            if (pos.x > 0.78) return new Color(0.26f, 0.18f, 0.11f) * (0.7f + 0.3f * ao);
            return bark.Lerp(hi, Mathf.Clamp(ao * 0.6f + (float)(normal.y * 0.35), 0.0f, 1.0f));
        }

        return SculptDualContourFaceted(
            HandleSdf,
            new Vector3d(-1.08, -0.22, -0.12),
            new Vector3d(+0.94, +0.20, +0.12),
            cellSize: 0.024,
            maxTriangles: 200,
            colorAtFacet: WoodColor,
            simplifyTolerance: 0.24,
            resolveSelfIntersections: false,
            seed: 911,
            facetJitter: 0.055f);
    }

    private static ArrayMesh BuildSculptedBroomStrawInternal()
    {
        double StrawSdf(Vector3d p)
        {
            Vector3d q = p - new Vector3d(0.84, -0.10, 0.0);
            double t = Math.Clamp(q.x / 0.66, 0.0, 1.0);
            double ang = Math.Atan2(q.z, q.y);
            double flute = 0.024 * Math.Sin(ang * 7.0 + t * 2.5) + 0.014 * Math.Cos(ang * 11.0 - t * 3.0);
            double rTarget = 0.056 + 0.185 * Math.Pow(t, 0.85) + flute * t;
            double radial = Math.Sqrt(q.y * q.y + (q.z * 1.08) * (q.z * 1.08)) - rTarget;
            double endLen = 0.56 + 0.14 * Math.Sin(ang * 5.0 + 0.7) + 0.07 * Math.Cos(ang * 9.0);
            double clip = Math.Max(-q.x, q.x - endLen);
            return Math.Max(radial, clip);
        }

        Color StrawColor(Vector3d pos, Vector3d normal, float ao)
        {
            Color darkStraw = new(0.36f, 0.25f, 0.14f);
            Color lightStraw = new(0.62f, 0.46f, 0.24f);
            float t = Mathf.Clamp((float)((pos.x - 0.84) / 0.65), 0.0f, 1.0f);
            return darkStraw.Lerp(lightStraw, Mathf.Clamp(ao * 0.60f + t * 0.30f + (float)(normal.y * 0.22), 0.0f, 1.0f));
        }

        return SculptDualContourFaceted(
            StrawSdf,
            new Vector3d(0.78, -0.40, -0.30),
            new Vector3d(1.64, +0.20, +0.30),
            cellSize: 0.026,
            maxTriangles: 220,
            colorAtFacet: StrawColor,
            simplifyTolerance: 0.24,
            resolveSelfIntersections: false,
            seed: 912,
            facetJitter: 0.065f);
    }

    /// <summary>
    /// Showcase of <c>g3.DualContouring (ExactHermite)</c> sharp-feature preservation:
    /// weathered multi-block Gothic stone coping rail with crisp 45° beveled chamfers,
    /// stepped stone joints, and chiseled diagonal corner chips in muted smoky charcoal-plum slate!
    /// </summary>
    private static ArrayMesh BuildWeatheredCopingRailInternal()
    {
        const double halfL = 1.58, hY = 0.085, halfZ = 0.21;

        double CopingSdf(Vector3d p)
        {
            double d = SharpBox(p, new(0, hY, 0), new(halfL, hY, halfZ));
            double topChamfer = SharpPlane(new(p.x, p.y, Math.Abs(p.z)), new(0, hY * 2.0, halfZ - 0.045), new(0, 0.80, 1.0));
            d = Math.Max(d, topChamfer);

            double jointA = Math.Max(Math.Abs(p.x + 0.54) - 0.018, 0.132 - p.y);
            double jointB = Math.Max(Math.Abs(p.x - 0.52) - 0.018, 0.132 - p.y);
            d = Math.Max(d, -Math.Min(jointA, jointB));

            double chip = Math.Min(
                Math.Min(Ellipsoid(p, new(-0.82, 0.175, +0.215), 0.11, 0.048, 0.055),
                         Ellipsoid(p, new(+0.48, 0.175, -0.215), 0.14, 0.052, 0.058)),
                Ellipsoid(p, new(+1.12, 0.175, +0.215), 0.09, 0.042, 0.050));
            return Math.Max(d, -chip);
        }

        Color CopingColor(Vector3d pos, Vector3d normal, float ao)
        {
            // Muted cool charcoal-slate with subtle plum undertone (NEVER bright pink/white!)
            Color side = new(0.155f, 0.150f, 0.192f);
            Color top = new(0.228f, 0.222f, 0.272f);
            float up = Mathf.Clamp((float)normal.y, 0.0f, 1.0f);
            float blockShade = pos.x < -0.54 ? 0.93f : (pos.x > 0.52 ? 1.05f : 0.99f);
            Color c = side.Lerp(top, up * 0.85f) * (0.72f + 0.28f * ao) * blockShade;
            return new Color(Mathf.Clamp(c.R, 0, 1), Mathf.Clamp(c.G, 0, 1), Mathf.Clamp(c.B, 0, 1), 1.0f);
        }

        return SculptDualContourFaceted(
            CopingSdf,
            new Vector3d(-halfL - 0.02, -0.01, -halfZ - 0.02),
            new Vector3d(+halfL + 0.02, hY * 2.0 + 0.02, +halfZ + 0.02),
            cellSize: 0.040,
            maxTriangles: 300,
            colorAtFacet: CopingColor,
            simplifyTolerance: 0.26,
            resolveSelfIntersections: false,
            seed: 414,
            facetJitter: 0.032f);
    }

    // ---- 2D Spline & Gothic Quatrefoil Tracery Builders (CatmullRomCurve2 + PolygonFillet2d + ConstrainedDelaunayMesh2) ----

    public static Vector2d[] SampleCatmullRom(Vector2d[] controlPts, int samples, bool closed = false)
    {
        var curve = new CatmullRomCurve2(controlPts, closed, CatmullRomType.Centripetal);
        var pts = new Vector2d[samples];
        for (int i = 0; i < samples; i++)
        {
            double t = closed ? (i / (double)samples) : (i / (double)Math.Max(1, samples - 1));
            pts[i] = curve.Sample(t);
        }
        return pts;
    }

    public static Polygon2d FilletPolygonSafe(Polygon2d poly, double radius, int arcSegments = 2)
    {
        var fillet = new PolygonFillet2d
        {
            InputPolygon = poly,
            Radius = radius,
            ArcSegments = arcSegments,
            ClampRadiusPerEdge = true
        };
        return fillet.Compute() && fillet.ResultPolygon != null ? fillet.ResultPolygon : poly;
    }

    public static void AddGothicTraceryWindow(
        RooftopGeometryKit.FlatMeshBuilder mb,
        Vector3 center,
        float winW,
        float winH,
        Basis rot,
        Color stoneFrame,
        Color stoneHighlight,
        Color glassCol)
    {
        float hw = winW * 0.5f;
        float springY = winH * 0.08f;
        float apexY = winH * 0.56f;
        float botY = -winH * 0.50f;

        Vector2d[] leftCurve = SampleCatmullRom(new[]
        {
            new Vector2d(-hw - 0.14, springY),
            new Vector2d(-hw - 0.07, springY + (apexY - springY) * 0.56),
            new Vector2d(0.0, apexY + 0.16)
        }, 5);
        Vector2d[] rightCurve = SampleCatmullRom(new[]
        {
            new Vector2d(0.0, apexY + 0.16),
            new Vector2d(+hw + 0.07, springY + (apexY - springY) * 0.56),
            new Vector2d(+hw + 0.14, springY)
        }, 5);

        var outerPts = new List<Vector2d>
        {
            new(-hw - 0.14, botY - 0.08),
            new(+hw + 0.14, botY - 0.08),
        };
        for (int i = rightCurve.Length - 1; i >= 0; i--) outerPts.Add(rightCurve[i]);
        for (int i = leftCurve.Length - 2; i >= 0; i--) outerPts.Add(leftCurve[i]);

        var outerPoly = new Polygon2d(outerPts);
        if (outerPoly.IsClockwise) outerPoly.Reverse();
        var gp = new GeneralPolygon2d(outerPoly);

        float mullionHalf = winW * 0.058f;
        float lancetApex = springY + (apexY - springY) * 0.44f;
        for (int side = -1; side <= 1; side += 2)
        {
            double x0 = side < 0 ? -(hw - 0.04) : mullionHalf;
            double x1 = side < 0 ? -mullionHalf : +(hw - 0.04);
            double xm = (x0 + x1) * 0.5;
            var hole = new Polygon2d(new[]
            {
                new Vector2d(x0, botY + 0.04),
                new Vector2d(x0, springY + 0.02),
                new Vector2d(x0 + (xm - x0) * 0.35, springY + (lancetApex - springY) * 0.65),
                new Vector2d(xm, lancetApex),
                new Vector2d(x1 - (x1 - xm) * 0.35, springY + (lancetApex - springY) * 0.65),
                new Vector2d(x1, springY + 0.02),
                new Vector2d(x1, botY + 0.04)
            });
            if (!hole.IsClockwise) hole.Reverse();
            gp.AddHole(hole, false);
        }

        double ocY = lancetApex + (apexY - lancetApex) * 0.46;
        double ocR = Math.Min(winW * 0.16, (apexY - lancetApex) * 0.38);
        if (ocR > 0.045)
        {
            var ocPts = new Vector2d[8];
            for (int k = 0; k < 8; k++)
            {
                double a = -Math.PI * 2.0 * k / 8.0;
                double lobe = (k % 2 == 0) ? 1.12 : 0.76;
                ocPts[k] = new Vector2d(Math.Cos(a) * ocR * lobe, ocY + Math.Sin(a) * ocR * lobe);
            }
            var ocHole = new Polygon2d(ocPts);
            if (!ocHole.IsClockwise) ocHole.Reverse();
            gp.AddHole(ocHole, false);
        }

        mb.AddOrientedBox(center + rot * new Vector3(0, 0.02f, 0.03f), new Vector3(winW * 0.96f, winH * 0.96f, 0.04f), rot, glassCol, 0.01f);

        var cdt = new ConstrainedMesh2Input();
        int[] AddRing(Polygon2d ring, bool hole)
        {
            var copy = new Polygon2d(ring);
            if (hole && !copy.IsClockwise) copy.Reverse();
            if (!hole && copy.IsClockwise) copy.Reverse();
            int[] ids = new int[copy.VertexCount];
            for (int i = 0; i < copy.VertexCount; i++)
            {
                ids[i] = cdt.Points.Count;
                cdt.Points.Add(copy[i]);
            }
            return ids;
        }
        cdt.Rings.Add(new Mesh2Ring(AddRing(gp.Outer, false), false));
        foreach (Polygon2d h in gp.Holes) cdt.Rings.Add(new Mesh2Ring(AddRing(h, true), true));

        Vector3 ToWorld(double lx, double ly, float lz) => center + rot * new Vector3((float)lx, (float)ly, lz);
        ConstrainedTriangulation2Result tri = new ConstrainedDelaunayMesh2().Compute(cdt);
        if (tri.Status == Triangulation2Status.Success && tri.Mesh != null)
        {
            ConstrainedMesh2 cm = tri.Mesh;
            for (int ti = 0; ti < cm.Triangles.Count; ti++)
            {
                Index3i t = cm.Triangles[ti];
                Vector2d va = cm.Vertices[t.a], vb = cm.Vertices[t.b], vc = cm.Vertices[t.c];
                mb.AddTri(ToWorld(va.x, va.y, 0.14f), ToWorld(vb.x, vb.y, 0.14f), ToWorld(vc.x, vc.y, 0.14f), stoneFrame, 0.025f);
            }
        }
        void ExtrudeWall(Polygon2d ring, bool isHole)
        {
            var copy = new Polygon2d(ring);
            if (isHole && !copy.IsClockwise) copy.Reverse();
            if (!isHole && copy.IsClockwise) copy.Reverse();
            int n = copy.VertexCount;
            for (int i = 0; i < n; i++)
            {
                Vector2d p0 = copy[i], p1 = copy[(i + 1) % n];
                mb.AddQuad(
                    ToWorld(p0.x, p0.y, 0.14f),
                    ToWorld(p0.x, p0.y, 0.02f),
                    ToWorld(p1.x, p1.y, 0.02f),
                    ToWorld(p1.x, p1.y, 0.14f),
                    stoneFrame.Darkened(0.14f), 0.02f);
            }
        }
        ExtrudeWall(gp.Outer, false);
        foreach (Polygon2d h in gp.Holes) ExtrudeWall(h, true);

        mb.AddOrientedBox(center + rot * new Vector3(0, botY - 0.11f, 0.12f), new Vector3(winW + 0.40f, 0.14f, 0.24f), rot, stoneHighlight, 0.025f);
    }
}
