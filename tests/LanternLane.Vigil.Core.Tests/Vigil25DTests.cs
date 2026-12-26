using g3;
using LanternLane.Vigil.Core.Vigil25D;
using Xunit;

namespace LanternLane.Vigil.Core.Tests;

public class Vigil25DTests
{
    private static readonly Input25D Idle = default;

    private static List<Event25D> Run(Vigil25DSim s, Input25D input, double seconds)
    {
        var evs = new List<Event25D>();
        int n = (int)Math.Round(seconds / Vigil25DSim.Dt);
        for (int i = 0; i < n; i++) { s.Step(input); evs.AddRange(s.Events); }
        return evs;
    }

    [Fact]
    public void TrickWeaponTransformsAndStrikesMidCombo()
    {
        var s = new Vigil25DSim(1);
        s.ClearForTest(new Vector2d(10.0, 0.0), charge: 0, form: TrickForm.SabreLantern);
        var e = s.AddEnemy(Enemy25DKind.HallGuard, Vigil25DZone.StreetApproach, new Vector2d(11.6, 0.0));

        s.Step(new Input25D(0, false, false, Strike: true, Parry: false, Transform: false));
        Assert.Equal(4, e.Hp);

        // Press Transform during hitstop -> buffered cleanly and executes as soon as hitstop ends!
        s.Step(new Input25D(0, false, false, Strike: false, Parry: false, Transform: true));
        Run(s, Idle, 0.06);
        Assert.Equal(TrickForm.ClockworkStaff, s.Form);
        Assert.Equal(2, e.Hp); // Transform Slash deals heavy 2 dmg!
    }

    [Fact]
    public void LanternFlashParryReclaimsEmberRallyAndGrantsCharge()
    {
        var s = new Vigil25DSim(2);
        s.ClearForTest(new Vector2d(35.0, 0.0), charge: 0);
        var g = s.AddEnemy(Enemy25DKind.HallGuard, Vigil25DZone.EntranceHall, new Vector2d(36.8, 0.0));
        g.State = Enemy25DState.Attack;
        g.Facing = -1;

        // Take a hit first -> opens Ember Rally window
        s.Step(Idle);
        Assert.Equal(Vigil25DSim.MaxLives - 1, s.Lives);
        Assert.True(s.RallyLeft > 3.0);

        // Press Parry during hurt hitstop as fire-orb approaches -> buffered & fires cleanly!
        s.Orbs.Add(new Orb25D { OwnerId = 99, Position = new Vector2d(36.4, 1.0), Velocity = new Vector2d(-8.6, 0) });
        s.Step(new Input25D(0, false, false, Strike: false, Parry: true, Transform: false));
        Run(s, Idle, 0.10);

        Assert.Equal(Vigil25DSim.MaxLives, s.Lives);
        Assert.Equal(1, s.Charge);
        Assert.Equal(1, s.ParriesLanded);
        Assert.Equal(1, s.RallyHeals);
    }

    [Fact]
    public void ChargedStaffLaunchTriggersDominoFriendlyFireCrash()
    {
        var s = new Vigil25DSim(3);
        s.ClearForTest(new Vector2d(32.0, 0.0), charge: 1, form: TrickForm.ClockworkStaff);
        var a = s.AddEnemy(Enemy25DKind.WellDrowned, Vigil25DZone.EntranceHall, new Vector2d(34.0, 0.0));
        var b = s.AddEnemy(Enemy25DKind.CenserServer, Vigil25DZone.EntranceHall, new Vector2d(37.5, 0.0));

        s.Step(new Input25D(0, false, false, Strike: true, Parry: false, Transform: false));
        Assert.Equal(0, s.Charge);
        Assert.Equal(Enemy25DState.Launched, a.State);

        var evs = Run(s, Idle, 0.7);
        Assert.Contains(evs, ev => ev.Kind == Event25DKind.DominoCrash);
        Assert.False(a.Alive);
        Assert.False(b.Alive);
        Assert.True(s.FriendlyFireHits >= 2);
    }

    [Fact]
    public void ContinuousThreeZoneTraversalUpdatesZonesCleanly()
    {
        var s = new Vigil25DSim(4);
        Assert.Equal(Vigil25DZone.StreetApproach, s.CurrentZone);
        s.TeleportToZone(Vigil25DZone.EntranceHall);
        Assert.Equal(Vigil25DZone.EntranceHall, s.CurrentZone);
        s.TeleportToZone(Vigil25DZone.Conservatory);
        Assert.Equal(Vigil25DZone.Conservatory, s.CurrentZone);
    }

    [Fact]
    public void WhiffingChargedStaffPreservesCharge()
    {
        var s = new Vigil25DSim(5);
        s.ClearForTest(new Vector2d(10.0, 0.0), charge: 2, form: TrickForm.ClockworkStaff);
        s.Step(new Input25D(0, false, false, Strike: true, Parry: false, Transform: false));
        Assert.Equal(2, s.Charge);
    }

    [Fact]
    public void SimulationIsBitDeterministicForSameSeedAndInputs()
    {
        var a = new Vigil25DSim(42);
        var b = new Vigil25DSim(42);
        for (int i = 0; i < 240; i++)
        {
            var inp = new Input25D(
                MoveX: i < 120 ? 1.0 : -0.5,
                Jump: i == 25 || i == 150,
                Dash: i == 50,
                Strike: i == 75 || i == 180,
                Parry: i == 100,
                Transform: i == 80);
            a.Step(inp);
            b.Step(inp);
        }
        Assert.Equal(a.Hunter, b.Hunter);
        Assert.Equal(a.Lives, b.Lives);
        Assert.Equal(a.Charge, b.Charge);
        Assert.Equal(a.Form, b.Form);
        Assert.Equal(a.Enemies.Count, b.Enemies.Count);
        for (int i = 0; i < a.Enemies.Count; i++)
            Assert.Equal((a.Enemies[i].Position, a.Enemies[i].Hp, a.Enemies[i].State), (b.Enemies[i].Position, b.Enemies[i].Hp, b.Enemies[i].State));
    }

    [Fact]
    public void HunterCanJumpOntoEveryUpperBalcony()
    {
        var s = new Vigil25DSim(7);
        foreach (var p in s.Platforms.Where(pl => pl.OneWay))
        {
            double cx = (p.X0 + p.X1) * 0.5;
            double floorY = cx >= 62.2 ? 0.8 : 0.0;
            s.ClearForTest(new Vector2d(cx, floorY));
            s.Step(new Input25D(0, Jump: true, false, false, false, false));
            Run(s, Idle, 1.1);
            Assert.True(s.Grounded, $"Hunter failed to land on balcony at x={cx:F1}, topY={p.TopY:F2}");
            Assert.InRange(s.Hunter.y, p.TopY - 0.05, p.TopY + 0.05);
        }
    }
}
