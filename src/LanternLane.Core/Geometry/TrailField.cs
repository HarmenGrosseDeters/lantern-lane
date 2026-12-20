using g3;

namespace LanternLane.Core.Geometry;

public sealed record ColdCell(double X, double Y, double HalfSize, double Intensity);

/// <summary>
/// Wall-damped EMF and temperature distance field built on geometry3Sharp's DenseGrid2f.
/// Ghost movement leaves trail heat; relaxation propagates through open space with mild decay
/// and across walls/barred doors with a strong damping factor.
/// </summary>
public sealed class TrailField
{
    public double WorldWidth { get; }
    public double WorldHeight { get; }
    public double CellSize { get; }
    public int Ni { get; }
    public int Nj { get; }

    public double OpenDecay { get; set; } = 0.87;
    public double WallDamping { get; set; } = 0.36;
    public double HeatDecayPerSecond { get; set; } = 0.08;

    private readonly DenseGrid2f trailHeat;
    private readonly DenseGrid2f propagated;
    private readonly DenseGrid2f scratch;
    private readonly bool[] blocked;

    public DenseGrid2f Field => propagated;

    public TrailField(double worldWidth, double worldHeight, double cellSize = 0.5)
    {
        WorldWidth = worldWidth;
        WorldHeight = worldHeight;
        CellSize = cellSize;
        Ni = Math.Max(4, (int)Math.Ceiling(worldWidth / cellSize));
        Nj = Math.Max(4, (int)Math.Ceiling(worldHeight / cellSize));

        trailHeat = new DenseGrid2f(Ni, Nj, 0f);
        propagated = new DenseGrid2f(Ni, Nj, 0f);
        scratch = new DenseGrid2f(Ni, Nj, 0f);
        blocked = new bool[Ni * Nj];
    }

    public void UpdateWallMask(IReadOnlyList<Polygon2d> wallPolygons)
    {
        for (int j = 0; j < Nj; j++)
        {
            double y = (j + 0.5) * CellSize;
            for (int i = 0; i < Ni; i++)
            {
                double x = (i + 0.5) * CellSize;
                var pt = new Vector2d(x, y);
                bool hit = false;
                for (int p = 0; p < wallPolygons.Count; p++)
                {
                    if (wallPolygons[p].Contains(pt))
                    {
                        hit = true;
                        break;
                    }
                }
                blocked[i + Ni * j] = hit;
            }
        }
    }

    public void Reset()
    {
        trailHeat.clear();
        propagated.clear();
        scratch.clear();
    }

    public void DepositTrail(Vector2d pos, double amount = 1.0)
    {
        if (!TryCell(pos, out int i, out int j))
            return;
        float cur = trailHeat[i, j];
        trailHeat[i, j] = Math.Clamp(Math.Max(cur, (float)amount), 0f, 1.5f);
    }

    /// <summary>
    /// Decays trail heat and propagates a wall-damped distance field from both the ghost's live position
    /// and its fading trail (plus optional subtle secret-wall EMF beacons).
    /// </summary>
    public void Update(
        Vector2d ghostPos,
        double dt,
        double ghostStrength = 1.0,
        IReadOnlyList<Vector2d>? secretBeacons = null)
    {
        float decay = (float)Math.Exp(-HeatDecayPerSecond * Math.Max(0.0, dt));
        for (int k = 0; k < trailHeat.size; k++)
            trailHeat[k] *= decay;

        DepositTrail(ghostPos, ghostStrength);

        // Seed propagated buffer with trail heat + live ghost peak + subtle secret wall hum.
        for (int k = 0; k < propagated.size; k++)
            propagated[k] = trailHeat[k];

        if (TryCell(ghostPos, out int gi, out int gj))
            propagated[gi, gj] = Math.Max(propagated[gi, gj], (float)ghostStrength);

        if (secretBeacons != null)
        {
            foreach (var b in secretBeacons)
            {
                if (TryCell(b, out int bi, out int bj))
                    propagated[bi, bj] = Math.Max(propagated[bi, bj], 0.58f);
            }
        }

        // Iterative max-attenuation relaxation (8 passes covers ~4m clearly while staying < 0.1ms).
        float openD = (float)OpenDecay;
        float wallD = (float)WallDamping;
        for (int pass = 0; pass < 8; pass++)
        {
            scratch.copy(propagated);
            for (int j = 0; j < Nj; j++)
            {
                for (int i = 0; i < Ni; i++)
                {
                    int idx = i + Ni * j;
                    float best = propagated[idx];
                    float atten = blocked[idx] ? wallD : openD;

                    if (i > 0) best = Math.Max(best, propagated[idx - 1] * atten);
                    if (i + 1 < Ni) best = Math.Max(best, propagated[idx + 1] * atten);
                    if (j > 0) best = Math.Max(best, propagated[idx - Ni] * atten);
                    if (j + 1 < Nj) best = Math.Max(best, propagated[idx + Ni] * atten);

                    scratch[idx] = best;
                }
            }
            propagated.swap(scratch);
        }
    }

    public float SampleField(Vector2d pos)
    {
        if (!TryCell(pos, out int i, out int j))
            return 0f;
        return propagated[i, j];
    }

    /// <summary>
    /// Converts the damped trail field at <paramref name="pos"/> to an EMF reading (0..5 bars).
    /// Non-EMF-5 ghosts cap at level 4 so Level 5 stays a reliable deduction clue!
    /// </summary>
    public int SampleEmfLevel(Vector2d pos, bool ghostHasEmf5Clue)
    {
        float v = SampleField(pos);
        int raw = v >= 0.78f ? 5 : v >= 0.55f ? 4 : v >= 0.36f ? 3 : v >= 0.20f ? 2 : v >= 0.08f ? 1 : 0;
        if (raw == 5 && !ghostHasEmf5Clue)
            return 4;
        return raw;
    }

    /// <summary>
    /// Converts the damped trail field at <paramref name="pos"/> to room temperature in Celsius.
    /// Ghosts with the FreezingBreath clue drop cold zones below 0°C (triggering visible breath puffs).
    /// </summary>
    public double SampleTemperatureC(Vector2d pos, bool ghostHasFreezingClue)
    {
        float v = Math.Clamp(SampleField(pos), 0f, 1f);
        double drop = ghostHasFreezingClue ? 21.5 : 10.5;
        return Math.Round(18.0 - v * drop, 1);
    }

    public List<ColdCell> CollectColdCells(double minIntensity = 0.32)
    {
        var cells = new List<ColdCell>();
        double half = CellSize * 0.5;
        for (int j = 0; j < Nj; j++)
        {
            double y = (j + 0.5) * CellSize;
            for (int i = 0; i < Ni; i++)
            {
                int idx = i + Ni * j;
                if (blocked[idx]) continue;
                float v = propagated[idx];
                if (v >= minIntensity)
                    cells.Add(new ColdCell((i + 0.5) * CellSize, y, half, Math.Min(1.0, v)));
            }
        }
        return cells;
    }

    private bool TryCell(Vector2d pos, out int i, out int j)
    {
        i = (int)Math.Floor(pos.x / CellSize);
        j = (int)Math.Floor(pos.y / CellSize);
        return i >= 0 && i < Ni && j >= 0 && j < Nj;
    }
}
