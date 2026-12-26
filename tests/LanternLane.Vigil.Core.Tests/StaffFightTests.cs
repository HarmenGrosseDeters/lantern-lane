using g3;
using LanternLane.Vigil.Core.Staff;
using Xunit;

namespace LanternLane.Vigil.Core.Tests;

public class StaffFightTests
{
    private static readonly StaffInput Idle = default;

    private static List<StaffEvent> Run(StaffFight f, StaffInput input, double seconds)
    {
        var events = new List<StaffEvent>();
        int steps = (int)Math.Round(seconds / StaffFight.Dt);
        for (int i = 0; i < steps; i++)
        {
            f.Step(input);
            events.AddRange(f.Events);
        }
        return events;
    }

    [Fact]
    public void UnchargedStaffStrikeAlwaysHitsAndPushes()
    {
        var f = new StaffFight(1, StaffMode.Wave1);
        f.ClearForTest(new Vector2d(9.0, 5.0), startCharge: 0);
        var e = f.AddEnemy(StaffEnemyKind.Charger, new Vector2d(9.0, 6.7), instant: true);
        int hpBefore = e.Hp;
        double yBefore = e.Position.y;

        f.Step(new StaffInput(Vector2d.Zero, new Vector2d(9.0, 8.0), Strike: true, Parry: false, Dash: false));

        Assert.Equal(hpBefore - 1, e.Hp);
        Assert.True(e.Position.y > yBefore + 0.35, $"Expected crisp knockback shove, y went {yBefore:0.00} -> {e.Position.y:0.00}");
    }

    [Fact]
    public void ChargedStrikeDoesNotWasteChargeOnWhiff()
    {
        var f = new StaffFight(2, StaffMode.Wave1);
        f.ClearForTest(new Vector2d(9.0, 5.0), startCharge: 2);
        f.AddEnemy(StaffEnemyKind.Charger, new Vector2d(15.0, 10.0), instant: true);

        f.Step(new StaffInput(Vector2d.Zero, new Vector2d(9.0, 8.0), Strike: true, Parry: false, Dash: false));

        Assert.Equal(2, f.Charge);
        Assert.Equal(0, f.LaunchesLanded);
    }

    [Fact]
    public void ChargedLaunchBlastsEnemyIntoAllyForDominoCrashAndChain()
    {
        var f = new StaffFight(3, StaffMode.Wave1);
        f.ClearForTest(new Vector2d(6.0, 6.0), startCharge: 1);
        var a = f.AddEnemy(StaffEnemyKind.Charger, new Vector2d(7.8, 6.0), instant: true);
        var b = f.AddEnemy(StaffEnemyKind.Warden, new Vector2d(10.5, 6.0), instant: true);
        var c = f.AddEnemy(StaffEnemyKind.Slinger, new Vector2d(13.2, 6.0), instant: true);

        f.Step(new StaffInput(Vector2d.Zero, new Vector2d(14.0, 6.0), Strike: true, Parry: false, Dash: false));
        Assert.Equal(0, f.Charge);
        Assert.Equal(StaffEnemyState.Launched, a.State);

        var events = Run(f, Idle, 1.0);

        Assert.Contains(events, ev => ev.Kind == StaffEventKind.DominoCrash);
        Assert.True(f.FriendlyFireHits >= 2, $"Expected domino friendly-fire hits, got {f.FriendlyFireHits}");
        Assert.False(a.Alive, "Launched charger should shatter after slamming into Warden");
        Assert.True(b.Hp < b.MaxHp, "Warden should lose major HP from the flying Charger");
        Assert.False(c.Alive, "Warden domino-launch should chain into and kill the Slinger behind him");
        Assert.True(f.Charge >= 1, "Domino x2 chain should grant +1 bonus Charge");
    }

    [Fact]
    public void ParryDeflectsSlingerOrbIntoEnemyAndGrantsCharge()
    {
        var f = new StaffFight(4, StaffMode.Wave1);
        f.ClearForTest(new Vector2d(9.0, 5.0), startCharge: 0);
        var victim = f.AddEnemy(StaffEnemyKind.Charger, new Vector2d(9.0, 9.0), instant: true);
        f.Orbs.Add(new StaffOrb
        {
            OwnerId = 99,
            Position = new Vector2d(9.0, 6.4),
            Velocity = new Vector2d(0, -StaffFight.OrbSpeed)
        });

        f.Step(new StaffInput(Vector2d.Zero, victim.Position, Strike: false, Parry: true, Dash: false));
        var events = Run(f, new StaffInput(Vector2d.Zero, victim.Position, false, false, false), 0.7);

        Assert.Equal(1, f.ParriesLanded);
        Assert.Equal(1, f.Charge);
        Assert.Equal(0, f.DashRest);
        Assert.False(victim.Alive, "Parry-reflected fire orb (3 dmg) should instant-kill a 3-HP Charger");
        Assert.Contains(events, ev => ev.Kind == StaffEventKind.FriendlyFireHit);
    }

    [Fact]
    public void ParryAikidoDeflectsChargingEnemyIntoAlly()
    {
        var f = new StaffFight(5, StaffMode.Wave1);
        f.ClearForTest(new Vector2d(9.0, 5.0), startCharge: 0);
        var rusher = f.AddEnemy(StaffEnemyKind.Charger, new Vector2d(9.0, 6.6), instant: true);
        rusher.State = StaffEnemyState.Attack;
        rusher.AttackDir = new Vector2d(0, -1);
        rusher.AttackLength = 6.0;
        var ally = f.AddEnemy(StaffEnemyKind.Slinger, new Vector2d(12.2, 6.2), instant: true);

        f.Step(new StaffInput(Vector2d.Zero, ally.Position, Strike: false, Parry: true, Dash: false));
        var events = Run(f, Idle, 0.7);

        Assert.Equal(1, f.ParriesLanded);
        Assert.Equal(1, f.Charge);
        Assert.Equal(StaffFight.MaxLives, f.Lives);
        Assert.False(ally.Alive, "Aikido-deflected charger should slam into and kill the Slinger");
        Assert.Contains(events, ev => ev.Kind == StaffEventKind.DominoCrash);
    }

    [Fact]
    public void ParryWardenSweepStaggersWardenAndGrantsCharge()
    {
        var f = new StaffFight(6, StaffMode.Wave2);
        f.ClearForTest(new Vector2d(9.0, 5.0), startCharge: 0);
        var warden = f.AddEnemy(StaffEnemyKind.Warden, new Vector2d(9.0, 7.0), instant: true);
        warden.State = StaffEnemyState.Attack;
        warden.AttackDir = new Vector2d(0, -1);
        warden.StateTime = 0.04;

        f.Step(new StaffInput(Vector2d.Zero, warden.Position, Strike: false, Parry: true, Dash: false));
        f.Step(Idle);

        Assert.Equal(1, f.ParriesLanded);
        Assert.Equal(1, f.Charge);
        Assert.Equal(StaffFight.MaxLives, f.Lives);
        Assert.Equal(StaffEnemyState.Staggered, warden.State);
    }

    [Fact]
    public void WardenSweepDealsLiveFriendlyFireToAllies()
    {
        var f = new StaffFight(7, StaffMode.Wave2);
        f.ClearForTest(new Vector2d(2.0, 2.0), startCharge: 0);
        var warden = f.AddEnemy(StaffEnemyKind.Warden, new Vector2d(9.0, 7.0), instant: true);
        var charger = f.AddEnemy(StaffEnemyKind.Charger, new Vector2d(9.0, 5.4), instant: true);
        warden.State = StaffEnemyState.Attack;
        warden.AttackDir = new Vector2d(0, -1);
        warden.StateTime = 0.04;

        var events = Run(f, Idle, 0.25);

        Assert.False(charger.Alive, "Warden's 3-dmg sweep should smash a 3-HP Charger caught in its arc");
        Assert.Contains(events, ev => ev.Kind == StaffEventKind.FriendlyFireHit);
    }

    [Fact]
    public void LaunchedEnemyIntoPillarCausesWallSlamDamage()
    {
        var f = new StaffFight(8, StaffMode.Wave1);
        f.ClearForTest(new Vector2d(7.2, 3.3), startCharge: 1);
        // Pillar sits at (4.8, 3.3)
        var e = f.AddEnemy(StaffEnemyKind.Charger, new Vector2d(6.2, 3.3), instant: true);

        f.Step(new StaffInput(Vector2d.Zero, new Vector2d(4.8, 3.3), Strike: true, Parry: false, Dash: false));
        var events = new List<StaffEvent>(f.Events);
        events.AddRange(Run(f, Idle, 0.5));

        Assert.Equal(1, f.WallSlams);
        Assert.Contains(events, ev => ev.Kind == StaffEventKind.WallSlam);
        Assert.False(e.Alive, "1 launch dmg + 2 wall-slam dmg = 3 HP kill on Charger");
    }

    [Fact]
    public void HurtRecordsClearCauseAndGrantsInvulnerability()
    {
        var f = new StaffFight(9, StaffMode.Wave1);
        f.ClearForTest(new Vector2d(9.0, 5.0), startCharge: 0);
        f.AddEnemy(StaffEnemyKind.Slinger, new Vector2d(16.0, 10.0), instant: true);
        f.Orbs.Add(new StaffOrb { OwnerId = 1, Position = new Vector2d(9.0, 5.5), Velocity = new Vector2d(0, -StaffFight.OrbSpeed) });

        Run(f, Idle, 0.15);

        Assert.Equal(StaffFight.MaxLives - 1, f.Lives);
        Assert.Contains("fire-orb", f.LastHurtCause, StringComparison.OrdinalIgnoreCase);
        Assert.True(f.HurtInvuln > 0.8);
    }

    [Fact]
    public void SimulationIsBitForBitDeterministic()
    {
        var a = new StaffFight(42, StaffMode.Wave1);
        var b = new StaffFight(42, StaffMode.Wave1);
        var botA = new StaffBot(StaffHabit.ParryDomino, 42);
        var botB = new StaffBot(StaffHabit.ParryDomino, 42);

        for (int i = 0; i < 900 && !a.Over; i++)
        {
            a.Step(botA.Act(a));
            b.Step(botB.Act(b));
        }

        Assert.Equal(a.Hunter, b.Hunter);
        Assert.Equal(a.Lives, b.Lives);
        Assert.Equal(a.Charge, b.Charge);
        Assert.Equal(a.Wave, b.Wave);
        Assert.Equal(a.ParriesLanded, b.ParriesLanded);
        Assert.Equal(a.FriendlyFireHits, b.FriendlyFireHits);
        Assert.Equal(a.TotalKills, b.TotalKills);
    }

    [Fact]
    public void ParryDominoBotClearsAllThreeWavesWithHighFriendlyFire()
    {
        int wins = 0, totalFF = 0, totalParries = 0;
        const int runs = 12;
        for (uint s = 1; s <= runs; s++)
        {
            var f = new StaffFight(s, StaffMode.Wave1);
            var bot = new StaffBot(StaffHabit.ParryDomino, s);
            while (!f.Over && f.Time < 90) f.Step(bot.Act(f));
            if (f.Won) wins++;
            totalFF += f.FriendlyFireHits;
            totalParries += f.ParriesLanded;
        }
        Assert.True(wins >= 8, $"Expected ParryDomino bot to clear 3-wave gauntlet reliably, won {wins}/{runs} (parries={totalParries}, ff={totalFF})");
        Assert.True(totalFF >= runs * 4, $"Expected lots of friendly fire, got {totalFF} across {runs} runs");
    }
}
