using g3;
using LanternLane.Vigil.Core.Geometry;

namespace LanternLane.Vigil.Core.Duel;

/// <summary>
/// The blind bell-ringer in the low crypt:
/// - Hunts solely by sound (steps &gt; 2.6 m/s within 5.5 m, strikes within 7 m, cuts within 8 m, falling stone within 9 m).
/// - Ignores light, shadow, and lantern glare/flash/startle completely (solid in dark and light).
/// - Her sound rings (Toll and DoubleToll) stop at pillars and walls via <see cref="Visibility2d"/> from her position,
///   creating real sound shadows.
/// - No parry on sound rings (parry is being replaced by lantern glare, which does nothing to a blind ghost).
/// - A salt ring closed around the hunter absorbs one sound ring and breaks.
/// - Stunning her comes from luring her with noise (or flanking) and landing a drawn cut from behind, opening her for 2x damage.
/// </summary>
public sealed partial class DuelSimulation
{
    public const double BellRingerSpeed = 2.2;
    public const double DoubleTollGap = 0.36;
    public const double BackstabStunTime = 1.35;

    public IReadOnlyList<SoundRing> SoundRings => soundRings;

    private readonly List<SoundRing> soundRings = new();
    private readonly Dictionary<int, BellRingerState> bellStates = new();

    private sealed class BellRingerState
    {
        public bool SecondRingSent;
        public bool HeardLure;
        public double LureAge = 99;
        public double ListenTimer;
        public Habit PendingHabit = Habit.None;
        public int BackCutsInARow;
        public int OtherHitsSinceBackCut;
        public bool LearnedBackCutNotified;
        public double SuspiciousTurnTimer;
        public double SteadyUntil;
    }

    /// <summary>True once the Bell-Ringer has taken two cuts from behind in a row and is expecting the third.</summary>
    public bool BellRingerExpectsBackCut(DuelGhost g) => g.Kind == GhostKind.BellRinger && BellState(g).BackCutsInARow >= 2;

    /// <summary>
    /// Built-in copy of room "crypt" from docs/vigil/rooms.json (22 x 14 m, 8 thin octagonal brittle pillars, central solid tomb wall)
    /// so exported Godot builds can launch the Low Crypt without needing the docs folder alongside the executable.
    /// </summary>
    public static DuelRoom LowCryptRoom()
    {
        var outer = new Polygon2d(new[]
        {
            new Vector2d(1, 0), new(21, 0), new(22, 1), new(22, 13), new(21, 14), new(1, 14), new(0, 13), new(0, 1)
        });
        var centers = new[]
        {
            new Vector2d(4.0, 3.6), new(4.0, 10.4),
            new Vector2d(8.7, 3.6), new(8.7, 10.4),
            new Vector2d(13.3, 3.6), new(13.3, 10.4),
            new Vector2d(18.0, 3.6), new(18.0, 10.4)
        };
        var stones = new List<LevelObstacle>();
        int id = 1;
        foreach (var c in centers)
        {
            var pts = new Vector2d[8];
            for (int k = 0; k < 8; k++)
            {
                double a = Math.PI / 8 + k * Math.PI / 4;
                pts[k] = new Vector2d(Math.Round(c.x + Math.Cos(a) * 0.55, 3), Math.Round(c.y + Math.Sin(a) * 0.55, 3));
            }
            stones.Add(VigilLevelGeometry.CreateObstacle(id++, "Pfeiler", ObstacleKind.BrittlePillar, pts, 1.7));
        }
        stones.Add(VigilLevelGeometry.CreateObstacle(id, "Mauer", ObstacleKind.SolidWall, new[]
        {
            new Vector2d(9.4, 6.2), new(12.6, 6.2), new(12.6, 7.8), new(9.4, 7.8)
        }, 1.7));
        return new DuelRoom(outer, stones, new Vector2d(2, 7), new Vector2d(20, 7));
    }

    /// <summary>Creates a low-crypt fight with the bell-ringer (alone by default for the 60-fight table, or with a lurker joining at 40% HP lost).</summary>
    public static DuelSimulation LowCrypt(DuelRoom? crypt = null, uint seed = 1, bool withLurker = false)
    {
        crypt ??= LowCryptRoom();
        var bell = DuelGhost.BellRinger(crypt.Warden, crypt.Hunter, id: 1);
        var sim = new DuelSimulation(crypt, seed, new[] { bell });
        if (withLurker) sim.lurkerCame = false;
        return sim;
    }

    /// <summary>True when <paramref name="point"/> stands inside the sound shadow of a pillar or wall relative to <paramref name="origin"/>.</summary>
    public bool InSoundShadow(Vector2d origin, Vector2d point)
    {
        var vis = ComputeSoundField(origin);
        return vis != null && !vis.Contains(point);
    }

    private BellRingerState BellState(DuelGhost g)
    {
        if (!bellStates.TryGetValue(g.Id, out var st))
        {
            st = new BellRingerState();
            bellStates[g.Id] = st;
        }
        return st;
    }

    private void OnBellRingerHeard(DuelGhost g, Vector2d at)
    {
        var st = BellState(g);
        bool decoy = (at - Hunter).Length > 1.35;
        st.HeardLure = decoy;
        st.LureAge = 0;
        st.ListenTimer = 0;

        // After two cuts from behind in a row, hearing a noise makes her turn sharply and stay alert for a rear ambush
        if (st.BackCutsInARow >= 2 && g.Mood != GhostMood.Stunned)
        {
            st.SuspiciousTurnTimer = 1.1;
            g.Expects = Habit.BackCut;
            if (!st.LearnedBackCutNotified)
            {
                st.LearnedBackCutNotified = true;
                Tell(DuelEventKind.LearnedHabit, g.Position, (int)Habit.BackCut);
            }
        }
    }

    private bool inBellCut;

    /// <summary>
    /// Frontal bell guard absorbs part of direct face-to-face blows while she is alert and facing the hunter,
    /// rewarding flanking, sound-shadow baiting, and back-cut stuns (which deal 2x via <see cref="HeldFactor"/>).
    /// Also tracks non-stunned strikes / salt-seal hits so mixing in other answers resets her back-cut expectation
    /// (failed cuts that clip her front while she turns do not reset it).
    /// </summary>
    private double BellRingerHitFactor(DuelGhost g)
    {
        if (g.Kind != GhostKind.BellRinger) return 1.0;
        if (g.Mood == GhostMood.Stunned) return 1.0;

        var st = BellState(g);
        if (!inBellCut || g.Seal != null)
        {
            st.OtherHitsSinceBackCut++;
            if (st.BackCutsInARow > 0 && (st.OtherHitsSinceBackCut >= 2 || g.Seal != null))
            {
                st.BackCutsInARow = 0;
                st.OtherHitsSinceBackCut = 0;
                st.LearnedBackCutNotified = false;
                if (g.Expects == Habit.BackCut) g.Expects = Habit.None;
            }
        }

        if (g.Seal != null) return 1.0;
        var toHunter = Hunter - g.Position;
        if (toHunter.LengthSquared < 1e-8) return 0.55;
        double frontDot = toHunter.Normalized.Dot(g.Facing);
        // Heavy handbell held in both hands in front dampens straight frontal trading; flank/rear hits deal full damage
        return frontDot > 0.25 ? 0.50 : 1.0;
    }

    /// <summary>
    /// Drawn blade cut against the blind bell-ringer:
    /// Cutting from behind her front arc stuns her for <see cref="BackstabStunTime"/> (opening 2x follow-up damage),
    /// replacing ring-parry / lantern-glare stun. After two cuts from behind in a row, she expects the third:
    /// she braces against the stun and whips a telegraphed <see cref="GhostAttack.BellBackSwing"/> behind herself.
    /// </summary>
    private void OnBellRingerCut(DuelGhost g, double baseDamage, bool wasChop)
    {
        var st = BellState(g);
        var toHunter = Hunter - g.Position;
        double frontDot = toHunter.LengthSquared > 1e-8 ? toHunter.Normalized.Dot(g.Facing) : 1.0;
        bool fromBehind = frontDot < 0.05;

        if (fromBehind && !wasChop && g.Mood != GhostMood.Stunned)
        {
            if (st.BackCutsInARow >= 2)
            {
                // Expected the 3rd cut from behind: no stun, glancing damage off her braced bell, immediately counters with a visible rear swing
                Tell(DuelEventKind.Braced, g.Position);
                Wound(g, baseDamage * 0.25);
                if (g.Alive)
                {
                    g.Knows = Hunter;
                    g.KnowsAge = 0;
                    g.Expects = Habit.BackCut;
                    if (g.Mood is GhostMood.Hunt or GhostMood.Search or GhostMood.Recover)
                        Begin(g, GhostAttack.BellBackSwing, g.Facing);
                }
                Pause = 0.08;
                return;
            }

            // 1st or 2nd cut from behind in a row: clean stun and 2x follow-up window
            st.BackCutsInARow++;
            st.OtherHitsSinceBackCut = 0;
            Memory.Note(Habit.BackCut);
            Wound(g, baseDamage * 1.15);
            if (g.Alive)
            {
                Stun(g, BackstabStunTime);
                Tell(DuelEventKind.BackstabStun, g.Position, BackstabStunTime);
            }
            Pause = 0.10;
            return;
        }

        // Frontal cut or undrawn chop does not stun, does not reset BackCutsInARow, and alerts her to the hunter's location
        inBellCut = true;
        try { Hew(g, baseDamage); }
        finally { inBellCut = false; }
        if (g.Alive && g.Mood != GhostMood.Stunned)
        {
            g.Knows = Hunter;
            g.KnowsAge = 0;
        }
        Pause = 0.08;
    }

    private bool WouldRingTouch(DuelGhost g)
    {
        double dist = (Hunter - g.Position).Length;
        if (dist > g.Attack!.Reach + HunterRadius) return false;
        return !InSoundShadow(g.Position, Hunter);
    }

    private Polygon2d? ComputeSoundField(Vector2d origin)
    {
        var safe = EnsureInsideVisMesh(origin);
        var vis = Level.VisibilitySolver.Compute(safe);
        if (!vis.Ok || vis.Polygon == null || vis.Polygon.VertexCount < 3) return null;
        var poly = new Polygon2d(vis.Polygon);
        if (poly.SignedArea < 0) poly.Reverse();
        return poly;
    }

    private Vector2d EnsureInsideVisMesh(Vector2d pt)
    {
        if (Level.VisibilityMesh.TryLocate(pt, out _)) return pt;
        double bestSq = double.PositiveInfinity;
        Vector2d best = pt;
        for (int t = 0; t < Level.VisibilityMesh.Triangles.Count; t++)
        {
            var tr = Level.VisibilityMesh.Triangles[t];
            var c = (Level.VisibilityMesh.Vertices[tr.a] + Level.VisibilityMesh.Vertices[tr.b] + Level.VisibilityMesh.Vertices[tr.c]) / 3.0;
            double dSq = (c - pt).LengthSquared;
            if (dSq < bestSq) { bestSq = dSq; best = c; }
        }
        return best;
    }

    private void EmitSoundRing(DuelGhost g)
    {
        var ring = new SoundRing
        {
            Origin = g.Position,
            SoundField = ComputeSoundField(g.Position),
            AttackerId = g.Id,
            MinRadius = 0.6,
            MaxRadius = 5.5,
            Width = 0.35,
            Duration = 0.80,
            Damage = g.Attack?.Damage ?? 18,
            Push = 1.5,
            Radius = 0.6,
            Breaks = Breaks(g.Position, 5.5)
        };
        soundRings.Add(ring);
        Tell(DuelEventKind.SoundToll, g.Position, ring.MaxRadius);
    }

    private void StepSoundRings()
    {
        for (int i = soundRings.Count - 1; i >= 0; i--)
        {
            var r = soundRings[i];
            double prevRadius = r.Radius;
            r.Age += Dt;
            double u = Math.Clamp(r.Age / r.Duration, 0.0, 1.0);
            r.Radius = r.MinRadius + (r.MaxRadius - r.MinRadius) * u;
            RaiseStones(r);

            if (!r.HasHitHunter && !Lost)
            {
                double dist = (Hunter - r.Origin).Length;
                double halfBand = r.Width * 0.5 + HunterRadius * 0.55;
                if (dist >= prevRadius - halfBand && dist <= r.Radius + halfBand)
                {
                    var attacker = Ghosts.FirstOrDefault(o => o.Id == r.AttackerId);
                    var st = attacker != null ? BellState(attacker) : null;

                    // 1. Pillar / tomb sound shadow blocks the ring completely
                    if (r.SoundField != null && !r.SoundField.Contains(Hunter))
                    {
                        r.HasHitHunter = true;
                        if (st != null && st.PendingHabit == Habit.None && (attacker == null || !attacker.HasHit))
                            st.PendingHabit = Habit.BehindPillar;
                    }
                    // 2. Salt ring around the hunter absorbs the sound ring once and breaks
                    else if (Seal != null && Seal.HunterShield && Seal.Ring.Contains(Hunter))
                    {
                        r.HasHitHunter = true;
                        var center = VigilLevelGeometry.ComputeCentroid(Seal.Ring);
                        Seal = null;
                        Tell(DuelEventKind.SoundBlocked, center);
                        Hear(Hunter, 6.0);
                    }
                    // 3. Dodge i-frames pass through the ring (remembered as DodgeThrough -> triggers DoubleToll!)
                    else if (Safe > 0)
                    {
                        r.HasHitHunter = true;
                        if (State == HunterState.Dodge)
                        {
                            if (st != null) st.PendingHabit = Habit.DodgeThrough;
                            Tell(DuelEventKind.Evaded, Hunter);
                        }
                    }
                    // 4. Hit! (No parry on sound ring: parry is being replaced by glare, which does nothing to her)
                    else
                    {
                        r.HasHitHunter = true;
                        if (attacker != null)
                        {
                            attacker.HasHit = true;
                            Hurt(attacker, r.Damage);
                            var pushDir = (Hunter - r.Origin).Length > 1e-6 ? (Hunter - r.Origin).Normalized : new Vector2d(1, 0);
                            // Total ~1.5 m radial pushback away from the bell without clipping walls
                            Hunter = Level.ResolveCircleCollision(Hunter + pushDir * 0.85, HunterRadius);
                            HunterVelocity = pushDir * 7.5;
                        }
                    }
                }
            }

            if (r.Age >= r.Duration)
                soundRings.RemoveAt(i);
        }
    }

    private void StepBellRinger(DuelGhost g)
    {
        var st = BellState(g);
        st.LureAge += Dt;
        if (st.LureAge > 3.5) st.HeardLure = false;
        if (st.SuspiciousTurnTimer > 0) st.SuspiciousTurnTimer = Math.Max(0, st.SuspiciousTurnTimer - Dt);

        // Direct physical contact alerts even a blind ghost immediately
        double actualDist = (Hunter - g.Position).Length;
        if (actualDist < g.Radius + HunterRadius + 0.18 && g.Mood != GhostMood.Stunned)
        {
            g.Knows = Hunter;
            g.KnowsAge = 0;
            st.HeardLure = false;
        }

        switch (g.Mood)
        {
            case GhostMood.Stunned:
                g.Velocity *= 0.82;
                if (g.Timer >= 0)
                {
                    g.Mood = GhostMood.Search;
                    g.Dazzled = false;
                    g.ThrownTo = null;
                    if (st.BackCutsInARow >= 2)
                    {
                        g.Expects = Habit.BackCut;
                        if (!st.LearnedBackCutNotified)
                        {
                            st.LearnedBackCutNotified = true;
                            Tell(DuelEventKind.LearnedHabit, g.Position, (int)Habit.BackCut);
                        }
                    }
                }
                return;

            case GhostMood.Windup:
            {
                var a = g.Attack!;
                g.Velocity *= 0.78;
                if (g.Timer > 0.20 && State == HunterState.Dodge)
                    st.PendingHabit = Habit.DodgeThrough;

                if (a.Shape == AttackShape.BellSwing && g.Timer < a.Windup - GhostAttack.Lock)
                {
                    var aimDir = g.Knows - g.Position;
                    if (aimDir.Length > 0.15)
                    {
                        g.AttackDir = aimDir.Normalized;
                        Turn(g, Angle(g.AttackDir), 6.0);
                    }
                }
                else if (a.Shape is AttackShape.Toll or AttackShape.DoubleToll && g.Timer < a.Windup - GhostAttack.Lock)
                {
                    var aimDir = g.Knows - g.Position;
                    if (aimDir.Length > 0.2) Turn(g, Angle(aimDir), 2.5);
                }
                // BellBackSwing keeps g.AttackDir fixed at her starting facing so the rear 220 deg floor fan
                // stays telegraphed cleanly behind her throughout the 0.68 s windup (visible early enough to react).

                if (g.Timer < a.Windup) return;

                g.Mood = GhostMood.Attack;
                g.Timer = 0;
                g.BlowFrom = g.Position;
                g.HasHit = false;
                st.SecondRingSent = false;
                Attacks++;

                if (a.Shape is AttackShape.Toll or AttackShape.DoubleToll)
                {
                    EmitSoundRing(g);
                }
                else
                {
                    Tell(DuelEventKind.GhostStrike, g.Position, (int)a.Shape);
                }
                return;
            }

            case GhostMood.Attack:
            {
                var a = g.Attack!;
                g.Velocity *= 0.80;
                if (State == HunterState.Dodge)
                    st.PendingHabit = Habit.DodgeThrough;

                if (a.Shape == AttackShape.BellSwing)
                {
                    TryHitBellSwing(g);
                    if (g.Timer < a.Active) return;
                }
                else if (a.Shape == AttackShape.BellBackSwing)
                {
                    TryHitBellSwing(g);
                    // Spins 180 deg through the back-swing so she finishes facing the ambush spot behind her
                    Turn(g, Angle(-g.AttackDir), 16.0);
                    if (g.Timer < a.Active) return;
                }
                else if (a.Shape == AttackShape.Toll)
                {
                    if (g.Timer < a.Active) return;
                }
                else if (a.Shape == AttackShape.DoubleToll)
                {
                    if (!st.SecondRingSent && g.Timer >= DoubleTollGap)
                    {
                        st.SecondRingSent = true;
                        EmitSoundRing(g);
                    }
                    if (g.Timer < a.Active) return;
                }
                EndBellAttack(g, st);
                return;
            }

            case GhostMood.Recover:
                g.Velocity *= 0.82;
                if (g.Timer < g.Attack!.Recovery) return;
                g.Mood = GhostMood.Search;
                g.Attack = null;
                g.Cooldown = 0.28 + 0.20 * Roll();
                return;
        }

        // Keep amber brow lit while expecting a 3rd cut from behind
        if (st.BackCutsInARow >= 2 && g.Expects == Habit.None)
            g.Expects = Habit.BackCut;

        // Held inside a salt seal: cannot walk out, can still swing or toll if she hears someone nearby
        if (g.Seal != null)
        {
            g.Velocity *= 0.88;
            var toKnows = g.Knows - g.Position;
            if (toKnows.Length > 0.2) Turn(g, Angle(toKnows), 2.6);
            if (g.Cooldown <= 0 && MayAttack(g) && g.KnowsAge < 2.0 && toKnows.Length <= 5.2)
            {
                var atk = toKnows.Length <= 1.75 ? GhostAttack.BellSwing : GhostAttack.Toll;
                Begin(g, atk, toKnows);
            }
            return;
        }

        // Expecting a 3rd cut from behind: if the hunter slips into her rear arc (or starts drawing a cut behind her),
        // she whips a telegraphed BellBackSwing behind herself (0.68 s windup, visible early enough to react).
        if (st.BackCutsInARow >= 2 && g.Cooldown <= 0 && MayAttack(g))
        {
            var toHunter = Hunter - g.Position;
            double fDot = actualDist > 1e-4 ? (toHunter / actualDist).Dot(g.Facing) : 1.0;
            bool sneakingBehind = actualDist <= 2.45 && fDot < 0.15 && Level.HasLineOfSight(g.Position, Hunter, 0.05);
            bool drawingBehind = State == HunterState.DrawCut && actualDist <= 2.75 && fDot < 0.25 && Level.HasLineOfSight(g.Position, Hunter, 0.05);
            if (sneakingBehind || drawingBehind)
            {
                g.Expects = Habit.BackCut;
                if (!st.LearnedBackCutNotified)
                {
                    st.LearnedBackCutNotified = true;
                    Tell(DuelEventKind.LearnedHabit, g.Position, (int)Habit.BackCut);
                }
                Begin(g, GhostAttack.BellBackSwing, g.Facing);
                return;
            }
        }

        // Blind navigation toward the last heard sound (g.Knows)
        var targetDelta = g.Knows - g.Position;
        double knowsDist = targetDelta.Length;

        // When she expects the lure and just heard a noise, she turns briskly toward it instead of walking past blindly
        if (st.BackCutsInARow >= 2 && st.SuspiciousTurnTimer > 0)
        {
            g.Mood = GhostMood.Search;
            g.Velocity *= 0.80;
            if (knowsDist > 0.2) Turn(g, Angle(targetDelta), g.TurnRate * 2.8);
            return;
        }

        // If she has heard a sound recently, hunt/attack toward where she heard it
        if (g.KnowsAge <= 2.4 && knowsDist <= 5.4 && g.Cooldown <= 0 && MayAttack(g))
        {
            bool clearToSound = Level.HasLineOfSight(g.Position, g.Knows, 0.05);
            if (clearToSound && TryChooseBellAttack(g, knowsDist, targetDelta))
                return;
        }

        // Walk toward the last heard point; pause and listen when arriving
        if (knowsDist > 0.75)
        {
            g.Mood = g.KnowsAge <= 1.6 ? GhostMood.Hunt : GhostMood.Search;
            Walk(g, g.Knows, BellRingerSpeed * g.Pace);
            var faceVec = g.Path.Count > 0 ? g.Path[0] - g.Position : targetDelta;
            if (faceVec.LengthSquared > 1e-4) Turn(g, Angle(faceVec), g.TurnRate);
            st.ListenTimer = 0;
        }
        else
        {
            g.Mood = GhostMood.Search;
            g.Velocity *= 0.82;
            st.ListenTimer += Dt;
            // Slowly scan left/right while listening at the last heard spot
            g.Heading += Math.Sin(Time * 1.4 + g.Id) * 0.9 * Dt;
            // If nothing new heard after pausing at a lure/spot, drift to a new point near the room
            if (st.ListenTimer > 2.8)
            {
                st.ListenTimer = 0;
                st.HeardLure = false;
                var bounds = Level.OuterBoundary.Bounds;
                g.Knows = Level.ResolveCircleCollision(
                    new Vector2d(bounds.Min.x + 2.5 + (bounds.Width - 5.0) * Roll(), bounds.Min.y + 2.0 + (bounds.Height - 4.0) * Roll()),
                    g.Radius);
                g.KnowsAge = 2.6;
            }
        }
    }

    private bool TryChooseBellAttack(DuelGhost g, double knowsDist, Vector2d toSound)
    {
        var st = BellState(g);
        g.Expects = st.BackCutsInARow >= 2 ? Habit.BackCut : Memory.Expect;
        GhostAttack? chosen = null;

        switch (g.Expects)
        {
            case Habit.DodgeThrough:
                if (knowsDist <= 5.2) chosen = GhostAttack.DoubleToll;
                break;
            case Habit.BehindPillar:
                // Walk closely around cover to punish with BellSwing
                if (knowsDist <= 1.80) chosen = GhostAttack.BellSwing;
                else return false;
                break;
            case Habit.KeepDistance:
                if (knowsDist <= 5.4) chosen = GhostAttack.Toll;
                break;
        }

        if (chosen == null)
        {
            if (knowsDist <= 1.75)
                chosen = Roll() < 0.72 ? GhostAttack.BellSwing : GhostAttack.Toll;
            else if (knowsDist <= 5.15)
                chosen = Roll() < 0.74 ? GhostAttack.Toll : GhostAttack.DoubleToll;
            else
                return false;
        }
        else
        {
            Tell(DuelEventKind.LearnedHabit, g.Position, (int)g.Expects);
        }

        Begin(g, chosen, toSound);
        return true;
    }

    private void TryHitBellSwing(DuelGhost g)
    {
        var a = g.Attack!;
        bool touches = Covers(Swing(g, a, g.Timer / a.Active), Hunter, HunterRadius * 0.85);
        if (!touches || g.HasHit || Lost) return;
        if (Safe > 0)
        {
            if (State == HunterState.Dodge) BellState(g).PendingHabit = Habit.DodgeThrough;
            return;
        }
        g.HasHit = true;
        Hurt(g, a.Damage);
        // BellSwing knocks the hunter back to punish mindless face-clinging
        var push = (Hunter - g.Position).Length > 1e-6 ? (Hunter - g.Position).Normalized : g.AttackDir;
        HunterVelocity = push * 7.2;
    }

    private void EndBellAttack(DuelGhost g, BellRingerState st)
    {
        var a = g.Attack!;
        g.Mood = GhostMood.Recover;
        g.Timer = 0;
        g.Expects = st.BackCutsInARow >= 2 ? Habit.BackCut : Habit.None;
        sinceAttack = 0;
        lastAttacker = g.Id;

        var noted = st.PendingHabit;
        if (noted == Habit.None && !g.HasHit)
        {
            double dist = (Hunter - g.Position).Length;
            if (InSoundShadow(g.Position, Hunter))
                noted = Habit.BehindPillar;
            else if (a.Shape is AttackShape.Toll or AttackShape.DoubleToll && dist > a.Reach - 0.1)
                noted = Habit.KeepDistance;
        }
        st.PendingHabit = Habit.None;
        Memory.Note(noted);
    }
}
