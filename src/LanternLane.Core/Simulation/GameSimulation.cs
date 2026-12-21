using g3;
using LanternLane.Core.Geometry;
using LanternLane.Core.Snapshots;
using LanternLane.Core.World;

namespace LanternLane.Core.Simulation;

/// <summary>
/// Headless, deterministic simulation for Lantern Lane.
/// Integrates Clipper2 clipped &amp; mirror-reflected light/UV cones, visibility polygons with hiding cutouts,
/// CDT navmesh with live door-bar &amp; crate-push rebuilds, DenseGrid2f wall-damped EMF/cold trail field,
/// wall-damped noise polygons, 6 original ghosts, Clue Notebook deduction, 3 traps, and 3 logic puzzles.
/// </summary>
public enum DifficultyMode
{
    Cozy,
    Detective
}

public sealed class GameSimulation
{
    public const double PlayerRadius = 0.36;
    public const double GhostRadius = 0.40;
    public const double SneakSpeed = 2.05;
    public const double PlayerSpeed = 3.6;
    public const double RunSpeed = 5.0;
    public const double GhostChaseSpeed = 2.65;
    public const double GhostSightRange = 6.2;
    public const double InteractRange = 1.55;
    public const double TrapTriggerRadius = 1.20;
    public const double LighterConeRange = 8.0;
    public const double LighterConeHalfAngle = 28.0 * Math.PI / 180.0;
    public const double TinkererConeRange = 5.4;
    public const double TinkererConeHalfAngle = 36.0 * Math.PI / 180.0;
    public const double ScareFillPerSecond = 0.36;
    public const double ScareDecayPerSecond = 0.14;
    public const double NavClearance = 0.44; // strictly > GhostRadius (0.40) so paths never snag on furniture corners
    public const double BatteryDrainPerSecond = 0.012;
    public const double ChargeRatePerSecond = 0.38;

    private readonly FloorPlan floor;
    private int seed;
    private bool shuffleGhost;
    private string? forcedGhostId;

    private readonly HashSet<string> barredDoorIds = new(StringComparer.Ordinal);
    private readonly List<RectBox> extraObstacles = new();
    private readonly List<Polygon2d> hidingPolys;
    private readonly FlourField flour;
    private readonly TrailField trailField;
    private readonly List<SimEvent> recentEvents = new();

    private readonly List<SaltLineState> saltLines = new();
    private readonly List<MirrorState> mirrors = new();
    private readonly List<CrateState> crates = new();
    private readonly List<BatteryPickupDef> activeBatteries = new();
    private readonly HashSet<string> revealedRunes = new(StringComparer.Ordinal);
    private readonly HashSet<string> collectedBatteries = new(StringComparer.Ordinal);
    private readonly List<string> targetBookOrder = new();
    private readonly List<string> enteredBookOrder = new();
    private readonly HashSet<ClueType> discoveredClues = new();
    private readonly HashSet<ClueType> checkedClues = new();

    private List<Polygon2d> lightOccluders = new();
    private List<Polygon2d> sightOccluders = new();
    private List<Polygon2d> wallOnlyOccluders = new();
    private List<RectBox> solidColliders = new();
    private NavMesh2d navMesh = null!;
    private int navBuildVersion;

    private readonly PlayerState[] players = new PlayerState[2];
    private GhostArchetype ghostArchetype = GhostCatalog.All[0];
    private Vector2d ghostPos;
    private Vector2d ghostForward = Vector2d.AxisX;
    private GhostState ghostState = GhostState.Patrol;
    private bool ghostLit;
    private bool ghostHitByMirror;
    private double mirrorLockTimer;
    private double mirrorLockCooldown;
    private double saltSlowTimer;
    private double wrongTrapCooldown;
    private List<GeneralPolygon2d> ghostVisibility = new();
    private List<Vector2d> ghostPath = new();
    private int patrolIndex;
    private Vector2d? patrolTarget;
    private readonly Dictionary<string, double> roomLastVisited = new(StringComparer.Ordinal);
    private double ghostRepathTimer;
    private Vector2d ghostProgressAnchor;
    private double ghostStuckTimer;
    private Vector2d? noiseTarget;
    private double noiseInvestigateTimer;

    private TrapKind selectedTrap = TrapKind.BellNet;
    private TrapState trapState = TrapState.Carried;
    private Vector2d trapPos;
    private int saltCharges = 3;

    private bool fuseRepaired;
    private bool paintingStraightened;
    private double paintingTiltDeg;
    private bool secretPassageOpen;
    private bool uvLockRevealed;

    private bool musicBoxActive;
    private bool musicBoxCarried = true;
    private Vector2d musicBoxPos;
    private Polygon2d musicBoxNoise = new();

    private RunStatus runStatus = RunStatus.Playing;
    private double scareMeter;
    private int scareResets;
    private double elapsedTime;

    public FloorPlan Floor => floor;
    public NavMesh2d NavMesh => navMesh;
    public TrailField Trail => trailField;
    public int Seed => seed;
    public GhostArchetype GhostType => ghostArchetype;
    public RunStatus Status => runStatus;
    public double ScareMeter => scareMeter;
    public int ScareResets => scareResets;
    public Vector2d GhostPosition => ghostPos;
    public GhostState CurrentGhostState => ghostState;
    public IReadOnlyList<Vector2d> GhostPath => ghostPath;
    public IReadOnlySet<string> BarredDoorIds => barredDoorIds;
    public IReadOnlyList<CrateState> Crates => crates;
    public bool GhostLuredByMusic =>
        musicBoxActive && noiseInvestigateTimer > 0 && noiseTarget.HasValue && noiseTarget.Value.Distance(musicBoxPos) < 0.25;
    public double LastEchoTime { get; private set; } = -100.0;
    public bool IsMirrorLocked => mirrorLockTimer > 0.0;
    public IReadOnlyList<SaltLineState> SaltLines => saltLines;
    public IReadOnlySet<ClueType> DiscoveredClues => discoveredClues;
    public IReadOnlySet<ClueType> CheckedClues => checkedClues;
    public TrapKind SelectedTrap => selectedTrap;

    private long eventSequence;
    public long EventSequence => eventSequence;
    public TrapState CurrentTrapState => trapState;

    private readonly Dictionary<string, double> frozenDoorTimers = new(StringComparer.Ordinal);
    private double freezeCooldown = 5.0;
    public IReadOnlySet<string> FrozenDoorIds => new HashSet<string>(frozenDoorTimers.Keys, StringComparer.Ordinal);

    private bool buddyFollowEnabled;
    private int buddyFollowLeaderId;
    public bool BuddyFollowEnabled => buddyFollowEnabled;
    public int BuddyFollowLeaderId => buddyFollowLeaderId;

    private readonly HashSet<ClueType> ruledOutClues = new();
    private readonly HashSet<ClueType> announcedClues = new();
    public IReadOnlySet<ClueType> RuledOutClues => ruledOutClues;

    private DifficultyMode difficulty = DifficultyMode.Cozy;
    public DifficultyMode Difficulty => difficulty;

    public void SetDifficulty(DifficultyMode mode)
    {
        difficulty = mode;
    }

    private const double GhostSightHalfAngleRad = 82.5 * Math.PI / 180.0; // 165° forward cone
    private const double GhostProximitySightRadius = 1.8;

    private GameLanguage language = GameLanguage.En;
    public GameLanguage Language => language;

    public void SetBuddyFollow(bool enabled, int leaderId = 0)
    {
        buddyFollowEnabled = enabled;
        buddyFollowLeaderId = leaderId == 1 ? 1 : 0;
    }

    public GameSimulation(FloorPlan? floorPlan = null, int seed = 1401, bool shuffleGhost = false, string? forcedGhostId = null)
    {
        floor = floorPlan ?? VillaLayout.CreateLanternLane14();
        this.seed = seed;
        this.shuffleGhost = shuffleGhost;
        this.forcedGhostId = forcedGhostId;
        hidingPolys = floor.CollectHidingPolygons();
        flour = new FlourField(floor.FlourPatches.Select(p => p.ToPolygonCCW()));
        trailField = new TrailField(floor.Width, floor.Height, cellSize: 0.5);

        Reset(seed, shuffleGhost, forcedGhostId);
    }

    public void SetLanguage(GameLanguage lang)
    {
        language = lang;
        foreach (var p in players)
            p.NearbyPrompt = ComputePrompt(p);
        if (recentEvents.Count > 0 && recentEvents[^1].Kind == "info")
        {
            recentEvents[^1] = recentEvents[^1] with
            {
                Message = T(
                    "Explore 8 rooms — find clues & pick the right trap!",
                    "Erkunde 8 Räume — finde 3 Beweise & wähle die richtige Falle!")
            };
        }
    }

    private string T(string en, string de) => language == GameLanguage.De ? de : en;

    public void Reset(int? newSeed = null, bool? shuffle = null, string? ghostId = null)
    {
        if (newSeed.HasValue) seed = newSeed.Value;
        if (shuffle.HasValue) shuffleGhost = shuffle.Value;
        if (ghostId != null) forcedGhostId = ghostId;

        var rng = new Random(seed);

        barredDoorIds.Clear();
        frozenDoorTimers.Clear();
        freezeCooldown = 5.0;
        extraObstacles.Clear();
        recentEvents.Clear();
        saltLines.Clear();
        mirrors.Clear();
        crates.Clear();
        revealedRunes.Clear();
        collectedBatteries.Clear();
        enteredBookOrder.Clear();
        targetBookOrder.Clear();
        discoveredClues.Clear();
        checkedClues.Clear();
        ruledOutClues.Clear();
        announcedClues.Clear();
        flour.Reset();
        trailField.Reset();
        LastEchoTime = -100.0;
        roomLastVisited.Clear();
        patrolTarget = null;

        // Pick ghost archetype deterministically (shuffle runs pick across all 6!).
        if (!string.IsNullOrEmpty(forcedGhostId))
            ghostArchetype = GhostCatalog.ById(forcedGhostId);
        else if (shuffleGhost)
            ghostArchetype = GhostCatalog.All[rng.Next(GhostCatalog.All.Count)];
        else
            ghostArchetype = GhostCatalog.ById("dustwick");

        // Secret bookcase door and UV-locked doors start closed until solved/revealed!
        if (!string.IsNullOrEmpty(floor.SecretDoorId))
            barredDoorIds.Add(floor.SecretDoorId);
        foreach (var d in floor.Doors)
        {
            if (d.RequiresUvUnlock)
                barredDoorIds.Add(d.Id);
        }

        // Initialize mirrors (seeded angle variety on shuffled runs; exact defaults for deterministic tests)
        foreach (var m in floor.Mirrors)
        {
            double angle = shuffleGhost
                ? m.InitialAngleRad + rng.Next(-2, 3) * (Math.PI / 6.0)
                : m.InitialAngleRad;
            mirrors.Add(new MirrorState(m.Id, m.Label, m.Center, m.HalfWidth, angle));
        }

        // Initialize spare batteries (pick 3 from expanded safe pool on shuffled runs)
        activeBatteries.Clear();
        if (shuffleGhost && floor.Batteries.Count >= 3 && floor.Width >= 32)
        {
            var pool = floor.Batteries.ToList();
            pool.Add(new BatteryPickupDef("bat_cons", new Vector2d(14.2, 8.2)));
            pool.Add(new BatteryPickupDef("bat_study", new Vector2d(28.5, 10.6)));
            for (int i = pool.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (pool[i], pool[j]) = (pool[j], pool[i]);
            }
            activeBatteries.AddRange(pool.Take(3));
        }
        else
        {
            activeBatteries.AddRange(floor.Batteries);
        }

        // Initialize pushable crates
        foreach (var c in floor.Crates)
            crates.Add(new CrateState(c.Id, c.Width, c.Height, c.InitialCenter));

        // Shuffle book order deterministically
        targetBookOrder.AddRange(floor.Books.Select(b => b.ColorName));
        for (int i = targetBookOrder.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (targetBookOrder[i], targetBookOrder[j]) = (targetBookOrder[j], targetBookOrder[i]);
        }

        fuseRepaired = floor.FuseBoxPosition == null;
        paintingStraightened = floor.CrookedPainting == null;
        paintingTiltDeg = floor.CrookedPainting?.InitialTiltDeg ?? 0.0;
        secretPassageOpen = string.IsNullOrEmpty(floor.SecretDoorId);
        uvLockRevealed = false;

        saltCharges = 3;
        musicBoxActive = false;
        musicBoxCarried = true;
        musicBoxPos = floor.MusicBoxSpawn ?? floor.TinkererSpawn;
        musicBoxNoise = new Polygon2d();

        elapsedTime = 0.0;
        scareMeter = 0.0;
        scareResets = 0;
        saltSlowTimer = 0.0;
        mirrorLockTimer = 0.0;
        mirrorLockCooldown = 0.0;
        ghostHitByMirror = false;
        wrongTrapCooldown = 0.0;
        noiseTarget = null;
        noiseInvestigateTimer = 0.0;
        runStatus = RunStatus.Playing;

        players[0] = new PlayerState
        {
            Id = 0,
            Role = PlayerRole.Lighter,
            Name = GameText.PlayerName(PlayerRole.Lighter, language),
            Position = floor.LighterSpawn,
            Aim = new Vector2d(-0.6, 0.8).Normalized,
            FlashlightOn = true,
            LampMode = LampMode.Flashlight,
            Battery = 1.0
        };

        players[1] = new PlayerState
        {
            Id = 1,
            Role = PlayerRole.Tinkerer,
            Name = GameText.PlayerName(PlayerRole.Tinkerer, language),
            Position = floor.TinkererSpawn,
            Aim = new Vector2d(0.3, 0.95).Normalized,
            FlashlightOn = true,
            LampMode = LampMode.Flashlight,
            Battery = 1.0
        };

        if (shuffleGhost && floor.PatrolWaypoints.Count > 1)
        {
            List<int> safeStarts = Enumerable.Range(0, floor.PatrolWaypoints.Count)
                .Where(idx => !floor.SafeZone.Contains(floor.PatrolWaypoints[idx]))
                .ToList();
            int startIdx = safeStarts.Count > 0 ? safeStarts[rng.Next(safeStarts.Count)] : rng.Next(floor.PatrolWaypoints.Count);
            ghostPos = floor.PatrolWaypoints[startIdx];
            patrolIndex = (startIdx + 1) % floor.PatrolWaypoints.Count;
        }
        else
        {
            ghostPos = floor.GhostSpawn;
            patrolIndex = 1 % Math.Max(1, floor.PatrolWaypoints.Count);
        }
        ghostForward = Vector2d.AxisX;
        ghostState = GhostState.Patrol;
        ghostLit = false;
        ghostRepathTimer = 0.0;
        ghostProgressAnchor = ghostPos;
        ghostStuckTimer = 0.0;

        selectedTrap = TrapKind.BellNet;
        trapState = TrapState.Carried;
        trapPos = players[1].Position;

        RebuildGeometry(initialBuild: true);
        trailField.Update(ghostPos, 0.0, ghostStrength: 1.0, GetSecretBeacons());
        RecomputeVisibilityAndLight();
        ComputeGhostPathToCurrentPatrol();
        PushEvent("info", T(
            "Explore 8 rooms — find clues & pick the right trap!",
            "Erkunde 8 Räume — finde 3 Beweise & wähle die richtige Falle!"), floor.SafeZone.Center);
    }

    public void SetDoorBarred(string doorId, bool barred)
    {
        bool changed = barred ? barredDoorIds.Add(doorId) : barredDoorIds.Remove(doorId);
        if (!changed) return;

        RebuildGeometry(initialBuild: false);
        string label = DoorLabel(doorId);
        PushEvent("door", barred
            ? T($"Barred {label} — the ghost has to go around!", $"{label} verriegelt — der Geist muss außenrum!")
            : T($"Unbarred {label}.", $"{label} entriegelt."), GetDoorCenter(doorId));
        if (ghostState != GhostState.Trapped)
            ComputeGhostPathToCurrentPatrol();
    }

    public bool ToggleDoorBarred(string doorId)
    {
        bool next = !barredDoorIds.Contains(doorId);
        SetDoorBarred(doorId, next);
        return next;
    }

    public void AddBlockingObstacle(RectBox box)
    {
        extraObstacles.Add(box);
        RebuildGeometry(initialBuild: false);
        if (ghostState != GhostState.Trapped)
            ComputeGhostPathToCurrentPatrol();
    }

    public bool TryPushCrate(string crateId, Vector2d direction) =>
        TryMoveCrate(crateId, direction, T("Crate pushed — path blocked!", "Kiste verschoben — Weg blockiert!"));

    public bool TryPullCrate(string crateId, Vector2d direction) =>
        TryMoveCrate(crateId, direction, T("Crate pulled back.", "Kiste zurückgezogen."));

    private bool TryMoveCrate(string crateId, Vector2d direction, string eventMsg)
    {
        int idx = crates.FindIndex(c => c.Id == crateId);
        if (idx < 0 || direction.LengthSquared < 1e-8) return false;

        CrateState cur = crates[idx];
        Vector2d step = Math.Abs(direction.x) >= Math.Abs(direction.y)
            ? new Vector2d(direction.x >= 0 ? 0.65 : -0.65, 0)
            : new Vector2d(0, direction.y >= 0 ? 0.65 : -0.65);

        Vector2d nextCenter = cur.Center + step;
        double hw = cur.Width * 0.5;
        double hh = cur.Height * 0.5;
        if (nextCenter.x - hw < floor.WalkableBounds.MinX + 0.05 ||
            nextCenter.x + hw > floor.WalkableBounds.MaxX - 0.05 ||
            nextCenter.y - hh < floor.WalkableBounds.MinY + 0.05 ||
            nextCenter.y + hh > floor.WalkableBounds.MaxY - 0.05)
            return false;

        var candidate = new RectBox(nextCenter.x - hw, nextCenter.y - hh, nextCenter.x + hw, nextCenter.y + hh);
        foreach (var w in floor.Walls)
            if (BoxesOverlap(candidate, w.Bounds)) return false;
        foreach (var d in floor.Doors)
            if (barredDoorIds.Contains(d.Id) && BoxesOverlap(candidate, d.Bounds)) return false;
        foreach (var f in floor.Furniture)
            if (f.BlocksNav && BoxesOverlap(candidate, f.Bounds)) return false;
        foreach (var hs in floor.HidingSpots)
        {
            var exitBox = new RectBox(hs.ExitPoint.x - 0.35, hs.ExitPoint.y - 0.35, hs.ExitPoint.x + 0.35, hs.ExitPoint.y + 0.35);
            if (BoxesOverlap(candidate, exitBox)) return false;
        }
        var ghostBox = new RectBox(ghostPos.x - GhostRadius, ghostPos.y - GhostRadius, ghostPos.x + GhostRadius, ghostPos.y + GhostRadius);
        if (BoxesOverlap(candidate, ghostBox)) return false;
        for (int i = 0; i < players.Length; i++)
        {
            if (players[i].IsHidden) continue;
            var pBox = new RectBox(players[i].Position.x - PlayerRadius, players[i].Position.y - PlayerRadius,
                players[i].Position.x + PlayerRadius, players[i].Position.y + PlayerRadius);
            if (BoxesOverlap(candidate, pBox)) return false;
        }
        for (int i = 0; i < crates.Count; i++)
            if (i != idx && BoxesOverlap(candidate, crates[i].Bounds)) return false;

        crates[idx] = cur with { Center = nextCenter };
        RebuildGeometry(initialBuild: false);
        PushEvent("crate", eventMsg, nextCenter);
        if (ghostState != GhostState.Trapped)
            ComputeGhostPathToCurrentPatrol();
        return true;
    }

    public void RotateMirror(string mirrorId, double deltaRad = Math.PI / 6.0)
    {
        int idx = mirrors.FindIndex(m => m.Id == mirrorId);
        if (idx < 0) return;
        MirrorState m = mirrors[idx];
        mirrors[idx] = m with { AngleRad = m.AngleRad + deltaRad };
        RecomputeVisibilityAndLight();
        string label = GameText.MirrorLabel(m.Id, m.Label, language);
        PushEvent("mirror", T($"Rotated {label}.", $"{label} gedreht."), m.Center);
    }

    public void DropSaltLine(Vector2d pos, Vector2d forward)
    {
        if (saltCharges <= 0) return;
        saltCharges--;
        saltLines.Add(new SaltLineState(pos, GeometryHelpers.NormalizeOrFallback(forward, Vector2d.AxisY), Disturbed: false));
        PushEvent("salt", T($"Salt line placed ({saltCharges} left).", $"Salzlinie gestreut (noch {saltCharges})."), pos);
    }

    public void SelectTrap(TrapKind kind)
    {
        if (trapState == TrapState.Armed)
        {
            PushEvent("trap", T(
                "Pick up the armed trap first to switch it!",
                "Hebe die Falle erst auf, um sie zu wechseln!"), trapPos);
            return;
        }
        selectedTrap = kind;
        string name = GhostCatalog.TrapDisplayName(kind, language);
        PushEvent("trap", T($"Selected {name}.", $"{name} gewählt."), trapPos);
    }

    public void CycleTrap()
    {
        int next = ((int)selectedTrap + 1) % GhostCatalog.AllTraps.Count;
        SelectTrap(GhostCatalog.AllTraps[next]);
    }

    /// <summary>
    /// Cycles a clue chip through 3 deduction states: unknown -> confirmed (checked) -> ruled out -> unknown.
    /// </summary>
    public void ToggleNotebookClue(ClueType clue)
    {
        if (checkedClues.Remove(clue))
        {
            ruledOutClues.Add(clue);
        }
        else if (ruledOutClues.Remove(clue))
        {
            // Back to unknown
        }
        else
        {
            checkedClues.Add(clue);
        }
    }

    public void SetMusicBox(bool active, Vector2d pos)
    {
        musicBoxActive = active;
        musicBoxCarried = !active;
        musicBoxPos = pos;
        if (active) ghostRepathTimer = 0.0;
        musicBoxNoise = active
            ? NoiseField.BuildNoisePolygon(pos, NoiseField.MusicBoxRadius, wallOnlyOccluders)
            : new Polygon2d();
        PushEvent("music", active
            ? T("Music box wound — luring the ghost!", "Spieluhr aufgezogen — lockt den Geist an!")
            : T("Music box picked up.", "Spieluhr aufgehoben."), pos);
    }

    public bool TryPressBook(string colorName)
    {
        if (secretPassageOpen || targetBookOrder.Count == 0) return false;

        int expectedIdx = enteredBookOrder.Count;
        if (expectedIdx < targetBookOrder.Count &&
            string.Equals(targetBookOrder[expectedIdx], colorName, StringComparison.OrdinalIgnoreCase))
        {
            enteredBookOrder.Add(colorName);
            if (enteredBookOrder.Count == targetBookOrder.Count)
            {
                secretPassageOpen = true;
                if (!string.IsNullOrEmpty(floor.SecretDoorId))
                    barredDoorIds.Remove(floor.SecretDoorId);
                RebuildGeometry(initialBuild: false);
                PushEvent("puzzle", T("Secret Bookcase Wall slid open!", "Geheime Bücherwand hat sich geöffnet!"), GetDoorCenter(floor.SecretDoorId ?? ""));
            }
            else
            {
                string localizedColor = GameText.BookColor(colorName, language);
                int left = targetBookOrder.Count - enteredBookOrder.Count;
                PushEvent("puzzle", T(
                    $"Correct book ({localizedColor})! {left} left.",
                    $"Richtiges Buch ({localizedColor})! Noch {left}."), players[0].Position);
            }
            return true;
        }

        enteredBookOrder.Clear();
        PushEvent("puzzle", T(
            "Wrong book order — sequence reset! Check Conservatory UV runes.",
            "Falsche Reihenfolge — zurückgesetzt! Prüfe die UV-Runen im Wintergarten."), players[0].Position);
        return false;
    }

    public void RepairFuseBox()
    {
        if (fuseRepaired) return;
        fuseRepaired = true;
        PushEvent("puzzle", T(
            "Fuse repaired! Hallway & Library lights restored.",
            "Sicherung repariert! Flur- & Bibliothekslicht wieder an."), floor.FuseBoxPosition ?? floor.SafeZone.Center);
    }

    public void StraightenPainting()
    {
        if (paintingStraightened) return;
        paintingStraightened = true;
        paintingTiltDeg = 0.0;
        saltCharges++;
        for (int i = 0; i < players.Length; i++)
            players[i].Battery = Math.Min(1.0, players[i].Battery + 0.35);

        ClueType ruledOut = GhostCatalog.AllClues.First(c => !ghostArchetype.HasClue(c));
        checkedClues.Remove(ruledOut);
        ruledOutClues.Add(ruledOut);
        string clueName = GhostCatalog.ClueDisplayName(ruledOut, language);
        PushEvent("puzzle", T(
            $"Diary note + supplies! (+1 Salt, +35% Bat). NOT: {clueName}.",
            $"Tagebuch + Vorrat! (+1 Salz, +35% Akku). KEIN: {clueName}."),
            floor.CrookedPainting?.Position ?? players[0].Position);
    }

    public void PlaceTrap(Vector2d pos)
    {
        trapState = TrapState.Armed;
        trapPos = pos;
        string name = GhostCatalog.TrapDisplayName(selectedTrap, language);
        PushEvent("trap", T($"{name} armed!", $"{name} scharfgestellt!"), pos);
    }

    public void PickupTrap()
    {
        trapState = TrapState.Carried;
        trapPos = players[1].Position;
        string name = GhostCatalog.TrapDisplayName(selectedTrap, language);
        PushEvent("trap", T($"{name} picked up.", $"{name} aufgehoben."), trapPos);
    }

    private void HandleTrapButton(PlayerState p)
    {
        if (p.IsHidden) return;
        if (trapState == TrapState.Armed)
        {
            if (trapPos.Distance(p.Position) <= InteractRange + 0.45)
                PickupTrap();
            else
                PushEvent("hint", T("Walk to the armed trap to pick it up.", "Geh zur Falle, um sie aufzuheben."), p.Position);
            return;
        }
        if (trapState == TrapState.Carried)
        {
            if (floor.SafeZone.Contains(p.Position))
                PushEvent("hint", T("Place the trap outside the safe hallway!", "Stelle die Falle außerhalb der sicheren Halle auf!"), p.Position);
            else
                PlaceTrap(p.Position);
        }
    }

    public void SetPlayerPoseForScenario(int playerId, Vector2d pos, Vector2d aim, bool flashlightOn, bool hidden = false, string? spotId = null, LampMode mode = LampMode.Flashlight)
    {
        PlayerState p = players[playerId];
        p.Position = pos;
        p.Aim = GeometryHelpers.NormalizeOrFallback(aim, p.Aim);
        p.FlashlightOn = flashlightOn;
        p.LampMode = mode;
        p.IsHidden = hidden;
        p.HiddenInSpotId = hidden ? spotId : null;
        RecomputeVisibilityAndLight();
    }

    public void SetGhostPoseForScenario(Vector2d pos, Vector2d forward)
    {
        ghostPos = pos;
        ghostProgressAnchor = pos;
        ghostStuckTimer = 0.0;
        ghostForward = GeometryHelpers.NormalizeOrFallback(forward, ghostForward);
        trailField.DepositTrail(ghostPos, 1.0);
        trailField.Update(ghostPos, 0.0, 1.0, GetSecretBeacons());
        RecomputeVisibilityAndLight();
        ComputeGhostPathToCurrentPatrol();
        ghostRepathTimer = 0.0;
    }

    public void Step(double dt, PlayerInput p0Input, PlayerInput p1Input)
    {
        if (dt <= 0 || !double.IsFinite(dt))
            return;

        elapsedTime += dt;
        TrimEvents();
        if (saltSlowTimer > 0) saltSlowTimer = Math.Max(0, saltSlowTimer - dt);
        if (wrongTrapCooldown > 0) wrongTrapCooldown = Math.Max(0, wrongTrapCooldown - dt);

        if (runStatus == RunStatus.Caught)
        {
            RecomputeVisibilityAndLight();
            return;
        }

        if (buddyFollowEnabled)
        {
            if (buddyFollowLeaderId == 0)
                p1Input = ApplyBuddyFollow(players[1], players[0], p1Input);
            else
                p0Input = ApplyBuddyFollow(players[0], players[1], p0Input);
        }

        UpdatePlayer(players[0], p0Input, dt);
        UpdatePlayer(players[1], p1Input, dt);

        if (trapState == TrapState.Carried)
            trapPos = players[1].Position;
        if (musicBoxCarried)
            musicBoxPos = players[1].Position;
        else if (musicBoxActive)
            musicBoxNoise = NoiseField.BuildNoisePolygon(musicBoxPos, NoiseField.MusicBoxRadius, wallOnlyOccluders);

        UpdateGhost(dt);
        UpdateFrozenDoors(dt);
        RecomputeVisibilityAndLight();

        // Update DenseGrid2f wall-damped trail field (EMF + cold zones!).
        // Both EmfSpike and FreezingBreath ghosts deposit full strength; SampleEmfLevel still caps non-EMF-5 ghosts at 4.
        double trailStrength = ghostArchetype.HasClue(ClueType.EmfSpike) || ghostArchetype.HasClue(ClueType.FreezingBreath)
            ? 1.05
            : 0.72;
        trailField.Update(ghostPos, dt, trailStrength, GetSecretBeacons());

        // Check player EMF, freezing temperature/breath puffs, and UV runes.
        for (int i = 0; i < players.Length; i++)
        {
            PlayerState p = players[i];
            p.EmfLevel = trailField.SampleEmfLevel(p.Position, ghostArchetype.HasClue(ClueType.EmfSpike));
            p.TemperatureC = trailField.SampleTemperatureC(p.Position, ghostArchetype.HasClue(ClueType.FreezingBreath));
            p.BreathVisible = p.TemperatureC <= 2.5;

            if (p.EmfLevel >= 5 && ghostArchetype.HasClue(ClueType.EmfSpike))
                DiscoverClue(ClueType.EmfSpike, GameText.ClueDiscovered(ClueType.EmfSpike, "EMF spiked to Level 5!", language));
            if (p.TemperatureC <= 0.5 && ghostArchetype.HasClue(ClueType.FreezingBreath))
                DiscoverClue(ClueType.FreezingBreath, GameText.ClueDiscovered(ClueType.FreezingBreath, "Freezing breath spotted!", language));
        }

        // Check flour footprints (only FlourTrail ghosts leave visible footprints!).
        if (ghostArchetype.HasClue(ClueType.FlourTrail))
        {
            var cones = new List<IReadOnlyList<GeneralPolygon2d>>
            {
                players[0].LightCone, players[0].ReflectedCones,
                players[1].LightCone, players[1].ReflectedCones
            };
            int beforePrints = flour.Footprints.Count(f => f.Discovered);
            flour.UpdateGhost(ghostPos, ghostForward, dt, cones);
            int afterPrints = flour.Footprints.Count(f => f.Discovered);
            if (afterPrints > beforePrints)
            {
                if (beforePrints == 0)
                    PushEvent("clue", T("Flour footprints lit! Follow the trail.", "Mehlspuren angeleuchtet! Folgt der Spur."), ghostPos);
                DiscoverClue(ClueType.FlourTrail, GameText.ClueDiscovered(ClueType.FlourTrail, "Flour footprints recorded in Notebook!", language));
            }
        }

        // Check UV runes & UV-locked door reveal (primary or reflected UV beam!).
        if (players[0].FlashlightOn && !players[0].IsHidden && players[0].LampMode == LampMode.UvLamp)
        {
            foreach (var rune in floor.UvRunes)
            {
                // Attic glyph is a ghost-specific UV clue; house puzzle runes (rune_cons, rune_study) stay solvable.
                if (rune.Id == "rune_attic" && !ghostArchetype.HasClue(ClueType.UvRunes))
                    continue;
                bool lit = LightConeBuilder.IsPointLit(players[0].LightCone, rune.Position) ||
                           LightConeBuilder.IsPointLit(players[0].ReflectedCones, rune.Position);
                if (lit && revealedRunes.Add(rune.Id))
                {
                    if (rune.Id == "rune_study")
                        uvLockRevealed = true;
                    string sym = GameText.RuneSymbol(rune.Id, rune.Symbol, targetBookOrder, language);
                    string hint = GameText.RuneHint(rune.Id, rune.HintText, targetBookOrder, language);
                    if (ghostArchetype.HasClue(ClueType.UvRunes))
                    {
                        PushEvent("uv", T($"UV revealed: {hint} ({sym})", $"UV entdeckt: {hint} ({sym})"), rune.Position);
                        DiscoverClue(ClueType.UvRunes, GameText.ClueDiscovered(ClueType.UvRunes, "UV Runes discovered!", language));
                    }
                    else
                    {
                        PushEvent("puzzle", T($"House rune: {hint} ({sym})", $"Haus-Rune: {hint} ({sym})"), rune.Position);
                    }
                }
            }
        }

        // Check Salt line crossing (slows every ghost briefly; only FlourTrail ghosts leave disturbed clue!).
        for (int s = 0; s < saltLines.Count; s++)
        {
            SaltLineState sl = saltLines[s];
            if (!sl.Disturbed && sl.Position.Distance(ghostPos) <= 0.72)
            {
                saltLines[s] = sl with { Disturbed = true };
                saltSlowTimer = 2.2;
                if (ghostArchetype.HasClue(ClueType.FlourTrail))
                {
                    PushEvent("salt", T("The ghost left prints in the salt!", "Der Geist hat Spuren im Salz hinterlassen!"), sl.Position);
                    DiscoverClue(ClueType.FlourTrail, GameText.ClueDiscovered(ClueType.FlourTrail, "Salt trail disturbed!", language));
                }
                else
                {
                    PushEvent("salt", T("Salt slowed the ghost briefly (no prints).", "Salz bremst den Geist kurz (keine Spuren)."), sl.Position);
                }
            }
        }

        // Check ghost visibility against both players (excluding safe zone & hiding spots).
        bool anySeen = false;
        double flickerRange = ghostArchetype.Id == "emberwisp" ? 5.2 : 3.6;
        for (int i = 0; i < players.Length; i++)
        {
            PlayerState p = players[i];
            bool inSafe = floor.SafeZone.Contains(p.Position);
            bool seen = !inSafe && !p.IsHidden && GeometryHelpers.Contains(ghostVisibility, p.Position);
            p.SeenByGhost = seen;
            anySeen |= seen;

            // Flashlights flicker when the ghost is close or chasing (Emberwisp flickers from farther away!).
            double dist = p.Position.Distance(ghostPos);
            p.IsFlickering = p.FlashlightOn && !p.IsHidden && (seen || dist < flickerRange);
        }

        // Determine ghost AI state (spotted vs flee light vs investigate noise vs salt slow).
        if (saltSlowTimer > 0)
            ghostState = GhostState.SlowedBySalt;
        else if (ghostArchetype.LightShy && ghostLit && !anySeen)
            ghostState = GhostState.FleeLight;
        else if (anySeen)
            ghostState = GhostState.Spotted;
        else if (noiseInvestigateTimer > 0)
            ghostState = GhostState.InvestigateNoise;
        else
            ghostState = GhostState.Patrol;

        if (anySeen)
        {
            double scareMult = difficulty == DifficultyMode.Detective ? 1.45 : 1.0;
            scareMeter = Math.Min(1.0, scareMeter + ScareFillPerSecond * scareMult * dt);
            if (scareMeter >= 1.0)
                TriggerScareReset();
        }
        else
        {
            scareMeter = Math.Max(0.0, scareMeter - ScareDecayPerSecond * dt);
        }

        // Check trap capture! Matching trap catches the ghost; wrong trap shakes & notifies players.
        if (trapState == TrapState.Armed && ghostPos.Distance(trapPos) <= TrapTriggerRadius)
        {
            if (selectedTrap == ghostArchetype.MatchingTrap)
            {
                trapState = TrapState.Triggered;
                ghostState = GhostState.Trapped;
                runStatus = RunStatus.Caught;
                ghostPath.Clear();
                foreach (var p in players)
                    p.SeenByGhost = false;
                string gName = GhostCatalog.GhostDisplayName(ghostArchetype, language);
                string tIn = GameText.TrapInPhrase(selectedTrap, language);
                PushEvent("caught", T($"{gName} is caught {tIn}!", $"{gName} sitzt {tIn}!"), trapPos);
            }
            else if (wrongTrapCooldown <= 0.0)
            {
                wrongTrapCooldown = 2.5;
                saltSlowTimer = 0.8;
                PushEvent("trap", T(
                    "The trap rattles — wrong trap for this ghost!",
                    "Die Falle rüttelt — falsche Falle für diesen Geist!"), trapPos);
            }
        }
    }

    private void DiscoverClue(ClueType clue, string message)
    {
        if (difficulty == DifficultyMode.Detective)
        {
            if (announcedClues.Add(clue))
                PushEvent("clue", message, ghostPos);
            return;
        }

        if (discoveredClues.Add(clue))
        {
            ruledOutClues.Remove(clue);
            checkedClues.Add(clue);
            PushEvent("clue", message, ghostPos);
        }
    }

    private void TriggerScareReset()
    {
        scareMeter = 0.0;
        scareResets++;
        ghostState = GhostState.Patrol;
        noiseTarget = null;
        noiseInvestigateTimer = 0.0;

        players[0].Position = floor.LighterSpawn;
        players[0].IsHidden = false;
        players[0].HiddenInSpotId = null;
        players[0].SeenByGhost = false;

        players[1].Position = floor.TinkererSpawn;
        players[1].IsHidden = false;
        players[1].HiddenInSpotId = null;
        players[1].SeenByGhost = false;

        PushEvent("scare", T(
            "Too spooky! Back to the Hallway — clues kept.",
            "Zu gruselig! Zurück im Flur — Beweise behalten."), floor.SafeZone.Center);
        ComputeGhostPathToCurrentPatrol();
    }

    private void UpdatePlayer(PlayerState p, PlayerInput input, double dt)
    {
        if (input.ToggleFlashlightPressed)
            p.FlashlightOn = !p.FlashlightOn;

        if (input.ToggleUvPressed && p.Role == PlayerRole.Lighter)
        {
            p.LampMode = p.LampMode == LampMode.Flashlight ? LampMode.UvLamp : LampMode.Flashlight;
            PushEvent("uv", p.LampMode == LampMode.UvLamp
                ? T("UV Lamp active — sweep for hidden runes!", "UV-Lampe an — suche geheime Runen!")
                : T("Warm Flashlight active.", "Taschenlampe an."), p.Position);
        }

        if (input.CycleTrapPressed && p.Role == PlayerRole.Tinkerer)
            CycleTrap();

        if (input.DropSaltPressed && p.Role == PlayerRole.Tinkerer)
            DropSaltLine(p.Position, p.Aim);

        if (input.ToggleMusicBoxPressed && p.Role == PlayerRole.Tinkerer)
            SetMusicBox(!musicBoxActive, p.Position);

        if (input.TrapPressed && p.Role == PlayerRole.Tinkerer)
            HandleTrapButton(p);

        // Battery drain & safe charger recharge
        bool onCharger = floor.ChargingStation.HasValue && p.Position.Distance(floor.ChargingStation.Value) <= 1.65;
        if (onCharger)
            p.Battery = Math.Min(1.0, p.Battery + ChargeRatePerSecond * dt);
        else if (p.FlashlightOn && !p.IsHidden)
            p.Battery = Math.Max(0.15, p.Battery - BatteryDrainPerSecond * ghostArchetype.BatteryDrainFactor * dt);

        // Collect spare batteries
        foreach (var bat in activeBatteries)
        {
            if (!collectedBatteries.Contains(bat.Id) && p.Position.Distance(bat.Position) <= 0.95)
            {
                collectedBatteries.Add(bat.Id);
                p.Battery = 1.0;
                string pName = GameText.PlayerName(p.Role, language);
                PushEvent("battery", T($"{pName} grabbed a spare battery (100%).", $"{pName} hat eine Ersatzbatterie gefunden (100%)."), bat.Position);
            }
        }

        if (input.Aim.LengthSquared > 0.04)
            p.Aim = GeometryHelpers.NormalizeOrFallback(input.Aim, p.Aim);

        p.IsSneaking = input.SneakHeld;
        p.IsRunning = input.RunHeld && !input.SneakHeld && input.Move.LengthSquared > 0.01;
        double speed = p.IsSneaking ? SneakSpeed : p.IsRunning ? RunSpeed : PlayerSpeed;

        if (!p.IsHidden && input.Move.LengthSquared > 0.0001)
        {
            Vector2d move = input.Move;
            if (move.LengthSquared > 1.0)
                move = move.Normalized;
            if (input.Aim.LengthSquared <= 0.04)
                p.Aim = move.Normalized;

            Vector2d next = p.Position + move * (speed * dt);
            next = ResolveEntityCollisions(next, PlayerRadius);
            p.Position = next;
        }

        // Build noise polygon for this player
        double noiseR = p.IsHidden ? 0.0
            : p.IsRunning ? NoiseField.RunRadius
            : p.IsSneaking ? NoiseField.SneakRadius
            : input.Move.LengthSquared > 0.01 ? NoiseField.WalkRadius
            : 0.0;
        p.NoisePolygon = noiseR > 0
            ? NoiseField.BuildNoisePolygon(p.Position, noiseR, wallOnlyOccluders, rayCount: 36)
            : new Polygon2d();

        p.NearbyPrompt = ComputePrompt(p);

        if (input.InteractPressed)
            HandleInteract(p);
    }

    private string? ComputePrompt(PlayerState p)
    {
        if (p.IsHidden)
            return T("[E/A] Leave hiding spot", "[E/A] Versteck verlassen");

        // Let Tinkerer always pick up an armed trap right underfoot even near a doorway or crate.
        if (p.Role == PlayerRole.Tinkerer && trapState == TrapState.Armed && trapPos.Distance(p.Position) <= 1.15)
        {
            string trapName = GhostCatalog.TrapDisplayName(selectedTrap, language);
            return T($"[Enter/A] Pick up {trapName}", $"[Enter/A] Aufheben: {trapName}");
        }

        foreach (var spot in floor.HidingSpots)
            if (spot.Bounds.Center.Distance(p.Position) <= InteractRange + 0.35)
            {
                string label = GameText.HidingSpotLabel(spot.Id, spot.Label, language);
                return T($"[E/A] Hide in {label}", $"[E/A] Verstecken: {label}");
            }

        foreach (var m in mirrors)
            if (m.Center.Distance(p.Position) <= InteractRange)
            {
                string label = GameText.MirrorLabel(m.Id, m.Label, language);
                return T($"[E/A] Rotate {label}", $"[E/A] Drehen: {label}");
            }

        if (floor.CrookedPainting != null && !paintingStraightened &&
            floor.CrookedPainting.Position.Distance(p.Position) <= InteractRange)
        {
            string label = GameText.PaintingLabel(floor.CrookedPainting.Label, language);
            return T($"[E/A] Straighten {label}", $"[E/A] Geraderücken: {label}");
        }

        if (floor.FuseBoxPosition.HasValue && !fuseRepaired &&
            floor.FuseBoxPosition.Value.Distance(p.Position) <= InteractRange)
            return T("[E/A] Repair Fuse Cable", "[E/A] Sicherungskabel reparieren");

        if (!secretPassageOpen)
        {
            foreach (var b in floor.Books)
                if (b.Position.Distance(p.Position) <= InteractRange)
                {
                    string color = GameText.BookColor(b.ColorName, language);
                    return T($"[E/A] Press {color} Book", $"[E/A] Buch drücken: {color}");
                }
        }

        foreach (var c in crates)
            if (c.Center.Distance(p.Position) <= InteractRange + 0.25)
                return T("[E/A] Push Crate", "[E/A] Kiste schieben");

        foreach (var door in floor.Doors)
        {
            if (door.IsSecret || !door.Barrable) continue;
            if (door.InteractPoint.Distance(p.Position) <= InteractRange)
            {
                if (door.RequiresUvUnlock && !uvLockRevealed && barredDoorIds.Contains(door.Id))
                    return T("Needs Lighter's UV beam!", "Braucht UV-Licht vom Leuchter!");
                string label = GameText.DoorLabel(door.Id, door.Label, language);
                return barredDoorIds.Contains(door.Id)
                    ? T($"[E/A] Unbar {label}", $"[E/A] Entriegeln: {label}")
                    : T($"[E/A] Bar {label}", $"[E/A] Verriegeln: {label}");
            }
        }

        if (p.Role == PlayerRole.Tinkerer)
        {
            string trapName = GhostCatalog.TrapDisplayName(selectedTrap, language);
            if (trapState == TrapState.Armed && trapPos.Distance(p.Position) <= InteractRange)
                return T($"[Enter/A] Pick up {trapName}", $"[Enter/A] Aufheben: {trapName}");
            if (trapState == TrapState.Carried && !floor.SafeZone.Contains(p.Position))
                return T($"[Enter/A] Set {trapName}", $"[Enter/A] Aufstellen: {trapName}");
        }

        return null;
    }

    private void HandleInteract(PlayerState p)
    {
        if (p.IsHidden)
        {
            HidingSpotDef? spot = floor.HidingSpots.FirstOrDefault(s => s.Id == p.HiddenInSpotId);
            p.IsHidden = false;
            p.HiddenInSpotId = null;
            if (spot != null)
                p.Position = spot.ExitPoint;
            return;
        }

        // 0. Tinkerer armed trap underfoot takes priority over adjacent doors/furniture/crates.
        if (p.Role == PlayerRole.Tinkerer && trapState == TrapState.Armed && trapPos.Distance(p.Position) <= 1.15)
        {
            PickupTrap();
            return;
        }

        // 1. Hiding spots
        HidingSpotDef? nearestSpot = floor.HidingSpots
            .Where(s => s.Bounds.Center.Distance(p.Position) <= InteractRange + 0.35)
            .OrderBy(s => s.Bounds.Center.DistanceSquared(p.Position))
            .FirstOrDefault();
        if (nearestSpot != null)
        {
            p.IsHidden = true;
            p.HiddenInSpotId = nearestSpot.Id;
            p.Position = nearestSpot.Bounds.Center;
            p.SeenByGhost = false;
            string pName = GameText.PlayerName(p.Role, language);
            string label = GameText.HidingSpotLabel(nearestSpot.Id, nearestSpot.Label, language);
            PushEvent("hide", T($"{pName} hid in {label}.", $"{pName} versteckt sich ({label})."), nearestSpot.Bounds.Center);
            return;
        }

        // 2. Mirrors
        MirrorState? nearestMirror = mirrors
            .Where(m => m.Center.Distance(p.Position) <= InteractRange)
            .OrderBy(m => m.Center.DistanceSquared(p.Position))
            .FirstOrDefault();
        if (nearestMirror != null)
        {
            RotateMirror(nearestMirror.Id);
            return;
        }

        // 3. Crooked Painting puzzle
        if (floor.CrookedPainting != null && !paintingStraightened &&
            floor.CrookedPainting.Position.Distance(p.Position) <= InteractRange)
        {
            StraightenPainting();
            return;
        }

        // 4. Fuse Cable puzzle
        if (floor.FuseBoxPosition.HasValue && !fuseRepaired &&
            floor.FuseBoxPosition.Value.Distance(p.Position) <= InteractRange)
        {
            RepairFuseBox();
            return;
        }

        // 5. Library Book Order puzzle
        if (!secretPassageOpen)
        {
            BookSwitchDef? book = floor.Books
                .Where(b => b.Position.Distance(p.Position) <= InteractRange)
                .OrderBy(b => b.Position.DistanceSquared(p.Position))
                .FirstOrDefault();
            if (book != null)
            {
                TryPressBook(book.ColorName);
                return;
            }
        }

        // 6. Pushable Crates (live CDT rebuild, auto pull-back if wedged against a wall!)
        CrateState? crate = crates
            .Where(c => c.Center.Distance(p.Position) <= InteractRange + 0.25)
            .OrderBy(c => c.Center.DistanceSquared(p.Position))
            .FirstOrDefault();
        if (crate != null)
        {
            Vector2d pushDir = crate.Center - p.Position;
            if (!TryPushCrate(crate.Id, pushDir.LengthSquared > 1e-6 ? pushDir : p.Aim))
            {
                CrateSpawnDef? def = floor.Crates.FirstOrDefault(cd => cd.Id == crate.Id);
                if (def != null && def.InitialCenter.Distance(crate.Center) > 0.25)
                    TryPullCrate(crate.Id, def.InitialCenter - crate.Center);
            }
            return;
        }

        // 7. Barrable Doors
        DoorDef? nearestDoor = floor.Doors
            .Where(d => !d.IsSecret && d.Barrable && d.InteractPoint.Distance(p.Position) <= InteractRange)
            .OrderBy(d => d.InteractPoint.DistanceSquared(p.Position))
            .FirstOrDefault();
        if (nearestDoor != null)
        {
            if (frozenDoorTimers.ContainsKey(nearestDoor.Id))
            {
                PushEvent("frost", T(
                    "This door is frozen shut! Shine a warm flashlight to melt it.",
                    "Diese Tür ist zugefroren! Leuchte sie mit warmem Licht auf."), nearestDoor.InteractPoint);
                return;
            }
            if (nearestDoor.RequiresUvUnlock && !uvLockRevealed && barredDoorIds.Contains(nearestDoor.Id))
            {
                PushEvent("uv", T(
                    "Shine the UV Lamp on the Hall-Study lock first!",
                    "Leuchte zuerst mit der UV-Lampe auf das Schloss!"), nearestDoor.InteractPoint);
                return;
            }
            ToggleDoorBarred(nearestDoor.Id);
            return;
        }

        // 8. Tinkerer's Trap
        if (p.Role == PlayerRole.Tinkerer)
        {
            if (trapState == TrapState.Armed && trapPos.Distance(p.Position) <= InteractRange)
                PickupTrap();
            else if (trapState == TrapState.Carried && !floor.SafeZone.Contains(p.Position))
                PlaceTrap(p.Position);
        }
    }

    private void UpdateGhost(double dt)
    {
        ghostRepathTimer -= dt;
        if (noiseInvestigateTimer > 0)
            noiseInvestigateTimer = Math.Max(0, noiseInvestigateTimer - dt);

        // Acoustic check: Music Box lure takes top priority over patrol (never inside SafeZone!).
        if (musicBoxActive && !floor.SafeZone.Contains(musicBoxPos) && NoiseField.IsHeard(musicBoxNoise, ghostPos))
        {
            if (noiseInvestigateTimer <= 0.0 || noiseTarget != musicBoxPos)
                ghostRepathTimer = 0.0;
            noiseTarget = musicBoxPos;
            noiseInvestigateTimer = 2.5;
            if (ghostArchetype.HasClue(ClueType.AcousticEcho))
            {
                LastEchoTime = elapsedTime;
                DiscoverClue(ClueType.AcousticEcho, T(
                    "Acoustic Echo heard at the Music Box!",
                    "Akustisches Echo bei der Spieluhr!"));
            }
        }
        else
        {
            for (int i = 0; i < players.Length; i++)
            {
                if (!floor.SafeZone.Contains(players[i].Position) && NoiseField.IsHeard(players[i].NoisePolygon, ghostPos))
                {
                    if (noiseInvestigateTimer <= 0.0)
                        ghostRepathTimer = 0.0;
                    noiseTarget = players[i].Position;
                    noiseInvestigateTimer = ghostArchetype.LovesNoise ? 3.5 : 2.0;
                    if (ghostArchetype.HasClue(ClueType.AcousticEcho))
                    {
                        LastEchoTime = elapsedTime;
                        DiscoverClue(ClueType.AcousticEcho, T(
                            "Acoustic Echo answered the noise!",
                            "Akustisches Echo auf dein Geräusch!"));
                    }
                }
            }
        }

        PlayerState? seenPlayer = players
            .Where(p => p.SeenByGhost && !p.IsHidden && !floor.SafeZone.Contains(p.Position))
            .OrderBy(p => p.Position.DistanceSquared(ghostPos))
            .FirstOrDefault();

        if (mirrorLockTimer > 0) mirrorLockTimer = Math.Max(0, mirrorLockTimer - dt);
        if (mirrorLockCooldown > 0) mirrorLockCooldown = Math.Max(0, mirrorLockCooldown - dt);
        if (ghostHitByMirror && ghostArchetype.Id == "hushmire" && mirrorLockCooldown <= 0 && ghostState != GhostState.Trapped)
        {
            mirrorLockTimer = 1.5;
            mirrorLockCooldown = 4.5;
            PushEvent("mirror_lock", T(
                "Mirror flash! Hushmire is briefly stunned!",
                "Spiegel-Blitz! Stillmoor ist kurz geblendet!"), ghostPos);
        }

        double speed = ghostArchetype.BaseSpeed;
        if (seenPlayer != null) speed = GhostChaseSpeed;
        if (difficulty == DifficultyMode.Detective) speed *= 1.18;
        if (saltSlowTimer > 0) speed *= 0.35;
        if (mirrorLockTimer > 0) speed *= 0.25;

        if (ghostArchetype.LightShy && ghostLit && seenPlayer == null)
        {
            // Light-shy spirits dart away from the nearest lit player, trying angled fallbacks if blocked by furniture/walls.
            if (ghostRepathTimer <= 0.0)
            {
                PlayerState litBy = players
                    .Where(p => p.FlashlightOn && !p.IsHidden &&
                                (LightConeBuilder.IsPointLit(p.LightCone, ghostPos) || LightConeBuilder.IsPointLit(p.ReflectedCones, ghostPos)))
                    .OrderBy(p => p.Position.DistanceSquared(ghostPos))
                    .FirstOrDefault() ?? players[0];
                Vector2d away = GeometryHelpers.NormalizeOrFallback(ghostPos - litBy.Position, -ghostForward);
                double baseAng = Math.Atan2(away.y, away.x);
                double[] angleOffsets = { 0.0, 0.55, -0.55, 1.05, -1.05 };
                double[] dists = { 5.0, 3.0 };
                foreach (double d in dists)
                {
                    bool found = false;
                    foreach (double off in angleOffsets)
                    {
                        var dir = new Vector2d(Math.Cos(baseAng + off), Math.Sin(baseAng + off));
                        Vector2d fleeGoal = GeometryHelpers.ClampInsideBounds(
                            ghostPos + dir * d,
                            floor.WalkableBounds.MinX + 0.8, floor.WalkableBounds.MinY + 0.8,
                            floor.WalkableBounds.MaxX - 0.8, floor.WalkableBounds.MaxY - 0.8);
                        List<Vector2d>? fp = navMesh.FindPath(ghostPos, fleeGoal, requireExactLocate: false);
                        if (fp != null && fp.Count > 1 && fp[^1].Distance(ghostPos) >= 0.8)
                        {
                            ghostPath = fp;
                            found = true;
                            break;
                        }
                    }
                    if (found) break;
                }
                ghostRepathTimer = 0.5;
            }
        }
        else if (seenPlayer != null && ghostRepathTimer <= 0.0)
        {
            List<Vector2d>? chasePath = navMesh.FindPath(ghostPos, seenPlayer.Position, requireExactLocate: false);
            if (chasePath != null && chasePath.Count > 1) ghostPath = chasePath;
            ghostRepathTimer = 0.25;
        }
        else if (noiseTarget.HasValue && noiseInvestigateTimer > 0 && ghostRepathTimer <= 0.0)
        {
            List<Vector2d>? nPath = navMesh.FindPath(ghostPos, noiseTarget.Value, requireExactLocate: false);
            if (nPath != null && nPath.Count > 1) ghostPath = nPath;
            ghostRepathTimer = 0.45;
        }
        else if (ghostPath.Count == 0 && seenPlayer == null && noiseInvestigateTimer <= 0)
        {
            AdvancePatrolTarget();
        }

        double remainingMove = speed * dt;
        Vector2d moveStart = ghostPos;
        while (remainingMove > 1e-6 && ghostPath.Count > 0)
        {
            Vector2d target = ghostPath[0];
            Vector2d delta = target - ghostPos;
            double dist = delta.Length;
            if (dist <= 0.14)
            {
                ghostPath.RemoveAt(0);
                continue;
            }
            Vector2d dir = delta / dist;
            ghostForward = dir;
            double step = Math.Min(remainingMove, dist);
            Vector2d prev = ghostPos;
            Vector2d moved = ResolveEntityCollisions(prev + dir * step, GhostRadius);

            // Corner/wall slide: if blocked directly into a furniture corner, slide cleanly along whichever axis makes progress.
            if (moved.Distance(prev) < step * 0.25)
            {
                Vector2d slideX = ResolveEntityCollisions(new Vector2d(prev.x + Math.Sign(dir.x) * step, prev.y), GhostRadius);
                Vector2d slideY = ResolveEntityCollisions(new Vector2d(prev.x, prev.y + Math.Sign(dir.y) * step), GhostRadius);
                double dxMove = slideX.Distance(prev);
                double dyMove = slideY.Distance(prev);
                Vector2d best = dxMove >= dyMove ? slideX : slideY;
                if (best.Distance(prev) > moved.Distance(prev) + 1e-4)
                    moved = best;
                else
                    break;
            }

            ghostPos = moved;
            remainingMove -= step;
        }

        // Track room visits so patrol always prioritizes least-recently-visited reachable rooms.
        RoomDef? curRoom = floor.Rooms.FirstOrDefault(r => r.Bounds.Contains(ghostPos));
        if (curRoom != null)
            roomLastVisited[curRoom.Id] = elapsedTime;

        // Stuck-detection safety net: pop unreachable waypoints or pick a fresh patrol target if progress stalls.
        if (ghostPath.Count > 0 && saltSlowTimer <= 0 && ghostState != GhostState.Trapped)
        {
            if (ghostPos.Distance(ghostProgressAnchor) >= 0.22)
            {
                ghostProgressAnchor = ghostPos;
                ghostStuckTimer = 0.0;
            }
            else if (ghostPos.Distance(moveStart) < speed * dt * 0.35)
            {
                ghostStuckTimer += dt;
                if (ghostStuckTimer >= 0.45 && ghostPath.Count > 1)
                {
                    ghostPath.RemoveAt(0);
                    ghostRepathTimer = 0.0;
                }
                if (ghostStuckTimer >= 0.85)
                {
                    noiseTarget = null;
                    noiseInvestigateTimer = 0.0;
                    ghostStuckTimer = 0.0;
                    ghostProgressAnchor = ghostPos;
                    patrolTarget = null;
                    AdvancePatrolTarget();
                }
            }
        }
        else
        {
            ghostProgressAnchor = ghostPos;
            ghostStuckTimer = 0.0;
        }

        if (seenPlayer == null && noiseInvestigateTimer <= 0 && ghostPath.Count == 0)
            AdvancePatrolTarget();
    }

    private void AdvancePatrolTarget()
    {
        bool[] reachable = navMesh.GetReachableMask(ghostPos);
        string? curRoomId = floor.Rooms.FirstOrDefault(r => r.Bounds.Contains(ghostPos))?.Id;

        var candidates = new List<(Vector2d Pos, string RoomId, int WpIndex, double Score)>();

        void Consider(Vector2d wp, int wpIdx, bool isRoomFallback)
        {
            if (floor.SafeZone.Contains(wp)) return;
            if (!navMesh.TryLocate(wp, out int triId) || triId < 0 || triId >= reachable.Length || !reachable[triId])
                return;
            double dist = wp.Distance(ghostPos);
            if (dist < 0.65) return;

            string roomId = floor.Rooms.FirstOrDefault(r => r.Bounds.Contains(wp))?.Id ?? "";
            double lastSeen = roomLastVisited.TryGetValue(roomId, out double ts) ? ts : -1.0;

            // Strongly prefer least-recently-visited reachable rooms; avoid bouncing inside the current room
            // or straight back to the same target when other reachable rooms exist.
            double score = lastSeen;
            if (roomId == curRoomId) score += 1000.0;
            if (patrolTarget.HasValue && wp.Distance(patrolTarget.Value) < 0.35) score += 500.0;
            if (isRoomFallback) score += 2.0;
            // Small tie-breaker favoring forward patrol order for natural variety.
            if (wpIdx >= 0 && floor.PatrolWaypoints.Count > 0)
            {
                int fwd = (wpIdx - patrolIndex + floor.PatrolWaypoints.Count) % floor.PatrolWaypoints.Count;
                score += fwd * 0.01;
            }
            candidates.Add((wp, roomId, wpIdx, score));
        }

        for (int i = 0; i < floor.PatrolWaypoints.Count; i++)
            Consider(floor.PatrolWaypoints[i], i, isRoomFallback: false);

        // Include room centers as fallback targets in case a reachable room's waypoint is blocked by a crate.
        foreach (var room in floor.Rooms)
        {
            if (!candidates.Any(c => c.RoomId == room.Id))
                Consider(room.Bounds.Center, -1, isRoomFallback: true);
        }

        // If the ghost is trapped inside a single small room, allow picking any reachable triangle centroid > 0.6m away.
        if (candidates.Count == 0)
        {
            Vector2d bestCentroid = ghostPos;
            double bestDistSq = 0.0;
            for (int t = 0; t < navMesh.TriangleCount; t++)
            {
                if (!reachable[t]) continue;
                Vector2d c = navMesh.GetTriangleCentroid(t);
                if (floor.SafeZone.Contains(c)) continue;
                double dSq = c.DistanceSquared(ghostPos);
                if (dSq > bestDistSq)
                {
                    bestDistSq = dSq;
                    bestCentroid = c;
                }
            }
            if (bestDistSq > 0.25)
                candidates.Add((bestCentroid, curRoomId ?? "", -1, 0.0));
        }

        candidates.Sort((a, b) => a.Score.CompareTo(b.Score));
        foreach (var cand in candidates)
        {
            List<Vector2d>? path = navMesh.FindPath(ghostPos, cand.Pos, requireExactLocate: true);
            if (path == null || path.Count < 2)
                path = navMesh.FindPath(ghostPos, cand.Pos, requireExactLocate: false);
            if (path != null && path.Count > 1)
            {
                ghostPath = path;
                patrolTarget = cand.Pos;
                if (cand.WpIndex >= 0 && floor.PatrolWaypoints.Count > 0)
                    patrolIndex = (cand.WpIndex + 1) % floor.PatrolWaypoints.Count;
                ghostRepathTimer = 2.0;
                return;
            }
        }

        ghostPath.Clear();
        patrolTarget = null;
        ghostRepathTimer = 0.5;
    }

    private void ComputeGhostPathToCurrentPatrol()
    {
        if (patrolTarget.HasValue && !floor.SafeZone.Contains(patrolTarget.Value))
        {
            bool[] reachable = navMesh.GetReachableMask(ghostPos);
            if (navMesh.TryLocate(patrolTarget.Value, out int tid) && tid >= 0 && tid < reachable.Length && reachable[tid])
            {
                List<Vector2d>? reroute = navMesh.FindPath(ghostPos, patrolTarget.Value, requireExactLocate: true);
                if (reroute != null && reroute.Count > 1)
                {
                    ghostPath = reroute;
                    return;
                }
            }
        }
        patrolTarget = null;
        AdvancePatrolTarget();
    }

    private List<Vector2d> GetSecretBeacons()
    {
        var list = new List<Vector2d>();
        if (!secretPassageOpen && !string.IsNullOrEmpty(floor.SecretDoorId))
            list.Add(GetDoorCenter(floor.SecretDoorId));
        return list;
    }

    private void RebuildGeometry(bool initialBuild)
    {
        var allExtra = new List<RectBox>(extraObstacles);
        foreach (var c in crates)
            allExtra.Add(c.Bounds);

        lightOccluders = floor.CollectLightOccluders(barredDoorIds);
        sightOccluders = floor.CollectSightOccluders(barredDoorIds);
        wallOnlyOccluders = floor.Walls.Select(w => w.Bounds.ToPolygonCCW()).ToList();
        solidColliders = floor.CollectSolidColliders(barredDoorIds, allExtra);

        var navObstacles = floor.CollectNavObstacles(barredDoorIds, allExtra);
        navBuildVersion++;
        navMesh = NavMesh2d.Build(
            floor.WalkableBounds.ToPolygonCCW(),
            navObstacles,
            clearance: NavClearance,
            buildVersion: navBuildVersion);

        trailField.UpdateWallMask(sightOccluders);

        if (!initialBuild)
            RecomputeVisibilityAndLight();
    }

    private PlayerInput ApplyBuddyFollow(PlayerState follower, PlayerState leader, PlayerInput input)
    {
        if (input.Move.LengthSquared > 1e-4 || follower.IsHidden || leader.IsHidden)
            return input;
        if (follower.Position.Distance(leader.Position) <= 2.1)
            return input;

        List<Vector2d>? path = navMesh.FindPath(follower.Position, leader.Position, requireExactLocate: false);
        if (path == null || path.Count == 0)
            return input;

        Vector2d target = path.Count > 1 && path[0].Distance(follower.Position) < 0.35 ? path[1] : path[0];
        Vector2d dir = GeometryHelpers.NormalizeOrFallback(target - follower.Position, Vector2d.Zero);
        if (dir.LengthSquared < 1e-6)
            return input;

        Vector2d aim = input.Aim.LengthSquared > 1e-4 ? input.Aim : dir;
        return input with { Move = dir * 0.92, Aim = aim };
    }

    private void UpdateFrozenDoors(double dt)
    {
        bool changed = false;
        if (frozenDoorTimers.Count > 0)
        {
            foreach (string id in frozenDoorTimers.Keys.ToList())
            {
                Vector2d center = GetDoorCenter(id);
                bool warmed = false;
                for (int i = 0; i < players.Length; i++)
                {
                    PlayerState p = players[i];
                    if (p.FlashlightOn && !p.IsHidden && p.LampMode == LampMode.Flashlight &&
                        (LightConeBuilder.IsPointLit(p.LightCone, center) ||
                         LightConeBuilder.IsPointLit(p.ReflectedCones, center) ||
                         p.Position.Distance(center) <= 2.2))
                    {
                        warmed = true;
                        break;
                    }
                }
                double next = frozenDoorTimers[id] - dt * (warmed ? 4.0 : 1.0);
                if (next <= 0.0)
                {
                    frozenDoorTimers.Remove(id);
                    barredDoorIds.Remove(id);
                    changed = true;
                    string label = DoorLabel(id);
                    PushEvent("frost", T($"{label} thawed open!", $"{label} ist aufgetaut!"), center);
                }
                else
                {
                    frozenDoorTimers[id] = next;
                }
            }
        }

        if (ghostArchetype.FreezesDoors && ghostState != GhostState.Trapped)
        {
            freezeCooldown -= dt;
            if (freezeCooldown <= 0.0)
            {
                DoorDef? candidate = floor.Doors
                    .Where(d => !d.IsSecret && d.Barrable && !d.RequiresUvUnlock &&
                                !barredDoorIds.Contains(d.Id) && !frozenDoorTimers.ContainsKey(d.Id) &&
                                d.InteractPoint.Distance(ghostPos) <= 2.8)
                    .OrderBy(d => d.InteractPoint.DistanceSquared(ghostPos))
                    .FirstOrDefault();
                if (candidate != null)
                {
                    barredDoorIds.Add(candidate.Id);
                    frozenDoorTimers[candidate.Id] = 8.0;
                    freezeCooldown = 9.0;
                    changed = true;
                    string label = DoorLabel(candidate.Id);
                    PushEvent("frost", T(
                        $"Frost froze {label}! Shine warm light to melt it.",
                        $"Frost hat {label} zugefroren! Warmes Licht taut das Eis auf."), candidate.InteractPoint);
                }
                else
                {
                    freezeCooldown = 1.5;
                }
            }
        }

        if (changed)
        {
            RebuildGeometry(initialBuild: false);
            if (ghostState != GhostState.Trapped)
                ComputeGhostPathToCurrentPatrol();
        }
    }

    private void RecomputeVisibilityAndLight()
    {
        var mirrorSegs = mirrors.Select(m => new MirrorSegment(m.Id, m.A, m.B, m.Normal)).ToList();

        for (int i = 0; i < players.Length; i++)
        {
            PlayerState p = players[i];
            double baseRange = p.Role == PlayerRole.Lighter ? LighterConeRange : TinkererConeRange;
            double range = baseRange * (0.55 + 0.45 * p.Battery);
            double halfAngle = p.Role == PlayerRole.Lighter ? LighterConeHalfAngle : TinkererConeHalfAngle;
            bool active = p.FlashlightOn && !p.IsHidden;

            ReflectedLightResult res = LightConeBuilder.ComputeConeWithReflections(
                p.Position,
                p.Aim,
                range,
                halfAngle,
                lightOccluders,
                mirrorSegs,
                enabled: active);

            p.LightCone = res.Primary;
            p.ReflectedCones = res.Reflected;
        }

        ghostVisibility = VisibilityPolygon2d.ComputeDirectionalWithHidingCutouts(
            ghostPos,
            ghostForward,
            sightOccluders,
            hidingPolys,
            GhostSightRange,
            GhostSightHalfAngleRad,
            GhostProximitySightRadius);

        ghostHitByMirror =
            LightConeBuilder.IsPointLit(players[0].ReflectedCones, ghostPos) ||
            LightConeBuilder.IsPointLit(players[1].ReflectedCones, ghostPos);
        ghostLit =
            ghostHitByMirror ||
            LightConeBuilder.IsPointLit(players[0].LightCone, ghostPos) ||
            LightConeBuilder.IsPointLit(players[1].LightCone, ghostPos);
    }

    private Vector2d ResolveEntityCollisions(Vector2d candidate, double radius)
    {
        Vector2d pos = GeometryHelpers.ClampInsideBounds(
            candidate,
            floor.WalkableBounds.MinX + radius,
            floor.WalkableBounds.MinY + radius,
            floor.WalkableBounds.MaxX - radius,
            floor.WalkableBounds.MaxY - radius);

        for (int iter = 0; iter < 3; iter++)
        {
            for (int i = 0; i < solidColliders.Count; i++)
            {
                RectBox r = solidColliders[i];
                if (GeometryHelpers.CircleOverlapsRect(pos, radius, r.MinX, r.MinY, r.MaxX, r.MaxY))
                    pos = GeometryHelpers.ResolveCircleOutOfRect(pos, radius, r.MinX, r.MinY, r.MaxX, r.MaxY);
            }
        }
        return pos;
    }

    private static bool BoxesOverlap(RectBox a, RectBox b) =>
        a.MinX < b.MaxX && a.MaxX > b.MinX && a.MinY < b.MaxY && a.MaxY > b.MinY;

    private string DoorLabel(string doorId)
    {
        string fallback = floor.Doors.FirstOrDefault(d => d.Id == doorId)?.Label ?? doorId;
        return GameText.DoorLabel(doorId, fallback, language);
    }

    private Vector2d GetDoorCenter(string doorId) =>
        floor.Doors.FirstOrDefault(d => d.Id == doorId)?.InteractPoint ?? floor.SafeZone.Center;

    private void PushEvent(string kind, string message, Vector2d pos)
    {
        eventSequence++;
        recentEvents.Add(new SimEvent(kind, message, pos, elapsedTime));
        if (recentEvents.Count > 12)
            recentEvents.RemoveAt(0);
    }

    private void TrimEvents()
    {
        recentEvents.RemoveAll(e => elapsedTime - e.Time > 7.5);
    }

    public WorldSnapshot BuildSnapshot(bool includeNavTriangles = true)
    {
        var tris = new List<NavTriangleView>(includeNavTriangles ? navMesh.TriangleCount : 0);
        if (includeNavTriangles)
        {
            for (int t = 0; t < navMesh.TriangleCount; t++)
            {
                Index3i tri = navMesh.Mesh.Triangles[t];
                tris.Add(new NavTriangleView(
                    navMesh.Mesh.Vertices[tri.a],
                    navMesh.Mesh.Vertices[tri.b],
                    navMesh.Mesh.Vertices[tri.c]));
            }
        }

        var playerSnaps = players.Select(p => new PlayerSnapshot(
            p.Id, p.Role, GameText.PlayerName(p.Role, language), p.Position, p.Aim, p.FlashlightOn, p.LampMode,
            p.Battery, p.IsFlickering, p.IsHidden, p.HiddenInSpotId, p.SeenByGhost,
            p.IsSneaking, p.IsRunning, p.TemperatureC, p.BreathVisible, p.EmfLevel,
            p.LightCone.ToList(), p.ReflectedCones.ToList(), p.NoisePolygon, p.NearbyPrompt)).ToList();

        var ghostSnap = new GhostSnapshot(
            ghostArchetype.Id,
            GhostCatalog.GhostDisplayName(ghostArchetype, language),
            GhostCatalog.GhostPersonality(ghostArchetype, language),
            ghostPos, ghostForward, ghostState, ghostLit,
            ghostVisibility.ToList(), ghostPath.ToList());

        var mirrorSnaps = mirrors.Select(m => new MirrorSnapshot(
            m.Id, GameText.MirrorLabel(m.Id, m.Label, language), m.A, m.B, m.Center, m.Normal, m.AngleRad)).ToList();

        var roomSnaps = language == GameLanguage.En
            ? floor.Rooms
            : floor.Rooms.Select(r => r with { DisplayName = GameText.RoomName(r.Id, r.DisplayName, language) }).ToList();

        var doorSnaps = language == GameLanguage.En
            ? floor.Doors
            : floor.Doors.Select(d => d with { Label = GameText.DoorLabel(d.Id, d.Label, language) }).ToList();

        var hidingSnaps = language == GameLanguage.En
            ? floor.HidingSpots
            : floor.HidingSpots.Select(h => h with { Label = GameText.HidingSpotLabel(h.Id, h.Label, language) }).ToList();

        var runeSnaps = floor.UvRunes.Select(r => new UvRuneSnapshot(
            r.Id, r.Position,
            GameText.RuneSymbol(r.Id, r.Symbol, targetBookOrder, language),
            GameText.RuneHint(r.Id, r.HintText, targetBookOrder, language),
            revealedRunes.Contains(r.Id))).ToList();

        var bookSnaps = floor.Books.Select(b => new BookSwitchSnapshot(
            b.Id, b.ColorName, b.Position,
            enteredBookOrder.Contains(b.ColorName, StringComparer.OrdinalIgnoreCase))).ToList();

        var batSnaps = activeBatteries.Select(b => new BatterySnapshot(
            b.Id, b.Position, collectedBatteries.Contains(b.Id))).ToList();

        var candidates = GhostCatalog.FilterByClues(checkedClues, ruledOutClues).Select(g => g.Id).ToList();

        var coldCells = ghostArchetype.HasClue(ClueType.FreezingBreath)
            ? trailField.CollectColdCells(0.32)
            : new List<ColdCell>();

        return new WorldSnapshot(
            GameText.FloorName(floor.Name, language), floor.Width, floor.Height, elapsedTime, seed,
            runStatus, scareMeter, scareResets,
            discoveredClues.Count + flour.Footprints.Count(f => f.Discovered),
            saltCharges,
            navMesh.BuildVersion, navMesh.TriangleCount,
            floor.SafeZone, floor.RecommendedTrapSpot,
            roomSnaps, floor.Walls, doorSnaps,
            new HashSet<string>(barredDoorIds, StringComparer.Ordinal),
            floor.Furniture, hidingSnaps,
            flour.Patches, flour.Footprints.ToList(),
            saltLines.ToList(), mirrorSnaps, crates.ToList(),
            runeSnaps, bookSnaps, batSnaps,
            floor.ChargingStation, floor.FuseBoxPosition,
            paintingTiltDeg, floor.CrookedPainting?.Position,
            floor.MusicBoxSpawn.HasValue ? new MusicBoxSnapshot(musicBoxPos, musicBoxActive, musicBoxCarried, musicBoxNoise) : null,
            floor.PoweredLights, coldCells,
            new PuzzleSnapshot(fuseRepaired, paintingStraightened, secretPassageOpen, uvLockRevealed, targetBookOrder.ToList(), enteredBookOrder.ToList()),
            new NotebookSnapshot(new HashSet<ClueType>(discoveredClues), new HashSet<ClueType>(checkedClues), candidates, selectedTrap, new HashSet<ClueType>(ruledOutClues)),
            playerSnaps, ghostSnap,
            new TrapSnapshot(selectedTrap, GhostCatalog.TrapDisplayName(selectedTrap, language), trapState, trapPos, TrapTriggerRadius),
            tris, recentEvents.ToList(),
            new HashSet<string>(frozenDoorTimers.Keys, StringComparer.Ordinal));
    }
}
