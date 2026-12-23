using g3;
using LanternLane.Vigil.Core.Duel;
using LanternLane.Vigil.Core.Geometry;

namespace LanternLane.Vigil.Core.Villa;

public enum VillaEventKind
{
    ChandelierCut,
    ShortcutOpened,
    LightningFlash,
    GalleryGust,
    CandleSnuffed,
    RoomEntered,
    KuesterDoorOpened,
    VillaWon,
    HunterHurt,
    GhostHit,
    GhostBanished,
    Parried,
    PillarCut,
    ArmourCut,
    SealClosed,
    LanternFlash
}

public sealed record VillaEvent(VillaEventKind Kind, Vector2d At, string Detail = "");

public sealed class VillaGhostState
{
    public VillaGhostSpawn Spawn { get; }
    public DuelGhost Ghost { get; }
    public bool Awake { get; set; }

    public VillaGhostState(VillaGhostSpawn spawn, DuelGhost ghost)
    {
        Spawn = spawn;
        Ghost = ghost;
    }
}

/// <summary>
/// Standalone flat 60 Hz simulation for the connected 60 x 40 m Villa level.
/// Reuses existing <see cref="DuelGhost"/>, <see cref="DuelInput"/>, <see cref="Blade"/>, <see cref="HabitMemory"/>,
/// and <see cref="VigilLevelGeometry"/> without modifying any files in <c>Duel/</c>.
/// </summary>
public sealed class VillaSimulation
{
    public const double Dt = 1.0 / 60.0;
    public const double HunterRadius = 0.36;
    public const double WalkSpeed = 4.3;
    public const double SneakSpeed = 2.4;
    public const double DodgeSpeed = 9.2;
    public const double DodgeDuration = 0.28;
    public const double DodgeSafe = 0.20;
    public const double DodgeRest = 0.50;
    public const double StrikeWindup = 0.14;
    public const double StrikeActive = 0.10;
    public const double StrikeTotal = 0.38;
    public const double StrikeReach = 2.05;
    public const double StrikeDamage = 26.0;
    public const double CutWindup = 0.16;
    public const double CutActive = 0.10;
    public const double CutTotal = 0.42;
    public const double CutReach = 2.6;
    public const double ParryWindow = 0.24;
    public const double ParryTotal = 0.44;
    public const double MaxHunterHp = 100.0;

    public const double LightningCycle = 7.5;
    public const double LightningDuration = 0.55;
    public const double GalleryGustInterval = 4.2;

    public VillaLayout Layout { get; }
    public VillaGeometry Geometry { get; }
    public VillaLightField Light { get; } = new();
    public VillaLightMode LightMode { get; set; }
    public bool HearthAffectsRules { get; set; } = true;

    public Vector2d Hunter { get; set; }
    public Vector2d HunterVelocity { get; private set; }
    public Vector2d Aim { get; private set; } = new(0, 1);
    public double HunterHp { get; set; } = MaxHunterHp;
    public HunterState State { get; private set; } = HunterState.Free;
    public double StateTime { get; private set; }
    public int SwingSide { get; private set; } = 1;
    public Vector2d CutFrom { get; private set; }
    public Vector2d CutTo { get; private set; }
    public bool ShutterClosed { get; private set; }
    public double ClosedFor { get; private set; }
    public int Charge { get; private set; }
    public double Time { get; private set; }
    public double Pause { get; private set; }

    public VillaRoomId CurrentRoom { get; private set; } = VillaRoomId.EntranceHall;
    public HashSet<VillaRoomId> VisitedRooms { get; } = new() { VillaRoomId.EntranceHall };
    public bool ChandelierIntact { get; private set; } = true;
    public bool ShortcutOpen { get; private set; }
    public bool KuesterDoorOpen { get; private set; }
    public bool Won { get; private set; }
    public bool Lost { get; private set; }

    public bool LightningActive { get; private set; }
    public double LightningTimer { get; private set; } = 4.5;
    public double GalleryGustTimer { get; private set; }
    public double ActiveGustPulse { get; private set; }
    public bool[] GalleryCandlesLit { get; } = { true, true, true, true, true };
    public int GalleryCandlesRemaining => GalleryCandlesLit.Count(b => b);

    public List<VillaGhostState> Ghosts { get; } = new();
    public List<(Vector2d At, double Age)> SaltLine { get; } = new();
    public SaltSeal? Seal { get; private set; }
    public List<VillaEvent> Events { get; } = new();
    public HabitMemory Memory { get; } = new();

    private readonly Random rng;
    private readonly List<VillaRoomLightDef> activeLightBuffer = new(8);
    private double dodgeCooldown;
    private bool strikeLanded;
    private bool cutLanded;
    private Vector2d dodgeDir = new(0, 1);
    private bool prevCutHeld;
    private bool prevShutter;
    private bool saltHeld;
    private double hunterInvuln;

    public Vector2d Eye => Hunter + Aim * 0.45;

    public VillaSimulation(
        VillaLayout? layout = null,
        uint seed = 1,
        VillaLightMode lightMode = VillaLightMode.TwoLights,
        bool hearthAffectsRules = true)
    {
        Layout = layout ?? VillaLayout.CreateDefault();
        Geometry = new VillaGeometry(Layout);
        LightMode = lightMode;
        HearthAffectsRules = hearthAffectsRules;
        rng = new Random((int)seed);

        Hunter = Layout.HunterStart;
        foreach (var spawn in Layout.GhostSpawns)
        {
            var g = VillaLayout.SpawnGhost(spawn);
            var st = new VillaGhostState(spawn, g)
            {
                // Entrance Hall wakes immediately so standing still never wins
                Awake = spawn.Room == VillaRoomId.EntranceHall
            };
            Ghosts.Add(st);
        }

        UpdateLighting(computeDarkPolygons: false);
    }

    /// <summary>Advances the simulation by one 60 Hz step. Pass <paramref name="computeDarkPolygons"/>=false for fast rule-only stepping.</summary>
    public void Step(DuelInput input, bool computeDarkPolygons = false, bool forceUncachedSecondary = false)
    {
        Events.Clear();
        if (Won || Lost)
        {
            UpdateLighting(computeDarkPolygons, forceUncachedSecondary);
            return;
        }

        if (Pause > 0)
        {
            Pause = Math.Max(0, Pause - Dt);
            return;
        }

        Time += Dt;
        dodgeCooldown = Math.Max(0, dodgeCooldown - Dt);
        hunterInvuln = Math.Max(0, hunterInvuln - Dt);
        ActiveGustPulse = Math.Max(0, ActiveGustPulse - Dt);

        UpdateAim(input);
        StepRoomMechanics();
        StepShutterAndFlash(input);
        StepHunter(input);
        StepSalt(input);

        UpdateLighting(computeDarkPolygons, forceUncachedSecondary);

        StepGhosts();
        CheckShortcutAndWin();
    }

    /// <summary>Computes local dark shadow polygons and borders for 3D rendering on demand.</summary>
    public void RefreshRenderShadows() => UpdateLighting(computeDarkPolygons: true);

    public bool IsSolid(DuelGhost g) => g.Seal != null || Light.IsLit(g.Position);

    public void CutChandelier()
    {
        if (!ChandelierIntact) return;
        ChandelierIntact = false;
        Geometry.DisableObstacle(Layout.ChandelierAnchorId);
        Events.Add(new VillaEvent(VillaEventKind.ChandelierCut, Layout.ChandelierPos, "Chandelier shattered"));

        // Falling chandelier damages/stuns any ghost directly beneath it and alerts Entrance Hall
        foreach (var st in Ghosts)
        {
            var g = st.Ghost;
            if (!g.Alive) continue;
            if ((g.Position - Layout.ChandelierPos).Length < 2.6)
            {
                g.Hp = Math.Max(0, g.Hp - 35);
                g.Mood = GhostMood.Stunned;
                g.Timer = -2.2;
                if (g.Hp <= 0) BanishGhost(g);
            }
            if (st.Spawn.Room == VillaRoomId.EntranceHall)
            {
                st.Awake = true;
                g.Knows = Layout.ChandelierPos;
                g.KnowsAge = 0;
            }
        }
    }

    private void UpdateAim(DuelInput input)
    {
        if (double.IsFinite(input.Aim.x) && double.IsFinite(input.Aim.y))
        {
            var d = input.Aim - Hunter;
            if (d.LengthSquared > 1e-4) Aim = d.Normalized;
        }
    }

    private void StepRoomMechanics()
    {
        var room = Layout.RoomAt(Hunter)?.Id ?? CurrentRoom;
        if (room != CurrentRoom)
        {
            CurrentRoom = room;
            VisitedRooms.Add(room);
            Events.Add(new VillaEvent(VillaEventKind.RoomEntered, Hunter, room.ToString()));
        }

        // Wake any ghost in the hunter's current room (or within 8.0 m)
        for (int i = 0; i < Ghosts.Count; i++)
        {
            var st = Ghosts[i];
            if (!st.Ghost.Alive || st.Awake) continue;
            if (st.Spawn.Room == CurrentRoom || (st.Ghost.Position - Hunter).Length < 8.0)
            {
                st.Awake = true;
                st.Ghost.Knows = Hunter;
                st.Ghost.KnowsAge = 0;
            }
        }

        // Conservatory storm lightning cycle
        bool wasLightning = LightningActive;
        LightningTimer += Dt;
        double phase = LightningTimer % LightningCycle;
        LightningActive = phase < LightningDuration;
        if (LightningActive && !wasLightning)
            Events.Add(new VillaEvent(VillaEventKind.LightningFlash, Layout.GetRoom(VillaRoomId.Conservatory).Center));

        // Gallery sequential candle-snuffing gusts when player is in or has entered Gallery
        if (VisitedRooms.Contains(VillaRoomId.Gallery) && GalleryCandlesRemaining > 0)
        {
            GalleryGustTimer += Dt;
            if (GalleryGustTimer >= GalleryGustInterval)
            {
                GalleryGustTimer -= GalleryGustInterval;
                ActiveGustPulse = 1.2;
                Events.Add(new VillaEvent(VillaEventKind.GalleryGust, Layout.GetRoom(VillaRoomId.Gallery).Center));
                for (int i = 0; i < GalleryCandlesLit.Length; i++)
                {
                    if (GalleryCandlesLit[i])
                    {
                        GalleryCandlesLit[i] = false;
                        var candleDef = Layout.RoomLights.FirstOrDefault(l => l.Kind == VillaLightKind.GalleryCandle && l.SequenceOrder == i);
                        Events.Add(new VillaEvent(VillaEventKind.CandleSnuffed, candleDef?.Origin ?? Hunter, $"Candle {i + 1}"));
                        break;
                    }
                }
            }
        }
    }

    private void StepShutterAndFlash(DuelInput input)
    {
        bool closed = input.ShutterHeld && State != HunterState.Down;
        if (closed)
        {
            ShutterClosed = true;
            ClosedFor += Dt;
        }
        else
        {
            // Quick blink with full charge emits lantern flash
            if (prevShutter && ClosedFor < 0.35 && Charge >= 3)
            {
                Charge = 0;
                Events.Add(new VillaEvent(VillaEventKind.LanternFlash, Eye));
                foreach (var st in Ghosts)
                {
                    var g = st.Ghost;
                    if (!g.Alive || !st.Awake) continue;
                    if ((g.Position - Eye).Length <= 8.5 && Light.IsLitByLantern(g.Position))
                    {
                        g.Mood = GhostMood.Stunned;
                        g.Dazzled = true;
                        g.Timer = -2.4;
                    }
                }
            }
            ShutterClosed = false;
            ClosedFor = 0;
        }
        prevShutter = closed;
    }

    private void StepHunter(DuelInput input)
    {
        Vector2d move = (double.IsFinite(input.Move.x) && double.IsFinite(input.Move.y)) ? input.Move : Vector2d.Zero;
        if (move.Length > 1.0) move.Normalize();

        StateTime += Dt;

        switch (State)
        {
            case HunterState.Free:
                if (input.Dodge && dodgeCooldown <= 0)
                {
                    dodgeDir = move.LengthSquared > 1e-4 ? move.Normalized : Aim;
                    State = HunterState.Dodge;
                    StateTime = 0;
                    dodgeCooldown = DodgeRest;
                    break;
                }
                if (input.Parry)
                {
                    State = HunterState.Parry;
                    StateTime = 0;
                    break;
                }
                if (input.CutHeld)
                {
                    State = HunterState.DrawCut;
                    StateTime = 0;
                    var offset = ClampToReach(input.Aim - Hunter, CutReach);
                    CutFrom = offset;
                    CutTo = offset;
                    break;
                }
                if (input.Strike)
                {
                    State = HunterState.Strike;
                    StateTime = 0;
                    strikeLanded = false;
                    SwingSide = -SwingSide;
                    break;
                }
                MoveHunter(move * (ShutterClosed ? SneakSpeed : WalkSpeed));
                break;

            case HunterState.Dodge:
                MoveHunter(dodgeDir * DodgeSpeed);
                if (StateTime >= DodgeDuration)
                {
                    State = HunterState.Free;
                    StateTime = 0;
                }
                break;

            case HunterState.Parry:
                MoveHunter(move * (WalkSpeed * 0.25));
                if (StateTime >= ParryTotal)
                {
                    State = HunterState.Free;
                    StateTime = 0;
                }
                break;

            case HunterState.Strike:
                MoveHunter(move * (WalkSpeed * 0.25));
                if (!strikeLanded && StateTime >= StrikeWindup)
                {
                    strikeLanded = true;
                    LandStrike();
                }
                if (StateTime >= StrikeTotal)
                {
                    State = HunterState.Free;
                    StateTime = 0;
                }
                break;

            case HunterState.DrawCut:
                MoveHunter(move * (WalkSpeed * 0.35));
                CutTo = ClampToReach(input.Aim - Hunter, CutReach);
                if (!input.CutHeld)
                {
                    if ((CutTo - CutFrom).Length < 0.25)
                    {
                        // Short tap falls back to a quick strike
                        State = HunterState.Strike;
                        StateTime = 0;
                        strikeLanded = false;
                        SwingSide = -SwingSide;
                    }
                    else
                    {
                        State = HunterState.Cut;
                        StateTime = 0;
                        cutLanded = false;
                    }
                }
                break;

            case HunterState.Cut:
                MoveHunter(Vector2d.Zero);
                if (!cutLanded && StateTime >= CutWindup)
                {
                    cutLanded = true;
                    LandCut(Hunter + CutFrom, Hunter + CutTo);
                }
                if (StateTime >= CutTotal)
                {
                    State = HunterState.Free;
                    StateTime = 0;
                }
                break;

            case HunterState.Hurt:
                MoveHunter(Vector2d.Zero);
                if (StateTime >= 0.26)
                {
                    State = HunterState.Free;
                    StateTime = 0;
                }
                break;

            case HunterState.Down:
                HunterVelocity = Vector2d.Zero;
                break;
        }

        prevCutHeld = input.CutHeld;
    }

    private void MoveHunter(Vector2d velocity)
    {
        var before = Hunter;
        Hunter = Geometry.MovementLevel.ResolveCircleCollision(Hunter + velocity * Dt, HunterRadius);
        HunterVelocity = (Hunter - before) / Dt;
    }

    private void LandStrike()
    {
        double cosHalf = Math.Cos(62.0 * Math.PI / 180.0);
        // Also allow striking the chandelier anchor directly to sever the chain
        if (ChandelierIntact)
        {
            var anchor = Geometry.FindObstacle(Layout.ChandelierAnchorId);
            if (anchor != null && anchor.Active && (anchor.Geometry.Center - Hunter).Length <= StrikeReach + 0.55)
            {
                var toAnchor = (anchor.Geometry.Center - Hunter).Normalized;
                if (toAnchor.Dot(Aim) >= cosHalf)
                {
                    CutChandelier();
                }
            }
        }

        foreach (var st in Ghosts)
        {
            var g = st.Ghost;
            if (!g.Alive || !st.Awake) continue;
            var to = g.Position - Hunter;
            double dist = to.Length;
            if (dist > StrikeReach + g.Radius) continue;
            var dir = dist > 1e-6 ? to / dist : Aim;
            if (dir.Dot(Aim) < cosHalf) continue;
            if (!IsSolid(g)) continue;

            // Respect armour plates
            double bare = g.Bare(Hunter);
            if (g.Armour != null && bare < 0.45 && g.Mood != GhostMood.Stunned && g.ThrownTo == null)
                continue;

            double dmg = StrikeDamage * (g.Mood == GhostMood.Stunned || g.ThrownTo != null ? 1.8 : 1.0);
            g.Hp = Math.Max(0, g.Hp - dmg);
            g.Flash = 0.22;
            Events.Add(new VillaEvent(VillaEventKind.GhostHit, g.Position));
            if (g.Hp <= 0) BanishGhost(g);
        }
    }

    private void LandCut(Vector2d a, Vector2d b)
    {
        var cutSeg = new Segment2d(a, b);

        // Check chandelier anchor first
        if (ChandelierIntact)
        {
            var anchor = Geometry.FindObstacle(Layout.ChandelierAnchorId);
            if (anchor != null && anchor.Active)
            {
                var res = Blade.Cut(anchor.Geometry.Polygon, a, b, 0.08);
                if (res.Touched || cutSeg.DistanceSquared(anchor.Geometry.Center) <= 0.65 * 0.65)
                    CutChandelier();
            }
        }

        // Cut brittle pillars
        for (int i = 0; i < Geometry.Obstacles.Count; i++)
        {
            var obs = Geometry.Obstacles[i];
            if (!obs.Active || !obs.Def.Cuttable || obs.Def.Id == Layout.ChandelierAnchorId) continue;
            var res = Blade.Cut(obs.Geometry.Polygon, a, b, 0.10);
            if (!res.Touched) continue;
            if (res.Stays == null || res.Stays.Area < 0.25)
                Geometry.DisableObstacle(obs.Def.Id);
            else
                Geometry.ReplaceObstaclePolygon(obs.Def.Id, res.Stays);
            Events.Add(new VillaEvent(VillaEventKind.PillarCut, obs.Geometry.Center));
            break;
        }

        // Cut ghost armour plates
        foreach (var st in Ghosts)
        {
            var g = st.Ghost;
            if (!g.Alive || !st.Awake || !IsSolid(g)) continue;
            if (g.Armour != null)
            {
                var localA = g.ToLocal(a);
                var localB = g.ToLocal(b);
                var res = Blade.Cut(g.Armour, localA, localB, 0.06);
                if (res.Touched)
                {
                    g.Armour = (res.Stays != null && res.Stays.Area >= 0.08) ? res.Stays : null;
                    g.ArmourVersion++;
                    g.Hp = Math.Max(0, g.Hp - 18.0);
                    g.Flash = 0.22;
                    Events.Add(new VillaEvent(VillaEventKind.ArmourCut, g.Position));
                    if (g.Hp <= 0) BanishGhost(g);
                }
            }
            else if (cutSeg.DistanceSquared(g.Position) <= (g.Radius + 0.28) * (g.Radius + 0.28))
            {
                g.Hp = Math.Max(0, g.Hp - 22.0);
                g.Flash = 0.22;
                Events.Add(new VillaEvent(VillaEventKind.GhostHit, g.Position));
                if (g.Hp <= 0) BanishGhost(g);
            }
        }
    }

    private void StepSalt(DuelInput input)
    {
        if (Seal != null)
        {
            Seal.Life -= Dt;
            if (Seal.Life <= 0)
            {
                foreach (var st in Ghosts)
                    if (ReferenceEquals(st.Ghost.Seal, Seal))
                        st.Ghost.Seal = null;
                Seal = null;
            }
        }

        for (int i = SaltLine.Count - 1; i >= 0; i--)
        {
            double age = SaltLine[i].Age + Dt;
            if (age > 9.0) SaltLine.RemoveAt(i);
            else SaltLine[i] = (SaltLine[i].At, age);
        }

        saltHeld = input.SaltHeld && State == HunterState.Free;
        if (!saltHeld) return;

        if (SaltLine.Count == 0 || (SaltLine[^1].At - Hunter).Length >= 0.36)
        {
            SaltLine.Add((Hunter, 0));
            if (SaltLine.Count >= 10 && (SaltLine[0].At - Hunter).Length <= 0.72)
            {
                var ring = new Polygon2d(SaltLine.Select(p => p.At).ToArray());
                if (ring.SignedArea < 0) ring.Reverse();
                if (ring.Area >= 0.6)
                {
                    var held = Ghosts.Where(st => st.Ghost.Alive && ring.Contains(st.Ghost.Position)).ToList();
                    double life = held.Count > 0 ? 7.5 : 1.0;
                    Seal = new SaltSeal { Ring = ring, Area = ring.Area, Power = 1.0, Life = life, FullLife = life, Holds = held.Count };
                    foreach (var st in held) st.Ghost.Seal = Seal;
                    SaltLine.Clear();
                    Events.Add(new VillaEvent(VillaEventKind.SealClosed, Hunter));
                }
            }
        }
    }

    private void StepGhosts()
    {
        for (int i = 0; i < Ghosts.Count; i++)
        {
            var st = Ghosts[i];
            var g = st.Ghost;
            if (!g.Alive || !st.Awake) continue;

            g.Flash = Math.Max(0, g.Flash - Dt);
            g.Cooldown = Math.Max(0, g.Cooldown - Dt);
            g.KnowsAge += Dt;

            bool lit = Light.IsLit(g.Position);
            g.InDark = !lit && g.Seal == null;

            if (lit || !ShutterClosed)
            {
                g.Knows = Hunter;
                g.KnowsAge = 0;
            }

            if (g.Mood == GhostMood.Stunned)
            {
                g.Timer += Dt;
                if (g.Timer >= 0)
                {
                    g.Mood = GhostMood.Hunt;
                    g.Dazzled = false;
                    g.ThrownTo = null;
                }
                continue;
            }

            if (g.Mood == GhostMood.Windup && g.Attack != null)
            {
                g.Timer += Dt;
                if (g.Timer <= g.Attack.Windup - GhostAttack.Lock)
                {
                    var toH = Hunter - g.Position;
                    if (toH.LengthSquared > 1e-6)
                    {
                        g.AttackDir = toH.Normalized;
                        g.Heading = Math.Atan2(g.AttackDir.y, g.AttackDir.x);
                    }
                }
                if (g.Timer >= g.Attack.Windup)
                {
                    g.Mood = GhostMood.Attack;
                    g.Timer = 0;
                    g.HasHit = false;
                }
                continue;
            }

            if (g.Mood == GhostMood.Attack && g.Attack != null)
            {
                g.Timer += Dt;
                if (g.Attack.Shape == AttackShape.Leap)
                {
                    var next = Geometry.MovementLevel.ResolveCircleCollision(g.Position + g.AttackDir * (9.0 * Dt), g.Radius);
                    g.Position = next;
                }

                if (!g.HasHit && (Hunter - g.Position).Length <= g.Attack.Reach + HunterRadius)
                {
                    var toH = (Hunter - g.Position).Normalized;
                    if (g.Attack.Shape == AttackShape.Leap || toH.Dot(g.AttackDir) >= Math.Cos((g.Attack.Arc * 0.5 + 15.0) * Math.PI / 180.0))
                    {
                        g.HasHit = true;
                        ApplyGhostHit(g, g.Attack);
                    }
                }

                if (g.Timer >= g.Attack.Active)
                {
                    g.Mood = GhostMood.Recover;
                    g.Timer = 0;
                }
                continue;
            }

            if (g.Mood == GhostMood.Recover && g.Attack != null)
            {
                g.Timer += Dt;
                if (g.Timer >= g.Attack.Recovery)
                {
                    g.Mood = GhostMood.Hunt;
                    g.Cooldown = g.Kind == GhostKind.Lurker ? 0.55 : 0.70;
                    g.Attack = null;
                }
                continue;
            }

            // Chase / position
            var target = g.Knows;
            var delta = target - g.Position;
            double dist = delta.Length;
            if (dist > 0.2)
            {
                Vector2d moveDir = delta / dist;
                // Use NavMesh when obstructed or far
                if (dist > 3.5 && !Geometry.MovementLevel.HasLineOfSight(g.Position, target))
                {
                    var nav = Geometry.MovementLevel.FindNavPath(g.Position, target);
                    if (nav.Ok && nav.Path.Count >= 2)
                    {
                        var wp = nav.Path[1] - g.Position;
                        if (wp.LengthSquared > 1e-4) moveDir = wp.Normalized;
                    }
                }

                double baseSpeed = (g.Kind == GhostKind.Lurker ? 3.5 : 2.35) * g.Pace;
                double speed = baseSpeed * (g.InDark && g.Kind == GhostKind.Warden ? 0.25 : 1.0);
                var candidate = Geometry.MovementLevel.ResolveCircleCollision(g.Position + moveDir * (speed * Dt), g.Radius);
                if (g.Seal == null || g.Seal.Ring.Contains(candidate))
                {
                    // Wardens held in shadow resist leaving dark unless pushed/chasing close
                    if (!(g.InDark && g.Kind == GhostKind.Warden && Light.IsLit(candidate) && dist > 3.2))
                    {
                        g.Velocity = (candidate - g.Position) / Dt;
                        g.Position = candidate;
                    }
                }
                g.Heading = Math.Atan2(moveDir.y, moveDir.x);
            }

            // Start attack when in reach
            double attackTrigger = g.Kind == GhostKind.Lurker ? 4.2 : 2.1;
            if (g.Cooldown <= 0 && (Hunter - g.Position).Length <= attackTrigger &&
                Geometry.MovementLevel.HasLineOfSight(g.Position, Hunter))
            {
                g.Attack = g.Kind == GhostKind.Lurker
                    ? GhostAttack.Leap
                    : (rng.NextDouble() < 0.35 ? GhostAttack.Slam : GhostAttack.Sweep);
                g.AttackDir = (Hunter - g.Position).Normalized;
                g.Heading = Math.Atan2(g.AttackDir.y, g.AttackDir.x);
                g.Mood = GhostMood.Windup;
                g.Timer = 0;
                g.HasHit = false;
            }
        }
    }

    private void ApplyGhostHit(DuelGhost g, GhostAttack attack)
    {
        if (State == HunterState.Dodge && StateTime <= DodgeSafe)
            return;

        if (State == HunterState.Parry && StateTime <= ParryWindow)
        {
            Charge = Math.Min(3, Charge + 1);
            g.Mood = GhostMood.Stunned;
            g.Timer = -1.6;
            g.ThrownTo = g.Heading + Math.PI;
            Pause = 0.08;
            Events.Add(new VillaEvent(VillaEventKind.Parried, g.Position));
            return;
        }

        if (hunterInvuln > 0) return;
        HunterHp = Math.Max(0, HunterHp - attack.Damage);
        hunterInvuln = 0.35;
        Events.Add(new VillaEvent(VillaEventKind.HunterHurt, Hunter));
        if (HunterHp <= 0)
        {
            Lost = true;
            State = HunterState.Down;
            StateTime = 0;
        }
        else
        {
            State = HunterState.Hurt;
            StateTime = 0;
        }
    }

    private void BanishGhost(DuelGhost g)
    {
        g.Hp = 0;
        g.Mood = GhostMood.Gone;
        Events.Add(new VillaEvent(VillaEventKind.GhostBanished, g.Position));
    }

    private void CheckShortcutAndWin()
    {
        // Behind-only shortcut opens only from the House Chapel (north) side
        if (!ShortcutOpen &&
            Hunter.y > 27.5 &&
            (Hunter - Layout.ShortcutLatchPos).Length <= Layout.ShortcutLatchRadius)
        {
            ShortcutOpen = true;
            Geometry.DisableObstacle(Layout.ShortcutGateId);
            Events.Add(new VillaEvent(VillaEventKind.ShortcutOpened, Layout.ShortcutLatchPos));
        }

        // Door to the Kuester opens once House Chapel guardians are banished
        if (!KuesterDoorOpen)
        {
            bool chapelAlive = Ghosts.Any(st => st.Spawn.Room == VillaRoomId.HouseChapel && st.Ghost.Alive);
            if (!chapelAlive)
            {
                KuesterDoorOpen = true;
                Events.Add(new VillaEvent(VillaEventKind.KuesterDoorOpened, Layout.KuesterDoorPos));
            }
        }

        if (KuesterDoorOpen && (Hunter - Layout.KuesterDoorPos).Length <= 1.8)
        {
            Won = true;
            Events.Add(new VillaEvent(VillaEventKind.VillaWon, Layout.KuesterDoorPos));
        }
    }

    private void UpdateLighting(bool computeDarkPolygons, bool forceUncachedSecondary = false)
    {
        activeLightBuffer.Clear();
        for (int i = 0; i < Layout.RoomLights.Count; i++)
        {
            var l = Layout.RoomLights[i];
            switch (l.Kind)
            {
                case VillaLightKind.Chandelier:
                    if (ChandelierIntact) activeLightBuffer.Add(l);
                    break;
                case VillaLightKind.Moonlight:
                    activeLightBuffer.Add(l);
                    break;
                case VillaLightKind.Hearth:
                    if (HearthAffectsRules) activeLightBuffer.Add(l);
                    break;
                case VillaLightKind.GalleryCandle:
                    if (l.SequenceOrder >= 0 && l.SequenceOrder < GalleryCandlesLit.Length && GalleryCandlesLit[l.SequenceOrder])
                        activeLightBuffer.Add(l);
                    break;
            }
        }

        Light.Update(
            Geometry,
            Eye,
            open: !ShutterClosed,
            LightMode,
            activeLightBuffer,
            LightningActive,
            Layout.GetRoom(VillaRoomId.Conservatory).Bounds,
            computeDarkPolygons,
            forceUncachedSecondary);
    }

    private static Vector2d ClampToReach(Vector2d v, double reach)
    {
        double len = v.Length;
        return len > reach && len > 1e-6 ? v * (reach / len) : v;
    }
}
