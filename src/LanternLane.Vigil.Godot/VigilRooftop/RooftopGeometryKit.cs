using System;
using System.Collections.Generic;
using Godot;
using g3;

namespace LanternLane.Vigil.Godot.VigilRooftop;

/// <summary>
/// Clean flat-faceted stylized 3D mesh builder &amp; Gothic architectural kit for <see cref="VigilRooftopScene"/>,
/// powered by <c>geometry3Sharp</c> (<see cref="ConstrainedDelaunayMesh2"/> Gothic tracery &amp; lancet arches,
/// <see cref="CatmullRomCurve2"/> wrought-iron conservatory ribs, and <see cref="RooftopSculptKit"/>
/// <c>DualContouring (ExactHermite)</c> low-poly faceted hero sculptures).
/// </summary>
public static class RooftopGeometryKit
{
    public sealed class FlatMeshBuilder
    {
        private readonly List<Vector3> verts = new();
        private readonly List<Vector3> norms = new();
        private readonly List<Color> cols = new();
        private readonly List<Vector2> uvs = new();
        private int seed;

        public FlatMeshBuilder(int seed = 17) => this.seed = seed;

        private Color Jitter(Color c, float amount = 0.042f)
        {
            seed = unchecked(seed * 1664525 + 1013904223);
            float t = ((seed >> 8) & 0xFFFF) / 65535.0f * 2.0f - 1.0f;
            float k = 1.0f + t * amount;
            return new Color(Mathf.Clamp(c.R * k, 0, 1), Mathf.Clamp(c.G * k, 0, 1), Mathf.Clamp(c.B * k, 0, 1), c.A);
        }

        public void AddTri(Vector3 a, Vector3 b, Vector3 c, Color col, float jitter = 0.032f)
        {
            Vector3 n = (c - a).Cross(b - a);
            float len = n.Length();
            if (len < 1e-6f) return;
            n /= len;
            Color fc = jitter > 0.0001f ? Jitter(col, jitter) : col;
            verts.Add(a); verts.Add(b); verts.Add(c);
            norms.Add(n); norms.Add(n); norms.Add(n);
            cols.Add(fc); cols.Add(fc); cols.Add(fc);
            uvs.Add(new Vector2(a.X, a.Y));
            uvs.Add(new Vector2(b.X, b.Y));
            uvs.Add(new Vector2(c.X, c.Y));
        }

        public void AddQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color col, float jitter = 0.032f)
        {
            Color fc = jitter > 0.0001f ? Jitter(col, jitter) : col;
            AddTri(a, b, c, fc, 0.0f);
            AddTri(a, c, d, fc, 0.0f);
        }

        public void AddBox(Vector3 center, Vector3 size, Color col, float jitter = 0.032f)
        {
            Vector3 h = size * 0.5f;
            Vector3 p000 = center + new Vector3(-h.X, -h.Y, -h.Z);
            Vector3 p100 = center + new Vector3(+h.X, -h.Y, -h.Z);
            Vector3 p110 = center + new Vector3(+h.X, +h.Y, -h.Z);
            Vector3 p010 = center + new Vector3(-h.X, +h.Y, -h.Z);
            Vector3 p001 = center + new Vector3(-h.X, -h.Y, +h.Z);
            Vector3 p101 = center + new Vector3(+h.X, -h.Y, +h.Z);
            Vector3 p111 = center + new Vector3(+h.X, +h.Y, +h.Z);
            Vector3 p011 = center + new Vector3(-h.X, +h.Y, +h.Z);

            AddQuad(p001, p101, p111, p011, col, jitter);
            AddQuad(p100, p000, p010, p110, col, jitter);
            AddQuad(p101, p100, p110, p111, col, jitter);
            AddQuad(p000, p001, p011, p010, col, jitter);
            AddQuad(p011, p111, p110, p010, col.Lightened(0.08f), jitter);
            AddQuad(p000, p100, p101, p001, col.Darkened(0.16f), jitter);
        }

        public void AddOrientedBox(Vector3 center, Vector3 size, Basis rot, Color col, float jitter = 0.032f)
        {
            Vector3 h = size * 0.5f;
            Vector3 P(float x, float y, float z) => center + rot * new Vector3(x * h.X, y * h.Y, z * h.Z);
            Vector3 p000 = P(-1, -1, -1), p100 = P(1, -1, -1), p110 = P(1, 1, -1), p010 = P(-1, 1, -1);
            Vector3 p001 = P(-1, -1, 1), p101 = P(1, -1, 1), p111 = P(1, 1, 1), p011 = P(-1, 1, 1);

            AddQuad(p001, p101, p111, p011, col, jitter);
            AddQuad(p100, p000, p010, p110, col, jitter);
            AddQuad(p101, p100, p110, p111, col, jitter);
            AddQuad(p000, p001, p011, p010, col, jitter);
            AddQuad(p011, p111, p110, p010, col.Lightened(0.06f), jitter);
            AddQuad(p000, p100, p101, p001, col.Darkened(0.14f), jitter);
        }

        public void AddTube(Vector3 a, Vector3 b, float ra, float rb, Color col, int sides = 6, bool capA = true, bool capB = true, float jitter = 0.035f)
        {
            Vector3 axis = b - a;
            float len = axis.Length();
            if (len < 1e-5f) return;
            Vector3 fwd = axis / len;
            Vector3 refUp = MathF.Abs(fwd.Y) < 0.92f ? Vector3.Up : Vector3.Right;
            Vector3 u = fwd.Cross(refUp).Normalized();
            Vector3 v = u.Cross(fwd).Normalized();

            var ringA = new Vector3[sides];
            var ringB = new Vector3[sides];
            for (int i = 0; i < sides; i++)
            {
                float ang = MathF.Tau * i / sides + MathF.PI / sides;
                Vector3 dir = u * MathF.Cos(ang) + v * MathF.Sin(ang);
                ringA[i] = a + dir * ra;
                ringB[i] = b + dir * rb;
            }
            for (int i = 0; i < sides; i++)
            {
                int next = (i + 1) % sides;
                AddQuad(ringA[i], ringA[next], ringB[next], ringB[i], col, jitter);
                if (capA && ra > 1e-4f) AddTri(a, ringA[next], ringA[i], col.Darkened(0.10f), jitter * 0.5f);
                if (capB && rb > 1e-4f) AddTri(b, ringB[i], ringB[next], col.Lightened(0.08f), jitter * 0.5f);
            }
        }

        public void AddChamferBlock(Vector3 center, Vector3 size, float bevel, Color col, float jitter = 0.028f)
        {
            float bx = MathF.Min(bevel, size.X * 0.25f);
            float by = MathF.Min(bevel, size.Y * 0.25f);
            float bz = MathF.Min(bevel, size.Z * 0.25f);
            AddBox(center, new Vector3(size.X, size.Y - 2 * by, size.Z), col, jitter);
            AddFrustumRect(center + new Vector3(0, size.Y * 0.5f - by, 0), new Vector2(size.X, size.Z),
                center + new Vector3(0, size.Y * 0.5f, 0), new Vector2(size.X - 2 * bx, size.Z - 2 * bz), col.Lightened(0.09f), jitter);
            AddFrustumRect(center + new Vector3(0, -size.Y * 0.5f, 0), new Vector2(size.X - 2 * bx, size.Z - 2 * bz),
                center + new Vector3(0, -size.Y * 0.5f + by, 0), new Vector2(size.X, size.Z), col.Darkened(0.10f), jitter);
        }

        public void AddFrustumRect(Vector3 botCenter, Vector2 botSize, Vector3 topCenter, Vector2 topSize, Color col, float jitter = 0.030f)
        {
            Vector2 bh = botSize * 0.5f, th = topSize * 0.5f;
            Vector3 b0 = botCenter + new Vector3(-bh.X, 0, +bh.Y);
            Vector3 b1 = botCenter + new Vector3(+bh.X, 0, +bh.Y);
            Vector3 b2 = botCenter + new Vector3(+bh.X, 0, -bh.Y);
            Vector3 b3 = botCenter + new Vector3(-bh.X, 0, -bh.Y);
            Vector3 t0 = topCenter + new Vector3(-th.X, 0, +th.Y);
            Vector3 t1 = topCenter + new Vector3(+th.X, 0, +th.Y);
            Vector3 t2 = topCenter + new Vector3(+th.X, 0, -th.Y);
            Vector3 t3 = topCenter + new Vector3(-th.X, 0, -th.Y);

            AddQuad(b0, b1, t1, t0, col, jitter);
            AddQuad(b1, b2, t2, t1, col, jitter);
            AddQuad(b2, b3, t3, t2, col, jitter);
            AddQuad(b3, b0, t0, t3, col, jitter);
            AddQuad(t0, t1, t2, t3, col.Lightened(0.08f), jitter);
            AddQuad(b3, b2, b1, b0, col.Darkened(0.14f), jitter);
        }

        public void AddExtrudedPolygonZ(GeneralPolygon2d poly, float zMin, float zMax, Color frontCol, Color soffitCol)
        {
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

            cdt.Rings.Add(new Mesh2Ring(AddRing(poly.Outer, false), false));
            foreach (Polygon2d h in poly.Holes)
                cdt.Rings.Add(new Mesh2Ring(AddRing(h, true), true));

            ConstrainedTriangulation2Result tri = new ConstrainedDelaunayMesh2().Compute(cdt);
            if (tri.Status == Triangulation2Status.Success && tri.Mesh != null)
            {
                ConstrainedMesh2 cm = tri.Mesh;
                for (int ti = 0; ti < cm.Triangles.Count; ti++)
                {
                    Index3i t = cm.Triangles[ti];
                    Vector2d va = cm.Vertices[t.a], vb = cm.Vertices[t.b], vc = cm.Vertices[t.c];
                    AddTri(new Vector3((float)va.x, (float)va.y, zMax), new Vector3((float)vb.x, (float)vb.y, zMax), new Vector3((float)vc.x, (float)vc.y, zMax), frontCol, 0.02f);
                    AddTri(new Vector3((float)va.x, (float)va.y, zMin), new Vector3((float)vc.x, (float)vc.y, zMin), new Vector3((float)vb.x, (float)vb.y, zMin), frontCol.Darkened(0.06f), 0.02f);
                }
            }

            void ExtrudeLoop(Polygon2d ring, bool isHole)
            {
                var copy = new Polygon2d(ring);
                if (isHole && !copy.IsClockwise) copy.Reverse();
                if (!isHole && copy.IsClockwise) copy.Reverse();
                int n = copy.VertexCount;
                for (int i = 0; i < n; i++)
                {
                    Vector2d p0 = copy[i], p1 = copy[(i + 1) % n];
                    Vector3 a = new((float)p0.x, (float)p0.y, zMax);
                    Vector3 b = new((float)p1.x, (float)p1.y, zMax);
                    Vector3 c = new((float)p1.x, (float)p1.y, zMin);
                    Vector3 d = new((float)p0.x, (float)p0.y, zMin);
                    AddQuad(a, d, c, b, soffitCol, 0.025f);
                }
            }
            ExtrudeLoop(poly.Outer, false);
            foreach (Polygon2d h in poly.Holes)
                ExtrudeLoop(h, true);
        }

        public ArrayMesh ToArrayMesh()
        {
            var mesh = new ArrayMesh();
            if (verts.Count == 0) return mesh;
            var arrays = new global::Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = verts.ToArray();
            arrays[(int)Mesh.ArrayType.Normal] = norms.ToArray();
            arrays[(int)Mesh.ArrayType.Color] = cols.ToArray();
            arrays[(int)Mesh.ArrayType.TexUV] = uvs.ToArray();
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            return mesh;
        }
    }

    // Authentic Desaturated Smoky Charcoal-Plum Slate Palette (matches concept_rooftop_witch.jpg — zero neon indigo/pink!)
    public static readonly Color PlumStoneDark = new(0.115f, 0.110f, 0.148f);
    public static readonly Color PlumStoneMid = new(0.168f, 0.162f, 0.208f);
    public static readonly Color PlumStoneLight = new(0.228f, 0.220f, 0.275f);
    public static readonly Color PlumRoofSlate = new(0.105f, 0.102f, 0.138f);
    public static readonly Color PlumTimber = new(0.095f, 0.086f, 0.115f);
    public static readonly Color WroughtIron = new(0.082f, 0.080f, 0.104f);
    public static readonly Color AntiqueBrass = new(0.46f, 0.34f, 0.18f);
    public static readonly Color AntiqueBrassDark = new(0.26f, 0.19f, 0.105f);
    public static readonly Color DarkWindowGlass = new(0.095f, 0.112f, 0.138f);

    /// <summary>
    /// Builds one ornate Gothic lancet-arch stone balustrade bay with TWO-STEP recessed arch moldings
    /// (outer chamfered face frame + recessed inner lancet cutout via <c>g3.ConstrainedDelaunayMesh2</c> +
    /// <c>g3.CatmullRomCurve2</c>). Intact bays leave their top ready for the <c>g3.DualContouring (ExactHermite)</c>
    /// chiseled weathered coping stone rail!
    /// </summary>
    public static ArrayMesh BuildBalustradeBayMesh(float span = 3.15f, float height = 0.96f, float thickness = 0.28f,
        bool brokenRight = false, bool includeFlatCoping = false, int seed = 101)
    {
        var mb = new FlatMeshBuilder(seed);
        float halfSpan = span * 0.5f;

        Polygon2d MakeLancetHole(double cx, double hw, double bot, double springY, double apexY)
        {
            Vector2d[] leftA = RooftopSculptKit.SampleCatmullRom(new[]
            {
                new Vector2d(cx - hw, springY),
                new Vector2d(cx - hw * 0.64, springY + (apexY - springY) * 0.56),
                new Vector2d(cx, apexY)
            }, 4);
            Vector2d[] rightA = RooftopSculptKit.SampleCatmullRom(new[]
            {
                new Vector2d(cx, apexY),
                new Vector2d(cx + hw * 0.64, springY + (apexY - springY) * 0.56),
                new Vector2d(cx + hw, springY)
            }, 4);
            var pts = new List<Vector2d> { new(cx - hw, bot) };
            pts.AddRange(leftA);
            for (int i = 1; i < rightA.Length; i++) pts.Add(rightA[i]);
            pts.Add(new(cx + hw, bot));
            var hole = new Polygon2d(pts);
            if (!hole.IsClockwise) hole.Reverse();
            return hole;
        }

        const int archCount = 4;
        float margin = 0.22f;
        float innerW = span - margin * 2.0f;
        float slotW = innerW / archCount;

        if (!brokenRight)
        {
            var outer = new Polygon2d(new[]
            {
                new Vector2d(-halfSpan, 0.0),
                new Vector2d(+halfSpan, 0.0),
                new Vector2d(+halfSpan, height),
                new Vector2d(-halfSpan, height)
            });

            // Stepped inner recessed tracery core (narrower openings = crisp Gothic double molding reveal!)
            var innerGp = new GeneralPolygon2d(outer);
            var outerFaceGp = new GeneralPolygon2d(outer);
            for (int i = 0; i < archCount; i++)
            {
                double cx = -halfSpan + margin + slotW * (i + 0.5);
                innerGp.AddHole(MakeLancetHole(cx, slotW * 0.34, 0.16, height * 0.50, height * 0.83), false);
                outerFaceGp.AddHole(MakeLancetHole(cx, slotW * 0.40, 0.13, height * 0.51, height * 0.88), false);
            }

            // Inner recessed core + outer proud molded faces on BOTH sides (+Z and -Z)
            mb.AddExtrudedPolygonZ(innerGp, -thickness * 0.34f, +thickness * 0.34f, PlumStoneDark.Lightened(0.05f), PlumStoneDark);
            mb.AddExtrudedPolygonZ(outerFaceGp, +thickness * 0.34f, +thickness * 0.52f, PlumStoneMid, PlumStoneDark);
            mb.AddExtrudedPolygonZ(outerFaceGp, -thickness * 0.52f, -thickness * 0.34f, PlumStoneMid, PlumStoneDark);

            // Base plinth molding
            mb.AddChamferBlock(new Vector3(0, 0.09f, 0), new Vector3(span + 0.04f, 0.18f, thickness + 0.12f), 0.032f, PlumStoneDark);
            if (includeFlatCoping)
                mb.AddChamferBlock(new Vector3(0, height + 0.08f, 0), new Vector3(span + 0.06f, 0.16f, thickness + 0.14f), 0.035f, PlumStoneLight);
        }
        else
        {
            float intactW = span * 0.62f;
            var bOuter = new Polygon2d(new[]
            {
                new Vector2d(-halfSpan, 0.0),
                new Vector2d(-halfSpan + intactW, 0.0),
                new Vector2d(-halfSpan + intactW + 0.24, 0.28),
                new Vector2d(-halfSpan + intactW - 0.10, 0.58),
                new Vector2d(-halfSpan + intactW - 0.28, height),
                new Vector2d(-halfSpan, height)
            });
            var bgp = new GeneralPolygon2d(bOuter);
            var bgpFace = new GeneralPolygon2d(bOuter);
            for (int i = 0; i < 2; i++)
            {
                double cx = -halfSpan + margin + slotW * (i + 0.5);
                bgp.AddHole(MakeLancetHole(cx, slotW * 0.34, 0.16, height * 0.50, height * 0.83), false);
                bgpFace.AddHole(MakeLancetHole(cx, slotW * 0.40, 0.13, height * 0.51, height * 0.88), false);
            }
            mb.AddExtrudedPolygonZ(bgp, -thickness * 0.34f, +thickness * 0.34f, PlumStoneDark.Lightened(0.05f), PlumStoneDark);
            mb.AddExtrudedPolygonZ(bgpFace, +thickness * 0.34f, +thickness * 0.52f, PlumStoneMid, PlumStoneDark);
            mb.AddExtrudedPolygonZ(bgpFace, -thickness * 0.52f, -thickness * 0.34f, PlumStoneMid, PlumStoneDark);
            mb.AddChamferBlock(new Vector3(-span * 0.19f, 0.09f, 0), new Vector3(intactW + 0.18f, 0.18f, thickness + 0.12f), 0.032f, PlumStoneDark);
            mb.AddChamferBlock(new Vector3(-halfSpan + intactW * 0.42f, height + 0.08f, 0), new Vector3(intactW * 0.84f, 0.16f, thickness + 0.14f), 0.035f, PlumStoneLight);
            // Crumbled faceted rubble blocks scattered cleanly beside the broken arch!
            mb.AddChamferBlock(new Vector3(-halfSpan + intactW + 0.24f, 0.11f, 0.04f), new Vector3(0.26f, 0.19f, 0.24f), 0.045f, PlumStoneMid);
            mb.AddChamferBlock(new Vector3(-halfSpan + intactW + 0.54f, 0.07f, -0.06f), new Vector3(0.20f, 0.13f, 0.18f), 0.035f, PlumStoneDark);
            mb.AddChamferBlock(new Vector3(-halfSpan + intactW + 0.36f, 0.06f, 0.22f), new Vector3(0.15f, 0.10f, 0.15f), 0.030f, PlumStoneLight);
        }

        return mb.ToArrayMesh();
    }

    /// <summary>Chunky chamfered Gothic stone parapet pier with carved recessed side panels &amp; stepped pyramidal cap.</summary>
    public static ArrayMesh BuildBalustradePierMesh(float width = 0.60f, float height = 1.12f, int seed = 202)
    {
        var mb = new FlatMeshBuilder(seed);
        mb.AddChamferBlock(new Vector3(0, 0.12f, 0), new Vector3(width + 0.10f, 0.24f, width + 0.10f), 0.035f, PlumStoneDark);
        mb.AddChamferBlock(new Vector3(0, height * 0.5f, 0), new Vector3(width, height - 0.18f, width), 0.045f, PlumStoneMid);
        // Subtle proud corner stone ribs giving architectural shadow definition!
        float off = width * 0.44f;
        foreach (float sx in new[] { -off, +off })
            foreach (float sz in new[] { -off, +off })
                mb.AddBox(new Vector3(sx, height * 0.50f, sz), new Vector3(0.10f, height - 0.26f, 0.10f), PlumStoneLight.Darkened(0.08f), 0.025f);
        mb.AddChamferBlock(new Vector3(0, height + 0.05f, 0), new Vector3(width + 0.16f, 0.16f, width + 0.16f), 0.035f, PlumStoneLight);
        mb.AddFrustumRect(new Vector3(0, height + 0.13f, 0), new Vector2(width + 0.02f, width + 0.02f),
            new Vector3(0, height + 0.21f, 0), new Vector2(width * 0.72f, width * 0.72f), PlumStoneLight);
        return mb.ToArrayMesh();
    }

    /// <summary>Tall carved Gothic stone entrance pinnacle spire (flanks the front of the wrought-iron canopy like concept_rooftop_witch.jpg!).</summary>
    public static ArrayMesh BuildGothicPinnacleMesh(float baseW = 0.48f, float spireH = 1.85f, int seed = 250)
    {
        var mb = new FlatMeshBuilder(seed);
        mb.AddChamferBlock(new Vector3(0, 0.22f, 0), new Vector3(baseW, 0.44f, baseW), 0.035f, PlumStoneMid);
        mb.AddChamferBlock(new Vector3(0, 0.48f, 0), new Vector3(baseW + 0.10f, 0.12f, baseW + 0.10f), 0.025f, PlumStoneLight);
        // Slender faceted octagonal/square Gothic pinnacle spire with miniature gable crockets!
        mb.AddTube(new Vector3(0, 0.52f, 0), new Vector3(0, spireH, 0), baseW * 0.52f, 0.035f, PlumStoneMid, 4);
        mb.AddTube(new Vector3(0, spireH - 0.05f, 0), new Vector3(0, spireH + 0.34f, 0), 0.032f, 0.008f, WroughtIron, 4);
        // 4 small corner crocket pinnacles around the base of the spire
        float c = baseW * 0.40f;
        foreach (float sx in new[] { -c, +c })
            foreach (float sz in new[] { -c, +c })
                mb.AddTube(new Vector3(sx, 0.50f, sz), new Vector3(sx, 0.94f, sz), 0.065f, 0.012f, PlumStoneLight, 4);
        return mb.ToArrayMesh();
    }

    /// <summary>Delegates directly to our <c>g3.DualContouring (ExactHermite)</c> sculpted low-poly faceted Gothic stone gargoyle!</summary>
    public static ArrayMesh BuildGargoyleMesh(int seed = 303) => RooftopSculptKit.GetSculptedGargoyleMesh();

    /// <summary>
    /// Refined curved wrought-iron conservatory arch canopy powered by <c>g3.CatmullRomCurve2</c>:
    /// double-ribbed curved roof arches, delicate Gothic pointed-arch side tracery panels (zero clunky X-bars!),
    /// organically curled broken entrance ribs, and ornate spiked ridge cresting!
    /// </summary>
    public static ArrayMesh BuildConservatoryCanopyMesh(float length = 10.6f, float halfWidth = 2.38f, float wallH = 2.02f, float crownH = 3.58f, int seed = 404)
    {
        var mb = new FlatMeshBuilder(seed);
        const int bays = 6;
        float step = length / bays;
        const int arcSamples = 11;

        // Smooth centripetal Catmull-Rom arch profile in (Z, Y)!
        Vector2d[] archCurve = RooftopSculptKit.SampleCatmullRom(new[]
        {
            new Vector2d(-halfWidth, wallH),
            new Vector2d(-halfWidth * 0.88, wallH + (crownH - wallH) * 0.52),
            new Vector2d(-halfWidth * 0.45, wallH + (crownH - wallH) * 0.90),
            new Vector2d(0.0, crownH),
            new Vector2d(+halfWidth * 0.45, wallH + (crownH - wallH) * 0.90),
            new Vector2d(+halfWidth * 0.88, wallH + (crownH - wallH) * 0.52),
            new Vector2d(+halfWidth, wallH)
        }, arcSamples);

        Vector3 ArchAt(float x, int k) => new(x, (float)archCurve[k].y, (float)archCurve[k].x);

        // Smooth pointed Gothic side-arch template for each side bay (sampled via CatmullRomCurve2!)
        Vector2d[] sideArchLeft = RooftopSculptKit.SampleCatmullRom(new[]
        {
            new Vector2d(0.08, 1.05),
            new Vector2d(0.14, wallH * 0.78),
            new Vector2d(0.50, wallH - 0.06)
        }, 5);
        Vector2d[] sideArchRight = RooftopSculptKit.SampleCatmullRom(new[]
        {
            new Vector2d(0.50, wallH - 0.06),
            new Vector2d(0.86, wallH * 0.78),
            new Vector2d(0.92, 1.05)
        }, 5);

        for (int i = 0; i <= bays; i++)
        {
            float x = i * step;
            bool broken0 = (i == 0);
            bool broken1 = (i == 1);

            // Slender Gothic iron wall columns on far & near parapet edges
            mb.AddTube(new Vector3(x, 0.88f, -halfWidth), new Vector3(x, wallH, -halfWidth), 0.044f, 0.040f, WroughtIron, 6);
            mb.AddTube(new Vector3(x, 0.82f, +halfWidth), new Vector3(x, wallH, +halfWidth), 0.044f, 0.040f, WroughtIron, 6);

            // Main curved conservatory ribs (with storm-snapped curled ends on the broken front entrance!)
            for (int k = 0; k < arcSamples - 1; k++)
            {
                if (broken0 && k >= 2 && k <= 6) continue;
                if (broken1 && k >= 3 && k <= 4) continue;
                Vector3 p0 = ArchAt(x, k);
                Vector3 p1 = ArchAt(x, k + 1);
                mb.AddTube(p0, p1, 0.040f, 0.040f, WroughtIron, 5);
                // Delicate inner parallel wrought-iron flange rib for crisp architectural depth!
                if (!broken0 && k % 2 == 0)
                    mb.AddTube(p0 + new Vector3(0, -0.09f, 0), p1 + new Vector3(0, -0.09f, 0), 0.018f, 0.018f, WroughtIron, 4);
            }

            // Curled jagged snapped iron stubs sticking out from broken entrance ribs!
            if (broken0)
            {
                Vector3 sL = ArchAt(x, 2);
                mb.AddTube(sL, sL + new Vector3(-0.18f, 0.22f, +0.26f), 0.036f, 0.012f, WroughtIron, 5);
                Vector3 sR = ArchAt(x, 7);
                mb.AddTube(sR, sR + new Vector3(-0.14f, 0.18f, -0.28f), 0.036f, 0.012f, WroughtIron, 5);
            }
            if (broken1)
            {
                Vector3 sL = ArchAt(x, 3);
                mb.AddTube(sL, sL + new Vector3(-0.12f, 0.16f, +0.22f), 0.034f, 0.012f, WroughtIron, 5);
                Vector3 sR = ArchAt(x, 5);
                mb.AddTube(sR, sR + new Vector3(-0.10f, 0.14f, -0.22f), 0.034f, 0.012f, WroughtIron, 5);
            }

            if (i < bays)
            {
                float xNext = x + step;
                // Delicate double-pointed Gothic side-arch tracery (replaces chunky V-chevrons!)
                foreach (float zSide in new[] { -halfWidth, +halfWidth })
                {
                    mb.AddTube(new Vector3(x, wallH, zSide), new Vector3(xNext, wallH, zSide), 0.036f, 0.036f, WroughtIron, 5);
                    mb.AddTube(new Vector3(x, wallH - 0.12f, zSide), new Vector3(xNext, wallH - 0.12f, zSide), 0.018f, 0.018f, WroughtIron, 4);
                    // Split each bay into TWO graceful slender Gothic pointed sub-arches!
                    for (int sub = 0; sub < 2; sub++)
                    {
                        float sx0 = x + sub * (step * 0.5f);
                        float subW = step * 0.5f;
                        for (int k = 0; k < sideArchLeft.Length - 1; k++)
                        {
                            Vector3 a = new(sx0 + (float)sideArchLeft[k].x * subW, (float)sideArchLeft[k].y, zSide);
                            Vector3 b = new(sx0 + (float)sideArchLeft[k + 1].x * subW, (float)sideArchLeft[k + 1].y, zSide);
                            mb.AddTube(a, b, 0.020f, 0.020f, WroughtIron, 4);
                        }
                        for (int k = 0; k < sideArchRight.Length - 1; k++)
                        {
                            Vector3 a = new(sx0 + (float)sideArchRight[k].x * subW, (float)sideArchRight[k].y, zSide);
                            Vector3 b = new(sx0 + (float)sideArchRight[k + 1].x * subW, (float)sideArchRight[k + 1].y, zSide);
                            mb.AddTube(a, b, 0.020f, 0.020f, WroughtIron, 4);
                        }
                        if (sub == 0)
                            mb.AddTube(new Vector3(sx0 + subW, 0.88f, zSide), new Vector3(sx0 + subW, wallH, zSide), 0.022f, 0.022f, WroughtIron, 4);
                    }
                }

                // Longitudinal purlins curving smoothly along the conservatory roof
                for (int p = 1; p < arcSamples - 1; p++)
                {
                    if (i == 0 && p >= 2 && p <= 7) continue;
                    mb.AddTube(ArchAt(x, p), ArchAt(xNext, p), 0.020f, 0.020f, WroughtIron, 4);
                }

                // Delicate Gothic spiked cresting rail along intact canopy ridge!
                if (i >= 1)
                {
                    int midIdx = arcSamples / 2;
                    Vector3 c0 = ArchAt(x, midIdx), c1 = ArchAt(xNext, midIdx);
                    mb.AddTube(c0 + new Vector3(0, 0.14f, 0), c1 + new Vector3(0, 0.14f, 0), 0.016f, 0.016f, WroughtIron, 4);
                    for (int sp = 0; sp < 5; sp++)
                    {
                        float f = sp / 4.0f;
                        Vector3 baseP = c0.Lerp(c1, f);
                        float h = (sp % 2 == 0) ? 0.36f : 0.24f;
                        mb.AddTube(baseP, baseP + new Vector3(0, h, 0), 0.018f, 0.004f, WroughtIron, 4);
                    }
                }
            }
        }
        return mb.ToArrayMesh();
    }

    /// <summary>
    /// Builds a storybook Victorian Gothic townhouse split into Walls/Tracery/Dormer/Chimney vs. Slate Roofs/Cresting,
    /// now featuring real <c>geometry3Sharp</c> CDT quatrefoil Gothic lancet windows &amp; pitched roof dormers!
    /// </summary>
    public static (ArrayMesh Walls, ArrayMesh Roof) BuildVictorianHouseMeshes(float width, float depth, float wallH, float roofH,
        bool addTimberGable = true, bool addSpire = false, bool addCresting = true, bool addDormers = true, bool ornateTracery = true, int seed = 505)
    {
        var wallMb = new FlatMeshBuilder(seed);
        var roofMb = new FlatMeshBuilder(seed + 1000);
        float hw = width * 0.5f, hd = depth * 0.5f;

        // Masonry body + corner stone quoins + chamfered eave cornice
        wallMb.AddBox(new Vector3(0, wallH * 0.5f, 0), new Vector3(width, wallH, depth), PlumStoneMid);
        wallMb.AddChamferBlock(new Vector3(0, wallH, 0), new Vector3(width + 0.24f, 0.24f, depth + 0.24f), 0.045f, PlumStoneDark);

        // Triangular gable walls front (+Z) & back (-Z) + stepped gable verge bargeboards
        foreach (float zs in new[] { +hd, -hd })
        {
            Vector3 l = new(-hw, wallH, zs), r = new(+hw, wallH, zs), t = new(0, wallH + roofH, zs);
            if (zs > 0) wallMb.AddTri(l, r, t, PlumStoneMid.Lightened(0.03f));
            else wallMb.AddTri(r, l, t, PlumStoneDark);

            if (addTimberGable)
            {
                float off = zs > 0 ? 0.06f : -0.06f;
                wallMb.AddTube(new Vector3(-hw, wallH + 0.07f, zs + off), new Vector3(+hw, wallH + 0.07f, zs + off), 0.06f, 0.06f, PlumTimber, 4);
                wallMb.AddTube(new Vector3(0, wallH + 0.07f, zs + off), new Vector3(0, wallH + roofH - 0.12f, zs + off), 0.055f, 0.055f, PlumTimber, 4);
                wallMb.AddTube(new Vector3(-hw * 0.52f, wallH + roofH * 0.44f, zs + off), new Vector3(+hw * 0.52f, wallH + roofH * 0.44f, zs + off), 0.05f, 0.05f, PlumTimber, 4);
                wallMb.AddTube(new Vector3(-hw * 0.42f, wallH + 0.07f, zs + off), new Vector3(0, wallH + roofH * 0.52f, zs + off), 0.048f, 0.048f, PlumTimber, 4);
                wallMb.AddTube(new Vector3(+hw * 0.42f, wallH + 0.07f, zs + off), new Vector3(0, wallH + roofH * 0.52f, zs + off), 0.048f, 0.048f, PlumTimber, 4);
            }
        }

        // Steep Victorian slate roof slabs + ridge coping
        float eave = 0.36f;
        float slopeLen = MathF.Sqrt((hw + eave) * (hw + eave) + roofH * roofH);
        float slopeAng = MathF.Atan2(roofH, hw + eave);
        float roofMidY = wallH + roofH * 0.5f - eave * 0.22f;
        float roofMidX = (hw + eave) * 0.5f;

        roofMb.AddOrientedBox(new Vector3(-roofMidX, roofMidY, 0), new Vector3(slopeLen, 0.22f, depth + 0.64f),
            Basis.FromEuler(new Vector3(0, 0, +slopeAng)), PlumRoofSlate);
        roofMb.AddOrientedBox(new Vector3(+roofMidX, roofMidY, 0), new Vector3(slopeLen, 0.22f, depth + 0.64f),
            Basis.FromEuler(new Vector3(0, 0, -slopeAng)), PlumRoofSlate.Darkened(0.05f));
        roofMb.AddBox(new Vector3(0, wallH + roofH + 0.03f, 0), new Vector3(0.24f, 0.20f, depth + 0.70f), PlumStoneDark);

        // Pitched Victorian Roof Dormers breaking up the steep slate slopes (just like concept_rooftop_witch.jpg!)
        if (addDormers && roofH >= 2.8f)
        {
            void AddDormer(float sideSign, float zOff)
            {
                float dx = sideSign * (hw * 0.52f);
                float dy = wallH + roofH * 0.46f;
                float dw = 0.96f, dh = 1.02f, dd = 1.10f;
                wallMb.AddBox(new Vector3(dx, dy, zOff), new Vector3(dd, dh, dw), PlumStoneMid);
                // Miniature dormer gable roof
                float dSlope = 0.72f;
                roofMb.AddOrientedBox(new Vector3(dx + sideSign * 0.08f, dy + dh * 0.5f + 0.24f, zOff - dw * 0.30f),
                    new Vector3(dd + 0.24f, 0.12f, dw * 0.76f), Basis.FromEuler(new Vector3(+dSlope, 0, 0)), PlumRoofSlate);
                roofMb.AddOrientedBox(new Vector3(dx + sideSign * 0.08f, dy + dh * 0.5f + 0.24f, zOff + dw * 0.30f),
                    new Vector3(dd + 0.24f, 0.12f, dw * 0.76f), Basis.FromEuler(new Vector3(-dSlope, 0, 0)), PlumRoofSlate.Darkened(0.05f));
                // Mini iron finial at dormer peak
                roofMb.AddTube(new Vector3(dx + sideSign * (dd * 0.54f), dy + dh * 0.5f + 0.44f, zOff),
                    new Vector3(dx + sideSign * (dd * 0.54f), dy + dh * 0.5f + 0.84f, zOff), 0.020f, 0.005f, WroughtIron, 4);
                // Dormer recessed lancet glass
                float faceX = dx + sideSign * (dd * 0.50f + 0.02f);
                wallMb.AddBox(new Vector3(faceX, dy, zOff), new Vector3(0.08f, dh * 0.62f, dw * 0.52f), DarkWindowGlass, 0.01f);
            }
            AddDormer(+1.0f, +depth * 0.18f);
            AddDormer(-1.0f, -depth * 0.14f);
        }

        // Delicate wrought-iron roof-ridge cresting
        if (addCresting)
        {
            float ridgeY = wallH + roofH + 0.14f;
            roofMb.AddTube(new Vector3(0, ridgeY + 0.18f, -hd), new Vector3(0, ridgeY + 0.18f, +hd), 0.020f, 0.020f, WroughtIron, 4);
            int spikes = Math.Max(4, (int)(depth / 0.52f));
            for (int i = 0; i <= spikes; i++)
            {
                float sz = Mathf.Lerp(-hd, +hd, i / (float)spikes);
                roofMb.AddTube(new Vector3(0, ridgeY, sz), new Vector3(0, ridgeY + 0.38f, sz), 0.022f, 0.005f, WroughtIron, 4);
            }
        }

        // Slender Victorian stone chimney with stepped cornice cap & clay chimney pots
        float chX = hw * 0.44f, chZ = -hd * 0.24f;
        float chBase = wallH + roofH * 0.52f;
        float chH = roofH * 0.62f + 0.52f;
        wallMb.AddBox(new Vector3(chX, chBase + chH * 0.5f, chZ), new Vector3(0.48f, chH, 0.48f), PlumStoneDark);
        wallMb.AddChamferBlock(new Vector3(chX, chBase + chH + 0.08f, chZ), new Vector3(0.64f, 0.16f, 0.64f), 0.03f, PlumStoneLight);
        wallMb.AddTube(new Vector3(chX - 0.11f, chBase + chH + 0.16f, chZ), new Vector3(chX - 0.11f, chBase + chH + 0.40f, chZ), 0.075f, 0.060f, PlumStoneMid, 6);
        wallMb.AddTube(new Vector3(chX + 0.11f, chBase + chH + 0.16f, chZ), new Vector3(chX + 0.11f, chBase + chH + 0.40f, chZ), 0.075f, 0.060f, PlumStoneMid, 6);

        // Gothic pointed-arch windows (true geometry3Sharp CDT quatrefoil tracery on hero/near houses!)
        void AddWindow(Vector3 center, float winW, float winH, bool onXFace)
        {
            Basis rot = onXFace ? Basis.FromEuler(new Vector3(0, MathF.PI * 0.5f, 0)) : Basis.Identity;
            if (ornateTracery)
            {
                RooftopSculptKit.AddGothicTraceryWindow(wallMb, center, winW, winH, rot, PlumStoneDark, PlumStoneLight, DarkWindowGlass);
            }
            else
            {
                wallMb.AddOrientedBox(center + rot * new Vector3(0, 0, 0.03f), new Vector3(winW, winH, 0.08f), rot, DarkWindowGlass, 0.01f);
                wallMb.AddOrientedBox(center + rot * new Vector3(0, -winH * 0.52f, 0.10f), new Vector3(winW + 0.24f, 0.14f, 0.20f), rot, PlumStoneLight);
                wallMb.AddOrientedBox(center + rot * new Vector3(-winW * 0.52f, 0, 0.08f), new Vector3(0.13f, winH + 0.06f, 0.15f), rot, PlumStoneDark);
                wallMb.AddOrientedBox(center + rot * new Vector3(+winW * 0.52f, 0, 0.08f), new Vector3(0.13f, winH + 0.06f, 0.15f), rot, PlumStoneDark);
                wallMb.AddOrientedBox(center + rot * new Vector3(-winW * 0.26f, +winH * 0.56f, 0.09f), new Vector3(winW * 0.62f, 0.12f, 0.16f),
                    rot * Basis.FromEuler(new Vector3(0, 0, 0.52f)), PlumStoneDark);
                wallMb.AddOrientedBox(center + rot * new Vector3(+winW * 0.26f, +winH * 0.56f, 0.09f), new Vector3(winW * 0.62f, 0.12f, 0.16f),
                    rot * Basis.FromEuler(new Vector3(0, 0, -0.52f)), PlumStoneDark);
            }
        }

        if (wallH >= 3.2f)
        {
            AddWindow(new Vector3(-width * 0.22f, wallH * 0.64f, hd + 0.02f), 0.96f, 1.56f, false);
            AddWindow(new Vector3(+width * 0.22f, wallH * 0.64f, hd + 0.02f), 0.96f, 1.56f, false);
            AddWindow(new Vector3(hw + 0.02f, wallH * 0.64f, 0.0f), 0.96f, 1.56f, true);
        }
        AddWindow(new Vector3(0, wallH + roofH * 0.34f, hd + 0.02f), 0.72f, 1.12f, false);

        if (addSpire)
        {
            Vector3 spBase = new(-hw * 0.35f, wallH + roofH * 0.45f, -hd * 0.18f);
            wallMb.AddBox(spBase + new Vector3(0, 1.2f, 0), new Vector3(1.20f, 2.4f, 1.20f), PlumStoneMid);
            roofMb.AddTube(spBase + new Vector3(0, 2.4f, 0), spBase + new Vector3(0, 5.8f, 0), 0.72f, 0.04f, PlumRoofSlate, 4);
            roofMb.AddTube(spBase + new Vector3(0, 5.7f, 0), spBase + new Vector3(0, 6.6f, 0), 0.035f, 0.01f, WroughtIron, 4);
        }

        return (wallMb.ToArrayMesh(), roofMb.ToArrayMesh());
    }

    /// <summary>Stately Gothic distant cathedral bell-tower with buttresses, lancet belfry arches &amp; slender needle spire.</summary>
    public static ArrayMesh BuildCathedralTowerMesh(float width, float towerH, float spireH, bool addSidePinnacles = true, int seed = 606)
    {
        var mb = new FlatMeshBuilder(seed);
        mb.AddBox(new Vector3(0, towerH * 0.5f, 0), new Vector3(width, towerH, width), PlumStoneMid);
        float hw = width * 0.5f;
        foreach (float cx in new[] { -hw, +hw })
            foreach (float cz in new[] { -hw, +hw })
                mb.AddBox(new Vector3(cx * 0.96f, towerH * 0.46f, cz * 0.96f), new Vector3(width * 0.18f, towerH * 0.92f, width * 0.18f), PlumStoneDark);
        // Pointed Gothic belfry openings
        for (float sx = -width * 0.22f; sx <= width * 0.23f; sx += width * 0.44f)
            mb.AddBox(new Vector3(sx, towerH * 0.80f, hw + 0.04f), new Vector3(width * 0.17f, towerH * 0.21f, 0.12f), DarkWindowGlass);
        mb.AddChamferBlock(new Vector3(0, towerH, 0), new Vector3(width + 0.42f, 0.42f, width + 0.42f), 0.07f, PlumStoneDark);
        // Slender needle Gothic spire with 4 miniature spire dormers!
        mb.AddTube(new Vector3(0, towerH + 0.18f, 0), new Vector3(0, towerH + spireH, 0), width * 0.48f, 0.04f, PlumRoofSlate, 4);
        mb.AddTube(new Vector3(0, towerH + spireH - 0.1f, 0), new Vector3(0, towerH + spireH + 1.5f, 0), 0.05f, 0.012f, WroughtIron, 4);

        if (addSidePinnacles)
        {
            float c = hw * 0.92f;
            foreach (float cx in new[] { -c, +c })
                foreach (float cz in new[] { -c, +c })
                    mb.AddTube(new Vector3(cx, towerH + 0.18f, cz), new Vector3(cx, towerH + spireH * 0.38f, cz), 0.24f, 0.025f, PlumStoneDark, 4);
        }
        return mb.ToArrayMesh();
    }

    /// <summary>Tucked-in burnished antique bronze steam pipes hugging the far stone curb &amp; outer bridge wall.</summary>
    public static ArrayMesh BuildBrassPipesMesh(int seed = 707)
    {
        var mb = new FlatMeshBuilder(seed);
        void AddPipe(Vector3 a, Vector3 b, float r = 0.075f)
        {
            mb.AddTube(a, b, r, r, AntiqueBrass, 8);
            float len = (b - a).Length();
            int collars = Math.Max(1, (int)(len / 1.35f));
            Vector3 dir = (b - a).Normalized();
            for (int i = 1; i < collars; i++)
            {
                Vector3 p = a.Lerp(b, i / (float)collars);
                mb.AddTube(p - dir * 0.04f, p + dir * 0.04f, r * 1.44f, r * 1.44f, AntiqueBrassDark, 8);
            }
            mb.AddTube(a - dir * 0.035f, a + dir * 0.035f, r * 1.40f, r * 1.40f, AntiqueBrassDark, 8);
            mb.AddTube(b - dir * 0.035f, b + dir * 0.035f, r * 1.40f, r * 1.40f, AntiqueBrassDark, 8);
        }

        AddPipe(new Vector3(2.35f, 0.13f, -2.14f), new Vector3(5.85f, 0.13f, -2.14f), 0.075f);
        AddPipe(new Vector3(2.35f, 0.13f, -2.14f), new Vector3(2.35f, 0.13f, -2.35f), 0.075f);
        AddPipe(new Vector3(5.85f, 0.13f, -2.14f), new Vector3(5.85f, 0.13f, -2.35f), 0.075f);

        AddPipe(new Vector3(4.35f, -0.35f, +2.48f), new Vector3(5.55f, -0.35f, +2.48f), 0.084f);
        AddPipe(new Vector3(5.55f, -0.35f, +2.48f), new Vector3(5.55f, -2.25f, +2.48f), 0.084f);
        AddPipe(new Vector3(6.65f, -0.24f, +2.48f), new Vector3(6.65f, -1.70f, +2.48f), 0.070f);
        AddPipe(new Vector3(6.65f, -1.70f, +2.48f), new Vector3(8.55f, -1.70f, +2.48f), 0.070f);

        return mb.ToArrayMesh();
    }
}
