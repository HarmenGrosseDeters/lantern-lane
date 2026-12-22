using g3;
using LanternLane.Vigil.Core.Geometry;

namespace LanternLane.Vigil.Core.Animation;

public enum RigPoseState
{
    Idle,
    Move,
    LightWindup,
    LightActive,
    LightRecovery,
    HeavyWindup,
    HeavyActive,
    HeavyRecovery,
    ParryStance,
    ParryRecoil,
    Riposte,
    Dodge,
    Hurt,
    Rest
}

public sealed record SkinnedPartDraw(
    string PartId,
    PolygonMesh2d Mesh,
    double ZBias);

/// <summary>
/// Layer 1 + Layer 2 sprite-less procedural 2D character rig for the Ghost-Hunter:
/// <list type="bullet">
///   <item>Analytic 2-Bone IK (<see cref="SolveTwoBoneIK"/>) for weapon arm, lantern arm, and legs,</item>
///   <item>Grounded Rain-World-style foot-step planner (planted world feet, zero moonwalking),</item>
///   <item>Second-order spring dynamics for combat anticipation, swing follow-through, and parry recoil,</item>
///   <item><see cref="QualityMesh2"/>-triangulated body polygons + <see cref="VerletChain2d"/> cloak &amp; lantern chain.</item>
/// </list>
/// </summary>
public sealed class ProceduralRig2d
{
    // Exact bone coordinates in world space (exposed for hitboxes, lantern origin, and F3 debug overlay)
    public Vector2d Pelvis { get; private set; }
    public Vector2d Torso { get; private set; }
    public Vector2d Head { get; private set; }

    public Vector2d WeaponShoulder { get; private set; }
    public Vector2d WeaponElbow { get; private set; }
    public Vector2d WeaponHand { get; private set; }
    public Vector2d BladeTip { get; private set; }
    public double BladeAngle { get; private set; }

    public Vector2d LanternShoulder { get; private set; }
    public Vector2d LanternElbow { get; private set; }
    public Vector2d LanternHand { get; private set; }
    public Vector2d LanternWorldPos => lanternChain.Tip;

    public Vector2d LeftHip { get; private set; }
    public Vector2d LeftKnee { get; private set; }
    public Vector2d LeftFoot { get; private set; }

    public Vector2d RightHip { get; private set; }
    public Vector2d RightKnee { get; private set; }
    public Vector2d RightFoot { get; private set; }

    // Limb lengths (meters in top-down 3/4 space)
    public const double ArmUpperLen = 0.34;
    public const double ArmLowerLen = 0.32;
    public const double LegUpperLen = 0.28;
    public const double LegLowerLen = 0.28;

    // Layer 1 springs
    private readonly SecondOrderSpring2d weaponHandSpring;
    private readonly SecondOrderSpring2d lanternHandSpring;
    private readonly SecondOrderSpring1d torsoTwistSpring;
    private readonly SecondOrderSpring1d stretchSpring;

    // Grounded foot-step planner state
    private Vector2d leftFootAnchor;
    private Vector2d rightFootAnchor;
    private Vector2d leftFootStepStart, leftFootStepTarget;
    private Vector2d rightFootStepStart, rightFootStepTarget;
    private double leftStepT = 1.0;
    private double rightStepT = 1.0;
    private bool lastSteppedLeft;
    private double animClock;

    // Layer 2 secondary physics
    private readonly VerletChain2d cloakCenter;
    private readonly VerletChain2d cloakLeft;
    private readonly VerletChain2d cloakRight;
    private readonly VerletChain2d lanternChain;

    // Layer 1 QualityMesh2-triangulated polygon parts (reused in-place per frame)
    private readonly PolygonMesh2d torsoMesh;
    private readonly PolygonMesh2d hoodMesh;
    private readonly PolygonMesh2d bladeMesh;
    private readonly PolygonMesh2d upperArmMesh;
    private readonly PolygonMesh2d lowerArmMesh;
    private readonly PolygonMesh2d lanternUpperMesh;
    private readonly PolygonMesh2d lanternLowerMesh;
    private readonly PolygonMesh2d leftLegMesh;
    private readonly PolygonMesh2d rightLegMesh;

    public IReadOnlyList<SkinnedPartDraw> RenderParts => renderParts;
    private readonly List<SkinnedPartDraw> renderParts = new(12);

    public bool JustSteppedFoot { get; private set; }

    public ProceduralRig2d(Vector2d startPos, Vector2d startAim)
    {
        var dir = startAim.LengthSquared > 1e-8 ? startAim.Normalized : new Vector2d(1, 0);
        double aimAng = Math.Atan2(dir.y, dir.x);
        var perp = new Vector2d(-dir.y, dir.x);

        Pelvis = startPos;
        Torso = startPos + new Vector2d(0, 0.22);
        Head = startPos + new Vector2d(0, 0.50);

        weaponHandSpring = new SecondOrderSpring2d(5.2, 0.65, 1.35, startPos + dir * 0.45 - perp * 0.35);
        lanternHandSpring = new SecondOrderSpring2d(4.0, 0.72, 0.9, startPos + dir * 0.50 + perp * 0.32);
        torsoTwistSpring = new SecondOrderSpring1d(6.0, 0.62, 1.2, 0.0);
        stretchSpring = new SecondOrderSpring1d(7.5, 0.55, 1.1, 1.0);

        leftFootAnchor = startPos + perp * 0.18 + new Vector2d(0, -0.18);
        rightFootAnchor = startPos - perp * 0.18 + new Vector2d(0, -0.18);
        LeftFoot = leftFootAnchor;
        RightFoot = rightFootAnchor;

        cloakCenter = new VerletChain2d(Torso, -dir, nodeCount: 6, segmentLength: 0.19) { Damping = 0.87 };
        cloakLeft = new VerletChain2d(Torso + perp * 0.16, -dir, nodeCount: 5, segmentLength: 0.18) { Damping = 0.86 };
        cloakRight = new VerletChain2d(Torso - perp * 0.16, -dir, nodeCount: 5, segmentLength: 0.18) { Damping = 0.86 };
        lanternChain = new VerletChain2d(startPos + dir * 0.5, new Vector2d(0, -1), nodeCount: 4, segmentLength: 0.095) { Damping = 0.90 };

        var catalog = PolygonShapeCatalog.Default;
        torsoMesh = catalog.GetMeshClone("hunter_torso");
        hoodMesh = catalog.GetMeshClone("hunter_hood");
        bladeMesh = catalog.GetMeshClone("hunter_blade");

        upperArmMesh = PolygonMeshBuilder.BuildCapsuleLimb(ArmUpperLen, 0.085, 0.068, capSegments: 4);
        lowerArmMesh = PolygonMeshBuilder.BuildCapsuleLimb(ArmLowerLen, 0.068, 0.055, capSegments: 4);
        lanternUpperMesh = PolygonMeshBuilder.BuildCapsuleLimb(ArmUpperLen, 0.082, 0.066, capSegments: 4);
        lanternLowerMesh = PolygonMeshBuilder.BuildCapsuleLimb(ArmLowerLen, 0.066, 0.054, capSegments: 4);
        leftLegMesh = PolygonMeshBuilder.BuildCapsuleLimb(LegUpperLen + LegLowerLen, 0.085, 0.062, capSegments: 4);
        rightLegMesh = PolygonMeshBuilder.BuildCapsuleLimb(LegUpperLen + LegLowerLen, 0.085, 0.062, capSegments: 4);

        Update(1.0 / 60.0, startPos, Vector2d.Zero, dir, RigPoseState.Idle, 0.0, comboSign: 1);
    }

    public void TriggerParryRecoil(Vector2d incomingDir)
    {
        weaponHandSpring.AddImpulse(-incomingDir * 5.2);
        torsoTwistSpring.AddImpulse(-3.6);
        stretchSpring.AddImpulse(-2.4);
        cloakCenter.AddImpulse(-incomingDir * 0.14);
    }

    public void TriggerDashImpulse(Vector2d dashDir)
    {
        stretchSpring.AddImpulse(3.2);
        cloakCenter.AddImpulse(-dashDir * 0.22);
        cloakLeft.AddImpulse(-dashDir * 0.20);
        cloakRight.AddImpulse(-dashDir * 0.20);
    }

    public void TeleportReset(Vector2d pos, Vector2d aimDir)
    {
        var dir = aimDir.LengthSquared > 1e-8 ? aimDir.Normalized : new Vector2d(1, 0);
        var perp = new Vector2d(-dir.y, dir.x);
        Pelvis = pos;
        Torso = pos + new Vector2d(0, 0.22);
        Head = pos + new Vector2d(0, 0.50);
        leftFootAnchor = pos + perp * 0.18 + new Vector2d(0, -0.18);
        rightFootAnchor = pos - perp * 0.18 + new Vector2d(0, -0.18);
        LeftFoot = leftFootAnchor;
        RightFoot = rightFootAnchor;
        leftStepT = 1.0;
        rightStepT = 1.0;
        weaponHandSpring.Reset(pos + dir * 0.45 - perp * 0.35);
        lanternHandSpring.Reset(pos + dir * 0.50 + perp * 0.32);
        cloakCenter.Reset(Torso, -dir);
        cloakLeft.Reset(Torso + perp * 0.16, -dir);
        cloakRight.Reset(Torso - perp * 0.16, -dir);
        lanternChain.Reset(pos + dir * 0.52 + perp * 0.32, new Vector2d(0, -1));
    }

    /// <summary>
    /// Analytic 2D 2-Bone IK (Law of Cosines). Deterministically returns the exact elbow/knee joint
    /// and clamped end-effector position in O(1) time.
    /// </summary>
    public static (Vector2d Joint, Vector2d End) SolveTwoBoneIK(
        Vector2d root,
        Vector2d target,
        double len1,
        double len2,
        double bendSign)
    {
        var toTarget = target - root;
        double maxReach = (len1 + len2) * 0.995;
        double minReach = Math.Abs(len1 - len2) + 0.02;
        double dist = toTarget.Length;

        if (dist < 1e-8)
        {
            toTarget = new Vector2d(1.0, 0.0);
            dist = minReach;
        }
        var dir = toTarget / dist;
        double clamped = Math.Clamp(dist, minReach, maxReach);

        double cosA = Math.Clamp((len1 * len1 + clamped * clamped - len2 * len2) / (2.0 * len1 * clamped), -1.0, 1.0);
        double sinA = Math.Sqrt(Math.Max(0.0, 1.0 - cosA * cosA)) * (bendSign >= 0.0 ? 1.0 : -1.0);

        var perp = new Vector2d(-dir.y, dir.x);
        var joint = root + (dir * cosA + perp * sinA) * len1;
        var end = root + dir * clamped;
        return (joint, end);
    }

    public void Update(
        double dt,
        Vector2d worldPos,
        Vector2d velocity,
        Vector2d aimDir,
        RigPoseState pose,
        double poseProgress,
        int comboSign)
    {
        animClock += dt;
        JustSteppedFoot = false;

        var aim = aimDir.LengthSquared > 1e-8 ? aimDir.Normalized : new Vector2d(1, 0);
        double aimAngle = Math.Atan2(aim.y, aim.x);
        var rightVec = new Vector2d(aim.y, -aim.x); // right side relative to aim
        var leftVec = -rightVec;
        double speed = velocity.Length;

        // 1. Target pose parameters (3-5 crisp keyframe targets driven through 2nd-order springs)
        double targetTwist = 0.0;
        double targetStretch = 1.0;
        Vector2d weaponOffsetLocal; // (forward along aim, right perpendicular)
        Vector2d lanternOffsetLocal;
        double bladeExtraAngle = 0.0;

        switch (pose)
        {
            case RigPoseState.LightWindup:
                targetTwist = -0.58 * comboSign;
                targetStretch = 0.94;
                weaponOffsetLocal = new Vector2d(-0.18, 0.56 * comboSign);
                lanternOffsetLocal = new Vector2d(0.32, -0.40);
                bladeExtraAngle = -1.65 * comboSign;
                break;
            case RigPoseState.LightActive:
                double s = Math.Clamp(poseProgress, 0.0, 1.0);
                double sweep = (-1.1 + s * 2.3) * comboSign;
                targetTwist = 0.45 * comboSign;
                targetStretch = 1.12;
                weaponOffsetLocal = new Vector2d(0.56 * Math.Cos(sweep * 0.55), 0.56 * Math.Sin(sweep * 0.55));
                lanternOffsetLocal = new Vector2d(0.28, -0.44);
                bladeExtraAngle = sweep;
                break;
            case RigPoseState.HeavyWindup:
                targetTwist = -0.88 * comboSign;
                targetStretch = 0.88;
                weaponOffsetLocal = new Vector2d(-0.34, 0.58 * comboSign);
                lanternOffsetLocal = new Vector2d(0.20, -0.46);
                bladeExtraAngle = -2.15 * comboSign;
                break;
            case RigPoseState.HeavyActive:
                double hs = Math.Clamp(poseProgress, 0.0, 1.0);
                double hSweep = (-1.45 + hs * 2.95) * comboSign;
                targetTwist = 0.72 * comboSign;
                targetStretch = 1.22;
                weaponOffsetLocal = new Vector2d(0.62 * Math.Cos(hSweep * 0.6), 0.62 * Math.Sin(hSweep * 0.6));
                lanternOffsetLocal = new Vector2d(0.18, -0.48);
                bladeExtraAngle = hSweep;
                break;
            case RigPoseState.ParryStance:
                targetTwist = -0.32;
                targetStretch = 0.95;
                weaponOffsetLocal = new Vector2d(0.46, 0.05);
                lanternOffsetLocal = new Vector2d(0.18, -0.44);
                bladeExtraAngle = 1.32; // blade held defensively across the chest!
                break;
            case RigPoseState.ParryRecoil:
                targetTwist = 0.42;
                targetStretch = 1.10;
                weaponOffsetLocal = new Vector2d(0.54, -0.18);
                lanternOffsetLocal = new Vector2d(0.48, -0.34);
                bladeExtraAngle = 0.55;
                break;
            case RigPoseState.Riposte:
                targetTwist = 0.55;
                targetStretch = 1.24;
                weaponOffsetLocal = new Vector2d(0.64, 0.04);
                lanternOffsetLocal = new Vector2d(0.12, -0.46);
                bladeExtraAngle = 0.0;
                break;
            case RigPoseState.Dodge:
                targetTwist = 0.25;
                targetStretch = 1.26;
                weaponOffsetLocal = new Vector2d(-0.22, 0.44);
                lanternOffsetLocal = new Vector2d(-0.18, -0.42);
                bladeExtraAngle = -1.9;
                break;
            case RigPoseState.Hurt:
                targetTwist = -0.45;
                targetStretch = 0.86;
                weaponOffsetLocal = new Vector2d(-0.20, 0.45);
                lanternOffsetLocal = new Vector2d(-0.15, -0.45);
                bladeExtraAngle = -1.2;
                break;
            case RigPoseState.Rest:
                targetTwist = 0.0;
                targetStretch = 0.94;
                weaponOffsetLocal = new Vector2d(0.24, 0.34);
                lanternOffsetLocal = new Vector2d(0.52, -0.12);
                bladeExtraAngle = -0.65;
                break;
            default:
                double bob = Math.Sin(animClock * (speed > 0.3 ? 11.0 : 3.2)) * (speed > 0.3 ? 0.05 : 0.025);
                targetTwist = Math.Sin(animClock * 9.0) * Math.Min(0.16, speed * 0.03);
                targetStretch = 1.0 + Math.Min(0.08, speed * 0.015);
                weaponOffsetLocal = new Vector2d(0.30, 0.38 + bob);
                lanternOffsetLocal = new Vector2d(0.48, -0.30 - bob * 0.6);
                bladeExtraAngle = -0.42 + bob * 1.4;
                break;
        }

        double twist = torsoTwistSpring.Update(dt, targetTwist);
        double stretch = Math.Clamp(stretchSpring.Update(dt, targetStretch), 0.78, 1.35);

        // 2. Spine & shoulder sockets (3/4 top-down vertical lift in +Y)
        double walkBob = speed > 0.25 ? Math.Abs(Math.Sin(animClock * 10.5)) * 0.065 : Math.Sin(animClock * 2.8) * 0.02;
        Pelvis = worldPos + new Vector2d(0.0, walkBob * 0.4);
        Torso = Pelvis + new Vector2d(0.0, 0.26 * stretch) + aim * (speed * 0.012);
        Head = Torso + new Vector2d(0.0, 0.28) + aim * 0.04;

        double bodyAng = aimAngle + twist;
        var bodyRight = new Vector2d(Math.Sin(bodyAng), -Math.Cos(bodyAng));
        var bodyLeft = -bodyRight;

        WeaponShoulder = Torso + bodyRight * 0.22;
        LanternShoulder = Torso + bodyLeft * 0.22;

        // 3. Spring-driven IK targets for weapon & lantern arms
        var weaponTarget = Torso + aim * weaponOffsetLocal.x + rightVec * weaponOffsetLocal.y;
        var lanternTarget = Torso + aim * lanternOffsetLocal.x + rightVec * lanternOffsetLocal.y;

        var springWeaponHand = weaponHandSpring.Update(dt, weaponTarget);
        var springLanternHand = lanternHandSpring.Update(dt, lanternTarget);

        (WeaponElbow, WeaponHand) = SolveTwoBoneIK(WeaponShoulder, springWeaponHand, ArmUpperLen, ArmLowerLen, bendSign: -1.0);
        (LanternElbow, LanternHand) = SolveTwoBoneIK(LanternShoulder, springLanternHand, ArmUpperLen, ArmLowerLen, bendSign: 1.0);

        BladeAngle = aimAngle + bladeExtraAngle;
        BladeTip = WeaponHand + new Vector2d(Math.Cos(BladeAngle), Math.Sin(BladeAngle)) * 1.25;

        // 4. Grounded Rain-World-style foot-step planner + 2-Bone Leg IK
        LeftHip = Pelvis + leftVec * 0.14;
        RightHip = Pelvis + rightVec * 0.14;

        var strideLead = velocity * 0.11;
        var idealLeft = Pelvis + leftVec * 0.17 + new Vector2d(0, -0.22) + strideLead;
        var idealRight = Pelvis + rightVec * 0.17 + new Vector2d(0, -0.22) + strideLead;
        double strideThreshold = pose == RigPoseState.Dodge ? 0.55 : 0.36;

        if (leftStepT >= 1.0 && rightStepT >= 1.0)
        {
            double dL = (idealLeft - leftFootAnchor).Length;
            double dR = (idealRight - rightFootAnchor).Length;
            if (dL > strideThreshold && (!lastSteppedLeft || dL > dR * 1.25))
            {
                leftFootStepStart = leftFootAnchor;
                leftFootStepTarget = idealLeft;
                leftStepT = 0.0;
                lastSteppedLeft = true;
            }
            else if (dR > strideThreshold)
            {
                rightFootStepStart = rightFootAnchor;
                rightFootStepTarget = idealRight;
                rightStepT = 0.0;
                lastSteppedLeft = false;
            }
        }

        double stepRate = pose == RigPoseState.Dodge ? 11.0 : 8.5;
        if (leftStepT < 1.0)
        {
            leftStepT = Math.Min(1.0, leftStepT + dt * stepRate);
            double lift = Math.Sin(leftStepT * Math.PI) * 0.11;
            leftFootAnchor = leftFootStepStart * (1.0 - leftStepT) + leftFootStepTarget * leftStepT;
            LeftFoot = leftFootAnchor + new Vector2d(0, lift);
            if (leftStepT >= 1.0) JustSteppedFoot = true;
        }
        else LeftFoot = leftFootAnchor;

        if (rightStepT < 1.0)
        {
            rightStepT = Math.Min(1.0, rightStepT + dt * stepRate);
            double lift = Math.Sin(rightStepT * Math.PI) * 0.11;
            rightFootAnchor = rightFootStepStart * (1.0 - rightStepT) + rightFootStepTarget * rightStepT;
            RightFoot = rightFootAnchor + new Vector2d(0, lift);
            if (rightStepT >= 1.0) JustSteppedFoot = true;
        }
        else RightFoot = rightFootAnchor;

        (LeftKnee, _) = SolveTwoBoneIK(LeftHip, LeftFoot, LegUpperLen, LegLowerLen, bendSign: 1.0);
        (RightKnee, _) = SolveTwoBoneIK(RightHip, RightFoot, LegUpperLen, LegLowerLen, bendSign: -1.0);

        // 5. Layer 2: Verlet Cloak & Hanging Lantern Chain
        var wind = new Vector2d(Math.Sin(animClock * 1.9) * 1.2, -3.4) - velocity * 1.8 - aim * 1.5;
        cloakCenter.Step(dt, Torso + new Vector2d(0, 0.08), wind);
        cloakLeft.Step(dt, Torso + bodyLeft * 0.16, wind + bodyLeft * 1.1);
        cloakRight.Step(dt, Torso + bodyRight * 0.16, wind + bodyRight * 1.1);
        lanternChain.Step(dt, LanternHand, new Vector2d(Math.Sin(animClock * 2.5) * 0.8, -11.5) - velocity * 1.4);

        // 6. Transform Layer 1 QualityMesh2 body parts into world-space polygons
        RebuildSkinnedRenderParts(bodyAng, aimAngle, stretch);
    }

    private void RebuildSkinnedRenderParts(double bodyAngle, double aimAngle, double stretch)
    {
        renderParts.Clear();

        // Cloak ribbons sit behind torso
        renderParts.Add(new SkinnedPartDraw("cloak_left", cloakLeft.BuildRibbonMesh(0.24, 0.14, subdivisions: 6), -0.35));
        renderParts.Add(new SkinnedPartDraw("cloak_right", cloakRight.BuildRibbonMesh(0.24, 0.14, subdivisions: 6), -0.34));
        renderParts.Add(new SkinnedPartDraw("cloak_center", cloakCenter.BuildRibbonMesh(0.38, 0.46, subdivisions: 8), -0.30));

        // Legs
        TransformLimbMesh(leftLegMesh, LeftHip, LeftFoot);
        TransformLimbMesh(rightLegMesh, RightHip, RightFoot);
        renderParts.Add(new SkinnedPartDraw("leg_left", leftLegMesh, -0.20));
        renderParts.Add(new SkinnedPartDraw("leg_right", rightLegMesh, -0.19));

        // Torso & Hood
        TransformRigidPart(torsoMesh, Torso, bodyAngle - Math.PI * 0.5, scaleX: 1.0 / Math.Sqrt(stretch), scaleY: stretch);
        TransformRigidPart(hoodMesh, Head, aimAngle - Math.PI * 0.5, scaleX: 1.0, scaleY: 1.0);
        renderParts.Add(new SkinnedPartDraw("torso", torsoMesh, 0.0));

        // Lantern Arm + Hanging Lantern Chain
        TransformLimbMesh(lanternUpperMesh, LanternShoulder, LanternElbow);
        TransformLimbMesh(lanternLowerMesh, LanternElbow, LanternHand);
        renderParts.Add(new SkinnedPartDraw("arm_lantern_upper", lanternUpperMesh, 0.05));
        renderParts.Add(new SkinnedPartDraw("arm_lantern_lower", lanternLowerMesh, 0.06));
        renderParts.Add(new SkinnedPartDraw("lantern_chain", lanternChain.BuildRibbonMesh(0.05, 0.04, subdivisions: 5), 0.08));

        // Weapon Arm + Silver Blade
        TransformLimbMesh(upperArmMesh, WeaponShoulder, WeaponElbow);
        TransformLimbMesh(lowerArmMesh, WeaponElbow, WeaponHand);
        TransformRigidPart(bladeMesh, WeaponHand, BladeAngle, scaleX: 1.0, scaleY: 1.0);
        renderParts.Add(new SkinnedPartDraw("arm_weapon_upper", upperArmMesh, 0.10));
        renderParts.Add(new SkinnedPartDraw("arm_weapon_lower", lowerArmMesh, 0.11));
        renderParts.Add(new SkinnedPartDraw("silver_blade", bladeMesh, 0.15));

        renderParts.Add(new SkinnedPartDraw("hood", hoodMesh, 0.20));
    }

    private static void TransformRigidPart(PolygonMesh2d mesh, Vector2d origin, double angle, double scaleX, double scaleY)
    {
        double cos = Math.Cos(angle);
        double sin = Math.Sin(angle);
        for (int i = 0; i < mesh.RestPositions.Length; i++)
        {
            var r = mesh.RestPositions[i];
            double lx = r.x * scaleX;
            double ly = r.y * scaleY;
            mesh.Positions[i] = new Vector2d(
                origin.x + lx * cos - ly * sin,
                origin.y + lx * sin + ly * cos);
        }
    }

    private static void TransformLimbMesh(PolygonMesh2d mesh, Vector2d start, Vector2d end)
    {
        var delta = end - start;
        double len = Math.Max(0.05, delta.Length);
        double ang = Math.Atan2(delta.y, delta.x);
        double restLen = Math.Max(0.05, mesh.RestPositions.Max(p => p.x));
        double scaleX = len / restLen;
        double cos = Math.Cos(ang);
        double sin = Math.Sin(ang);
        for (int i = 0; i < mesh.RestPositions.Length; i++)
        {
            var r = mesh.RestPositions[i];
            double lx = r.x * scaleX;
            double ly = r.y;
            mesh.Positions[i] = new Vector2d(
                start.x + lx * cos - ly * sin,
                start.y + lx * sin + ly * cos);
        }
    }
}
