using g3;
using LanternLane.Vigil.Core.Animation;
using LanternLane.Vigil.Core.Geometry;

namespace LanternLane.Vigil.Core.Combat;

public enum PlayerActionState
{
    Free,
    LightAttack,
    HeavyAttack,
    Riposte,
    Parry,
    ParryRecoil,
    Dodge,
    Hurt,
    ShrineMenu,
    Defeated
}

public enum BufferedInputAction
{
    None,
    LightAttack,
    HeavyAttack,
    Parry,
    Dodge,
    LanternFlash,
    UseTrap
}

/// <summary>
/// Full deterministic state of the Ghost-Hunter including Soulslite posture, oil charges,
/// sparse shrine-refilled traps, 2 active relic sockets, input buffer, and procedural 2D rig.
/// </summary>
public sealed class PlayerState
{
    public Vector2d Position { get; set; }
    public Vector2d Velocity { get; set; }
    public Vector2d AimDir { get; set; } = new(1, 0);
    public Vector2d DodgeDir { get; set; } = new(1, 0);

    public int Hp { get; set; }
    public int MaxHp { get; set; }
    public double Posture { get; set; }
    public double MaxPosture { get; set; }
    public int OilCharges { get; set; }
    public int MaxOilCharges { get; set; }

    public PlayerActionState Action { get; set; } = PlayerActionState.Free;
    public double ActionTimer { get; set; }
    public double ParryWindowDuration { get; set; }
    public double PartialDeflectMargin { get; set; }
    public double InvulnerableTimer { get; set; }
    public double NearMissCooldown { get; set; }
    public double LanternFlashVisualTimer { get; set; }
    public int ComboIndex { get; set; }
    public int ComboSign => (ComboIndex % 2 == 0) ? 1 : -1;
    public int CurrentAttackId { get; set; }
    public HashSet<int> HitGhostsThisSwing { get; } = new();
    public HashSet<int> HitObstaclesThisSwing { get; } = new();

    // Input buffer (~125 ms) so attacks/parries/dodges feel razor-sharp
    public BufferedInputAction BufferedAction { get; set; } = BufferedInputAction.None;
    public double BufferTimer { get; set; }

    // Sparse traps (unlocked via exploration, refilled automatically at Shrine — no farming!)
    public HashSet<TrapKind> UnlockedTraps { get; } = new() { TrapKind.SaltSeal };
    public Dictionary<TrapKind, int> TrapCharges { get; } = new();
    public Dictionary<TrapKind, int> MaxTrapCharges { get; } = new()
    {
        [TrapKind.SaltSeal] = 3,
        [TrapKind.AnchorTrap] = 2,
        [TrapKind.BellLure] = 3,
        [TrapKind.MirrorPrism] = 2
    };
    public TrapKind SelectedTrap { get; set; } = TrapKind.SaltSeal;

    // Sparse mechanical relics (2 active sockets — no skill tree, no loot grind!)
    public List<RelicKind> CollectedRelics { get; } = new();
    public List<RelicKind> EquippedRelics { get; } = new(2);
    public const int MaxRelicSockets = 2;

    // Active blade smear polygon (simultaneously the visual slash & exact hitbox!)
    public WeaponSmearPolygon? ActiveSmear { get; set; }
    public double ParryArcVisualTimer { get; set; }
    public double PerfectParryFlashTimer { get; set; }

    public ProceduralRig2d Rig { get; }

    public PlayerState(Vector2d spawnPos, CombatConfig cfg)
    {
        Position = spawnPos;
        AimDir = new Vector2d(1, 0);
        MaxHp = cfg.PlayerMaxHp;
        Hp = MaxHp;
        MaxPosture = cfg.PlayerMaxPosture;
        Posture = 0.0;
        MaxOilCharges = cfg.PlayerMaxOil;
        OilCharges = MaxOilCharges;
        RefillAtShrine();
        Rig = new ProceduralRig2d(spawnPos, AimDir);
    }

    public bool HasRelic(RelicKind relic) => EquippedRelics.Contains(relic);

    public void UnlockTrap(TrapKind kind)
    {
        UnlockedTraps.Add(kind);
        TrapCharges[kind] = MaxTrapCharges[kind];
    }

    public void CollectRelic(RelicKind relic)
    {
        if (!CollectedRelics.Contains(relic))
            CollectedRelics.Add(relic);
        if (EquippedRelics.Count < MaxRelicSockets && !EquippedRelics.Contains(relic))
            EquippedRelics.Add(relic);
    }

    public void ToggleEquipRelic(RelicKind relic)
    {
        if (!CollectedRelics.Contains(relic)) return;
        if (EquippedRelics.Contains(relic))
        {
            EquippedRelics.Remove(relic);
        }
        else
        {
            if (EquippedRelics.Count >= MaxRelicSockets)
                EquippedRelics.RemoveAt(0);
            EquippedRelics.Add(relic);
        }
    }

    public void CycleSelectedTrap()
    {
        var ordered = UnlockedTraps.OrderBy(t => (int)t).ToList();
        if (ordered.Count <= 1) return;
        int idx = ordered.IndexOf(SelectedTrap);
        SelectedTrap = ordered[(idx + 1) % ordered.Count];
    }

    public void RefillAtShrine()
    {
        Hp = MaxHp;
        Posture = 0.0;
        OilCharges = MaxOilCharges;
        foreach (var trap in UnlockedTraps)
            TrapCharges[trap] = MaxTrapCharges[trap];
    }

    public void Buffer(BufferedInputAction action, double bufferWindow)
    {
        BufferedAction = action;
        BufferTimer = bufferWindow;
    }

    public BufferedInputAction ConsumeBuffer()
    {
        var a = BufferedAction;
        BufferedAction = BufferedInputAction.None;
        BufferTimer = 0.0;
        return a;
    }

    public ParryOutcome EvaluateParryAgainstIncoming(Vector2d attackerPos)
    {
        if (Action != PlayerActionState.Parry) return ParryOutcome.None;
        if (!HitboxGeometry.IsWithinParryArc(Position, AimDir, attackerPos)) return ParryOutcome.None;

        if (ActionTimer <= ParryWindowDuration)
            return ParryOutcome.PerfectParry;
        if (ActionTimer <= ParryWindowDuration + PartialDeflectMargin)
            return ParryOutcome.PartialDeflect;
        return ParryOutcome.None;
    }

    public bool IsDodgingInvulnerable => Action == PlayerActionState.Dodge && InvulnerableTimer > 0.0;

    public RigPoseState ComputeRigPose(CombatConfig cfg, out double progress)
    {
        progress = 0.0;
        switch (Action)
        {
            case PlayerActionState.LightAttack:
                if (ActionTimer < cfg.LightAttack.WindupSec)
                {
                    progress = ActionTimer / Math.Max(0.01, cfg.LightAttack.WindupSec);
                    return RigPoseState.LightWindup;
                }
                if (ActionTimer < cfg.LightAttack.WindupSec + cfg.LightAttack.ActiveSec)
                {
                    progress = (ActionTimer - cfg.LightAttack.WindupSec) / Math.Max(0.01, cfg.LightAttack.ActiveSec);
                    return RigPoseState.LightActive;
                }
                progress = (ActionTimer - cfg.LightAttack.WindupSec - cfg.LightAttack.ActiveSec) / Math.Max(0.01, cfg.LightAttack.RecoverySec);
                return RigPoseState.LightRecovery;

            case PlayerActionState.HeavyAttack:
                if (ActionTimer < cfg.HeavyAttack.WindupSec)
                {
                    progress = ActionTimer / Math.Max(0.01, cfg.HeavyAttack.WindupSec);
                    return RigPoseState.HeavyWindup;
                }
                if (ActionTimer < cfg.HeavyAttack.WindupSec + cfg.HeavyAttack.ActiveSec)
                {
                    progress = (ActionTimer - cfg.HeavyAttack.WindupSec) / Math.Max(0.01, cfg.HeavyAttack.ActiveSec);
                    return RigPoseState.HeavyActive;
                }
                progress = (ActionTimer - cfg.HeavyAttack.WindupSec - cfg.HeavyAttack.ActiveSec) / Math.Max(0.01, cfg.HeavyAttack.RecoverySec);
                return RigPoseState.HeavyRecovery;

            case PlayerActionState.Riposte:
                progress = Math.Clamp(ActionTimer / Math.Max(0.01, cfg.RiposteAttack.TotalDuration), 0.0, 1.0);
                return RigPoseState.Riposte;
            case PlayerActionState.Parry:
                return RigPoseState.ParryStance;
            case PlayerActionState.ParryRecoil:
                return RigPoseState.ParryRecoil;
            case PlayerActionState.Dodge:
                return RigPoseState.Dodge;
            case PlayerActionState.Hurt:
                return RigPoseState.Hurt;
            case PlayerActionState.ShrineMenu:
                return RigPoseState.Rest;
            default:
                return Velocity.LengthSquared > 0.15 ? RigPoseState.Move : RigPoseState.Idle;
        }
    }
}
