using g3;

namespace LanternLane.Vigil.Core.AlpineSiege;

/// <summary>
/// Steep-slope stable alpine water + downhill viscous boiling pitch + glacial ice solver
/// matched to the 640x640 m <see cref="AlpineTerrain"/> grid.
/// </summary>
public sealed class AlpineFluids
{
    public const int GridSize = AlpineTerrain.Cells; // 128x128
    public const double MaxFlowSpeed = 26.0;
    public const double SluiceDurationSeconds = 7.5;
    public const double SluiceCooldownSeconds = 11.0;

    private readonly AlpineTerrain terrain;
    public readonly double[,] WaterDepth = new double[GridSize, GridSize];
    public readonly double[,] VelX = new double[GridSize, GridSize];
    public readonly double[,] VelY = new double[GridSize, GridSize];
    public readonly double[,] PitchDepth = new double[GridSize, GridSize];
    public readonly double[,] FireTimer = new double[GridSize, GridSize];
    public readonly double[,] IceTimer = new double[GridSize, GridSize];

    private const int GridCount = GridSize * GridSize;
    private const int GridBytes = GridCount * sizeof(double);
    private readonly double[] cachedBed = new double[GridCount];
    private int cachedTerrainVersion = -1;
    private double[] wCur = new double[GridCount];
    private double[] wNext = new double[GridCount];
    private double[] pCur = new double[GridCount];
    private double[] pNext = new double[GridCount];
    private double[] fCur = new double[GridCount];
    private double[] fNext = new double[GridCount];
    private double[] vxCur = new double[GridCount];
    private double[] vxNext = new double[GridCount];
    private double[] vyCur = new double[GridCount];
    private double[] vyNext = new double[GridCount];
    private readonly double[] iceFlat = new double[GridCount];

    public double WestSluiceTimer { get; private set; }
    public double EastSluiceTimer { get; private set; }
    public double WestSluiceCooldown { get; private set; }
    public double EastSluiceCooldown { get; private set; }
    public bool MainDamBreached { get; private set; }
    public bool ApplyIceOnCascades { get; set; }
    public bool OilOnWaterfallEnabled { get; set; }
    public double SnowmeltMultiplier { get; set; } = 1.0;
    public double PitchEvapMultiplier { get; set; } = 1.0;
    public int SluicesOpened { get; private set; }
    public int BurningWaterCells { get; private set; }

    public double InitialReservoirVolume { get; private set; }

    public AlpineFluids(AlpineTerrain terrain)
    {
        this.terrain = terrain;
        SeedReservoir(1.0);
        InitialReservoirVolume = ReservoirVolume();
        SeedChasmRiver();
    }

    public static double CellCenter(int i) => -AlpineTerrain.HalfExtent + (i + 0.5) * AlpineTerrain.CellSize;

    public static int WorldToCell(double coord) =>
        Math.Clamp((int)Math.Floor((coord + AlpineTerrain.HalfExtent) / AlpineTerrain.CellSize), 0, GridSize - 1);

    private double CellGround(int ix, int iy) =>
        0.25 * (terrain.Effective(ix, iy) + terrain.Effective(ix + 1, iy) +
                terrain.Effective(ix, iy + 1) + terrain.Effective(ix + 1, iy + 1));

    private void SeedReservoir(double fillFraction)
    {
        double targetSurface = AlpineTerrain.ReservoirBedZ + (AlpineTerrain.ReservoirWaterZ - AlpineTerrain.ReservoirBedZ) * fillFraction;
        for (int iy = 0; iy < GridSize; iy++)
        {
            double y = CellCenter(iy);
            if (y < 227.0 || y > 308.0) continue;
            for (int ix = 0; ix < GridSize; ix++)
            {
                double x = CellCenter(ix);
                if (Math.Abs(x) > 118.0) continue;
                double g = CellGround(ix, iy);
                if (g < targetSurface - 0.1)
                    WaterDepth[ix, iy] = Math.Max(WaterDepth[ix, iy], targetSurface - g);
            }
        }
    }

    private void SeedChasmRiver()
    {
        for (int iy = 0; iy < GridSize; iy++)
        {
            double y = CellCenter(iy);
            if (y < -160.0 || y > -142.0) continue;
            for (int ix = 0; ix < GridSize; ix++)
            {
                double x = CellCenter(ix);
                if (Math.Abs(x) > 165.0) continue;
                double d = Math.Abs(y + 151.0);
                if (d < 8.0)
                    WaterDepth[ix, iy] = Math.Max(WaterDepth[ix, iy], 1.15 * (1.0 - d / 8.0));
            }
        }
    }

    public double ReservoirVolume()
    {
        double sum = 0.0;
        for (int iy = 0; iy < GridSize; iy++)
        {
            double y = CellCenter(iy);
            if (y < 227.0 || y > 312.0) continue;
            for (int ix = 0; ix < GridSize; ix++)
                sum += WaterDepth[ix, iy];
        }
        return sum * AlpineTerrain.CellArea;
    }

    public double ReservoirFraction =>
        InitialReservoirVolume > 1e-3 ? Math.Clamp(ReservoirVolume() / InitialReservoirVolume, 0.0, 1.2) : 0.0;

    public bool CanOpenSluice(int side)
    {
        if (MainDamBreached) return false;
        double cd = side == 0 ? WestSluiceCooldown : EastSluiceCooldown;
        return cd <= 0.0 && ReservoirFraction > 0.16;
    }

    public bool OpenSluice(int side)
    {
        if (!CanOpenSluice(side)) return false;
        double cd = SluiceCooldownSeconds / Math.Max(1.0, SnowmeltMultiplier * 0.65);
        if (side == 0)
        {
            WestSluiceTimer = SluiceDurationSeconds;
            WestSluiceCooldown = cd;
        }
        else
        {
            EastSluiceTimer = SluiceDurationSeconds;
            EastSluiceCooldown = cd;
        }
        SluicesOpened++;
        return true;
    }

    public bool BlowMainDam()
    {
        if (MainDamBreached) return false;
        MainDamBreached = true;
        terrain.CarveMainDamBreach();
        WestSluiceTimer = 14.0;
        EastSluiceTimer = 14.0;
        SluicesOpened += 2;
        return true;
    }

    /// <summary>Refills the high glacial lake between waves via snowmelt.</summary>
    public void RefillSnowmeltBetweenWaves(double fractionGain = 0.28)
    {
        if (MainDamBreached) return;
        double addDepth = (AlpineTerrain.ReservoirWaterZ - AlpineTerrain.ReservoirBedZ) * fractionGain * SnowmeltMultiplier;
        for (int iy = 0; iy < GridSize; iy++)
        {
            double y = CellCenter(iy);
            if (y < 230.0 || y > 305.0) continue;
            for (int ix = 0; ix < GridSize; ix++)
            {
                double x = CellCenter(ix);
                if (Math.Abs(x) > 112.0) continue;
                double g = CellGround(ix, iy);
                double maxD = AlpineTerrain.ReservoirWaterZ - g;
                if (maxD > 0.1)
                    WaterDepth[ix, iy] = Math.Min(maxD, WaterDepth[ix, iy] + addDepth * 0.65);
            }
        }
    }

    public void PourPitch(Vector2d worldPos, double depth, double radius, bool igniteImmediately = true)
    {
        double r2 = radius * radius;
        for (int iy = 0; iy < GridSize; iy++)
        {
            double y = CellCenter(iy);
            if (Math.Abs(y - worldPos.y) > radius) continue;
            for (int ix = 0; ix < GridSize; ix++)
            {
                double x = CellCenter(ix);
                double d2 = (x - worldPos.x) * (x - worldPos.x) + (y - worldPos.y) * (y - worldPos.y);
                if (d2 > r2) continue;
                double w = 1.0 - Math.Sqrt(d2) / radius;
                PitchDepth[ix, iy] = Math.Min(3.2, PitchDepth[ix, iy] + depth * w);
                if (igniteImmediately)
                    FireTimer[ix, iy] = Math.Max(FireTimer[ix, iy], 14.5);
            }
        }
    }

    public void IgniteNear(Vector2d worldPos, double radius, double duration = 11.0)
    {
        double r2 = radius * radius;
        for (int iy = 0; iy < GridSize; iy++)
        {
            double y = CellCenter(iy);
            if (Math.Abs(y - worldPos.y) > radius) continue;
            for (int ix = 0; ix < GridSize; ix++)
            {
                double x = CellCenter(ix);
                double d2 = (x - worldPos.x) * (x - worldPos.x) + (y - worldPos.y) * (y - worldPos.y);
                if (d2 <= r2 && (PitchDepth[ix, iy] > 0.04 || (OilOnWaterfallEnabled && WaterDepth[ix, iy] > 0.12)))
                    FireTimer[ix, iy] = Math.Max(FireTimer[ix, iy], duration);
            }
        }
    }

    public double SampleWaterDepth(double x, double y) => WaterDepth[WorldToCell(x), WorldToCell(y)];

    public Vector2d SampleWaterVelocity(double x, double y)
    {
        int ix = WorldToCell(x), iy = WorldToCell(y);
        return new Vector2d(VelX[ix, iy], VelY[ix, iy]);
    }

    public double SamplePitchDepth(double x, double y) => PitchDepth[WorldToCell(x), WorldToCell(y)];
    public double SampleFireTimer(double x, double y) => FireTimer[WorldToCell(x), WorldToCell(y)];
    public double SampleIceTimer(double x, double y) => IceTimer[WorldToCell(x), WorldToCell(y)];

    private void SyncBed()
    {
        if (cachedTerrainVersion == terrain.Version) return;
        for (int ix = 0; ix < GridSize; ix++)
        {
            int rowOff = ix * GridSize;
            for (int iy = 0; iy < GridSize; iy++)
                cachedBed[rowOff + iy] = CellGround(ix, iy);
        }
        cachedTerrainVersion = terrain.Version;
    }

    public void Step(double dt)
    {
        SyncBed();
        WestSluiceCooldown = Math.Max(0.0, WestSluiceCooldown - dt);
        EastSluiceCooldown = Math.Max(0.0, EastSluiceCooldown - dt);

        if (WestSluiceTimer > 0.0)
        {
            WestSluiceTimer = Math.Max(0.0, WestSluiceTimer - dt);
            InjectSluiceTorrent(0, dt);
        }
        if (EastSluiceTimer > 0.0)
        {
            EastSluiceTimer = Math.Max(0.0, EastSluiceTimer - dt);
            InjectSluiceTorrent(1, dt);
        }

        Buffer.BlockCopy(WaterDepth, 0, wCur, 0, GridBytes);
        Buffer.BlockCopy(PitchDepth, 0, pCur, 0, GridBytes);
        Buffer.BlockCopy(FireTimer, 0, fCur, 0, GridBytes);
        Buffer.BlockCopy(IceTimer, 0, iceFlat, 0, GridBytes);
        Buffer.BlockCopy(VelX, 0, vxCur, 0, GridBytes);
        Buffer.BlockCopy(VelY, 0, vyCur, 0, GridBytes);

        // Substep steep-slope flux solver for rock-solid stability across 200 m vertical relief
        int substeps = 2;
        double hdt = dt / substeps;
        for (int s = 0; s < substeps; s++)
            StepFluidSubstepFlat(hdt);

        int burnWater = 0;
        for (int idx = 0; idx < GridCount; idx++)
        {
            if (iceFlat[idx] > 0.0)
                iceFlat[idx] = Math.Max(0.0, iceFlat[idx] - dt);
            if (fCur[idx] > 0.0)
            {
                fCur[idx] = Math.Max(0.0, fCur[idx] - dt);
                if (OilOnWaterfallEnabled && wCur[idx] > 0.14)
                    burnWater++;
            }
        }
        BurningWaterCells = burnWater;

        Buffer.BlockCopy(wCur, 0, WaterDepth, 0, GridBytes);
        Buffer.BlockCopy(pCur, 0, PitchDepth, 0, GridBytes);
        Buffer.BlockCopy(fCur, 0, FireTimer, 0, GridBytes);
        Buffer.BlockCopy(iceFlat, 0, IceTimer, 0, GridBytes);
        Buffer.BlockCopy(vxCur, 0, VelX, 0, GridBytes);
        Buffer.BlockCopy(vyCur, 0, VelY, 0, GridBytes);
    }

    private void InjectSluiceTorrent(int side, double dt)
    {
        double sign = side == 0 ? -1.0 : 1.0;
        double sx = sign * 98.0;
        double sy = 216.0;
        int ix0 = WorldToCell(sx), iy0 = WorldToCell(sy);

        // Drain real volume from the high alpine reservoir
        double drawn = 0.0;
        double targetDraw = MainDamBreached ? 5.2 * dt : 2.8 * dt;
        for (int iy = WorldToCell(230.0); iy <= WorldToCell(290.0) && drawn < targetDraw; iy++)
        {
            for (int ix = WorldToCell(sign < 0 ? -112.0 : 0.0); ix <= WorldToCell(sign < 0 ? 0.0 : 112.0) && drawn < targetDraw; ix++)
            {
                double take = Math.Min(WaterDepth[ix, iy], 0.09 * dt);
                if (take > 0.0)
                {
                    WaterDepth[ix, iy] -= take;
                    drawn += take;
                }
            }
        }

        double inject = Math.Max(drawn * 1.15, (MainDamBreached ? 2.4 : 1.65) * dt);
        for (int dy = -1; dy <= 1; dy++)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                int ix = Math.Clamp(ix0 + dx, 0, GridSize - 1);
                int iy = Math.Clamp(iy0 + dy, 0, GridSize - 1);
                WaterDepth[ix, iy] = Math.Min(7.5, WaterDepth[ix, iy] + inject * 0.42);
                VelX[ix, iy] = Math.Clamp(VelX[ix, iy] + sign * 4.0, -MaxFlowSpeed, MaxFlowSpeed);
                VelY[ix, iy] = Math.Clamp(VelY[ix, iy] - 18.0, -MaxFlowSpeed, MaxFlowSpeed);
                if (OilOnWaterfallEnabled && FireTimer[ix, iy] > 0.0)
                    FireTimer[ix, iy] = Math.Max(FireTimer[ix, iy], 8.0);
            }
        }

        // Diversion weir channels also flush the mid-cliff & lower switchback climbing roads directly
        (double wx, double wy, double vx, double vy)[] spouts =
        {
            (sign * 46.0, 26.0, sign * -12.0, -20.0),
            (sign * 72.0, -56.0, 0.0, -22.0)
        };
        foreach (var (wx, wy, vx, vy) in spouts)
        {
            int sx0 = WorldToCell(wx), sy0 = WorldToCell(wy);
            for (int dy = -2; dy <= 2; dy++)
            {
                for (int dx = -2; dx <= 2; dx++)
                {
                    int ix = Math.Clamp(sx0 + dx, 0, GridSize - 1);
                    int iy = Math.Clamp(sy0 + dy, 0, GridSize - 1);
                    WaterDepth[ix, iy] = Math.Min(5.5, WaterDepth[ix, iy] + inject * 0.55);
                    VelX[ix, iy] = Math.Clamp(VelX[ix, iy] + vx * 0.65, -MaxFlowSpeed, MaxFlowSpeed);
                    VelY[ix, iy] = Math.Clamp(VelY[ix, iy] + vy * 0.65, -MaxFlowSpeed, MaxFlowSpeed);
                    if (ApplyIceOnCascades)
                        IceTimer[ix, iy] = Math.Max(IceTimer[ix, iy], 10.0);
                }
            }
        }
    }

    private void StepFluidSubstepFlat(double dt)
    {
        for (int idx = 0; idx < GridCount; idx++)
        {
            vxNext[idx] = vxCur[idx] * 0.25;
            vyNext[idx] = vyCur[idx] * 0.25;
        }
        Array.Copy(wCur, wNext, GridCount);
        Array.Copy(pCur, pNext, GridCount);
        Array.Copy(fCur, fNext, GridCount);

        double waterEvap = 0.022 * dt * (OilOnWaterfallEnabled ? 1.55 : 1.0);
        double pitchEvap = 0.032 * dt * PitchEvapMultiplier;
        double waterDtScale = Math.Clamp(dt * 4.6, 0.0, 0.85);
        double pitchDtScale = Math.Clamp(dt * 1.45, 0.0, 0.45);
        bool sealReservoir = !MainDamBreached;

        for (int ix = 1; ix < GridSize - 1; ix++)
        {
            int rowOff = ix * GridSize;
            for (int iy = 1; iy < GridSize - 1; iy++)
            {
                double y = CellCenter(iy);
                if (sealReservoir && y >= 224.0) continue;

                int idx = rowOff + iy;
                double dW = wCur[idx];
                double dP = pCur[idx];
                if (dW < 0.015 && dP < 0.015) continue;

                double g0 = cachedBed[idx];
                bool burning = fCur[idx] > 0.0;
                int iL = idx - GridSize;
                int iR = idx + GridSize;
                int iD = idx - 1;
                int iU = idx + 1;

                // Steep-slope downhill distribution for water (clamped Froude velocity)
                if (dW >= 0.015)
                {
                    double h0 = g0 + dW;
                    double fL = Math.Max(0.0, h0 - (cachedBed[iL] + wCur[iL]));
                    double fR = Math.Max(0.0, h0 - (cachedBed[iR] + wCur[iR]));
                    double fD = Math.Max(0.0, h0 - (cachedBed[iD] + wCur[iD]));
                    double fU = Math.Max(0.0, h0 - (cachedBed[iU] + wCur[iU]));
                    double fSum = fL + fR + fD + fU;

                    if (fSum > 0.02)
                    {
                        double outflow = Math.Min(dW * 0.72, Math.Min(dW, fSum * 0.24) * waterDtScale);
                        double inv = outflow / fSum;
                        double qL = fL * inv, qR = fR * inv, qD = fD * inv, qU = fU * inv;
                        wNext[idx] -= outflow;
                        wNext[iL] += qL;
                        wNext[iR] += qR;
                        wNext[iD] += qD;
                        wNext[iU] += qU;

                        double invW = 28.0 / Math.Max(0.08, dW);
                        double vx = Math.Clamp((qR - qL) * invW, -MaxFlowSpeed, MaxFlowSpeed);
                        double vy = Math.Clamp((qU - qD) * invW, -MaxFlowSpeed, MaxFlowSpeed);
                        vxNext[idx] += vx * 0.5;
                        vyNext[idx] += vy * 0.5;
                        vxNext[iL] -= qL * 18.0;
                        vxNext[iR] += qR * 18.0;
                        vyNext[iD] -= qD * 18.0;
                        vyNext[iU] += qU * 18.0;

                        if (ApplyIceOnCascades && y < 140.0 && dW > 0.08 && iceFlat[idx] < 14.0)
                            iceFlat[idx] = 14.0;

                        // OilOnWaterfall: burning water propagates fire downhill with the cascade!
                        if (OilOnWaterfallEnabled && burning)
                        {
                            double ft = Math.Max(fCur[idx] - dt * 0.25, 0.0);
                            if (qL > 0.01 && fNext[iL] < ft) fNext[iL] = ft;
                            if (qR > 0.01 && fNext[iR] < ft) fNext[iR] = ft;
                            if (qD > 0.01 && fNext[iD] < ft) fNext[iD] = ft;
                            if (qU > 0.01 && fNext[iU] < ft) fNext[iU] = ft;
                        }
                    }

                    // Keep reservoir & chasm river alive; evaporate transient cascade thin films
                    if (y < 226.0 && y > -142.0)
                    {
                        double nw = wNext[idx] - waterEvap;
                        wNext[idx] = nw > 0.0 ? nw : 0.0;
                    }
                }

                // Viscous downhill pitch flow (0.28x speed, strongly prefers steep gradient)
                if (dP >= 0.015)
                {
                    double hp0 = g0 + dP;
                    double pL = Math.Max(0.0, hp0 - (cachedBed[iL] + pCur[iL]));
                    double pR = Math.Max(0.0, hp0 - (cachedBed[iR] + pCur[iR]));
                    double pD = Math.Max(0.0, hp0 - (cachedBed[iD] + pCur[iD]));
                    double pU = Math.Max(0.0, hp0 - (cachedBed[iU] + pCur[iU]));
                    double pSum = pL + pR + pD + pU;

                    if (pSum > 0.06)
                    {
                        double pOut = Math.Min(dP * 0.42, Math.Min(dP, pSum * 0.14) * pitchDtScale);
                        double invP = pOut / pSum;
                        pNext[idx] -= pOut;
                        pNext[iL] += pL * invP;
                        pNext[iR] += pR * invP;
                        pNext[iD] += pD * invP;
                        pNext[iU] += pU * invP;

                        if (burning)
                        {
                            double ft = Math.Max(fCur[idx] - dt * 0.15, 0.0);
                            if (pL > 0.02 && fNext[iL] < ft) fNext[iL] = ft;
                            if (pR > 0.02 && fNext[iR] < ft) fNext[iR] = ft;
                            if (pD > 0.02 && fNext[iD] < ft) fNext[iD] = ft;
                            if (pU > 0.02 && fNext[iU] < ft) fNext[iU] = ft;
                        }
                    }

                    // OilOnWaterfall: burning pitch touching moving water ignites the water torrent!
                    if (OilOnWaterfallEnabled && burning && dW > 0.06 && fNext[idx] < 9.0)
                        fNext[idx] = 9.0;

                    double np = pNext[idx] - pitchEvap;
                    pNext[idx] = np > 0.0 ? np : 0.0;
                }
            }
        }

        // Open drains at edges of chasm river so water never overflows back up
        int yLo = WorldToCell(-160.0), yHi = WorldToCell(-142.0);
        int leftRow = 1 * GridSize, rightRow = (GridSize - 2) * GridSize;
        for (int iy = yLo; iy <= yHi; iy++)
        {
            wNext[leftRow + iy] *= 0.85;
            wNext[rightRow + iy] *= 0.85;
        }

        for (int idx = 0; idx < GridCount; idx++)
        {
            double wv = wNext[idx];
            wNext[idx] = wv <= 0.0 ? 0.0 : (wv > 20.0 ? 20.0 : wv);
            double pv = pNext[idx];
            pNext[idx] = pv <= 0.0 ? 0.0 : (pv > 4.0 ? 4.0 : pv);
            double fv = fNext[idx];
            fNext[idx] = fv <= 0.0 ? 0.0 : (fv > 18.0 ? 18.0 : fv);
            double vxv = vxNext[idx];
            if (vxv > MaxFlowSpeed) vxNext[idx] = MaxFlowSpeed;
            else if (vxv < -MaxFlowSpeed) vxNext[idx] = -MaxFlowSpeed;
            double vyv = vyNext[idx];
            if (vyv > MaxFlowSpeed) vyNext[idx] = MaxFlowSpeed;
            else if (vyv < -MaxFlowSpeed) vyNext[idx] = -MaxFlowSpeed;
        }

        (wCur, wNext) = (wNext, wCur);
        (pCur, pNext) = (pNext, pCur);
        (fCur, fNext) = (fNext, fCur);
        (vxCur, vxNext) = (vxNext, vxCur);
        (vyCur, vyNext) = (vyNext, vyCur);
    }
}
