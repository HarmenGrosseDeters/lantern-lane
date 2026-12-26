using Godot;
using g3;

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
    /// Builds a beveled 2.5D terrain block with PolygonGradient2d-compatible interior depth AO
    /// and a soft FeatheredSkirt2d fade along deep undersides.
    /// </summary>
    public static ArrayMesh BuildTerrainBlock(double x0, double x1, double topY, double thickness, double zBack = -1.6, double zFront = 0.55)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        double botY = topY - thickness;
        double rimDrop = Math.Min(0.42, thickness * 0.45);
        int segsX = Math.Max(4, (int)Math.Ceiling((x1 - x0) / 1.5));

        void Quad(Vector3 a, Color ca, Vector3 b, Color cb, Vector3 c, Color cc, Vector3 d, Color cd)
        {
            st.SetColor(ca); st.SetUV(new Vector2(a.X, a.Y)); st.AddVertex(a);
            st.SetColor(cb); st.SetUV(new Vector2(b.X, b.Y)); st.AddVertex(b);
            st.SetColor(cc); st.SetUV(new Vector2(c.X, c.Y)); st.AddVertex(c);
            st.SetColor(ca); st.SetUV(new Vector2(a.X, a.Y)); st.AddVertex(a);
            st.SetColor(cc); st.SetUV(new Vector2(c.X, c.Y)); st.AddVertex(c);
            st.SetColor(cd); st.SetUV(new Vector2(d.X, d.Y)); st.AddVertex(d);
        }

        // 1. Walkable beveled top surface (visible in 30 deg perspective camera! COLOR.r = 0 rim, COLOR.g = 1 upward)
        Color cTopBack = new(0.10f, 1.0f, 0.0f, 1.0f);
        Color cTopFront = new(0.0f, 1.0f, 0.0f, 1.0f);
        for (int i = 0; i < segsX; i++)
        {
            float lx = (float)(x0 + (x1 - x0) * i / segsX);
            float rx = (float)(x0 + (x1 - x0) * (i + 1) / segsX);
            Quad(
                new Vector3(lx, (float)topY, (float)zBack), cTopBack,
                new Vector3(rx, (float)topY, (float)zBack), cTopBack,
                new Vector3(rx, (float)topY, (float)zFront), cTopFront,
                new Vector3(lx, (float)topY, (float)zFront), cTopFront);
        }

        // 2. Curved bevel rim lip (PolygonRoofGenerator-style rounded stone chamfer)
        Color cLip = new(0.18f, 0.55f, 0.0f, 1.0f);
        Color cDeep = new(0.85f, 0.0f, 0.0f, 1.0f);
        Color cFade = new(1.0f, 0.0f, 0.0f, 0.0f);
        for (int i = 0; i < segsX; i++)
        {
            float lx = (float)(x0 + (x1 - x0) * i / segsX);
            float rx = (float)(x0 + (x1 - x0) * (i + 1) / segsX);
            float yTop = (float)topY;
            float yMid = (float)(topY - rimDrop);
            float yBot = (float)botY;
            float zf = (float)zFront;
            float zBevel = zf + 0.08f;

            // Upper bevel band
            Quad(new Vector3(lx, yTop, zf), cTopFront, new Vector3(rx, yTop, zf), cTopFront,
                 new Vector3(rx, yMid, zBevel), cLip, new Vector3(lx, yMid, zBevel), cLip);
            // Main inner cut-stone face (PolygonGradient2d depth 0.18 -> 0.85)
            Quad(new Vector3(lx, yMid, zBevel), cLip, new Vector3(rx, yMid, zBevel), cLip,
                 new Vector3(rx, yBot, zBevel), cDeep, new Vector3(lx, yBot, zBevel), cDeep);
            // FeatheredSkirt2d soft fade skirt below solid floor
            if (thickness > 1.5)
            {
                Quad(new Vector3(lx, yBot, zBevel), cDeep, new Vector3(rx, yBot, zBevel), cDeep,
                     new Vector3(rx, yBot - 1.2f, zBevel), cFade, new Vector3(lx, yBot - 1.2f, zBevel), cFade);
            }
        }

        return st.Commit();
    }

    /// <summary>
    /// Builds a PolygonEdgeRibbon2d-compatible continuous horizontal trim strip with arc-length UVs.
    /// </summary>
    public static ArrayMesh BuildHorizontalRibbon(double x0, double x1, double yBottom, double yTop, double z, double metersPerRepeat = 6.2)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        int segs = Math.Max(2, (int)Math.Ceiling((x1 - x0) / 1.5));
        double totalLen = x1 - x0;
        for (int i = 0; i < segs; i++)
        {
            double t0 = (double)i / segs, t1 = (double)(i + 1) / segs;
            float lx = (float)(x0 + totalLen * t0), rx = (float)(x0 + totalLen * t1);
            float u0 = (float)(totalLen * t0 / metersPerRepeat);
            float u1 = (float)(totalLen * t1 / metersPerRepeat);

            // Soft end-cap fade at the very start/end of floating balcony strips
            float a0 = i == 0 ? 0.85f : 1.0f;
            float a1 = i == segs - 1 ? 0.85f : 1.0f;
            Color c0 = new(1, 1, 1, a0), c1 = new(1, 1, 1, a1);

            Vector3 tl = new(lx, (float)yTop, (float)z);
            Vector3 tr = new(rx, (float)yTop, (float)z);
            Vector3 br = new(rx, (float)yBottom, (float)z);
            Vector3 bl = new(lx, (float)yBottom, (float)z);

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
