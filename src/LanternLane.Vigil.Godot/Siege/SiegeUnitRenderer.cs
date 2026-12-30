using Godot;
using g3;
using LanternLane.Vigil.Core.Siege;

namespace LanternLane.Vigil.Godot.Siege;

/// <summary>
/// Renders live siege enemies (Raiders, Sappers, Battering Rams, tumbling launched enemies),
/// autonomous Kampfstab defenders (spinning brass staff, orbiting charge orbs, golden parry flash),
/// Enemy Catapults with aiming arcs, wall-bound Castle Archers, flying arrows, splash rings, and minimal HP bars.
/// </summary>
public sealed partial class SiegeUnitRenderer : Node3D
{
    private sealed class EnemyRig
    {
        public required Node3D Root;
        public required Node3D ToolPivot;
        public required MeshInstance3D SplashRing;
        public required Node3D HpBar;
        public required MeshInstance3D HpFill;
    }

    private sealed class DefenderRig
    {
        public required Node3D Root;
        public required Node3D StaffPivot;
        public required MeshInstance3D ParryRing;
        public required MeshInstance3D[] Orbs;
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
        public required Node3D Node;
        public Vector3 Start;
        public Vector3 End;
        public double Elapsed;
        public double Duration;
    }

    private readonly Dictionary<int, EnemyRig> enemyRigs = new();
    private readonly Dictionary<int, DefenderRig> defenderRigs = new();
    private readonly Dictionary<int, CatapultRig> catapultRigs = new();
    private readonly List<Node3D> archerNodes = new();
    private readonly List<FlyingArrow> arrows = new();

    private StandardMaterial3D crimsonMat = null!;
    private StandardMaterial3D enemyWoodMat = null!;
    private StandardMaterial3D darkIronMat = null!;
    private StandardMaterial3D skinMat = null!;
    private StandardMaterial3D sapperHoodMat = null!;
    private StandardMaterial3D blueDefenderMat = null!;
    private StandardMaterial3D goldMat = null!;
    private StandardMaterial3D orbGlowMat = null!;
    private StandardMaterial3D parryRingMat = null!;
    private StandardMaterial3D arrowWoodMat = null!;
    private StandardMaterial3D splashMat = null!;
    private StandardMaterial3D aimMat = null!;
    private StandardMaterial3D hpBgMat = null!;
    private StandardMaterial3D hpFillMat = null!;
    private StandardMaterial3D hpFriendlyMat = null!;
    private double animTime;

    public override void _Ready()
    {
        crimsonMat = new StandardMaterial3D { AlbedoColor = new Color(0.68f, 0.14f, 0.12f), Roughness = 0.72f };
        enemyWoodMat = new StandardMaterial3D { AlbedoColor = new Color(0.24f, 0.15f, 0.10f), Roughness = 0.88f };
        darkIronMat = new StandardMaterial3D { AlbedoColor = new Color(0.22f, 0.24f, 0.28f), Metallic = 0.65f, Roughness = 0.42f };
        skinMat = new StandardMaterial3D { AlbedoColor = new Color(0.80f, 0.64f, 0.50f), Roughness = 0.85f };
        sapperHoodMat = new StandardMaterial3D { AlbedoColor = new Color(0.32f, 0.28f, 0.16f), Roughness = 0.90f };
        blueDefenderMat = new StandardMaterial3D { AlbedoColor = new Color(0.16f, 0.42f, 0.80f), Roughness = 0.68f };
        goldMat = new StandardMaterial3D { AlbedoColor = new Color(0.92f, 0.74f, 0.24f), Metallic = 0.55f, Roughness = 0.36f };
        orbGlowMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(1.0f, 0.88f, 0.34f),
            EmissionEnabled = true,
            Emission = new Color(1.0f, 0.76f, 0.20f),
            EmissionEnergyMultiplier = 2.6f
        };
        parryRingMat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = new Color(1.0f, 0.86f, 0.28f, 0.90f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha
        };
        arrowWoodMat = new StandardMaterial3D
        {
            AlbedoColor = new Color(1.0f, 0.88f, 0.55f),
            EmissionEnabled = true,
            Emission = new Color(1.0f, 0.76f, 0.30f),
            EmissionEnergyMultiplier = 1.4f
        };
        splashMat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = new Color(0.84f, 0.95f, 1.0f, 0.85f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha
        };
        aimMat = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = new Color(1.0f, 0.28f, 0.18f, 0.82f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha
        };
        hpBgMat = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(0.08f, 0.08f, 0.10f, 0.85f) };
        hpFillMat = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(0.88f, 0.22f, 0.18f, 0.95f) };
        hpFriendlyMat = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(0.28f, 0.72f, 0.96f, 0.95f) };
    }

    public void ClearAll()
    {
        foreach (var kv in enemyRigs) kv.Value.Root.QueueFree();
        enemyRigs.Clear();
        foreach (var kv in defenderRigs) kv.Value.Root.QueueFree();
        defenderRigs.Clear();
        foreach (var kv in catapultRigs)
        {
            kv.Value.Root.QueueFree();
            kv.Value.AimRing.QueueFree();
            kv.Value.AimArc.QueueFree();
        }
        catapultRigs.Clear();
        foreach (var n in archerNodes) n.QueueFree();
        archerNodes.Clear();
        foreach (var a in arrows) a.Node.QueueFree();
        arrows.Clear();
    }

    public void SpawnArrow(ArrowEvent ev)
    {
        var node = new Node3D();
        node.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(0.06f, 0.06f, 0.85f) },
            MaterialOverride = arrowWoodMat
        });
        AddChild(node);
        Vector3 s = SiegeMeshBuilder.ToGodot(ev.Start);
        Vector3 e = SiegeMeshBuilder.ToGodot(ev.Target);
        double dist = s.DistanceTo(e);
        arrows.Add(new FlyingArrow { Node = node, Start = s, End = e, Duration = Math.Clamp(dist / 22.0, 0.28, 0.75) });
    }

    public void Sync(SiegeSimulation sim, Camera3D cam, double dt)
    {
        animTime += dt;

        // 1. Enemies (Raiders, Sappers, Battering Rams)
        var aliveEnemies = new HashSet<int>();
        foreach (var e in sim.Waves.Enemies)
        {
            if (!e.Alive) continue;
            aliveEnemies.Add(e.Id);
            if (!enemyRigs.TryGetValue(e.Id, out var rig))
            {
                rig = BuildEnemyRig(e.Kind);
                AddChild(rig.Root);
                enemyRigs[e.Id] = rig;
            }

            Vector3 gp = SiegeMeshBuilder.ToGodot(e.Pos);
            if (e.Launched)
            {
                // Soaring, wildly tumbling launched enemy for clear friendly-fire bowling readability!
                rig.Root.Position = gp;
                rig.Root.Rotation = new Vector3((float)(e.LaunchTime * 9.0), (float)(e.LaunchTime * 7.0), 0.8f);
                rig.SplashRing.Visible = false;
            }
            else if (e.SweptByWater)
            {
                rig.Root.Position = gp;
                rig.Root.Rotation = new Vector3(1.1f, (float)(e.SweptTime * 3.8), 0.4f);
                rig.SplashRing.Visible = true;
                float s = 0.85f + 0.35f * (float)Math.Sin(e.SweptTime * 11.0);
                rig.SplashRing.Scale = new Vector3(s, 1f, s);
            }
            else
            {
                float bob = (float)Math.Abs(Math.Sin(e.WalkPhase)) * (e.Kind == EnemyKind.BatteringRam ? 0.05f : 0.14f);
                rig.Root.Position = gp + new Vector3(0, bob, 0);
                rig.Root.Rotation = new Vector3(0, (float)e.FacingYaw, 0);
                rig.SplashRing.Visible = false;
            }

            if (e.Kind == EnemyKind.BatteringRam)
            {
                float thrust = e.Attacking ? (float)Math.Sin(e.WalkPhase * 1.4) * 0.48f : 0f;
                rig.ToolPivot.Position = new Vector3(0, 0.85f, thrust);
            }
            else
            {
                float swing = e.Attacking ? -0.9f + (float)Math.Sin(e.WalkPhase * 1.8) * 0.95f : (float)Math.Sin(e.WalkPhase) * 0.18f;
                rig.ToolPivot.Rotation = new Vector3(swing, 0, 0);
            }

            UpdateHpBar(rig.HpBar, rig.HpFill, e.Hp, e.MaxHp, cam, alwaysShowWhenRam: e.Kind == EnemyKind.BatteringRam);
        }

        foreach (int id in enemyRigs.Keys.Where(id => !aliveEnemies.Contains(id)).ToList())
        {
            enemyRigs[id].Root.QueueFree();
            enemyRigs.Remove(id);
        }

        // 2. Autonomous Kampfstab Staff Defenders
        var aliveDefenders = new HashSet<int>();
        foreach (var d in sim.Waves.Defenders)
        {
            if (!d.Alive) continue;
            aliveDefenders.Add(d.Id);
            if (!defenderRigs.TryGetValue(d.Id, out var rig))
            {
                rig = BuildDefenderRig();
                AddChild(rig.Root);
                defenderRigs[d.Id] = rig;
            }

            Vector3 gp = SiegeMeshBuilder.ToGodot(d.Pos);
            float bob = (float)Math.Abs(Math.Sin(d.WalkPhase)) * 0.14f;
            rig.Root.Position = gp + new Vector3(0, bob, 0);
            rig.Root.Rotation = new Vector3(0, (float)d.FacingYaw, 0);

            if (d.SpinTimer > 0)
                rig.StaffPivot.Rotation = new Vector3((float)(d.SpinTimer * 24.0), (float)(d.SpinTimer * 16.0), 0.6f);
            else
                rig.StaffPivot.Rotation = new Vector3(0.35f + (float)Math.Sin(d.WalkPhase) * 0.18f, 0f, 0.28f);

            rig.ParryRing.Visible = d.ParryTimer > 0;
            if (d.ParryTimer > 0)
            {
                float s = 1.0f + 0.55f * (1f - (float)(d.ParryTimer / 0.36));
                rig.ParryRing.Scale = new Vector3(s, 1f, s);
            }

            for (int i = 0; i < 3; i++)
            {
                bool on = i < d.Charge;
                rig.Orbs[i].Visible = on;
                if (on)
                {
                    double a = animTime * 4.5 + i * (Math.PI * 2.0 / 3.0);
                    rig.Orbs[i].Position = new Vector3((float)Math.Cos(a) * 0.62f, 2.05f + (float)Math.Sin(a * 2.0) * 0.08f, (float)Math.Sin(a) * 0.62f);
                }
            }

            UpdateHpBar(rig.HpBar, rig.HpFill, d.Hp, d.MaxHp, cam, alwaysShowWhenRam: false);
        }

        foreach (int id in defenderRigs.Keys.Where(id => !aliveDefenders.Contains(id)).ToList())
        {
            defenderRigs[id].Root.QueueFree();
            defenderRigs.Remove(id);
        }

        // 3. Enemy Catapults
        var aliveCats = new HashSet<int>();
        foreach (var c in sim.Waves.Catapults)
        {
            if (!c.Alive) continue;
            aliveCats.Add(c.Id);
            if (!catapultRigs.TryGetValue(c.Id, out var rig))
            {
                rig = BuildCatapultRig();
                AddChild(rig.Root);
                AddChild(rig.AimRing);
                AddChild(rig.AimArc);
                catapultRigs[c.Id] = rig;
            }
            Vector3 gp = SiegeMeshBuilder.ToGodot(c.Pos);
            rig.Root.Position = gp - new Vector3(0, 0.08f, 0);
            rig.Root.LookAt(SiegeMeshBuilder.ToGodot(new Vector3d(0, SiegeTerrain.WallY, SiegeTerrain.PlateauZ + 1.5)), Vector3.Up);
            rig.Root.RotateY(Mathf.Pi);
            rig.ArmPivot.RotationDegrees = new Vector3(c.Aiming ? -18f : 28f, 0, 0);

            if (c.Aiming)
            {
                Vector3 target = SiegeMeshBuilder.ToGodot(c.AimTarget);
                rig.AimRing.Visible = true;
                rig.AimRing.Position = target + new Vector3(0, 0.08f, 0);
                rig.AimArc.Visible = true;
                rig.ArcImm.ClearSurfaces();
                rig.ArcImm.SurfaceBegin(Mesh.PrimitiveType.LineStrip);
                var origin = new Vector3d(c.Pos.x, c.Pos.y, c.Pos.z + 2.1);
                var plan = sim.PlanShotFrom(origin, c.AimTarget, hitsWall: true, isEnemy: true, radius: 1.62);
                for (int i = 0; i <= 20; i++)
                    rig.ArcImm.SurfaceAddVertex(SiegeMeshBuilder.ToGodot(SiegeSimulation.SampleArc(plan, i / 20.0)));
                rig.ArcImm.SurfaceEnd();
            }
            else
            {
                rig.AimRing.Visible = false;
                rig.AimArc.Visible = false;
            }

            UpdateHpBar(rig.HpBar, rig.HpFill, c.Hp, c.MaxHp, cam, alwaysShowWhenRam: true);
        }

        foreach (int id in catapultRigs.Keys.Where(id => !aliveCats.Contains(id)).ToList())
        {
            var rig = catapultRigs[id];
            rig.Root.QueueFree();
            rig.AimRing.QueueFree();
            rig.AimArc.QueueFree();
            catapultRigs.Remove(id);
        }

        // 4. Wall-bound Castle Archers
        while (archerNodes.Count < sim.Waves.Archers.Count)
        {
            var node = BuildArcherRig();
            AddChild(node);
            archerNodes.Add(node);
        }
        for (int i = 0; i < archerNodes.Count; i++)
        {
            if (i < sim.Waves.Archers.Count && sim.Waves.Archers[i].Active)
            {
                archerNodes[i].Visible = true;
                archerNodes[i].Position = SiegeMeshBuilder.ToGodot(sim.Waves.Archers[i].Pos);
            }
            else
            {
                archerNodes[i].Visible = false;
            }
        }

        // 5. Flying arrows
        for (int i = arrows.Count - 1; i >= 0; i--)
        {
            var a = arrows[i];
            a.Elapsed += dt;
            double u = a.Elapsed / a.Duration;
            if (u >= 1.0)
            {
                a.Node.QueueFree();
                arrows.RemoveAt(i);
                continue;
            }
            float t = (float)u;
            Vector3 p = a.Start.Lerp(a.End, t) + new Vector3(0, 3.2f * t * (1f - t), 0);
            float tNext = Math.Min(1f, t + 0.05f);
            Vector3 pNext = a.Start.Lerp(a.End, tNext) + new Vector3(0, 3.2f * tNext * (1f - tNext), 0);
            a.Node.Position = p;
            if (p.DistanceTo(pNext) > 0.01f)
                a.Node.LookAt(pNext, Vector3.Up);
        }
    }

    private (Node3D Root, MeshInstance3D Fill) CreateHpBar(float yHeight, float width, bool friendly = false)
    {
        var bar = new Node3D { Position = new Vector3(0, yHeight, 0), Visible = false };
        bar.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(width, 0.14f, 0.05f) }, MaterialOverride = hpBgMat });
        var fill = new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(width - 0.04f, 0.10f, 0.07f) }, MaterialOverride = friendly ? hpFriendlyMat : hpFillMat };
        bar.AddChild(fill);
        return (bar, fill);
    }

    private static void UpdateHpBar(Node3D bar, MeshInstance3D fill, double hp, double maxHp, Camera3D cam, bool alwaysShowWhenRam)
    {
        float frac = (float)Math.Clamp(hp / Math.Max(1.0, maxHp), 0.0, 1.0);
        bool show = frac < 0.99f || (alwaysShowWhenRam && frac < 1.0f);
        bar.Visible = show;
        if (!show) return;
        bar.LookAt(cam.GlobalPosition, Vector3.Up);
        fill.Scale = new Vector3(Math.Max(0.02f, frac), 1f, 1f);
    }

    private DefenderRig BuildDefenderRig()
    {
        var root = new Node3D();
        root.AddChild(new MeshInstance3D { Mesh = new CapsuleMesh { Radius = 0.28f, Height = 1.05f, RadialSegments = 8 }, MaterialOverride = blueDefenderMat, Position = new Vector3(0, 0.66f, 0) });
        root.AddChild(new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.23f, Height = 0.46f, RadialSegments = 8, Rings = 5 }, MaterialOverride = skinMat, Position = new Vector3(0, 1.32f, 0) });
        root.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.06f, BottomRadius = 0.30f, Height = 0.28f, RadialSegments = 8 }, MaterialOverride = goldMat, Position = new Vector3(0, 1.54f, 0) });

        var staffPivot = new Node3D { Position = new Vector3(0.32f, 0.95f, 0.10f) };
        staffPivot.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.05f, BottomRadius = 0.05f, Height = 2.25f, RadialSegments = 6 },
            MaterialOverride = enemyWoodMat
        });
        staffPivot.AddChild(new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = 0.10f, Height = 0.20f, RadialSegments = 6, Rings = 4 },
            MaterialOverride = goldMat,
            Position = new Vector3(0, 1.12f, 0)
        });
        staffPivot.AddChild(new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = 0.10f, Height = 0.20f, RadialSegments = 6, Rings = 4 },
            MaterialOverride = goldMat,
            Position = new Vector3(0, -1.12f, 0)
        });
        root.AddChild(staffPivot);

        var parryRing = new MeshInstance3D
        {
            Mesh = new TorusMesh { InnerRadius = 0.85f, OuterRadius = 1.05f, Rings = 18, RingSegments = 6 },
            MaterialOverride = parryRingMat,
            Position = new Vector3(0, 0.95f, 0),
            Visible = false
        };
        root.AddChild(parryRing);

        var orbs = new MeshInstance3D[3];
        for (int i = 0; i < 3; i++)
        {
            orbs[i] = new MeshInstance3D
            {
                Mesh = new SphereMesh { Radius = 0.14f, Height = 0.28f, RadialSegments = 8, Rings = 5 },
                MaterialOverride = orbGlowMat,
                Visible = false
            };
            root.AddChild(orbs[i]);
        }

        var (bar, fill) = CreateHpBar(2.30f, 1.0f, friendly: true);
        root.AddChild(bar);
        return new DefenderRig { Root = root, StaffPivot = staffPivot, ParryRing = parryRing, Orbs = orbs, HpBar = bar, HpFill = fill };
    }

    private EnemyRig BuildEnemyRig(EnemyKind kind)
    {
        var root = new Node3D();
        var toolPivot = new Node3D();
        var splashRing = new MeshInstance3D
        {
            Mesh = new TorusMesh { InnerRadius = 0.45f, OuterRadius = 0.72f, Rings = 12, RingSegments = 6 },
            MaterialOverride = splashMat,
            Position = new Vector3(0, 0.18f, 0),
            Visible = false
        };
        root.AddChild(splashRing);

        if (kind == EnemyKind.BatteringRam)
        {
            root.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(1.65f, 0.25f, 2.75f) }, MaterialOverride = enemyWoodMat, Position = new Vector3(0, 0.42f, 0) });
            root.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(1.55f, 1.2f, 2.35f) }, MaterialOverride = enemyWoodMat, Position = new Vector3(0, 1.0f, 0) });
            root.AddChild(new MeshInstance3D { Mesh = new PrismMesh { Size = new Vector3(2.05f, 0.95f, 2.65f) }, MaterialOverride = crimsonMat, Position = new Vector3(0, 1.95f, 0) });
            foreach (float wx in new[] { -0.92f, 0.92f })
                foreach (float wz in new[] { -0.9f, 0.9f })
                    root.AddChild(new MeshInstance3D
                    {
                        Mesh = new CylinderMesh { TopRadius = 0.36f, BottomRadius = 0.36f, Height = 0.18f, RadialSegments = 10 },
                        MaterialOverride = darkIronMat,
                        Position = new Vector3(wx, 0.36f, wz),
                        Rotation = new Vector3(0, 0, Mathf.Pi * 0.5f)
                    });
            toolPivot.Position = new Vector3(0, 0.85f, 0);
            toolPivot.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.18f, BottomRadius = 0.22f, Height = 3.2f, RadialSegments = 8 },
                MaterialOverride = darkIronMat,
                Rotation = new Vector3(Mathf.Pi * 0.5f, 0, 0)
            });
            root.AddChild(toolPivot);
            var (hpBar, hpFill) = CreateHpBar(2.95f, 2.0f);
            root.AddChild(hpBar);
            return new EnemyRig { Root = root, ToolPivot = toolPivot, SplashRing = splashRing, HpBar = hpBar, HpFill = hpFill };
        }

        Material tunic = kind == EnemyKind.Sapper ? sapperHoodMat : crimsonMat;
        root.AddChild(new MeshInstance3D { Mesh = new CapsuleMesh { Radius = 0.26f, Height = 0.95f, RadialSegments = 8 }, MaterialOverride = tunic, Position = new Vector3(0, 0.62f, 0) });
        root.AddChild(new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.22f, Height = 0.44f, RadialSegments = 8, Rings = 5 }, MaterialOverride = skinMat, Position = new Vector3(0, 1.24f, 0) });
        root.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.08f, BottomRadius = 0.25f, Height = 0.26f, RadialSegments = 8 }, MaterialOverride = kind == EnemyKind.Sapper ? sapperHoodMat : darkIronMat, Position = new Vector3(0, 1.44f, 0) });

        toolPivot.Position = new Vector3(0.32f, 0.88f, 0.05f);
        if (kind == EnemyKind.Sapper)
        {
            toolPivot.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.08f, 0.95f, 0.08f) }, MaterialOverride = enemyWoodMat, Position = new Vector3(0, 0.35f, 0) });
            toolPivot.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.55f, 0.12f, 0.12f) }, MaterialOverride = darkIronMat, Position = new Vector3(0, 0.78f, 0) });
        }
        else
        {
            root.AddChild(new MeshInstance3D
            {
                Mesh = new CylinderMesh { TopRadius = 0.32f, BottomRadius = 0.32f, Height = 0.08f, RadialSegments = 10 },
                MaterialOverride = crimsonMat,
                Position = new Vector3(-0.30f, 0.78f, 0.22f),
                Rotation = new Vector3(Mathf.Pi * 0.5f, 0, 0)
            });
            toolPivot.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.06f, 1.55f, 0.06f) }, MaterialOverride = enemyWoodMat, Position = new Vector3(0, 0.45f, 0) });
            toolPivot.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.01f, BottomRadius = 0.08f, Height = 0.28f, RadialSegments = 6 }, MaterialOverride = darkIronMat, Position = new Vector3(0, 1.32f, 0) });
        }
        root.AddChild(toolPivot);

        var (bar, fill) = CreateHpBar(1.92f, 0.95f);
        root.AddChild(bar);
        return new EnemyRig { Root = root, ToolPivot = toolPivot, SplashRing = splashRing, HpBar = bar, HpFill = fill };
    }

    private CatapultRig BuildCatapultRig()
    {
        var (root, armPivot) = SiegeMeshBuilder.BuildCatapult();
        root.AddChild(SiegeMeshBuilder.BuildBanner(new Vector3(0.95f, 0.6f, 0.85f), new Color(0.75f, 0.12f, 0.10f)));
        var aimRing = new MeshInstance3D
        {
            Mesh = new TorusMesh { InnerRadius = 1.15f, OuterRadius = 1.45f, Rings = 20, RingSegments = 8 },
            MaterialOverride = aimMat,
            Visible = false
        };
        var arcImm = new ImmediateMesh();
        var aimArc = new MeshInstance3D { Mesh = arcImm, MaterialOverride = aimMat, Visible = false };
        var (hpBar, hpFill) = CreateHpBar(3.1f, 1.9f);
        root.AddChild(hpBar);
        return new CatapultRig { Root = root, ArmPivot = armPivot, AimRing = aimRing, AimArc = aimArc, ArcImm = arcImm, HpBar = hpBar, HpFill = hpFill };
    }

    private Node3D BuildArcherRig()
    {
        var n = new Node3D();
        n.AddChild(new MeshInstance3D { Mesh = new CapsuleMesh { Radius = 0.18f, Height = 0.78f, RadialSegments = 6 }, MaterialOverride = blueDefenderMat, Position = new Vector3(0, 0.45f, 0) });
        n.AddChild(new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.16f, Height = 0.32f, RadialSegments = 6, Rings = 4 }, MaterialOverride = goldMat, Position = new Vector3(0, 0.96f, 0) });
        return n;
    }
}
