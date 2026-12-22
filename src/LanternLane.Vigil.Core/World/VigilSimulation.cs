using g3;
using LanternLane.Vigil.Core.Combat;
using LanternLane.Vigil.Core.Geometry;

namespace LanternLane.Vigil.Core.World;

/// <summary>
/// Pure deterministic 60 Hz Soulslite Ghost-Hunter simulation.
/// Zero Godot dependencies: all visibility (<see cref="Visibility2d"/>), pathfinding
/// (<see cref="NavMeshPath2d"/>), Voronoi shattering (<see cref="PolygonFracture2d"/>),
/// convex collision (<see cref="ConvexPartition2d"/>), Salt Seals (<see cref="Arrangement2d"/>),
/// combat framedata, and 4-layer sprite-less procedural animation run here.
/// </summary>
public sealed class VigilSimulation
{
    public CombatConfig Config { get; }
    public string LevelId { get; }
    public string LevelTitle { get; }
    public bool VictoryOnBossBanish { get; }
    public VigilLevelGeometry Level { get; }
    public PlayerState Player { get; }
    public List<GhostEntity> Ghosts { get; }
    public List<ShrineEntity> Shrines { get; }
    public List<ShortcutLeverEntity> Levers { get; }
    public List<WorldPickup> Pickups { get; }
    public List<RoomZoneDef> Rooms { get; }
    public List<LevelExitEntity> Exits { get; }

    public List<SaltSealZone> SaltSeals { get; } = new();
    public List<AnchorTrapEntity> AnchorTraps { get; } = new();
    public List<BellLureEntity> BellLures { get; } = new();
    public List<MirrorPrismEntity> MirrorPrisms { get; } = new();
    public List<SpiritProjectile> Projectiles { get; } = new();
    public List<FracturedShard2d> Shards { get; } = new();

    public LanternLightResult CurrentLight { get; private set; } = null!;
    public DifficultyPreset Difficulty { get; set; } = DifficultyPreset.Standard;
    public RoomZoneDef CurrentRoom { get; private set; }
    public string StatusBanner { get; private set; } = "Die Alte Kapelle · Nutze Laterne & Parry gegen Geister.";
    public double BannerTimer { get; private set; } = 4.5;

    public long Tick { get; private set; }
    public double SimTime { get; private set; }
    public double HitstopTimer { get; private set; }
    public double NearMissSlowMoTimer { get; private set; }
    public bool BossDefeated { get; private set; }
    public bool VictoryAchieved { get; private set; }
    public string VictoryReason { get; private set; } = "";
    public HashSet<string> CompletedLevelIds { get; } = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<VigilEvent> FrameEvents => frameEvents;
    private readonly List<VigilEvent> frameEvents = new();

    private int nextTrapEntityId = 1;
    private int nextProjectileId = 1;
    private readonly Vector2d initialSpawn;

    public VigilSimulation(WorldBlueprint? blueprint = null, CombatConfig? config = null)
    {
        Config = config ?? CombatConfig.Default;
        var bp = blueprint ?? ChapelLayout.BuildFullChapel();
        LevelId = bp.LevelId;
        LevelTitle = bp.LevelTitle;
        VictoryOnBossBanish = bp.VictoryOnBossBanish;
        initialSpawn = bp.PlayerSpawn;

        Level = new VigilLevelGeometry(bp.OuterBoundary, bp.Obstacles, agentRadius: 0.48);
        Player = new PlayerState(bp.PlayerSpawn, Config);
        Ghosts = bp.Ghosts;
        Shrines = bp.Shrines;
        Levers = bp.Levers;
        Pickups = bp.Pickups;
        Rooms = bp.Rooms;
        Exits = bp.Exits ?? new List<LevelExitEntity>();
        MirrorPrisms.AddRange(bp.PermanentMirrors);
        CurrentRoom = Rooms.Count > 0
            ? Rooms.FirstOrDefault(r => r.Bounds.Contains(bp.PlayerSpawn)) ?? Rooms[0]
            : new RoomZoneDef(LevelId, LevelTitle, bp.OuterBoundary.Bounds, "");
        if (!string.IsNullOrWhiteSpace(bp.InitialBanner))
            StatusBanner = bp.InitialBanner!;

        RecomputeLight();
    }

    public void SetBanner(string msg, double duration = 3.0)
    {
        StatusBanner = msg;
        BannerTimer = duration;
    }

    public void Step(in VigilInput input)
    {
        frameEvents.Clear();
        Tick++;
        double rawDt = Config.FixedDt;

        if (input.ToggleDifficultyPressed)
        {
            Difficulty = Difficulty == DifficultyPreset.Standard ? DifficultyPreset.Generous : DifficultyPreset.Standard;
            SetBanner(Difficulty == DifficultyPreset.Generous
                ? "Parry-Fenster: Großzügig (240 ms)"
                : "Parry-Fenster: Standard (170 ms)", 2.5);
        }

        if (BannerTimer > 0.0) BannerTimer = Math.Max(0.0, BannerTimer - rawDt);

        // Hitstop freezes combat simulation briefly for crisp parry / shatter impact feel,
        // while still buffering player inputs so rapid follow-up attacks/dodges are never dropped!
        if (HitstopTimer > 0.0)
        {
            QueueCombatInputBuffer(input);
            HitstopTimer = Math.Max(0.0, HitstopTimer - rawDt);
            return;
        }

        // Brief near-miss time dilation rewards razor-close dodges
        double timeScale = NearMissSlowMoTimer > 0.0 ? 0.42 : 1.0;
        if (NearMissSlowMoTimer > 0.0)
            NearMissSlowMoTimer = Math.Max(0.0, NearMissSlowMoTimer - rawDt);
        double dt = rawDt * timeScale;
        SimTime += dt;

        // 1. Update player input buffer & shrine/relic controls
        ProcessPlayerMetaInputs(input);

        if (Player.Action == PlayerActionState.Defeated)
        {
            // Auto-revive at Shrine after short pause
            Player.ActionTimer += rawDt;
            if (Player.ActionTimer >= 1.6)
                RespawnAtShrine();
            StepShards(dt);
            return;
        }

        // 2. Step Player movement, actions, parry, dodge, attacks
        StepPlayer(dt, input);

        // 3. Recompute exact Visibility2d lantern cone + Mirror Prism reflections
        RecomputeLight();

        // 4. Step Traps (Salt Seals, Iron Anchors, Bell Lures, Mirror Prisms)
        StepTraps(dt);

        // 5. Step Ghosts (Manifestation, NavMeshPath2d AI, Telegraphed Attacks, Combat)
        StepGhosts(dt);

        // 6. Step Spirit Projectiles (parryable & mirror-reflectable!)
        StepProjectiles(dt);

        // 7. Step visual Voronoi shards (ballistic bounce)
        StepShards(dt);

        // 8. Check sparse World Pickups & Room Title transitions
        CheckPickupsAndRooms();

        // 9. Update Layer 1 + Layer 2 procedural Hunter Rig
        var rigPose = Player.ComputeRigPose(Config, out double poseProg);
        Player.Rig.Update(dt, Player.Position, Player.Velocity, Player.AimDir, rigPose, poseProg, Player.ComboSign);
        if (Player.Rig.JustSteppedFoot)
            Emit(VigilEventKind.Footstep, Player.Position);
    }

    private void ProcessPlayerMetaInputs(in VigilInput input)
    {
        if (input.CycleTrapPressed)
        {
            Player.CycleSelectedTrap();
            SetBanner($"Falle gewählt: {CombatConfig.TrapDisplayName(Player.SelectedTrap)}", 1.8);
        }

        if (input.SwapRelicIndex >= 0 && input.SwapRelicIndex < Player.CollectedRelics.Count)
        {
            var r = Player.CollectedRelics[input.SwapRelicIndex];
            Player.ToggleEquipRelic(r);
            bool eq = Player.HasRelic(r);
            SetBanner($"{CombatConfig.RelicDisplayName(r)} {(eq ? "ausgerüstet" : "abgelegt")}", 2.2);
        }

        if (input.FreehandSaltStroke is { Count: >= 3 })
            TryCastFreehandSaltSeal(input.FreehandSaltStroke);

        if (input.InteractPressed)
            TryInteract();
    }

    private void QueueCombatInputBuffer(in VigilInput input)
    {
        if (input.ParryPressed) Player.Buffer(BufferedInputAction.Parry, Config.InputBufferSec);
        else if (input.DodgePressed) Player.Buffer(BufferedInputAction.Dodge, Config.InputBufferSec);
        else if (input.HeavyAttackPressed) Player.Buffer(BufferedInputAction.HeavyAttack, Config.InputBufferSec);
        else if (input.LightAttackPressed) Player.Buffer(BufferedInputAction.LightAttack, Config.InputBufferSec);
        else if (input.LanternFlashPressed) Player.Buffer(BufferedInputAction.LanternFlash, Config.InputBufferSec);
        else if (input.UseTrapPressed) Player.Buffer(BufferedInputAction.UseTrap, Config.InputBufferSec);
    }

    private void TryInteract()
    {
        // Toggle out of shrine menu if already open
        if (Player.Action == PlayerActionState.ShrineMenu)
        {
            Player.Action = PlayerActionState.Free;
            Player.ActionTimer = 0.0;
            return;
        }

        // Check Shrine
        for (int i = 0; i < Shrines.Count; i++)
        {
            var s = Shrines[i];
            if ((Player.Position - s.Position).Length <= s.InteractRadius)
            {
                RestAtShrine(s);
                return;
            }
        }

        // Check Shortcut Lever
        for (int i = 0; i < Levers.Count; i++)
        {
            var lv = Levers[i];
            if (!lv.Pulled && (Player.Position - lv.Position).Length <= 2.2)
            {
                lv.Pulled = true;
                if (Level.OpenShortcutGate(lv.TargetGateObstacleId))
                {
                    Emit(VigilEventKind.ShortcutOpened, lv.Position, "Abkürzungstor geöffnet!");
                    Emit(VigilEventKind.GameSaved, lv.Position, "Fortschritt gespeichert");
                    SetBanner("Eisen-Abkürzungstor geöffnet! (Gespeichert)", 3.5);
                }
                return;
            }
        }

        // Check Mirror Prisms -> rotate reflection normal by 30 degrees to aim reflected lantern beams!
        for (int i = 0; i < MirrorPrisms.Count; i++)
        {
            var m = MirrorPrisms[i];
            if ((Player.Position - m.Position).Length <= 2.4)
            {
                double ang = Math.Atan2(m.Normal.y, m.Normal.x) + Math.PI / 6.0;
                m.Normal = new Vector2d(Math.Cos(ang), Math.Sin(ang));
                Emit(VigilEventKind.MirrorRotated, m.Position, "Spiegel gedreht");
                SetBanner("Spiegel-Prisma um 30° gedreht!", 1.8);
                return;
            }
        }
    }

    /// <summary>Returns the nearest diegetic interaction or Riposte prompt for world-space UI rendering.</summary>
    public (Vector2d WorldPos, string Label, bool IsRiposte)? GetNearbyInteractPrompt()
    {
        var rip = FindRiposteTarget();
        if (rip != null)
            return (rip.Position + new Vector2d(0, rip.Radius + 0.65), "[LMB] RIPOSTE!", true);

        for (int i = 0; i < Shrines.Count; i++)
            if ((Player.Position - Shrines[i].Position).Length <= Shrines[i].InteractRadius)
                return (Shrines[i].Position + new Vector2d(0, 1.0), "[E] Rasten & Relikte", false);

        for (int i = 0; i < Levers.Count; i++)
            if (!Levers[i].Pulled && (Player.Position - Levers[i].Position).Length <= 2.2)
                return (Levers[i].Position + new Vector2d(0, 0.9), "[E] Abkürzungstor öffnen", false);

        for (int i = 0; i < MirrorPrisms.Count; i++)
            if ((Player.Position - MirrorPrisms[i].Position).Length <= 2.4)
                return (MirrorPrisms[i].Position + new Vector2d(0, 0.95), "[E] Spiegel drehen", false);

        for (int i = 0; i < Exits.Count; i++)
        {
            var ex = Exits[i];
            if ((Player.Position - ex.Position).Length <= ex.Radius + 1.2)
            {
                bool unlocked = IsExitUnlocked(ex);
                string label = unlocked ? $"{ex.Name} (Offen)" : $"{ex.Name} (Versiegelt)";
                return (ex.Position + new Vector2d(0, 1.1), label, false);
            }
        }

        return null;
    }

    public bool IsExitUnlocked(LevelExitEntity exit)
    {
        if (exit.RequiresBossDefeated)
        {
            bool anyBossAlive = Ghosts.Any(g => g.IsBoss && g.IsAlive);
            if (anyBossAlive) return false;
        }
        if (exit.RequiresAllEnemiesDefeated)
        {
            if (Ghosts.Any(g => g.IsAlive)) return false;
        }
        return true;
    }

    public string ExportSaveJson()
    {
        bool anyBoss = Ghosts.Any(g => g.IsBoss);
        bool bossDead = BossDefeated || (anyBoss && Ghosts.Where(g => g.IsBoss).All(g => !g.IsAlive));
        var data = new VigilSaveData
        {
            LevelId = LevelId,
            Difficulty = Difficulty,
            UnlockedTraps = Player.UnlockedTraps.OrderBy(t => (int)t).ToList(),
            SelectedTrap = Player.SelectedTrap,
            CollectedRelics = new List<RelicKind>(Player.CollectedRelics),
            EquippedRelics = new List<RelicKind>(Player.EquippedRelics),
            DestroyedObstacleIds = Level.Obstacles.Where(o => !o.Active).Select(o => o.Id).ToList(),
            PulledLeverIds = Levers.Where(l => l.Pulled).Select(l => l.Id).ToList(),
            CollectedPickupIds = Pickups.Where(p => p.Collected).Select(p => p.Id).ToList(),
            BossDefeated = bossDead,
            VictoryAchieved = VictoryAchieved,
            CompletedLevelIds = CompletedLevelIds.OrderBy(id => id, StringComparer.OrdinalIgnoreCase).ToList(),
            SimTimeSec = SimTime
        };
        return data.ToJson();
    }

    public void MergeCompletedLevels(IEnumerable<string>? levelIds)
    {
        if (levelIds == null) return;
        foreach (var id in levelIds)
            if (!string.IsNullOrWhiteSpace(id))
                CompletedLevelIds.Add(id.Trim());
    }

    public bool ApplySaveJson(string json)
    {
        // Validate and clean the ENTIRE save before mutating any game state
        if (!VigilSaveData.TryParseAndClean(json, out var data, out _) || data == null)
            return false;

        // Never apply a save belonging to a different level
        if (!string.Equals(data.LevelId, LevelId, StringComparison.OrdinalIgnoreCase))
            return false;

        Difficulty = data.Difficulty;

        // Reset traps to clean validated set so unknown enum values can never poison Player.RefillAtShrine()
        Player.UnlockedTraps.Clear();
        Player.UnlockedTraps.Add(TrapKind.SaltSeal);
        foreach (var t in data.UnlockedTraps!)
            Player.UnlockTrap(t);
        Player.SelectedTrap = Player.UnlockedTraps.Contains(data.SelectedTrap)
            ? data.SelectedTrap
            : TrapKind.SaltSeal;

        Player.CollectedRelics.Clear();
        Player.EquippedRelics.Clear();
        foreach (var r in data.CollectedRelics!)
            if (!Player.CollectedRelics.Contains(r)) Player.CollectedRelics.Add(r);
        foreach (var r in data.EquippedRelics!)
            if (Player.CollectedRelics.Contains(r) && Player.EquippedRelics.Count < PlayerState.MaxRelicSockets)
                Player.EquippedRelics.Add(r);

        var destroyedSet = new HashSet<int>(data.DestroyedObstacleIds!);
        bool levelDirty = false;
        for (int i = 0; i < Level.Obstacles.Count; i++)
        {
            if (destroyedSet.Contains(Level.Obstacles[i].Id) && Level.Obstacles[i].Active)
            {
                Level.Obstacles[i].Active = false;
                Level.Obstacles[i].Integrity = 0;
                levelDirty = true;
            }
        }

        var pulledSet = new HashSet<int>(data.PulledLeverIds!);
        for (int i = 0; i < Levers.Count; i++)
            if (pulledSet.Contains(Levers[i].Id)) Levers[i].Pulled = true;

        var collectedSet = new HashSet<int>(data.CollectedPickupIds!);
        for (int i = 0; i < Pickups.Count; i++)
            if (collectedSet.Contains(Pickups[i].Id)) Pickups[i].Collected = true;

        CompletedLevelIds.Clear();
        foreach (var cid in data.CompletedLevelIds!)
            CompletedLevelIds.Add(cid);

        SimTime = data.SimTimeSec;

        if (data.BossDefeated)
        {
            BossDefeated = true;
            foreach (var boss in Ghosts.Where(g => g.IsBoss))
            {
                boss.Hp = 0;
                boss.State = GhostAiState.Banished;
            }
            if (VictoryOnBossBanish)
            {
                VictoryAchieved = true;
                CompletedLevelIds.Add(LevelId);
            }
        }

        if (data.VictoryAchieved)
        {
            VictoryAchieved = true;
            CompletedLevelIds.Add(LevelId);
        }

        if (levelDirty) Level.RebuildAll();
        Player.RefillAtShrine();
        RecomputeLight();
        return true;
    }

    public void RestAtShrine(ShrineEntity shrine)
    {
        Player.RefillAtShrine();
        Player.Action = PlayerActionState.ShrineMenu;
        Player.ActionTimer = 0.0;
        Player.Velocity = Vector2d.Zero;
        // Standard Soulslite reset: non-boss living/respawnable ghosts reset, boss resets if alive
        for (int i = 0; i < Ghosts.Count; i++)
        {
            if (Ghosts[i].IsBoss && !Ghosts[i].IsAlive) continue;
            Ghosts[i].ResetToSpawn();
        }
        SaltSeals.Clear();
        AnchorTraps.Clear();
        BellLures.Clear();
        Projectiles.Clear();
        MirrorPrisms.RemoveAll(m => !m.Permanent);
        Emit(VigilEventKind.ShrineRested, shrine.Position, shrine.Name);
        Emit(VigilEventKind.GameSaved, shrine.Position, "Schrein gespeichert");
        SetBanner("Am Schrein gerastet & gespeichert · [1-4] Relikte · [E] Aufstehen", 4.0);
    }

    private void RespawnAtShrine()
    {
        var respawnPos = Shrines.Count > 0
            ? Level.ResolveCircleCollision(Shrines[0].Position + new Vector2d(-2.2, 0.0), Config.PlayerRadius)
            : initialSpawn;
        Player.Position = respawnPos;
        Player.Velocity = Vector2d.Zero;
        Player.Action = PlayerActionState.Free;
        Player.ActionTimer = 0.0;
        Player.RefillAtShrine();
        Player.Rig.TeleportReset(Player.Position, Player.AimDir);

        for (int i = 0; i < Ghosts.Count; i++)
        {
            if (Ghosts[i].IsBoss && !Ghosts[i].IsAlive) continue;
            Ghosts[i].ResetToSpawn();
        }
        Projectiles.Clear();
        AnchorTraps.Clear();
        SetBanner("Zurück am Schrein — Laterne entzündet.", 3.0);
    }

    private void StepPlayer(double dt, in VigilInput input)
    {
        // Decay timers
        if (Player.InvulnerableTimer > 0.0) Player.InvulnerableTimer = Math.Max(0.0, Player.InvulnerableTimer - dt);
        if (Player.NearMissCooldown > 0.0) Player.NearMissCooldown = Math.Max(0.0, Player.NearMissCooldown - dt);
        if (Player.LanternFlashVisualTimer > 0.0) Player.LanternFlashVisualTimer = Math.Max(0.0, Player.LanternFlashVisualTimer - dt);
        if (Player.ParryArcVisualTimer > 0.0) Player.ParryArcVisualTimer = Math.Max(0.0, Player.ParryArcVisualTimer - dt);
        if (Player.PerfectParryFlashTimer > 0.0) Player.PerfectParryFlashTimer = Math.Max(0.0, Player.PerfectParryFlashTimer - dt);
        if (Player.Posture > 0.0 && Player.Action != PlayerActionState.Parry)
            Player.Posture = Math.Max(0.0, Player.Posture - dt * 16.0);

        if (Player.BufferTimer > 0.0)
        {
            Player.BufferTimer -= dt;
            if (Player.BufferTimer <= 0.0) Player.BufferedAction = BufferedInputAction.None;
        }

        // Update aim direction whenever player provides an aim vector
        if (input.AimDir.LengthSquared > 1e-4)
            Player.AimDir = input.AimDir.Normalized;
        else if (input.Move.LengthSquared > 0.05 && Player.Action == PlayerActionState.Free)
            Player.AimDir = input.Move.Normalized;

        // If sitting at Shrine and player moves or acts, stand up cleanly
        if (Player.Action == PlayerActionState.ShrineMenu)
        {
            if (input.Move.LengthSquared > 0.1 || input.LightAttackPressed || input.DodgePressed || input.ParryPressed)
                Player.Action = PlayerActionState.Free;
            else
                return;
        }

        // Queue incoming inputs into the 125 ms input buffer
        QueueCombatInputBuffer(input);

        Player.ActiveSmear = null;
        Player.ActionTimer += dt;

        // Cancel window from LightAttack into Dodge/Parry makes combat responsive & fair
        bool canCancelLight = Player.Action == PlayerActionState.LightAttack &&
                              Player.ActionTimer >= Config.LightAttack.CancelAfterSec &&
                              (Player.BufferedAction == BufferedInputAction.Dodge || Player.BufferedAction == BufferedInputAction.Parry);

        if (Player.Action == PlayerActionState.Free || canCancelLight)
        {
            if (TryStartBufferedAction(input))
                return;
        }

        switch (Player.Action)
        {
            case PlayerActionState.Free:
                var moveDir = input.Move.LengthSquared > 1.0 ? input.Move.Normalized : input.Move;
                Player.Velocity = moveDir * Config.PlayerMoveSpeed;
                Player.Position = Level.ResolveCircleCollision(Player.Position + Player.Velocity * dt, Config.PlayerRadius);
                break;

            case PlayerActionState.Dodge:
                Player.Velocity = Player.DodgeDir * Config.DodgeSpeed;
                Player.Position = Level.ResolveCircleCollision(Player.Position + Player.Velocity * dt, Config.PlayerRadius);
                if (Player.ActionTimer >= Config.DodgeDurationSec)
                {
                    Player.Action = PlayerActionState.Free;
                    Player.ActionTimer = 0.0;
                }
                break;

            case PlayerActionState.Parry:
                Player.Velocity *= 0.72;
                Player.Position = Level.ResolveCircleCollision(Player.Position + Player.Velocity * dt, Config.PlayerRadius);
                double parryTotal = Player.ParryWindowDuration + Player.PartialDeflectMargin + 0.14;
                if (Player.ActionTimer >= parryTotal)
                {
                    Player.Action = PlayerActionState.Free;
                    Player.ActionTimer = 0.0;
                }
                break;

            case PlayerActionState.ParryRecoil:
                Player.Velocity *= 0.80;
                if (Player.ActionTimer >= 0.14)
                {
                    Player.Action = PlayerActionState.Free;
                    Player.ActionTimer = 0.0;
                }
                break;

            case PlayerActionState.LightAttack:
                StepPlayerAttack(dt, Config.LightAttack, isRiposte: false);
                break;

            case PlayerActionState.HeavyAttack:
                StepPlayerAttack(dt, Config.HeavyAttack, isRiposte: false);
                break;

            case PlayerActionState.Riposte:
                StepPlayerAttack(dt, Config.RiposteAttack, isRiposte: true);
                break;

            case PlayerActionState.Hurt:
                Player.Velocity *= 0.82;
                Player.Position = Level.ResolveCircleCollision(Player.Position + Player.Velocity * dt, Config.PlayerRadius);
                if (Player.ActionTimer >= 0.24)
                {
                    Player.Action = PlayerActionState.Free;
                    Player.ActionTimer = 0.0;
                }
                break;
        }
    }

    private bool TryStartBufferedAction(in VigilInput input)
    {
        if (Player.BufferedAction == BufferedInputAction.None) return false;
        var act = Player.ConsumeBuffer();

        switch (act)
        {
            case BufferedInputAction.Parry:
                Player.Action = PlayerActionState.Parry;
                Player.ActionTimer = 0.0;
                Player.ParryWindowDuration = Config.GetParryWindow(Difficulty);
                Player.PartialDeflectMargin = Config.PartialDeflectMarginSec;
                Player.ParryArcVisualTimer = Player.ParryWindowDuration + Player.PartialDeflectMargin;
                Player.Velocity *= 0.35;
                return true;

            case BufferedInputAction.Dodge:
                Player.Action = PlayerActionState.Dodge;
                Player.ActionTimer = 0.0;
                Player.InvulnerableTimer = Config.DodgeIFramesSec;
                Player.DodgeDir = input.Move.LengthSquared > 0.04 ? input.Move.Normalized : Player.AimDir;
                Player.Rig.TriggerDashImpulse(Player.DodgeDir);
                Emit(VigilEventKind.DodgeDash, Player.Position);
                return true;

            case BufferedInputAction.LightAttack:
                // Automatic Riposte if a staggered ghost is right in front of the player!
                if (FindRiposteTarget() != null)
                {
                    StartAttack(PlayerActionState.Riposte, Config.RiposteAttack);
                    Emit(VigilEventKind.RiposteStrike, Player.Position);
                }
                else
                {
                    StartAttack(PlayerActionState.LightAttack, Config.LightAttack);
                    Emit(VigilEventKind.LightSwing, Player.Position);
                }
                return true;

            case BufferedInputAction.HeavyAttack:
                StartAttack(PlayerActionState.HeavyAttack, Config.HeavyAttack);
                Emit(VigilEventKind.HeavySwing, Player.Position);
                return true;

            case BufferedInputAction.LanternFlash:
                TryTriggerLanternFlash();
                return false;

            case BufferedInputAction.UseTrap:
                TryDeploySelectedTrap();
                return false;

            default:
                return false;
        }
    }

    private void StartAttack(PlayerActionState state, AttackSpec spec)
    {
        Player.Action = state;
        Player.ActionTimer = 0.0;
        Player.ComboIndex++;
        Player.CurrentAttackId++;
        Player.HitGhostsThisSwing.Clear();
        Player.HitObstaclesThisSwing.Clear();
        Player.Velocity = Player.AimDir * (spec.ForwardStep * 4.5);
    }

    private void StepPlayerAttack(double dt, AttackSpec spec, bool isRiposte)
    {
        if (Player.ActionTimer < spec.WindupSec)
        {
            Player.Velocity *= 0.85;
            Player.Position = Level.ResolveCircleCollision(Player.Position + Player.Velocity * dt, Config.PlayerRadius);
            return;
        }

        if (Player.ActionTimer <= spec.WindupSec + spec.ActiveSec)
        {
            double activeT = (Player.ActionTimer - spec.WindupSec) / Math.Max(0.01, spec.ActiveSec);
            Player.Velocity = Player.AimDir * (spec.ForwardStep * 2.2 * (1.0 - activeT));
            Player.Position = Level.ResolveCircleCollision(Player.Position + Player.Velocity * dt, Config.PlayerRadius);

            double aimAngle = Math.Atan2(Player.AimDir.y, Player.AimDir.x);
            WeaponSmearPolygon smear;
            if (isRiposte)
            {
                smear = HitboxGeometry.BuildThrustSmear(Player.Position, Player.AimDir, 0.35, spec.Range, 0.58, 1.0 - activeT * 0.4);
            }
            else
            {
                double halfArc = (spec.ArcDeg * Math.PI / 180.0) * 0.5;
                double a0 = aimAngle - halfArc * Player.ComboSign;
                double a1 = aimAngle + halfArc * Player.ComboSign;
                double curEnd = a0 + (a1 - a0) * Math.Clamp(activeT * 1.15, 0.2, 1.0);
                smear = HitboxGeometry.BuildArcSmear(Player.Position, a0, curEnd, 0.45, spec.Range, 1.0 - activeT * 0.35);
            }
            Player.ActiveSmear = smear;

            // Check hits against Ghosts using exact smear polygon!
            for (int i = 0; i < Ghosts.Count; i++)
            {
                var g = Ghosts[i];
                if (!g.IsAlive || Player.HitGhostsThisSwing.Contains(g.Id)) continue;
                if (HitboxGeometry.CircleIntersectsPolygon(g.Position, g.Radius, smear.Polygon))
                {
                    Player.HitGhostsThisSwing.Add(g.Id);
                    ApplyPlayerHitToGhost(g, spec, isRiposte);
                }
            }

            // Heavy Attacks & Ripostes shatter brittle stone pillars via PolygonFracture2d.Voronoi!
            if (spec.BreaksBrittle)
            {
                for (int i = 0; i < Level.Obstacles.Count; i++)
                {
                    var obs = Level.Obstacles[i];
                    if (!obs.Active || obs.Kind != ObstacleKind.BrittlePillar) continue;
                    if (Player.HitObstaclesThisSwing.Contains(obs.Id)) continue;
                    if (HitboxGeometry.PolygonsIntersect(smear.Polygon, obs.Polygon.Outer))
                    {
                        Player.HitObstaclesThisSwing.Add(obs.Id);
                        ShatterBrittlePillar(obs, Player.Position + Player.AimDir * 1.1);
                    }
                }
            }
            return;
        }

        // Recovery
        Player.Velocity *= 0.78;
        Player.Position = Level.ResolveCircleCollision(Player.Position + Player.Velocity * dt, Config.PlayerRadius);
        if (Player.ActionTimer >= spec.TotalDuration)
        {
            Player.Action = PlayerActionState.Free;
            Player.ActionTimer = 0.0;
        }
    }

    private void ApplyPlayerHitToGhost(GhostEntity g, AttackSpec spec, bool isRiposte)
    {
        bool manifested = g.IsManifested || isRiposte;
        int dmg = manifested ? spec.Damage : Math.Max(2, (int)Math.Round(spec.Damage * 0.20));
        double postureDmg = manifested ? spec.PostureDamage : spec.PostureDamage * 0.30;

        // Armor shell reduces raw HP damage slightly until shattered via posture break!
        if (g.HasArmorShell && !isRiposte)
            dmg = Math.Max(4, (int)Math.Round(dmg * 0.72));

        g.Hp = Math.Max(0, g.Hp - dmg);
        g.Posture += postureDmg;
        g.FlashWhiteTimer = 0.12;

        // Soft pushback + SoftBlob impulse
        var knock = (g.Position - Player.Position);
        if (knock.LengthSquared > 1e-6)
        {
            knock.Normalize();
            g.Velocity += knock * (isRiposte ? 6.5 : 3.2);
            g.SoftBlob?.Impulse(knock * 0.18);
        }

        if (isRiposte)
        {
            HitstopTimer = Config.HitstopRiposteSec;
            g.State = GhostAiState.Recovery;
            g.StateTimer = 0.0;
            g.Posture = 0.0;
            Emit(VigilEventKind.HitGhost, g.Position, $"Riposte -{dmg}");
            SetBanner($"RIPOSTE! {g.Name} (-{dmg} HP)", 1.8);
        }
        else if (!manifested)
        {
            Emit(VigilEventKind.HitEtherealResisted, g.Position, "Ätherisch!");
            SetBanner("Ätherisch! Nutze Laternenlicht, Falle oder Parry zum Manifestieren!", 2.2);
        }
        else
        {
            Emit(VigilEventKind.HitGhost, g.Position, $"-{dmg}");
        }

        // Boss Phase 2 transition below 55% HP: dramatic Voronoi mantle burst + summoned Ethereal Mirrors!
        if (g.Archetype == GhostArchetype.SextonBoss && !g.BossPhase2 && g.Hp > 0 && g.Hp <= g.MaxHp * 0.55)
        {
            g.BossPhase2 = true;
            if (g.HasArmorShell)
                ShatterGhostArmorShell(g, Player.Position);
            g.ForceManifest(6.0);

            // Summon 2 ethereal mirrors flanking the sanctuary center (player can bounce lantern or orbs off them!)
            var leftMirrorPos = Level.ResolveCircleCollision(g.SpawnPos + new Vector2d(-4.8, 3.6), 0.5);
            var rightMirrorPos = Level.ResolveCircleCollision(g.SpawnPos + new Vector2d(4.8, -3.6), 0.5);
            MirrorPrisms.Add(new MirrorPrismEntity
            {
                Id = nextTrapEntityId++,
                Position = leftMirrorPos,
                Normal = new Vector2d(0.707, -0.707),
                HalfWidth = 1.15,
                LifeRemaining = 45.0
            });
            MirrorPrisms.Add(new MirrorPrismEntity
            {
                Id = nextTrapEntityId++,
                Position = rightMirrorPos,
                Normal = new Vector2d(-0.707, 0.707),
                HalfWidth = 1.15,
                LifeRemaining = 45.0
            });

            Emit(VigilEventKind.BossPhase2, g.Position, "Phase II — Der Küster entfesselt seine Glocken!");
            Emit(VigilEventKind.BossMirrorsSummoned, g.Position, "Äther-Spiegel beschworen");
            SetBanner("PHASE II · Der Küster wirft seinen Mantel ab & beschwört Äther-Spiegel!", 3.6);
        }

        // Check Posture Break -> Voronoi armor shatter + Stagger window for Riposte!
        if (g.Hp > 0 && g.Posture >= g.MaxPosture && g.State != GhostAiState.Staggered)
        {
            TriggerGhostStagger(g, Player.Position);
        }

        // Check Banishment -> shatter full ghost silhouette via PolygonFracture2d.Voronoi!
        if (g.Hp <= 0)
        {
            BanishGhost(g, Player.Position);
        }
    }

    private void TriggerGhostStagger(GhostEntity g, Vector2d impactOrigin)
    {
        g.State = GhostAiState.Staggered;
        g.StateTimer = 0.0;
        g.Posture = 0.0;
        g.ActiveAttackSmear = null;
        g.ForceManifest(5.5);

        if (g.HasArmorShell)
            ShatterGhostArmorShell(g, impactOrigin);

        Emit(VigilEventKind.GhostStaggered, g.Position, g.Name);
        SetBanner($"{g.Name} betäubt! Leichter Hieb für RIPOSTE!", 2.4);
    }

    private void ShatterGhostArmorShell(GhostEntity g, Vector2d impactOrigin)
    {
        var worldShell = g.GetWorldArmorShellPolygon();
        g.HasArmorShell = false;
        if (worldShell == null) return;

        var shards = Level.FracturePolygon(worldShell, impactOrigin, shardCount: 8,
            seed: (int)(Tick ^ (uint)(g.Id * 97)), materialTag: "bone", speedScale: 6.8, lifeSec: 4.0);
        Shards.AddRange(shards);
        HitstopTimer = Math.Max(HitstopTimer, Config.HitstopShatterSec);
        Emit(VigilEventKind.ArmorShattered, g.Position, $"{shards.Count} Scherben");
    }

    private void BanishGhost(GhostEntity g, Vector2d impactOrigin)
    {
        g.State = GhostAiState.Banished;
        g.ActiveAttackSmear = null;
        if (g.HasArmorShell)
            ShatterGhostArmorShell(g, impactOrigin);

        var bodyPoly = g.GetWorldBodyPolygon();
        var shards = Level.FracturePolygon(bodyPoly, impactOrigin, shardCount: 10,
            seed: (int)(Tick ^ (uint)(g.Id * 313)), materialTag: "ectoplasm", speedScale: 7.2, lifeSec: 3.2);
        Shards.AddRange(shards);
        HitstopTimer = Math.Max(HitstopTimer, Config.HitstopShatterSec);
        Emit(VigilEventKind.GhostBanished, g.Position, g.Name);

        // Reward a small lantern oil drop on banishing a spirit
        Player.OilCharges = Math.Min(Player.MaxOilCharges, Player.OilCharges + 1);

        if (g.IsBoss)
        {
            BossDefeated = true;
            if (VictoryOnBossBanish)
            {
                VictoryAchieved = true;
                VictoryReason = $"{LevelTitle} ist befreit!";
                CompletedLevelIds.Add(LevelId);
                Emit(VigilEventKind.Victory, g.Position, VictoryReason);
                Emit(VigilEventKind.GameSaved, g.Position, "Sieg gespeichert");
                SetBanner($"GEBANNT! {g.Name} zerfällt zu Staub!", 6.0);
            }
            else
            {
                Emit(VigilEventKind.GameSaved, g.Position, "Wächter gebannt");
                SetBanner($"GEBANNT! {g.Name} ist gefallen — der Ausgang ist offen!", 5.0);
            }
        }
        else
        {
            SetBanner($"{g.Name} gebannt! (+1 Laternenöl)", 2.4);
        }
    }

    private void ShatterBrittlePillar(LevelObstacle obs, Vector2d impactPoint)
    {
        var shards = Level.ShatterObstacle(obs.Id, impactPoint, shardCount: 9, seed: (int)(Tick ^ (uint)(obs.Id * 71)));
        Shards.AddRange(shards);
        HitstopTimer = Math.Max(HitstopTimer, Config.HitstopShatterSec);
        // Clear cached ghost nav paths so they immediately use the newly opened gap
        for (int i = 0; i < Ghosts.Count; i++) Ghosts[i].RepathTimer = 0.0;
        Emit(VigilEventKind.PillarShattered, obs.Center, obs.Name);
        SetBanner($"{obs.Name} zerschmettert! Licht & Wege öffnen sich!", 2.5);
    }

    private GhostEntity? FindRiposteTarget()
    {
        for (int i = 0; i < Ghosts.Count; i++)
        {
            var g = Ghosts[i];
            if (!g.IsAlive || g.State != GhostAiState.Staggered) continue;
            if ((g.Position - Player.Position).Length <= Config.RiposteAttack.Range + g.Radius)
                return g;
        }
        return null;
    }

    private void TryTriggerLanternFlash()
    {
        if (Player.OilCharges <= 0)
        {
            SetBanner("Kein Laternenöl — am Schrein auffüllen oder Geister parieren!", 2.0);
            return;
        }
        Player.OilCharges--;
        Player.LanternFlashVisualTimer = 0.35;
        Emit(VigilEventKind.LanternFlash, Player.Position);

        int hits = 0;
        for (int i = 0; i < Ghosts.Count; i++)
        {
            var g = Ghosts[i];
            if (!g.IsAlive) continue;
            if (Level.IsPointIlluminated(g.Position, CurrentLight, out bool inCone) && inCone)
            {
                g.ForceManifest(6.5);
                g.Posture += Player.HasRelic(RelicKind.EchoLens) ? 38.0 : 24.0;
                g.FlashWhiteTimer = 0.20;
                if (g.State == GhostAiState.Windup)
                {
                    g.State = GhostAiState.Recovery;
                    g.StateTimer = 0.0;
                }
                if (g.Posture >= g.MaxPosture)
                    TriggerGhostStagger(g, Player.Position);
                hits++;
            }
        }
        if (hits > 0) SetBanner($"Laternen-Blitz! {hits} Geist(er) manifestiert!", 2.0);
    }

    private void TryDeploySelectedTrap()
    {
        var kind = Player.SelectedTrap;
        if (!Player.UnlockedTraps.Contains(kind)) return;
        if (!Player.TrapCharges.TryGetValue(kind, out int charges) || charges <= 0)
        {
            SetBanner($"{CombatConfig.TrapDisplayName(kind)} leer — am Schrein auffüllen!", 2.0);
            return;
        }

        var deployPos = Level.ResolveCircleCollision(Player.Position + Player.AimDir * 1.45, 0.35);

        switch (kind)
        {
            case TrapKind.SaltSeal:
                var segs = SaltSealGeometry.BuildRuneHexSegments(deployPos, radius: 2.15);
                var cells = SaltSealGeometry.ExtractClosedSeals(segs, minArea: 1.0, snapTol: 0.25);
                if (cells.Count > 0)
                {
                    Player.TrapCharges[kind] = charges - 1;
                    SaltSeals.Add(new SaltSealZone { Id = nextTrapEntityId++, Cell = cells[0], LifeRemaining = 14.0, MaxLife = 14.0 });
                    Emit(VigilEventKind.SaltSealClosed, cells[0].Centroid, "Salzkreis");
                    SetBanner("Salzkreide-Siegel gezogen!", 1.8);
                }
                break;

            case TrapKind.AnchorTrap:
                Player.TrapCharges[kind] = charges - 1;
                AnchorTraps.Add(new AnchorTrapEntity(nextTrapEntityId++, deployPos));
                Emit(VigilEventKind.AnchorPlaced, deployPos);
                SetBanner("Eisen-Ankerfalle scharf!", 1.8);
                break;

            case TrapKind.BellLure:
                Player.TrapCharges[kind] = charges - 1;
                BellLures.Add(new BellLureEntity { Id = nextTrapEntityId++, Position = deployPos });
                Emit(VigilEventKind.BellLureRung, deployPos);
                SetBanner("Glocken-Köder läutet — lockt nahe Geister an!", 2.0);
                break;

            case TrapKind.MirrorPrism:
                Player.TrapCharges[kind] = charges - 1;
                // Angle mirror at 45° relative to player's aim so it naturally reflects sideways around corners
                double aimAng = Math.Atan2(Player.AimDir.y, Player.AimDir.x);
                double normalAng = aimAng + Math.PI * 0.75;
                MirrorPrisms.Add(new MirrorPrismEntity
                {
                    Id = nextTrapEntityId++,
                    Position = deployPos,
                    Normal = new Vector2d(Math.Cos(normalAng), Math.Sin(normalAng)),
                    HalfWidth = 1.05,
                    LifeRemaining = 32.0
                });
                Emit(VigilEventKind.MirrorPlaced, deployPos);
                SetBanner("Spiegel-Prisma platziert — lenkt Laternenlicht um!", 2.0);
                break;
        }
    }

    /// <summary>
    /// Allows freehand chalk lines (from mouse drag or tests) to close a Salt Seal directly through
    /// geometry3Sharp's <see cref="Arrangement2d"/> + <see cref="GraphCells2d"/>.
    /// </summary>
    public int TryCastFreehandSaltSeal(IReadOnlyList<Vector2d> strokePoints)
    {
        if (strokePoints.Count < 3) return 0;
        if (!Player.TrapCharges.TryGetValue(TrapKind.SaltSeal, out int charges) || charges <= 0)
            return 0;

        var segs = new List<(Vector2d A, Vector2d B)>(strokePoints.Count);
        for (int i = 0; i < strokePoints.Count - 1; i++)
            segs.Add((strokePoints[i], strokePoints[i + 1]));
        // Auto-close near endpoints if within generous chalk snap radius
        if ((strokePoints[^1] - strokePoints[0]).Length <= 1.6)
            segs.Add((strokePoints[^1], strokePoints[0]));

        var cells = SaltSealGeometry.ExtractClosedSeals(segs, minArea: 1.0, snapTol: 0.40);
        if (cells.Count == 0) return 0;

        Player.TrapCharges[TrapKind.SaltSeal] = charges - 1;
        for (int i = 0; i < cells.Count; i++)
        {
            SaltSeals.Add(new SaltSealZone { Id = nextTrapEntityId++, Cell = cells[i], LifeRemaining = 15.0, MaxLife = 15.0 });
            Emit(VigilEventKind.SaltSealClosed, cells[i].Centroid, "Freihand-Salzkreis");
        }
        SetBanner($"Salzkreide-Siegel geschlossen ({cells.Count} Zone)!", 2.0);
        return cells.Count;
    }

    private void RecomputeLight()
    {
        double range = Player.HasRelic(RelicKind.EchoLens) ? Config.LanternRange * 1.25 : Config.LanternRange;
        double halfAngle = Config.LanternHalfAngleDeg * Math.PI / 180.0;
        var mirrorDefs = new List<MirrorSegmentDef>(MirrorPrisms.Count);
        for (int i = 0; i < MirrorPrisms.Count; i++)
            mirrorDefs.Add(MirrorPrisms[i].ToSegmentDef());

        var eye = Player.Position + Player.AimDir * 0.25;
        CurrentLight = Level.ComputeLanternLight(eye, Player.AimDir, range, halfAngle, Config.LanternAmbientRadius, mirrorDefs);
    }

    private void StepTraps(double dt)
    {
        for (int i = SaltSeals.Count - 1; i >= 0; i--)
        {
            SaltSeals[i].LifeRemaining -= dt;
            if (SaltSeals[i].LifeRemaining <= 0.0) SaltSeals.RemoveAt(i);
        }

        for (int i = BellLures.Count - 1; i >= 0; i--)
        {
            var bell = BellLures[i];
            bell.LifeRemaining -= dt;
            bell.PulsePhase += dt * 3.2;
            if (bell.LifeRemaining <= 0.0)
            {
                BellLures.RemoveAt(i);
                continue;
            }
            for (int gi = 0; gi < Ghosts.Count; gi++)
            {
                var g = Ghosts[gi];
                if (!g.IsAlive || g.State == GhostAiState.Staggered || g.State == GhostAiState.Windup || g.State == GhostAiState.ActiveStrike)
                    continue;
                if ((g.Position - bell.Position).Length <= bell.AttractRadius)
                {
                    g.BellInvestigateTarget = bell.Position;
                    g.BellInterestTimer = Math.Max(g.BellInterestTimer, 2.2);
                }
            }
        }

        for (int i = MirrorPrisms.Count - 1; i >= 0; i--)
        {
            if (MirrorPrisms[i].Permanent) continue;
            MirrorPrisms[i].LifeRemaining -= dt;
            if (MirrorPrisms[i].LifeRemaining <= 0.0) MirrorPrisms.RemoveAt(i);
        }

        for (int i = AnchorTraps.Count - 1; i >= 0; i--)
        {
            var trap = AnchorTraps[i];
            if (trap.TetheredGhostId < 0)
            {
                trap.LifeRemaining -= dt;
                // Check if any living ghost stepped into the armed anchor trigger radius
                for (int gi = 0; gi < Ghosts.Count; gi++)
                {
                    var g = Ghosts[gi];
                    if (!g.IsAlive || g.TetheredAnchorId >= 0) continue;
                    if ((g.Position - trap.Position).Length <= trap.TriggerRadius + g.Radius * 0.5)
                    {
                        trap.TetheredGhostId = g.Id;
                        g.TetheredAnchorId = trap.Id;
                        g.ForceManifest(4.5);
                        Emit(VigilEventKind.AnchorSprung, trap.Position, g.Name);
                        SetBanner($"{g.Name} in Eisen-Ankerfalle gekettet!", 2.2);
                        break;
                    }
                }
            }
            else
            {
                trap.ActiveDuration -= dt;
                var ghost = Ghosts.FirstOrDefault(g => g.Id == trap.TetheredGhostId);
                if (ghost == null || !ghost.IsAlive || trap.ActiveDuration <= 0.0)
                {
                    if (ghost != null) ghost.TetheredAnchorId = -1;
                    AnchorTraps.RemoveAt(i);
                    continue;
                }

                // Physically tether ghost to anchor point + update Verlet iron chain!
                var diff = ghost.Position - trap.Position;
                double dist = diff.Length;
                if (dist > trap.TetherMaxLength && dist > 1e-6)
                {
                    ghost.Position = trap.Position + diff * (trap.TetherMaxLength / dist);
                    ghost.Velocity *= 0.35;
                }
                if (Player.HasRelic(RelicKind.AnchorConduit))
                    ghost.ForceManifest(1.5);

                trap.Chain.Step(dt, trap.Position, new Vector2d(0, -4.5), pinEnd: ghost.Position);
            }

            if (trap.Expired) AnchorTraps.RemoveAt(i);
        }
    }

    private void StepGhosts(double dt)
    {
        double manifestMult = Player.HasRelic(RelicKind.EchoLens) ? 1.60 : 1.0;

        for (int i = 0; i < Ghosts.Count; i++)
        {
            var g = Ghosts[i];
            if (!g.IsAlive) continue;

            g.ActiveAttackSmear = null;
            if (g.AttackCooldown > 0.0) g.AttackCooldown = Math.Max(0.0, g.AttackCooldown - dt);
            if (g.TeleportCooldown > 0.0) g.TeleportCooldown = Math.Max(0.0, g.TeleportCooldown - dt);
            if (g.BellInterestTimer > 0.0) g.BellInterestTimer = Math.Max(0.0, g.BellInterestTimer - dt);
            if (g.RepathTimer > 0.0) g.RepathTimer = Math.Max(0.0, g.RepathTimer - dt);

            // 1. Check Salt Seals & Lantern Visibility2d manifestation!
            bool wasManifested = g.IsManifested;
            g.IsInSaltSeal = false;
            for (int si = 0; si < SaltSeals.Count; si++)
            {
                if (SaltSeals[si].Cell.OuterPolygon.Contains(g.Position))
                {
                    g.IsInSaltSeal = true;
                    g.ManifestMeter = Math.Min(1.0, g.ManifestMeter + dt * 2.2);
                    g.ManifestHoldTimer = Math.Max(g.ManifestHoldTimer, 1.8);
                    break;
                }
            }

            if (Level.IsPointIlluminated(g.Position, CurrentLight, out bool inFocusedCone))
            {
                double rate = (inFocusedCone ? Config.LanternManifestRate : Config.LanternManifestRate * 0.45) * manifestMult;
                g.ManifestMeter = Math.Min(1.0, g.ManifestMeter + dt * rate);
                if (g.ManifestMeter >= 1.0)
                    g.ManifestHoldTimer = Math.Max(g.ManifestHoldTimer, 2.2);
            }
            else if (g.ManifestHoldTimer > 0.0)
            {
                g.ManifestHoldTimer = Math.Max(0.0, g.ManifestHoldTimer - dt);
            }
            else
            {
                g.ManifestMeter = Math.Max(0.0, g.ManifestMeter - dt * 0.35);
            }

            if (!wasManifested && g.IsManifested)
                Emit(VigilEventKind.GhostManifested, g.Position, g.Name);

            // Slow posture decay when not staggered
            if (g.State != GhostAiState.Staggered && g.Posture > 0.0)
                g.Posture = Math.Max(0.0, g.Posture - dt * 5.0);

            // 2. AI State Machine
            StepGhostAi(g, dt);

            // 3. Sliding collision against level ConvexPartition2d obstacles
            g.Position = Level.ResolveCircleCollision(g.Position + g.Velocity * dt, g.Radius * 0.78);

            // 4. Layer 3 procedural deformation (MVC CageDeformer2d or SoftBlobBody2d + Verlet wisp)
            g.UpdateAnimation(dt);
        }
    }

    private void StepGhostAi(GhostEntity g, double dt)
    {
        g.StateTimer += dt;
        var toPlayer = Player.Position - g.Position;
        double distToPlayer = toPlayer.Length;
        var dirToPlayer = distToPlayer > 1e-6 ? toPlayer / distToPlayer : new Vector2d(1, 0);
        double speedScale = g.IsInSaltSeal ? 0.45 : 1.0;

        switch (g.State)
        {
            case GhostAiState.Staggered:
                g.Velocity *= 0.82;
                if (g.StateTimer >= 2.6)
                {
                    g.State = GhostAiState.Approach;
                    g.StateTimer = 0.0;
                    g.AttackCooldown = 0.6;
                }
                break;

            case GhostAiState.Patrol:
                if (g.BellInterestTimer > 0.0 && g.BellInvestigateTarget.HasValue)
                {
                    g.State = GhostAiState.InvestigateBell;
                    g.StateTimer = 0.0;
                    break;
                }
                if (distToPlayer <= g.AggroRange && (Level.HasLineOfSight(g.Position, Player.Position) || distToPlayer <= 6.5))
                {
                    g.State = g.Archetype == GhostArchetype.LanternStalker ? GhostAiState.FlankShadow : GhostAiState.Approach;
                    g.StateTimer = 0.0;
                    break;
                }
                // Gentle patrol orbit around spawn
                var orbitTarget = g.SpawnPos + new Vector2d(Math.Cos(SimTime * 0.7 + g.Id), Math.Sin(SimTime * 0.7 + g.Id)) * 1.8;
                var toOrbit = orbitTarget - g.Position;
                if (toOrbit.Length > 0.25)
                {
                    g.FacingDir = toOrbit.Normalized;
                    g.Velocity = g.FacingDir * (g.MoveSpeed * 0.35 * speedScale);
                }
                else g.Velocity *= 0.85;
                break;

            case GhostAiState.InvestigateBell:
                if (g.BellInterestTimer <= 0.0 || !g.BellInvestigateTarget.HasValue)
                {
                    g.State = GhostAiState.Patrol;
                    g.StateTimer = 0.0;
                    break;
                }
                FollowNavPath(g, g.BellInvestigateTarget.Value, g.MoveSpeed * 0.85 * speedScale);
                if ((g.Position - g.BellInvestigateTarget.Value).Length < 1.2)
                    g.Velocity *= 0.5;
                break;

            case GhostAiState.FlankShadow:
                if (g.BellInterestTimer > 0.0 && g.BellInvestigateTarget.HasValue)
                {
                    g.State = GhostAiState.InvestigateBell;
                    g.StateTimer = 0.0;
                    break;
                }
                // Lantern Stalker flanks around the sides of the player's lantern cone!
                var aimPerp = new Vector2d(-Player.AimDir.y, Player.AimDir.x);
                double side = ((g.Id % 2 == 0) ? 1.0 : -1.0);
                var flankGoal = Player.Position - Player.AimDir * 1.4 + aimPerp * (2.6 * side);
                FollowNavPath(g, flankGoal, g.MoveSpeed * speedScale);
                g.FacingDir = dirToPlayer;
                if (distToPlayer <= 2.4 && g.AttackCooldown <= 0.0)
                    BeginGhostWindup(g, distToPlayer);
                else if (g.StateTimer > 3.2)
                {
                    g.State = GhostAiState.Approach;
                    g.StateTimer = 0.0;
                }
                break;

            case GhostAiState.Approach:
                if (g.BellInterestTimer > 0.0 && g.BellInvestigateTarget.HasValue && distToPlayer > 4.2)
                {
                    g.State = GhostAiState.InvestigateBell;
                    g.StateTimer = 0.0;
                    break;
                }
                if (distToPlayer > g.AggroRange * 1.65)
                {
                    g.State = GhostAiState.Patrol;
                    g.StateTimer = 0.0;
                    break;
                }

                // MirrorWraith shadow-steps away when cornered — unless warded by a Salt Seal or Anchor Trap!
                if (g.Archetype == GhostArchetype.MirrorWraith && distToPlayer < 3.6 && g.TeleportCooldown <= 0.0)
                {
                    if (g.IsInSaltSeal || g.TetheredAnchorId >= 0)
                    {
                        g.TeleportCooldown = 2.2;
                        g.FlashWhiteTimer = 0.14;
                        Emit(VigilEventKind.TeleportBlocked, g.Position, "Salzbann blockiert Teleport!");
                        SetBanner("Salzkreis / Anker blockiert Spiegel-Teleport!", 2.0);
                    }
                    else if (TryTeleportMirrorWraith(g))
                    {
                        break;
                    }
                }

                double desiredDist = g.Archetype == GhostArchetype.MirrorWraith ? 6.2 : 2.15;
                if (distToPlayer > desiredDist)
                {
                    FollowNavPath(g, Player.Position, g.MoveSpeed * speedScale);
                }
                else
                {
                    g.Velocity *= 0.78;
                }
                g.FacingDir = dirToPlayer;

                double triggerDist = g.Archetype == GhostArchetype.MirrorWraith ? 9.5 : (g.Archetype == GhostArchetype.SextonBoss ? 3.8 : 2.95);
                if (distToPlayer <= triggerDist && g.AttackCooldown <= 0.0 && Level.HasLineOfSight(g.Position, Player.Position))
                {
                    BeginGhostWindup(g, distToPlayer);
                }
                break;

            case GhostAiState.Windup:
                var atk = g.CurrentAttack!;
                g.Velocity *= 0.75;
                // Track player during early windup, lock facing just before parry flash for fair reading!
                if (g.StateTimer < atk.WindupSec - atk.ParryFlashLeadSec)
                    g.FacingDir = dirToPlayer;
                if (g.StateTimer >= atk.WindupSec)
                {
                    g.State = GhostAiState.ActiveStrike;
                    g.StateTimer = 0.0;
                    g.HitPlayerThisAttack = false;
                    g.NearMissAwardedThisAttack = false;
                    g.ProjectileFiredThisAttack = false;
                    if (atk.LungeSpeed > 0.0 && g.TetheredAnchorId < 0)
                        g.Velocity = g.FacingDir * (atk.LungeSpeed * speedScale);
                }
                break;

            case GhostAiState.ActiveStrike:
                StepGhostActiveStrike(g, dt);
                break;

            case GhostAiState.Recovery:
                var recAtk = g.CurrentAttack;
                double recDur = recAtk?.RecoverySec ?? 0.50;
                g.Velocity *= 0.80;
                if (g.StateTimer >= recDur)
                {
                    g.State = g.Archetype == GhostArchetype.LanternStalker ? GhostAiState.FlankShadow : GhostAiState.Approach;
                    g.StateTimer = 0.0;
                    g.AttackCooldown = g.BossPhase2 ? 0.55 : 0.90;
                }
                break;
        }
    }

    private void BeginGhostWindup(GhostEntity g, double distToPlayer)
    {
        g.CurrentAttack = g.PickNextAttack(distToPlayer);
        g.State = GhostAiState.Windup;
        g.StateTimer = 0.0;
        g.Velocity *= 0.3;
    }

    private void StepGhostActiveStrike(GhostEntity g, double dt)
    {
        var atk = g.CurrentAttack!;
        double activeT = Math.Clamp(g.StateTimer / Math.Max(0.01, atk.ActiveSec), 0.0, 1.0);
        g.Velocity *= 0.90;

        if (atk.FiresProjectile)
        {
            if (!g.ProjectileFiredThisAttack)
            {
                g.ProjectileFiredThisAttack = true;
                int count = g.BossPhase2 ? 3 : 1;
                double baseAng = Math.Atan2(g.FacingDir.y, g.FacingDir.x);
                for (int k = 0; k < count; k++)
                {
                    double offset = count == 1 ? 0.0 : (k - 1) * 0.24;
                    var dir = new Vector2d(Math.Cos(baseAng + offset), Math.Sin(baseAng + offset));
                    Projectiles.Add(new SpiritProjectile
                    {
                        Id = nextProjectileId++,
                        SourceGhostId = g.Id,
                        Position = g.Position + dir * (g.Radius + 0.3),
                        Velocity = dir * 10.5,
                        Damage = atk.Damage
                    });
                }
            }
        }
        else
        {
            double ang = Math.Atan2(g.FacingDir.y, g.FacingDir.x);
            WeaponSmearPolygon smear;
            if (atk.IsThrust)
            {
                smear = HitboxGeometry.BuildThrustSmear(g.Position, g.FacingDir, 0.3, atk.Range, g.Radius * 0.82, 1.0 - activeT * 0.35);
            }
            else
            {
                double halfArc = (atk.ArcDeg * Math.PI / 180.0) * 0.5;
                double a0 = ang - halfArc;
                double a1 = ang + halfArc;
                double cur = a0 + (a1 - a0) * Math.Clamp(activeT * 1.15, 0.2, 1.0);
                smear = HitboxGeometry.BuildArcSmear(g.Position, a0, cur, g.Radius * 0.45, atk.Range, 1.0 - activeT * 0.35);
            }
            g.ActiveAttackSmear = smear;

            // Heavy ghost charges smash brittle pillars too!
            if (atk.BreaksBrittle)
            {
                for (int oi = 0; oi < Level.Obstacles.Count; oi++)
                {
                    var obs = Level.Obstacles[oi];
                    if (!obs.Active || obs.Kind != ObstacleKind.BrittlePillar) continue;
                    if (HitboxGeometry.PolygonsIntersect(smear.Polygon, obs.Polygon.Outer))
                        ShatterBrittlePillar(obs, g.Position);
                }
            }

            if (!g.HitPlayerThisAttack)
            {
                double dist = HitboxGeometry.DistancePointToPolygon(Player.Position, smear.Polygon);
                bool overlaps = dist <= Config.PlayerRadius;

                if (overlaps)
                {
                    if (Player.IsDodgingInvulnerable)
                    {
                        TryAwardNearMiss(g);
                    }
                    else
                    {
                        g.HitPlayerThisAttack = true;
                        ResolveIncomingAttackOnPlayer(g, atk.Damage, atk.PostureDamage, g.Position);
                    }
                }
                else if (Player.Action == PlayerActionState.Dodge && dist <= Config.PlayerRadius + Config.NearMissMargin)
                {
                    TryAwardNearMiss(g);
                }
            }
        }

        if (g.StateTimer >= atk.ActiveSec)
        {
            g.State = GhostAiState.Recovery;
            g.StateTimer = 0.0;
        }
    }

    private void ResolveIncomingAttackOnPlayer(GhostEntity attacker, int damage, double postureDmg, Vector2d impactFrom)
    {
        var outcome = Player.EvaluateParryAgainstIncoming(impactFrom);
        if (outcome == ParryOutcome.PerfectParry)
        {
            // Perfect Parry: 0 damage, heavy posture break, instant manifestation, hitstop, oil restore!
            Player.Action = PlayerActionState.ParryRecoil;
            Player.ActionTimer = 0.0;
            Player.PerfectParryFlashTimer = 0.25;
            Player.OilCharges = Math.Min(Player.MaxOilCharges, Player.OilCharges + 1);
            var inDir = (Player.Position - impactFrom);
            Player.Rig.TriggerParryRecoil(inDir.LengthSquared > 1e-6 ? inDir.Normalized : -Player.AimDir);

            double bonusPosture = Player.HasRelic(RelicKind.ShatterGuardCrest) ? 35.0 : 0.0;
            attacker.ForceManifest(6.0);
            attacker.Posture += 55.0 + bonusPosture;
            attacker.ActiveAttackSmear = null;
            attacker.FlashWhiteTimer = 0.22;

            if (Player.HasRelic(RelicKind.ShatterGuardCrest) && attacker.HasArmorShell)
                ShatterGhostArmorShell(attacker, Player.Position);

            HitstopTimer = Config.HitstopPerfectParrySec;
            Emit(VigilEventKind.PerfectParry, Player.Position, attacker.Name);

            if (attacker.Posture >= attacker.MaxPosture)
            {
                TriggerGhostStagger(attacker, Player.Position);
            }
            else
            {
                attacker.State = GhostAiState.Recovery;
                attacker.StateTimer = 0.0;
                SetBanner($"PERFEKTER PARRY! {attacker.Name} manifestiert! (+1 Öl)", 1.9);
            }
            return;
        }

        if (outcome == ParryOutcome.PartialDeflect)
        {
            // Partial Deflect: reduced chip damage + posture cost instead of full punish!
            int reducedDmg = Math.Max(3, (int)Math.Round(damage * 0.35));
            Player.Hp = Math.Max(1, Player.Hp - reducedDmg);
            Player.Posture = Math.Min(Player.MaxPosture, Player.Posture + postureDmg * 0.7);
            Player.Action = PlayerActionState.ParryRecoil;
            Player.ActionTimer = 0.0;
            attacker.Posture += 16.0;
            attacker.ForceManifest(3.0);
            Emit(VigilEventKind.PartialDeflect, Player.Position, $"-{reducedDmg}");
            SetBanner($"Abgewehrt (-{reducedDmg} HP)", 1.3);
            return;
        }

        // Direct hit
        double diffScale = Difficulty == DifficultyPreset.Generous ? 0.78 : 1.0;
        int finalDmg = Math.Max(4, (int)Math.Round(damage * diffScale));
        Player.Hp = Math.Max(0, Player.Hp - finalDmg);
        Player.Posture = Math.Min(Player.MaxPosture, Player.Posture + postureDmg);
        Player.InvulnerableTimer = 0.22;

        var push = Player.Position - impactFrom;
        if (push.LengthSquared > 1e-6)
        {
            push.Normalize();
            Player.Velocity = push * 6.0;
        }

        if (Player.Hp <= 0)
        {
            Player.Action = PlayerActionState.Defeated;
            Player.ActionTimer = 0.0;
            Emit(VigilEventKind.PlayerDefeated, Player.Position);
            SetBanner("Deine Laterne erlischt... Rückkehr zum Schrein.", 2.5);
        }
        else
        {
            Player.Action = PlayerActionState.Hurt;
            Player.ActionTimer = 0.0;
            Emit(VigilEventKind.PlayerHurt, Player.Position, $"-{finalDmg}");
        }
    }

    private void TryAwardNearMiss(GhostEntity g)
    {
        if (g.NearMissAwardedThisAttack || Player.NearMissCooldown > 0.0) return;
        g.NearMissAwardedThisAttack = true;
        Player.NearMissCooldown = 0.75;
        NearMissSlowMoTimer = Config.NearMissSlowMoSec;
        Player.OilCharges = Math.Min(Player.MaxOilCharges, Player.OilCharges + 1);
        Emit(VigilEventKind.NearMissDodge, Player.Position);
        SetBanner("PERFEKTES AUSWEICHEN! (+1 Öl)", 1.6);

        // SaltStepCharm relic: drop a compact radiant salt ward right behind the dodge!
        if (Player.HasRelic(RelicKind.SaltStepCharm))
        {
            var segs = SaltSealGeometry.BuildRuneHexSegments(Player.Position, 1.55);
            var cells = SaltSealGeometry.ExtractClosedSeals(segs, minArea: 0.8, snapTol: 0.2);
            if (cells.Count > 0)
            {
                SaltSeals.Add(new SaltSealZone { Id = nextTrapEntityId++, Cell = cells[0], LifeRemaining = 5.5, MaxLife = 5.5 });
                Emit(VigilEventKind.SaltSealClosed, cells[0].Centroid, "Salzschritt");
            }
        }
    }

    private void FollowNavPath(GhostEntity g, Vector2d target, double speed)
    {
        if (g.RepathTimer <= 0.0 || g.NavPath.Count == 0)
        {
            g.RepathTimer = 0.30;
            g.NavPath.Clear();
            var nav = Level.FindNavPath(g.Position, target);
            if (nav.Ok && nav.Path.Count >= 2)
            {
                for (int k = 1; k < nav.Path.Count; k++)
                    g.NavPath.Add(nav.Path[k]);
            }
            else
            {
                g.NavPath.Add(target);
            }
        }

        while (g.NavPath.Count > 1 && (g.NavPath[0] - g.Position).Length < 0.55)
            g.NavPath.RemoveAt(0);

        var nextPt = g.NavPath.Count > 0 ? g.NavPath[0] : target;
        var delta = nextPt - g.Position;
        if (delta.LengthSquared > 1e-6)
        {
            var dir = delta.Normalized;
            g.FacingDir = dir;
            g.Velocity = dir * speed;
        }
        else
        {
            g.Velocity = Vector2d.Zero;
        }
    }

    private void StepProjectiles(double dt)
    {
        for (int i = Projectiles.Count - 1; i >= 0; i--)
        {
            var proj = Projectiles[i];
            proj.LifeRemaining -= dt;
            if (proj.LifeRemaining <= 0.0) { Projectiles.RemoveAt(i); continue; }

            var nextPos = proj.Position + proj.Velocity * dt;
            var seg = new Segment2d(proj.Position, nextPos);

            // Check Mirror Prism reflection of spirit projectiles!
            bool bounced = false;
            for (int mi = 0; mi < MirrorPrisms.Count; mi++)
            {
                var mDef = MirrorPrisms[mi].ToSegmentDef();
                var mSeg = new Segment2d(mDef.A, mDef.B);
                var intr = new IntrSegment2Segment2(seg, mSeg);
                intr.Find();
                if (intr.Quantity > 0)
                {
                    var v = proj.Velocity;
                    var n = mDef.Normal.Dot(v) <= 0.0 ? mDef.Normal : -mDef.Normal;
                    proj.Velocity = v - 2.0 * v.Dot(n) * n;
                    proj.Position = intr.Point0 + proj.Velocity.Normalized * 0.15;
                    proj.ReflectedByPlayer = true;
                    Emit(VigilEventKind.ProjectileReflected, proj.Position, "Spiegel-Reflektion");
                    bounced = true;
                    break;
                }
            }
            if (bounced) continue;

            // Check wall hit
            var moveDelta = nextPos - proj.Position;
            double stepDist = moveDelta.Length;
            if (stepDist > 1e-6)
            {
                double wallHit = Level.RaycastWalls(proj.Position, moveDelta / stepDist, stepDist);
                if (wallHit < stepDist - 1e-4)
                {
                    Projectiles.RemoveAt(i);
                    continue;
                }
            }
            proj.Position = nextPos;

            if (!proj.ReflectedByPlayer)
            {
                if ((proj.Position - Player.Position).Length <= proj.Radius + Config.PlayerRadius)
                {
                    if (Player.IsDodgingInvulnerable) continue;
                    var outcome = Player.EvaluateParryAgainstIncoming(proj.Position);
                    if (outcome == ParryOutcome.PerfectParry)
                    {
                        proj.Velocity = -proj.Velocity * 1.35;
                        proj.ReflectedByPlayer = true;
                        proj.LifeRemaining = 3.0;
                        Player.Action = PlayerActionState.ParryRecoil;
                        Player.ActionTimer = 0.0;
                        Player.PerfectParryFlashTimer = 0.25;
                        HitstopTimer = Config.HitstopPerfectParrySec;
                        Emit(VigilEventKind.ProjectileReflected, proj.Position, "Parry-Reflektion!");
                        SetBanner("Äther-Speer zurückpariert!", 1.8);
                    }
                    else
                    {
                        var src = Ghosts.FirstOrDefault(g => g.Id == proj.SourceGhostId) ?? Ghosts[0];
                        ResolveIncomingAttackOnPlayer(src, proj.Damage, 20.0, proj.Position);
                        Projectiles.RemoveAt(i);
                    }
                }
            }
            else
            {
                // Reflected spirit bolt damages & manifests any ghost it strikes!
                for (int gi = 0; gi < Ghosts.Count; gi++)
                {
                    var g = Ghosts[gi];
                    if (!g.IsAlive) continue;
                    if ((proj.Position - g.Position).Length <= proj.Radius + g.Radius)
                    {
                        g.ForceManifest(5.5);
                        g.Hp = Math.Max(0, g.Hp - 36);
                        g.Posture += 45.0;
                        g.FlashWhiteTimer = 0.2;
                        Emit(VigilEventKind.HitGhost, g.Position, "Reflektiert -36");
                        if (g.Hp <= 0) BanishGhost(g, proj.Position);
                        else if (g.Posture >= g.MaxPosture) TriggerGhostStagger(g, proj.Position);
                        Projectiles.RemoveAt(i);
                        break;
                    }
                }
            }
        }
    }

    private bool TryTeleportMirrorWraith(GhostEntity g)
    {
        var away = g.Position - Player.Position;
        double baseAng = away.LengthSquared > 1e-6 ? Math.Atan2(away.y, away.x) : 0.0;

        // Deterministic candidate search away from player strictly inside WalkableMesh
        double[] angleOffsets = { 0.0, 0.55, -0.55, 1.15, -1.15, 1.85, -1.85, Math.PI };
        for (int k = 0; k < angleOffsets.Length; k++)
        {
            double a = baseAng + angleOffsets[k];
            var cand = g.Position + new Vector2d(Math.Cos(a), Math.Sin(a)) * 6.0;
            if (!Level.WalkableMesh.TryLocate(cand, out _)) continue;
            if ((cand - Player.Position).Length < 4.5) continue;

            // Leave 4 crystalline Voronoi mirror shards at departure point
            var departPoly = g.GetWorldBodyPolygon();
            var burst = Level.FracturePolygon(departPoly, g.Position, shardCount: 4,
                seed: (int)(Tick ^ (uint)(g.Id * 193)), materialTag: "ectoplasm", speedScale: 3.4, lifeSec: 1.4);
            Shards.AddRange(burst);

            g.Position = cand;
            g.Velocity = Vector2d.Zero;
            g.NavPath.Clear();
            g.RepathTimer = 0.0;
            g.TeleportCooldown = 4.2;
            g.TeleportBlinkVisualTimer = 0.45;
            g.TrailingWisp.Reset(cand, -g.FacingDir);
            Emit(VigilEventKind.WraithTeleported, cand, g.Name);
            return true;
        }
        return false;
    }

    private void StepShards(double dt)
    {
        for (int i = Shards.Count - 1; i >= 0; i--)
        {
            var s = Shards[i];
            s.LifeRemaining -= dt;
            if (s.LifeRemaining <= 0.0) { Shards.RemoveAt(i); continue; }

            s.VerticalVelocity -= 14.5 * dt;
            s.Height += s.VerticalVelocity * dt;
            if (s.Height <= 0.0)
            {
                s.Height = 0.0;
                s.VerticalVelocity = -s.VerticalVelocity * 0.35;
                s.Velocity *= 0.62;
                s.AngularVelocity *= 0.62;
            }

            var step = s.Velocity * dt;
            var candidate = s.Position + step;
            var resolved = Level.ResolveCircleCollision(candidate, 0.16);
            if ((resolved - candidate).LengthSquared > 1e-6)
            {
                // Reflect shard velocity cleanly off the wall/pillar normal!
                var n = (resolved - candidate).Normalized;
                double vn = s.Velocity.Dot(n);
                if (vn < 0.0)
                    s.Velocity = (s.Velocity - 2.0 * vn * n) * 0.58;
                s.AngularVelocity *= -0.75;
            }
            s.Position = resolved;
            s.Velocity *= 0.96;
            s.Angle += s.AngularVelocity * dt;
        }
    }

    private void CheckPickupsAndRooms()
    {
        for (int i = 0; i < Pickups.Count; i++)
        {
            var p = Pickups[i];
            if (p.Collected) continue;
            if ((Player.Position - p.Position).Length <= 1.25)
            {
                p.Collected = true;
                if (p.GrantsTrap.HasValue)
                {
                    Player.UnlockTrap(p.GrantsTrap.Value);
                    Player.SelectedTrap = p.GrantsTrap.Value;
                }
                if (p.GrantsRelic.HasValue)
                {
                    Player.CollectRelic(p.GrantsRelic.Value);
                }
                Emit(VigilEventKind.PickupCollected, p.Position, p.Label);
                SetBanner($"Gefunden: {p.Label}!", 3.2);
            }
        }

        for (int i = 0; i < Rooms.Count; i++)
        {
            if (Rooms[i].Bounds.Contains(Player.Position) && CurrentRoom.Id != Rooms[i].Id)
            {
                CurrentRoom = Rooms[i];
                SetBanner($"{CurrentRoom.Title} — {CurrentRoom.AmbientHint}", 3.5);
                break;
            }
        }

        if (!VictoryAchieved)
        {
            for (int i = 0; i < Exits.Count; i++)
            {
                var ex = Exits[i];
                if (!ex.CompletesGame) continue;
                if ((Player.Position - ex.Position).Length <= ex.Radius && IsExitUnlocked(ex))
                {
                    VictoryAchieved = true;
                    VictoryReason = $"{LevelTitle} abgeschlossen!";
                    CompletedLevelIds.Add(LevelId);
                    Emit(VigilEventKind.Victory, ex.Position, VictoryReason);
                    Emit(VigilEventKind.GameSaved, ex.Position, "Sieg gespeichert");
                    SetBanner($"{LevelTitle} abgeschlossen! (Gespeichert)", 5.5);
                    break;
                }
            }
        }
    }

    private void Emit(VigilEventKind kind, Vector2d pos, string detail = "") =>
        frameEvents.Add(new VigilEvent(kind, pos, detail));
}
