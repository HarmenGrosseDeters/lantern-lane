using Godot;
using g3;
using LanternLane.Vigil.Core.Siege;

namespace LanternLane.Vigil.Godot.Siege;

public enum SiegeCameraEventKind
{
    TrapKill = 1,
    TrenchHead = 2,
    Boss = 3,
    TowerCollapse = 4,
    Breach = 5
}

/// <summary>
/// Priority-driven camera director and time-scale controller for Siege Works mode.
/// No decision timers or countdowns exist here — only smooth camera framing, 0.3x dramatic
/// slow-motion beats on wall breaks / tower collapses, and 1x/2x/4x playback controls.
/// </summary>
public sealed class SiegeCameraDirector
{
    private readonly record struct PendingCut(SiegeCameraEventKind Kind, Vector3 Target, double Yaw, double Pitch, double Dist);

    private readonly List<PendingCut> queue = new();
    private double cutCooldown;
    private double slowMoRemaining;
    private double manualHoldRemaining;
    private Vector3 goalTarget = new(0f, 18f, 0f);
    private double goalYaw = 0.45;
    private double goalPitch = 0.62;
    private double goalDist = 330.0;
    private Vector3 peakHighlightTarget = new(0f, 18f, 0f);
    private double peakHighlightYaw = 0.45;
    private bool hasPeakHighlight;

    public bool Enabled { get; set; } = true;
    public int SpeedMultiplier { get; set; } = 1; // 1, 2, or 4
    public double SlowMoTimeScale => slowMoRemaining > 0.0 ? 0.30 : 1.0;
    public bool IsSlowMoActive => slowMoRemaining > 0.0;

    public void Reset()
    {
        queue.Clear();
        cutCooldown = 0.0;
        slowMoRemaining = 0.0;
        manualHoldRemaining = 0.0;
        hasPeakHighlight = false;
        SpeedMultiplier = 1;
        goalTarget = new Vector3(0f, 18f, 0f);
        goalYaw = 0.45;
        goalPitch = 0.62;
        goalDist = 330.0;
    }

    public void HoldManualControl(double seconds = 7.0)
    {
        manualHoldRemaining = Math.Max(manualHoldRemaining, seconds);
    }

    public void TriggerSlowMo(double realSeconds = 1.5)
    {
        slowMoRemaining = Math.Max(slowMoRemaining, realSeconds);
    }

    public void EnqueueEvent(SiegeCameraEventKind kind, Vector3d worldPos, double dist = 210.0, double pitch = 0.56)
    {
        var gp = SiegeMeshBuilder.ToGodot(worldPos);
        double yaw = Math.Atan2(gp.X, gp.Z) + 0.38;
        var target = new Vector3(gp.X * 0.85f, Math.Max(10f, gp.Y + 6f), gp.Z * 0.85f);
        queue.Add(new PendingCut(kind, target, yaw, pitch, dist));
        if (queue.Count > 12)
            queue.RemoveAt(0);

        if (kind is SiegeCameraEventKind.Breach or SiegeCameraEventKind.TowerCollapse or SiegeCameraEventKind.Boss)
        {
            peakHighlightTarget = target;
            peakHighlightYaw = yaw;
            hasPeakHighlight = true;
        }
    }

    public double EffectiveSimulationSpeed(SiegeWorksPhase phase)
    {
        if (phase is SiegeWorksPhase.Crisis or SiegeWorksPhase.Parley or SiegeWorksPhase.Victory or SiegeWorksPhase.Defeat)
            return 0.0;
        double baseSpeed = phase == SiegeWorksPhase.Digging
            ? Math.Max(SpeedMultiplier, 4.0) // Automatic fast-forward while trenches dig
            : SpeedMultiplier;
        return baseSpeed * SlowMoTimeScale;
    }

    public void UpdateCamera(
        double realDelta,
        SiegeSimulation sim,
        ref Vector3 camTarget,
        ref double camYaw,
        ref double camPitch,
        ref double camDist)
    {
        slowMoRemaining = Math.Max(0.0, slowMoRemaining - realDelta);
        manualHoldRemaining = Math.Max(0.0, manualHoldRemaining - realDelta);
        cutCooldown = Math.Max(0.0, cutCooldown - realDelta);

        var works = sim.Works;
        if (works == null || !Enabled || manualHoldRemaining > 0.0)
            return;

        if (works.Phase == SiegeWorksPhase.Crisis && works.ActiveCrisis != null)
        {
            var cxy = works.ActiveCrisis.FocusXY;
            var gp = SiegeMeshBuilder.ToGodot(new Vector3d(cxy.x, cxy.y, sim.Terrain.SampleHeight(cxy.x, cxy.y)));
            goalTarget = new Vector3(gp.X * 0.88f, Math.Max(10f, gp.Y + 5f), gp.Z * 0.88f);
            goalYaw = Math.Atan2(gp.X, gp.Z) + 0.35;
            goalPitch = 0.56;
            goalDist = 175.0;
        }
        else if (works.Phase == SiegeWorksPhase.Parley)
        {
            if (hasPeakHighlight)
            {
                goalTarget = peakHighlightTarget;
                goalYaw = peakHighlightYaw + 0.08 * realDelta;
                peakHighlightYaw = goalYaw;
                goalPitch = 0.58;
                goalDist = 250.0;
            }
            else
            {
                goalTarget = new Vector3(0f, 18f, 0f);
                goalYaw += 0.055 * realDelta;
                goalPitch = 0.64;
                goalDist = 330.0;
            }
        }
        else if (queue.Count > 0 && cutCooldown <= 0.0)
        {
            // Highest-priority event wins; 4 s cooldown avoids dizzying jumps.
            int bestIdx = 0;
            for (int i = 1; i < queue.Count; i++)
                if (queue[i].Kind > queue[bestIdx].Kind)
                    bestIdx = i;
            var cut = queue[bestIdx];
            queue.Clear();
            goalTarget = cut.Target;
            goalYaw = cut.Yaw;
            goalPitch = cut.Pitch;
            goalDist = cut.Dist;
            cutCooldown = 4.0;
        }
        else if (works.Phase == SiegeWorksPhase.Digging && cutCooldown <= 0.0)
        {
            var lead = works.Trenches.FirstOrDefault(t => t.Active);
            if (lead != null)
            {
                var hp = SiegeMeshBuilder.ToGodot(new Vector3d(lead.HeadXY.x, lead.HeadXY.y, sim.Terrain.SampleHeight(lead.HeadXY.x, lead.HeadXY.y)));
                goalTarget = new Vector3(hp.X * 0.72f, Math.Max(12f, hp.Y + 6f), hp.Z * 0.72f);
                goalYaw = Math.Atan2(hp.X, hp.Z) + 0.36;
                goalPitch = 0.58;
                goalDist = 285.0;
                cutCooldown = 3.5;
            }
        }
        else if (works.Phase == SiegeWorksPhase.Assault && cutCooldown <= 0.0)
        {
            if (sim.Waves.ActiveBoss is { Alive: true } boss)
            {
                var bp = SiegeMeshBuilder.ToGodot(boss.Pos);
                goalTarget = new Vector3(bp.X * 0.72f, Math.Max(14f, bp.Y + 8f), bp.Z * 0.72f);
                goalYaw = Math.Atan2(bp.X, bp.Z) + 0.42;
                goalPitch = 0.56;
                goalDist = 215.0;
                cutCooldown = 4.0;
            }
            else
            {
                var focusEnemy = sim.Waves.Enemies.FirstOrDefault(e => e.Alive);
                if (focusEnemy != null)
                {
                    var ep = SiegeMeshBuilder.ToGodot(focusEnemy.Pos);
                    goalTarget = new Vector3(ep.X * 0.72f, Math.Max(12f, ep.Y + 6f), ep.Z * 0.72f);
                    goalYaw = Math.Atan2(ep.X, ep.Z) + 0.42;
                    goalPitch = 0.58;
                    goalDist = 250.0;
                    cutCooldown = 4.0;
                }
            }
        }

        float blend = (float)(1.0 - Math.Exp(-realDelta * 1.45));
        camTarget = camTarget.Lerp(goalTarget, blend);
        double yawDiff = Math.IEEERemainder(goalYaw - camYaw, Math.PI * 2.0);
        camYaw += yawDiff * blend;
        camPitch += (goalPitch - camPitch) * blend;
        camDist += (goalDist - camDist) * blend;
    }
}
