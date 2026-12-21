using g3;

namespace LanternLane.Poly.Core;

/// <summary>Material index matching WebGL2 texture binding slots.</summary>
public enum PolyMaterial
{
    Stone = 0,
    Ectoplasm = 1,
    Glass = 2,
    Wood = 3,
    Ice = 4,
    SkinLighter = 5,
    SkinDustwick = 6,
    SolidGold = 7,
    SkinHushmire = 8,
    SkinFrostbell = 9,
    Mist = 10
}

public enum PolyAct
{
    Dustwick = 0,
    Hushmire = 1,
    Frostbell = 2
}

public readonly record struct PolyInput(
    double MoveX,
    bool JumpHeld,
    bool JumpPressed,
    bool DashPressed,
    bool PulsePressed,
    bool CutPressed = false,
    bool ShatterPressed = false);

public readonly record struct BoundaryEdge2d(int A, int B, bool IsCutEdge);

/// <summary>
/// A 2D polygonal mesh whose shape IS both collision AND rendered geometry.
/// World-space materials compute UVs from position / tileSize; skinned characters store fixed RestUvs.
/// </summary>
public sealed class PolyMesh2d
{
    public int Id { get; init; }
    public PolyMaterial Material { get; init; }
    public bool WorldSpaceUv { get; init; }
    public double TileSize { get; init; } = 3.0;
    public bool IsDestructible { get; init; }
    public bool HasRimGlow { get; init; }

    public Vector2d[] RestPositions = Array.Empty<Vector2d>();
    public Vector2d[] Positions = Array.Empty<Vector2d>();
    public Vector2d[] RestUvs = Array.Empty<Vector2d>();
    public Index3i[] Triangles = Array.Empty<Index3i>();
    public BoundaryEdge2d[] BoundaryEdges = Array.Empty<BoundaryEdge2d>();
    public ConstrainedMesh2? SourceTriangulation;

    public double SignedArea()
    {
        double sum = 0.0;
        for (int i = 0; i < Triangles.Length; i++)
        {
            var t = Triangles[i];
            sum += TriSignedArea(Positions[t.a], Positions[t.b], Positions[t.c]);
        }
        return sum;
    }

    public double RestSignedArea()
    {
        double sum = 0.0;
        for (int i = 0; i < Triangles.Length; i++)
        {
            var t = Triangles[i];
            sum += TriSignedArea(RestPositions[t.a], RestPositions[t.b], RestPositions[t.c]);
        }
        return sum;
    }

    public int CountFlippedTriangles()
    {
        int flipped = 0;
        for (int i = 0; i < Triangles.Length; i++)
        {
            var t = Triangles[i];
            if (TriSignedArea(Positions[t.a], Positions[t.b], Positions[t.c]) <= 0.0)
                flipped++;
        }
        return flipped;
    }

    public bool AllFinite()
    {
        for (int i = 0; i < Positions.Length; i++)
            if (!double.IsFinite(Positions[i].x) || !double.IsFinite(Positions[i].y))
                return false;
        return true;
    }

    public AxisAlignedBox2d ComputeBounds()
    {
        var box = AxisAlignedBox2d.Empty;
        for (int i = 0; i < Positions.Length; i++) box.Contain(Positions[i]);
        return box;
    }

    public static double TriSignedArea(Vector2d a, Vector2d b, Vector2d c) =>
        0.5 * ((b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x));
}

public sealed record CutOracleResult(
    bool Ok,
    double AreaBefore,
    double AreaAfter,
    double AreaRemoved,
    double RelativeAreaError,
    int FlippedTriangles,
    bool TriangulationsValid,
    bool RestAreaMonotone,
    bool UvContinuous,
    string? Failure);

public sealed record PolyCutResult(
    List<PolyMesh2d> Pieces,
    double AreaRemoved,
    CutOracleResult Oracle);

public sealed record PolySfxEvent(string Kind, double Param = 0.0);

public sealed record OracleReport(
    int CutsPerformed,
    double LastCutRelErr,
    bool AllCutsOk,
    bool GlassShattered,
    int GlassShards,
    double ShatterRelErr,
    bool ShatterOk,
    int TotalFlippedTriangles,
    int SoftBlobCount,
    double MaxBlobAreaDriftPct,
    bool BlobsOk,
    int BroadphaseChecks,
    bool BroadphaseOk,
    bool AllFinite,
    string StateHashHex,
    string? FirstViolation,
    double MvcCanaryErr = 0.0,
    int VisTris = 0,
    double VisArea = 0.0,
    double MistCoveragePct = 0.0,
    int SealCells = 0,
    int BeamBounces = 0);
