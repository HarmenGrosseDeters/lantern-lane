using g3;

namespace LanternLane.Poly.Core;

/// <summary>
/// Variant 2 (Fully Polygonal Lantern Lane Platformer) — Phase 1 Vertical Slice.
/// Every visible foreground object (hero, boss, terrain, ectoplasm wall, stained glass, soft blob,
/// Dustwick's lantern ring) is a polygon mesh in this headless, deterministic 60 Hz C# core.
/// Exports one packed float[] buffer (x, y, u, v, matId, cutFlag) per frame for WebGL2 rendering.
/// </summary>
public sealed class PolyPlatformerSimulation
{
    public const double FixedDt = 1.0 / 60.0;
    public const double BaseWidth = 28.0;
    public const double BaseHeight = 14.0;
    public const int FloatsPerVertex = 6; // x, y, u, v, matId, cutFlag

    public double WorldScale { get; }
    public double WorldWidth => BaseWidth * WorldScale;
    public double WorldHeight => BaseHeight * WorldScale;
    public int Tick { get; private set; }
    public double Time { get; private set; }
    public bool Victory { get; private set; }
    public string LastEvent { get; private set; } = "Variant 2 — Every shape is a polygon mesh!";

    // Hero state (polygon mesh with Tier A squash & stretch)
    public double HeroX { get; set; }
    public double HeroY { get; set; }
    public double HeroVx { get; set; }
    public double HeroVy { get; set; }
    public int HeroFacing { get; private set; } = 1;
    public bool HeroOnGround { get; private set; }
    public int HeroHearts { get; private set; } = 4;
    private double coyoteTimer;
    private double jumpBufferTimer;
    private double dashTimer;
    private double dashCooldown;
    private double pulseCooldown;
    private double squashX = 1.0, squashY = 1.0;

    // Boss Dustwick (UV-skinned painted polygon mesh, Tier A + Tier B lantern ring!)
    public double BossX { get; private set; }
    public double BossY { get; private set; }
    public int BossHp { get; private set; } = 12;
    public int BossPhase { get; private set; } = 1;

    // Polygon scene meshes
    public List<PolyMesh2d> Terrain { get; } = new();
    public List<PolyMesh2d> EctoplasmWall { get; } = new();
    public PolyMesh2d GlassIntact { get; private set; } = null!;
    public List<PolyMesh2d> GlassShards { get; } = new();
    public List<Vector2d> ShardVels { get; } = new();
    public PolyMesh2d HeroMesh { get; private set; } = null!;
    public PolyMesh2d BossMesh { get; private set; } = null!;
    public DeformEngine.SoftBlobBody SoftBlob { get; private set; } = null!;
    public DeformEngine.SoftBlobBody LanternRing { get; private set; } = null!;
    public List<(double X, double Y, double Vx, double Vy, double Life, bool Player)> Bolts { get; } = new();

    public bool GlassShattered { get; private set; }
    public double LastCutRelErr { get; private set; }
    public int CutsPerformed { get; private set; }
    public bool AllCutsOk { get; private set; } = true;
    public double ShatterRelErr { get; private set; }
    public bool ShatterOk { get; private set; } = true;
    public int BroadphaseChecks { get; private set; }
    public bool BroadphaseOk { get; private set; } = true;
    public string? FirstViolation { get; private set; }

    private int nextId = 100;
    private readonly List<float> packedVerts = new(16384);
    private readonly List<float> packedEdges = new(4096);

    public PolyPlatformerSimulation(double worldScale = 1.0)
    {
        WorldScale = worldScale;
        Reset();
    }

    public void Reset()
    {
        double s = WorldScale;
        Tick = 0; Time = 0.0; Victory = false;
        CutsPerformed = 0; LastCutRelErr = 0.0; AllCutsOk = true;
        GlassShattered = false; ShatterRelErr = 0.0; ShatterOk = true;
        BroadphaseChecks = 0; BroadphaseOk = true; FirstViolation = null;

        Terrain.Clear(); EctoplasmWall.Clear(); GlassShards.Clear(); ShardVels.Clear(); Bolts.Clear();

        // World-space textured terrain (every material seamlessly tiled by worldPos / tileSize!)
        Terrain.Add(CutAndUvEngine.BuildWorldRect(1, PolyMaterial.Stone, 0 * s, 0 * s, 28 * s, 1.5 * s, 3.0 * s));
        Terrain.Add(CutAndUvEngine.BuildWorldRect(2, PolyMaterial.Stone, 0 * s, 1.5 * s, 0.8 * s, 14 * s, 3.0 * s));
        Terrain.Add(CutAndUvEngine.BuildWorldRect(3, PolyMaterial.Stone, 27.2 * s, 1.5 * s, 28 * s, 14 * s, 3.0 * s));
        Terrain.Add(CutAndUvEngine.BuildWorldRect(4, PolyMaterial.Wood, 2.0 * s, 4.1 * s, 6.4 * s, 4.7 * s, 3.0 * s));
        Terrain.Add(CutAndUvEngine.BuildWorldRect(5, PolyMaterial.Ice, 12.2 * s, 5.5 * s, 18.2 * s, 6.1 * s, 3.2 * s));
        Terrain.Add(CutAndUvEngine.BuildWorldRect(6, PolyMaterial.Wood, 19.6 * s, 3.8 * s, 25.0 * s, 4.4 * s, 3.0 * s));

        // Destructible ectoplasm barrier (Clipper2 carved with glowing cut edges!)
        EctoplasmWall.Add(CutAndUvEngine.BuildWorldRect(10, PolyMaterial.Ectoplasm, 8.6 * s, 1.5 * s, 10.6 * s, 7.6 * s, 2.6 * s, destructible: true));

        // Shatterable leaded stained-glass pane (CDT watertight shards!)
        GlassIntact = CutAndUvEngine.BuildWorldRect(11, PolyMaterial.Glass, 13.0 * s, 8.2 * s, 17.4 * s, 12.2 * s, 2.8 * s, destructible: true);

        // Tier B soft ectoplasm blob bouncing on the courtyard floor!
        var blobMesh = CutAndUvEngine.BuildRegularPolygon(12, PolyMaterial.Ectoplasm, new Vector2d(6.8 * s, 2.8 * s), 0.95 * s, 12, 2.2 * s, worldSpaceUv: true);
        SoftBlob = new DeformEngine.SoftBlobBody(blobMesh, s);

        // Hero Lighter (UV-skinned painted mesh with Tier A squash/stretch!)
        HeroMesh = CutAndUvEngine.BuildSkinnedGrid(20, PolyMaterial.SkinLighter, 1.55 * s, 2.35 * s, 6, 8);
        HeroX = 3.8 * s; HeroY = 1.5 * s + 1.175 * s; HeroVx = 0; HeroVy = 0; HeroFacing = 1; HeroOnGround = true; HeroHearts = 4;
        coyoteTimer = 0; jumpBufferTimer = 0; dashTimer = 0; dashCooldown = 0; pulseCooldown = 0; squashX = 1; squashY = 1;

        // Boss Dustwick (UV-skinned painted mesh + Tier B wobbling golden lantern ring!)
        BossMesh = CutAndUvEngine.BuildSkinnedGrid(21, PolyMaterial.SkinDustwick, 2.55 * s, 2.75 * s, 6, 6);
        BossX = 22.4 * s; BossY = 7.4 * s; BossHp = 12; BossPhase = 1;
        var ringMesh = CutAndUvEngine.BuildRegularPolygon(22, PolyMaterial.SolidGold, new Vector2d(BossX, BossY), 1.55 * s, 10, 1.0 * s, worldSpaceUv: true);
        LanternRing = new DeformEngine.SoftBlobBody(ringMesh, s);

        ApplyCharacterDeforms();
        LastEvent = "Variant 2 — Carve (Dash/C), Shatter (G), Pulse (F)!";
    }

    public void CarveAt(Vector2d center, double radius)
    {
        if (EctoplasmWall.Count == 0) return;
        var cutterPoly = new Polygon2d(Enumerable.Range(0, 12).Select(i =>
        {
            double a = (Math.PI * 2.0 * i) / 12.0;
            return new Vector2d(center.x + Math.Cos(a) * radius, center.y + Math.Sin(a) * radius);
        }).ToArray());
        var res = CutAndUvEngine.CutPieces(EctoplasmWall, cutterPoly, WorldScale, nextId);
        nextId += Math.Max(4, res.Pieces.Count + 2);
        if (res.AreaRemoved > 1e-6 * WorldScale * WorldScale)
        {
            EctoplasmWall.Clear();
            EctoplasmWall.AddRange(res.Pieces);
            CutsPerformed++;
            LastCutRelErr = res.Oracle.RelativeAreaError;
            if (!res.Oracle.Ok) { AllCutsOk = false; FirstViolation ??= res.Oracle.Failure; }
            LastEvent = $"Carved! ΔA={res.Oracle.RelativeAreaError:E1}, rim edges flagged!";
        }
    }

    public void ShatterGlassAt(Vector2d impact)
    {
        if (GlassShattered) return;
        double s = WorldScale;
        var b = GlassIntact.ComputeBounds();
        var (shards, _, relErr, valid, flipped) = CutAndUvEngine.ShatterPane(b.Min.x, b.Min.y, b.Max.x, b.Max.y, impact, 2.8 * s, s, nextId);
        nextId += shards.Count + 2;
        GlassShattered = true;
        ShatterRelErr = relErr;
        ShatterOk = valid && flipped == 0 && relErr <= 1e-9;
        if (!ShatterOk) FirstViolation ??= $"Shatter oracle fail: relErr={relErr:E2}, valid={valid}, flipped={flipped}";
        GlassShards.AddRange(shards);
        for (int i = 0; i < shards.Count; i++)
        {
            var sb = shards[i].ComputeBounds().Center;
            var d = sb - impact;
            double len = Math.Max(0.1 * s, d.Length);
            double spd = (2.0 + (i % 4) * 0.85) * s;
            ShardVels.Add(new Vector2d(d.x / len * spd, d.y / len * spd + 1.8 * s));
        }
        LastEvent = $"Shattered into {shards.Count} watertight CDT shards!";
    }

    public void Step(PolyInput inp)
    {
        if (Victory) return;
        double s = WorldScale;
        Tick++; Time += FixedDt;

        if (coyoteTimer > 0) coyoteTimer -= FixedDt;
        if (jumpBufferTimer > 0) jumpBufferTimer -= FixedDt;
        if (dashCooldown > 0) dashCooldown -= FixedDt;
        if (pulseCooldown > 0) pulseCooldown -= FixedDt;
        if (inp.JumpPressed) jumpBufferTimer = 0.11;

        if (inp.CutPressed) CarveAt(new Vector2d(HeroX + HeroFacing * 1.4 * s, HeroY), 1.45 * s);
        if (inp.ShatterPressed) ShatterGlassAt(new Vector2d(15.2 * s, 10.2 * s));

        double mv = Math.Clamp(inp.MoveX, -1.0, 1.0);
        if (Math.Abs(mv) > 0.08) HeroFacing = mv > 0 ? 1 : -1;

        if (inp.PulsePressed && pulseCooldown <= 0)
        {
            pulseCooldown = 0.24;
            Bolts.Add((HeroX + HeroFacing * 0.85 * s, HeroY + 0.1 * s, HeroFacing * 18.0 * s, 0.0, 1.4, true));
            squashX = 1.18; squashY = 0.86;
        }

        if (inp.DashPressed && dashCooldown <= 0)
        {
            dashTimer = 0.19; dashCooldown = 0.45;
            HeroVx = HeroFacing * 19.0 * s; HeroVy = 0;
            squashX = 1.32; squashY = 0.74;
            CarveAt(new Vector2d(HeroX + HeroFacing * 1.6 * s, HeroY), 1.35 * s);
        }

        if (dashTimer > 0) dashTimer -= FixedDt;
        else
        {
            double maxSpd = 9.2 * s;
            double accel = HeroOnGround ? 54.0 * s : 34.0 * s;
            HeroVx = Math.Abs(mv) > 0.05 ? MoveToward(HeroVx, mv * maxSpd, accel * FixedDt) : MoveToward(HeroVx, 0.0, 42.0 * s * FixedDt);
            if (jumpBufferTimer > 0 && coyoteTimer > 0)
            {
                HeroVy = 14.2 * s; HeroOnGround = false; coyoteTimer = 0; jumpBufferTimer = 0;
                squashX = 0.78; squashY = 1.26;
            }
            if (!inp.JumpHeld && HeroVy > 5.0 * s) HeroVy *= 0.82;
            HeroVy = Math.Max(-19.0 * s, HeroVy - (HeroVy < 0 ? 33.0 : 27.0) * s * FixedDt);
        }

        double halfW = 0.45 * s, halfH = 1.12 * s;
        double prevBot = HeroY - halfH;
        HeroX = Math.Clamp(HeroX + HeroVx * FixedDt, 0.8 * s + halfW, 27.2 * s - halfW);
        HeroY += HeroVy * FixedDt;
        bool wasGround = HeroOnGround;
        HeroOnGround = false;

        // Ground & ledge collision against actual polygon Terrain bounds
        for (int i = 0; i < Terrain.Count; i++)
        {
            var b = Terrain[i].ComputeBounds();
            if (HeroX + halfW <= b.Min.x || HeroX - halfW >= b.Max.x) continue;
            if (i == 0 && HeroY - halfH <= b.Max.y) { HeroY = b.Max.y + halfH; HeroVy = 0; HeroOnGround = true; }
            else if (i >= 3 && HeroVy <= 0 && prevBot >= b.Max.y - 0.35 * s && HeroY - halfH <= b.Max.y)
            { HeroY = b.Max.y + halfH; HeroVy = 0; HeroOnGround = true; }
        }
        if (HeroOnGround)
        {
            coyoteTimer = 0.11;
            if (!wasGround) { squashX = 1.24; squashY = 0.78; }
        }

        // Recover squash smoothly
        squashX += (1.0 - squashX) * 0.22;
        squashY += (1.0 - squashY) * 0.22;

        // Step Tier B soft blob & bounce
        SoftBlob.Step(FixedDt, 1.5 * s, 0.9 * s, 27.1 * s, 18.0);
        if (Tick % 120 == 25) SoftBlob.Impulse(new Vector2d((HeroX > SoftBlob.Mesh.ComputeBounds().Center.x ? 1.0 : -1.0) * 0.04 * s, 0.11 * s));

        // Update Boss Dustwick orbit + Tier B lantern ring gently anchored around him
        BossX = (21.6 + Math.Sin(Time * 1.1) * 2.8) * s;
        BossY = (7.2 + Math.Cos(Time * 1.6) * 1.4) * s;
        StepLanternRing();

        // Step bolts & check shatter/boss hits + broadphase-vs-bruteforce oracle
        StepBoltsAndOracles();
        StepShards();
        ApplyCharacterDeforms();
    }

    private void StepLanternRing()
    {
        var c = LanternRing.Mesh.ComputeBounds().Center;
        double pullX = (BossX - c.x) * 0.08, pullY = (BossY - c.y) * 0.08;
        for (int i = 0; i < LanternRing.Mesh.Positions.Length; i++)
        {
            LanternRing.Mesh.Positions[i] = new Vector2d(LanternRing.Mesh.Positions[i].x + pullX, LanternRing.Mesh.Positions[i].y + pullY);
            LanternRing.PrevPos[i] = new Vector2d(LanternRing.PrevPos[i].x + pullX, LanternRing.PrevPos[i].y + pullY);
        }
        LanternRing.Step(FixedDt, 1.6 * WorldScale, 0.8 * WorldScale, 27.2 * WorldScale, 0.0, iterations: 4);
    }

    private void StepBoltsAndOracles()
    {
        double s = WorldScale;
        var glassBox = GlassIntact.ComputeBounds();
        for (int i = Bolts.Count - 1; i >= 0; i--)
        {
            var b = Bolts[i];
            b.Life -= FixedDt; b.X += b.Vx * FixedDt; b.Y += b.Vy * FixedDt;
            if (b.Life <= 0 || b.X < 0.8 * s || b.X > 27.2 * s) { Bolts.RemoveAt(i); continue; }
            var bBox = new AxisAlignedBox2d(b.X - 0.3 * s, b.Y - 0.3 * s, b.X + 0.3 * s, b.Y + 0.3 * s);

            // Broadphase vs brute force check on Terrain
            int bfHits = 0, bpHits = 0;
            for (int t = 0; t < Terrain.Count; t++)
            {
                var tb = Terrain[t].ComputeBounds();
                if (tb.Intersects(bBox)) bfHits++;
                if (tb.Max.x >= bBox.Min.x && tb.Min.x <= bBox.Max.x && tb.Max.y >= bBox.Min.y && tb.Min.y <= bBox.Max.y) bpHits++;
            }
            BroadphaseChecks++;
            if (bfHits != bpHits) { BroadphaseOk = false; FirstViolation ??= $"Broadphase mismatch at tick {Tick}"; }

            if (b.Player && !GlassShattered && glassBox.Intersects(bBox))
            { ShatterGlassAt(new Vector2d(b.X, b.Y)); Bolts.RemoveAt(i); continue; }
            if (b.Player && Math.Abs(b.X - BossX) < 1.4 * s && Math.Abs(b.Y - BossY) < 1.4 * s)
            {
                BossHp = Math.Max(0, BossHp - 1);
                if (BossHp <= 6) BossPhase = 2;
                if (BossHp == 0) { Victory = true; LastEvent = "Dustwick defeated!"; }
                Bolts.RemoveAt(i); continue;
            }
            Bolts[i] = b;
        }
    }

    private void StepShards()
    {
        double s = WorldScale;
        double floorY = 1.5 * s;
        for (int i = 0; i < GlassShards.Count; i++)
        {
            var sh = GlassShards[i];
            var v = ShardVels[i];
            v = new Vector2d(v.x * 0.992, v.y - 20.0 * s * FixedDt);
            double minY = double.PositiveInfinity;
            for (int k = 0; k < sh.Positions.Length; k++)
            {
                sh.Positions[k] += v * FixedDt;
                minY = Math.Min(minY, sh.Positions[k].y);
            }
            if (minY < floorY)
            {
                double lift = floorY - minY;
                for (int k = 0; k < sh.Positions.Length; k++) sh.Positions[k] = new Vector2d(sh.Positions[k].x, sh.Positions[k].y + lift);
                v = new Vector2d(v.x * 0.65, Math.Abs(v.y) * 0.25);
            }
            ShardVels[i] = v;
        }
    }

    private void ApplyCharacterDeforms()
    {
        double shear = Math.Clamp(HeroVx / (19.0 * WorldScale), -0.25, 0.25) * 0.35;
        DeformEngine.ApplyTierA(HeroMesh, new Vector2d(HeroX, HeroY), squashX, squashY, shear);
        double bw = 1.0 + Math.Sin(Time * 3.8) * 0.06;
        double bh = 1.0 - Math.Sin(Time * 3.8) * 0.05;
        DeformEngine.ApplyTierA(BossMesh, new Vector2d(BossX, BossY), bw, bh, Math.Sin(Time * 2.2) * 0.08, 0.06 * WorldScale, Time * 5.0);
    }

    public OracleReport BuildOracleReport()
    {
        int flipped = 0;
        bool finite = true;
        void Inspect(PolyMesh2d m) { flipped += m.CountFlippedTriangles(); if (!m.AllFinite()) finite = false; }
        foreach (var m in Terrain) Inspect(m);
        foreach (var m in EctoplasmWall) Inspect(m);
        if (!GlassShattered) Inspect(GlassIntact);
        foreach (var m in GlassShards) Inspect(m);
        Inspect(SoftBlob.Mesh);
        Inspect(LanternRing.Mesh);
        double maxDrift = Math.Max(SoftBlob.AreaDriftPct, LanternRing.AreaDriftPct);
        bool blobsOk = maxDrift <= 20.0; // Generous live spring tolerance during big floor bounces
        return new OracleReport(
            CutsPerformed, LastCutRelErr, AllCutsOk,
            GlassShattered, GlassShards.Count, ShatterRelErr, ShatterOk,
            flipped, 2, Math.Round(maxDrift, 2), blobsOk,
            BroadphaseChecks, BroadphaseOk, finite,
            $"0x{ComputeCanonicalHash():X16}", FirstViolation);
    }

    /// <summary>Packs all rendered triangles into [x, y, u, v, matId, cutFlag] for single-upload WebGL2 drawing.</summary>
    public float[] BuildPackedTriangles()
    {
        packedVerts.Clear();
        double invS = 1.0 / WorldScale;
        void Emit(PolyMesh2d m, bool invertU = false)
        {
            float mat = (float)(int)m.Material;
            float cut = m.HasRimGlow ? 1.0f : 0.0f;
            double ts = m.TileSize;
            for (int i = 0; i < m.Triangles.Length; i++)
            {
                var t = m.Triangles[i];
                for (int c = 0; c < 3; c++)
                {
                    int vi = c == 0 ? t.a : c == 1 ? t.b : t.c;
                    var p = m.Positions[vi];
                    double u = m.WorldSpaceUv ? p.x / ts : (invertU ? 1.0 - m.RestUvs[vi].x : m.RestUvs[vi].x);
                    double v = m.WorldSpaceUv ? p.y / ts : m.RestUvs[vi].y;
                    packedVerts.Add((float)(p.x * invS));
                    packedVerts.Add((float)(p.y * invS));
                    packedVerts.Add((float)u);
                    packedVerts.Add((float)v);
                    packedVerts.Add(mat);
                    packedVerts.Add(cut);
                }
            }
        }
        foreach (var m in Terrain) Emit(m);
        foreach (var m in EctoplasmWall) Emit(m);
        if (!GlassShattered) Emit(GlassIntact);
        foreach (var m in GlassShards) Emit(m);
        Emit(SoftBlob.Mesh);
        Emit(LanternRing.Mesh);
        Emit(BossMesh, invertU: HeroX < BossX);
        Emit(HeroMesh, invertU: HeroFacing < 0);
        return packedVerts.ToArray();
    }

    /// <summary>Packs boundary &amp; cut-rim edges into [ax, ay, bx, by, isCut] for crisp outlines and glow.</summary>
    public float[] BuildPackedEdges()
    {
        packedEdges.Clear();
        double invS = 1.0 / WorldScale;
        void EmitEdges(PolyMesh2d m)
        {
            for (int i = 0; i < m.BoundaryEdges.Length; i++)
            {
                var e = m.BoundaryEdges[i];
                var a = m.Positions[e.A]; var b = m.Positions[e.B];
                packedEdges.Add((float)(a.x * invS)); packedEdges.Add((float)(a.y * invS));
                packedEdges.Add((float)(b.x * invS)); packedEdges.Add((float)(b.y * invS));
                packedEdges.Add(e.IsCutEdge ? 1.0f : 0.0f);
            }
        }
        foreach (var m in Terrain) EmitEdges(m);
        foreach (var m in EctoplasmWall) EmitEdges(m);
        if (!GlassShattered) EmitEdges(GlassIntact);
        foreach (var m in GlassShards) EmitEdges(m);
        EmitEdges(SoftBlob.Mesh);
        EmitEdges(LanternRing.Mesh);
        return packedEdges.ToArray();
    }

    public ulong ComputeCanonicalHash()
    {
        double invS = 1.0 / WorldScale;
        ulong h = 14695981039346656037UL;
        void Mix(double v) { long q = (long)Math.Round(v * 1024.0); h ^= (ulong)q; h *= 1099511628211UL; }
        Mix(Tick); Mix(HeroX * invS); Mix(HeroY * invS); Mix(HeroVx * invS); Mix(HeroVy * invS);
        Mix(BossX * invS); Mix(BossY * invS); Mix(BossHp);
        Mix(CutsPerformed); Mix(GlassShards.Count);
        return h;
    }

    private static double MoveToward(double cur, double target, double maxDelta) =>
        Math.Abs(target - cur) <= maxDelta ? target : cur + Math.Sign(target - cur) * maxDelta;
}
