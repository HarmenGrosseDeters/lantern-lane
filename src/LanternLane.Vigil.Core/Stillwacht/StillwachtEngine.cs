namespace LanternLane.Vigil.Core.Stillwacht;

/// <summary>
/// Pure deterministic Stillwacht Revision 5 game engine (zero Godot dependencies).
/// Emits structured <see cref="StillwachtVisualEvent"/> entries for 2D rendering, particles, and audio.
/// </summary>
public sealed class StillwachtEngine
{
    public StillwachtState State { get; private set; } = new();
    public StillwachtRng Rng { get; private set; }

    private readonly Queue<StillwachtVisualEvent> visualEvents = new();
    private int nextEntityId = 1;

    public StillwachtEngine(uint seed = 101)
    {
        Rng = new StillwachtRng(seed);
    }

    public List<StillwachtVisualEvent> DrainVisualEvents()
    {
        var list = new List<StillwachtVisualEvent>(visualEvents.Count);
        while (visualEvents.Count > 0) list.Add(visualEvents.Dequeue());
        return list;
    }

    private void Emit(StillwachtVisualEventKind kind, string sourceId, string targetId, string text, string colorHex, int amount = 0)
        => visualEvents.Enqueue(new StillwachtVisualEvent(kind, sourceId, targetId, text, colorHex, amount));

    private void EmitFloat(string targetId, string text, string colorHex)
        => Emit(StillwachtVisualEventKind.FloatText, "", targetId, text, colorHex);

    private void EmitSound(string soundKey)
        => Emit(StillwachtVisualEventKind.SoundHint, "", "", soundKey, "#ffffff");

    // =========================================================================
    // 1. HELPERS & STRICT UNIQUE PICKERS
    // =========================================================================

    public bool HasRelic(string id) => State.Relics.Any(r => r.Id == id);
    public bool HasTalent(string id) => State.Talents.Any(t => t.Id == id);
    public bool HasActSabotage(string id) => State.ActSabotages.Contains(id);

    internal void AddActSabotage(string id)
    {
        if (!State.ActSabotages.Contains(id)) State.ActSabotages.Add(id);
    }

    internal void HealPartyFlat(int amount)
    {
        foreach (var h in State.Party)
            h.Hp = Math.Min(h.MaxHp, h.Hp + amount);
    }

    public List<T> PickUnique<T>(IEnumerable<T> pool, int count, Func<T, string> idOf, ISet<string>? excludeIds = null)
    {
        var seen = excludeIds is not null ? new HashSet<string>(excludeIds, StringComparer.Ordinal) : new HashSet<string>(StringComparer.Ordinal);
        var avail = new List<T>();
        foreach (var item in pool)
        {
            string id = idOf(item);
            if (seen.Add(id)) avail.Add(item);
        }
        for (int i = avail.Count - 1; i > 0; i--)
        {
            int j = Rng.NextInt(i + 1);
            (avail[i], avail[j]) = (avail[j], avail[i]);
        }
        return avail.Count <= count ? avail : avail.GetRange(0, count);
    }

    internal RelicDef? PickUniqueRegularRelic()
    {
        var owned = State.Relics.Select(r => r.Id).ToHashSet(StringComparer.Ordinal);
        var picks = PickUnique(StillwachtCatalog.Relics.Where(r => !r.BlackMarket), 1, r => r.Id, owned);
        return picks.Count > 0 ? picks[0] : null;
    }

    public static WeaponSlot MakeWeaponSlot(WeaponDef def) => new() { Def = def };

    public static List<string> WeaponTags(WeaponSlot wSlot)
    {
        var set = new HashSet<string>(wSlot.Def.Tags, StringComparer.Ordinal);
        foreach (string mid in wSlot.Mods)
        {
            var m = StillwachtCatalog.WeaponMods.FirstOrDefault(x => x.Id == mid);
            if (m?.AddTag is not null) set.Add(m.AddTag);
        }
        return [.. set];
    }

    public static bool WeaponHasOil(WeaponSlot wSlot) => wSlot.Def.Oil || wSlot.Mods.Contains("mod_oil");
    public static bool WeaponHasMark(WeaponSlot wSlot) => wSlot.Def.Mark || wSlot.Mods.Contains("mod_mark");

    public static int WeaponBaseNoise(WeaponSlot wSlot)
    {
        int n = wSlot.Def.Noise + wSlot.NoiseMod;
        foreach (string mid in wSlot.Mods)
        {
            var m = StillwachtCatalog.WeaponMods.FirstOrDefault(x => x.Id == mid);
            if (m is not null && m.NoiseDelta != 0) n = Math.Max(0, n + m.NoiseDelta);
        }
        return n;
    }

    public List<WeaponModDef> ModOptionsForWeapon(WeaponSlot? wSlot)
    {
        if (wSlot is null || wSlot.Mods.Count >= 2) return [];
        var tags = WeaponTags(wSlot);
        var eligible = StillwachtCatalog.WeaponMods.Where(m =>
        {
            if (wSlot.Mods.Contains(m.Id)) return false;
            if (m.NeedsTarget && wSlot.Def.Target == WeaponTarget.Self) return false;
            if (m.NeedsDmg && wSlot.Def.Dmg <= 0) return false;
            if (m.NeedsLoud && WeaponBaseNoise(wSlot) <= 0) return false;
            if (m.AddTag is not null && tags.Contains(m.AddTag)) return false;
            if (m.AddOil && WeaponHasOil(wSlot)) return false;
            if (m.AddMark && WeaponHasMark(wSlot)) return false;
            return true;
        });
        return PickUnique(eligible, 3, m => m.Id);
    }

    public static HeroUnit MakeHero(HeroDef def) => new()
    {
        Def = def,
        MaxHp = def.MaxHp,
        Hp = def.MaxHp,
        Armor = def.Armor,
        Weapons = def.StartWeapons.Select(id => MakeWeaponSlot(StillwachtCatalog.Weapon(id))).ToList()
    };

    // =========================================================================
    // 2. RUN INITIALIZATION & DYNAMIC ACT MAP (8 STOPS + BOSS)
    // =========================================================================

    public void InitSelect(uint? newSeed = null)
    {
        if (newSeed.HasValue) Rng = new StillwachtRng(newSeed.Value);
        visualEvents.Clear();
        nextEntityId = 1;
        State = new StillwachtState { Screen = StillwachtScreen.Select };
    }

    public bool TogglePickHero(string heroId)
    {
        if (State.Screen != StillwachtScreen.Select) return false;
        int idx = State.PickedIds.IndexOf(heroId);
        if (idx >= 0) { State.PickedIds.RemoveAt(idx); return true; }
        if (State.PickedIds.Count < 3) { State.PickedIds.Add(heroId); return true; }
        return false;
    }

    public void SetPresetParty(params string[] heroIds)
    {
        State.PickedIds.Clear();
        foreach (string id in heroIds.Take(3)) State.PickedIds.Add(id);
    }

    public bool StartRun(uint? seed = null, IReadOnlyList<string>? heroIds = null)
    {
        if (seed.HasValue) Rng = new StillwachtRng(seed.Value);
        if (heroIds is not null)
        {
            State.PickedIds.Clear();
            foreach (string id in heroIds.Take(3)) State.PickedIds.Add(id);
        }
        if (State.PickedIds.Count != 3) return false;

        uint runSeed = seed ?? Rng.State;
        visualEvents.Clear();
        nextEntityId = 1;
        var picked = State.PickedIds.ToList();
        State = new StillwachtState
        {
            Screen = StillwachtScreen.Map,
            Gold = 32,
            Xp = 0,
            Level = 1,
            Unrest = 0,
            Act = 1,
            RunSeed = runSeed
        };
        State.PickedIds.Clear();
        State.PickedIds.AddRange(picked);
        State.Party = picked.Select(id => MakeHero(StillwachtCatalog.Hero(id))).ToList();
        State.Map = GenerateActMap(1);
        State.MapEvents.Add("Aufbruch in Akt 1 (8 Stationen vor dem Wachthauptmann): Stille Siege (<= 3 Lärm) bringen +12 Gold & Hinterhalt. Auf Reihe 6 wartet Boss-Sabotage!");
        EmitSound("door");
        return true;
    }

    public List<VenueDef> GetActVenueOrder(int act)
    {
        var list = StillwachtCatalog.ActNonBossVenues(act).ToList();
        var vRng = new StillwachtRng(State.RunSeed ^ (uint)(act * 2654435761u));
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = vRng.NextInt(i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
        return list;
    }

    public VenueDef GetEffectiveVenue(MapNode node)
    {
        int act = State.Act;
        if (node.Kind == MapNodeKind.Boss) return StillwachtCatalog.ActBossVenue(act);
        if (node.Visited && !string.IsNullOrEmpty(node.VenueId)) return StillwachtCatalog.Venue(node.VenueId);

        var order = GetActVenueOrder(act);
        if (!string.IsNullOrEmpty(node.VenueId))
        {
            var planned = StillwachtCatalog.Venue(node.VenueId);
            if (planned.Act == act && !planned.IsBoss && !State.ActVisitedVenues.Contains(planned.Id))
                return planned;
        }

        int start = Math.Abs(node.Row + node.Col) % order.Count;
        for (int k = 0; k < order.Count; k++)
        {
            var cand = order[(start + k) % order.Count];
            if (!State.ActVisitedVenues.Contains(cand.Id))
                return cand;
        }

        // All 4 non-boss venues of this Act were visited: pick the least-recently visited one (never back-to-back!)
        foreach (string visitedId in State.ActVisitedVenues)
        {
            if (visitedId == State.LastVenueId) continue;
            var cand = StillwachtCatalog.Venue(visitedId);
            if (cand.Act == act && !cand.IsBoss) return cand;
        }
        return order.FirstOrDefault(v => v.Id != State.LastVenueId) ?? order[0];
    }

    public ActMap GenerateActMap(int act)
    {
        MapNodeKind[][] rowKinds =
        [
            [MapNodeKind.Combat, MapNodeKind.Combat, MapNodeKind.Combat],
            [MapNodeKind.Combat, MapNodeKind.Event, MapNodeKind.Combat],
            [MapNodeKind.Combat, MapNodeKind.Shop, MapNodeKind.Event, MapNodeKind.Combat],
            [MapNodeKind.Camp, MapNodeKind.Event, MapNodeKind.Camp],
            [MapNodeKind.Combat, MapNodeKind.Elite, MapNodeKind.Combat, MapNodeKind.Event],
            [MapNodeKind.Sabotage, MapNodeKind.Combat, MapNodeKind.Sabotage],
            [MapNodeKind.Event, MapNodeKind.Shop, MapNodeKind.Elite, MapNodeKind.Combat],
            [MapNodeKind.Camp, MapNodeKind.Shop, MapNodeKind.Camp],
            [MapNodeKind.Boss]
        ];

        var venueOrder = GetActVenueOrder(act);
        string bossVenueId = StillwachtCatalog.ActBossVenue(act).Id;
        string[] sabPair = act == 1 ? ["sab_horn", "sab_armory"] : ["sab_bellrope", "sab_torches"];
        var rows = new List<List<MapNode>>(rowKinds.Length);
        for (int r = 0; r < rowKinds.Length; r++)
        {
            var nodes = new List<MapNode>(rowKinds[r].Length);
            for (int c = 0; c < rowKinds[r].Length; c++)
            {
                var kind = rowKinds[r][c];
                string? sabId = kind == MapNodeKind.Sabotage ? (c == 0 ? sabPair[0] : sabPair[1]) : null;
                string venueId = kind == MapNodeKind.Boss ? bossVenueId : venueOrder[(r + c) % venueOrder.Count].Id;
                nodes.Add(new MapNode
                {
                    Id = $"a{act}_r{r}_c{c}",
                    Row = r,
                    Col = c,
                    OrigKind = kind,
                    Kind = kind,
                    SabotageId = sabId,
                    VenueId = venueId,
                    Status = MapNodeStatus.Calm
                });
            }
            rows.Add(nodes);
        }

        for (int r = 0; r < rows.Count - 1; r++)
        {
            var cur = rows[r];
            var nxt = rows[r + 1];
            var hasParent = new bool[nxt.Count];
            for (int i = 0; i < cur.Count; i++)
            {
                int mapped = (int)Math.Round((i / (double)Math.Max(1, cur.Count - 1)) * (nxt.Count - 1), MidpointRounding.AwayFromZero);
                var targets = new HashSet<int> { mapped };
                if (nxt.Count > 1)
                {
                    int alt = mapped + (i % 2 == 0 ? 1 : -1);
                    if (alt >= 0 && alt < nxt.Count) targets.Add(alt);
                }
                foreach (int t in targets)
                {
                    cur[i].Next.Add(nxt[t].Id);
                    hasParent[t] = true;
                }
            }
            for (int j = 0; j < nxt.Count; j++)
            {
                if (!hasParent[j])
                {
                    int nearest = Math.Min(cur.Count - 1, (int)Math.Round((j / (double)Math.Max(1, nxt.Count - 1)) * (cur.Count - 1), MidpointRounding.AwayFromZero));
                    cur[nearest].Next.Add(nxt[j].Id);
                }
            }
        }

        return new ActMap { Act = act, Rows = rows };
    }

    public MapNode? FindNode(string? id)
    {
        if (State.Map is null || id is null) return null;
        foreach (var row in State.Map.Rows)
            foreach (var n in row)
                if (n.Id == id) return n;
        return null;
    }

    public List<string> GetReachableIds()
    {
        var map = State.Map;
        if (map is null) return [];
        if (map.CurrentNodeId is null) return map.Rows[0].Select(n => n.Id).ToList();
        var cur = FindNode(map.CurrentNodeId);
        return cur is not null ? [.. cur.Next] : [];
    }

    public List<MapNode> GetReachableFutureNodes()
    {
        var map = State.Map;
        if (map is null) return [];
        var visited = new HashSet<string>(StringComparer.Ordinal);
        var queue = new Queue<MapNode>();
        if (map.CurrentNodeId is null)
        {
            foreach (var n in map.Rows[0]) { visited.Add(n.Id); queue.Enqueue(n); }
        }
        else
        {
            var cur = FindNode(map.CurrentNodeId);
            if (cur is not null)
            {
                foreach (string tid in cur.Next)
                {
                    var tn = FindNode(tid);
                    if (tn is not null && visited.Add(tn.Id)) queue.Enqueue(tn);
                }
            }
        }
        var result = new List<MapNode>();
        while (queue.Count > 0)
        {
            var n = queue.Dequeue();
            if (!n.Visited) result.Add(n);
            foreach (string tid in n.Next)
            {
                var tn = FindNode(tid);
                if (tn is not null && visited.Add(tn.Id)) queue.Enqueue(tn);
            }
        }
        return result;
    }

    public void TriggerAlarmMapShift()
    {
        var map = State.Map;
        if (map is null) return;
        var future = GetReachableFutureNodes().Where(n => n.Kind != MapNodeKind.Boss).ToList();
        if (future.Count == 0) return;

        int reachableCamps = future.Count(n => n.Kind == MapNodeKind.Camp && n.Status != MapNodeStatus.Patrol);
        var patrolCands = future.Where(n =>
            n.Status != MapNodeStatus.Patrol &&
            n.Kind != MapNodeKind.Warehouse &&
            n.Kind != MapNodeKind.BlackMarket &&
            n.Kind != MapNodeKind.Sabotage &&
            !(n.Kind == MapNodeKind.Camp && reachableCamps <= 1)).ToList();

        MapNode? patrolTarget = patrolCands.FirstOrDefault(n => n.Kind is MapNodeKind.Combat or MapNodeKind.Event or MapNodeKind.Shop)
            ?? (patrolCands.Count > 0 ? patrolCands[0] : null);
        if (patrolTarget is not null)
        {
            patrolTarget.Status = MapNodeStatus.Patrol;
            State.MapEvents.Add($"ALARM-FOLGE: Eine Patrouille rückt auf Station {patrolTarget.Row + 1} vor (erzwingt Patrouillen-Gefecht)!");
        }

        var whTarget = future.FirstOrDefault(n =>
            n != patrolTarget &&
            n.Status != MapNodeStatus.Patrol &&
            n.Kind != MapNodeKind.Warehouse &&
            n.Kind != MapNodeKind.BlackMarket &&
            n.Kind != MapNodeKind.Sabotage &&
            n.Kind != MapNodeKind.Camp &&
            (patrolTarget is null || n.Col != patrolTarget.Col))
            ?? future.FirstOrDefault(n =>
                n != patrolTarget &&
                n.Kind is MapNodeKind.Combat or MapNodeKind.Event);
        if (whTarget is not null)
        {
            whTarget.Kind = MapNodeKind.Warehouse;
            whTarget.Status = MapNodeStatus.Calm;
            State.MapEvents.Add($"ALARM-CHANCE: Wachen ziehen ab — ein ungesichertes Lager auf Station {whTarget.Row + 1} lockt mit Extra-Beute!");
        }
    }

    public void SyncUnrestMapEffects()
    {
        var map = State.Map;
        if (map is null) return;
        var future = GetReachableFutureNodes();
        if (State.Unrest >= 4)
        {
            foreach (var n in future)
            {
                if (n.Kind == MapNodeKind.Shop && n.OrigKind == MapNodeKind.Shop)
                    n.Kind = MapNodeKind.BlackMarket;
            }
            if (!future.Any(n => n.Kind == MapNodeKind.BlackMarket))
            {
                var cand = future.FirstOrDefault(n =>
                    n.Kind != MapNodeKind.Boss &&
                    n.Kind != MapNodeKind.Warehouse &&
                    n.Kind != MapNodeKind.Sabotage &&
                    n.Kind != MapNodeKind.Camp &&
                    n.Status != MapNodeStatus.Patrol);
                if (cand is not null) cand.Kind = MapNodeKind.BlackMarket;
            }
        }
        else
        {
            foreach (var n in future)
            {
                if (n.Kind == MapNodeKind.BlackMarket) n.Kind = n.OrigKind;
            }
        }
    }

    // =========================================================================
    // 3. DETERMINISTIC COMBAT ENGINE (Rev. 5)
    // =========================================================================

    public int NoiseFloor(int turn, bool isBoss)
    {
        int start = isBoss ? (HasActSabotage("sab_bellrope") ? 8 : 6) : 4;
        return turn >= start ? Math.Min(12, (turn - start + 1) * 2) : 0;
    }

    public EnemyUnit MakeEnemy(string kind, int act, int row, double extraScale = 1.0, bool isReinforcement = false, bool eliteMod = false)
    {
        double sc = (1.0 + (act - 1) * 0.66 + row * 0.078) * extraScale;
        var d = StillwachtCatalog.EnemyArchetypes[kind];
        int hp = (int)Math.Round(d.Hp * sc, MidpointRounding.AwayFromZero);
        int atk = (int)Math.Round(d.Atk * sc, MidpointRounding.AwayFromZero);
        return new EnemyUnit
        {
            Id = $"e_{nextEntityId++}",
            Kind = kind,
            Name = (isReinforcement ? "Verstärkung: " : "") + d.Name,
            Hp = hp,
            MaxHp = hp,
            Atk = atk,
            Armor = d.Armor,
            MaxArmor = d.Armor,
            IsBoss = d.IsBoss,
            ColorHex = d.ColorHex,
            Pattern = d.Pattern,
            IsReinforcement = isReinforcement,
            Riposte = eliteMod && kind is "guard" or "ringer" ? 4 : 0
        };
    }

    private List<EnemyUnit> CreateEncounter(MapNode node)
    {
        int act = State.Act, r = node.Row;
        var list = new List<EnemyUnit>();
        if (node.Kind == MapNodeKind.Boss)
        {
            if (act == 1)
            {
                var b1 = MakeEnemy("boss1", 1, r, 1.0);
                var sc = MakeEnemy("scout", 1, r, 1.0);
                if (HasActSabotage("sab_horn")) b1.Sabotaged = true;
                if (HasActSabotage("sab_armory"))
                {
                    b1.Sabotaged = true;
                    b1.Armor = 0;
                    b1.MaxArmor = 1;
                    b1.Oil = true;
                    b1.OilBy = null;
                    b1.OilByAp = false;
                }
                list.Add(b1);
                list.Add(sc);
            }
            else
            {
                var b2 = MakeEnemy("boss2", 2, r, 1.0);
                var tr = MakeEnemy("torch", 2, r, 1.0);
                var sc = MakeEnemy("scout", 2, r, 1.0);
                if (HasActSabotage("sab_bellrope")) b2.Sabotaged = true;
                if (HasActSabotage("sab_torches"))
                {
                    b2.Sabotaged = true;
                    b2.Oil = true;
                    b2.OilBy = null;
                    b2.OilByAp = false;
                    b2.ImmunityDisabledUntilTurn = 4;
                    tr.Extinguished = true;
                    tr.Hp = (int)Math.Round(tr.Hp * 0.6, MidpointRounding.AwayFromZero);
                    tr.MaxHp = tr.Hp;
                }
                list.Add(b2);
                list.Add(tr);
                list.Add(sc);
            }
        }
        else if (node.Kind == MapNodeKind.Elite || node.Status is MapNodeStatus.Patrol or MapNodeStatus.Locked)
        {
            double m = node.Kind == MapNodeKind.Elite ? 1.12 : 1.04;
            list.Add(MakeEnemy("guard", act, r, m, false, true));
            list.Add(MakeEnemy("torch", act, r, m));
            list.Add(MakeEnemy("crossbow", act, r, m));
        }
        else
        {
            string[][] setups =
            [
                ["guard", "scout"],
                ["hound", "crossbow"],
                ["guard", "scout"],
                ["guard", "scout", "torch"],
                ["hound", "crossbow", "torch"],
                ["guard", "scout", "ringer"],
                ["hound", "crossbow", "ringer"],
                ["guard", "torch", "ringer"]
            ];
            foreach (string k in setups[(r + (act - 1) * 2) % setups.Length])
                list.Add(MakeEnemy(k, act, r, 1.0));
        }

        if (node.Status is MapNodeStatus.Alert or MapNodeStatus.Patrol)
        {
            foreach (var e in list) e.Block += 4;
        }
        return list;
    }

    public EnemyIntent BuildIntentForIndex(EnemyUnit e, int idx, bool ambushTurn1)
    {
        string p = e.Pattern[idx % e.Pattern.Length];
        if (ambushTurn1 && p is "alarm" or "bark" or "bell_alarm" or "rally")
            return new EnemyIntent { Kind = EnemyIntentKind.Surprised, Label = "Überrascht (zögert)" };

        return p switch
        {
            "alarm" => new EnemyIntent { Kind = EnemyIntentKind.Alarm, NoiseAdd = 5, IsAlarm = true, Label = "ALARM (+5 Lärm!)" },
            "bark" => new EnemyIntent { Kind = EnemyIntentKind.Alarm, NoiseAdd = 3, Dmg = 6, TargetSlot = 0, IsAlarm = true, Label = "Gebell (+3 Lärm) & 6 -> Front" },
            "bell_alarm" when e.Kind == "boss2" && HasActSabotage("sab_bellrope") =>
                new EnemyIntent { Kind = EnemyIntentKind.SabotagedBell, NoiseAdd = 0, BlkSelf = 2, Label = "SEIL GEKAPPT (+2 Block, 0 Lärm!)" },
            "bell_alarm" =>
                new EnemyIntent { Kind = EnemyIntentKind.Alarm, NoiseAdd = 6, BlkAll = 5, IsAlarm = true, Label = "STURMGLOCKE (+6 Lärm, +5 Block alle)" },
            "rally" when e.Kind == "boss1" && HasActSabotage("sab_horn") =>
                new EnemyIntent { Kind = EnemyIntentKind.Rally, NoiseAdd = 0, NoSummon = true, Label = "HORN VERSTOPFT (+1 Rüst., kein Späher)" },
            "rally" =>
                new EnemyIntent { Kind = EnemyIntentKind.Rally, NoiseAdd = 4, IsAlarm = true, Label = "SAMMELRUF (+1 Rüst., ruft Späher, +4 Lärm)" },
            "front" => new EnemyIntent { Kind = EnemyIntentKind.Single, TargetSlot = 0, Dmg = e.Atk, Label = $"{e.Atk} -> Front" },
            "bleed_front" => new EnemyIntent { Kind = EnemyIntentKind.Single, TargetSlot = 0, Dmg = e.Atk, Bleed = 3, Label = $"{e.Atk} + 3 Blutung -> Front" },
            "front_guard" => new EnemyIntent { Kind = EnemyIntentKind.Single, TargetSlot = 0, Dmg = e.Atk, BlkSelf = 6, Label = $"{e.Atk} -> Front + 6 Block" },
            "mid" => new EnemyIntent { Kind = EnemyIntentKind.Single, TargetSlot = 1, Dmg = e.Atk, BloodTrail = e.Kind == "crossbow", Label = $"{e.Atk}{(e.Kind == "crossbow" ? " (+6 Blut)" : "")} -> Mitte" },
            "back" => new EnemyIntent { Kind = EnemyIntentKind.Single, TargetSlot = 2, Dmg = e.Atk, BloodTrail = e.Kind == "crossbow", Label = $"{e.Atk}{(e.Kind == "crossbow" ? " (+6 Blut)" : "")} -> Back" },
            "aoe" => new EnemyIntent { Kind = EnemyIntentKind.Aoe, Dmg = (int)Math.Round(e.Atk * 0.72, MidpointRounding.AwayFromZero), Label = $"{(int)Math.Round(e.Atk * 0.72, MidpointRounding.AwayFromZero)} -> ALLE" },
            _ => new EnemyIntent { Kind = EnemyIntentKind.Single, TargetSlot = 0, Dmg = e.Atk, Label = $"{e.Atk} -> Front" }
        };
    }

    public bool IsEnemyCovered(EnemyUnit? e)
    {
        var c = State.Combat;
        if (c is null || e is null || e.Hp <= 0 || e.Kind != "scout") return false;
        return c.Enemies.Any(g => g.Hp > 0 && g.Kind == "guard" && !g.CoverBroken && !g.Stunned);
    }

    public bool HasResonanceRinger()
    {
        var c = State.Combat;
        return c is not null && c.Enemies.Any(e => e.Hp > 0 && e.Kind == "ringer" && !e.Silenced && !e.Stunned);
    }

    public int FindFirstTargetableEnemyIdx()
    {
        var c = State.Combat;
        if (c is null) return -1;
        for (int i = 0; i < c.Enemies.Count; i++)
            if (c.Enemies[i].Hp > 0 && !IsEnemyCovered(c.Enemies[i])) return i;
        for (int i = 0; i < c.Enemies.Count; i++)
            if (c.Enemies[i].Hp > 0) return i;
        return -1;
    }

    public AlleyPropState CreateAlleyProp(MapNode node)
    {
        int idx = (node.Row + (State.Act - 1) * 2 + node.Col) % StillwachtCatalog.AlleyProps.Count;
        return new AlleyPropState { Def = StillwachtCatalog.AlleyProps[idx] };
    }

    public RatSwarmTarget? GetRatSwarmTarget()
    {
        var c = State.Combat;
        if (c is null) return null;
        RatSwarmTarget? best = null;
        foreach (var e in c.Enemies)
            if (e.Hp > 0 && (best is null || e.Hp < best.Hp)) best = new RatSwarmTarget(true, e, null);
        foreach (var h in State.Party)
            if (h.Hp > 0 && (best is null || h.Hp < best.Hp)) best = new RatSwarmTarget(false, null, h);
        return best;
    }

    public EnemyUnit? FindFriendlyFireTarget(EnemyUnit? attacker)
    {
        var c = State.Combat;
        if (c is null || attacker is null || attacker.Hp <= 0 || attacker.Kind != "crossbow" || attacker.Stunned || attacker.Silenced)
            return null;
        return c.Enemies.FirstOrDefault(ally => ally != attacker && ally.Hp > 0 && ally.Slipped);
    }

    private void HandleEnemyDeathSpillover(CombatState c, EnemyUnit deadEnemy, HeroUnit? killerHero)
    {
        if (deadEnemy.Hp > 0 || deadEnemy.SpilledOnDeath) return;
        deadEnemy.SpilledOnDeath = true;
        bool hadOil = deadEnemy.Oil;
        int hadBurn = deadEnemy.Burn;
        int hadBleed = deadEnemy.Bleed;
        if (!hadOil && hadBurn <= 0 && hadBleed <= 0) return;

        int idx = c.Enemies.IndexOf(deadEnemy);
        EnemyUnit? nb = null;
        int bestDist = int.MaxValue;
        for (int i = 0; i < c.Enemies.Count; i++)
        {
            var cand = c.Enemies[i];
            if (cand == deadEnemy || cand.Hp <= 0) continue;
            int dist = Math.Abs(i - idx);
            if (dist < bestDist || (dist == bestDist && i > idx)) { bestDist = dist; nb = cand; }
        }
        if (nb is null) return;

        var parts = new List<string>();
        if (hadOil && !nb.Oil)
        {
            nb.Oil = true;
            nb.OilBy = killerHero?.Id ?? deadEnemy.OilBy;
            nb.OilByAp = killerHero is not null || deadEnemy.OilByAp;
            parts.Add("Öl");
        }
        if (hadBurn > 0)
        {
            int bAdd = Math.Max(1, (hadBurn + 1) / 2);
            nb.Burn += bAdd;
            parts.Add($"Brand+{bAdd}");
        }
        if (hadBleed > 0)
        {
            int blAdd = Math.Max(1, (hadBleed + 1) / 2);
            nb.Bleed += blAdd;
            nb.BleedBy = killerHero?.Id ?? deadEnemy.BleedBy;
            nb.BleedByAp = killerHero is not null || deadEnemy.BleedByAp;
            parts.Add($"Blut+{blAdd}");
        }
        if (parts.Count > 0)
        {
            string joined = string.Join(" ", parts);
            Emit(StillwachtVisualEventKind.Spillover, deadEnemy.Id, nb.Id, joined, "#ffd166");
            EmitFloat(nb.Id, $"Überschwappen: {joined}", "#ffd166");
            c.Log.Add($"{deadEnemy.Name} fällt — {string.Join(", ", parts)} schwappt auf {nb.Name} über!");
        }
    }

    private void FlushDeathSpillovers(CombatState c, HeroUnit? killerHero)
    {
        foreach (var e in c.Enemies)
            if (e.Hp <= 0 && !e.SpilledOnDeath) HandleEnemyDeathSpillover(c, e, killerHero);
    }

    public bool TriggerAlleyProp(HeroUnit? hero, IReadOnlyList<string>? tags = null, string? sourceLabel = null)
    {
        var c = State.Combat;
        var prop = c?.Prop;
        if (c is null || prop is null || prop.Triggered) return false;

        var alive = c.Enemies.Where(e => e.Hp > 0).ToList();
        prop.Triggered = true;
        c.SelectedProp = false;

        if (prop.Id == "prop_tar")
        {
            bool isFire = tags is not null && tags.Contains("fire");
            foreach (var e in alive)
            {
                if (isFire)
                {
                    int d = 9 + (HasRelic("oil_lamp") ? 5 : 0);
                    int blk = Math.Min(e.Block, d);
                    e.Block -= blk;
                    int loss = d - blk;
                    e.Hp = Math.Max(0, e.Hp - loss);
                    e.Burn += 3;
                    e.Oil = false;
                    EmitFloat(e.Id, $"Teerfass -{loss} +3 Brand", "#ff9440");
                }
                else
                {
                    e.Oil = true;
                    e.OilBy = hero?.Id;
                    e.OilByAp = hero is not null;
                    EmitFloat(e.Id, "+Öl (Fass)", "#c49ae8");
                }
            }
            Emit(StillwachtVisualEventKind.PropTrigger, hero is not null ? $"h_{hero.Id}" : "env", "prop", prop.Id, isFire ? "#ff9440" : "#c49ae8");
            EmitSound(isFire ? "thump" : "glass");
            if (isFire)
            {
                int extraN = HasRelic("oil_lamp") ? 1 : 2;
                if (hero?.Def.PassiveId == "muffled_shot") extraN = Math.Max(0, extraN - 1);
                if (extraN > 0) AddNoise(extraN, "Teerfass explodiert in Ketten-Stichflamme!", true);
                else c.Log.Add("Teerfass explodiert in Ketten-Stichflamme!");
            }
            else
            {
                c.Log.Add("Teerfass zerborsten — ALLE Gegner sind in Öl getränkt!");
            }
            FlushDeathSpillovers(c, hero);
            return true;
        }

        if (prop.Id == "prop_lantern")
        {
            var front = alive.Count > 0 ? alive[0] : null;
            Emit(StillwachtVisualEventKind.PropTrigger, "prop", front?.Id ?? "", prop.Id, "#ffd166");
            EmitSound("glass");
            if (front is not null)
            {
                int blk = Math.Min(front.Block, 10);
                front.Block -= blk;
                int loss = 10 - blk;
                front.Hp = Math.Max(0, front.Hp - loss);
                front.Burn += 3;
                front.Stunned = true;
                EmitFloat(front.Id, $"Laterne -{loss} +3 Brand STUN", "#ffd166");
                c.Log.Add($"Hängelaterne stürzt{(sourceLabel is not null ? $" ({sourceLabel})" : "")} auf {front.Name}: -{loss} HP, 3 Brand & Betäubt!");
                FlushDeathSpillovers(c, hero);
            }
            else
            {
                c.Log.Add("Hängelaterne zerschellt auf dem leeren Pflaster.");
            }
            return true;
        }

        if (prop.Id == "prop_rats")
        {
            prop.Released = true;
            Emit(StillwachtVisualEventKind.PropTrigger, "prop", "", prop.Id, "#e8776e");
            EmitSound("latch");
            c.Log.Add($"Rattenkäfig springt auf{(sourceLabel is not null ? $" ({sourceLabel})" : "")} — der Schwarm beißt ab jetzt jede Runde die schwächste Einheit!");
            return true;
        }

        if (prop.Id == "prop_steam")
        {
            Emit(StillwachtVisualEventKind.PropTrigger, "prop", "", prop.Id, "#7ec487");
            EmitSound("cloth");
            foreach (var a in State.Party)
            {
                if (a.Hp > 0)
                {
                    a.Dodge = Math.Min(2, a.Dodge + 1);
                    EmitFloat($"h_{a.Id}", "+1 Ausweichen", "#7ec487");
                }
            }
            foreach (var e in alive)
            {
                e.Burn = 0;
                if (e.Kind == "torch")
                {
                    e.Extinguished = true;
                    EmitFloat(e.Id, "Fackel aus!", "#7ec487");
                }
            }
            c.Log.Add("Dampfventil geöffnet: +1 Ausweichen für alle Helden, alle Brände & Fackeln erloschen!");
            return true;
        }

        return false;
    }

    public void StartCombat(MapNode node)
    {
        var venue = GetEffectiveVenue(node);
        node.VenueId = venue.Id;
        if (!venue.IsBoss)
        {
            State.ActVisitedVenues.Remove(venue.Id);
            State.ActVisitedVenues.Add(venue.Id);
        }
        State.LastVenueId = venue.Id;

        var enemies = CreateEncounter(node);
        var prop = CreateAlleyProp(node);
        bool isAmbush = State.NextAmbush;
        State.NextAmbush = false;
        bool markAll = State.NextMarkAll;
        State.NextMarkAll = false;
        int startNoise = State.Unrest >= 3 ? Math.Min(2, State.Unrest - 2) : 0;
        if (State.NextSilentBonus) { startNoise = 0; State.NextSilentBonus = false; }

        var initLog = new List<string>
        {
            $"Schauplatz: {venue.Name} — {venue.Subtitle}.",
            isAmbush
                ? "Hinterhalt (aus stillem Sieg)! +1 AP in Runde 1 & Gegner zögern bei Alarm."
                : $"Gefecht gestartet (Start-Lärm: {startNoise}/12).",
            $"Requisit vor Ort: {prop.Name}."
        };
        if (node.Kind == MapNodeKind.Boss && State.ActSabotages.Count > 0)
        {
            string badges = string.Join(", ", State.ActSabotages.Select(id => StillwachtCatalog.Sabotages.TryGetValue(id, out var sd) ? sd.Badge : id));
            initLog.Add($"Sabotage aktiv: {badges}!");
        }
        if (markAll) initLog.Add("Schlafkraut wirkt: Alle Gegner starten mit Markiert!");

        int selHero = State.Party.FindIndex(h => h.Hp > 0);
        if (selHero < 0) selHero = 0;

        State.Combat = new CombatState
        {
            Node = node,
            Venue = venue,
            Enemies = enemies,
            Prop = prop,
            Turn = 1,
            IsBoss = node.Kind == MapNodeKind.Boss,
            Noise = startNoise,
            PeakNoise = startNoise,
            Ap = 3,
            MaxAp = 3,
            Ambush = isAmbush,
            SelectedHero = selHero,
            SelectedEnemy = 0,
            Log = initLog
        };
        State.UndoStack.Clear();

        foreach (var h in State.Party)
        {
            h.Block = 0;
            h.Bleed = 0;
            h.Acted = false;
            h.ChargedHeavy = false;
            h.Dodge = h.Def.PassiveId == "swift_start" ? 1 : 0;
        }
        if ((isAmbush && HasRelic("ambush_horn")) || markAll)
            foreach (var e in enemies) { e.Mark = true; e.MarkBy = null; e.MarkByAp = false; }
        if (HasTalent("t_mark_start") && enemies.Count > 0)
        {
            enemies[0].Mark = true;
            enemies[0].MarkBy = null;
            enemies[0].MarkByAp = false;
        }

        BeginPlayerTurn(true);
        if (State.Combat is not null) State.Screen = StillwachtScreen.Combat;
        EmitSound("door");
    }

    public int EffectiveArmor(int heroIdx)
    {
        if (heroIdx < 0 || heroIdx >= State.Party.Count) return 0;
        var h = State.Party[heroIdx];
        return h.Armor + (heroIdx == 0 && HasRelic("iron_buckler") ? 2 : 0);
    }

    private void BeginPlayerTurn(bool isFirst)
    {
        var c = State.Combat;
        if (c is null) return;
        State.UndoStack.Clear();
        c.ChainApUsed = false;
        c.ReactionsThisTurn = 0;
        c.SelectedProp = false;
        int dodgeBonusAp = c.NextTurnDodgeAp ? 1 : 0;
        c.NextTurnDodgeAp = false;
        c.MaxAp = 3 + (isFirst && c.Ambush ? 1 : 0) + dodgeBonusAp;
        c.Ap = c.MaxAp;
        if (dodgeBonusAp > 0) c.Log.Add("Ausweich-Konter: +1 Bonus-AP diese Runde!");

        int fl = NoiseFloor(c.Turn, c.IsBoss);
        if (c.Noise < fl) c.Noise = fl;
        if (c.Noise >= 4 && c.Prop.Id == "prop_lantern" && !c.Prop.Triggered)
        {
            TriggerAlleyProp(null, null, "Lärm-Boden >= 4");
            if (CheckCombatEnd(false)) return;
        }

        foreach (var h in State.Party)
        {
            if (h.Hp <= 0) continue;
            if (!isFirst) h.Block = 0;
            if (c.Noise >= 8 && HasRelic("bm_iron_nerves")) h.Block += 4;
            h.Acted = false;
            foreach (var w in h.Weapons) w.Used = false;
        }
        foreach (var e in c.Enemies)
        {
            if (e.Hp <= 0) continue;
            e.Silenced = false;
            e.Slipped = false;
            e.Stunned = false;
            e.Intent = BuildIntentForIndex(e, e.TurnIdx, isFirst && c.Ambush);
            e.NextIntent = BuildIntentForIndex(e, e.TurnIdx + 1, false);
        }

        if (c.SelectedHero < 0 || c.SelectedHero >= State.Party.Count || State.Party[c.SelectedHero].Hp <= 0)
            c.SelectedHero = Math.Max(0, State.Party.FindIndex(h => h.Hp > 0));
        if (c.SelectedEnemy < 0 || c.SelectedEnemy >= c.Enemies.Count || c.Enemies[c.SelectedEnemy].Hp <= 0 || IsEnemyCovered(c.Enemies[c.SelectedEnemy]))
            c.SelectedEnemy = FindFirstTargetableEnemyIdx();
    }

    private void PushUndoSnapshot()
    {
        if (State.Combat is null) return;
        State.UndoStack.Add(new CombatUndoSnapshot(
            State.Combat.Clone(),
            State.Party.Select(h => h.Clone()).ToList(),
            Rng.State,
            nextEntityId));
    }

    public bool UndoAction()
    {
        if (State.Combat is null || State.UndoStack.Count == 0) return false;
        var snap = State.UndoStack[^1];
        State.UndoStack.RemoveAt(State.UndoStack.Count - 1);
        State.Combat = snap.Combat;
        State.Party = snap.Party;
        Rng.State = snap.RngState;
        nextEntityId = snap.NextEntityId;
        EmitSound("latch");
        return true;
    }

    public WeaponPreview PreviewWeapon(HeroUnit h, WeaponSlot wSlot, EnemyUnit? target, int reactionOffset = 0, bool skipOilHandsNoise = false)
    {
        var c = State.Combat!;
        var w = wSlot.Def;
        var tags = WeaponTags(wSlot);
        int dmg = w.Dmg > 0 ? w.Dmg + wSlot.BonusDmg : 0;
        if (dmg > 0 && c.Noise >= 8 && HasRelic("bm_iron_nerves")) dmg += 3;

        int baseNoise = WeaponBaseNoise(wSlot);
        bool usesHeavyCharge = false;
        if (h.ChargedHeavy && tags.Contains("heavy") && dmg > 0)
        {
            dmg += 5;
            baseNoise = Math.Min(0, baseNoise);
            usesHeavyCharge = true;
        }
        if (w.Target != WeaponTarget.Self && baseNoise > 0 && !c.FirstAttackDone && HasRelic("velvet_boots"))
            baseNoise = 0;

        bool usedMuffledShot = false;
        if (tags.Contains("loud") && baseNoise > 1 && !c.FirstLoudDone && h.Def.PassiveId == "muffled_shot")
        {
            baseNoise = Math.Max(1, baseNoise - 1);
            usedMuffledShot = true;
        }
        if (tags.Contains("loud") && baseNoise > 1 && HasRelic("powder_wadding"))
            baseNoise = Math.Max(1, baseNoise - 1);

        int resonanceAdd = baseNoise >= 2 && HasResonanceRinger() ? 1 : 0;
        baseNoise += resonanceAdd;

        var reactions = new List<string>();
        var blockedByImmunity = new List<string>();
        int reactionNoise = 0, extraAoe = 0, extraBurn = 0, extraBleed = 0, extraArmorBreak = 0;
        bool silences = false, slips = false, grantsChainAp = false, echoSilenceHush = false;
        bool echo = h.QuirkId == "q_echo";
        bool chainAmpActive = HasTalent("t_chain_amp") && (c.ReactionsThisTurn + reactionOffset) >= 1;

        if (target is not null && target.Hp > 0 && w.Target != WeaponTarget.Self)
        {
            bool CanTrigger(string rName)
            {
                if (target.ImmuneReaction == rName) { blockedByImmunity.Add(rName); return false; }
                return true;
            }

            if (target.Oil && tags.Contains("heavy") && CanTrigger("AUSGERUTSCHT!"))
            {
                dmg += (echo ? 10 : 5) + (chainAmpActive ? 6 : 0);
                slips = true;
                if (echo) extraArmorBreak += 1;
                if (HasTalent("t_slip_bleed")) extraBleed += echo ? 8 : 4;
                reactions.Add("AUSGERUTSCHT!");
                if (target.OilByAp && target.OilBy is not null && target.OilBy != h.Id) grantsChainAp = true;
            }
            if (target.Mark && tags.Contains("precise") && dmg > 0 && CanTrigger("MEUCHELSCHLAG!"))
            {
                double mult = (HasRelic("shadow_ink") ? 2.5 : 2.0) + (echo ? 0.5 : 0.0);
                dmg = (int)Math.Round(dmg * mult, MidpointRounding.AwayFromZero) + (h.Def.PassiveId == "assassin" ? 4 : 0) + (chainAmpActive ? 6 : 0);
                reactions.Add("MEUCHELSCHLAG!");
                if (target.MarkByAp && target.MarkBy is not null && target.MarkBy != h.Id) grantsChainAp = true;
            }
            if (target.Oil && tags.Contains("fire") && CanTrigger("STICHFLAMME!"))
            {
                dmg += (echo ? 18 : 9) + (HasRelic("oil_lamp") ? 5 : 0) + (chainAmpActive ? 6 : 0);
                extraAoe = echo ? 10 : 5;
                extraBurn = echo ? 6 : 3;
                if (!chainAmpActive) reactionNoise += HasRelic("oil_lamp") ? 1 : 2;
                reactions.Add("STICHFLAMME!");
                if (target.OilByAp && target.OilBy is not null && target.OilBy != h.Id) grantsChainAp = true;
            }
            if ((target.Bleed > 0 || target.Mark) && tags.Contains("gag") && CanTrigger("VERSTUMMT!"))
            {
                silences = true;
                if (HasTalent("t_gag_dmg")) dmg += echo ? 16 : 8;
                if (chainAmpActive) dmg += 6;
                if (echo) echoSilenceHush = true;
                reactions.Add("VERSTUMMT!");
                bool fromMark = target.Mark && target.MarkByAp && target.MarkBy is not null && target.MarkBy != h.Id;
                bool fromBleed = target.Bleed > 0 && target.BleedByAp && target.BleedBy is not null && target.BleedBy != h.Id;
                if (fromMark || fromBleed) grantsChainAp = true;
            }
        }

        if (c.ChainApUsed) grantsChainAp = false;
        if (h.Def.PassiveId == "muffled_shot" && reactions.Count > 0 && reactionNoise > 0)
            reactionNoise = Math.Max(0, reactionNoise - 1);
        if (echo && reactions.Count > 0) reactionNoise += 2;
        if (!skipOilHandsNoise && h.QuirkId == "q_oilhands" && target is not null && target.Hp > 0 && w.Target != WeaponTarget.Self && reactions.Count == 0)
            reactionNoise += 1;

        return new WeaponPreview
        {
            Dmg = dmg,
            BaseNoise = baseNoise,
            ReactionNoise = reactionNoise,
            ResonanceAdd = resonanceAdd,
            UsesHeavyCharge = usesHeavyCharge,
            UsedMuffledShot = usedMuffledShot,
            ExtraArmorBreak = extraArmorBreak,
            EchoSilenceHush = echoSilenceHush,
            Reactions = reactions,
            BlockedByImmunity = blockedByImmunity,
            ExtraAoe = extraAoe,
            ExtraBurn = extraBurn,
            ExtraBleed = extraBleed,
            Silences = silences,
            Slips = slips,
            GrantsChainAp = grantsChainAp
        };
    }

    public WeaponPreview PreviewWeaponCard(HeroUnit h, WeaponSlot wSlot, EnemyUnit? primary)
    {
        var c = State.Combat!;
        if (c.SelectedProp && !c.Prop.Triggered && wSlot.Def.Target != WeaponTarget.Self)
        {
            var basePv = PreviewWeapon(h, wSlot, null);
            var tags = WeaponTags(wSlot);
            int extraN = 0;
            string propHint;
            if (c.Prop.Id == "prop_tar" && tags.Contains("fire"))
            {
                extraN = HasRelic("oil_lamp") ? 1 : 2;
                if (h.Def.PassiveId == "muffled_shot") extraN = Math.Max(0, extraN - 1);
                propHint = "Sprengt Teerfass (Ketten-Stichflamme alle!)";
            }
            else if (c.Prop.Id == "prop_tar") propHint = "Zerschlägt Teerfass (ALLE Gegner +Öl!)";
            else if (c.Prop.Id == "prop_lantern") propHint = "Stürzt Laterne auf vordersten Gegner (10 + 3 Brand + STUN)!";
            else if (c.Prop.Id == "prop_rats") propHint = "Öffnet Rattenkäfig (beißt schwächste Einheit!)";
            else propHint = "Öffnet Dampfventil (+1 Ausweichen alle, löscht Brand/Fackel!)";

            return new WeaponPreview
            {
                Dmg = 0,
                BaseNoise = basePv.BaseNoise,
                ReactionNoise = extraN,
                ResonanceAdd = basePv.ResonanceAdd,
                UsesHeavyCharge = basePv.UsesHeavyCharge,
                UsedMuffledShot = basePv.UsedMuffledShot,
                PropHint = propHint
            };
        }

        if (wSlot.Def.Target != WeaponTarget.All) return PreviewWeapon(h, wSlot, primary);

        var alive = c.Enemies.Where(e => e.Hp > 0).ToList();
        if (alive.Count == 0) return PreviewWeapon(h, wSlot, null);

        var b = PreviewWeapon(h, wSlot, null);
        var allReactions = new List<string>();
        var allBlocked = new List<string>();
        int totalReactionNoise = 0, reactedCount = 0, maxDmg = b.Dmg;
        bool grantsChainAp = false;

        foreach (var e in alive)
        {
            var pv = PreviewWeapon(h, wSlot, e, reactionOffset: reactedCount, skipOilHandsNoise: true);
            if (pv.Reactions.Count > 0)
            {
                reactedCount++;
                foreach (string r in pv.Reactions) if (!allReactions.Contains(r)) allReactions.Add(r);
            }
            foreach (string bl in pv.BlockedByImmunity) if (!allBlocked.Contains(bl)) allBlocked.Add(bl);
            totalReactionNoise += pv.ReactionNoise;
            if (pv.GrantsChainAp) grantsChainAp = true;
            if (pv.Dmg > maxDmg) maxDmg = pv.Dmg;
        }
        if (h.QuirkId == "q_oilhands" && reactedCount == 0) totalReactionNoise += 1;

        return new WeaponPreview
        {
            Dmg = maxDmg,
            BaseNoise = b.BaseNoise,
            ReactionNoise = totalReactionNoise,
            ResonanceAdd = b.ResonanceAdd,
            UsesHeavyCharge = b.UsesHeavyCharge,
            UsedMuffledShot = b.UsedMuffledShot,
            Reactions = allReactions,
            BlockedByImmunity = allBlocked,
            GrantsChainAp = grantsChainAp
        };
    }

    private bool AddNoise(int delta, string? reason, bool allowImmediate12)
    {
        var c = State.Combat;
        if (c is null || delta == 0) return false;
        int fl = NoiseFloor(c.Turn, c.IsBoss);
        if (delta < 0)
        {
            if (c.Noise >= 8) return false;
            int before = c.Noise;
            c.Noise = Math.Max(fl, c.Noise + delta);
            return c.Noise < before;
        }
        c.Noise = Math.Min(12, c.Noise + delta);
        if (reason is not null) c.Log.Add($"{reason} (Lärm {c.Noise}/12)");

        if (c.Noise >= 4 && c.Prop.Id == "prop_lantern" && !c.Prop.Triggered)
            TriggerAlleyProp(null, null, "Lärm >= 4");

        if (allowImmediate12 && c.Noise >= 12 && !c.Spawned12)
        {
            c.Spawned12 = true;
            c.PeakNoise = 12;
            var reinf = MakeEnemy("ringer", State.Act, c.Node.Row, 1.1, true, true);
            reinf.Intent = BuildIntentForIndex(reinf, 0, false);
            reinf.NextIntent = BuildIntentForIndex(reinf, 1, false);
            c.Enemies.Add(reinf);
            Emit(StillwachtVisualEventKind.Alarm, "env", reinf.Id, "HETZJAGD (12)!", "#ff5c5c", 12);
            EmitSound("bell");
            c.Log.Add("HETZJAGD (Lärm 12)! Sofortige Verstärkung: Verfolger-Glockenläuter!");
        }
        return true;
    }

    public int MaxSwapsPerCombat() => State.Party.Any(h => h.Hp > 0 && h.QuirkId == "q_pyro_swap") ? 2 : 1;

    public bool SwapPositions(int aIdx, int bIdx)
    {
        var c = State.Combat;
        int maxSw = MaxSwapsPerCombat();
        if (c is null || c.SwapsUsed >= maxSw || aIdx == bIdx) return false;
        if (aIdx < 0 || bIdx < 0 || aIdx >= State.Party.Count || bIdx >= State.Party.Count) return false;
        if (State.Party[aIdx].Hp <= 0 || State.Party[bIdx].Hp <= 0) return false;

        PushUndoSnapshot();
        (State.Party[aIdx], State.Party[bIdx]) = (State.Party[bIdx], State.Party[aIdx]);
        c.SwapsUsed++;
        c.SwappedThisCombat = c.SwapsUsed >= maxSw;
        if (HasTalent("t_swap_block"))
        {
            State.Party[aIdx].Block += 6;
            State.Party[bIdx].Block += 6;
        }
        c.SelectedHero = bIdx;
        Emit(StillwachtVisualEventKind.Swap, $"h_{State.Party[aIdx].Id}", $"h_{State.Party[bIdx].Id}", "Tausch", "#8db8de");
        EmitSound("cloth");
        c.Log.Add($"Plätze getauscht: {State.Party[aIdx].Name} <-> {State.Party[bIdx].Name}.");

        var pyroHero = new[] { State.Party[aIdx], State.Party[bIdx] }.FirstOrDefault(h => h.QuirkId == "q_pyro_swap");
        if (pyroHero is not null)
        {
            foreach (var sh in new[] { State.Party[aIdx], State.Party[bIdx] })
            {
                sh.Hp = Math.Max(1, sh.Hp - 3);
                EmitFloat($"h_{sh.Id}", "Spur -3 HP", "#ff9440");
            }
            foreach (var e in c.Enemies)
            {
                if (e.Hp <= 0) continue;
                int d = 4;
                if (e.Oil) { e.Oil = false; d += 6; EmitFloat(e.Id, "SPUR-STICHFLAMME!", "#ff9440"); }
                int blk = Math.Min(e.Block, d);
                e.Block -= blk;
                int loss = d - blk;
                e.Hp = Math.Max(0, e.Hp - loss);
                e.Burn += 3;
                EmitFloat(e.Id, $"-{loss} +3 Brand", "#ff9440");
            }
            Emit(StillwachtVisualEventKind.ChainIgnite, $"h_{pyroHero.Id}", "all", "BRENNENDE SPUR!", "#ff9440");
            EmitSound("swish");
            c.Log.Add("Brennende Spur: Alle Gegner nehmen Feuerschaden & 3 Brand (getauschte Helden -3 HP)!");
            FlushDeathSpillovers(c, pyroHero);
            CheckCombatEnd(true);
        }
        return true;
    }

    public bool UseWeapon(int heroIdx, int weaponIdx)
    {
        var c = State.Combat;
        if (c is null || heroIdx < 0 || heroIdx >= State.Party.Count) return false;
        var h = State.Party[heroIdx];
        if (h.Hp <= 0 || weaponIdx < 0 || weaponIdx >= h.Weapons.Count) return false;
        var wSlot = h.Weapons[weaponIdx];
        if (wSlot.Used || wSlot.Def.Ap > c.Ap) return false;

        var w = wSlot.Def;
        var tags = WeaponTags(wSlot);

        // Rev. 5: Direct targeting of interactive Alley Prop
        if (c.SelectedProp && !c.Prop.Triggered && w.Target != WeaponTarget.Self)
        {
            PushUndoSnapshot();
            var basePrevProp = PreviewWeapon(h, wSlot, null);
            wSlot.Used = true;
            h.Acted = true;
            if (basePrevProp.UsesHeavyCharge) h.ChargedHeavy = false;
            c.Ap -= w.Ap;
            c.FirstAttackDone = true;
            if (basePrevProp.UsedMuffledShot) c.FirstLoudDone = true;
            Emit(StillwachtVisualEventKind.HeroAttack, $"h_{h.Id}", "prop", w.Name, h.Def.AccentHex);
            if (basePrevProp.BaseNoise != 0) AddNoise(basePrevProp.BaseNoise, null, true);
            if (w.BlockSelf > 0) { h.Block += w.BlockSelf; EmitFloat($"h_{h.Id}", $"+{w.BlockSelf} Block", "#8db8de"); }
            if (w.DodgeSelf > 0) { h.Dodge = Math.Min(2, h.Dodge + w.DodgeSelf); EmitFloat($"h_{h.Id}", "+1 Ausw.", "#7ec487"); }
            TriggerAlleyProp(h, tags);
            if (c.SelectedEnemy < 0 || c.SelectedEnemy >= c.Enemies.Count || c.Enemies[c.SelectedEnemy].Hp <= 0 || IsEnemyCovered(c.Enemies[c.SelectedEnemy]))
                c.SelectedEnemy = FindFirstTargetableEnemyIdx();
            CheckCombatEnd(true);
            return true;
        }

        var alive = c.Enemies.Where(e => e.Hp > 0).ToList();
        EnemyUnit? primary = null;
        if (c.SelectedEnemy >= 0 && c.SelectedEnemy < c.Enemies.Count && c.Enemies[c.SelectedEnemy].Hp > 0 && !IsEnemyCovered(c.Enemies[c.SelectedEnemy]))
            primary = c.Enemies[c.SelectedEnemy];
        else
        {
            int idx = FindFirstTargetableEnemyIdx();
            if (idx >= 0) primary = c.Enemies[idx];
        }
        if (w.Target == WeaponTarget.Enemy && (primary is null || IsEnemyCovered(primary))) return false;

        PushUndoSnapshot();
        var targets = w.Target == WeaponTarget.All ? alive : w.Target == WeaponTarget.Enemy ? [primary!] : new List<EnemyUnit>();

        var basePrev = PreviewWeapon(h, wSlot, null);
        int reactedOffset = 0;
        var targetPlans = new List<(EnemyUnit Enemy, WeaponPreview Preview)>(targets.Count);
        foreach (var e in targets)
        {
            var pv = PreviewWeapon(h, wSlot, e, reactionOffset: reactedOffset, skipOilHandsNoise: w.Target == WeaponTarget.All);
            if (pv.Reactions.Count > 0) reactedOffset++;
            targetPlans.Add((e, pv));
        }

        int oilHandsAoeNoise = w.Target == WeaponTarget.All && h.QuirkId == "q_oilhands" && targets.Count > 0 && reactedOffset == 0 ? 1 : 0;
        int totalNoise = basePrev.BaseNoise + targetPlans.Sum(tp => tp.Preview.ReactionNoise) + oilHandsAoeNoise;

        wSlot.Used = true;
        h.Acted = true;
        if (basePrev.UsesHeavyCharge) h.ChargedHeavy = false;
        c.Ap -= w.Ap;
        if (w.Target != WeaponTarget.Self) c.FirstAttackDone = true;
        if (basePrev.UsedMuffledShot) c.FirstLoudDone = true;

        Emit(StillwachtVisualEventKind.HeroAttack, $"h_{h.Id}", primary?.Id ?? $"h_{h.Id}", w.Name, h.Def.AccentHex);
        EmitSound(tags.Contains("loud") ? "bell" : tags.Contains("heavy") ? "clank" : tags.Contains("precise") ? "steel" : "swish");

        if (totalNoise != 0) AddNoise(totalNoise, null, true);
        if (totalNoise >= 3 && c.Prop.Id == "prop_rats" && !c.Prop.Triggered)
            TriggerAlleyProp(h, tags, $"Lärm +{totalNoise}");

        if (w.BlockSelf > 0) { h.Block += w.BlockSelf; EmitFloat($"h_{h.Id}", $"+{w.BlockSelf} Block", "#8db8de"); }
        if (w.BlockParty > 0)
        {
            foreach (var a in State.Party) if (a.Hp > 0) { a.Block += w.BlockParty; EmitFloat($"h_{a.Id}", $"+{w.BlockParty} Block", "#8db8de"); }
        }
        if (w.HealParty > 0)
        {
            foreach (var a in State.Party) if (a.Hp > 0) { a.Hp = Math.Min(a.MaxHp, a.Hp + w.HealParty); EmitFloat($"h_{a.Id}", $"+{w.HealParty} HP", "#7ec487"); }
        }
        if (w.DodgeSelf > 0) { h.Dodge = Math.Min(2, h.Dodge + w.DodgeSelf); EmitFloat($"h_{h.Id}", "+1 Ausw.", "#7ec487"); }
        if (w.DodgeBack > 0 && State.Party.Count > 2 && State.Party[2].Hp > 0)
        {
            State.Party[2].Dodge = Math.Min(2, State.Party[2].Dodge + w.DodgeBack);
            EmitFloat($"h_{State.Party[2].Id}", "+1 Ausw.", "#7ec487");
        }

        bool refundedChainAp = false;

        foreach (var (e, pv) in targetPlans)
        {
            if (e.Hp <= 0) continue;
            bool hadRiposte = e.Riposte > 0 && !e.Slipped && !e.Silenced && !e.Stunned && !pv.Slips && !pv.Silences && !w.Stun;

            if (pv.Reactions.Count > 0)
            {
                c.ReactionsThisTurn++;
                e.LastHitReaction = pv.Reactions[0];
                Emit(StillwachtVisualEventKind.Reaction, $"h_{h.Id}", e.Id, string.Join(" + ", pv.Reactions), "#ffd166");
                if (pv.GrantsChainAp && !c.ChainApUsed)
                {
                    c.ChainApUsed = true;
                    c.Ap += 1;
                    refundedChainAp = true;
                }
            }
            if (pv.BlockedByImmunity.Count > 0)
                EmitFloat(e.Id, $"IMMUN: {pv.BlockedByImmunity[0]}", "#ff7c70");

            if (pv.Slips)
            {
                e.Oil = false; e.OilBy = null; e.OilByAp = false;
                e.Slipped = true;
                e.CoverBroken = true;
                e.Block = 0;
                int armBreak = 1 + pv.ExtraArmorBreak;
                e.Armor = Math.Max(0, e.Armor - armBreak);
                if (pv.ExtraBleed > 0) { e.Bleed += pv.ExtraBleed; e.BleedBy = h.Id; e.BleedByAp = true; }
                if (HasTalent("t_brand_bash") && e.Burn > 0)
                {
                    e.Burn *= 2;
                    var nb = c.Enemies.FirstOrDefault(x => x != e && x.Hp > 0);
                    if (nb is not null) { nb.Hp = Math.Max(0, nb.Hp - 6); EmitFloat(nb.Id, "Brandwucht -6", "#f09448"); }
                }
                EmitFloat(e.Id, $"AUSGERUTSCHT! -{armBreak} Rüst.", "#ffd166");
            }
            if (pv.Reactions.Contains("MEUCHELSCHLAG!"))
            {
                e.Mark = false; e.MarkBy = null; e.MarkByAp = false;
            }
            if (pv.Reactions.Contains("STICHFLAMME!"))
            {
                e.Oil = false; e.OilBy = null; e.OilByAp = false;
                e.Burn += pv.ExtraBurn;
                foreach (var oe in c.Enemies)
                {
                    if (oe == e || oe.Hp <= 0) continue;
                    oe.Hp = Math.Max(0, oe.Hp - pv.ExtraAoe);
                    if (HasRelic("shadow_spark") && oe.Hp > 0) { oe.Mark = true; oe.MarkBy = h.Id; oe.MarkByAp = true; }
                    EmitFloat(oe.Id, $"Stichflamme -{pv.ExtraAoe}", "#ff9440");
                }
            }
            if (pv.Silences)
            {
                e.Silenced = true;
                if (HasRelic("hush_bell")) AddNoise(-2, null, false);
                if (pv.EchoSilenceHush) AddNoise(-1, null, false);
                if (HasTalent("t_chain_hush"))
                {
                    AddNoise(-2, null, false);
                    var nb = c.Enemies.FirstOrDefault(x => x != e && x.Hp > 0);
                    if (nb is not null) { nb.Bleed += 3; nb.BleedBy = h.Id; nb.BleedByAp = true; EmitFloat(nb.Id, "+3 Blutung", "#e8776e"); }
                }
                EmitFloat(e.Id, "VERSTUMMT!", "#c49ae8");
            }
            if (w.Stun)
            {
                e.Stunned = true;
                EmitFloat(e.Id, "BETÄUBT!", "#ffd166");
            }

            bool wasAlive = e.Hp > 0;
            if (pv.Dmg > 0)
            {
                int afterArm = Math.Max(1, pv.Dmg - (w.Pierce ? 0 : e.Armor));
                int blk = w.Pierce ? 0 : Math.Min(e.Block, afterArm);
                e.Block -= blk;
                int hpLoss = afterArm - blk;
                e.Hp = Math.Max(0, e.Hp - hpLoss);
                EmitFloat(e.Id, pv.Reactions.Count > 0 ? $"{pv.Reactions[0]} -{hpLoss}" : $"-{hpLoss}", pv.Reactions.Count > 0 ? "#ffd166" : "#ff7c70");
            }

            if (wasAlive && e.Hp == 0 && c.Noise >= 8 && HasRelic("bm_shockwave"))
            {
                var nb = c.Enemies.FirstOrDefault(x => x != e && x.Hp > 0 && !x.Stunned);
                if (nb is not null) { nb.Stunned = true; EmitFloat(nb.Id, "SCHOCKWELLE STUN", "#ffd166"); }
            }

            if (hadRiposte && pv.Dmg > 0 && e.Hp > 0 && h.Hp > 0)
            {
                if (h.Dodge > 0)
                {
                    h.Dodge--;
                    Emit(StillwachtVisualEventKind.Dodge, e.Id, $"h_{h.Id}", "Gegenschlag ausgewichen", "#7ec487");
                    EmitFloat($"h_{h.Id}", "Gegenschlag Ausw.", "#7ec487");
                }
                else
                {
                    int blk = Math.Min(h.Block, e.Riposte);
                    h.Block -= blk;
                    int rLoss = e.Riposte - blk;
                    h.Hp = Math.Max(0, h.Hp - rLoss);
                    EmitFloat($"h_{h.Id}", rLoss > 0 ? $"Wachsam -{rLoss}" : "Wachsam Block", rLoss > 0 ? "#e8776e" : "#8db8de");
                }
            }

            if (e.Hp > 0)
            {
                if (pv.Slips)
                {
                    e.Mark = true; e.MarkBy = h.Id; e.MarkByAp = true;
                    EmitFloat(e.Id, "+Markiert", "#ffd166");
                }
                if (pv.Reactions.Contains("MEUCHELSCHLAG!"))
                {
                    int blAmt = h.QuirkId == "q_echo" ? 6 : 3;
                    e.Bleed += blAmt; e.BleedBy = h.Id; e.BleedByAp = true;
                    EmitFloat(e.Id, $"+{blAmt} Blutung", "#e8776e");
                    if (HasRelic("oil_blade"))
                    {
                        e.Oil = true; e.OilBy = h.Id; e.OilByAp = true;
                        EmitFloat(e.Id, "+Öl-Klinge", "#c49ae8");
                    }
                }
                if (WeaponHasOil(wSlot)) { e.Oil = true; e.OilBy = h.Id; e.OilByAp = true; EmitFloat(e.Id, "+Öl", "#c49ae8"); }
                if (WeaponHasMark(wSlot)) { e.Mark = true; e.MarkBy = h.Id; e.MarkByAp = true; EmitFloat(e.Id, "+Markiert", "#ffd166"); }
                if (w.Bleed > 0) { e.Bleed += w.Bleed; e.BleedBy = h.Id; e.BleedByAp = true; EmitFloat(e.Id, $"+{w.Bleed} Blutung", "#e8776e"); }
                if (w.Burn > 0) { e.Burn += w.Burn; EmitFloat(e.Id, $"+{w.Burn} Brand", "#ff9440"); }

                // Rev. 5 Knockback + Collision + Status Transfer + 0-Noise Chain Ignition on AUSGERUTSCHT!
                if (pv.Slips)
                {
                    int eIdx = c.Enemies.IndexOf(e);
                    int nbIdx = -1;
                    for (int j = eIdx + 1; j < c.Enemies.Count; j++)
                        if (c.Enemies[j].Hp > 0) { nbIdx = j; break; }

                    if (nbIdx >= 0)
                    {
                        var nb = c.Enemies[nbIdx];
                        (c.Enemies[eIdx], c.Enemies[nbIdx]) = (c.Enemies[nbIdx], c.Enemies[eIdx]);
                        if (c.SelectedEnemy == eIdx) c.SelectedEnemy = nbIdx;

                        void ApplyCollision(EnemyUnit u)
                        {
                            int blk = Math.Min(u.Block, 5);
                            u.Block -= blk;
                            int loss = 5 - blk;
                            u.Hp = Math.Max(0, u.Hp - loss);
                            EmitFloat(u.Id, $"Kollision -{loss}", "#ffd166");
                        }

                        ApplyCollision(e);
                        ApplyCollision(nb);
                        Emit(StillwachtVisualEventKind.Knockback, e.Id, nb.Id, "KOLLISION!", "#ffd166", 5);
                        EmitSound("rock");
                        c.Log.Add($"{e.Name} rutscht in {nb.Name} (je 5 Kollisionsschaden)!");

                        if (e.Burn > 0 && nb.Hp > 0)
                        {
                            if (nb.Oil)
                            {
                                nb.Oil = false; nb.OilBy = null; nb.OilByAp = false;
                                int bBlk = Math.Min(nb.Block, 9);
                                nb.Block -= bBlk;
                                nb.Hp = Math.Max(0, nb.Hp - (9 - bBlk));
                                nb.Burn += 3;
                                Emit(StillwachtVisualEventKind.ChainIgnite, e.Id, nb.Id, "KETTEN-STICHFLAMME!", "#ff9440", 9);
                                EmitFloat(nb.Id, "KETTEN-STICHFLAMME!", "#ff9440");
                                EmitSound("thump");
                                foreach (var oe in c.Enemies)
                                {
                                    if (oe == nb || oe.Hp <= 0) continue;
                                    oe.Hp = Math.Max(0, oe.Hp - 5);
                                    EmitFloat(oe.Id, "Ketten-Funke -5", "#ff9440");
                                }
                                c.Log.Add($"KETTEN-STICHFLAMME! Der brennende {e.Name} entzündet den eingeölten {nb.Name} (0 Lärm)!");
                            }
                            else
                            {
                                int bTr = Math.Max(2, (e.Burn + 1) / 2);
                                nb.Burn += bTr;
                                EmitFloat(nb.Id, $"+{bTr} Brand", "#ff9440");
                            }
                        }
                        if (e.Bleed > 0 && nb.Hp > 0)
                        {
                            int blTr = Math.Max(1, (e.Bleed + 1) / 2);
                            nb.Bleed += blTr; nb.BleedBy = h.Id; nb.BleedByAp = true;
                            EmitFloat(nb.Id, $"+{blTr} Blutung", "#e8776e");
                        }
                    }
                }
            }

            // Rev. 5 Quirk q_oilhands: spills Oil onto target AND next living enemy to the right!
            if (h.QuirkId == "q_oilhands" && w.Target != WeaponTarget.Self)
            {
                if (e.Hp > 0) { e.Oil = true; e.OilBy = h.Id; e.OilByAp = true; }
                int eIdx = c.Enemies.IndexOf(e);
                EnemyUnit? rightNb = null;
                for (int j = eIdx + 1; j < c.Enemies.Count; j++)
                    if (c.Enemies[j].Hp > 0) { rightNb = c.Enemies[j]; break; }
                rightNb ??= c.Enemies.FirstOrDefault(x => x != e && x.Hp > 0);
                if (rightNb is not null)
                {
                    rightNb.Oil = true; rightNb.OilBy = h.Id; rightNb.OilByAp = true;
                    EmitFloat(rightNb.Id, "+Ölfinger", "#c49ae8");
                }
            }

            FlushDeathSpillovers(c, h);
        }

        if (refundedChainAp)
        {
            EmitFloat($"h_{h.Id}", "+1 AP KETTE!", "#ffd166");
            c.Log.Add("2-Helden-Reaktion: +1 AP zurück!");
        }

        if (c.SelectedEnemy < 0 || c.SelectedEnemy >= c.Enemies.Count || c.Enemies[c.SelectedEnemy].Hp <= 0 || IsEnemyCovered(c.Enemies[c.SelectedEnemy]))
            c.SelectedEnemy = FindFirstTargetableEnemyIdx();

        CheckCombatEnd(true);
        return true;
    }

    public void EndPlayerTurn()
    {
        var c = State.Combat;
        if (c is null) return;
        State.UndoStack.Clear();

        // PHASE 2: Passive Position Actions
        bool frontIntercepts = false;
        bool frontPassive = false;
        for (int i = 0; i < State.Party.Count; i++)
        {
            var h = State.Party[i];
            if (h.Hp <= 0 || h.Acted) continue;
            int dampBonus = HasRelic("damp_cloak") ? 3 : 0;
            if (i == 0)
            {
                int blk = 9 + (h.Def.PassiveId == "iron_front" ? 4 : 0) + dampBonus;
                h.Block += blk;
                frontIntercepts = true;
                frontPassive = true;
                Emit(StillwachtVisualEventKind.Block, $"h_{h.Id}", $"h_{h.Id}", $"Schildwall +{blk}", "#8db8de", blk);
                EmitFloat($"h_{h.Id}", $"Schildwall +{blk}", "#8db8de");
            }
            else if (i == 1)
            {
                int hush = h.Def.PassiveId == "hush_mid" ? -2 : -1;
                bool lowered = AddNoise(hush, null, false);
                int midBlk = dampBonus + (lowered ? 4 : 0);
                if (midBlk > 0) h.Block += midBlk;
                var tgt = c.SelectedEnemy >= 0 && c.SelectedEnemy < c.Enemies.Count && c.Enemies[c.SelectedEnemy].Hp > 0
                    ? c.Enemies[c.SelectedEnemy]
                    : c.Enemies.FirstOrDefault(e => e.Hp > 0);
                if (tgt is not null)
                {
                    tgt.Mark = true;
                    if (!tgt.MarkByAp) { tgt.MarkBy = null; tgt.MarkByAp = false; }
                    EmitFloat(tgt.Id, "+Markiert", "#ffd166");
                }
                EmitFloat($"h_{h.Id}", lowered ? $"Dämpfen {hush} (+4 Block)" : "Markiert", "#c49ae8");
            }
            else if (i == 2)
            {
                h.Dodge = Math.Min(2, h.Dodge + 1);
                h.Hp = Math.Min(h.MaxHp, h.Hp + 2);
                if (dampBonus > 0) h.Block += dampBonus;
                EmitFloat($"h_{h.Id}", "+1 Ausw. +2 HP", "#7ec487");
                if (HasRelic("night_watch") && State.Party[1].Hp > 0)
                {
                    State.Party[1].Dodge = Math.Min(2, State.Party[1].Dodge + 1);
                    EmitFloat($"h_{State.Party[1].Id}", "+1 Ausw.", "#7ec487");
                }
            }
        }

        // Clear enemy block ONCE before Noise Check & Enemy Actions
        foreach (var e in c.Enemies) if (e.Hp > 0) e.Block = 0;

        // PHASE 3: NOISE CHECK
        int fl = NoiseFloor(c.Turn, c.IsBoss);
        if (c.Noise < fl) c.Noise = fl;
        c.PeakNoise = Math.Max(c.PeakNoise, c.Noise);
        if (c.Noise >= 4 && c.Prop.Id == "prop_lantern" && !c.Prop.Triggered)
        {
            TriggerAlleyProp(null, null, "Lärm >= 4");
            if (CheckCombatEnd(false)) return;
        }

        if (c.Noise <= 3 && HasTalent("t_quiet_heal"))
            foreach (var h in State.Party) if (h.Hp > 0) h.Hp = Math.Min(h.MaxHp, h.Hp + 3);

        if (c.Noise >= 4 && !c.Spawned4)
        {
            c.Spawned4 = true;
            var reinf = MakeEnemy("hound", State.Act, c.Node.Row, 0.95, true);
            reinf.Intent = BuildIntentForIndex(reinf, 0, false);
            reinf.NextIntent = BuildIntentForIndex(reinf, 1, false);
            c.Enemies.Add(reinf);
            Emit(StillwachtVisualEventKind.Alarm, "env", reinf.Id, "Wachhund!", "#e8776e", 4);
            c.Log.Add("Lärm-Prüfung (4+): Ein Wachhund greift ein! (0 Beute)");
        }
        if (c.Noise >= 8 && !c.Spawned8)
        {
            c.Spawned8 = true;
            foreach (var ex in c.Enemies)
            {
                if (ex.Hp <= 0 || ex.Alarmed) continue;
                ex.Alarmed = true;
                ex.Block += 4;
                ex.Atk += 2;
                if (ex.Intent is not null && ex.Intent.Kind != EnemyIntentKind.Surprised)
                {
                    ex.Intent = BuildIntentForIndex(ex, ex.TurnIdx, false);
                    ex.NextIntent = BuildIntentForIndex(ex, ex.TurnIdx + 1, false);
                }
                EmitFloat(ex.Id, "ALARMIERT +2 ATK", "#ff7c70");
            }
            var reinf = MakeEnemy("guard", State.Act, c.Node.Row, 1.0, true);
            reinf.Alarmed = true;
            reinf.Block = 4;
            reinf.Atk += 2;
            reinf.Intent = BuildIntentForIndex(reinf, 0, false);
            reinf.NextIntent = BuildIntentForIndex(reinf, 1, false);
            c.Enemies.Add(reinf);
            Emit(StillwachtVisualEventKind.Alarm, "env", reinf.Id, "ALARM (8+)!", "#ff5c5c", 8);
            EmitSound("bell");
            c.Log.Add("ALARM (8+): Alle Gegner alarmiert (+4 Block/+2 ATK) & Stadtwächter stürmt herein!");
        }
        if (c.Noise >= 12 && !c.Spawned12)
        {
            c.Spawned12 = true;
            var reinf = MakeEnemy("ringer", State.Act, c.Node.Row, 1.1, true, true);
            reinf.Intent = BuildIntentForIndex(reinf, 0, false);
            reinf.NextIntent = BuildIntentForIndex(reinf, 1, false);
            c.Enemies.Add(reinf);
            Emit(StillwachtVisualEventKind.Alarm, "env", reinf.Id, "HETZJAGD (12)!", "#ff5c5c", 12);
            EmitSound("bell");
            c.Log.Add("HETZJAGD (12): Verfolger-Glockenläuter greift ein!");
        }

        // PHASE 4: ENEMIES
        var reaper = State.Party.FirstOrDefault(h => h.Hp > 0 && h.Def.PassiveId == "blood_mend");
        foreach (var e in c.Enemies)
        {
            if (e.Hp <= 0) continue;
            if (e.Bleed > 0)
            {
                int bd = e.Bleed + (HasRelic("blood_vial") ? 2 : 0);
                e.Hp = Math.Max(0, e.Hp - bd);
                EmitFloat(e.Id, $"Blut -{bd}", "#e8776e");
                if (reaper is not null) reaper.Hp = Math.Min(reaper.MaxHp, reaper.Hp + 2);
                e.Bleed = Math.Max(0, e.Bleed - 1);
                if (e.Bleed == 0) { e.BleedBy = null; e.BleedByAp = false; }
            }
            if (e.Hp > 0 && e.Burn > 0)
            {
                e.Hp = Math.Max(0, e.Hp - e.Burn);
                EmitFloat(e.Id, $"Brand -{e.Burn}", "#ff9440");
                e.Burn = Math.Max(0, e.Burn - 1);
            }
        }
        FlushDeathSpillovers(c, null);
        if (CheckCombatEnd(false)) return;

        // Torchbearer Light Cone
        foreach (var e in c.Enemies)
        {
            if (e.Hp > 0 && e.Kind == "torch" && !e.Extinguished && !e.Slipped && !e.Silenced && !e.Stunned)
            {
                var victim = State.Party.Count > 2 && State.Party[2].Hp > 0 && State.Party[2].Dodge > 0
                    ? State.Party[2]
                    : State.Party.FirstOrDefault(h => h.Hp > 0 && h.Dodge > 0);
                if (victim is not null)
                {
                    victim.Dodge--;
                    EmitFloat($"h_{victim.Id}", "Lichtkegel -1 Ausw.", "#f09448");
                    c.Log.Add($"{e.Name} leuchtet {victim.Name} an (-1 Ausweichen)!");
                }
            }
        }

        void HitHero(HeroUnit h, int rawDmg, EnemyUnit? attacker, int bleedAdd = 0, bool bloodTrail = false)
        {
            if (h.Dodge > 0)
            {
                h.Dodge--;
                Emit(StillwachtVisualEventKind.Dodge, attacker?.Id ?? "env", $"h_{h.Id}", "AUSGEWICHEN!", "#7ec487");
                EmitFloat($"h_{h.Id}", "AUSGEWICHEN!", "#7ec487");
                EmitSound("cloth");
                if (attacker is not null && attacker.Hp > 0)
                {
                    attacker.Mark = true; attacker.MarkBy = h.Id; attacker.MarkByAp = true;
                    EmitFloat(attacker.Id, "+Markiert", "#ffd166");
                    if (HasTalent("t_dodge_bleed"))
                    {
                        attacker.Hp = Math.Max(0, attacker.Hp - 5);
                        attacker.Bleed += 3; attacker.BleedBy = h.Id; attacker.BleedByAp = true;
                        EmitFloat(attacker.Id, "Schattenstich -5", "#e8776e");
                        FlushDeathSpillovers(c, h);
                    }
                }
                c.NextTurnDodgeAp = true;
                return;
            }
            int totalRaw = rawDmg + (bloodTrail && h.Bleed > 0 ? 6 : 0);
            int heroSlot = State.Party.IndexOf(h);
            int afterArm = Math.Max(1, totalRaw - EffectiveArmor(heroSlot));
            int blk = Math.Min(h.Block, afterArm);
            h.Block -= blk;
            int loss = afterArm - blk;
            h.Hp = Math.Max(0, h.Hp - loss);
            if (attacker is not null)
                Emit(StillwachtVisualEventKind.EnemyAttack, attacker.Id, $"h_{h.Id}", loss > 0 ? $"-{loss}" : "BLOCK", loss > 0 ? "#e8776e" : "#8db8de", loss);
            EmitSound(loss > 0 ? "thump" : "plate");
            EmitFloat($"h_{h.Id}", loss > 0 ? (bloodTrail && h.Bleed > 0 ? $"Blutspur -{loss}" : $"-{loss}") : "GEBLOCKT", loss > 0 ? "#e8776e" : "#8db8de");
            if (bleedAdd > 0 && loss > 0) h.Bleed += bleedAdd;
            if (h == State.Party[0] && frontPassive && blk > 0)
            {
                h.ChargedHeavy = true;
                EmitFloat($"h_{h.Id}", "Wucht geladen!", "#ffd166");
            }
            if (h == State.Party[0] && frontPassive && HasTalent("t_front_thorns") && attacker is not null && attacker.Hp > 0)
            {
                attacker.Hp = Math.Max(0, attacker.Hp - 6);
                EmitFloat(attacker.Id, "Dornen -6", "#8db8de");
                FlushDeathSpillovers(c, h);
            }
        }

        // Rev. 5: Released Rat Swarm bites lowest-HP unit (enemy OR hero)
        if (c.Prop.Id == "prop_rats" && c.Prop.Released)
        {
            var rTgt = GetRatSwarmTarget();
            if (rTgt is not null)
            {
                if (rTgt.IsEnemy)
                {
                    var u = rTgt.Enemy!;
                    int blk = Math.Min(u.Block, 6);
                    u.Block -= blk;
                    int loss = 6 - blk;
                    u.Hp = Math.Max(0, u.Hp - loss);
                    u.Bleed += 3;
                    EmitFloat(u.Id, $"Ratten -{loss} +3 Blut", "#e8776e");
                    c.Log.Add($"Rattenschwarm beißt {u.Name} für {loss} Schaden & 3 Blutung!");
                    FlushDeathSpillovers(c, null);
                }
                else
                {
                    c.Log.Add($"Rattenschwarm beißt {rTgt.Hero!.Name} (6 Schaden + 3 Blutung)!");
                    HitHero(rTgt.Hero!, 6, null, 3, false);
                }
                if (CheckCombatEnd(false)) return;
            }
        }

        bool TriggerTwitchCounter(EnemyUnit alarmEnemy)
        {
            foreach (var th in State.Party)
            {
                if (th.Hp > 0 && th.QuirkId == "q_twitch" && alarmEnemy.Hp > 0)
                {
                    int blk = Math.Min(alarmEnemy.Block, 7);
                    alarmEnemy.Block -= blk;
                    int loss = 7 - blk;
                    alarmEnemy.Hp = Math.Max(0, alarmEnemy.Hp - loss);
                    Emit(StillwachtVisualEventKind.HeroAttack, $"h_{th.Id}", alarmEnemy.Id, "Reflex-Schuss", "#e0b85a", loss);
                    EmitFloat(alarmEnemy.Id, $"Reflex -{loss}", "#e0b85a");
                    EmitSound("steel");
                    AddNoise(1, $"{th.Name} (Nervöser Abzug) feuert Reflex-Schuss (-{loss} HP, +1 Lärm)!", true);
                    FlushDeathSpillovers(c, th);
                }
            }
            return alarmEnemy.Hp <= 0;
        }

        var snapshotEnemies = c.Enemies.ToList();
        foreach (var e in snapshotEnemies)
        {
            if (e.Hp <= 0) continue;
            e.TurnIdx++;
            var it = e.Intent;
            if (it is null || it.Kind == EnemyIntentKind.Surprised) continue;
            if (e.Stunned) { EmitFloat(e.Id, "BETÄUBT", "#ffd166"); continue; }

            double dmgScale = e.Slipped || e.Silenced ? 0.5 : 1.0;

            if (it.Kind == EnemyIntentKind.SabotagedBell)
            {
                if (it.BlkSelf > 0) e.Block += it.BlkSelf;
                EmitFloat(e.Id, "SEIL GEKAPPT!", "#7ec487");
                c.Log.Add($"{e.Name} zieht am gekappten Glockenseil — kein Alarm, nur +{it.BlkSelf} Block!");
            }
            else if (it.Kind == EnemyIntentKind.Rally)
            {
                if (e.Silenced && !it.NoSummon)
                {
                    EmitFloat(e.Id, "SAMMELRUF GESTOPPT!", "#c49ae8");
                    continue;
                }
                if (!it.NoSummon && TriggerTwitchCounter(e)) continue;
                if (e.Armor < e.MaxArmor) e.Armor++;
                if (it.NoSummon)
                {
                    EmitFloat(e.Id, "HORN STUMM!", "#7ec487");
                    c.Log.Add($"{e.Name} bläst ins verstopfte Horn — kein Späher, 0 Lärm (+1 Rüst.)!");
                }
                else
                {
                    AddNoise(it.NoiseAdd, $"{e.Name}: Sammelruf (+{it.NoiseAdd} Lärm, +1 Rüst.)!", true);
                    EmitSound("bell");
                    if (c.Enemies.Count(x => x.Hp > 0) < 3)
                    {
                        var sc = MakeEnemy("scout", State.Act, c.Node.Row, 0.9, true);
                        c.Enemies.Add(sc);
                        c.Log.Add($"{e.Name} ruft einen Gassenspäher herbei!");
                    }
                }
            }
            else if (it.Kind == EnemyIntentKind.Alarm)
            {
                if (e.Silenced)
                {
                    EmitFloat(e.Id, "ALARM GESTOPPT!", "#c49ae8");
                    continue;
                }
                if (TriggerTwitchCounter(e)) continue;
                AddNoise(it.NoiseAdd, $"{e.Name} schlägt Alarm (+{it.NoiseAdd} Lärm)!", true);
                EmitSound("bell");
                if (it.BlkAll > 0)
                    foreach (var x in c.Enemies) if (x.Hp > 0) x.Block += it.BlkAll;
                if (it.Dmg > 0)
                {
                    var tgt = State.Party[0].Hp > 0 ? State.Party[0] : State.Party.FirstOrDefault(h => h.Hp > 0);
                    if (tgt is not null) HitHero(tgt, (int)Math.Round(it.Dmg * dmgScale, MidpointRounding.AwayFromZero), e);
                }
            }
            else if (it.Kind == EnemyIntentKind.Aoe)
            {
                int d = (int)Math.Round(it.Dmg * dmgScale, MidpointRounding.AwayFromZero);
                foreach (var h in State.Party) if (h.Hp > 0) HitHero(h, d, e);
            }
            else if (it.Kind == EnemyIntentKind.Single)
            {
                if (it.BlkSelf > 0) e.Block += it.BlkSelf;
                var ff = FindFriendlyFireTarget(e);
                if (ff is not null)
                {
                    int raw = (int)Math.Round(it.Dmg * dmgScale, MidpointRounding.AwayFromZero) + (it.BloodTrail && ff.Bleed > 0 ? 6 : 0);
                    int afterArm = Math.Max(1, raw - ff.Armor);
                    int blk = Math.Min(ff.Block, afterArm);
                    ff.Block -= blk;
                    int loss = afterArm - blk;
                    ff.Hp = Math.Max(0, ff.Hp - loss);
                    Emit(StillwachtVisualEventKind.FriendlyFire, e.Id, ff.Id, $"FREMD-FEUER -{loss}", "#7ec487", loss);
                    EmitFloat(ff.Id, $"FREMD-FEUER -{loss}", "#7ec487");
                    EmitSound("steel");
                    c.Log.Add($"FREMD-FEUER! {e.Name} trifft seinen ausgerutschten Verbündeten {ff.Name} für {loss} Schaden!");
                    FlushDeathSpillovers(c, null);
                    continue;
                }

                int tgtIdx = it.TargetSlot;
                if (tgtIdx > 0 && frontIntercepts && State.Party[0].Hp > 0)
                {
                    tgtIdx = 0;
                    frontIntercepts = false;
                    c.Log.Add($"{State.Party[0].Name} fängt Angriff auf {StillwachtCatalog.PositionNames[it.TargetSlot]} ab!");
                }
                var tgt = tgtIdx >= 0 && tgtIdx < State.Party.Count && State.Party[tgtIdx].Hp > 0
                    ? State.Party[tgtIdx]
                    : State.Party.FirstOrDefault(h => h.Hp > 0);
                if (tgt is not null) HitHero(tgt, (int)Math.Round(it.Dmg * dmgScale, MidpointRounding.AwayFromZero), e, it.Bleed, it.BloodTrail);
            }
        }

        // Act II Boss immunity rotation
        foreach (var e in c.Enemies)
        {
            if (e.Hp > 0 && e.Kind == "boss2")
            {
                e.ImmuneReaction = e.ImmunityDisabledUntilTurn > 0 && c.Turn + 1 < e.ImmunityDisabledUntilTurn
                    ? null
                    : e.LastHitReaction;
                e.LastHitReaction = null;
            }
        }

        foreach (var h in State.Party)
        {
            if (h.Hp > 0 && h.Bleed > 0)
            {
                h.Hp = Math.Max(0, h.Hp - h.Bleed);
                EmitFloat($"h_{h.Id}", $"Blut -{h.Bleed}", "#e8776e");
                h.Bleed = Math.Max(0, h.Bleed - 1);
            }
        }
        if (CheckCombatEnd(false)) return;

        c.Turn++;
        BeginPlayerTurn(false);
    }

    public void GrantXp(int amount)
    {
        State.Xp += amount;
        while (State.Xp >= State.Level * 22)
        {
            State.Xp -= State.Level * 22;
            State.Level++;
            var owned = State.Talents.Select(t => t.Id).ToHashSet(StringComparer.Ordinal);
            var opts = PickUnique(StillwachtCatalog.Talents, 3, t => t.Id, owned);
            if (opts.Count > 0) State.PendingTalents.Add(opts);
        }
    }

    private bool CheckCombatEnd(bool endedDuringActions)
    {
        var c = State.Combat;
        if (c is null) return false;
        if (!State.Party.Any(h => h.Hp > 0))
        {
            State.Screen = StillwachtScreen.Defeat;
            State.Combat = null;
            State.UndoStack.Clear();
            return true;
        }
        if (!c.Enemies.Any(e => e.Hp > 0))
        {
            if (endedDuringActions)
            {
                int fl = NoiseFloor(c.Turn, c.IsBoss);
                int closingNoise = c.Noise;
                var mid = State.Party.Count > 1 ? State.Party[1] : null;
                if (mid is not null && mid.Hp > 0 && !mid.Acted && closingNoise < 8)
                {
                    int hush = mid.Def.PassiveId == "hush_mid" ? 2 : 1;
                    closingNoise = Math.Max(fl, closingNoise - hush);
                }
                closingNoise = Math.Max(fl, closingNoise);
                c.PeakNoise = Math.Max(c.PeakNoise, closingNoise);
            }

            var node = c.Node;
            int peak = c.PeakNoise;
            bool isBoss = node.Kind == MapNodeKind.Boss;
            bool isElite = node.Kind == MapNodeKind.Elite;
            bool quietWin = peak <= 3;
            bool alarmWin = peak >= 8;
            State.Combat = null;
            State.UndoStack.Clear();

            int roomGold = (isBoss ? 40 : isElite ? 30 : 20) + (quietWin ? 12 : 0);
            int roomXp = isBoss ? 36 : isElite ? 26 : 18;
            State.Gold += roomGold;
            State.NodesCleared++;
            if (quietWin) State.QuietClears++;
            if (alarmWin) State.AlarmClears++;
            State.NextAmbush = quietWin;

            foreach (var h in State.Party)
            {
                int heal = isBoss ? (int)Math.Round(h.MaxHp * 0.55, MidpointRounding.AwayFromZero) : (quietWin ? 7 : 2);
                if (h.Hp <= 0) h.Hp = (int)Math.Round(h.MaxHp * (isBoss ? 0.45 : 0.2), MidpointRounding.AwayFromZero);
                else h.Hp = Math.Min(h.MaxHp, h.Hp + heal);
                h.Block = 0; h.Dodge = 0; h.Bleed = 0; h.ChargedHeavy = false;
            }

            int prevUnrest = State.Unrest;
            int delta = quietWin ? -2 : alarmWin ? 3 : 1;
            if (HasTalent("t_calm_road")) delta -= 1;
            State.Unrest = Math.Clamp(State.Unrest + delta, 0, 6);
            State.MapEvents.Clear();

            if (isBoss && State.Act == 2)
            {
                State.Screen = StillwachtScreen.Victory;
                return true;
            }
            if (isBoss && State.Act == 1)
            {
                State.Act = 2;
                State.ActSabotages.Clear();
                State.ActVisitedVenues.Clear();
                State.Unrest = Math.Max(0, State.Unrest - 2);
                State.Map = GenerateActMap(2);
            }
            else if (alarmWin)
            {
                TriggerAlarmMapShift();
            }
            SyncUnrestMapEffects();

            GrantXp(roomXp);

            var regularWeapons = StillwachtCatalog.Weapons.Where(w => !w.BlackMarket);
            var wPick = PickUnique(regularWeapons, 1, w => w.Id).FirstOrDefault();
            var rPick = PickUniqueRegularRelic();
            var rewards = new List<RewardOption>();
            if (wPick is not null) rewards.Add(new RewardOption { Id = $"rw_{wPick.Id}", Kind = "weapon", Weapon = wPick });
            if (rPick is not null) rewards.Add(new RewardOption { Id = $"rr_{rPick.Id}", Kind = "relic", Relic = rPick });
            rewards.Add(new RewardOption { Id = "rg_cache", Kind = "gold_heal", Gold = 22, Heal = 8 });

            State.Reward = new RewardState
            {
                QuietWin = quietWin,
                AlarmWin = alarmWin,
                PeakNoise = peak,
                RoomGold = roomGold,
                RoomXp = roomXp,
                PrevUnrest = prevUnrest,
                Choices = rewards
            };
            State.Screen = State.PendingTalents.Count > 0 ? StillwachtScreen.Talent : StillwachtScreen.Reward;
            return true;
        }
        return false;
    }

    // =========================================================================
    // 4. REWARDS, MODS, QUIRKS, SHOP, CAMP, SABOTAGE & EVENTS
    // =========================================================================

    private List<WeaponModDef> GetCachedModOptions(int hi, int wi)
    {
        if (hi < 0 || hi >= State.Party.Count || wi < 0 || wi >= State.Party[hi].Weapons.Count) return [];
        var w = State.Party[hi].Weapons[wi];
        string key = $"{hi}_{wi}_{w.Def.Id}_{string.Join(",", w.Mods)}";
        if (!State.ModCache.TryGetValue(key, out var list))
        {
            list = ModOptionsForWeapon(w);
            State.ModCache[key] = list;
        }
        return list;
    }

    public void OpenModPicker(StillwachtScreen returnScreen)
    {
        int hi = 0, wi = 0;
        bool found = false;
        for (int i = 0; i < State.Party.Count && !found; i++)
            for (int j = 0; j < State.Party[i].Weapons.Count; j++)
                if (State.Party[i].Weapons[j].Mods.Count < 2) { hi = i; wi = j; found = true; break; }

        State.ModPicker = new ModPickerState
        {
            ReturnScreen = returnScreen,
            HeroIdx = hi,
            WeaponIdx = wi,
            Options = GetCachedModOptions(hi, wi)
        };
        State.Screen = StillwachtScreen.Mod;
    }

    public void CancelModPicker()
    {
        var ret = State.ModPicker?.ReturnScreen ?? StillwachtScreen.Map;
        State.ModPicker = null;
        State.Screen = ret;
    }

    public void SelectModWeapon(int hi, int wi)
    {
        if (State.ModPicker is null) return;
        State.ModPicker.HeroIdx = hi;
        State.ModPicker.WeaponIdx = wi;
        State.ModPicker.Options = GetCachedModOptions(hi, wi);
    }

    public bool ApplyWeaponMod(int optIdx)
    {
        var mp = State.ModPicker;
        if (mp is null || optIdx < 0 || optIdx >= mp.Options.Count) return false;
        var mod = mp.Options[optIdx];
        var h = State.Party[mp.HeroIdx];
        var w = h.Weapons[mp.WeaponIdx];
        if (w.Mods.Count >= 2) return false;

        var ret = mp.ReturnScreen;
        if (ret == StillwachtScreen.Shop)
        {
            if (State.Shop is null || State.Shop.ModUsed || State.Gold < 20) return false;
            State.Gold -= 20;
            State.Shop.ModUsed = true;
        }
        w.Mods.Add(mod.Id);
        State.ModPicker = null;
        if (ret == StillwachtScreen.Camp)
        {
            State.Camp = new CampState { Done = true, Message = $"{h.Name}: {w.Def.Name} umgebaut mit „{mod.Name}“ ({mod.Desc})!" };
            State.Screen = StillwachtScreen.Camp;
        }
        else if (ret == StillwachtScreen.Shop && State.Shop is not null)
        {
            State.Shop.Toast = $"{w.Def.Name} umgebaut mit „{mod.Name}“!";
            State.Screen = StillwachtScreen.Shop;
        }
        else
        {
            if (State.Mystery is not null) State.Mystery.Result = $"{h.Name}: {w.Def.Name} erhielt „{mod.Name}“!";
            State.Screen = State.Mystery is not null ? StillwachtScreen.Event : StillwachtScreen.Map;
        }
        EmitSound("clank");
        return true;
    }

    private List<QuirkDef> GetCachedQuirkOptions(int hi)
    {
        if (hi < 0 || hi >= State.Party.Count || State.Party[hi].QuirkId is not null) return [];
        var used = State.Party.Where(p => p.QuirkId is not null).Select(p => p.QuirkId!).ToHashSet(StringComparer.Ordinal);
        string key = $"{hi}_{string.Join(",", used.OrderBy(x => x, StringComparer.Ordinal))}";
        if (!State.QuirkCache.TryGetValue(key, out var list))
        {
            list = PickUnique(StillwachtCatalog.Quirks, 3, q => q.Id, used);
            State.QuirkCache[key] = list;
        }
        return list;
    }

    public bool OpenQuirkPicker(StillwachtScreen returnScreen)
    {
        int hi = State.Party.FindIndex(h => h.QuirkId is null);
        if (hi < 0) return false;
        State.QuirkPicker = new QuirkPickerState
        {
            ReturnScreen = returnScreen,
            HeroIdx = hi,
            Options = GetCachedQuirkOptions(hi)
        };
        State.Screen = StillwachtScreen.Quirk;
        return true;
    }

    public void CancelQuirkPicker()
    {
        var ret = State.QuirkPicker?.ReturnScreen ?? StillwachtScreen.Map;
        State.QuirkPicker = null;
        State.Screen = ret;
    }

    public void SelectQuirkHero(int hi)
    {
        if (State.QuirkPicker is null || hi < 0 || hi >= State.Party.Count || State.Party[hi].QuirkId is not null) return;
        State.QuirkPicker.HeroIdx = hi;
        State.QuirkPicker.Options = GetCachedQuirkOptions(hi);
    }

    public bool ApplyHeroQuirk(int optIdx)
    {
        var qp = State.QuirkPicker;
        if (qp is null || optIdx < 0 || optIdx >= qp.Options.Count) return false;
        var q = qp.Options[optIdx];
        var h = State.Party[qp.HeroIdx];
        if (h.QuirkId is not null) return false;

        var ret = qp.ReturnScreen;
        if (ret == StillwachtScreen.Shop)
        {
            if (State.Shop is null || !State.Shop.IsBlackMarket || State.Shop.QuirkUsed || State.Gold < 10) return false;
            State.Gold -= 10;
            State.Shop.QuirkUsed = true;
        }
        h.QuirkId = q.Id;
        State.QuirkPicker = null;
        if (ret == StillwachtScreen.Shop && State.Shop is not null)
        {
            State.Shop.Toast = $"{h.Name} erhält Macke „{q.Name}“!";
            State.Screen = StillwachtScreen.Shop;
        }
        else
        {
            if (State.Mystery is not null) State.Mystery.Result = $"{h.Name} trägt nun die Macke „{q.Name}“ (+ {q.Upside} / - {q.Downside})!";
            State.Screen = State.Mystery is not null ? StillwachtScreen.Event : StillwachtScreen.Map;
        }
        EmitSound("bell");
        return true;
    }

    public bool PickTalent(int idx)
    {
        if (State.PendingTalents.Count == 0) return false;
        var opts = State.PendingTalents[0];
        if (idx < 0 || idx >= opts.Count) return false;
        State.Talents.Add(opts[idx]);
        State.PendingTalents.RemoveAt(0);
        State.Screen = State.PendingTalents.Count > 0 ? StillwachtScreen.Talent : (State.Reward is not null ? StillwachtScreen.Reward : StillwachtScreen.Map);
        return true;
    }

    public bool PickReward(int idx, int heroIdx = 0)
    {
        var rw = State.Reward;
        if (rw is null || rw.Picked || idx < 0 || idx >= rw.Choices.Count) return false;
        var ch = rw.Choices[idx];
        if (ch.Kind == "weapon" && ch.Weapon is not null)
        {
            var h = State.Party[Math.Clamp(heroIdx, 0, State.Party.Count - 1)];
            if (h.Weapons.Count >= 4)
            {
                rw.Toast = $"{h.Name} hat schon 4 Waffen — wähle anderen Helden oder überspringe.";
                return false;
            }
            h.Weapons.Add(MakeWeaponSlot(ch.Weapon));
        }
        else if (ch.Kind == "relic" && ch.Relic is not null)
        {
            State.Relics.Add(ch.Relic);
        }
        else
        {
            State.Gold += ch.Gold;
            HealPartyFlat(ch.Heal);
        }
        rw.Picked = true;
        State.Reward = null;
        State.Screen = StillwachtScreen.Map;
        return true;
    }

    public void SkipReward()
    {
        State.Reward = null;
        State.Screen = StillwachtScreen.Map;
    }

    private List<ShopOffer> RollShopOffers(bool isBlackMarket)
    {
        var ownedRelics = State.Relics.Select(r => r.Id).ToHashSet(StringComparer.Ordinal);
        var offers = new List<ShopOffer>();
        if (isBlackMarket)
        {
            var loudPool = StillwachtCatalog.Weapons.Where(w => w.BlackMarket || w.Tags.Contains("loud")).ToList();
            var weapons = PickUnique(loudPool, 2, w => w.Id);
            var bmRelics = PickUnique(StillwachtCatalog.Relics.Where(r => r.BlackMarket), 2, r => r.Id, ownedRelics);
            foreach (var def in weapons) offers.Add(new ShopOffer { Id = $"bm_{def.Id}", Kind = "weapon", Weapon = def, Cost = (int)Math.Round(def.Cost * 1.15, MidpointRounding.AwayFromZero) });
            foreach (var def in bmRelics) offers.Add(new ShopOffer { Id = $"bmr_{def.Id}", Kind = "relic", Relic = def, Cost = def.Cost });
            if (offers.Count < 4)
            {
                var used = weapons.Select(w => w.Id).ToHashSet(StringComparer.Ordinal);
                foreach (var extra in PickUnique(loudPool, 4 - offers.Count, w => w.Id, used))
                    offers.Add(new ShopOffer { Id = $"bm_{extra.Id}", Kind = "weapon", Weapon = extra, Cost = (int)Math.Round(extra.Cost * 1.15, MidpointRounding.AwayFromZero) });
            }
            return offers;
        }

        var regWeapons = StillwachtCatalog.Weapons.Where(w => !w.BlackMarket).ToList();
        var regRelics = StillwachtCatalog.Relics.Where(r => !r.BlackMarket).ToList();
        var rW = PickUnique(regWeapons, 2, w => w.Id);
        var rR = PickUnique(regRelics, 2, r => r.Id, ownedRelics);
        foreach (var def in rW) offers.Add(new ShopOffer { Id = $"sw_{def.Id}", Kind = "weapon", Weapon = def, Cost = def.Cost });
        foreach (var def in rR) offers.Add(new ShopOffer { Id = $"sr_{def.Id}", Kind = "relic", Relic = def, Cost = def.Cost });
        if (offers.Count < 4)
        {
            var used = rW.Select(w => w.Id).ToHashSet(StringComparer.Ordinal);
            foreach (var extra in PickUnique(regWeapons, 4 - offers.Count, w => w.Id, used))
                offers.Add(new ShopOffer { Id = $"sw_{extra.Id}", Kind = "weapon", Weapon = extra, Cost = extra.Cost });
        }
        return offers;
    }

    public void OpenShop(bool isBlackMarket)
    {
        State.ModCache.Clear();
        State.QuirkCache.Clear();
        State.Shop = new ShopState
        {
            Offers = RollShopOffers(isBlackMarket),
            IsBlackMarket = isBlackMarket
        };
        State.Screen = StillwachtScreen.Shop;
        EmitSound("door");
    }

    public bool BuyOffer(int offerIdx, int heroIdx = 0)
    {
        var sh = State.Shop;
        if (sh is null || offerIdx < 0 || offerIdx >= sh.Offers.Count) return false;
        var off = sh.Offers[offerIdx];
        if (off.Bought) return false;
        if (State.Gold < off.Cost) { sh.Toast = "Nicht genug Gold!"; return false; }

        if (off.Kind == "weapon" && off.Weapon is not null)
        {
            var h = State.Party[Math.Clamp(heroIdx, 0, State.Party.Count - 1)];
            if (h.Weapons.Count >= 4) { sh.Toast = $"{h.Name} hat 4/4 Waffen — verkaufe erst eine."; return false; }
            h.Weapons.Add(MakeWeaponSlot(off.Weapon));
            sh.Toast = $"{h.Name} rüstet {off.Weapon.Name} aus.";
        }
        else if (off.Relic is not null)
        {
            State.Relics.Add(off.Relic);
            sh.Toast = $"Relikt erhalten: {off.Relic.Name}.";
        }
        State.Gold -= off.Cost;
        off.Bought = true;
        EmitSound("latch");
        return true;
    }

    public bool SellWeapon(int heroIdx, int weaponIdx)
    {
        var sh = State.Shop;
        if (sh is null || heroIdx < 0 || heroIdx >= State.Party.Count) return false;
        var h = State.Party[heroIdx];
        if (h.Weapons.Count <= 1 || weaponIdx < 0 || weaponIdx >= h.Weapons.Count) { sh.Toast = "Mindestens 1 Waffe behalten!"; return false; }
        var w = h.Weapons[weaponIdx];
        h.Weapons.RemoveAt(weaponIdx);
        int refund = (int)Math.Round(w.Def.Cost * 0.5, MidpointRounding.AwayFromZero);
        State.Gold += refund;
        sh.Toast = $"{w.Def.Name} für +{refund} Gold verkauft.";
        return true;
    }

    public bool BuyBlackMarketHeal()
    {
        var sh = State.Shop;
        if (sh is null || !sh.IsBlackMarket || sh.HealUsed || State.Gold < 14) return false;
        State.Gold -= 14;
        sh.HealUsed = true;
        foreach (var h in State.Party)
            h.Hp = Math.Min(h.MaxHp, h.Hp + (int)Math.Round(h.MaxHp * 0.35, MidpointRounding.AwayFromZero));
        sh.Toast = "Schmuggel-Verband angelegt (+35% Max-HP für alle).";
        return true;
    }

    public bool BuyShopBribe()
    {
        var sh = State.Shop;
        if (sh is null || sh.BribeUsed || State.Gold < 16 || State.Unrest <= 0) return false;
        State.Gold -= 16;
        State.Unrest = Math.Max(0, State.Unrest - 2);
        sh.BribeUsed = true;
        sh.Toast = "Wache bestochen: Stadt-Unruhe -2!";
        SyncUnrestMapEffects();
        return true;
    }

    public void OpenSabotage(MapNode node)
    {
        string sabId = node.SabotageId ?? (State.Act == 1 ? "sab_horn" : "sab_bellrope");
        var def = StillwachtCatalog.Sabotages[sabId];
        State.ModCache.Clear();
        State.Sabotage = new SabotageState { Def = def };
        State.Screen = StillwachtScreen.Sabotage;
    }

    public bool PickSabotageChoice(int idx)
    {
        var sab = State.Sabotage;
        if (sab is null || sab.Result is not null || idx < 0 || idx >= sab.Def.Choices.Length) return false;
        var ch = sab.Def.Choices[idx];
        if (ch.CanPick is not null && !ch.CanPick(this)) return false;
        sab.Result = ch.Execute(this);
        SyncUnrestMapEffects();
        EmitSound("clank");
        return true;
    }

    public void OpenWarehouse()
    {
        State.Gold += 32;
        GrantXp(10);
        var rPick = PickUniqueRegularRelic();
        var wPick = PickUnique(StillwachtCatalog.Weapons.Where(w => !w.BlackMarket), 1, w => w.Id).FirstOrDefault();
        var choices = new List<RewardOption>();
        if (rPick is not null) choices.Add(new RewardOption { Id = $"whr_{rPick.Id}", Kind = "relic", Relic = rPick });
        if (wPick is not null) choices.Add(new RewardOption { Id = $"whw_{wPick.Id}", Kind = "weapon", Weapon = wPick });
        choices.Add(new RewardOption { Id = "wh_gold", Kind = "gold_heal", Gold = 24, Heal = 10 });

        State.Reward = new RewardState
        {
            IsWarehouse = true,
            RoomGold = 32,
            RoomXp = 10,
            PrevUnrest = State.Unrest,
            Choices = choices
        };
        State.Screen = State.PendingTalents.Count > 0 ? StillwachtScreen.Talent : StillwachtScreen.Reward;
        EmitSound("door");
    }

    public bool EnterNode(string nodeId)
    {
        var reach = GetReachableIds();
        if (!reach.Contains(nodeId)) return false;
        var node = FindNode(nodeId);
        if (node is null || State.Map is null) return false;
        node.Visited = true;
        State.Map.CurrentNodeId = node.Id;

        if (node.Kind == MapNodeKind.Warehouse) OpenWarehouse();
        else if (node.Kind == MapNodeKind.BlackMarket) OpenShop(true);
        else if (node.Status is MapNodeStatus.Patrol or MapNodeStatus.Locked || node.Kind is MapNodeKind.Combat or MapNodeKind.Elite or MapNodeKind.Boss)
            StartCombat(node);
        else if (node.Kind == MapNodeKind.Sabotage) OpenSabotage(node);
        else if (node.Kind == MapNodeKind.Shop) OpenShop(false);
        else if (node.Kind == MapNodeKind.Camp)
        {
            State.ModCache.Clear();
            State.Camp = new CampState();
            State.Screen = StillwachtScreen.Camp;
        }
        else if (node.Kind == MapNodeKind.Event)
        {
            State.ModCache.Clear();
            State.QuirkCache.Clear();
            var seen = State.SeenEvents.ToHashSet(StringComparer.Ordinal);
            var ev = PickUnique(StillwachtCatalog.MysteryEvents, 1, e => e.Id, seen).FirstOrDefault();
            if (ev is null)
            {
                State.SeenEvents.Clear();
                if (State.LastEventId is not null) State.SeenEvents.Add(State.LastEventId);
                ev = PickUnique(StillwachtCatalog.MysteryEvents, 1, e => e.Id, State.SeenEvents.ToHashSet(StringComparer.Ordinal)).FirstOrDefault()
                    ?? StillwachtCatalog.MysteryEvents[0];
            }
            State.LastEventId = ev.Id;
            State.SeenEvents.Add(ev.Id);
            State.Mystery = new MysteryState { Event = ev };
            State.Screen = StillwachtScreen.Event;
        }
        return true;
    }

    public bool CampAction(string kind)
    {
        if (State.Camp is null || State.Camp.Done) return false;
        if (kind == "hide")
        {
            State.Unrest = 0;
            State.NextSilentBonus = true;
            SyncUnrestMapEffects();
            State.Camp = new CampState { Done = true, Message = "Untergetaucht: Stadt-Unruhe auf 0 gesenkt & nächster Kampf startet bei 0 Lärm!" };
        }
        else if (kind == "mod")
        {
            OpenModPicker(StillwachtScreen.Camp);
        }
        else
        {
            foreach (var h in State.Party)
                h.Hp = Math.Min(h.MaxHp, h.Hp + (int)Math.Round(h.MaxHp * 0.45, MidpointRounding.AwayFromZero));
            State.Camp = new CampState { Done = true, Message = "Alle Helden haben sich im Unterschlupf ausgeruht (+45% Max-HP)." };
        }
        return true;
    }

    public bool PickEventChoice(int idx)
    {
        var m = State.Mystery;
        if (m is null || m.Result is not null || idx < 0 || idx >= m.Event.Choices.Length) return false;
        string? res = m.Event.Choices[idx].Execute(this);
        if (res is not null)
        {
            m.Result = res;
            SyncUnrestMapEffects();
        }
        return true;
    }

    public void ReturnToMapFromModal()
    {
        State.Screen = State.PendingTalents.Count > 0 ? StillwachtScreen.Talent : StillwachtScreen.Map;
    }
}
