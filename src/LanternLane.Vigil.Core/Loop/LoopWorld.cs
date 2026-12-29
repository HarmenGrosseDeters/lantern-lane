using g3;
using LanternLane.Vigil.Core.Clash;

namespace LanternLane.Vigil.Core.Loop;

/// <summary>
/// Pure 60 Hz deterministic 3-room Soulslite vertical slice (docs/vigil/loop-trial.md):
/// Porch (checkpoint brazier + locked shortcut gate) -> Dining Hall (Bearer & Hound + raised landing) -> Boiler Cellar (Armoured Guard boss).
/// </summary>
public sealed class LoopWorld
{
    public const double Dt = Fighter.Dt;
    public const double PorchLeft = 1.4, PorchRight = 13.8, BrazierX = 5.6, PorchGateX = 2.4;
    public const double DiningLeft = 1.2, DiningRight = 16.8;
    public const double CellarGateX = 13.6, BossHp = 420;

    private readonly List<LoopEvent> events = new();
    private readonly List<ClashEvent> bossEvents = new();
    private readonly uint seed;
    private LoopKeys last;
    private double parryAge = 99, safe, freeze, respawnTimer, shortcutLockCooldown;
    private bool healed, wound, struckHit, charged;
    private int step, dodges;
    private double sinceDodge = 9;
    private bool bossStartedOnce;

    public LoopRoomId Room { get; private set; } = LoopRoomId.Porch;
    public Fighter Hunter { get; private set; }
    public List<LoopEnemy> DiningFoes { get; }
    public ClashFight? BossFight { get; private set; }
    public IReadOnlyList<LoopEvent> Events => events;
    public IReadOnlyList<ClashEvent> BossEvents => bossEvents;
    public double Clock { get; private set; }
    public int GulpsLeft { get; private set; } = ClashFight.Gulps;
    public double RallyPool { get; private set; }
    public double RallyTimer { get; private set; }
    public double LanternGlow { get; private set; } = 1.0;
    public WeaponKind Weapon => Hunter.Weapon;
    public bool BrazierLit { get; private set; }
    public bool ShortcutUnlocked { get; private set; }
    public bool ShortcutUsed { get; private set; }
    public bool BossDefeated { get; private set; }
    public bool Dead { get; private set; }
    public int Respawns { get; private set; }
    public bool Frozen => Room == LoopRoomId.Cellar && BossFight is not null ? BossFight.Frozen : freeze > 0;
    public bool ParryOpen => Hunter.Act == Act.Guard && parryAge < (IsHalberd ? HalberdMoves.ParryTime : ClashFight.ParryTime);
    public bool Safe => Hunter.Act is Act.Dash or Act.Hop && Hunter.Time >= ClashFight.SafeFrom && Hunter.Time < (dodges > 1 ? ClashFight.SafeAgain : ClashFight.SafeTo) || safe > 0;
    public bool NearBrazier => Room == LoopRoomId.Porch && Math.Abs(Hunter.X - BrazierX) < 1.35;
    public bool NearShortcutGate => (Room == LoopRoomId.Porch && Math.Abs(Hunter.X - PorchGateX) < 1.25)
        || (Room == LoopRoomId.Cellar && Math.Abs(Hunter.X - CellarGateX) < 1.35);

    private bool IsHalberd => Hunter.Weapon == WeaponKind.Halberd;
    private Clip StandClip => IsHalberd ? HalberdMoves.Stand : HunterMoves.Stand;
    private Clip GuardClip => IsHalberd ? HalberdMoves.Guard : HunterMoves.Guard;
    private Clip ChargeClip => IsHalberd ? HalberdMoves.Charge : HunterMoves.Charge;
    private Blow FirstBlow => IsHalberd ? HalberdMoves.Sweep1 : HunterMoves.First;
    private Blow SecondBlow => IsHalberd ? HalberdMoves.Sweep2 : HunterMoves.Second;
    private Blow ThirdBlow => IsHalberd ? HalberdMoves.Lunge : HunterMoves.Third;
    private Blow HeavyBlow => IsHalberd ? HalberdMoves.Crush : HunterMoves.Heavy;
    private Blow RiposteBlow => IsHalberd ? HalberdMoves.Riposte : HunterMoves.Riposte;

    public LoopWorld(uint seed, LoopRoomId startRoom = LoopRoomId.Porch, WeaponKind weapon = WeaponKind.Sabre)
    {
        this.seed = seed;
        DiningFoes =
        [
            new LoopEnemy(0, LoopEnemyKind.Bearer, 7.4),
            new LoopEnemy(1, LoopEnemyKind.Hound, 13.0)
        ];
        Hunter = new Fighter(Build.Hunter, weapon == WeaponKind.Halberd ? HalberdMoves.Stand : HunterMoves.Stand, 4.4, 1, ClashFight.HunterHp) { Weapon = weapon };
        if (startRoom != LoopRoomId.Porch) EnterRoom(startRoom, startRoom == LoopRoomId.DiningHall ? 2.6 : 3.2, 1);
    }

    public double RoomLeft => Room switch { LoopRoomId.Porch => PorchLeft, LoopRoomId.DiningHall => DiningLeft, _ => ClashFight.Left };
    public double RoomRight => Room switch { LoopRoomId.Porch => PorchRight, LoopRoomId.DiningHall => DiningRight, _ => ClashFight.Right };

    /// <summary>Floor elevation in metres above baseline. Dining Hall includes a raised right gallery step.</summary>
    public double FloorHeight(double x)
    {
        if (Room != LoopRoomId.DiningHall) return 0;
        if (x <= 10.2) return 0;
        if (x >= 11.2) return 0.22;
        double u = (x - 10.2) / 1.0;
        return 0.22 * u * u * (3 - 2 * u);
    }

    public void Pass(in LoopKeys keys)
    {
        events.Clear();
        bossEvents.Clear();
        Clock += Dt;
        shortcutLockCooldown -= Dt;

        if (Dead)
        {
            respawnTimer -= Dt;
            if (Room == LoopRoomId.Cellar && BossFight is not null)
            {
                BossFight.Pass(default);
                bossEvents.AddRange(BossFight.Events);
                Hunter = BossFight.Hunter;
                (RallyPool, RallyTimer, LanternGlow) = (0, 0, 0);
            }
            else Hunter.Pass(RoomLeft, RoomRight);
            if (respawnTimer <= 0) RespawnAtBrazier();
            last = keys;
            return;
        }

        if (Room == LoopRoomId.Cellar && BossFight is not null && !BossDefeated)
        {
            StepBossRoom(keys);
            last = keys;
            return;
        }

        if (freeze > 0) { freeze -= Dt; last = keys; return; }

        if (keys.SwitchWeapon && !last.SwitchWeapon && Hunter.Free)
        {
            Hunter.Weapon = Hunter.Weapon == WeaponKind.Sabre ? WeaponKind.Halberd : WeaponKind.Sabre;
            Hunter.Begin(Act.Stand, StandClip);
            events.Add(new LoopEvent(LoopHappened.WeaponSwitched, Hunter.Body.Hand, Much: (int)Hunter.Weapon));
        }

        StepExplorer(keys);
        if (Room == LoopRoomId.DiningHall) StepDiningFoes();
        if (RallyTimer > 0 && (RallyTimer -= Dt) <= 0) RallyPool = 0;
        double glowTarget = Dead ? 0 : RallyPool > 0 ? 0.48 : 1.0;
        LanternGlow += (glowTarget - LanternGlow) * (1 - Math.Exp(-4.0 * Dt));
        CheckTriggers(keys);
        last = keys;
    }

    private void StepBossRoom(in LoopKeys keys)
    {
        var bf = BossFight!;
        var ck = new ClashKeys(keys.Walk, keys.Strike, keys.Guard, keys.Dodge, keys.Heal, keys.SwitchWeapon);
        bf.Pass(ck);
        bossEvents.AddRange(bf.Events);
        Hunter = bf.Hunter;
        GulpsLeft = bf.GulpsLeft;
        RallyPool = bf.RallyPool;
        RallyTimer = bf.RallyTimer;
        LanternGlow = bf.LanternGlow;

        if (bf.Won && !BossDefeated)
        {
            BossDefeated = true;
            ShortcutUnlocked = true;
            events.Add(new LoopEvent(LoopHappened.BossDefeated, bf.Guard.Body.Chest, Much: 1));
            events.Add(new LoopEvent(LoopHappened.ShortcutUnlocked, new Vector2d(CellarGateX, 1.0)));
        }
        else if (bf.Lost && !Dead)
        {
            Dead = true;
            respawnTimer = 1.8;
        }
    }

    private void StepExplorer(in LoopKeys keys)
    {
        var h = Hunter;
        bool strikeDown = keys.Strike && !last.Strike;
        bool guardDown = keys.Guard && !last.Guard;
        bool dodgeDown = keys.Dodge && !last.Dodge;
        bool healDown = keys.Heal && !last.Heal;

        h.Speed = Toward(h.Speed, 0, 26 * Dt);
        parryAge += Dt;
        safe -= Dt;
        sinceDodge += Dt;

        if (h.Act == Act.Heal && !healed && h.Time >= ClashFight.HealAt)
        {
            healed = true;
            h.Hp = Math.Min(ClashFight.HunterHp, h.Hp + ClashFight.HealBy);
            events.Add(new LoopEvent(LoopHappened.HunterHealed, h.Body.Head));
        }

        if (h.Act == Act.Charge)
        {
            if (h.Time >= ClashFight.FullCharge && !charged) charged = true;
            if (h.Time > ClashFight.MostCharge || !keys.Strike)
            {
                bool full = h.Time >= ClashFight.FullCharge;
                var b = full ? HeavyBlow : FirstBlow;
                struckHit = false;
                h.Begin(Act.Strike, b.Clip, b);
                events.Add(new LoopEvent(LoopHappened.HunterSwing, h.Body.Hand, Much: full ? 2 : 1));
            }
            h.Pass(RoomLeft, RoomRight);
            ResolveHunterMelee();
            return;
        }

        if (h.Act == Act.Strike && h.Blow == FirstBlow && !wound && h.Time >= (IsHalberd ? 0.12 : 0.105))
        {
            wound = true;
            if (keys.Strike) { h.Begin(Act.Charge, ChargeClip); charged = false; h.Pass(RoomLeft, RoomRight); return; }
        }

        if (h.Act == Act.Guard && !keys.Guard && h.Time > 0.10) h.Begin(Act.Stand, StandClip);

        if (dodgeDown && (h.Free || (h.Act == Act.Strike && h.Time < (IsHalberd ? 0.10 : 0.08))) && !(sinceDodge < 0.65 && dodges >= 2))
        {
            dodges = sinceDodge < ClashFight.Winded ? dodges + 1 : 1;
            sinceDodge = 0;
            bool back = keys.Walk != 0 && Math.Sign(keys.Walk) != h.Side;
            if (keys.Walk != 0 && !back) h.Side = Math.Sign(keys.Walk);
            h.Speed = 0;
            h.Begin(back ? Act.Hop : Act.Dash, back ? HunterMoves.Hop : HunterMoves.Dash);
            events.Add(new LoopEvent(LoopHappened.HunterDodged, new Vector2d(h.X, FloorHeight(h.X))));
        }
        else if (guardDown && (h.Free || (h.Act == Act.Strike && h.Time < (IsHalberd ? 0.10 : 0.08))))
        {
            parryAge = 0;
            h.Begin(Act.Guard, GuardClip);
        }
        else if (strikeDown && h.Free)
        {
            if (h.Act == Act.Parry)
            {
                struckHit = false;
                wound = true;
                step = 1;
                h.Speed *= 0.35;
                h.Begin(Act.Strike, RiposteBlow.Clip, RiposteBlow);
                events.Add(new LoopEvent(LoopHappened.HunterSwing, h.Body.Hand, Much: 3));
            }
            else
            {
                step = h.Act == Act.Strike && h.Blow == FirstBlow ? 2
                    : h.Act == Act.Strike && h.Blow == SecondBlow || h.Act == Act.Dash ? 3 : 1;
                var blow = step switch { 1 => FirstBlow, 2 => SecondBlow, _ => ThirdBlow };
                struckHit = false;
                wound = false;
                h.Speed *= 0.4;
                h.Begin(Act.Strike, blow.Clip, blow);
                events.Add(new LoopEvent(LoopHappened.HunterSwing, h.Body.Hand, Much: 1));
            }
        }
        else if (healDown && h.Free && !(Room == LoopRoomId.Porch && NearBrazier) && GulpsLeft > 0 && h.Hp < ClashFight.HunterHp)
        {
            GulpsLeft--;
            healed = false;
            h.Speed = 0;
            h.Begin(Act.Heal, IsHalberd ? HalberdMoves.Heal : HunterMoves.Heal);
        }
        else if (h.Act is not (Act.Stand or Act.Guard or Act.Charge) && (h.Time >= h.Clip.Length || h.Time >= h.Clip.Free + 0.05 && keys.Walk != 0))
            h.Begin(Act.Stand, StandClip);

        if (h.Act is Act.Stand or Act.Guard)
        {
            if (keys.Walk != 0)
            {
                h.Side = Math.Sign(keys.Walk);
                double most = h.Act == Act.Guard ? ClashFight.Guarding : ClashFight.Forward;
                h.Speed = Toward(h.Speed, Math.Clamp(keys.Walk, -1, 1) * most, 52 * Dt);
            }
        }

        h.Pass(RoomLeft, RoomRight);
        ResolveHunterMelee();
    }

    private void ReclaimFlame(double amount)
    {
        if (RallyPool <= 0) return;
        double take = Math.Min(RallyPool, amount);
        Hunter.Hp = Math.Min(ClashFight.HunterHp, Hunter.Hp + take);
        RallyPool -= take;
        if (RallyPool < 0.1) (RallyPool, RallyTimer) = (0, 0);
        LanternGlow = 1.55;
    }

    private void ResolveHunterMelee()
    {
        if (Room != LoopRoomId.DiningHall || Hunter.Blow is not { } blow || !Hunter.Hits || struckHit) return;
        foreach (var foe in DiningFoes)
        {
            if (!foe.Alive) continue;
            double dx = (foe.X - Hunter.X) * Hunter.Side;
            double baseReach = blow == ThirdBlow || blow == RiposteBlow ? 2.15 : blow.Heavy ? 2.0 : 1.85;
            double reach = baseReach * (IsHalberd ? 1.25 : 1.0);
            if (dx < -0.25 || dx > reach) continue;
            struckHit = true;
            double dmg = foe.Staggered ? 42 : blow.Heavy ? (IsHalberd ? 30 : 24) : blow == RiposteBlow ? 36 : blow == ThirdBlow ? 15 : 13;
            foe.Hurt(dmg, Hunter.Side);
            ReclaimFlame(blow.Heavy ? 12 : 7);
            freeze = blow.Heavy || foe.Staggered ? 0.09 : 0.05;
            events.Add(new LoopEvent(LoopHappened.EnemyHit, new Vector2d(foe.X, FloorHeight(foe.X) + 0.9), foe.Id, dmg));
            if (!foe.Alive) events.Add(new LoopEvent(LoopHappened.EnemyDied, new Vector2d(foe.X, FloorHeight(foe.X) + 0.8), foe.Id));
            return;
        }
    }

    private void StepDiningFoes()
    {
        foreach (var foe in DiningFoes)
        {
            if (!foe.Alive) continue;
            var (windup, attack, hitsNow) = foe.Pass(Hunter.X, Dt);
            var pos = new Vector2d(foe.X, FloorHeight(foe.X) + 0.9);
            if (windup) events.Add(new LoopEvent(LoopHappened.EnemyWindup, pos, foe.Id));
            if (attack) events.Add(new LoopEvent(LoopHappened.EnemyAttack, pos, foe.Id));
            if (!hitsNow || foe.AttackMet) continue;

            double dx = Math.Abs(Hunter.X - foe.X);
            if (dx > foe.Reach * 0.92) continue;
            if (Safe) continue;

            foe.AttackMet = true;
            bool facing = (foe.X - Hunter.X) * Hunter.Side > 0;
            if (facing && Hunter.Act == Act.Guard && parryAge < (IsHalberd ? HalberdMoves.ParryTime : ClashFight.ParryTime))
            {
                parryAge = 99;
                Hunter.Begin(Act.Parry, HunterMoves.Parry);
                foe.Parry(Hunter.Side);
                ReclaimFlame(5);
                freeze = 0.09;
                events.Add(new LoopEvent(LoopHappened.HunterParried, pos, foe.Id));
                events.Add(new LoopEvent(LoopHappened.EnemyParried, pos, foe.Id));
                continue;
            }
            if (facing && Hunter.Act is Act.Guard or Act.Held)
            {
                Hunter.Begin(Act.Held, HunterMoves.Held);
                freeze = 0.05;
                continue;
            }

            Hunter.Hp -= foe.Damage;
            safe = 0.45;
            freeze = 0.07;
            events.Add(new LoopEvent(LoopHappened.HunterHurt, new Vector2d(Hunter.X, FloorHeight(Hunter.X) + 1.0), foe.Id, foe.Damage));
            if (Hunter.Hp <= 0)
            {
                Hunter.Hp = 0;
                (RallyPool, RallyTimer, LanternGlow) = (0, 0, 0);
                Hunter.Begin(Act.Fall, HunterMoves.Fall);
                Dead = true;
                respawnTimer = 1.8;
            }
            else
            {
                if (RallyPool > 0) (RallyPool, RallyTimer, LanternGlow) = (0, 0, 0.40);
                else
                {
                    RallyPool = Math.Min(foe.Damage * 0.32, ClashFight.HunterHp - Hunter.Hp);
                    RallyTimer = ClashFight.RallyDuration;
                    LanternGlow = 0.45;
                }
                Hunter.Side = foe.X > Hunter.X ? 1 : -1;
                Hunter.Begin(Act.Hurt, HunterMoves.Hurt);
            }
        }
    }

    private void CheckTriggers(in LoopKeys keys)
    {
        bool interact = (keys.Interact && !last.Interact) || (keys.Heal && !last.Heal && Room == LoopRoomId.Porch && NearBrazier);

        if (Room == LoopRoomId.Porch)
        {
            if (!BrazierLit && Math.Abs(Hunter.X - BrazierX) < 1.8)
            {
                BrazierLit = true;
                events.Add(new LoopEvent(LoopHappened.BrazierLit, new Vector2d(BrazierX, 1.0)));
            }
            if (NearBrazier && interact)
            {
                Hunter.Hp = ClashFight.HunterHp;
                GulpsLeft = ClashFight.Gulps;
                (RallyPool, RallyTimer, LanternGlow) = (0, 0, 1.0);
                foreach (var f in DiningFoes) f.Reset();
                events.Add(new LoopEvent(LoopHappened.BrazierRested, new Vector2d(BrazierX, 1.0)));
                return;
            }
            if (NearShortcutGate && keys.Walk < -0.1)
            {
                if (ShortcutUnlocked)
                {
                    ShortcutUsed = true;
                    EnterRoom(LoopRoomId.Cellar, CellarGateX - 0.8, -1);
                    events.Add(new LoopEvent(LoopHappened.ShortcutUsed, new Vector2d(Hunter.X, 1.0)));
                    return;
                }
                if (shortcutLockCooldown <= 0)
                {
                    shortcutLockCooldown = 2.0;
                    events.Add(new LoopEvent(LoopHappened.ShortcutLocked, new Vector2d(PorchGateX, 1.0)));
                }
            }
            if (Hunter.X >= PorchRight - 0.7 && keys.Walk > 0.1)
                EnterRoom(LoopRoomId.DiningHall, DiningLeft + 1.0, 1);
        }
        else if (Room == LoopRoomId.DiningHall)
        {
            if (Hunter.X <= DiningLeft + 0.5 && keys.Walk < -0.1)
                EnterRoom(LoopRoomId.Porch, PorchRight - 1.2, -1);
            else if (Hunter.X >= DiningRight - 0.7 && keys.Walk > 0.1)
                EnterRoom(LoopRoomId.Cellar, ClashFight.Left + 0.9, 1);
        }
        else if (Room == LoopRoomId.Cellar && BossDefeated)
        {
            if (Hunter.X <= ClashFight.Left + 0.5 && keys.Walk < -0.1)
                EnterRoom(LoopRoomId.DiningHall, DiningRight - 1.3, -1);
            else if (Hunter.X >= CellarGateX - 0.2 && (keys.Walk > 0.1 || interact))
            {
                ShortcutUsed = true;
                EnterRoom(LoopRoomId.Porch, PorchGateX + 0.8, 1);
                events.Add(new LoopEvent(LoopHappened.ShortcutUsed, new Vector2d(Hunter.X, 1.0)));
            }
        }
    }

    private void EnterRoom(LoopRoomId next, double x, int side)
    {
        var weapon = Hunter.Weapon;
        Room = next;
        Hunter.X = x;
        Hunter.Side = side;
        Hunter.Speed = 0;
        Hunter.Begin(Act.Stand, StandClip);
        Hunter.Feet.Snap(x, side);
        if (next == LoopRoomId.Cellar && !BossDefeated)
        {
            BossFight = new ClashFight(seed, BossHp, weapon);
            BossFight.SyncHunter(Hunter.Hp, GulpsLeft, Math.Max(ClashFight.Left + 1.2, x), weapon);
            Hunter = BossFight.Hunter;
            if (!bossStartedOnce)
            {
                bossStartedOnce = true;
                events.Add(new LoopEvent(LoopHappened.BossStarted, BossFight.Guard.Body.Chest));
            }
        }
        events.Add(new LoopEvent(LoopHappened.RoomChanged, new Vector2d(x, FloorHeight(x)), (int)next));
    }

    public void RespawnAtBrazier()
    {
        var weapon = Hunter.Weapon;
        Dead = false;
        Respawns++;
        Room = LoopRoomId.Porch;
        BrazierLit = true;
        Hunter = new Fighter(Build.Hunter, weapon == WeaponKind.Halberd ? HalberdMoves.Stand : HunterMoves.Stand, BrazierX, 1, ClashFight.HunterHp) { Weapon = weapon };
        GulpsLeft = ClashFight.Gulps;
        (RallyPool, RallyTimer, LanternGlow) = (0, 0, 1.0);
        foreach (var f in DiningFoes) f.Reset();
        if (!BossDefeated) BossFight = null;
        events.Add(new LoopEvent(LoopHappened.Respawned, new Vector2d(BrazierX, 1.0)));
    }

    private static double Toward(double v, double goal, double most) => v + Math.Clamp(goal - v, -most, most);
}
