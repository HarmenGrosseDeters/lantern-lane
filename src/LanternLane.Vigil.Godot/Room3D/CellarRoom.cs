using Godot;
using g3;
using LanternLane.Vigil.Core;
using LanternLane.Vigil.Core.Duel;

namespace LanternLane.Vigil.Godot.Room3D;

/// <summary>
/// A room to try one thing (<see cref="HoleRoom"/>): cut any shape out of a thin wall, walk through the hole, carry the piece as a shield or lay it over
/// the shaft. godot res://Room3D/DuelRoom3D.tscn -- --wall, with --demo to watch the practice player.
/// </summary>
public sealed class CellarRoom : WalkedRoom
{
    public DuelKeys Labels { get; init; } = new();

    private HoleRoom rules = new();
    private HoleBot bot = new();
    private CutWallView? view;
    private bool done, shows;
    private string? word, said;

    public override DuelSimulation Enter(uint seed, bool again, DuelTeacher? lessons)
    {
        (rules, bot, done, word, said) = (new HoleRoom(), new HoleBot(), false, null, null);
        return rules.Enter(seed);
    }

    /// <summary>The room is there to be tried again and again.</summary>
    public override void Win() { }
    public override bool Done => done;

    public override QuietView Quiet() => new()
    {
        Focus = p => new Vector2d(HoleRoom.Width / 2 + (p.x - HoleRoom.Width / 2) * 0.55, p.y + 9),
        Allowed = p => p.x is > 0.45 and < HoleRoom.Width - 0.45 && p.y > -2.2,
        // the wall is in the way where it still stands
        Blocked = (a, b) =>
        {
            if ((a.y - HoleRoom.WallY) * (b.y - HoleRoom.WallY) >= 0) return false;
            var p = a + (b - a) * ((HoleRoom.WallY - a.y) / (b.y - a.y));
            return rules.Wall.Stands.Any(s => s.Contains(new Vector2d(p.x, p.z)));
        }
    };

    public override string? Through(DuelSimulation sim) => null;
    public override bool Wake(DuelSimulation sim) => rules.After(sim);
    public override string Stirs => "Hinter der Wand war jemand";
    public override string? Name(DuelGhost ghost) => "Der Heizer";
    /// <summary>Nobody knows of the stoker before the wall is open.</summary>
    public override bool Hides(DuelSimulation sim, DuelGhost ghost) => ghost.Asleep && rules.Wall.Version == 0;
    public override Func<Vector2d, double> Ground => p => view?.Underfoot(p) ?? 0;
    public override bool Bounced => false;
    public override global::Godot.Environment Air() => ChoirPlace.CryptSky();
    public override (ShaderMaterial, ShaderMaterial) Stone() => ChoirPlace.CryptStone();

    public override Node3D Build(RoomKit k)
    {
        var place = new ChoirPlace(k.Sim, k.Rock, k.Slabs, k.Wall, k.Shine, k.Glow, k.Deep, villa: true, cellar: rules);
        place.AddChild(view = new CutWallView(rules));
        view.Landed += at =>
        {
            Shake(0.12);
            Sound("rock", at);
            Sound("thump", at);
            Sound("stones", at);
        };
        return place;
    }

    public override DuelInput Keys(DuelSimulation sim, DuelInput input, bool grip, Vector3 from, Vector3 way, bool shown)
    {
        foreach (var (what, at) in rules.News) Tell(sim, what, at);
        Vector2d? onWall = null;
        float far = Math.Abs(way.Z) < 1e-4f ? -1 : ((float)-HoleRoom.WallY - from.Z) / way.Z;
        if (far > 0)
        {
            var p = from + way * far;
            onWall = new Vector2d(p.X, p.Y);
        }
        input = input with { SaltHeld = grip };
        shows = shown;
        if (shown) (input, onWall) = bot.Next(rules, sim);
        return rules.Before(sim, input, onWall);
    }

    private void Tell(DuelSimulation sim, string what, Vector2d at)
    {
        if (shows) GD.Print($"wall {sim.Time:0.0}: {what}");
        switch (what)
        {
            case "scratch": Sound("clank", at); word = "Zu klein. Die Linie muss ein Stück Wand umschließen"; break;
            case "fell": Sound("clank", at); Sound("rubble", at); word = null; said = null; break;
            case "lifted": Sound("stones", at); break;
            case "laid" or "bridge": Sound("stone", at); break;
            case "lost": Sound("stones", at); word = "Zu kurz. Sie ist in den Schacht gefallen"; break;
            case "borne": Sound("rock", at); view?.Bitten(at); Shake(0.10); break;
            case "shattered": Sound("rock", at); Sound("rubble", at); view?.Broke(at); Shake(0.14); word = "Die Platte ist zerbrochen"; break;
        }
    }

    /// <summary>One short line whenever something new can be done.</summary>
    public override string? Step(DuelSimulation sim)
    {
        view?.Step(sim, DuelSimulation.Dt);
        if (word is { } now) { word = null; return now; }
        string E = DuelMenu.Name(Labels[DuelAction.Salt]), blade = DuelMenu.Name(Labels[DuelAction.Blade]);
        bool fight = sim.Ghosts.Any(g => g is { Alive: true, Asleep: false });
        double before = HoleRoom.WallY - sim.Hunter.y;
        string? next = HoleRoom.Out(sim) ? "Du bist draußen. R: noch einmal"
            : rules.Carried != null ? HoleRoom.AtEdge(sim) ? $"{E}: über den Schacht legen" : $"Sie hält Schläge von vorn ab. {E}: hinlegen"
            : rules.Line.Count > 0 ? null
            : !fight && rules.InHandsReach(sim) is { Bridge: false } ? $"{E}: die Platte aufheben"
            : rules.Wall.Version == 0 && before is > 0 and < HoleRoom.DrawFrom ? $"{blade} halten und eine Form auf die Wand zeichnen"
            : rules.Bridge == null && sim.Hunter.y > HoleRoom.GapSouth - 0.7 && sim.Hunter.y < HoleRoom.GapNorth ? "Zu breit für einen Sprung" : null;
        done |= HoleRoom.Out(sim);
        if (next == null || next == said) return null;
        return said = next;
    }

    public override void Draw(DuelSimulation sim, Camera3D cam, double delta) => view?.Draw(sim);
}
