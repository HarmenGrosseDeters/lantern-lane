using Godot;
using g3;
using LanternLane.Vigil.Core.Siege;

namespace LanternLane.Vigil.Godot.Siege;

/// <summary>
/// High-FPS renderer for large chaotic siege battles (80+ units):
///   - MultiMeshInstance3D batches for Raiders/Sappers (128), Staff Defenders (24 + staffs/orbs/parry rings),
///     Wall Archers (24), and Flying Arrows (64)
///   - Individual Node3D hero rigs for Enemy Catapults (with aim arcs), Battering Rams, and Colossal Siege Breakers
///   - Animated District Capture Flagpoles reflecting live Defender / Contested / Enemy control
/// </summary>
public sealed partial class SiegeUnitRenderer : Node3D
{
    private const int MaxInfantry = 128;
    private const int MaxDefenders = 24;
    private const int MaxArchers = 24;
    private const int MaxArrows = 64;

    private sealed class HeroRig
    {
        public required Node3D Root;
        public required Node3D WeaponPivot;
        public required Node3D HpBar;
        public required MeshInstance3D HpFill;
    }

    private sealed class CatapultRig
    {
        public required Node3D Root;
        public required Node3D ArmPivot;
        public required MeshInstance3D AimRing;
        public required MeshInstance3D AimArc;
        public required ImmediateMesh ArcImm;
        public required Node3D HpBar;
        public required MeshInstance3D HpFill;
    }

    private sealed class FlyingArrow
    {
        public Vector3 Start, End;
        public double Elapsed, Duration;
    }

    private MultiMeshInstance3D raiderBody = null!, raiderHead = null!, raiderShield = null!, raiderSplash = null!;
    private MultiMeshInstance3D defBody = null!, defHat = null!, defStaff = null!, defParry = null!, defOrbs = null!;
    private MultiMeshInstance3D archerBody = null!, archerHead = null!, arrowBatch = null!;

    private readonly Dictionary<int, HeroRig> heroRigs = new();
    private readonly Dictionary<int, CatapultRig> catapultRigs = new();
    private readonly List<FlyingArrow> arrows = new();

    private StandardMaterial3D crimsonMat = null!, darkIronMat = null!, enemyWoodMat = null!, glowRedMat = null!;
    private StandardMaterial3D hpBgMat = null!, hpFillMat = null!, aimMat = null!;
    private double animTime;

    public override void _Ready()
    {
        crimsonMat = new StandardMaterial3D { AlbedoColor = new Color(0.70f, 0.14f, 0.12f), Roughness = 0.72f };
        enemyWoodMat = new StandardMaterial3D { AlbedoColor = new Color(0.24f, 0.15f, 0.10f), Roughness = 0.88f };
        darkIronMat = new StandardMaterial3D { AlbedoColor = new Color(0.20f, 0.22f, 0.26f), Metallic = 0.72f, Roughness = 0.40f };
        glowRedMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(1.0f, 0.26f, 0.12f),
            EmissionEnabled = true,
            Emission = new Color(1.0f, 0.22f, 0.08f),
            EmissionEnergyMultiplier = 3.0f
        };
        var skinMat = new StandardMaterial3D { AlbedoColor = new Color(0.80f, 0.64f, 0.50f), Roughness = 0.85f };
        var blueMat = new StandardMaterial3D { AlbedoColor = new Color(0.16f, 0.44f, 0.84f), Roughness = 0.65f };
        var goldMat = new StandardMaterial3D { AlbedoColor = new Color(0.94f, 0.76f, 0.24f), Metallic = 0.55f, Roughness = 0.36f };
        var orbMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(1.0f, 0.88f, 0.34f),
            EmissionEnabled = true,
            Emission = new Color(1.0f, 0.76f, 0.20f),
            EmissionEnergyMultiplier = 2.6f
        };
        var parryMat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = new Color(1.0f, 0.86f, 0.28f, 0.90f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha
        };
        var splashMat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = new Color(0.84f, 0.95f, 1.0f, 0.85f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha
        };
        var arrowMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(1.0f, 0.90f, 0.56f),
            EmissionEnabled = true,
            Emission = new Color(1.0f, 0.76f, 0.30f),
            EmissionEnergyMultiplier = 1.6f
        };
        aimMat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = new Color(1.0f, 0.28f, 0.18f, 0.82f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha
        };
        hpBgMat = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(0.08f, 0.08f, 0.10f, 0.85f) };
        hpFillMat = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(0.90f, 0.22f, 0.18f, 0.95f) };

        MultiMeshInstance3D Batch(Mesh mesh, Material mat, int count)
        {
            var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = mesh, InstanceCount = count, VisibleInstanceCount = 0 };
            var inst = new MultiMeshInstance3D { Multimesh = mm, MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.On };
            AddChild(inst);
            return inst;
        }

        raiderBody = Batch(new CapsuleMesh { Radius = 0.34f, Height = 1.25f, RadialSegments = 7 }, crimsonMat, MaxInfantry);
        raiderHead = Batch(new SphereMesh { Radius = 0.27f, Height = 0.52f, RadialSegments = 6, Rings = 4 }, skinMat, MaxInfantry);
        raiderShield = Batch(new BoxMesh { Size = new Vector3(0.68f, 0.78f, 0.16f) }, darkIronMat, MaxInfantry);
        raiderSplash = Batch(new TorusMesh { InnerRadius = 0.55f, OuterRadius = 0.85f, Rings = 12, RingSegments = 5 }, splashMat, MaxInfantry);

        defBody = Batch(new CapsuleMesh { Radius = 0.36f, Height = 1.32f, RadialSegments = 8 }, blueMat, MaxDefenders);
        defHat = Batch(new CylinderMesh { TopRadius = 0.08f, BottomRadius = 0.38f, Height = 0.36f, RadialSegments = 7 }, goldMat, MaxDefenders);
        defStaff = Batch(new CylinderMesh { TopRadius = 0.07f, BottomRadius = 0.07f, Height = 2.85f, RadialSegments = 6 }, goldMat, MaxDefenders);
        defParry = Batch(new TorusMesh { InnerRadius = 1.15f, OuterRadius = 1.42f, Rings = 16, RingSegments = 5 }, parryMat, MaxDefenders);
        defOrbs = Batch(new SphereMesh { Radius = 0.18f, Height = 0.36f, RadialSegments = 6, Rings = 4 }, orbMat, MaxDefenders * 3);

        archerBody = Batch(new CapsuleMesh { Radius = 0.24f, Height = 1.05f, RadialSegments = 6 }, blueMat, MaxArchers);
        archerHead = Batch(new SphereMesh { Radius = 0.22f, Height = 0.42f, RadialSegments = 6, Rings = 4 }, goldMat, MaxArchers);
        arrowBatch = Batch(new BoxMesh { Size = new Vector3(0.09f, 0.09f, 1.35f) }, arrowMat, MaxArrows);
    }

    public void ClearAll()
    {
        foreach (var kv in heroRigs) kv.Value.Root.QueueFree();
        heroRigs.Clear();
        foreach (var kv in catapultRigs)
        {
            kv.Value.Root.QueueFree();
            kv.Value.AimRing.QueueFree();
            kv.Value.AimArc.QueueFree();
        }
        catapultRigs.Clear();
        arrows.Clear();
    }

    public void SpawnArrow(ArrowEvent ev)
    {
        if (arrows.Count >= MaxArrows) arrows.RemoveAt(0);
        Vector3 s = SiegeMeshBuilder.ToGodot(ev.Start);
        Vector3 e = SiegeMeshBuilder.ToGodot(ev.Target);
        arrows.Add(new FlyingArrow { Start = s, End = e, Duration = Math.Clamp(s.DistanceTo(e) / 28.0, 0.28, 0.85) });
    }

    public void Sync(SiegeSimulation sim, Camera3D cam, List<SiegeEnvironmentBuilder.DistrictFlagRig> districtFlags, double dt)
    {
        animTime += dt;

        // 1. MultiMesh Infantry (Raiders & Sappers) + splash rings
        int rCount = 0, spCount = 0;
        var aliveHeroes = new HashSet<int>();
        foreach (var e in sim.Waves.Enemies)
        {
            if (!e.Alive) continue;
            if (e.Kind == EnemyKind.BatteringRam || e.Kind == EnemyKind.Breaker)
            {
                aliveHeroes.Add(e.Id);
                SyncHeroEnemy(e, cam);
                continue;
            }
            if (rCount >= MaxInfantry) continue;

            Vector3 gp = SiegeMeshBuilder.ToGodot(e.Pos);
            Basis rot;
            if (e.Launched)
            {
                rot = Basis.Identity.Rotated(Vector3.Right, (float)(e.LaunchTime * 9.0)).Rotated(Vector3.Up, (float)(e.LaunchTime * 7.0));
            }
            else if (e.SweptByWater)
            {
                rot = Basis.Identity.Rotated(Vector3.Right, 1.15f).Rotated(Vector3.Up, (float)(e.SweptTime * 4.0));
                if (spCount < MaxInfantry)
                {
                    float ss = 0.85f + 0.35f * (float)Math.Sin(e.SweptTime * 11.0);
                    raiderSplash.Multimesh.SetInstanceTransform(spCount++, new Transform3D(Basis.Identity.Scaled(new Vector3(ss, 1f, ss)), gp + new Vector3(0, 0.22f, 0)));
                }
            }
            else
            {
                float bob = (float)Math.Abs(Math.Sin(e.WalkPhase)) * 0.16f;
                gp.Y += bob;
                rot = Basis.Identity.Rotated(Vector3.Up, (float)e.FacingYaw);
            }

            raiderBody.Multimesh.SetInstanceTransform(rCount, new Transform3D(rot, gp + rot * new Vector3(0, 0.82f, 0)));
            raiderHead.Multimesh.SetInstanceTransform(rCount, new Transform3D(rot, gp + rot * new Vector3(0, 1.62f, 0)));
            raiderShield.Multimesh.SetInstanceTransform(rCount, new Transform3D(rot, gp + rot * new Vector3(-0.36f, 0.95f, 0.30f)));
            rCount++;
        }
        raiderBody.Multimesh.VisibleInstanceCount = rCount;
        raiderHead.Multimesh.VisibleInstanceCount = rCount;
        raiderShield.Multimesh.VisibleInstanceCount = rCount;
        raiderSplash.Multimesh.VisibleInstanceCount = spCount;

        foreach (int id in heroRigs.Keys.Where(id => !aliveHeroes.Contains(id)).ToList())
        {
            heroRigs[id].Root.QueueFree();
            heroRigs.Remove(id);
        }

        // 2. MultiMesh Autonomous Kampfstab Defenders
        int dCount = 0, pCount = 0, oCount = 0;
        foreach (var d in sim.Waves.Defenders)
        {
            if (!d.Alive || dCount >= MaxDefenders) continue;
            Vector3 gp = SiegeMeshBuilder.ToGodot(d.Pos) + new Vector3(0, (float)Math.Abs(Math.Sin(d.WalkPhase)) * 0.16f, 0);
            var rot = Basis.Identity.Rotated(Vector3.Up, (float)d.FacingYaw);
            var staffRot = d.SpinTimer > 0
                ? rot * Basis.Identity.Rotated(Vector3.Right, (float)(d.SpinTimer * 24.0)).Rotated(Vector3.Back, 0.8f)
                : rot * Basis.Identity.Rotated(Vector3.Right, 0.35f + (float)Math.Sin(d.WalkPhase) * 0.18f).Rotated(Vector3.Back, 0.28f);

            defBody.Multimesh.SetInstanceTransform(dCount, new Transform3D(rot, gp + new Vector3(0, 0.88f, 0)));
            defHat.Multimesh.SetInstanceTransform(dCount, new Transform3D(rot, gp + new Vector3(0, 1.88f, 0)));
            defStaff.Multimesh.SetInstanceTransform(dCount, new Transform3D(staffRot, gp + rot * new Vector3(0.45f, 1.15f, 0.15f)));
            dCount++;

            if (d.ParryTimer > 0 && pCount < MaxDefenders)
            {
                float s = 1.0f + 0.5f * (1f - (float)(d.ParryTimer / 0.36));
                defParry.Multimesh.SetInstanceTransform(pCount++, new Transform3D(Basis.Identity.Scaled(new Vector3(s, 1f, s)), gp + new Vector3(0, 1.15f, 0)));
            }
            for (int c = 0; c < d.Charge && oCount < MaxDefenders * 3; c++)
            {
                double a = animTime * 4.5 + c * (Math.PI * 2.0 / 3.0);
                defOrbs.Multimesh.SetInstanceTransform(oCount++, new Transform3D(Basis.Identity, gp + new Vector3((float)Math.Cos(a) * 0.78f, 2.55f, (float)Math.Sin(a) * 0.78f)));
            }
        }
        defBody.Multimesh.VisibleInstanceCount = dCount;
        defHat.Multimesh.VisibleInstanceCount = dCount;
        defStaff.Multimesh.VisibleInstanceCount = dCount;
        defParry.Multimesh.VisibleInstanceCount = pCount;
        defOrbs.Multimesh.VisibleInstanceCount = oCount;

        // 3. MultiMesh Wall-bound Archers
        int aCount = 0;
        foreach (var slot in sim.Waves.Archers)
        {
            if (!slot.Active || aCount >= MaxArchers) continue;
            Vector3 gp = SiegeMeshBuilder.ToGodot(slot.Pos);
            archerBody.Multimesh.SetInstanceTransform(aCount, new Transform3D(Basis.Identity, gp + new Vector3(0, 0.65f, 0)));
            archerHead.Multimesh.SetInstanceTransform(aCount, new Transform3D(Basis.Identity, gp + new Vector3(0, 1.32f, 0)));
            aCount++;
        }
        archerBody.Multimesh.VisibleInstanceCount = aCount;
        archerHead.Multimesh.VisibleInstanceCount = aCount;

        // 4. MultiMesh Flying Arrows
        int flCount = 0;
        for (int i = arrows.Count - 1; i >= 0; i--)
        {
            var a = arrows[i];
            a.Elapsed += dt;
            double u = a.Elapsed / a.Duration;
            if (u >= 1.0) { arrows.RemoveAt(i); continue; }
            float t = (float)u;
            Vector3 p = a.Start.Lerp(a.End, t) + new Vector3(0, 4.5f * t * (1f - t), 0);
            float tN = Math.Min(1f, t + 0.05f);
            Vector3 pN = a.Start.Lerp(a.End, tN) + new Vector3(0, 4.5f * tN * (1f - tN), 0);
            var b = p.DistanceTo(pN) > 0.02f ? Basis.LookingAt(pN - p, Vector3.Up) : Basis.Identity;
            arrowBatch.Multimesh.SetInstanceTransform(flCount++, new Transform3D(b, p));
        }
        arrowBatch.Multimesh.VisibleInstanceCount = flCount;

        // 5. Enemy Catapults
        var aliveCats = new HashSet<int>();
        foreach (var c in sim.Waves.Catapults)
        {
            if (!c.Alive) continue;
            aliveCats.Add(c.Id);
            if (!catapultRigs.TryGetValue(c.Id, out var rig))
            {
                rig = BuildCatapultRig();
                AddChild(rig.Root); AddChild(rig.AimRing); AddChild(rig.AimArc);
                catapultRigs[c.Id] = rig;
            }
            Vector3 gp = SiegeMeshBuilder.ToGodot(c.Pos);
            rig.Root.Position = gp - new Vector3(0, 0.1f, 0);
            rig.Root.LookAt(SiegeMeshBuilder.ToGodot(c.Aiming ? c.AimTarget : new Vector3d(0, SiegeTerrain.WallOuterY, SiegeTerrain.Tier1Z + 2.0)), Vector3.Up);
            rig.Root.RotateY(Mathf.Pi);
            rig.ArmPivot.RotationDegrees = new Vector3(c.Aiming ? -18f : 28f, 0, 0);

            if (c.Aiming)
            {
                rig.AimRing.Visible = true;
                rig.AimRing.Position = SiegeMeshBuilder.ToGodot(c.AimTarget) + new Vector3(0, 0.12f, 0);
                rig.AimArc.Visible = true;
                rig.ArcImm.ClearSurfaces();
                rig.ArcImm.SurfaceBegin(Mesh.PrimitiveType.LineStrip);
                var origin = new Vector3d(c.Pos.x, c.Pos.y, c.Pos.z + 2.4);
                var plan = sim.PlanShotFrom(origin, c.AimTarget, true, true, 2.25);
                for (int i = 0; i <= 20; i++)
                    rig.ArcImm.SurfaceAddVertex(SiegeMeshBuilder.ToGodot(SiegeSimulation.SampleArc(plan, i / 20.0)));
                rig.ArcImm.SurfaceEnd();
            }
            else { rig.AimRing.Visible = false; rig.AimArc.Visible = false; }
            UpdateHpBar(rig.HpBar, rig.HpFill, c.Hp, c.MaxHp, cam, alwaysShow: true);
        }
        foreach (int id in catapultRigs.Keys.Where(id => !aliveCats.Contains(id)).ToList())
        {
            var r = catapultRigs[id];
            r.Root.QueueFree(); r.AimRing.QueueFree(); r.AimArc.QueueFree();
            catapultRigs.Remove(id);
        }

        // 6. Animate District Capture Flagpoles
        foreach (var df in districtFlags)
        {
            var dist = sim.Waves.Districts.FirstOrDefault(d => d.Id == df.DistrictId);
            if (dist == null) continue;
            float height = 1.6f + 4.8f * (float)Math.Abs(dist.Control);
            df.FlagCloth.Position = new Vector3(1.45f, height, 0);
            df.FlagCloth.Rotation = new Vector3(0, (float)Math.Sin(animTime * 2.5 + df.DistrictId) * 0.14f, 0);
            Color col = dist.Owner == DistrictOwner.Defender ? new Color(0.16f, 0.48f, 0.92f)
                      : dist.Owner == DistrictOwner.Enemy ? new Color(0.86f, 0.18f, 0.16f)
                      : new Color(0.96f, 0.72f, 0.18f);
            df.FlagMat.AlbedoColor = col;
            df.RingMat.AlbedoColor = new Color(col, 0.58f);
        }
    }

    private void SyncHeroEnemy(SiegeEnemy e, Camera3D cam)
    {
        if (!heroRigs.TryGetValue(e.Id, out var rig))
        {
            rig = e.Kind == EnemyKind.Breaker ? BuildBreakerRig() : BuildRamRig();
            AddChild(rig.Root);
            heroRigs[e.Id] = rig;
        }
        Vector3 gp = SiegeMeshBuilder.ToGodot(e.Pos);
        rig.Root.Position = gp + new Vector3(0, e.Attacking ? 0.08f : 0f, 0);
        rig.Root.Rotation = new Vector3(0, (float)e.FacingYaw, 0);
        if (e.Kind == EnemyKind.Breaker)
            rig.WeaponPivot.Rotation = new Vector3(e.Attacking ? -0.8f + (float)Math.Sin(e.WalkPhase * 1.5) * 1.2f : (float)Math.Sin(e.WalkPhase) * 0.25f, 0, 0);
        else
            rig.WeaponPivot.Position = new Vector3(0, 1.15f, e.Attacking ? (float)Math.Sin(e.WalkPhase * 1.4) * 0.6f : 0f);
        UpdateHpBar(rig.HpBar, rig.HpFill, e.Hp, e.MaxHp, cam, alwaysShow: true);
    }

    private (Node3D Root, MeshInstance3D Fill) CreateHpBar(float yHeight, float width)
    {
        var bar = new Node3D { Position = new Vector3(0, yHeight, 0), Visible = false };
        bar.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(width, 0.22f, 0.08f) }, MaterialOverride = hpBgMat });
        var fill = new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(width - 0.06f, 0.16f, 0.10f) }, MaterialOverride = hpFillMat };
        bar.AddChild(fill);
        return (bar, fill);
    }

    private static void UpdateHpBar(Node3D bar, MeshInstance3D fill, double hp, double maxHp, Camera3D cam, bool alwaysShow)
    {
        float frac = (float)Math.Clamp(hp / Math.Max(1.0, maxHp), 0.0, 1.0);
        bar.Visible = alwaysShow || frac < 0.99f;
        if (!bar.Visible) return;
        bar.LookAt(cam.GlobalPosition, Vector3.Up);
        fill.Scale = new Vector3(Math.Max(0.02f, frac), 1f, 1f);
    }

    private HeroRig BuildBreakerRig()
    {
        var root = new Node3D();
        // Towering 3.4 m dark-iron Armored Colossal Siege Breaker with glowing red visor & giant hammer
        root.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(1.8f, 2.2f, 1.3f) }, MaterialOverride = darkIronMat, Position = new Vector3(0, 1.7f, 0) });
        root.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(2.4f, 0.85f, 1.4f) }, MaterialOverride = crimsonMat, Position = new Vector3(0, 2.8f, 0) });
        root.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(1.0f, 0.95f, 1.0f) }, MaterialOverride = darkIronMat, Position = new Vector3(0, 3.55f, 0) });
        root.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.75f, 0.20f, 0.14f) }, MaterialOverride = glowRedMat, Position = new Vector3(0, 3.58f, 0.52f) });
        var wp = new Node3D { Position = new Vector3(1.35f, 2.55f, 0.15f) };
        wp.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.12f, BottomRadius = 0.12f, Height = 3.2f, RadialSegments = 6 }, MaterialOverride = enemyWoodMat, Position = new Vector3(0, 0.8f, 0) });
        wp.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.85f, 0.85f, 1.5f) }, MaterialOverride = darkIronMat, Position = new Vector3(0, 2.3f, 0) });
        root.AddChild(wp);
        var (bar, fill) = CreateHpBar(4.7f, 3.0f);
        root.AddChild(bar);
        return new HeroRig { Root = root, WeaponPivot = wp, HpBar = bar, HpFill = fill };
    }

    private HeroRig BuildRamRig()
    {
        var root = new Node3D();
        root.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(2.2f, 1.5f, 3.2f) }, MaterialOverride = enemyWoodMat, Position = new Vector3(0, 1.2f, 0) });
        root.AddChild(new MeshInstance3D { Mesh = new PrismMesh { Size = new Vector3(2.8f, 1.25f, 3.6f) }, MaterialOverride = crimsonMat, Position = new Vector3(0, 2.55f, 0) });
        var wp = new Node3D { Position = new Vector3(0, 1.15f, 0) };
        wp.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.24f, BottomRadius = 0.28f, Height = 4.2f, RadialSegments = 8 }, MaterialOverride = darkIronMat, Rotation = new Vector3(Mathf.Pi * 0.5f, 0, 0) });
        root.AddChild(wp);
        var (bar, fill) = CreateHpBar(3.9f, 2.6f);
        root.AddChild(bar);
        return new HeroRig { Root = root, WeaponPivot = wp, HpBar = bar, HpFill = fill };
    }

    private CatapultRig BuildCatapultRig()
    {
        var (root, armPivot) = SiegeMeshBuilder.BuildCatapult();
        root.Scale = new Vector3(1.25f, 1.25f, 1.25f);
        root.AddChild(SiegeMeshBuilder.BuildBanner(new Vector3(0.95f, 0.6f, 0.85f), new Color(0.80f, 0.14f, 0.12f)));
        var aimRing = new MeshInstance3D { Mesh = new TorusMesh { InnerRadius = 1.85f, OuterRadius = 2.25f, Rings = 22, RingSegments = 8 }, MaterialOverride = aimMat, Visible = false };
        var arcImm = new ImmediateMesh();
        var aimArc = new MeshInstance3D { Mesh = arcImm, MaterialOverride = aimMat, Visible = false };
        var (hpBar, hpFill) = CreateHpBar(3.8f, 2.4f);
        root.AddChild(hpBar);
        return new CatapultRig { Root = root, ArmPivot = armPivot, AimRing = aimRing, AimArc = aimArc, ArcImm = arcImm, HpBar = hpBar, HpFill = hpFill };
    }
}
