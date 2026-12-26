using Godot;

namespace LanternLane.Vigil.Godot.Vigil25D;

/// <summary>
/// Clean adapter between Vigil 2.5D level layouts and geometry3Sharp 2.5D polygon/mesh builders.
/// Produces the exact vertex attributes expected by the Vigil25D shaders:
///   - COLOR.r = interior depth (PolygonGradient2d) or wind sway weight (CageWeights2d)
///   - COLOR.g = upward rim normal bias (for wet lantern specular &amp; moss highlights)
///   - COLOR.a = feathered skirt / penumbra alpha (FeatheredSkirt2d / SoftVisibility2d)
/// Ready for 1-line swaps to the incoming geometry3Sharp modules once merged.
/// </summary>
public static class Vigil25DGeometryAdapter
{
    /// <summary>
    /// Builds a sculpted beveled 2.5D solid ground block with organic stone bedding undulation,
    /// PolygonGradient2d-compatible interior depth AO, and a FeatheredSkirt2d soft fade below.
    /// </summary>
    public static ArrayMesh BuildTerrainBlock(double x0, double x1, double topY, double thickness, double zBack = -1.8, double zFront = 0.62, bool bevelLeftShoulder = false)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        double botY = topY - thickness;
        double rimDrop = Math.Min(0.38, thickness * 0.35);
        int segsX = Math.Max(8, (int)Math.Ceiling((x1 - x0) / 0.85));

        void Quad(Vector3 a, Color ca, Vector3 b, Color cb, Vector3 c, Color cc, Vector3 d, Color cd)
        {
            st.SetColor(ca); st.SetUV(new Vector2(a.X, a.Y)); st.AddVertex(a);
            st.SetColor(cb); st.SetUV(new Vector2(b.X, b.Y)); st.AddVertex(b);
            st.SetColor(cc); st.SetUV(new Vector2(c.X, c.Y)); st.AddVertex(c);
            st.SetColor(ca); st.SetUV(new Vector2(a.X, a.Y)); st.AddVertex(a);
            st.SetColor(cc); st.SetUV(new Vector2(c.X, c.Y)); st.AddVertex(c);
            st.SetColor(cd); st.SetUV(new Vector2(d.X, d.Y)); st.AddVertex(d);
        }

        Color cTopBack = new(0.14f, 1.0f, 0.0f, 1.0f);
        Color cTopFront = new(0.0f, 1.0f, 0.0f, 1.0f);
        Color cLip = new(0.22f, 0.45f, 0.0f, 1.0f);
        Color cMid = new(0.62f, 0.0f, 0.0f, 1.0f);
        Color cDeep = new(0.95f, 0.0f, 0.0f, 1.0f);
        Color cFade = new(1.0f, 0.0f, 0.0f, 0.0f);

        float ShoulderDrop(double x)
        {
            if (!bevelLeftShoulder) return 0f;
            double d = x - x0;
            if (d >= 0.75) return 0f;
            double u = 1.0 - Math.Clamp(d / 0.75, 0.0, 1.0);
            return (float)(0.26 * u * u);
        }

        for (int i = 0; i < segsX; i++)
        {
            double dlx = x0 + (x1 - x0) * i / segsX;
            double drx = x0 + (x1 - x0) * (i + 1) / segsX;
            float lx = (float)dlx, rx = (float)drx;

            float yTopL = (float)topY - ShoulderDrop(dlx);
            float yTopR = (float)topY - ShoulderDrop(drx);
            float undL = (float)(0.07 * Math.Sin(dlx * 1.15) + 0.04 * Math.Cos(dlx * 2.7));
            float undR = (float)(0.07 * Math.Sin(drx * 1.15) + 0.04 * Math.Cos(drx * 2.7));
            float yLipL = yTopL - (float)rimDrop + undL;
            float yLipR = yTopR - (float)rimDrop + undR;
            float yMidL = (float)(topY - thickness * 0.42) + undL * 1.4f;
            float yMidR = (float)(topY - thickness * 0.42) + undR * 1.4f;
            float yBot = (float)botY;

            float zb = (float)zBack;
            float zf = (float)zFront;
            float zBevel = zf + 0.09f;

            // 1. Walkable wet top stone surface
            Quad(new Vector3(lx, yTopL, zb), cTopBack, new Vector3(rx, yTopR, zb), cTopBack,
                 new Vector3(rx, yTopR, zf), cTopFront, new Vector3(lx, yTopL, zf), cTopFront);

            // 2. Curved stone rim chamfer
            Quad(new Vector3(lx, yTopL, zf), cTopFront, new Vector3(rx, yTopR, zf), cTopFront,
                 new Vector3(rx, yLipR, zBevel), cLip, new Vector3(lx, yLipL, zBevel), cLip);

            // 3. Upper & lower sculpted stone cliff body (PolygonGradient2d depth 0.22 -> 0.95)
            Quad(new Vector3(lx, yLipL, zBevel), cLip, new Vector3(rx, yLipR, zBevel), cLip,
                 new Vector3(rx, yMidR, zBevel), cMid, new Vector3(lx, yMidL, zBevel), cMid);
            Quad(new Vector3(lx, yMidL, zBevel), cMid, new Vector3(rx, yMidR, zBevel), cMid,
                 new Vector3(rx, yBot, zBevel), cDeep, new Vector3(lx, yBot, zBevel), cDeep);

            // 4. FeatheredSkirt2d soft fade below ground edge
            if (thickness > 1.5)
            {
                Quad(new Vector3(lx, yBot, zBevel), cDeep, new Vector3(rx, yBot, zBevel), cDeep,
                     new Vector3(rx, yBot - 1.2f, zBevel), cFade, new Vector3(lx, yBot - 1.2f, zBevel), cFade);
            }
        }

        // Optional curved stone riser face on the left of raised Conservatory terrace (x = 62.2)
        if (bevelLeftShoulder)
        {
            float lx = (float)x0;
            float yTop = (float)topY - 0.26f;
            float yBot = (float)(topY - 1.15);
            Quad(new Vector3(lx, yTop, (float)zBack), cTopBack, new Vector3(lx, yTop, (float)zFront), cTopFront,
                 new Vector3(lx - 0.14f, yBot, (float)zFront + 0.08f), cMid, new Vector3(lx - 0.14f, yBot, (float)zBack), cDeep);
        }

        return st.Commit();
    }

    /// <summary>
    /// Builds a sculpted Ori-style arched Gothic stone balcony with rounded shoulders,
    /// gracefully vaulted twin-arch stone underside corbels, interior AO depth, and feathered outer edges.
    /// Replaces boxy floating brick bars!
    /// </summary>
    public static ArrayMesh BuildArchedBalcony(double x0, double x1, double topY, double thickness, double zBack = -1.15, double zFront = 0.48)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        double len = x1 - x0;
        int segs = Math.Max(18, (int)Math.Ceiling(len / 0.35));

        void Quad(Vector3 a, Color ca, Vector3 b, Color cb, Vector3 c, Color cc, Vector3 d, Color cd)
        {
            st.SetColor(ca); st.SetUV(new Vector2(a.X, a.Y)); st.AddVertex(a);
            st.SetColor(cb); st.SetUV(new Vector2(b.X, b.Y)); st.AddVertex(b);
            st.SetColor(cc); st.SetUV(new Vector2(c.X, c.Y)); st.AddVertex(c);
            st.SetColor(ca); st.SetUV(new Vector2(a.X, a.Y)); st.AddVertex(a);
            st.SetColor(cc); st.SetUV(new Vector2(c.X, c.Y)); st.AddVertex(c);
            st.SetColor(cd); st.SetUV(new Vector2(d.X, d.Y)); st.AddVertex(d);
        }

        // Smooth curved top shoulder (tapers gracefully at outer 8% of balcony ends)
        double TopProfile(double u)
        {
            double edge = Math.Min(u, 1.0 - u);
            double s = Math.Clamp(edge / 0.08, 0.0, 1.0);
            double drop = (1.0 - s * s * (3.0 - 2.0 * s)) * 0.18;
            return topY - drop;
        }

        // Sculpted Gothic twin-vaulted arch underside with heavy carved stone corbels at ends & center keystone!
        double BottomProfile(double u)
        {
            // Outer ends taper up elegantly into curved stone brackets
            double endEnvelope = Math.Sin(Math.Clamp(u, 0.0, 1.0) * Math.PI);
            double corbelTaper = Math.Pow(Math.Max(0.0, endEnvelope), 0.38);

            // Two pointed Gothic arch vaults carved out of the underside
            double archWave = Math.Abs(Math.Sin(u * Math.PI * 2.0));
            double archCut = 0.34 * Math.Pow(archWave, 0.72);
            double stoneDepth = (thickness * 1.48 - archCut) * corbelTaper;
            return topY - Math.Max(0.22, stoneDepth);
        }

        float EdgeAlpha(double u)
        {
            double edge = Math.Min(u, 1.0 - u);
            return (float)Math.Clamp(edge / 0.045, 0.18, 1.0);
        }

        float zb = (float)zBack;
        float zf = (float)zFront;
        float zBevel = zf + 0.07f;

        for (int i = 0; i < segs; i++)
        {
            double u0 = (double)i / segs;
            double u1 = (double)(i + 1) / segs;
            float lx = (float)(x0 + len * u0), rx = (float)(x0 + len * u1);
            float yt0 = (float)TopProfile(u0), yt1 = (float)TopProfile(u1);
            float yb0 = (float)BottomProfile(u0), yb1 = (float)BottomProfile(u1);
            float ym0 = yt0 + (yb0 - yt0) * 0.38f;
            float ym1 = yt1 + (yb1 - yt1) * 0.38f;

            float a0 = EdgeAlpha(u0), a1 = EdgeAlpha(u1);
            Color cTopB0 = new(0.16f, 1.0f, 0.0f, a0), cTopB1 = new(0.16f, 1.0f, 0.0f, a1);
            Color cTopF0 = new(0.0f, 1.0f, 0.0f, a0), cTopF1 = new(0.0f, 1.0f, 0.0f, a1);
            Color cLip0 = new(0.28f, 0.42f, 0.0f, a0), cLip1 = new(0.28f, 0.42f, 0.0f, a1);
            Color cCore0 = new(0.82f, 0.0f, 0.0f, a0), cCore1 = new(0.82f, 0.0f, 0.0f, a1);
            Color cArch0 = new(0.96f, 0.0f, 0.0f, a0 * 0.65f), cArch1 = new(0.96f, 0.0f, 0.0f, a1 * 0.65f);

            // Walkable wet top deck
            Quad(new Vector3(lx, yt0, zb), cTopB0, new Vector3(rx, yt1, zb), cTopB1,
                 new Vector3(rx, yt1, zf), cTopF1, new Vector3(lx, yt0, zf), cTopF0);

            // Curved upper stone molding chamfer
            Quad(new Vector3(lx, yt0, zf), cTopF0, new Vector3(rx, yt1, zf), cTopF1,
                 new Vector3(rx, ym1, zBevel), cLip1, new Vector3(lx, ym0, zBevel), cLip0);

            // Arched vaulted underside stone belly (deep AO darkening toward inner arch)
            Quad(new Vector3(lx, ym0, zBevel), cLip0, new Vector3(rx, ym1, zBevel), cLip1,
                 new Vector3(rx, yb1, zf - 0.04f), cCore1, new Vector3(lx, yb0, zf - 0.04f), cCore0);

            // Recessed shadowed stone soffit fading softly under the arch curve
            Quad(new Vector3(lx, yb0, zf - 0.04f), cCore0, new Vector3(rx, yb1, zf - 0.04f), cCore1,
                 new Vector3(rx, yb1 - 0.14f, zb + 0.15f), cArch1, new Vector3(lx, yb0 - 0.14f, zb + 0.15f), cArch0);
        }

        return st.Commit();
    }

    /// <summary>
    /// Builds a PolygonEdgeRibbon2d-compatible continuous trim strip with arc-length UVs,
    /// smooth tapered feathered end-caps on floating ledges, and optional arch-following curvature.
    /// </summary>
    public static ArrayMesh BuildHorizontalRibbon(
        double x0, double x1, double yBottom, double yTop, double z,
        double metersPerRepeat = 5.4, bool taperEnds = false, bool followGothicArch = false)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        double totalLen = x1 - x0;
        int segs = Math.Max(taperEnds ? 18 : 6, (int)Math.Ceiling(totalLen / 0.55));
        double h = yTop - yBottom;

        for (int i = 0; i < segs; i++)
        {
            double t0 = (double)i / segs, t1 = (double)(i + 1) / segs;
            float lx = (float)(x0 + totalLen * t0), rx = (float)(x0 + totalLen * t1);
            float u0 = (float)(totalLen * t0 / metersPerRepeat);
            float u1 = (float)(totalLen * t1 / metersPerRepeat);

            float AlphaAt(double t)
            {
                if (!taperEnds) return 1.0f;
                double edge = Math.Min(t, 1.0 - t);
                return (float)Math.Clamp(edge / 0.10, 0.0, 1.0);
            }

            double OffsetY(double t)
            {
                double off = 0.0;
                if (taperEnds)
                {
                    double edge = Math.Min(t, 1.0 - t);
                    double s = Math.Clamp(edge / 0.09, 0.0, 1.0);
                    off -= (1.0 - s * s * (3.0 - 2.0 * s)) * 0.18;
                }
                if (followGothicArch)
                {
                    double env = Math.Sin(Math.Clamp(t, 0.0, 1.0) * Math.PI);
                    double archWave = Math.Abs(Math.Sin(t * Math.PI * 2.0));
                    off += (0.20 * Math.Pow(archWave, 0.72) - 0.14) * Math.Pow(Math.Max(0.0, env), 0.45);
                }
                return off;
            }

            float yt0 = (float)(yTop + OffsetY(t0)), yt1 = (float)(yTop + OffsetY(t1));
            float yb0 = (float)(yt0 - h), yb1 = (float)(yt1 - h);

            Color c0 = new(1, 1, 1, AlphaAt(t0));
            Color c1 = new(1, 1, 1, AlphaAt(t1));

            Vector3 tl = new(lx, yt0, (float)z);
            Vector3 tr = new(rx, yt1, (float)z);
            Vector3 br = new(rx, yb1, (float)z);
            Vector3 bl = new(lx, yb0, (float)z);

            st.SetColor(c0); st.SetUV(new Vector2(u0, 0)); st.AddVertex(tl);
            st.SetColor(c1); st.SetUV(new Vector2(u1, 0)); st.AddVertex(tr);
            st.SetColor(c1); st.SetUV(new Vector2(u1, 1)); st.AddVertex(br);
            st.SetColor(c0); st.SetUV(new Vector2(u0, 0)); st.AddVertex(tl);
            st.SetColor(c1); st.SetUV(new Vector2(u1, 1)); st.AddVertex(br);
            st.SetColor(c0); st.SetUV(new Vector2(u0, 1)); st.AddVertex(bl);
        }
        return st.Commit();
    }

    /// <summary>
    /// Builds a SoftVisibility2d directional volumetric god-ray shaft pouring diagonally from a Gothic window.
    /// </summary>
    public static ArrayMesh BuildGodRayShaft(double topCenterX, double topY, double topWidth, double bottomShiftX, double lengthY, double bottomWidth, double z)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        Vector3 tl = new((float)(topCenterX - topWidth * 0.5), (float)topY, (float)z);
        Vector3 tr = new((float)(topCenterX + topWidth * 0.5), (float)topY, (float)z);
        Vector3 br = new((float)(topCenterX + bottomShiftX + bottomWidth * 0.5), (float)(topY - lengthY), (float)z);
        Vector3 bl = new((float)(topCenterX + bottomShiftX - bottomWidth * 0.5), (float)(topY - lengthY), (float)z);

        Color c = Colors.White;
        st.SetColor(c); st.SetUV(new Vector2(0, 0)); st.AddVertex(tl);
        st.SetColor(c); st.SetUV(new Vector2(1, 0)); st.AddVertex(tr);
        st.SetColor(c); st.SetUV(new Vector2(1, 1)); st.AddVertex(br);
        st.SetColor(c); st.SetUV(new Vector2(0, 0)); st.AddVertex(tl);
        st.SetColor(c); st.SetUV(new Vector2(1, 1)); st.AddVertex(br);
        st.SetColor(c); st.SetUV(new Vector2(0, 1)); st.AddVertex(bl);
        return st.Commit();
    }

    /// <summary>
    /// Builds a subdivided 2D parallax / foliage mesh carrying CageWeights2d-compatible wind weights in COLOR.r.
    /// </summary>
    public static ArrayMesh BuildParallaxCard(double width, double height, bool pivotBottom = true, bool pinTopForSway = false, int subdivX = 1, int subdivY = 1)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        double y0 = pivotBottom ? 0.0 : -height * 0.5;
        double y1 = y0 + height;
        double x0 = -width * 0.5;

        for (int ix = 0; ix < subdivX; ix++)
        {
            for (int iy = 0; iy < subdivY; iy++)
            {
                float u0 = (float)ix / subdivX, u1 = (float)(ix + 1) / subdivX;
                float v0 = (float)iy / subdivY, v1 = (float)(iy + 1) / subdivY;
                float lx = (float)(x0 + width * u0), rx = (float)(x0 + width * u1);
                float ty = (float)(y1 - height * v0), by = (float)(y1 - height * v1);

                float wTop = pinTopForSway ? v0 * v0 : (1f - v0) * (1f - v0);
                float wBot = pinTopForSway ? v1 * v1 : (1f - v1) * (1f - v1);
                Color cTop = new(wTop, 0, 0, 1);
                Color cBot = new(wBot, 0, 0, 1);

                st.SetColor(cTop); st.SetUV(new Vector2(u0, v0)); st.AddVertex(new Vector3(lx, ty, 0));
                st.SetColor(cTop); st.SetUV(new Vector2(u1, v0)); st.AddVertex(new Vector3(rx, ty, 0));
                st.SetColor(cBot); st.SetUV(new Vector2(u1, v1)); st.AddVertex(new Vector3(rx, by, 0));

                st.SetColor(cTop); st.SetUV(new Vector2(u0, v0)); st.AddVertex(new Vector3(lx, ty, 0));
                st.SetColor(cBot); st.SetUV(new Vector2(u1, v1)); st.AddVertex(new Vector3(rx, by, 0));
                st.SetColor(cBot); st.SetUV(new Vector2(u0, v1)); st.AddVertex(new Vector3(lx, by, 0));
            }
        }
        return st.Commit();
    }
}
