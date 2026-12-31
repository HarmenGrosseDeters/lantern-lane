using LanternLane.Vigil.Core.Clash;

namespace LanternLane.Vigil.Core.Loop;

/// <summary>Deterministic playtest bot that navigates all 3 rooms, defeats both regular foes, clears the boss, and takes the shortcut.</summary>
public sealed class LoopBot
{
    private readonly ClashBot bossBot;
    private bool toggled;

    public LoopBot(uint seed) => bossBot = new ClashBot(ClashHabit.Good, seed);

    public LoopKeys Next(LoopWorld w)
    {
        toggled = !toggled;
        if (w.Dead) return default;

        if (w.Room == LoopRoomId.Porch)
        {
            if (!w.BrazierLit) return new LoopKeys(Walk: w.Hunter.X < LoopWorld.BrazierX ? 1 : -1);
            return new LoopKeys(Walk: 1);
        }

        if (w.Room == LoopRoomId.DiningHall)
        {
            if (w.Hunter.Hp < 55 && w.GulpsLeft > 0) return new LoopKeys(Heal: toggled);
            var foe = w.DiningFoes.FirstOrDefault(f => f.Alive);
            if (foe is null) return new LoopKeys(Walk: 1);

            double dx = foe.X - w.Hunter.X;
            double apart = Math.Abs(dx);
            int dir = dx >= 0 ? 1 : -1;
            if (foe.State == LoopEnemyState.Windup && foe.Time >= foe.Windup - 0.14 && apart <= foe.Reach + 0.3)
                return new LoopKeys(Walk: dir, Guard: true);
            if (foe.Staggered && apart < 1.95)
                return new LoopKeys(Walk: dir, Strike: toggled);
            if (apart <= 1.75)
                return new LoopKeys(Walk: dir, Strike: toggled);
            return new LoopKeys(Walk: dir);
        }

        // Room 2: Cellar boss duel -> unlocked shortcut back to Porch
        if (!w.BossDefeated && w.BossFight is { } bf)
        {
            var ck = bossBot.Next(bf);
            return new LoopKeys(ck.Walk, ck.Strike, ck.Guard, ck.Dodge, ck.Heal);
        }
        return new LoopKeys(Walk: 1, Interact: w.Hunter.X >= LoopWorld.CellarGateX - 0.25 && toggled);
    }
}
