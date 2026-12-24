using g3;

namespace LanternLane.Vigil.Core.Duel;

/// <summary>
/// The moth, a small ghost that wants the flame and not the hunter. It flutters round the light and then dives straight into the lantern, which
/// burns low afterwards. Its one weakness: when the light goes out before it arrives, it no longer knows where to go and drops to the floor.
/// </summary>
public sealed partial class DuelSimulation
{
    public const double MothPace = 3.1, MothRing = 2.5, MothShy = 2.15, MothFlees = 5.2;
    /// <summary>So long it lies on the floor when the light has gone out before it.</summary>
    public const double MothDown = 2.2;
    private const double MothLock = 0.22;

    private bool fooled;

    /// <summary>On the wing it slips past every blade. It can be struck after a dive, and best when it lies on the floor.</summary>
    public static bool Flutters(DuelGhost g) => g is { Kind: GhostKind.Moth, Mood: GhostMood.Hunt or GhostMood.Windup };

    private void StepMoth(DuelGhost g)
    {
        var to = Light.Eye - g.Position;
        double dist = to.Length;
        bool lit = Light.IsLit(g.Position);
        switch (g.Mood)
        {
            case GhostMood.Stunned:
                g.Velocity *= 0.80;
                if (g.Timer >= 0) (g.Mood, g.Cooldown, g.ThrownTo) = (GhostMood.Hunt, Math.Max(g.Cooldown, 1.0), null);
                return;

            case GhostMood.Windup:
                if (ShutterClosed) { Drop(g); return; }
                g.Velocity *= 0.80;
                if (g.Timer < g.Attack!.Windup - MothLock)
                {
                    g.AttackDir = to.Normalized;
                    Turn(g, Angle(to), 12);
                }
                if (g.Timer < g.Attack.Windup) return;
                (g.Mood, g.Timer, g.HasHit, g.BlowFrom) = (GhostMood.Attack, 0, false, g.Position);
                g.Velocity = g.AttackDir * MothDive;
                Attacks++;
                Tell(DuelEventKind.Leap, g.Position);
                return;

            case GhostMood.Attack:
                if (ShutterClosed && !g.HasHit) { Drop(g); return; }
                // it follows the light: whoever steps aside with the lantern burning takes the mark along
                if (!g.HasHit && to.Dot(g.AttackDir) > 0)
                {
                    double aside = Math.IEEERemainder(Angle(to) - Angle(g.AttackDir), Math.PI * 2);
                    g.AttackDir = Rotate(g.AttackDir, Math.Clamp(aside, -MothSteers * Dt, MothSteers * Dt));
                    g.Velocity = g.AttackDir * MothDive;
                    Turn(g, Angle(g.AttackDir), 20);
                }
                bool before = g.HasHit;
                TryHit(g);
                if (g.HasHit && !before && State == HunterState.Hurt)
                {
                    // it has got what it wanted
                    Low = LowTime;
                    LoseCharge();
                }
                if (g.Timer >= g.Attack!.Active) EndAttack(g);
                return;

            case GhostMood.Recover:
                g.Velocity *= 0.88;
                if (g.Timer >= (g.Attack?.Recovery ?? 1)) (g.Mood, g.Attack, g.Cooldown) = (GhostMood.Hunt, null, 1.0 + 0.8 * Roll() + (Lessons?.MoreRest ?? 0));
                return;
        }

        if (!Light.Open)
        {
            // it circles where it last saw the flame
            var round = g.Knows + new Vector2d(Math.Cos(Time * 2 + g.Id), Math.Sin(Time * 2 + g.Id)) * 1.2;
            Walk(g, Level.ResolveCircleCollision(round, g.Radius), MothPace * 0.6);
            Turn(g, Angle(g.Velocity), 6);
            return;
        }
        bool sees = Level.HasLineOfSight(g.Position, Hunter, 0.05);
        if (!lit || !sees || dist > MothRing + 1.2)
        {
            // it sees the glow from everywhere and comes round the stone
            Walk(g, Hunter, MothPace);
            Turn(g, Angle(g.Velocity), 6);
            return;
        }
        g.Knows = Light.Eye;
        // round the light, now nearer and now farther
        double turn = (g.Id % 2 == 0 ? 0.55 : -0.55) * (1 + 0.5 * Math.Sin(Time * 1.3 + g.Id));
        var goal = Light.Eye - Rotate(to.Normalized, turn) * (MothRing + 0.35 * Math.Sin(Time * 3.1 + g.Id));
        // it keeps out of the blade's reach: whoever only runs after it with the sword does not get it
        var off = g.Position - Hunter;
        bool shy = off.Length < MothShy;
        if (shy) goal = g.Position + off.Normalized * 1.5;
        Walk(g, Level.ResolveCircleCollision(goal, g.Radius), shy ? MothFlees : MothPace);
        Turn(g, Angle(to), 8);
        if (g.Cooldown <= 0 && dist < MothRing + 0.6 && MayStrike(g)) Begin(g, GhostAttack.Dive, to);
    }

    /// <summary>Its speed in the dive, and how fast it can turn there, in radians a second.</summary>
    private const double MothDive = 8, MothSteers = 12;

    /// <summary>The light has gone out before it: it falls down and lies there, dazed.</summary>
    private void Drop(DuelGhost g)
    {
        Stun(g, MothDown);
        sinceAttack = 0;
        lastAttacker = g.Id;
        fooled = true;
        Tell(DuelEventKind.MothFell, g.Position);
    }
}
