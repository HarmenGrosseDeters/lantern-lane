using g3;

namespace LanternLane.Vigil.Core.Loop;

public enum LoopRoomId { Porch = 0, DiningHall = 1, Cellar = 2 }

public enum LoopEnemyKind { Bearer, Hound }

public enum LoopEnemyState { Idle, Approach, Windup, Attack, Recover, Staggered, Dead }

public enum LoopHappened
{
    RoomChanged,
    BrazierLit,
    BrazierRested,
    ShortcutLocked,
    ShortcutUnlocked,
    ShortcutUsed,
    EnemyWindup,
    EnemyAttack,
    EnemyHit,
    EnemyParried,
    EnemyDied,
    HunterSwing,
    HunterHurt,
    HunterParried,
    HunterHealed,
    HunterDodged,
    Respawned,
    BossStarted,
    BossDefeated,
    WeaponSwitched
}

public readonly record struct LoopEvent(LoopHappened What, Vector2d At, int TargetId = -1, double Much = 1);

/// <summary>Inputs for one 60 Hz step of the 3-room Soulslite loop.</summary>
public readonly record struct LoopKeys(double Walk = 0, bool Strike = false, bool Guard = false, bool Dodge = false, bool Heal = false, bool Interact = false, bool SwitchWeapon = false);
