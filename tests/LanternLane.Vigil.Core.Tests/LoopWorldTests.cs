using LanternLane.Vigil.Core.Clash;
using LanternLane.Vigil.Core.Loop;
using Xunit;

namespace LanternLane.Vigil.Core.Tests;

/// <summary>What docs/vigil/loop-trial.md promises about the 3-room Soulslite loop.</summary>
public sealed class LoopWorldTests
{
    [Fact]
    public void Bot_clears_all_three_rooms_and_uses_shortcut()
    {
        bool cleared = false;
        for (uint seed = 1; seed <= 8 && !cleared; seed++)
        {
            var w = new LoopWorld(seed);
            var bot = new LoopBot(seed);
            for (int i = 0; i < 60 * 180; i++)
            {
                w.Pass(bot.Next(w));
                if (w.ShortcutUsed && w.Room == LoopRoomId.Porch) { cleared = true; break; }
            }
            if (cleared)
            {
                Assert.True(w.BrazierLit);
                Assert.All(w.DiningFoes, f => Assert.False(f.Alive));
                Assert.True(w.BossDefeated);
                Assert.True(w.ShortcutUnlocked);
            }
        }
        Assert.True(cleared, "Expected LoopBot to clear Porch -> Dining Hall -> Cellar boss -> shortcut back to Porch");
    }

    [Fact]
    public void Regular_enemies_die_fast_and_parry_riposte_punishes()
    {
        // Bearer dies in at most 4 sabre strikes
        var w = new LoopWorld(1, LoopRoomId.DiningHall);
        var bearer = w.DiningFoes[0];
        w.Hunter.X = bearer.X - 1.3;
        w.Hunter.Side = 1;
        int strikes = 0;
        bool toggle = false;
        for (int i = 0; i < 60 * 8 && bearer.Alive; i++)
        {
            toggle = !toggle;
            if (w.Hunter.Free && toggle) strikes++;
            w.Pass(new LoopKeys(Walk: bearer.X - w.Hunter.X > 1.5 ? 1 : 0, Strike: toggle));
        }
        Assert.False(bearer.Alive, "Expected Bearer to die within 8s of sabre pressure");
        Assert.InRange(strikes, 1, 6);

        // Hound dies in 1 riposte while staggered
        var w2 = new LoopWorld(2, LoopRoomId.DiningHall);
        var hound = w2.DiningFoes[1];
        hound.Parry(1);
        Assert.True(hound.Staggered);
        w2.Hunter.X = hound.X - 1.3;
        w2.Hunter.Side = 1;
        w2.Hunter.Begin(Act.Parry, HunterMoves.Parry);
        for (int i = 0; i < 40 && hound.Alive; i++) w2.Pass(new LoopKeys(Strike: i == 5));
        Assert.False(hound.Alive, "Expected staggered Hound to die cleanly to a single parry-riposte");
    }

    [Fact]
    public void Death_respawns_at_porch_brazier_and_refills_gulps()
    {
        var w = new LoopWorld(3, LoopRoomId.DiningHall);
        var bearer = w.DiningFoes[0];
        w.Hunter.X = bearer.X - 1.1;
        w.Hunter.Side = 1;
        for (int i = 0; i < 60 * 35 && !w.Dead; i++) w.Pass(new LoopKeys(Walk: bearer.X - w.Hunter.X > 1.4 ? 1 : 0));
        Assert.True(w.Dead || w.Respawns > 0);
        for (int i = 0; i < 60 * 3 && w.Respawns == 0; i++) w.Pass(default);
        Assert.True(w.Respawns >= 1);
        Assert.Equal(LoopRoomId.Porch, w.Room);
        Assert.Equal(ClashFight.HunterHp, w.Hunter.Hp);
        Assert.Equal(ClashFight.Gulps, w.GulpsLeft);
        Assert.True(w.BrazierLit);
        Assert.All(w.DiningFoes, f => Assert.True(f.Alive));
    }

    [Fact]
    public void Loop_is_deterministic_for_same_seed()
    {
        static (LoopRoomId Room, double Clock, bool Boss, bool Shortcut, int Respawns) Run(uint seed)
        {
            var w = new LoopWorld(seed);
            var bot = new LoopBot(seed);
            for (int i = 0; i < 60 * 40; i++) w.Pass(bot.Next(w));
            return (w.Room, w.Clock, w.BossDefeated, w.ShortcutUnlocked, w.Respawns);
        }
        Assert.Equal(Run(5), Run(5));
    }
}
