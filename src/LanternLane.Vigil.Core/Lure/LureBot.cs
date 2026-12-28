namespace LanternLane.Vigil.Core.Lure;

public enum LureHabit
{
    // the cellar
    Bell, BellSlow, StepAndStab, OnlyStrike, OnlyRope, OnlyDark, LanternAnywhere,
    // the dining room
    Screen, LureAway, JustLight
}

/// <summary>A practice player. It measures whether the game is fair, never whether it is fun.</summary>
public sealed class LureBot(LureHabit habit, uint seed)
{
    private readonly Random dice = new((int)seed + 77);
    private double wait, ringAt = -1, aimFor = double.NaN;
    private KeeperState last;
    private bool sleepy;
    private int phase;

    private bool Slow => habit == LureHabit.BellSlow;

    public LureInput Next(LureGame g)
    {
        if (g.State != last)
        {
            last = g.State;
            // how long until the player has understood what he does now
            wait = Slow ? 0.38 + dice.NextDouble() * 0.35 : 0.20 + dice.NextDouble() * 0.12;
            sleepy = dice.NextDouble() < (Slow ? 0.22 : 0.05);
        }
        wait -= LureGame.Dt;
        return habit switch
        {
            LureHabit.Bell or LureHabit.BellSlow => ByBell(g),
            LureHabit.StepAndStab => Around(g),
            LureHabit.OnlyStrike => new LureInput(Way(g, g.Keeper, 1.3), Strike: Math.Abs(g.Keeper - g.Hunter) < 1.7),
            LureHabit.OnlyRope => g.Open ? new LureInput(0, Shutter: true) : new LureInput(Way(g, LureGame.RopeX, 0.2), Use: g.Use == LureUse.Ring),
            LureHabit.OnlyDark => g.Open ? new LureInput(0, Shutter: true) : new LureInput(Way(g, g.Keeper - 1.2 * g.KeeperSide, 0.2), Strike: Math.Abs(g.Keeper - g.Hunter) < 1.5),
            LureHabit.LanternAnywhere => Anywhere(g),
            LureHabit.Screen => ByScreen(g),
            LureHabit.LureAway => Away(g),
            _ => Just(g)
        };
    }

    private static double Way(LureGame g, double to, double near) => Math.Abs(to - g.Hunter) < near ? 0 : Math.Sign(to - g.Hunter);

    /// <summary>Gets out of the way of whatever is coming, or null when nothing is.</summary>
    private LureInput? Flee(LureGame g)
    {
        if (sleepy || wait > 0) return null;
        double d = g.Hunter - g.Keeper;
        int away = d >= 0 ? 1 : -1;
        if (g.State is KeeperState.Coil or KeeperState.Whirl && Math.Abs(d) < LureGame.WhirlReach + 0.4)
        {
            // with the wall behind, past him
            if (Math.Abs(d) < 1.8 && g.Hunter + away * 1.4 is < 0.6 or > LureGame.Width - 0.7) away = -away;
            return new LureInput(away, Step: true);
        }
        if (g.State == KeeperState.Aim && d * g.KeeperSide is > 0 and < LureGame.ThrustReach + 0.2)
            return new LureInput(-away, Step: g.StateTime > LureGame.AimTime - 0.3);
        return null;
    }

    private LureInput ByBell(LureGame g)
    {
        if (Flee(g) is { } f) return f;
        if (g.State == KeeperState.Kneel)
        {
            if (wait > 0) return new LureInput(0);
            double back = g.Keeper - g.KeeperSide * 1.1;
            bool behind = (g.Hunter - g.Keeper) * g.KeeperSide < -0.3;
            if (!behind || Math.Abs(g.Hunter - g.Keeper) > 1.5) return new LureInput(Way(g, back, 0.12));
            return new LureInput(0, Strike: true);
        }
        if (g.State is KeeperState.Retreat && g.Carried) return new LureInput(Way(g, LureGame.BellX, 0.3), Shutter: g.Open);
        if (g.Carried)
        {
            // dark until it stands under the bell
            if (!g.Flame) return new LureInput(Way(g, LureGame.RopeX, 0.3));
            if (Math.Abs(g.Keeper - LureGame.BellX) < 3 && g.State != KeeperState.Look && !g.Open) return new LureInput(Way(g, LureGame.RopeX, 0.3));
            if (double.IsNaN(aimFor)) aimFor = LureGame.BellX + (dice.NextDouble() - 0.5) * (Slow ? 1.4 : 0.6);
            if (Math.Abs(aimFor - g.Hunter) > 0.15) return new LureInput(Way(g, aimFor, 0.15), Shutter: g.Open);
            if (!g.Open) return new LureInput(0, Shutter: true);
            aimFor = double.NaN;
            return new LureInput(0, Use: g.Use == LureUse.PutDown);
        }
        if (!g.Flame || Math.Abs(g.LanternX - LureGame.BellX) > 1.5)
        {
            // it has to be fetched, but not from under his pole
            if (g.State is KeeperState.Snuff) return new LureInput(0);
            return new LureInput(Way(g, g.LanternX, 0.4), Use: g.Use == LureUse.PickUp);
        }
        if (Math.Abs(g.Hunter - LureGame.RopeX) > 0.4) return new LureInput(Way(g, LureGame.RopeX, 0.3));
        if (Math.Abs(g.Keeper - LureGame.BellX) < LureGame.BellReach - 0.15 && g.Seen is not null)
        {
            if (ringAt < 0) ringAt = Slow ? 0.35 + dice.NextDouble() * 1.4 : 0.15 + dice.NextDouble() * 0.5;
            ringAt -= LureGame.Dt;
            if (ringAt <= 0) { ringAt = -1; return new LureInput(0, Use: true); }
        }
        return new LureInput(0);
    }

    private LureInput Around(LureGame g)
    {
        if (Flee(g) is { } f) return f;
        if (!g.Carried) return new LureInput(Way(g, g.LanternX, 0.4), Use: g.Use == LureUse.PickUp);
        if (g.State == KeeperState.Recover && wait <= 0)
        {
            bool behind = (g.Hunter - g.Keeper) * g.KeeperSide < -0.2;
            return new LureInput(behind ? Way(g, g.Keeper, 1.2) : -g.KeeperSide, Strike: behind && Math.Abs(g.Hunter - g.Keeper) < 1.5);
        }
        if (!g.Open) return new LureInput(0, Shutter: true);
        return new LureInput(g.State is KeeperState.Coil or KeeperState.Whirl or KeeperState.Recover or KeeperState.Aim ? 0 : Way(g, g.Keeper, 3));
    }

    /// <summary>Puts the lantern down somewhere, waits beside it and strikes his back while he puts it out.</summary>
    private LureInput Anywhere(LureGame g)
    {
        if (Flee(g) is { } f) return f;
        if (g.Carried) return !g.Flame ? new LureInput(0) : !g.Open ? new LureInput(0, Shutter: true) : new LureInput(0, Use: g.Use == LureUse.PutDown);
        if (!g.Flame) return new LureInput(Way(g, g.LanternX, 0.4), Use: g.Use == LureUse.PickUp);
        if (g.State == KeeperState.Snuff && wait <= 0)
        {
            bool behind = (g.Hunter - g.Keeper) * g.KeeperSide < -0.3;
            return new LureInput(behind ? 0 : -g.KeeperSide, Strike: behind);
        }
        return new LureInput(Math.Abs(g.Hunter - g.LanternX) < 2.2 ? Math.Sign(g.LanternX - g.Keeper) : 0);
    }

    private LureInput ByScreen(LureGame g)
    {
        if (Flee(g) is { } f) return f;
        if (Relight(g) is { } r) return r;
        var wheels = g.Screens.First(s => s.OnWheels);
        var door = g.Lamps.First(l => l.Door);
        if (g.Open) return new LureInput(0, Shutter: true);
        double place = door.At.x - 0.75;
        if (Math.Abs(wheels.X - place) > 0.15)
        {
            if (g.Held is null) return new LureInput(Way(g, wheels.X, 0.4), Use: g.Use == LureUse.HoldScreen);
            return new LureInput(Math.Sign(place - wheels.X));
        }
        if (g.Held is not null) return new LureInput(0, Use: true);
        if (g.DoorOpen) return new LureInput(1);
        // not while he stands on the wrong side of it
        if (!door.Lit && g.Keeper < place - 0.4) return new LureInput(Way(g, door.At.x + 0.3, 0.1), Use: g.Use == LureUse.LightLamp);
        return new LureInput(door.Lit ? 0 : Way(g, door.At.x + 0.3, 0.1));
    }

    private LureInput Away(LureGame g)
    {
        if (Flee(g) is { } f) return f;
        if (Relight(g) is { } r) return r;
        var door = g.Lamps.First(l => l.Door);
        if (g.DoorOpen) return new LureInput(1, Shutter: g.Open);
        if (phase == 0)
        {
            // the light goes ahead of him to the left, until the screens stand in the way
            if (g.Keeper < 6.6) { phase = 1; return new LureInput(1, Shutter: g.Open); }
            if (g.Hunter > g.Keeper - 1) return new LureInput(-1, Shutter: g.Open);
            if (g.Hunter < 5.3) return new LureInput(1, Shutter: !g.Open);
            return new LureInput(g.Keeper - g.Hunter < 3.2 && g.Hunter > 5.5 ? -1 : 0, Shutter: !g.Open);
        }
        // and then past him in the dark, to the door; every lamp lit on the way holds him up
        if (g.Open) return new LureInput(1, Shutter: true);
        if (!door.Lit && g.DoorDial > 0) phase = 0;
        if (g.Use == LureUse.LightLamp) return new LureInput(0, Use: true);
        return new LureInput(Way(g, door.At.x + 0.2, 0.2));
    }

    private LureInput Just(LureGame g)
    {
        if (Relight(g) is { } r) return r;
        var door = g.Lamps.First(l => l.Door);
        if (g.DoorOpen) return new LureInput(1);
        return new LureInput(Way(g, door.At.x + 0.3, 0.2), Shutter: g.Open, Use: g.Use == LureUse.LightLamp);
    }

    /// <summary>Back to the hidden lamp when the flame is gone.</summary>
    private static LureInput? Relight(LureGame g)
    {
        if (!g.Carried) return new LureInput(Way(g, g.LanternX, 0.4), Use: g.Use == LureUse.PickUp);
        if (g.Flame) return null;
        return new LureInput(Way(g, g.Lamps[0].At.x, 0.3), Use: g.Use == LureUse.TakeFire);
    }
}
