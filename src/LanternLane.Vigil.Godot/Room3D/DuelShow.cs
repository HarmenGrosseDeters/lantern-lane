using g3;
using LanternLane.Vigil.Core.Duel;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>Short scenes for films: one idea each, played by the real rules from a set starting position.</summary>
public static class DuelShow
{
    public static void Place(string show, DuelSimulation s)
    {
        var w = s.Ghosts[0];
        w.Cooldown = 2.5;
        switch (show)
        {
            case "cut": s.Hunter = new(3.3, 4.6); w.Position = new(7.6, 3.6); w.Heading = Math.PI; break;
            case "shadow": s.Hunter = new(9.4, 6.2); w.Position = new(3.4, 6.9); w.Heading = 0; w.Cooldown = 0.5; break;
            case "glare": s.Hunter = new(9, 4.6); w.Position = new(9, 7.6); w.Cooldown = 1.2; break;
            case "throw": Lift(s, w, new(5.9, 6.4), new(11.6, 6.6)); break;
            case "throw-wall": Lift(s, w, new(6.8, 6.4), new(14.5, 6.3)); break;
            case "throw-glare": Lift(s, w, new(6.9, 6.3), new(11.2, 6.7)); break;
            case "stairs": s.Hunter = new(20.2, 5.2); w.Position = new(20.0, 9.6); break;
            case "stairs-choir": s.Hunter = new(14.6, 4.6); w.Position = new(19.6, 8.4); break;
            case "stairs-foot": s.Hunter = new(19.8, 3.8); w.Position = new(12.6, 4.4); break;
            case "stairs-top": s.Hunter = new(20.0, 9.0); w.Position = new(20.3, 6.2); w.Heading = Math.PI / 2; break;
            case "salt": s.Hunter = new(7.6, 4.6); w.Position = new(9.0, 6.6); break;
        }
    }

    public static DuelBots.Bot Bot(string show) => show switch
    {
        "cut" => Cut,
        "shadow" => Shadow,
        "glare" => Glare,
        "stairs-fight" => DuelBots.UpThere(DuelBots.Adapting),
        "stairs" or "stairs-choir" or "stairs-foot" or "stairs-top" => (sim, _, _) => new(Vector2d.Zero, sim.Ghosts[0].Position),
        "throw" or "throw-wall" or "throw-glare" => (sim, r, m) => Throw(show, sim),
        "wave" => Wave,
        _ => DuelBots.Salter
    };

    /// <summary>In the crypt (--crypt --show=wave): the first wave throws the hunter, the next are dodged or break at a pillar, and a slab they left up trips her.</summary>
    private static DuelInput Wave(DuelSimulation s, Random r, Dictionary<string, double> m)
    {
        var bell = s.Ghosts[0];
        if (s.State == HunterState.Hurt) m["hit"] = 1;
        if (!m.ContainsKey("hit")) return new(s.Hunter.Distance(bell.Position) > 3.4 ? (bell.Position - s.Hunter).Normalized : Vector2d.Zero, bell.Position);
        return BellRingerBots.OnlyOverSlabs(s, r, m);
    }

    /// <summary>Lifts the lantern too early, then at the right moment, then once too often; with three charges it answers with the flash.</summary>
    private static DuelInput Glare(DuelSimulation s, Random r, Dictionary<string, double> m)
    {
        var w = s.Ghosts[0];
        var d = w.Position - s.Hunter;
        var near = d.Length > 1.75 ? d.Normalized : Vector2d.Zero;
        if (m.TryGetValue("blink", out double b) && b > 0) { m["blink"] = b - 1; return new(Vector2d.Zero, w.Position, ShutterHeld: true); }
        if (w.Mood == GhostMood.Windup)
        {
            double left = w.Attack!.Windup - w.Timer;
            int n = s.Attacks;
            if (s.Charge >= DuelSimulation.FullCharge && left < 0.25) m["blink"] = 5;
            bool early = n == 0, dodge = !early && w.Expects == Habit.Glare && n > 3;
            if (left > (early ? 0.45 : 0.12) || s.State != HunterState.Free) return new(Vector2d.Zero, w.Position);
            return dodge ? new(new Vector2d(-d.y, d.x).Normalized, w.Position, Dodge: true) : new(Vector2d.Zero, w.Position, Glare: true);
        }
        bool open = w.Bare(s.Hunter) >= 0.5 && w.Mood == GhostMood.Stunned && d.Length < 1.9;
        return new(near, w.Position, Strike: open);
    }

    /// <summary>He stands over a block of a fallen pillar, and the hunter is out of his reach.</summary>
    private static void Lift(DuelSimulation s, DuelGhost w, Vector2d at, Vector2d hunter)
    {
        (s.Hunter, w.Position, w.Cooldown, w.FetchUntil) = (hunter, at, 1.2, 9);
        var way = (hunter - at).Normalized;
        w.Heading = Math.Atan2(way.y, way.x);
        s.Stones.Add(new LooseStone { Id = 900, At = at + way * 0.5, From = at + way * 0.5, Fell = 0 });
    }

    /// <summary>The three answers to a block over his head: out of its shadow, behind a pillar, or light in his eyes.</summary>
    private static DuelInput Throw(string show, DuelSimulation s)
    {
        var w = s.Ghosts[0];
        var d = w.Position - s.Hunter;
        var to = Vector2d.Zero;
        if (show == "throw-wall" && (w.Carries || s.Hunter.y < 6)) to = new Vector2d(14.6, 3.5) - s.Hunter;
        bool dodge = show == "throw" && s.Flying.Count > 0 && s.State == HunterState.Free;
        if (dodge) to = new Vector2d(d.y, -d.x);
        bool glare = show == "throw-glare" && w.Carries && w.Timer > 0.75 && d.Length < DuelSimulation.GlareReach;
        return new(to.Length > 0.15 ? to.Normalized * Math.Min(1, to.Length * 2) : Vector2d.Zero, w.Position, Dodge: dodge, Glare: glare);
    }

    /// <summary>Waits until the verger comes round the pillar, then cuts a slab off it that falls on them.</summary>
    private static DuelInput Cut(DuelSimulation s, Random r, Dictionary<string, double> m)
    {
        var pillar = new Vector2d(5.4, 4.1);
        var w = s.Ghosts[0];
        m.TryGetValue("phase", out double phase);
        var stand = new Vector2d(4.15, 4.1);
        if (phase == 0)
        {
            var to = stand - s.Hunter;
            if (s.Time > 0.9 && (w.Position - pillar).Length < 1.9) { m["phase"] = 1; m["at"] = s.Time; }
            return new(to.Length > 0.1 ? to.Normalized * Math.Min(1, to.Length * 2) : Vector2d.Zero, pillar);
        }
        double t = s.Time - m["at"];
        if (phase == 1)
        {
            // the stroke crosses the pillar so that the side towards the verger comes off
            var d = (w.Position - pillar).Normalized;
            if (!m.ContainsKey("dx")) (m["dx"], m["dy"]) = (d.x, d.y);
            d = new(m["dx"], m["dy"]);
            Vector2d mid = pillar + d * 0.12, a = mid + d.Perp * 1.05, b = mid - d.Perp * 1.05;
            if (t < 0.45) return new(Vector2d.Zero, a + (b - a) * Math.Clamp(t / 0.34, 0, 1), CutHeld: true);
            m["phase"] = 2;
            return new(Vector2d.Zero, b);
        }
        return t < 1.2 ? new(Vector2d.Zero, w.Position) : DuelBots.Adapting(s, r, m);
    }

    /// <summary>Steps behind a pillar, so that its shadow falls over the verger and holds them, and waits what they do about it.</summary>
    private static DuelInput Shadow(DuelSimulation s, Random r, Dictionary<string, double> m)
    {
        var w = s.Ghosts[0];
        var pillar = s.Level.Obstacles.First(o => o.Id == 3);
        if (!pillar.Active) return DuelBots.Adapting(s, r, m);
        if (s.Time < 0.8) return new(Vector2d.Zero, w.Position);
        // the point on the far side of the pillar, as seen from the verger
        var stand = pillar.Center + (pillar.Center - w.Position).Normalized * 2.0;
        var to = stand - s.Hunter;
        return new(to.Length > 0.08 ? to.Normalized * Math.Min(1, to.Length * 2) : Vector2d.Zero, w.Position);
    }
}
