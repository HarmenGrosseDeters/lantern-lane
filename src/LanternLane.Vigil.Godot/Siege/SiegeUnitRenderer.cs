using Godot;
using g3;
using LanternLane.Vigil.Core.Siege;

namespace LanternLane.Vigil.Godot.Siege;

/// <summary>
/// High-FPS 512x512 m renderer using MultiMeshInstance3D batches for swarms + articulated rigs for
/// Enemy Catapults, Battering Rams, Colossal Breakers, Siege Towers, War Shamans, and 3 towering Bosses:
///   - BossBreaker  (Ramm-Koloss): 14 m iron juggernaut with molten chest core &amp; giant hammer
///   - BossWarlord  (Belagerungs-Kriegsherr): 12 m crowned crimson tyrant + 28 m aura ring
///   - BossTitan    (Titan-Erschütterer): 22 m Attack-on-Titan-style colossal monster!
/// </summary>
public sealed partial class SiegeUnitRenderer : Node3D
{
    private const int MaxInfantry = 260;
    private const int MaxSpecial = 110;
    private const int MaxDefenders = 36;
    private const int MaxOrbs = 120;
    private const int MaxArchers = 40;
    private const int MaxArrows = 110;

    private MultiMeshInstance3D raiderBodies = null!, raiderHelms = null!;
    private MultiMeshInstance3D sapperPicks = null!;
    private MultiMeshInstance3D powderBarrels = null!, powderSparks = null!;
    private MultiMeshInstance3D shieldPlates = null!;
    private MultiMeshInstance3D grapplerCloaks = null!, grappleLines = null!;
    private MultiMeshInstance3D defenderBodies = null!, defenderStaffs = null!, defenderParries = null!, defenderOrbs = null!;
    private MultiMeshInstance3D archerBodies = null!;
    private MultiMeshInstance3D arrowNodes = null!;

    private readonly Dictionary<int, Node3D> catapultRigs = new();
    private readonly Dictionary<int, Node3D> ramRigs = new();
    private readonly Dictionary<int, (Node3D Root, Node3D Crystal)> shamanRigs = new();
    private readonly Dictionary<int, (Node3D Root, Node3D Bridge)> towerRigs = new();
    private readonly Dictionary<int, (Node3D Root, Node3D Arm, MeshInstance3D ExposedRing, MeshInstance3D CoreMesh, StandardMaterial3D BaseGlowMat)> bossRigs = new();
    private readonly List<(Vector3 From, Vector3 To, double Age, double Life)> arrows = new();

    private StandardMaterial3D matRaider = null!, matHelm = null!;
    private StandardMaterial3D matDefender = null!, matStaff = null!, matOrb = null!, matParry = null!;
    private StandardMaterial3D matArcher = null!, matArrow = null!;
    private StandardMaterial3D matWood = null!, matDarkWood = null!, matIron = null!, matCrimson = null!, matEmber = null!, matCyan = null!;
    private StandardMaterial3D matGoldExposed = null!, matGoldRing = null!;
    private StandardMaterial3D matBarrel = null!, matSpark = null!, matShield = null!, matViolet = null!, matGrappleLine = null!, matEmerald = null!, matEmeraldAura = null!, matRobe = null!, matPick = null!;

    private double clock;

    public override void _Ready()
    {
        matRaider = new StandardMaterial3D { AlbedoColor = new Color(0.84f, 0.22f, 0.16f), Roughness = 0.72f };
        matHelm = new StandardMaterial3D { AlbedoColor = new Color(0.26f, 0.26f, 0.30f), Metallic = 0.65f, Roughness = 0.42f };
        matDefender = new StandardMaterial3D { AlbedoColor = new Color(0.18f, 0.56f, 0.96f), Roughness = 0.62f };
        matStaff = new StandardMaterial3D { AlbedoColor = new Color(0.94f, 0.78f, 0.26f), Metallic = 0.7f, Roughness = 0.30f };
        matOrb = new StandardMaterial3D { AlbedoColor = new Color(1.0f, 0.88f, 0.28f), EmissionEnabled = true, Emission = new Color(1.0f, 0.75f, 0.18f), EmissionEnergyMultiplier = 2.4f };
        matParry = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(1.0f, 0.90f, 0.35f, 0.78f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha };
        matArcher = new StandardMaterial3D { AlbedoColor = new Color(0.22f, 0.62f, 0.94f), Roughness = 0.65f };
        matArrow = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(1.0f, 0.92f, 0.58f) };
        matWood = new StandardMaterial3D { AlbedoColor = new Color(0.46f, 0.30f, 0.16f), Roughness = 0.88f };
        matDarkWood = new StandardMaterial3D { AlbedoColor = new Color(0.26f, 0.18f, 0.12f), Roughness = 0.90f };
        matIron = new StandardMaterial3D { AlbedoColor = new Color(0.22f, 0.23f, 0.26f), Metallic = 0.78f, Roughness = 0.38f };
        matCrimson = new StandardMaterial3D { AlbedoColor = new Color(0.76f, 0.12f, 0.12f), Roughness = 0.62f };
        matEmber = new StandardMaterial3D { AlbedoColor = new Color(1.0f, 0.48f, 0.12f), EmissionEnabled = true, Emission = new Color(1.0f, 0.36f, 0.08f), EmissionEnergyMultiplier = 3.2f };
        matCyan = new StandardMaterial3D { AlbedoColor = new Color(0.28f, 0.88f, 1.0f), EmissionEnabled = true, Emission = new Color(0.22f, 0.80f, 1.0f), EmissionEnergyMultiplier = 2.8f };
        matGoldExposed = new StandardMaterial3D { AlbedoColor = new Color(1.0f, 0.92f, 0.30f), EmissionEnabled = true, Emission = new Color(1.0f, 0.80f, 0.16f), EmissionEnergyMultiplier = 4.2f };
        matGoldRing = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(1.0f, 0.86f, 0.22f, 0.90f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha };
        matBarrel = new StandardMaterial3D { AlbedoColor = new Color(0.78f, 0.42f, 0.12f), Roughness = 0.78f };
        matSpark = new StandardMaterial3D { AlbedoColor = new Color(1.0f, 0.84f, 0.18f), EmissionEnabled = true, Emission = new Color(1.0f, 0.62f, 0.10f), EmissionEnergyMultiplier = 4.0f };
        matShield = new StandardMaterial3D { AlbedoColor = new Color(0.66f, 0.64f, 0.58f), Metallic = 0.82f, Roughness = 0.34f };
        matViolet = new StandardMaterial3D { AlbedoColor = new Color(0.46f, 0.18f, 0.68f), Roughness = 0.65f };
        matGrappleLine = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(0.55f, 0.95f, 1.0f, 0.85f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha };
        matEmerald = new StandardMaterial3D { AlbedoColor = new Color(0.18f, 0.96f, 0.48f), EmissionEnabled = true, Emission = new Color(0.12f, 0.92f, 0.42f), EmissionEnergyMultiplier = 3.2f };
        matEmeraldAura = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(0.18f, 0.94f, 0.46f, 0.48f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha };
        matRobe = new StandardMaterial3D { AlbedoColor = new Color(0.24f, 0.16f, 0.34f), Roughness = 0.82f };
        matPick = new StandardMaterial3D { AlbedoColor = new Color(0.86f, 0.66f, 0.24f), Metallic = 0.70f, Roughness = 0.38f };

        MultiMeshInstance3D MakeBatch(Mesh mesh, Material mat, int cap, bool shadows = true)
        {
            var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = mesh, InstanceCount = cap, VisibleInstanceCount = 0 };
            var inst = new MultiMeshInstance3D { Multimesh = mm, MaterialOverride = mat, CastShadow = shadows ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off };
            AddChild(inst);
            return inst;
        }

        raiderBodies = MakeBatch(new CapsuleMesh { Radius = 1.05f, Height = 4.0f, RadialSegments = 6, Rings = 2 }, matRaider, MaxInfantry);
        raiderHelms = MakeBatch(new SphereMesh { Radius = 0.90f, Height = 1.7f, RadialSegments = 6, Rings = 3 }, matHelm, MaxInfantry, false);
        sapperPicks = MakeBatch(new BoxMesh { Size = new Vector3(3.2f, 0.55f, 0.65f) }, matPick, MaxSpecial, false);
        powderBarrels = MakeBatch(new CylinderMesh { TopRadius = 1.25f, BottomRadius = 1.25f, Height = 2.8f, RadialSegments = 10 }, matBarrel, MaxSpecial);
        powderSparks = MakeBatch(new SphereMesh { Radius = 0.65f, Height = 1.3f, RadialSegments = 6, Rings = 3 }, matSpark, MaxSpecial, false);
        shieldPlates = MakeBatch(new BoxMesh { Size = new Vector3(3.2f, 4.4f, 0.55f) }, matShield, MaxSpecial);
        grapplerCloaks = MakeBatch(new PrismMesh { Size = new Vector3(3.4f, 3.6f, 1.4f) }, matViolet, MaxSpecial, false);
        grappleLines = MakeBatch(new CylinderMesh { TopRadius = 0.18f, BottomRadius = 0.18f, Height = 16.0f, RadialSegments = 6 }, matGrappleLine, MaxSpecial, false);

        defenderBodies = MakeBatch(new CapsuleMesh { Radius = 1.15f, Height = 4.4f, RadialSegments = 6, Rings = 2 }, matDefender, MaxDefenders);
        defenderStaffs = MakeBatch(new CylinderMesh { TopRadius = 0.18f, BottomRadius = 0.18f, Height = 7.2f, RadialSegments = 6 }, matStaff, MaxDefenders, false);
        defenderParries = MakeBatch(new TorusMesh { InnerRadius = 3.6f, OuterRadius = 4.6f, Rings = 18, RingSegments = 5 }, matParry, MaxDefenders, false);
        defenderOrbs = MakeBatch(new SphereMesh { Radius = 0.55f, Height = 1.1f, RadialSegments = 6, Rings = 3 }, matOrb, MaxOrbs, false);
        archerBodies = MakeBatch(new CapsuleMesh { Radius = 0.95f, Height = 3.6f, RadialSegments = 6, Rings = 2 }, matArcher, MaxArchers, false);
        arrowNodes = MakeBatch(new BoxMesh { Size = new Vector3(0.26f, 0.26f, 3.2f) }, matArrow, MaxArrows, false);
    }

    public void ClearAll()
    {
        foreach (var kv in catapultRigs) kv.Value.QueueFree();
        catapultRigs.Clear();
        foreach (var kv in ramRigs) kv.Value.QueueFree();
        ramRigs.Clear();
        foreach (var kv in shamanRigs) kv.Value.Root.QueueFree();
        shamanRigs.Clear();
        foreach (var kv in towerRigs) kv.Value.Root.QueueFree();
        towerRigs.Clear();
        foreach (var kv in bossRigs) kv.Value.Root.QueueFree();
        bossRigs.Clear();
        arrows.Clear();
    }

    public void SpawnArrow(ArrowShot shot)
    {
        arrows.Add((SiegeMeshBuilder.ToGodot(shot.From), SiegeMeshBuilder.ToGodot(shot.To), 0.0, Math.Max(0.25, shot.From.Distance(shot.To) / shot.Speed)));
    }

    public void Sync(SiegeSimulation sim, Camera3D cam, List<SiegeEnvironmentBuilder.DistrictFlagRig> districtFlags, double dt)
    {
        clock += dt;

        // 1. MultiMesh infantry + distinctive class props + articulated rigs
        int ri = 0, pickIdx = 0, barrelIdx = 0, sparkIdx = 0, shieldIdx = 0, cloakIdx = 0, lineIdx = 0;
        var seenRams = new HashSet<int>();
        var seenShamans = new HashSet<int>();
        var seenTowers = new HashSet<int>();
        var seenBosses = new HashSet<int>();
        foreach (var e in sim.Waves.Enemies)
        {
            if (!e.Alive) continue;
            if (e.IsBoss)
            {
                seenBosses.Add(e.Id);
                SyncBoss(e);
                continue;
            }
            if (e.Kind == EnemyKind.SiegeTower)
            {
                seenTowers.Add(e.Id);
                SyncSiegeTower(e);
                continue;
            }
            if (e.Kind == EnemyKind.WarShaman)
            {
                seenShamans.Add(e.Id);
                SyncShaman(e);
                continue;
            }
            if (e.Kind == EnemyKind.BatteringRam || e.Kind == EnemyKind.Breaker)
            {
                seenRams.Add(e.Id);
                SyncHeavyRig(e);
                continue;
            }
            if (ri >= MaxInfantry) continue;
            var gp = SiegeMeshBuilder.ToGodot(e.Pos);
            float toyScale = sim.Mode == SiegeMode.Toybox ? 1.28f : 1.0f;
            float bob = e.Launched ? 0f : (float)Math.Abs(Math.Sin(e.WalkPhase)) * 0.65f * toyScale;
            var basis = Basis.Identity.Rotated(Vector3.Up, (float)-e.FacingYaw);
            if (e.Launched) basis = basis.Rotated(Vector3.Right, (float)(e.LaunchTime * 9.0));
            basis = basis.Scaled(new Vector3(toyScale, toyScale, toyScale));
            Vector3 bodyPos = gp + new Vector3(0, 2.0f * toyScale + bob, 0);
            raiderBodies.Multimesh.SetInstanceTransform(ri, new Transform3D(basis, bodyPos));

            Color bodyCol = e.Kind switch
            {
                EnemyKind.Sapper => new Color(0.95f, 0.62f, 0.16f),
                EnemyKind.PowderRunner => e.FuseWet ? new Color(0.38f, 0.44f, 0.56f) : new Color(1.0f, 0.46f, 0.10f),
                EnemyKind.ShieldBearer => new Color(0.34f, 0.36f, 0.42f),
                EnemyKind.Grappler => new Color(0.58f, 0.22f, 0.84f),
                _ => e.WarlordBuffed ? new Color(1.0f, 0.42f, 0.14f) : new Color(0.86f, 0.22f, 0.16f)
            };
            raiderBodies.Multimesh.SetInstanceColor(ri, bodyCol);
            raiderHelms.Multimesh.SetInstanceTransform(ri, new Transform3D(basis, gp + new Vector3(0, 4.1f * toyScale + bob, 0)));
            ri++;

            if (e.Kind == EnemyKind.Sapper && pickIdx < MaxSpecial)
            {
                var pBasis = basis.Rotated(Vector3.Forward, (float)Math.Sin(e.WalkPhase) * 0.35f);
                sapperPicks.Multimesh.SetInstanceTransform(pickIdx++, new Transform3D(pBasis, gp + new Vector3(0, 5.2f + bob, 0)));
            }
            else if (e.Kind == EnemyKind.PowderRunner && barrelIdx < MaxSpecial)
            {
                powderBarrels.Multimesh.SetInstanceTransform(barrelIdx++, new Transform3D(basis, gp + new Vector3(0, 5.4f + bob, 0)));
                if (!e.FuseWet && sparkIdx < MaxSpecial)
                {
                    float pulse = 0.85f + 0.35f * (float)Math.Abs(Math.Sin(clock * 14.0 + e.Id));
                    powderSparks.Multimesh.SetInstanceTransform(sparkIdx++, new Transform3D(Basis.Identity.Scaled(new Vector3(pulse, pulse, pulse)), gp + new Vector3(0, 7.2f + bob, 0)));
                }
            }
            else if (e.Kind == EnemyKind.ShieldBearer && shieldIdx < MaxSpecial)
            {
                var fwd = basis * new Vector3(0, 0, -1.75f);
                shieldPlates.Multimesh.SetInstanceTransform(shieldIdx++, new Transform3D(basis, gp + fwd + new Vector3(0, 2.5f + bob * 0.4f, 0)));
            }
            else if (e.Kind == EnemyKind.Grappler && cloakIdx < MaxSpecial)
            {
                grapplerCloaks.Multimesh.SetInstanceTransform(cloakIdx++, new Transform3D(basis, gp + new Vector3(0, 2.8f + bob, 0)));
                if (e.Scaling && lineIdx < MaxSpecial)
                    grappleLines.Multimesh.SetInstanceTransform(lineIdx++, new Transform3D(Basis.Identity, gp + new Vector3(0, 8.0f, 0)));
            }
        }
        raiderBodies.Multimesh.VisibleInstanceCount = ri;
        raiderHelms.Multimesh.VisibleInstanceCount = ri;
        sapperPicks.Multimesh.VisibleInstanceCount = pickIdx;
        powderBarrels.Multimesh.VisibleInstanceCount = barrelIdx;
        powderSparks.Multimesh.VisibleInstanceCount = sparkIdx;
        shieldPlates.Multimesh.VisibleInstanceCount = shieldIdx;
        grapplerCloaks.Multimesh.VisibleInstanceCount = cloakIdx;
        grappleLines.Multimesh.VisibleInstanceCount = lineIdx;

        // 2. Staff Defenders + spinning staves + parry flashes + charge orbs
        int di = 0, pi = 0, oi = 0;
        foreach (var d in sim.Waves.Defenders)
        {
            if (!d.Alive || di >= MaxDefenders) continue;
            var gp = SiegeMeshBuilder.ToGodot(d.Pos);
            float bob = (float)Math.Abs(Math.Sin(d.WalkPhase)) * 0.55f;
            var b = Basis.Identity.Rotated(Vector3.Up, (float)-d.FacingYaw);
            defenderBodies.Multimesh.SetInstanceTransform(di, new Transform3D(b, gp + new Vector3(0, 2.2f + bob, 0)));
            defenderBodies.Multimesh.SetInstanceColor(di, new Color(0.18f, 0.56f, 0.96f));
            var sb = b.Rotated(Vector3.Forward, (float)d.StaffSpin);
            defenderStaffs.Multimesh.SetInstanceTransform(di, new Transform3D(sb, gp + new Vector3(0, 2.9f + bob, 0)));
            di++;

            if (d.ParryFlashTimer > 0 && pi < MaxDefenders)
                defenderParries.Multimesh.SetInstanceTransform(pi++, new Transform3D(Basis.Identity, gp + new Vector3(0, 2.6f, 0)));

            for (int c = 0; c < d.Charge && oi < MaxOrbs; c++)
            {
                double ang = clock * 4.2 + c * (Math.PI * 2.0 / Math.Max(1, d.Charge));
                var op = gp + new Vector3((float)Math.Cos(ang) * 2.6f, 4.6f + bob, (float)Math.Sin(ang) * 2.6f);
                defenderOrbs.Multimesh.SetInstanceTransform(oi++, new Transform3D(Basis.Identity, op));
            }
        }
        defenderBodies.Multimesh.VisibleInstanceCount = di;
        defenderStaffs.Multimesh.VisibleInstanceCount = di;
        defenderParries.Multimesh.VisibleInstanceCount = pi;
        defenderOrbs.Multimesh.VisibleInstanceCount = oi;

        // 3. Wall Archers
        int ai = 0;
        foreach (var a in sim.Waves.Archers)
        {
            if (!a.Active || ai >= MaxArchers) continue;
            archerBodies.Multimesh.SetInstanceTransform(ai++, new Transform3D(Basis.Identity, SiegeMeshBuilder.ToGodot(a.Pos) + new Vector3(0, 1.8f, 0)));
        }
        archerBodies.Multimesh.VisibleInstanceCount = ai;

        // 4. Arrows
        int arIdx = 0;
        for (int i = arrows.Count - 1; i >= 0; i--)
        {
            var (from, to, age, life) = arrows[i];
            age += dt;
            if (age >= life) { arrows.RemoveAt(i); continue; }
            arrows[i] = (from, to, age, life);
            if (arIdx >= MaxArrows) continue;
            float t = (float)(age / life);
            var p = from.Lerp(to, t) + new Vector3(0, 8.0f * t * (1f - t), 0);
            var dir = (to - from).Normalized();
            var b = dir.LengthSquared() > 0.01f ? Basis.LookingAt(dir, Vector3.Up) : Basis.Identity;
            arrowNodes.Multimesh.SetInstanceTransform(arIdx++, new Transform3D(b, p));
        }
        arrowNodes.Multimesh.VisibleInstanceCount = arIdx;

        // 5. Enemy Catapults
        var seenCats = new HashSet<int>();
        foreach (var c in sim.Waves.Catapults)
        {
            if (!c.Alive) continue;
            seenCats.Add(c.Id);
            if (!catapultRigs.TryGetValue(c.Id, out var rig))
            {
                (rig, _) = SiegeMeshBuilder.BuildCatapult();
                rig.Scale = new Vector3(2.4f, 2.4f, 2.4f);
                AddChild(rig);
                catapultRigs[c.Id] = rig;
            }
            rig.Position = SiegeMeshBuilder.ToGodot(c.Pos);
            rig.LookAt(Vector3.Zero + new Vector3(0, rig.Position.Y, 0), Vector3.Up);
            rig.RotateY(Mathf.Pi);
        }
        foreach (var dead in catapultRigs.Keys.Where(k => !seenCats.Contains(k)).ToList())
        { catapultRigs[dead].QueueFree(); catapultRigs.Remove(dead); }

        foreach (var dead in ramRigs.Keys.Where(k => !seenRams.Contains(k)).ToList())
        { ramRigs[dead].QueueFree(); ramRigs.Remove(dead); }

        foreach (var dead in shamanRigs.Keys.Where(k => !seenShamans.Contains(k)).ToList())
        { shamanRigs[dead].Root.QueueFree(); shamanRigs.Remove(dead); }

        foreach (var dead in towerRigs.Keys.Where(k => !seenTowers.Contains(k)).ToList())
        { towerRigs[dead].Root.QueueFree(); towerRigs.Remove(dead); }

        foreach (var dead in bossRigs.Keys.Where(k => !seenBosses.Contains(k)).ToList())
        { bossRigs[dead].Root.QueueFree(); bossRigs.Remove(dead); }

        // 6. Animate District Capture Flagpoles
        foreach (var rig in districtFlags)
        {
            var d = sim.Waves.Districts.FirstOrDefault(x => x.Id == rig.DistrictId);
            if (d == null) continue;
            Color col = d.Owner switch
            {
                DistrictOwner.Defender => new Color(0.18f, 0.58f, 0.98f),
                DistrictOwner.Enemy => new Color(0.88f, 0.18f, 0.16f),
                _ => new Color(0.96f, 0.72f, 0.18f)
            };
            rig.FlagMat.AlbedoColor = col;
            rig.FlagMat.Emission = col * 0.7f;
            rig.RingMat.AlbedoColor = new Color(col, 0.65f);
            float heightFrac = (float)Math.Clamp(Math.Abs(d.Control), 0.15, 1.0);
            rig.FlagCloth.Position = new Vector3(4.5f, 4.0f + heightFrac * 13.5f, 0);
            rig.FlagCloth.Rotation = new Vector3(0, (float)Math.Sin(clock * 2.8 + d.Id) * 0.16f, 0);
        }
    }

    private void SyncShaman(SiegeEnemy e)
    {
        if (!shamanRigs.TryGetValue(e.Id, out var entry))
        {
            var root = new Node3D();
            // Tall violet-emerald robed figure (7.5 m)
            root.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 1.0f, BottomRadius = 2.0f, Height = 5.6f, RadialSegments = 8 }, MaterialOverride = matRobe, Position = new Vector3(0, 2.8f, 0) });
            root.AddChild(new MeshInstance3D { Mesh = new SphereMesh { Radius = 1.1f, Height = 2.1f, RadialSegments = 8, Rings = 4 }, MaterialOverride = matRobe, Position = new Vector3(0, 6.4f, 0) });
            root.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.22f, BottomRadius = 0.22f, Height = 8.4f, RadialSegments = 6 }, MaterialOverride = matEmerald, Position = new Vector3(1.8f, 4.2f, 0) });
            var crystal = new Node3D { Position = new Vector3(0, 9.2f, 0) };
            crystal.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(1.4f, 2.1f, 1.4f) }, MaterialOverride = matEmerald, RotationDegrees = new Vector3(45, 0, 45) });
            root.AddChild(crystal);
            // 22 m glowing emerald healing aura ring on ground
            root.AddChild(new MeshInstance3D
            {
                Mesh = new TorusMesh { InnerRadius = 20.6f, OuterRadius = 22.0f, Rings = 40, RingSegments = 5 },
                MaterialOverride = matEmeraldAura,
                Position = new Vector3(0, 0.7f, 0)
            });
            AddChild(root);
            entry = (root, crystal);
            shamanRigs[e.Id] = entry;
        }
        entry.Root.Position = SiegeMeshBuilder.ToGodot(e.Pos);
        entry.Crystal.Rotation = new Vector3(0, (float)(clock * 2.4 + e.Id), 0);
        entry.Crystal.Position = new Vector3(0, 9.2f + (float)Math.Sin(clock * 3.5 + e.Id) * 0.5f, 0);
    }

    private void SyncSiegeTower(SiegeEnemy e)
    {
        if (!towerRigs.TryGetValue(e.Id, out var entry))
        {
            var root = new Node3D();
            // 17 m tall wheeled timber & iron multi-story Siege Tower
            root.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(7.2f, 16.5f, 7.2f) }, MaterialOverride = matDarkWood, Position = new Vector3(0, 9.2f, 0) });
            root.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(8.0f, 1.8f, 8.0f) }, MaterialOverride = matIron, Position = new Vector3(0, 17.6f, 0) });
            root.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(7.8f, 1.2f, 7.8f) }, MaterialOverride = matWood, Position = new Vector3(0, 10.5f, 0) });
            // 4 corner wheels
            foreach (var (wx, wz) in new[] { (-3.9f, -2.6f), (3.9f, -2.6f), (-3.9f, 2.6f), (3.9f, 2.6f) })
                root.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 1.6f, BottomRadius = 1.6f, Height = 0.9f, RadialSegments = 10 }, MaterialOverride = matWood, RotationDegrees = new Vector3(0, 0, 90), Position = new Vector3(wx, 1.6f, wz) });
            // Twin crimson top flags
            foreach (float fx in new[] { -2.8f, 2.8f })
            {
                root.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.18f, BottomRadius = 0.22f, Height = 5.5f }, MaterialOverride = matIron, Position = new Vector3(fx, 21.0f, 0) });
                root.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.25f, 2.4f, 3.8f) }, MaterialOverride = matCrimson, Position = new Vector3(fx, 22.8f, -1.8f) });
            }
            // Hinged front drawbridge plank (pivots flat onto wall crest when BridgeDeployed!)
            var bridgePivot = new Node3D { Position = new Vector3(0, 16.5f, 3.6f) };
            bridgePivot.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(5.6f, 0.7f, 10.5f) }, MaterialOverride = matWood, Position = new Vector3(0, 0, 5.2f) });
            root.AddChild(bridgePivot);

            AddChild(root);
            entry = (root, bridgePivot);
            towerRigs[e.Id] = entry;
        }
        entry.Root.Position = SiegeMeshBuilder.ToGodot(e.Pos);
        entry.Root.Rotation = new Vector3(0, (float)(-e.FacingYaw + Math.PI), 0);
        entry.Bridge.RotationDegrees = new Vector3(e.BridgeDeployed ? 4f : -78f, 0, 0);
    }

    private void SyncHeavyRig(SiegeEnemy e)
    {
        if (!ramRigs.TryGetValue(e.Id, out var rig))
        {
            rig = new Node3D();
            if (e.Kind == EnemyKind.Breaker)
            {
                rig.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(4.8f, 6.2f, 3.6f) }, MaterialOverride = matIron, Position = new Vector3(0, 4.2f, 0) });
                rig.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(6.8f, 2.2f, 4.0f) }, MaterialOverride = matCrimson, Position = new Vector3(0, 6.6f, 0) });
                rig.AddChild(new MeshInstance3D { Mesh = new SphereMesh { Radius = 1.4f, Height = 2.6f }, MaterialOverride = matIron, Position = new Vector3(0, 8.2f, 0) });
                rig.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(1.6f, 0.5f, 0.4f) }, MaterialOverride = matEmber, Position = new Vector3(0, 8.2f, 1.35f) });
            }
            else
            {
                rig.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(5.6f, 3.8f, 10.5f) }, MaterialOverride = matDarkWood, Position = new Vector3(0, 2.8f, 0) });
                rig.AddChild(new MeshInstance3D { Mesh = new PrismMesh { Size = new Vector3(6.6f, 2.8f, 11.2f) }, MaterialOverride = matCrimson, Position = new Vector3(0, 6.0f, 0) });
                rig.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.85f, BottomRadius = 0.85f, Height = 12.0f }, MaterialOverride = matWood, RotationDegrees = new Vector3(90, 0, 0), Position = new Vector3(0, 2.6f, 1.6f) });
            }
            AddChild(rig);
            ramRigs[e.Id] = rig;
        }
        rig.Position = SiegeMeshBuilder.ToGodot(e.Pos);
        rig.Rotation = new Vector3(0, (float)(-e.FacingYaw + Math.PI), 0);
    }

    private void SyncBoss(SiegeEnemy e)
    {
        if (!bossRigs.TryGetValue(e.Id, out var entry))
        {
            var root = new Node3D();
            var armPivot = new Node3D();
            bool isTitan = e.Kind == EnemyKind.BossTitan;
            bool isWarlord = e.Kind == EnemyKind.BossWarlord;

            float scale = isTitan ? 2.4f : isWarlord ? 1.45f : 1.75f;
            var bodyMat = isTitan ? new StandardMaterial3D { AlbedoColor = new Color(0.28f, 0.24f, 0.22f), Roughness = 0.72f } : isWarlord ? matCrimson : matIron;
            var glowMat = isTitan ? matCyan : matEmber;

            // Legs
            root.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 1.2f * scale, BottomRadius = 1.4f * scale, Height = 4.2f * scale }, MaterialOverride = bodyMat, Position = new Vector3(-1.3f * scale, 2.1f * scale, 0) });
            root.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 1.2f * scale, BottomRadius = 1.4f * scale, Height = 4.2f * scale }, MaterialOverride = bodyMat, Position = new Vector3(1.3f * scale, 2.1f * scale, 0) });
            // Torso + Glowing Rune Core
            root.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(4.6f * scale, 5.2f * scale, 3.0f * scale) }, MaterialOverride = bodyMat, Position = new Vector3(0, 6.2f * scale, 0) });
            var coreMesh = new MeshInstance3D { Mesh = new SphereMesh { Radius = 1.15f * scale, Height = 2.2f * scale }, MaterialOverride = glowMat, Position = new Vector3(0, 6.4f * scale, 1.4f * scale) };
            root.AddChild(coreMesh);
            // Golden Stagger / Exposed Halo Ring (visible when ExposedTimer > 0!)
            var exposedRing = new MeshInstance3D
            {
                Mesh = new TorusMesh { InnerRadius = 4.8f * scale, OuterRadius = 5.6f * scale, Rings = 28, RingSegments = 6 },
                MaterialOverride = matGoldRing,
                Position = new Vector3(0, 1.2f, 0),
                Visible = false
            };
            root.AddChild(exposedRing);
            // Huge Shoulder Pauldrons
            root.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(7.6f * scale, 2.0f * scale, 3.4f * scale) }, MaterialOverride = isWarlord ? matIron : matCrimson, Position = new Vector3(0, 8.2f * scale, 0) });
            // Head + Glowing Visor/Eyes
            root.AddChild(new MeshInstance3D { Mesh = new SphereMesh { Radius = 1.35f * scale, Height = 2.5f * scale }, MaterialOverride = bodyMat, Position = new Vector3(0, 9.8f * scale, 0) });
            root.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(1.8f * scale, 0.45f * scale, 0.4f * scale) }, MaterialOverride = glowMat, Position = new Vector3(0, 9.9f * scale, 1.25f * scale) });

            // Swinging Weapon / Titan Fist Arm
            armPivot.Position = new Vector3(3.2f * scale, 7.8f * scale, 0);
            armPivot.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(1.5f * scale, 5.2f * scale, 1.5f * scale) }, MaterialOverride = bodyMat, Position = new Vector3(0, -2.4f * scale, 0) });
            if (!isTitan)
                armPivot.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(2.8f * scale, 1.8f * scale, 4.2f * scale) }, MaterialOverride = matIron, Position = new Vector3(0, -5.0f * scale, 0.8f * scale) });
            root.AddChild(armPivot);

            // Command Aura Ring on ground for Warlord (28 m radius!)
            if (isWarlord)
            {
                root.AddChild(new MeshInstance3D
                {
                    Mesh = new TorusMesh { InnerRadius = 26.5f, OuterRadius = 28.0f, Rings = 40, RingSegments = 4 },
                    MaterialOverride = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(1.0f, 0.25f, 0.16f, 0.42f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha },
                    Position = new Vector3(0, 0.6f, 0)
                });
            }

            AddChild(root);
            entry = (root, armPivot, exposedRing, coreMesh, glowMat);
            bossRigs[e.Id] = entry;
        }

        bool exposed = e.ExposedTimer > 0.0;
        entry.ExposedRing.Visible = exposed;
        if (exposed)
        {
            float pulse = 1.0f + 0.12f * (float)Math.Sin(clock * 10.0);
            entry.ExposedRing.Scale = new Vector3(pulse, 1.0f, pulse);
        }
        entry.CoreMesh.MaterialOverride = exposed ? matGoldExposed : entry.BaseGlowMat;

        entry.Root.Position = SiegeMeshBuilder.ToGodot(e.Pos);
        entry.Root.Rotation = new Vector3(0, (float)(-e.FacingYaw + Math.PI), 0);
        entry.Arm.RotationDegrees = new Vector3(e.Attacking ? (float)(Math.Sin(clock * 8.0) * 65.0) : (float)(Math.Sin(e.WalkPhase) * 20.0), 0, 0);
    }
}
