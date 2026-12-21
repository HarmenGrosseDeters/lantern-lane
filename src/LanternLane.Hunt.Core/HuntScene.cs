using System.Diagnostics;
using g3;
using LanternLane.Core.Geometry;

namespace LanternLane.Hunt.Core;

/// <summary>
/// Step 0 iPad measurement probe for the side-view ghost hunt game.
/// Holds one lantern, three blocking furniture polygons, a moving ghost,
/// and computes the live visibility polygon using <see cref="VisibilityPolygon2d"/> from LanternLane.Core.
/// Packs the full frame into a single pre-allocated little-endian float32 binary block (zero JSON).
/// </summary>
public sealed class HuntScene
{
    public const double WorldWidth = 1280.0;
    public const double WorldHeight = 720.0;
    public const double LanternX = 210.0;
    public const double LanternY = 470.0;
    public const double BeamMaxRange = 1280.0;
    public const double BeamHalfAngleRad = 0.44; // ~50° full beam cone
    public const double LanternAuraRadius = 64.0;
    public const float BinaryMagic = 1.0f;
    public const int HeaderFloatCount = 13;

    public double AimAngleRad { get; private set; } = -0.14;
    public double GhostX { get; private set; } = 860.0;
    public double GhostY { get; private set; } = 320.0;
    public double GhostFacing { get; private set; } = -1.0;
    public double Time { get; private set; }
    public int FrameSeq { get; private set; }
    public double LastStepMs { get; private set; }

    public IReadOnlyList<Polygon2d> Furniture { get; }
    public Polygon2d CurrentVisibility { get; private set; } = new();

    private readonly Polygon2d[] furnitureArray;
    private readonly Polygon2d[] emptyHidingSpots = Array.Empty<Polygon2d>();
    private readonly List<Polygon2d> roomAndFurnitureOccluders;
    private float[] scratchFloats = new float[2048];
    private byte[] scratchBytes = new byte[2048 * 4];

    public HuntScene()
    {
        // Three side-view Victorian library furniture silhouettes (CCW in Y-down screen-world coordinates).
        furnitureArray =
        [
            // 1. Reading desk / table (left-mid foreground)
            MakeRect(420, 505, 585, 650),
            // 2. Tall bookcase / library pillar (center)
            MakeRect(695, 290, 775, 650),
            // 3. High-back winged armchair / cabinet (right)
            MakeRect(945, 445, 1080, 650)
        ];
        Furniture = furnitureArray;
        roomAndFurnitureOccluders = new List<Polygon2d>(furnitureArray.Length);
        roomAndFurnitureOccluders.AddRange(furnitureArray);

        RecomputeVisibility();
    }

    private static Polygon2d MakeRect(double minX, double minY, double maxX, double maxY) =>
        new(
        [
            new Vector2d(minX, minY),
            new Vector2d(maxX, minY),
            new Vector2d(maxX, maxY),
            new Vector2d(minX, maxY)
        ]);

    /// <summary>Updates lantern aim direction from a world-space drag/pointer position.</summary>
    public void SetAimPoint(double worldX, double worldY)
    {
        if (!double.IsFinite(worldX) || !double.IsFinite(worldY)) return;
        double dx = worldX - LanternX;
        double dy = worldY - LanternY;
        if (dx * dx + dy * dy < 4.0) return;
        AimAngleRad = Math.Atan2(dy, dx);
    }

    /// <summary>Advances the moving ghost and recomputes the occluded lantern visibility polygon.</summary>
    public void Step(double dtSeconds)
    {
        long t0 = Stopwatch.GetTimestamp();

        double dt = double.IsFinite(dtSeconds) ? Math.Clamp(dtSeconds, 0.0, 0.05) : 0.0;
        Time += dt;
        FrameSeq++;

        double prevX = GhostX;
        // Smooth figure-eight sweep through the library (including behind the furniture).
        GhostX = 760.0 + Math.Sin(Time * 0.62) * 330.0;
        GhostY = 335.0 + Math.Sin(Time * 1.24) * 145.0;
        double vx = GhostX - prevX;
        if (Math.Abs(vx) > 0.01) GhostFacing = vx >= 0 ? 1.0 : -1.0;

        RecomputeVisibility();

        LastStepMs = (Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency;
    }

    private void RecomputeVisibility()
    {
        var fwd = new Vector2d(Math.Cos(AimAngleRad), Math.Sin(AimAngleRad));
        var polys = VisibilityPolygon2d.ComputeDirectionalWithHidingCutouts(
            new Vector2d(LanternX, LanternY),
            fwd,
            roomAndFurnitureOccluders,
            emptyHidingSpots,
            BeamMaxRange,
            BeamHalfAngleRad,
            LanternAuraRadius);

        if (polys.Count > 0 && polys[0].Outer.VertexCount >= 3)
        {
            // Keep the largest polygon (the connected lantern light fan + aura).
            var best = polys[0].Outer;
            double bestArea = Math.Abs(best.SignedArea);
            for (int i = 1; i < polys.Count; i++)
            {
                var cand = polys[i].Outer;
                double a = Math.Abs(cand.SignedArea);
                if (a > bestArea) { bestArea = a; best = cand; }
            }
            CurrentVisibility = best;
        }
        else
        {
            CurrentVisibility = new Polygon2d();
        }
    }

    /// <summary>
    /// Packs the complete frame state into a single contiguous little-endian float32 byte block.
    /// Returns an <see cref="ArraySegment{T}"/> referencing an internal reusable buffer (zero per-frame allocations).
    /// Layout:
    ///   [0] magic (1.0)  [1] frameSeq  [2] worldW  [3] worldH
    ///   [4] lanternX     [5] lanternY  [6] aimAngleRad
    ///   [7] ghostX       [8] ghostY    [9] ghostFacing
    ///   [10] lastStepMs  [11] furnitureCount  [12] visVertexCount
    ///   Followed by each furniture poly: [vertCount, x0, y0, ...],
    ///   Followed by visibility poly vertices: [x0, y0, ...].
    /// </summary>
    public ArraySegment<byte> PackBinaryFrame()
    {
        int furnFloats = 0;
        for (int i = 0; i < furnitureArray.Length; i++)
            furnFloats += 1 + furnitureArray[i].VertexCount * 2;

        int visCount = CurrentVisibility.VertexCount;
        int totalFloats = HeaderFloatCount + furnFloats + visCount * 2;
        int totalBytes = totalFloats * sizeof(float);

        if (scratchFloats.Length < totalFloats)
        {
            int cap = Math.Max(totalFloats, scratchFloats.Length * 2);
            scratchFloats = new float[cap];
            scratchBytes = new byte[cap * sizeof(float)];
        }

        int k = 0;
        scratchFloats[k++] = BinaryMagic;
        scratchFloats[k++] = FrameSeq;
        scratchFloats[k++] = (float)WorldWidth;
        scratchFloats[k++] = (float)WorldHeight;
        scratchFloats[k++] = (float)LanternX;
        scratchFloats[k++] = (float)LanternY;
        scratchFloats[k++] = (float)AimAngleRad;
        scratchFloats[k++] = (float)GhostX;
        scratchFloats[k++] = (float)GhostY;
        scratchFloats[k++] = (float)GhostFacing;
        scratchFloats[k++] = (float)LastStepMs;
        scratchFloats[k++] = furnitureArray.Length;
        scratchFloats[k++] = visCount;

        for (int i = 0; i < furnitureArray.Length; i++)
        {
            var poly = furnitureArray[i];
            scratchFloats[k++] = poly.VertexCount;
            for (int v = 0; v < poly.VertexCount; v++)
            {
                var p = poly[v];
                scratchFloats[k++] = (float)p.x;
                scratchFloats[k++] = (float)p.y;
            }
        }

        for (int v = 0; v < visCount; v++)
        {
            var p = CurrentVisibility[v];
            scratchFloats[k++] = (float)p.x;
            scratchFloats[k++] = (float)p.y;
        }

        Buffer.BlockCopy(scratchFloats, 0, scratchBytes, 0, totalBytes);
        return new ArraySegment<byte>(scratchBytes, 0, totalBytes);
    }
}
