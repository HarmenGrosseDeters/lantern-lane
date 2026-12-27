using System;
using System.Collections.Generic;
using Godot;
using g3;

namespace LanternLane.Vigil.Godot.VigilRooftop;

/// <summary>
/// Clean flat-faceted stylized 3D mesh builder &amp; Gothic architectural kit for <see cref="VigilRooftopScene"/>,
/// directly matching the faceted plum-violet diorama craft of <c>concept_rooftop_witch.jpg</c>
/// (powered by <c>geometry3Sharp</c> constrained triangulation for true Gothic lancet balustrade cutouts).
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

        private Color Jitter(Color c, float amount = 0.045f)
        {
            seed = unchecked(seed * 1664525 + 1013904223);
            float t = ((seed >> 8) & 0xFFFF) / 65535.0f * 2.0f - 1.0f;
            float k = 1.0f + t * amount;
            return new Color(Mathf.Clamp(c.R * k, 0, 1), Mathf.Clamp(c.G * k, 0, 1), Mathf.Clamp(c.B * k, 0, 1), c.A);
        }

        public void AddTri(Vector3 a, Vector3 b, Vector3 c, Color col, float jitter = 0.035f)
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

        public void AddQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color col, float jitter = 0.035f)
        {
            Color fc = jitter > 0.0001f ? Jitter(col, jitter) : col;
            AddTri(a, b, c, fc, 0.0f);
            AddTri(a, c, d, fc, 0.0f);
        }

        public void AddBox(Vector3 center, Vector3 size, Color col, float jitter = 0.035f)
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

        public void AddOrientedBox(Vector3 center, Vector3 size, Basis rot, Color col, float jitter = 0.035f)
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

        public void AddTube(Vector3 a, Vector3 b, float ra, float rb, Color col, int sides = 6, bool capA = true, bool capB = true, float jitter = 0.04f)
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

        public void AddChamferBlock(Vector3 center, Vector3 size, float bevel, Color col, float jitter = 0.03f)
        {
            float bx = MathF.Min(bevel, size.X * 0.25f);
            float by = MathF.Min(bevel, size.Y * 0.25f);
            float bz = MathF.Min(bevel, size.Z * 0.25f);
            AddBox(center, new Vector3(size.X, size.Y - 2 * by, size.Z), col, jitter);
            AddFrustumRect(center + new Vector3(0, size.Y * 0.5f - by, 0), new Vector2(size.X, size.Z),
                center + new Vector3(0, size.Y * 0.5f, 0), new Vector2(size.X - 2 * bx, size.Z - 2 * bz), col.Lightened(0.08f), jitter);
            AddFrustumRect(center + new Vector3(0, -size.Y * 0.5f, 0), new Vector2(size.X - 2 * bx, size.Z - 2 * bz),
                center + new Vector3(0, -size.Y * 0.5f + by, 0), new Vector2(size.X, size.Z), col.Darkened(0.10f), jitter);
        }

        public void AddFrustumRect(Vector3 botCenter, Vector2 botSize, Vector3 topCenter, Vector2 topSize, Color col, float jitter = 0.035f)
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

    // Exact Concept Art Palette Constants (rich velvety dusky plum-violet & muted antique bronze!)
    public static readonly Color PlumStoneDark = new(0.125f, 0.105f, 0.165f);
    public static readonly Color PlumStoneMid = new(0.180f, 0.155f, 0.228f);
    public static readonly Color PlumStoneLight = new(0.240f, 0.210f, 0.295f);
    public static readonly Color PlumRoofSlate = new(0.115f, 0.098f, 0.155f);
    public static readonly Color PlumTimber = new(0.105f, 0.082f, 0.115f);
    public static readonly Color WroughtIron = new(0.085f, 0.080f, 0.112f);
    public static readonly Color AntiqueBrass = new(0.40f, 0.29f, 0.16f);
    public static readonly Color AntiqueBrassDark = new(0.24f, 0.17f, 0.095f);
    public static readonly Color DarkWindowGlass = new(0.085f, 0.100f, 0.128f);

    /// <summary>
    /// Builds one Gothic lancet-arch stone balustrade bay (thick beveled stone piers + 4 true pointed-arch
    /// cutout openings built via geometry3Sharp constrained triangulation + beveled stone top rail).
    /// </summary>
    public static ArrayMesh BuildBalustradeBayMesh(float span = 3.15f, float height = 0.96f, float thickness = 0.28f, bool brokenRight = false, int seed = 101)
    {
        var mb = new FlatMeshBuilder(seed);
        float halfSpan = span * 0.5f;

        var outer = new Polygon2d(new[]
        {
            new Vector2d(-halfSpan, 0.0),
            new Vector2d(+halfSpan, 0.0),
            new Vector2d(+halfSpan, height),
            new Vector2d(-halfSpan, height)
        });
        var gp = new GeneralPolygon2d(outer);

        const int archCount = 4;
        float margin = 0.24f;
        float innerW = span - margin * 2.0f;
        float slotW = innerW / archCount;

        if (!brokenRight)
        {
            for (int i = 0; i < archCount; i++)
            {
                double cx = -halfSpan + margin + slotW * (i + 0.5);
                double hw = slotW * 0.35;
                double bot = 0.16, springY = height * 0.52, apexY = height * 0.84;
                var hole = new Polygon2d(new[]
                {
                    new Vector2d(cx - hw, bot),
                    new Vector2d(cx - hw, springY),
                    new Vector2d(cx - hw * 0.62, springY + (apexY - springY) * 0.58),
                    new Vector2d(cx, apexY),
                    new Vector2d(cx + hw * 0.62, springY + (apexY - springY) * 0.58),
                    new Vector2d(cx + hw, springY),
                    new Vector2d(cx + hw, bot)
                });
                if (!hole.IsClockwise) hole.Reverse();
                gp.AddHole(hole, false);
            }
            mb.AddExtrudedPolygonZ(gp, -thickness * 0.5f, +thickness * 0.5f, PlumStoneMid, PlumStoneDark);
            mb.AddChamferBlock(new Vector3(0, 0.09f, 0), new Vector3(span + 0.04f, 0.18f, thickness + 0.10f), 0.03f, PlumStoneDark);
            mb.AddChamferBlock(new Vector3(0, height + 0.07f, 0), new Vector3(span + 0.06f, 0.16f, thickness + 0.14f), 0.035f, PlumStoneLight);
        }
        else
        {
            float intactW = span * 0.62f;
            var bOuter = new Polygon2d(new[]
            {
                new Vector2d(-halfSpan, 0.0),
                new Vector2d(-halfSpan + intactW, 0.0),
                new Vector2d(-halfSpan + intactW + 0.24, 0.28),
                new Vector2d(-halfSpan + intactW - 0.12, 0.56),
                new Vector2d(-halfSpan + intactW - 0.30, height),
                new Vector2d(-halfSpan, height)
            });
            var bgp = new GeneralPolygon2d(bOuter);
            for (int i = 0; i < 2; i++)
            {
                double cx = -halfSpan + margin + slotW * (i + 0.5);
                double hw = slotW * 0.35;
                double bot = 0.16, springY = height * 0.52, apexY = height * 0.84;
                var hole = new Polygon2d(new[]
                {
                    new Vector2d(cx - hw, bot),
                    new Vector2d(cx - hw, springY),
                    new Vector2d(cx - hw * 0.62, springY + (apexY - springY) * 0.58),
                    new Vector2d(cx, apexY),
                    new Vector2d(cx + hw * 0.62, springY + (apexY - springY) * 0.58),
                    new Vector2d(cx + hw, springY),
                    new Vector2d(cx + hw, bot)
                });
                if (!hole.IsClockwise) hole.Reverse();
                bgp.AddHole(hole, false);
            }
            mb.AddExtrudedPolygonZ(bgp, -thickness * 0.5f, +thickness * 0.5f, PlumStoneMid, PlumStoneDark);
            mb.AddChamferBlock(new Vector3(-span * 0.19f, 0.09f, 0), new Vector3(intactW + 0.18f, 0.18f, thickness + 0.10f), 0.03f, PlumStoneDark);
            mb.AddChamferBlock(new Vector3(-halfSpan + intactW * 0.42f, height + 0.07f, 0), new Vector3(intactW * 0.84f, 0.16f, thickness + 0.14f), 0.035f, PlumStoneLight);
            mb.AddChamferBlock(new Vector3(-halfSpan + intactW + 0.22f, 0.10f, 0.04f), new Vector3(0.24f, 0.18f, 0.22f), 0.04f, PlumStoneMid);
            mb.AddChamferBlock(new Vector3(-halfSpan + intactW + 0.50f, 0.07f, -0.05f), new Vector3(0.18f, 0.12f, 0.16f), 0.03f, PlumStoneDark);
        }

        return mb.ToArrayMesh();
    }

    /// <summary>Chunky chamfered square Gothic stone parapet pier with stepped pyramidal cap.</summary>
    public static ArrayMesh BuildBalustradePierMesh(float width = 0.60f, float height = 1.12f, int seed = 202)
    {
        var mb = new FlatMeshBuilder(seed);
        mb.AddChamferBlock(new Vector3(0, 0.12f, 0), new Vector3(width + 0.08f, 0.24f, width + 0.08f), 0.035f, PlumStoneDark);
        mb.AddChamferBlock(new Vector3(0, height * 0.5f, 0), new Vector3(width, height - 0.18f, width), 0.045f, PlumStoneMid);
        mb.AddChamferBlock(new Vector3(0, height + 0.05f, 0), new Vector3(width + 0.14f, 0.16f, width + 0.14f), 0.035f, PlumStoneLight);
        mb.AddFrustumRect(new Vector3(0, height + 0.13f, 0), new Vector2(width, width),
            new Vector3(0, height + 0.20f, 0), new Vector2(width * 0.72f, width * 0.72f), PlumStoneLight);
        return mb.ToArrayMesh();
    }

    /// <summary>Sleek crouched dark-plum Gothic stone gargoyle with sculpted swept bat-wings (zero flat orange diamonds!).</summary>
    public static ArrayMesh BuildGargoyleMesh(int seed = 303)
    {
        var mb = new FlatMeshBuilder(seed);
        Color stone = PlumStoneDark.Lightened(0.05f);
        Color dark = PlumStoneDark.Darkened(0.10f);
        Color crest = PlumStoneMid;

        // Stepped gargoyle plinth
        mb.AddChamferBlock(new Vector3(0, 0.05f, 0), new Vector3(0.52f, 0.10f, 0.56f), 0.025f, dark);
        // Crouched haunches & arched muscular spine (+Z forward)
        mb.AddTube(new Vector3(0, 0.22f, -0.18f), new Vector3(0, 0.54f, 0.04f), 0.19f, 0.17f, stone, 6);
        mb.AddTube(new Vector3(0, 0.50f, 0.04f), new Vector3(0, 0.72f, 0.14f), 0.17f, 0.12f, stone.Lightened(0.04f), 6);
        // Gripping forelegs & tucked hind thighs
        foreach (float s in new[] { -1.0f, +1.0f })
        {
            mb.AddTube(new Vector3(s * 0.14f, 0.58f, 0.10f), new Vector3(s * 0.17f, 0.34f, 0.22f), 0.068f, 0.052f, stone, 5);
            mb.AddTube(new Vector3(s * 0.17f, 0.34f, 0.22f), new Vector3(s * 0.16f, 0.10f, 0.21f), 0.052f, 0.046f, dark, 5);
            mb.AddTube(new Vector3(s * 0.16f, 0.34f, -0.14f), new Vector3(s * 0.20f, 0.12f, -0.04f), 0.082f, 0.058f, dark, 5);
        }
        // Fierce horned snouted gargoyle head gazing downward onto the bridge
        mb.AddTube(new Vector3(0, 0.72f, 0.14f), new Vector3(0, 0.79f, 0.32f), 0.115f, 0.075f, crest, 6);
        foreach (float s in new[] { -1.0f, +1.0f })
        {
            mb.AddTube(new Vector3(s * 0.07f, 0.80f, 0.16f), new Vector3(s * 0.14f, 0.98f, 0.02f), 0.032f, 0.008f, crest, 5);
        }
        // Curled sculpted 3-bone folded bat-wings swept tightly back behind the hunched shoulders!
        foreach (float s in new[] { -1.0f, +1.0f })
        {
            Vector3 sh = new(s * 0.13f, 0.62f, 0.00f);
            Vector3 elbow = new(s * 0.28f, 0.88f, -0.14f);
            Vector3 crestP = new(s * 0.32f, 1.06f, -0.30f);
            Vector3 tip1 = new(s * 0.36f, 0.66f, -0.52f);
            Vector3 tip2 = new(s * 0.26f, 0.44f, -0.42f);
            Vector3 hip = new(s * 0.14f, 0.28f, -0.22f);

            // Thick dark wing-arm bones
            mb.AddTube(sh, elbow, 0.036f, 0.030f, stone, 5);
            mb.AddTube(elbow, crestP, 0.030f, 0.024f, stone, 5);
            mb.AddTube(crestP, tip1, 0.024f, 0.012f, stone, 4);
            mb.AddTube(crestP, tip2, 0.018f, 0.010f, dark, 4);

            // Sculpted curved multi-panel wing web (3 angled facets — NEVER a giant flat orange rhombus!)
            void AddDoubleTri(Vector3 a, Vector3 b, Vector3 c, Color col)
            {
                mb.AddTri(a, b, c, col, 0.02f);
                mb.AddTri(a, c, b, col.Darkened(0.08f), 0.02f);
            }
            AddDoubleTri(sh, elbow, crestP, dark);
            AddDoubleTri(sh, crestP, tip2, dark);
            AddDoubleTri(crestP, tip1, tip2, dark.Darkened(0.05f));
            AddDoubleTri(sh, tip2, hip, dark.Darkened(0.06f));
        }

        // Curled stone tail wrapping around hind plinth
        mb.AddTube(new Vector3(0, 0.22f, -0.22f), new Vector3(0.18f, 0.14f, -0.28f), 0.042f, 0.022f, dark, 5);
        return mb.ToArrayMesh();
    }

    /// <summary>Curved wrought-iron conservatory arch canopy over the right half of the bridge (with broken entrance ribs &amp; spiked cresting).</summary>
    public static ArrayMesh BuildConservatoryCanopyMesh(float length = 10.6f, float halfWidth = 2.38f, float wallH = 2.00f, float crownH = 3.55f, int seed = 404)
    {
        var mb = new FlatMeshBuilder(seed);
        const int bays = 6;
        float step = length / bays;
        const int arcSegs = 8;

        Vector3 ArchPoint(float x, float t)
        {
            float z = Mathf.Lerp(-halfWidth, +halfWidth, t);
            float u = (t - 0.5f) * 2.0f;
            float y = wallH + (crownH - wallH) * MathF.Pow(MathF.Max(0.0f, 1.0f - u * u), 0.72f);
            return new Vector3(x, y, z);
        }

        for (int i = 0; i <= bays; i++)
        {
            float x = i * step;
            bool brokenFront = (i == 0 || i == 1);

            mb.AddTube(new Vector3(x, 0.0f, -halfWidth), new Vector3(x, wallH, -halfWidth), 0.052f, 0.048f, WroughtIron, 6);
            mb.AddTube(new Vector3(x, 0.0f, +halfWidth), new Vector3(x, wallH, +halfWidth), 0.052f, 0.048f, WroughtIron, 6);

            for (int k = 0; k < arcSegs; k++)
            {
                if (brokenFront && i == 0 && k >= 2 && k <= 5) continue;
                if (brokenFront && i == 1 && k == 3) continue;
                mb.AddTube(ArchPoint(x, k / (float)arcSegs), ArchPoint(x, (k + 1) / (float)arcSegs), 0.046f, 0.046f, WroughtIron, 5);
            }

            if (i < bays)
            {
                float xMid = x + step * 0.5f;
                float xNext = x + step;
                foreach (float zSide in new[] { -halfWidth, +halfWidth })
                {
                    mb.AddTube(new Vector3(x, wallH, zSide), new Vector3(xNext, wallH, zSide), 0.040f, 0.040f, WroughtIron, 5);
                    mb.AddTube(new Vector3(x + 0.08f, wallH * 0.62f, zSide), new Vector3(xMid, wallH - 0.08f, zSide), 0.026f, 0.026f, WroughtIron, 4);
                    mb.AddTube(new Vector3(xNext - 0.08f, wallH * 0.62f, zSide), new Vector3(xMid, wallH - 0.08f, zSide), 0.026f, 0.026f, WroughtIron, 4);
                    mb.AddTube(new Vector3(xMid, 0.85f, zSide), new Vector3(xMid, wallH - 0.08f, zSide), 0.020f, 0.020f, WroughtIron, 4);
                }

                for (int p = 1; p < arcSegs; p++)
                {
                    if (i == 0 && p >= 3 && p <= 5) continue;
                    float t = p / (float)arcSegs;
                    mb.AddTube(ArchPoint(x, t), ArchPoint(xNext, t), 0.026f, 0.026f, WroughtIron, 4);
                }

                if (i >= 1)
                {
                    Vector3 c0 = ArchPoint(x, 0.5f), c1 = ArchPoint(xNext, 0.5f);
                    mb.AddTube(c0 + new Vector3(0, 0.14f, 0), c1 + new Vector3(0, 0.14f, 0), 0.018f, 0.018f, WroughtIron, 4);
                    for (int sp = 0; sp < 4; sp++)
                    {
                        float sx = Mathf.Lerp(x + 0.18f, xNext - 0.18f, sp / 3.0f);
                        Vector3 baseP = ArchPoint(sx, 0.5f);
                        mb.AddTube(baseP, baseP + new Vector3(0, 0.34f, 0), 0.020f, 0.005f, WroughtIron, 4);
                    }
                }
            }
        }
        return mb.ToArrayMesh();
    }

    /// <summary>
    /// Builds a properly proportioned storybook Victorian Gothic townhouse split into TWO meshes
    /// (Walls/Timber/Windows/Chimney vs. Slate Roofs/Cresting) so walls get subtle cut-stone courses
    /// and steep roofs get crisp overlapping slate shingles!
    /// </summary>
    public static (ArrayMesh Walls, ArrayMesh Roof) BuildVictorianHouseMeshes(float width, float depth, float wallH, float roofH,
        bool addTimberGable = true, bool addSpire = false, bool addCresting = true, int seed = 505)
    {
        var wallMb = new FlatMeshBuilder(seed);
        var roofMb = new FlatMeshBuilder(seed + 1000);
        float hw = width * 0.5f, hd = depth * 0.5f;

        // Masonry main body + corner stone quoins + eave cornice
        wallMb.AddBox(new Vector3(0, wallH * 0.5f, 0), new Vector3(width, wallH, depth), PlumStoneMid);
        wallMb.AddChamferBlock(new Vector3(0, wallH, 0), new Vector3(width + 0.22f, 0.22f, depth + 0.22f), 0.04f, PlumStoneDark);

        // Triangular gable wall peaks front (+Z) & back (-Z)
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

        // Authentic steep Victorian slate roof slabs (overhanging cleanly!)
        float eave = 0.34f;
        float slopeLen = MathF.Sqrt((hw + eave) * (hw + eave) + roofH * roofH);
        float slopeAng = MathF.Atan2(roofH, hw + eave);
        float roofMidY = wallH + roofH * 0.5f - eave * 0.22f;
        float roofMidX = (hw + eave) * 0.5f;

        roofMb.AddOrientedBox(new Vector3(-roofMidX, roofMidY, 0), new Vector3(slopeLen, 0.22f, depth + 0.62f),
            Basis.FromEuler(new Vector3(0, 0, +slopeAng)), PlumRoofSlate);
        roofMb.AddOrientedBox(new Vector3(+roofMidX, roofMidY, 0), new Vector3(slopeLen, 0.22f, depth + 0.62f),
            Basis.FromEuler(new Vector3(0, 0, -slopeAng)), PlumRoofSlate.Darkened(0.04f));
        roofMb.AddBox(new Vector3(0, wallH + roofH + 0.03f, 0), new Vector3(0.24f, 0.20f, depth + 0.68f), PlumStoneDark);

        // Delicate wrought-iron roof-ridge cresting
        if (addCresting)
        {
            float ridgeY = wallH + roofH + 0.14f;
            roofMb.AddTube(new Vector3(0, ridgeY + 0.18f, -hd), new Vector3(0, ridgeY + 0.18f, +hd), 0.020f, 0.020f, WroughtIron, 4);
            int spikes = Math.Max(4, (int)(depth / 0.55f));
            for (int i = 0; i <= spikes; i++)
            {
                float sz = Mathf.Lerp(-hd, +hd, i / (float)spikes);
                roofMb.AddTube(new Vector3(0, ridgeY, sz), new Vector3(0, ridgeY + 0.38f, sz), 0.022f, 0.005f, WroughtIron, 4);
            }
        }

        // Slender proportional Victorian stone chimney (0.48 m, NOT an oversized smokestack!)
        float chX = hw * 0.44f, chZ = -hd * 0.26f;
        float chBase = wallH + roofH * 0.52f;
        float chH = roofH * 0.65f + 0.55f;
        wallMb.AddBox(new Vector3(chX, chBase + chH * 0.5f, chZ), new Vector3(0.48f, chH, 0.48f), PlumStoneDark);
        wallMb.AddChamferBlock(new Vector3(chX, chBase + chH + 0.08f, chZ), new Vector3(0.62f, 0.16f, 0.62f), 0.03f, PlumStoneMid);
        wallMb.AddTube(new Vector3(chX - 0.11f, chBase + chH + 0.16f, chZ), new Vector3(chX - 0.11f, chBase + chH + 0.40f, chZ), 0.075f, 0.062f, PlumStoneMid, 6);
        wallMb.AddTube(new Vector3(chX + 0.11f, chBase + chH + 0.16f, chZ), new Vector3(chX + 0.11f, chBase + chH + 0.40f, chZ), 0.075f, 0.062f, PlumStoneMid, 6);

        // Recessed pointed Gothic lancet windows with clean stone frames & dark muted glass
        void AddGothicWindow(Vector3 center, float winW, float winH, bool onXFace)
        {
            Basis rot = onXFace ? Basis.FromEuler(new Vector3(0, MathF.PI * 0.5f, 0)) : Basis.Identity;
            wallMb.AddOrientedBox(center + rot * new Vector3(0, 0, 0.03f), new Vector3(winW, winH, 0.08f), rot, DarkWindowGlass, 0.01f);
            wallMb.AddOrientedBox(center + rot * new Vector3(0, -winH * 0.52f, 0.10f), new Vector3(winW + 0.26f, 0.14f, 0.20f), rot, PlumStoneLight);
            wallMb.AddOrientedBox(center + rot * new Vector3(-winW * 0.52f, 0, 0.08f), new Vector3(0.13f, winH + 0.06f, 0.15f), rot, PlumStoneDark);
            wallMb.AddOrientedBox(center + rot * new Vector3(+winW * 0.52f, 0, 0.08f), new Vector3(0.13f, winH + 0.06f, 0.15f), rot, PlumStoneDark);
            // Pointed Gothic gable hood over window!
            wallMb.AddOrientedBox(center + rot * new Vector3(-winW * 0.26f, +winH * 0.56f, 0.09f), new Vector3(winW * 0.62f, 0.12f, 0.16f),
                rot * Basis.FromEuler(new Vector3(0, 0, 0.52f)), PlumStoneDark);
            wallMb.AddOrientedBox(center + rot * new Vector3(+winW * 0.26f, +winH * 0.56f, 0.09f), new Vector3(winW * 0.62f, 0.12f, 0.16f),
                rot * Basis.FromEuler(new Vector3(0, 0, -0.52f)), PlumStoneDark);
            // Delicate window mullions
            wallMb.AddOrientedBox(center + rot * new Vector3(0, 0, 0.08f), new Vector3(0.05f, winH, 0.08f), rot, PlumStoneDark);
            wallMb.AddOrientedBox(center + rot * new Vector3(0, winH * 0.14f, 0.08f), new Vector3(winW, 0.05f, 0.08f), rot, PlumStoneDark);
        }

        if (wallH >= 3.2f)
        {
            AddGothicWindow(new Vector3(-width * 0.22f, wallH * 0.62f, hd + 0.02f), 0.86f, 1.42f, false);
            AddGothicWindow(new Vector3(+width * 0.22f, wallH * 0.62f, hd + 0.02f), 0.86f, 1.42f, false);
            AddGothicWindow(new Vector3(hw + 0.02f, wallH * 0.62f, 0.0f), 0.86f, 1.42f, true);
        }
        AddGothicWindow(new Vector3(0, wallH + roofH * 0.34f, hd + 0.02f), 0.66f, 1.02f, false);

        if (addSpire)
        {
            Vector3 spBase = new(-hw * 0.35f, wallH + roofH * 0.45f, -hd * 0.18f);
            wallMb.AddBox(spBase + new Vector3(0, 1.2f, 0), new Vector3(1.20f, 2.4f, 1.20f), PlumStoneMid);
            roofMb.AddTube(spBase + new Vector3(0, 2.4f, 0), spBase + new Vector3(0, 5.8f, 0), 0.72f, 0.04f, PlumRoofSlate, 4);
            roofMb.AddTube(spBase + new Vector3(0, 5.7f, 0), spBase + new Vector3(0, 6.6f, 0), 0.035f, 0.01f, WroughtIron, 4);
        }

        return (wallMb.ToArrayMesh(), roofMb.ToArrayMesh());
    }

    /// <summary>Stately Gothic distant cathedral bell-tower with tall stone belfry shaft &amp; slender needle spire.</summary>
    public static ArrayMesh BuildCathedralTowerMesh(float width, float towerH, float spireH, bool addSidePinnacles = true, int seed = 606)
    {
        var mb = new FlatMeshBuilder(seed);
        mb.AddBox(new Vector3(0, towerH * 0.5f, 0), new Vector3(width, towerH, width), PlumStoneMid);
        // Corner stone buttress strips
        float hw = width * 0.5f;
        foreach (float cx in new[] { -hw, +hw })
            foreach (float cz in new[] { -hw, +hw })
                mb.AddBox(new Vector3(cx * 0.96f, towerH * 0.46f, cz * 0.96f), new Vector3(width * 0.18f, towerH * 0.92f, width * 0.18f), PlumStoneDark);
        // Tall recessed lancet belfry arches
        for (float sx = -width * 0.22f; sx <= width * 0.23f; sx += width * 0.44f)
            mb.AddBox(new Vector3(sx, towerH * 0.80f, hw + 0.04f), new Vector3(width * 0.17f, towerH * 0.20f, 0.12f), DarkWindowGlass);
        mb.AddChamferBlock(new Vector3(0, towerH, 0), new Vector3(width + 0.42f, 0.42f, width + 0.42f), 0.07f, PlumStoneDark);
        // Slender Gothic spire (0.50 * width — stately European cathedral taper, NOT a fat cone!)
        mb.AddTube(new Vector3(0, towerH + 0.18f, 0), new Vector3(0, towerH + spireH, 0), width * 0.50f, 0.05f, PlumRoofSlate, 4);
        mb.AddTube(new Vector3(0, towerH + spireH - 0.1f, 0), new Vector3(0, towerH + spireH + 1.4f, 0), 0.05f, 0.012f, WroughtIron, 4);

        if (addSidePinnacles)
        {
            float c = hw * 0.92f;
            foreach (float cx in new[] { -c, +c })
                foreach (float cz in new[] { -c, +c })
                    mb.AddTube(new Vector3(cx, towerH + 0.18f, cz), new Vector3(cx, towerH + spireH * 0.36f, cz), 0.24f, 0.025f, PlumStoneDark, 4);
        }
        return mb.ToArrayMesh();
    }

    /// <summary>Tucked-in burnished antique bronze steam pipes hugging the far stone curb &amp; outer bridge wall (zero floating poles!).</summary>
    public static ArrayMesh BuildBrassPipesMesh(int seed = 707)
    {
        var mb = new FlatMeshBuilder(seed);
        void AddPipe(Vector3 a, Vector3 b, float r = 0.075f)
        {
            mb.AddTube(a, b, r, r, AntiqueBrass, 8);
            float len = (b - a).Length();
            int collars = Math.Max(1, (int)(len / 1.4f));
            Vector3 dir = (b - a).Normalized();
            for (int i = 1; i < collars; i++)
            {
                Vector3 p = a.Lerp(b, i / (float)collars);
                mb.AddTube(p - dir * 0.04f, p + dir * 0.04f, r * 1.42f, r * 1.42f, AntiqueBrassDark, 8);
            }
            mb.AddTube(a - dir * 0.035f, a + dir * 0.035f, r * 1.38f, r * 1.38f, AntiqueBrassDark, 8);
            mb.AddTube(b - dir * 0.035f, b + dir * 0.035f, r * 1.38f, r * 1.38f, AntiqueBrassDark, 8);
        }

        // 1. Short tucked-in far-curb brass steam pipe running along the dark plinth right past the far gargoyle!
        AddPipe(new Vector3(2.35f, 0.12f, -2.14f), new Vector3(5.85f, 0.12f, -2.14f), 0.072f);
        AddPipe(new Vector3(2.35f, 0.12f, -2.14f), new Vector3(2.35f, 0.12f, -2.35f), 0.072f);
        AddPipe(new Vector3(5.85f, 0.12f, -2.14f), new Vector3(5.85f, 0.12f, -2.35f), 0.072f);

        // 2. Outer near-face descending brass steam pipes hugging flush against the stone parapet wall!
        AddPipe(new Vector3(4.35f, -0.35f, +2.48f), new Vector3(5.55f, -0.35f, +2.48f), 0.082f);
        AddPipe(new Vector3(5.55f, -0.35f, +2.48f), new Vector3(5.55f, -2.20f, +2.48f), 0.082f);
        AddPipe(new Vector3(6.65f, -0.24f, +2.48f), new Vector3(6.65f, -1.65f, +2.48f), 0.068f);
        AddPipe(new Vector3(6.65f, -1.65f, +2.48f), new Vector3(8.55f, -1.65f, +2.48f), 0.068f);

        return mb.ToArrayMesh();
    }
}
