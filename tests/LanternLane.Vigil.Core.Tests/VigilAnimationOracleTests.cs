using g3;
using LanternLane.Vigil.Core.Animation;
using LanternLane.Vigil.Core.Combat;
using LanternLane.Vigil.Core.Geometry;
using Xunit;

namespace LanternLane.Vigil.Core.Tests;

public sealed class VigilAnimationOracleTests
{
    [Fact]
    public void TwoBoneIK_PreservesExactBoneLengthsAcrossFullSweep()
    {
        var root = new Vector2d(2.0, 3.0);
        const double l1 = 0.34;
        const double l2 = 0.32;

        for (int deg = 0; deg < 360; deg += 15)
        {
            double rad = deg * Math.PI / 180.0;
            foreach (double dist in new[] { 0.15, 0.40, 0.62, 1.40 })
            {
                var target = root + new Vector2d(Math.Cos(rad) * dist, Math.Sin(rad) * dist);
                var (joint, end) = ProceduralRig2d.SolveTwoBoneIK(root, target, l1, l2, bendSign: 1.0);

                Assert.Equal(l1, (joint - root).Length, precision: 6);
                Assert.Equal(l2, (end - joint).Length, precision: 6);
            }
        }
    }

    [Fact]
    public void ProceduralRig2d_AllCombatPosesProduceZeroFlippedTrianglesAndStepFeet()
    {
        var rig = new ProceduralRig2d(new Vector2d(4.0, 8.0), new Vector2d(1.0, 0.0));
        var pos = new Vector2d(4.0, 8.0);
        int footSteps = 0;

        // Walk 90 frames -> Rain-World-style grounded foot planner should execute multiple steps!
        for (int i = 0; i < 90; i++)
        {
            var vel = new Vector2d(4.5, 0.8);
            pos += vel * (1.0 / 60.0);
            rig.Update(1.0 / 60.0, pos, vel, vel.Normalized, RigPoseState.Move, 0.0, comboSign: 1);
            if (rig.JustSteppedFoot) footSteps++;
            AssertAllPartsValid(rig);
        }
        Assert.True(footSteps >= 2, $"Expected grounded foot steps while walking, got {footSteps}");

        // Sweep all combat poses + parry recoil + dash impulse
        rig.TriggerParryRecoil(new Vector2d(-1.0, 0.0));
        rig.TriggerDashImpulse(new Vector2d(1.0, 0.0));
        foreach (var pose in Enum.GetValues<RigPoseState>())
        {
            for (int f = 0; f < 6; f++)
            {
                rig.Update(1.0 / 60.0, pos, Vector2d.Zero, new Vector2d(1.0, 0.0), pose, f / 5.0, comboSign: (f % 2 == 0) ? 1 : -1);
                AssertAllPartsValid(rig);
            }
        }
    }

    [Fact]
    public void CageDeformer2d_ZeroFlippedTrianglesAcrossAllGhostPoses()
    {
        foreach (var arch in new[] { GhostArchetype.ChainWarden, GhostArchetype.MirrorWraith, GhostArchetype.SextonBoss })
        {
            var g = new GhostEntity(1, arch.ToString(), arch, new Vector2d(10.0, 10.0));
            Assert.NotNull(g.CageDeformer);

            foreach (var state in new[] { GhostAiState.Patrol, GhostAiState.Windup, GhostAiState.ActiveStrike, GhostAiState.Staggered })
            {
                g.State = state;
                g.CurrentAttack = g.PickNextAttack(2.5);
                for (int step = 0; step < 20; step++)
                {
                    g.StateTimer = step * 0.03;
                    g.Velocity = new Vector2d(2.2, -0.8);
                    g.UpdateAnimation(1.0 / 60.0);
                    Assert.Equal(0, g.BodyMesh.CountFlippedTriangles());
                    Assert.True(g.BodyMesh.SignedArea() > 0.0);
                }
            }
        }
    }

    [Fact]
    public void SoftBlobBody2d_MaintainsZeroFlipsUnderKnockbackImpulses()
    {
        var stalker = new GhostEntity(2, "Stalker", GhostArchetype.LanternStalker, new Vector2d(10.0, 10.0));
        Assert.NotNull(stalker.SoftBlob);
        double restArea = Math.Abs(stalker.BodyMesh.RestSignedArea());

        for (int i = 0; i < 120; i++)
        {
            if (i % 30 == 0) stalker.SoftBlob!.Impulse(new Vector2d(0.25, -0.18));
            stalker.Position += new Vector2d(0.04, 0.01);
            stalker.UpdateAnimation(1.0 / 60.0);
            Assert.Equal(0, stalker.BodyMesh.CountFlippedTriangles());
        }

        double finalArea = Math.Abs(stalker.BodyMesh.SignedArea());
        Assert.InRange(finalArea, restArea * 0.55, restArea * 1.55);
    }

    [Fact]
    public void VerletChain2d_PinnedEndsRespectLengthAndGenerateCleanRibbon()
    {
        var chain = new VerletChain2d(new Vector2d(0, 0), new Vector2d(1, 0), nodeCount: 8, segmentLength: 0.35);
        var anchor = new Vector2d(0, 0);
        var ghost = new Vector2d(2.0, 0.4);

        for (int i = 0; i < 60; i++)
            chain.Step(1.0 / 60.0, anchor, new Vector2d(0, -4.5), pinEnd: ghost);

        Assert.Equal(anchor.x, chain.Positions[0].x, precision: 6);
        Assert.Equal(ghost.x, chain.Positions[^1].x, precision: 6);

        var ribbon = chain.BuildRibbonMesh(0.14, 0.10, subdivisions: 8);
        Assert.True(ribbon.TriangleCount > 0);
        Assert.Equal(0, ribbon.CountFlippedTriangles());
        Assert.Equal(18, ribbon.OuterContour.Length);
        var contourPoly = new Polygon2d(ribbon.OuterContour);
        Assert.True(contourPoly.SignedArea > 0.05, $"Expected positive-area closed ribbon OuterContour, got {contourPoly.SignedArea}.");
    }

    [Fact]
    public void DodgeAfterimageParts_ProduceValidClonedTriangulatedMeshes()
    {
        var rig = new ProceduralRig2d(new Vector2d(4.5, 7.0), new Vector2d(1, 0));
        var pos = new Vector2d(4.5, 7.0);
        var vel = new Vector2d(12.0, 2.0);
        rig.TriggerDashImpulse(vel.Normalized);

        for (int tick = 0; tick < 20; tick++)
        {
            pos += vel * (1.0 / 60.0);
            rig.Update(1.0 / 60.0, pos, vel, new Vector2d(1, 0), RigPoseState.Dodge, tick / 20.0, comboSign: 1);
        }

        string[] afterimageIds = { "cloak_center", "torso", "hood", "silver_blade" };
        foreach (string id in afterimageIds)
        {
            var part = rig.RenderParts.Single(p => p.PartId == id);
            var snapshot = part.Mesh.Clone();
            Assert.True(snapshot.TriangleCount > 0, $"Part {id} snapshot has no triangles.");
            Assert.Equal(0, snapshot.CountFlippedTriangles());
            Assert.True(snapshot.SignedArea() > 0.0, $"Part {id} snapshot has non-positive area.");
        }
    }

    [Fact]
    public void TwoBoneSkinnedLimb2d_ContinuousLbsNeverFlipsAcrossExtremeJointBends()
    {
        var limb = new TwoBoneSkinnedLimb2d(0.34, 0.32, rootRadius: 0.088, jointRadius: 0.072, tipRadius: 0.056);
        var root = new Vector2d(1.0, 2.0);
        var joint = root + new Vector2d(0.34, 0.0);

        // Sweep lower bone from straight (0 deg) through 90 deg, 135 deg, up to extreme 170 deg hairpin fold
        foreach (double deg in new[] { 0.0, 30.0, 75.0, 110.0, 145.0, 170.0, -45.0, -120.0, -165.0 })
        {
            double rad = deg * Math.PI / 180.0;
            var end = joint + new Vector2d(Math.Cos(rad) * 0.32, Math.Sin(rad) * 0.32);
            bool clean = limb.Apply(root, joint, end);
            Assert.True(clean, $"Expected flip-free LBS mesh at bend {deg} deg");
            Assert.Equal(0, limb.Mesh.CountFlippedTriangles());
            Assert.True(limb.Mesh.SignedArea() > 0.0);
        }
    }

    private static void AssertAllPartsValid(ProceduralRig2d rig)
    {
        Assert.True(rig.RenderParts.Count >= 9);
        foreach (var part in rig.RenderParts)
        {
            Assert.True(part.Mesh.TriangleCount > 0, $"Part {part.PartId} has no triangles");
            Assert.Equal(0, part.Mesh.CountFlippedTriangles());
            foreach (var v in part.Mesh.Positions)
            {
                Assert.True(double.IsFinite(v.x) && double.IsFinite(v.y), $"Non-finite vertex in {part.PartId}");
            }
        }
    }
}
