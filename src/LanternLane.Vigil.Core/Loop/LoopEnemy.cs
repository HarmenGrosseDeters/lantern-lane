using LanternLane.Vigil.Core.Clash;

namespace LanternLane.Vigil.Core.Loop;

/// <summary>
/// Fast, readable regular enemy for the Dining Hall (Censer-Bearer or Cellar Hound).
/// Regular foes die in 2-4 sabre hits or 1 parry-riposte, keeping pacing snappy before the Cellar boss.
/// </summary>
public sealed class LoopEnemy
{
    public int Id { get; }
    public LoopEnemyKind Kind { get; }
    public double HomeX { get; }
    public double X { get; internal set; }
    public double Speed { get; internal set; }
    public int Side { get; internal set; } = -1;
    public double MaxHp { get; }
    public double Hp { get; internal set; }
    public LoopEnemyState State { get; private set; } = LoopEnemyState.Idle;
    public double Time { get; private set; }
    public bool AttackMet { get; internal set; }
    public bool Alive => State != LoopEnemyState.Dead;
    public bool Staggered => State == LoopEnemyState.Staggered;

    public double Reach => Kind == LoopEnemyKind.Bearer ? 1.65 : 1.55;
    public double Windup => Kind == LoopEnemyKind.Bearer ? 0.56 : 0.44;
    public double Active => Kind == LoopEnemyKind.Bearer ? 0.14 : 0.20;
    public double Recover => Kind == LoopEnemyKind.Bearer ? 0.55 : 0.48;
    public int Damage => Kind == LoopEnemyKind.Bearer ? 16 : 14;
    public double ApproachSpeed => Kind == LoopEnemyKind.Bearer ? 1.85 : 3.4;

    public LoopEnemy(int id, LoopEnemyKind kind, double homeX)
    {
        Id = id;
        Kind = kind;
        HomeX = homeX;
        MaxHp = kind == LoopEnemyKind.Bearer ? 38 : 28;
        Reset();
    }

    public void Reset()
    {
        X = HomeX;
        Speed = 0;
        Side = -1;
        Hp = MaxHp;
        State = LoopEnemyState.Idle;
        Time = 0;
        AttackMet = false;
    }

    public void Hurt(double much, int knockSide)
    {
        if (!Alive) return;
        Hp -= much;
        X = Math.Clamp(X + knockSide * (Kind == LoopEnemyKind.Hound ? 0.42 : 0.24), LoopWorld.DiningLeft + 0.4, LoopWorld.DiningRight - 0.4);
        if (Hp <= 0)
        {
            Hp = 0;
            State = LoopEnemyState.Dead;
            Time = 0;
            Speed = 0;
            return;
        }
        if (State != LoopEnemyState.Windup || much >= 24)
        {
            State = LoopEnemyState.Recover;
            Time = 0.22;
        }
    }

    public void Parry(int knockSide)
    {
        if (!Alive) return;
        State = LoopEnemyState.Staggered;
        Time = 0;
        Speed = 0;
        AttackMet = true;
        X = Math.Clamp(X + knockSide * 0.55, LoopWorld.DiningLeft + 0.4, LoopWorld.DiningRight - 0.4);
    }

    public (bool StartedWindup, bool StartedAttack, bool HitsNow) Pass(double hunterX, double dt)
    {
        if (!Alive) return (false, false, false);
        Time += dt;
        double apart = Math.Abs(hunterX - X);
        int dir = hunterX >= X ? 1 : -1;
        Speed = 0;

        switch (State)
        {
            case LoopEnemyState.Idle:
                if (apart < (Kind == LoopEnemyKind.Hound ? 6.2 : 5.4))
                {
                    Side = dir;
                    State = LoopEnemyState.Approach;
                    Time = 0;
                }
                return (false, false, false);

            case LoopEnemyState.Approach:
                Side = dir;
                if (apart <= Reach - 0.12)
                {
                    State = LoopEnemyState.Windup;
                    Time = 0;
                    AttackMet = false;
                    return (true, false, false);
                }
                Speed = dir * ApproachSpeed;
                X = Math.Clamp(X + Speed * dt, LoopWorld.DiningLeft + 0.4, LoopWorld.DiningRight - 0.4);
                return (false, false, false);

            case LoopEnemyState.Windup:
                if (Time >= Windup)
                {
                    State = LoopEnemyState.Attack;
                    Time = 0;
                    AttackMet = false;
                    return (false, true, true);
                }
                return (false, false, false);

            case LoopEnemyState.Attack:
                if (Kind == LoopEnemyKind.Hound)
                {
                    Speed = Side * (2.2 / Active);
                    X = Math.Clamp(X + Speed * dt, LoopWorld.DiningLeft + 0.4, LoopWorld.DiningRight - 0.4);
                }
                if (Time >= Active)
                {
                    State = LoopEnemyState.Recover;
                    Time = 0;
                    return (false, false, false);
                }
                return (false, false, !AttackMet);

            case LoopEnemyState.Recover:
                if (Time >= Recover)
                {
                    State = LoopEnemyState.Approach;
                    Time = 0;
                }
                return (false, false, false);

            case LoopEnemyState.Staggered:
                if (Time >= (Kind == LoopEnemyKind.Bearer ? 1.65 : 1.50))
                {
                    State = LoopEnemyState.Approach;
                    Time = 0;
                }
                return (false, false, false);

            default:
                return (false, false, false);
        }
    }
}
