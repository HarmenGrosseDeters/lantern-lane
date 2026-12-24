using g3;

namespace LanternLane.Vigil.Core.Duel;

/// <summary>
/// The drowned one from the well, the first enemy of the game (docs/vigil/first-loop.md, part 1). It wades to the hunter and has two slow
/// blows with the bucket on its rope; the second comes only when it has lost half its health. It learns nothing, and light and shadow mean
/// nothing to it: whoever steps out of the marked area and strikes afterwards wins.
/// </summary>
public sealed partial class DuelSimulation
{
    /// <summary>It wades: slower than the hunter walks.</summary>
    public const double WadePace = 1.7;
    /// <summary>So near it swings, so near the bucket comes down.</summary>
    private const double SwingsFrom = 1.9, DropsFrom = 2.7;

    private void StepDrowned(DuelGhost g)
    {
        // no lamp is needed to find somebody in an open yard
        if (Level.HasLineOfSight(g.Position, Hunter, 0.05)) (g.Knows, g.KnowsAge) = (Hunter, 0);
        var to = Hunter - g.Position;
        double dist = to.Length;
        switch (g.Mood)
        {
            case GhostMood.Stunned:
                g.Velocity *= 0.85;
                if (g.Timer >= 0) (g.Mood, g.Cooldown, g.ThrownTo) = (GhostMood.Hunt, Math.Max(g.Cooldown, 0.6), null);
                return;

            case GhostMood.Windup:
                g.Velocity *= 0.80;
                // the direction is fixed early: a step aside is always enough
                if (g.Timer < g.Attack!.Windup - DrownedLock)
                {
                    g.AttackDir = to.Normalized;
                    Turn(g, Angle(to), 4);
                }
                if (g.Timer < g.Attack.Windup) return;
                (g.Mood, g.Timer, g.HasHit, g.BlowFrom, g.Heading, g.Velocity) = (GhostMood.Attack, 0, false, g.Position, Angle(g.AttackDir), Vector2d.Zero);
                Attacks++;
                Tell(DuelEventKind.GhostStrike, g.Position);
                if (g.Attack.Shape == AttackShape.BucketDrop) Tell(DuelEventKind.FloorStruck, g.Position + g.AttackDir * (g.Attack.Reach - 0.5), 0.5);
                return;

            case GhostMood.Attack:
                g.Velocity *= 0.90;
                TryHit(g);
                if (g.Mood == GhostMood.Attack && g.Timer >= g.Attack!.Active) EndAttack(g);
                return;

            case GhostMood.Recover:
                g.Velocity *= 0.82;
                if (g.Timer < (g.Attack?.Recovery ?? 1)) return;
                (g.Mood, g.Attack, g.Cooldown, g.Ready) = (GhostMood.Hunt, null, 0.7 + 0.4 * Roll() + (Lessons?.MoreRest ?? 0), false);
                return;
        }

        Turn(g, Angle(to), 2.6);
        if (g.Cooldown <= 0 && MayStrike(g))
        {
            var (lesson, decided) = Lessons?.Choose(g, dist) ?? (null, false);
            var blow = decided ? lesson
                : g.Hp < g.MaxHp / 2 && dist < DropsFrom && (dist > SwingsFrom || Roll() < 0.5) ? GhostAttack.BucketDrop
                : dist < SwingsFrom ? GhostAttack.BucketSwing : null;
            if (blow != null) { Begin(g, blow, to); return; }
        }
        if (dist > 1.35) Walk(g, g.Knows, WadePace); else g.Velocity *= 0.8;
    }

    private const double DrownedLock = 0.35;
}
