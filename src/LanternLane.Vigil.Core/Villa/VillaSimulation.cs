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
    LightToggled,
    RoomEntered,
    KuesterDoorOpened,
    VillaWon
}

public sealed record VillaEvent(VillaEventKind Kind, Vector2d At, string Detail = "");

public sealed class VillaGhostState
{
    public VillaGhostSpawn Spawn { get; }
    public DuelGhost Ghost { get; }
    public bool Awake
    {
        get => !Ghost.Asleep;
        set => Ghost.Asleep = !value;
    }

    public VillaGhostState(VillaGhostSpawn spawn, DuelGhost ghost)
    {
        Spawn = spawn;
        Ghost = ghost;
    }
}

/// <summary>
/// Shared key-mapping adapter so the Villa uses the exact same <see cref="DuelKeys"/> and <see cref="DuelGrip"/>
/// semantics as the Choir (<c>DuelRoom3D</c>).
/// </summary>
public static class VillaInput
{
    public static DuelInput Read(
        DuelKeys keys,
        DuelGrip grip,
        DuelSimulation duel,
        Func<string, bool> isHeld,
        Vector2d aim,
        bool bladePressed,
        bool glarePressed,
        bool dodgePressed)
    {
        bool Down(DuelAction a) => keys.All(a).Any(isHeld);
        double Way(DuelAction plus, DuelAction minus) => (Down(plus) ? 1 : 0) - (Down(minus) ? 1 : 0);
        grip.Step(Down(DuelAction.Salt), Down(DuelAction.Lantern), keys.Hold, duel);
        return new DuelInput(
            new Vector2d(Way(DuelAction.Right, DuelAction.Left), Way(DuelAction.Up, DuelAction.Down)),
            aim,
            Dodge: dodgePressed,
            Glare: glarePressed,
            SaltHeld: grip.Salt,
            ShutterHeld: grip.Shut,
            BladeHeld: bladePressed || Down(DuelAction.Blade));
    }
}

/// <summary>
/// Connected 60 x 40 m Villa world wrapper backed directly by <see cref="DuelSimulation"/>.
/// All combat rules (hunter movement, blade strikes/cuts, lantern glare/flash/shutter, salt lines/seals,
/// ghost AI, and habit memory) run inside <see cref="Duel"/>; this class owns only the multi-room layout,
/// dual-layer glass/stone light field, candle/lamp on-off states, and villa room events
/// (chandelier, gusts, lightning, behind-only shortcut, and room wake-up).
/// </summary>
public sealed class VillaSimulation
{
    public const double Dt = DuelSimulation.Dt;
    public const double HunterRadius = DuelSimulation.HunterRadius;
    public const double StrikeReach = DuelSimulation.StrikeReach;
    public const double MaxHunterHp = DuelSimulation.FullHp;

    public const double LightningCycle = 7.5;
    public const double LightningDuration = 0.55;
    public const double GalleryGustInterval = 4.2;

    public VillaLayout Layout { get; }
    public VillaGeometry Geometry { get; }
    public VillaLightField Light { get; } = new();
    public DuelSimulation Duel { get; }
    public VillaLightMode LightMode { get; set; }
    public bool HearthAffectsRules { get; set; } = true;

    public Vector2d Hunter
    {
        get => Duel.Hunter;
        set => Duel.Hunter = value;
    }

    public Vector2d HunterVelocity => Duel.HunterVelocity;
    public Vector2d Aim => Duel.Aim;
    public Vector2d Eye => Duel.Eye;
    public double HunterHp => Duel.Hp;
    public HunterState State => Duel.State;
    public double StateTime => Duel.StateTime;
    public Vector2d CutFrom => Duel.CutFrom;
    public Vector2d CutTo => Duel.CutTo;
    public bool ShutterClosed => Duel.ShutterClosed;
    public double ClosedFor => Duel.ClosedFor;
    public int Charge => Duel.Charge;
    public double Low => Duel.Low;
    public double Time => Duel.Time;
    public double Pause => Duel.Pause;
    public bool Won => Duel.Won;
    public bool Lost => Duel.Lost;
    public bool KuesterDoorOpen => Duel.DoorOpen;
    public List<(Vector2d At, double Age)> SaltLine => Duel.SaltLine;
    public SaltSeal? Seal => Duel.Seal;
    public HabitMemory Memory => Duel.Memory;
    public IReadOnlyList<DuelEvent> DuelEvents => Duel.Events;

    public VillaRoomId CurrentRoom { get; private set; } = VillaRoomId.EntranceHall;
    public HashSet<VillaRoomId> VisitedRooms { get; } = new() { VillaRoomId.EntranceHall };
    public bool ChandelierIntact { get; private set; } = true;
    public bool ShortcutOpen { get; private set; }

    public bool LightningActive { get; private set; }
    public double LightningTimer { get; private set; } = 4.5;
    public double GalleryGustTimer { get; private set; }
    public double ActiveGustPulse { get; private set; }

    public IReadOnlyDictionary<int, bool> LightStates => lightStates;
    public List<VillaGhostState> Ghosts { get; } = new();
    public List<VillaEvent> Events { get; } = new();

    private readonly Dictionary<int, bool> lightStates = new();
    private readonly List<VillaRoomLightDef> activeLightBuffer = new(16);
    private readonly VillaRoomLightDef[] galleryCandleDefs;
    private bool pendingComputeDark;
    private bool pendingForceUncached;

    public int GalleryCandlesRemaining
    {
        get
        {
            int n = 0;
            for (int i = 0; i < galleryCandleDefs.Length; i++)
                if (IsLightOn(galleryCandleDefs[i].Id)) n++;
            return n;
        }
    }

    public bool IsGalleryCandleLit(int index) =>
        index >= 0 && index < galleryCandleDefs.Length && IsLightOn(galleryCandleDefs[index].Id);

    public bool IsLightOn(int lightId) => lightStates.TryGetValue(lightId, out bool on) && on;

    public bool SetLightOn(int lightId, bool on)
    {
        var def = Layout.RoomLights.FirstOrDefault(l => l.Id == lightId);
        if (def == null || !def.IsSwitchable) return false;
        if (lightStates.TryGetValue(lightId, out bool prev) && prev == on) return true;
        lightStates[lightId] = on;
        Events.Add(new VillaEvent(VillaEventKind.LightToggled, def.Origin, $"{def.Name}:{(on ? "on" : "off")}"));
        return true;
    }

    public bool ToggleLight(int lightId) => SetLightOn(lightId, !IsLightOn(lightId));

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

        foreach (var l in Layout.RoomLights)
            lightStates[l.Id] = l.DefaultOn;

        galleryCandleDefs = Layout.RoomLights
            .Where(l => l.Kind == VillaLightKind.GalleryCandle)
            .OrderBy(l => l.SequenceOrder)
            .ToArray();

        var duelGhosts = new List<DuelGhost>(Layout.GhostSpawns.Count);
        foreach (var spawn in Layout.GhostSpawns)
        {
            var g = VillaLayout.SpawnGhost(spawn, Layout.GetRoom(spawn.Room));
            duelGhosts.Add(g);
            Ghosts.Add(new VillaGhostState(spawn, g));
        }

        var room = new DuelRoom(
            Layout.OuterBoundary,
            Geometry.MovementLevel.Obstacles,
            Layout.HunterStart,
            Layout.GhostSpawns[0].Position,
            Door: Layout.KuesterDoorPos);

        var hooks = new DuelHooks(
            Level: Geometry.MovementLevel,
            ComputeLight: ComputeDuelLight,
            OnGeometryChanged: OnDuelGeometryChanged,
            LargeLevel: true);

        Duel = new DuelSimulation(room, seed, duelGhosts, hooks: hooks);
    }

    /// <summary>Wakes every living ghost across all rooms (for full-load benchmarking and stress tests).</summary>
    public void WakeAllGhosts()
    {
        foreach (var st in Ghosts)
        {
            if (!st.Ghost.Alive) continue;
            st.Awake = true;
            st.Ghost.Knows = Hunter;
            st.Ghost.KnowsAge = 0;
        }
    }

    /// <summary>Advances the Villa by one 60 Hz step, delegating all combat, blade, glare, flash, salt, and ghost rules to <see cref="Duel"/>.</summary>
    public void Step(DuelInput input, bool computeDarkPolygons = false, bool forceUncachedSecondary = false)
    {
        Events.Clear();
        pendingComputeDark = computeDarkPolygons;
        pendingForceUncached = forceUncachedSecondary;

        if (Won || Lost)
        {
            UpdateLighting(Duel.Eye, !Duel.ShutterClosed && !Duel.Sunk);
            return;
        }

        ActiveGustPulse = Math.Max(0, ActiveGustPulse - Dt);
        StepRoomMechanics();

        bool hadWon = Duel.Won;
        Duel.Step(input);

        // Allow a direct blade strike against the intact chandelier chain anchor as well as drawn cuts
        CheckChandelierStrikeTrigger();
        CheckShortcutAndChapelDoor();

        if (!hadWon && Duel.Won)
            Events.Add(new VillaEvent(VillaEventKind.VillaWon, Hunter));
    }

    /// <summary>Computes local dark shadow polygons and borders for 3D rendering on demand.</summary>
    public void RefreshRenderShadows()
    {
        pendingComputeDark = true;
        pendingForceUncached = false;
        UpdateLighting(Duel.Eye, !Duel.ShutterClosed && !Duel.Sunk);
        pendingComputeDark = false;
    }

    public bool IsSolid(DuelGhost g) => Duel.IsSolid(g);

    public void CutChandelier()
    {
        if (!ChandelierIntact) return;
        ChandelierIntact = false;
        lightStates[Layout.ChandelierLightId] = false;
        Geometry.DisableObstacle(Layout.ChandelierAnchorId);
        Events.Add(new VillaEvent(VillaEventKind.ChandelierCut, Layout.ChandelierPos, "Chandelier shattered"));

        // Falling chandelier impacts any ghost beneath it through DuelSimulation.ImpactGhost
        foreach (var st in Ghosts)
        {
            var g = st.Ghost;
            if (!g.Alive) continue;
            if ((g.Position - Layout.ChandelierPos).Length < 2.6)
                Duel.ImpactGhost(g, damage: 35, stunSeconds: 2.2);
            if (st.Spawn.Room == VillaRoomId.EntranceHall)
            {
                st.Awake = true;
                g.Knows = Layout.ChandelierPos;
                g.KnowsAge = 0;
            }
        }
    }

    private LightField ComputeDuelLight(Vector2d eye, bool open)
    {
        UpdateLighting(eye, open);
        return Light.ToDuelLightField(Geometry);
    }

    private void OnDuelGeometryChanged()
    {
        Geometry.SyncFromMovementLevel();
        if (ChandelierIntact)
        {
            var anchor = Geometry.FindObstacle(Layout.ChandelierAnchorId);
            if (anchor == null || !anchor.Active || anchor.Geometry.Polygon.Area < 0.65)
                CutChandelier();
        }
    }

    private void CheckChandelierStrikeTrigger()
    {
        if (!ChandelierIntact) return;
        bool swung = false;
        for (int i = 0; i < Duel.Events.Count; i++)
            if (Duel.Events[i].Kind == DuelEventKind.Swing) { swung = true; break; }
        if (!swung) return;

        var anchor = Geometry.FindObstacle(Layout.ChandelierAnchorId);
        if (anchor == null || !anchor.Active) return;
        var toAnchor = anchor.Geometry.Center - Hunter;
        if (toAnchor.Length <= StrikeReach + 0.55 && toAnchor.Length > 1e-6 &&
            toAnchor.Normalized.Dot(Aim) >= Math.Cos(62.0 * Math.PI / 180.0))
        {
            CutChandelier();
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

        // Wake sleeping ghosts when the hunter enters their room
        for (int i = 0; i < Ghosts.Count; i++)
        {
            var st = Ghosts[i];
            if (!st.Ghost.Alive || st.Awake) continue;
            if (st.Spawn.Room == CurrentRoom)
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

        // Gallery sequential candle-snuffing gusts when player has entered Gallery
        if (VisitedRooms.Contains(VillaRoomId.Gallery) && GalleryCandlesRemaining > 0)
        {
            GalleryGustTimer += Dt;
            if (GalleryGustTimer >= GalleryGustInterval)
            {
                GalleryGustTimer -= GalleryGustInterval;
                ActiveGustPulse = 1.2;
                Events.Add(new VillaEvent(VillaEventKind.GalleryGust, Layout.GetRoom(VillaRoomId.Gallery).Center));
                for (int i = 0; i < galleryCandleDefs.Length; i++)
                {
                    var def = galleryCandleDefs[i];
                    if (IsLightOn(def.Id))
                    {
                        lightStates[def.Id] = false;
                        Events.Add(new VillaEvent(VillaEventKind.CandleSnuffed, def.Origin, $"Candle {i + 1}"));
                        break;
                    }
                }
            }
        }
    }

    private void CheckShortcutAndChapelDoor()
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

        // Door to the Kuester opens once House Chapel guardians are banished (without banishing sleeping ghosts elsewhere)
        if (!Duel.DoorOpen)
        {
            bool chapelAlive = Ghosts.Any(st => st.Spawn.Room == VillaRoomId.HouseChapel && st.Ghost.Alive);
            if (!chapelAlive)
            {
                Duel.OpenDoor(banishRemaining: false);
                Events.Add(new VillaEvent(VillaEventKind.KuesterDoorOpened, Layout.KuesterDoorPos));
            }
        }
    }

    private void UpdateLighting(Vector2d eye, bool open)
    {
        activeLightBuffer.Clear();
        if (LightMode == VillaLightMode.TwoLights)
        {
            foreach (var l in Layout.RoomLights)
            {
                if (!l.AffectsRules || !IsLightOn(l.Id)) continue;
                if (l.Kind == VillaLightKind.Chandelier && !ChandelierIntact) continue;
                if (l.Kind == VillaLightKind.Hearth && !HearthAffectsRules) continue;
                activeLightBuffer.Add(l);
            }
        }

        Light.Update(
            Geometry,
            eye,
            open,
            LightMode,
            activeLightBuffer,
            LightningActive,
            Layout.GetRoom(VillaRoomId.Conservatory).Bounds,
            computeDarkPolygons: pendingComputeDark,
            forceUncachedSecondary: pendingForceUncached);
    }
}
