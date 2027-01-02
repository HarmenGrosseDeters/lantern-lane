using Godot;
using LanternLane.Vigil.Core.Stillwacht;
using LanternLane.Vigil.Godot.Side2D;

namespace LanternLane.Vigil.Godot.Stillwacht;

/// <summary>
/// Hand-painted 2D side-view combat arena ("Tusche &amp; Laternenlicht") rendering bespoke sprites
/// for all 6 heroes, 8 enemies, and 4 interactive Alley Props with breathing animation, smooth
/// knockback slides, live weapon-hover HP/knockback/kill previews, comic combo banners, and tooltips.
/// </summary>
public sealed partial class StillwachtArena : Node2D
{
    public const float GroundY = 466f;
    private static readonly float[] HeroSlotX = [455f, 295f, 138f]; // 0=Front, 1=Mitte, 2=Back

    private sealed class FloatingText
    {
        public Vector2 Pos;
        public string Text = "";
        public Color Color;
        public float Age;
        public float Life = 1.45f;
    }

    private sealed class BoltStreak
    {
        public Vector2 From;
        public Vector2 To;
        public Color Color;
        public float Age;
        public float Life = 0.36f;
    }

    private readonly Dictionary<string, float> enemyVisualX = new(StringComparer.Ordinal);
    private readonly Dictionary<string, float> unitLungeX = new(StringComparer.Ordinal);
    private readonly Dictionary<string, float> unitFlash = new(StringComparer.Ordinal);
    private readonly List<FloatingText> floats = [];
    private readonly List<BoltStreak> bolts = [];
    private readonly List<(Rect2 Rect, int HeroIdx)> heroHits = [];
    private readonly List<(Rect2 Rect, int EnemyIdx)> enemyHits = [];
    private Rect2 propHit;

    private Font font = null!;
    private Font boldFont = null!;
    private float time;
    private int swapPickIdx = -1;

    // Dramatic top-center ink callout banner
    private string bannerText = "";
    private string bannerSub = "";
    private Color bannerColor = new(0.95f, 0.78f, 0.36f);
    private float bannerAge = 9f;
    private const float BannerLife = 1.85f;
    private string? lastAnnouncedFightKey;

    public StillwachtEngine? Engine { get; set; }
    public StillwachtArt? Art { get; set; }
    public SideSparks? Sparks { get; set; }
    public Vector2 MousePos { get; set; }
    public int HoveredWeaponIdx { get; set; } = -1;
    public int SwapPickIdx { get => swapPickIdx; set => swapPickIdx = value; }
    public string? TooltipTitle { get; private set; }
    public string? TooltipBody { get; private set; }

    public override void _Ready()
    {
        ZIndex = 12;
        font = new SystemFont { FontNames = ["Georgia", "Palatino Linotype", "DejaVu Serif", "Segoe UI", "serif"], FontWeight = 500 };
        boldFont = new SystemFont { FontNames = ["Georgia", "Palatino Linotype", "DejaVu Serif", "Segoe UI", "serif"], FontWeight = 700 };
    }

    public void ResetCombatVisuals()
    {
        enemyVisualX.Clear();
        unitLungeX.Clear();
        unitFlash.Clear();
        floats.Clear();
        bolts.Clear();
        bannerAge = 9f;
        lastAnnouncedFightKey = null;
    }

    public void ShowBanner(string title, string sub, Color color)
    {
        bannerText = title;
        bannerSub = sub;
        bannerColor = color;
        bannerAge = 0f;
    }

    public Vector2 GetUnitCenter(string unitId)
    {
        var eng = Engine;
        if (eng is null) return new Vector2(640f, 360f);
        if (unitId == "prop") return new Vector2(600f, eng.State.Combat?.Prop.Id == "prop_lantern" ? 236f : GroundY - 52f);
        if (unitId.StartsWith("h_", StringComparison.Ordinal))
        {
            string hid = unitId[2..];
            int idx = eng.State.Party.FindIndex(h => h.Id == hid);
            if (idx >= 0 && idx < HeroSlotX.Length) return new Vector2(HeroSlotX[idx], GroundY - 96f);
        }
        var c = eng.State.Combat;
        if (c is not null)
        {
            int ei = c.Enemies.FindIndex(e => e.Id == unitId);
            if (ei >= 0)
            {
                float x = enemyVisualX.TryGetValue(unitId, out float vx) ? vx : EnemyTargetX(c.Enemies.Count, ei);
                return new Vector2(x, GroundY - 96f);
            }
        }
        return new Vector2(640f, 360f);
    }

    public void ProcessVisualEvents(IReadOnlyList<StillwachtVisualEvent> events, Action<float> addShake, SideSounds? sounds, float soundVolumeDb)
    {
        foreach (var ev in events)
        {
            Color col = ParseHex(ev.ColorHex, new Color(0.95f, 0.84f, 0.56f));
            switch (ev.Kind)
            {
                case StillwachtVisualEventKind.SoundHint:
                    if (soundVolumeDb > -40f) sounds?.Play(ev.Text, soundVolumeDb);
                    break;
                case StillwachtVisualEventKind.FloatText:
                {
                    Vector2 at = GetUnitCenter(ev.TargetId) + new Vector2(0f, -72f - (floats.Count % 3) * 20f);
                    floats.Add(new FloatingText { Pos = at, Text = ev.Text, Color = col });
                    break;
                }
                case StillwachtVisualEventKind.HeroAttack:
                {
                    unitLungeX[ev.SourceId] = 48f;
                    unitFlash[ev.TargetId] = 0.24f;
                    Vector2 from = GetUnitCenter(ev.SourceId) + new Vector2(34f, -14f);
                    Vector2 to = GetUnitCenter(ev.TargetId);
                    bolts.Add(new BoltStreak { From = from, To = to, Color = col });
                    Sparks?.Burst(to, (to - from).Normalized(), 16, 360f, col);
                    addShake(4.2f);
                    break;
                }
                case StillwachtVisualEventKind.EnemyAttack:
                {
                    unitLungeX[ev.SourceId] = -42f;
                    unitFlash[ev.TargetId] = 0.28f;
                    Vector2 from = GetUnitCenter(ev.SourceId) + new Vector2(-30f, -14f);
                    Vector2 to = GetUnitCenter(ev.TargetId);
                    bolts.Add(new BoltStreak { From = from, To = to, Color = col });
                    Sparks?.Burst(to, (to - from).Normalized(), 14, 300f, col);
                    addShake(ev.Amount > 0 ? 6.5f : 3.0f);
                    break;
                }
                case StillwachtVisualEventKind.Reaction:
                {
                    Vector2 at = GetUnitCenter(ev.TargetId);
                    Sparks?.Wave(at, 96f, col, 0.36f);
                    Sparks?.Burst(at, Vector2.Zero, 24, 440f, col);
                    ShowBanner(ev.Text, "KOMBO-REAKTION", col);
                    addShake(8.0f);
                    break;
                }
                case StillwachtVisualEventKind.Knockback:
                {
                    Vector2 at = GetUnitCenter(ev.TargetId);
                    unitFlash[ev.SourceId] = 0.32f;
                    unitFlash[ev.TargetId] = 0.32f;
                    Sparks?.Wave(at, 105f, new Color(1.0f, 0.82f, 0.40f), 0.36f);
                    Sparks?.Burst(at, Vector2.Right, 26, 480f, new Color(1.0f, 0.78f, 0.36f));
                    ShowBanner("RÜCKSTOSS-KOLLISION!", "Je 5 Schaden & Zustands-Übertrag", new Color(1.0f, 0.82f, 0.38f));
                    addShake(9.5f);
                    break;
                }
                case StillwachtVisualEventKind.ChainIgnite:
                {
                    Vector2 at = ev.TargetId == "all" ? new Vector2(880f, GroundY - 82f) : GetUnitCenter(ev.TargetId);
                    Sparks?.Wave(at, 160f, new Color(1.0f, 0.52f, 0.16f), 0.44f);
                    Sparks?.Burst(at, Vector2.Up, 38, 540f, new Color(1.0f, 0.56f, 0.18f), 1.6f, 520f, false, 0.58f, 4.2f);
                    ShowBanner(ev.Text, "0 EXTRA-LÄRM!", new Color(1.0f, 0.56f, 0.20f));
                    addShake(11.5f);
                    break;
                }
                case StillwachtVisualEventKind.FriendlyFire:
                {
                    Vector2 from = GetUnitCenter(ev.SourceId);
                    Vector2 to = GetUnitCenter(ev.TargetId);
                    bolts.Add(new BoltStreak { From = from, To = to, Color = new Color(0.50f, 0.92f, 0.56f), Life = 0.48f });
                    Sparks?.Burst(to, (to - from).Normalized(), 20, 380f, new Color(0.52f, 0.90f, 0.56f));
                    ShowBanner("FREMD-FEUER!", "Ausgerutschter Gegner fängt den Bolzen ab!", new Color(0.52f, 0.90f, 0.56f));
                    addShake(7.5f);
                    break;
                }
                case StillwachtVisualEventKind.PropTrigger:
                {
                    Vector2 at = GetUnitCenter("prop");
                    Sparks?.Wave(at, 140f, col, 0.42f);
                    Sparks?.Burst(at, Vector2.Up, 30, 440f, col, 1.8f, 680f, false, 0.52f, 3.6f);
                    ShowBanner("GASSEN-REQUISIT!", ev.Text.Replace("prop_", "").ToUpperInvariant(), col);
                    addShake(9.0f);
                    break;
                }
                case StillwachtVisualEventKind.Spillover:
                {
                    Vector2 from = GetUnitCenter(ev.SourceId);
                    Vector2 to = GetUnitCenter(ev.TargetId);
                    bolts.Add(new BoltStreak { From = from, To = to, Color = new Color(0.84f, 0.62f, 0.96f), Life = 0.44f });
                    Sparks?.Burst(to, Vector2.Up, 16, 260f, new Color(0.84f, 0.62f, 0.96f));
                    break;
                }
                case StillwachtVisualEventKind.Alarm:
                {
                    Sparks?.Wave(new Vector2(640f, 150f), 280f, new Color(1.0f, 0.30f, 0.25f), 0.58f);
                    ShowBanner(ev.Text, "Verstärkung rückt aus den Gassen an!", new Color(1.0f, 0.34f, 0.28f));
                    addShake(11.0f);
                    break;
                }
            }
        }
    }

    public void Pass(float dt)
    {
        time += dt;
        bannerAge += dt;

        var eng = Engine;
        var c = eng?.State.Combat;
        if (eng is not null && c is not null && eng.State.Screen == StillwachtScreen.Combat)
        {
            string fightKey = $"{eng.State.Act}_{c.Node.Id}_{c.Venue.Id}";
            if (!string.Equals(lastAnnouncedFightKey, fightKey, StringComparison.Ordinal))
            {
                lastAnnouncedFightKey = fightKey;
                if (bannerAge >= BannerLife * 0.7f)
                    ShowBanner(c.Venue.Name.ToUpperInvariant(), c.Venue.Subtitle, new Color(0.95f, 0.78f, 0.38f));
            }
            for (int i = 0; i < c.Enemies.Count; i++)
            {
                var e = c.Enemies[i];
                float targetX = EnemyTargetX(c.Enemies.Count, i);
                if (!enemyVisualX.TryGetValue(e.Id, out float curX)) curX = targetX + 90f;
                enemyVisualX[e.Id] = Mathf.Lerp(curX, targetX, 1f - Mathf.Exp(-10.5f * dt));
            }
        }

        foreach (string key in unitLungeX.Keys.ToList())
        {
            float v = Mathf.Lerp(unitLungeX[key], 0f, 1f - Mathf.Exp(-14f * dt));
            if (Mathf.Abs(v) < 0.4f) unitLungeX.Remove(key);
            else unitLungeX[key] = v;
        }
        foreach (string key in unitFlash.Keys.ToList())
        {
            float v = unitFlash[key] - dt;
            if (v <= 0f) unitFlash.Remove(key);
            else unitFlash[key] = v;
        }
        for (int i = floats.Count - 1; i >= 0; i--)
        {
            floats[i].Age += dt;
            floats[i].Pos.Y -= 32f * dt;
            if (floats[i].Age >= floats[i].Life) floats.RemoveAt(i);
        }
        for (int i = bolts.Count - 1; i >= 0; i--)
        {
            bolts[i].Age += dt;
            if (bolts[i].Age >= bolts[i].Life) bolts.RemoveAt(i);
        }
        QueueRedraw();
    }

    public bool TryClick(Vector2 pos)
    {
        var eng = Engine;
        var c = eng?.State.Combat;
        if (eng is null || c is null) return false;

        if (!c.Prop.Triggered && propHit.HasPoint(pos))
        {
            c.SelectedProp = !c.SelectedProp;
            return true;
        }

        foreach (var (rect, hi) in heroHits)
        {
            if (!rect.HasPoint(pos)) continue;
            if (swapPickIdx >= 0)
            {
                if (hi != swapPickIdx && eng.State.Party[hi].Hp > 0)
                    eng.SwapPositions(swapPickIdx, hi);
                swapPickIdx = -1;
            }
            else if (eng.State.Party[hi].Hp > 0)
            {
                c.SelectedHero = hi;
            }
            return true;
        }

        foreach (var (rect, ei) in enemyHits)
        {
            if (!rect.HasPoint(pos)) continue;
            if (ei >= 0 && ei < c.Enemies.Count && c.Enemies[ei].Hp > 0 && !eng.IsEnemyCovered(c.Enemies[ei]))
            {
                c.SelectedProp = false;
                c.SelectedEnemy = ei;
                return true;
            }
        }
        return false;
    }

    private sealed record HoverImpactForecast(
        Dictionary<string, int> HpLossByEnemyId,
        Dictionary<string, string> NoteByEnemyId,
        EnemyUnit? KnockbackFrom,
        EnemyUnit? KnockbackTo,
        bool ChainIgniteOnKnockback,
        bool WillHitProp);

    private HoverImpactForecast? ComputeHoverForecast(StillwachtEngine eng, CombatState c)
    {
        if (HoveredWeaponIdx < 0 || c.SelectedHero < 0 || c.SelectedHero >= eng.State.Party.Count) return null;
        var h = eng.State.Party[c.SelectedHero];
        if (h.Hp <= 0 || HoveredWeaponIdx >= h.Weapons.Count) return null;
        var wSlot = h.Weapons[HoveredWeaponIdx];
        if (wSlot.Used || wSlot.Def.Ap > c.Ap) return null;

        var losses = new Dictionary<string, int>(StringComparer.Ordinal);
        var notes = new Dictionary<string, string>(StringComparer.Ordinal);
        void AddLoss(EnemyUnit u, int amt)
        {
            losses[u.Id] = losses.GetValueOrDefault(u.Id) + amt;
        }

        if (c.SelectedProp && !c.Prop.Triggered && wSlot.Def.Target != WeaponTarget.Self)
        {
            var tags = StillwachtEngine.WeaponTags(wSlot);
            if (c.Prop.Id == "prop_tar" && tags.Contains("fire"))
            {
                int d = 9 + (eng.HasRelic("oil_lamp") ? 5 : 0);
                foreach (var e in c.Enemies.Where(x => x.Hp > 0))
                {
                    AddLoss(e, Math.Max(0, d - e.Block));
                    notes[e.Id] = "+3 Brand";
                }
            }
            else if (c.Prop.Id == "prop_lantern")
            {
                var front = c.Enemies.FirstOrDefault(x => x.Hp > 0);
                if (front is not null)
                {
                    AddLoss(front, Math.Max(0, 10 - front.Block));
                    notes[front.Id] = "+3 Brand · STUN";
                }
            }
            return new HoverImpactForecast(losses, notes, null, null, false, true);
        }

        if (wSlot.Def.Target == WeaponTarget.Self) return null;

        EnemyUnit? primary = c.SelectedEnemy >= 0 && c.SelectedEnemy < c.Enemies.Count && c.Enemies[c.SelectedEnemy].Hp > 0 && !eng.IsEnemyCovered(c.Enemies[c.SelectedEnemy])
            ? c.Enemies[c.SelectedEnemy]
            : null;
        var targets = wSlot.Def.Target == WeaponTarget.All
            ? c.Enemies.Where(e => e.Hp > 0).ToList()
            : primary is not null ? [primary] : new List<EnemyUnit>();
        if (targets.Count == 0) return null;

        EnemyUnit? kbFrom = null, kbTo = null;
        bool chainIgnite = false;
        int offset = 0;

        foreach (var e in targets)
        {
            var pv = eng.PreviewWeapon(h, wSlot, e, reactionOffset: offset, skipOilHandsNoise: wSlot.Def.Target == WeaponTarget.All);
            if (pv.Reactions.Count > 0) offset++;
            int armAfter = pv.Slips ? Math.Max(0, e.Armor - (1 + pv.ExtraArmorBreak)) : e.Armor;
            int blkAfter = pv.Slips ? 0 : e.Block;
            int directLoss = pv.Dmg > 0 ? Math.Max(0, Math.Max(1, pv.Dmg - (wSlot.Def.Pierce ? 0 : armAfter)) - (wSlot.Def.Pierce ? 0 : blkAfter)) : 0;
            if (directLoss > 0) AddLoss(e, directLoss);
            if (pv.Reactions.Count > 0) notes[e.Id] = string.Join("+", pv.Reactions);

            if (pv.Reactions.Contains("STICHFLAMME!"))
            {
                foreach (var oe in c.Enemies)
                    if (oe != e && oe.Hp > 0) AddLoss(oe, pv.ExtraAoe);
            }

            if (pv.Slips && e.Hp - directLoss > 0)
            {
                int eIdx = c.Enemies.IndexOf(e);
                var nb = c.Enemies.Skip(eIdx + 1).FirstOrDefault(x => x.Hp > 0);
                if (nb is not null)
                {
                    kbFrom ??= e;
                    kbTo ??= nb;
                    AddLoss(e, 5);
                    AddLoss(nb, Math.Max(0, 5 - nb.Block));
                    if (e.Burn > 0 && nb.Oil)
                    {
                        chainIgnite = true;
                        AddLoss(nb, 9);
                        foreach (var oe in c.Enemies) if (oe != nb && oe.Hp > 0) AddLoss(oe, 5);
                    }
                }
            }
        }

        return new HoverImpactForecast(losses, notes, kbFrom, kbTo, chainIgnite, false);
    }

    public override void _Draw()
    {
        heroHits.Clear();
        enemyHits.Clear();
        propHit = new Rect2();
        TooltipTitle = null;
        TooltipBody = null;

        var eng = Engine;
        var c = eng?.State.Combat;

        DrawRainAndMotes(c);

        if (eng is null || c is null || eng.State.Screen != StillwachtScreen.Combat) return;

        var forecast = ComputeHoverForecast(eng, c);

        // Warm cobblestone stage ground accent
        DrawLine(new Vector2(46f, GroundY + 6f), new Vector2(1234f, GroundY + 6f), new Color(0.88f, 0.68f, 0.34f, 0.20f), 2f);

        // Background tactical links (Guard cover shield arc + Torchbearer light cone)
        DrawTacticalLinks(c);

        // Interactive Alley Prop in center lane
        DrawAlleyProp(eng, c, forecast);

        // 3 Painted Heroes on left (Back=2, Mitte=1, Front=0)
        for (int hi = 2; hi >= 0; hi--)
        {
            if (hi >= eng.State.Party.Count) continue;
            DrawHeroSlot(eng, c, hi, HeroSlotX[hi]);
        }

        // Painted Enemies on right
        for (int ei = 0; ei < c.Enemies.Count; ei++)
        {
            var e = c.Enemies[ei];
            float ex = enemyVisualX.TryGetValue(e.Id, out float vx) ? vx : EnemyTargetX(c.Enemies.Count, ei);
            DrawEnemySlot(eng, c, ei, ex, forecast);
        }

        // Live Crossbow Friendly-Fire arc, Hover Knockback preview arc, & Rat Swarm indicator
        DrawTrajectoryOverlays(eng, c, forecast);

        // Transient attack bolts / slashes
        foreach (var b in bolts)
        {
            float t = 1f - b.Age / b.Life;
            DrawLine(b.From, b.To, b.Color with { A = 0.88f * t }, 5.0f * t);
            DrawLine(b.From, b.To, Colors.White with { A = 0.80f * t }, 1.8f * t);
        }

        // Floating combat numbers
        foreach (var f in floats)
        {
            float alpha = Mathf.Clamp(1f - Mathf.Pow(f.Age / f.Life, 2f), 0f, 1f);
            DrawOutlinedText(boldFont, f.Pos, f.Text, 17, f.Color with { A = alpha }, HorizontalAlignment.Center, 240f);
        }

        // Dramatic Ink Combo Callout Banner at top-center
        if (bannerAge < BannerLife && !string.IsNullOrEmpty(bannerText))
            DrawComboBanner();
    }

    private void DrawRainAndMotes(CombatState? c)
    {
        int noise = c?.Noise ?? 0;
        var venue = c?.Venue;
        bool isIndoor = venue?.IsIndoor ?? false;
        string vid = venue?.Id ?? "alley";

        if (!isIndoor)
        {
            float windBoost = vid == "rooftops" ? 0.42f : vid == "belfry" ? 0.28f : 0.20f;
            float wind = windBoost + noise * 0.015f;
            int drops = vid == "rooftops" ? 64 : 46;
            Color rainCol = vid == "rooftops" ? new(0.76f, 0.84f, 0.94f, 0.16f) : new(0.72f, 0.80f, 0.90f, 0.12f);
            for (int i = 0; i < drops; i++)
            {
                float seed = i * 97.31f;
                float x = ((seed * 19.7f - time * (270f + (i % 5) * 35f) * wind) % 1340f + 1340f) % 1340f - 30f;
                float y = (seed * 11.3f + time * (440f + (i % 4) * 58f)) % 490f;
                DrawLine(new Vector2(x, y), new Vector2(x - 10f * wind, y + 18f), rainCol, 1f);
            }
        }

        int moteCount = vid == "foundry" ? 34 : isIndoor ? 26 : 18;
        float riseSpeed = vid == "foundry" ? 42f : isIndoor ? 14f : 19f;
        Color moteBase = vid == "foundry"
            ? new(1.0f, 0.48f, 0.16f)
            : vid == "sewer_vault"
                ? new(0.76f, 0.86f, 0.68f)
                : new(1.0f, 0.74f, 0.34f);

        for (int i = 0; i < moteCount; i++)
        {
            float mx = 90f + ((i * 79f + Mathf.Sin(time * (0.65f + (i % 3) * 0.2f) + i) * 36f) % 1100f);
            float my = 110f + (((i * 51f - time * riseSpeed) % 340f) + 340f) % 340f;
            float a = 0.20f + 0.20f * Mathf.Sin(time * 3.1f + i * 1.7f);
            float r = vid == "foundry" ? (1.8f + (i % 3) * 0.7f) : 2.1f;
            DrawCircle(new Vector2(mx, my), r, moteBase with { A = a });
        }
    }

    private void DrawTacticalLinks(CombatState c)
    {
        var activeGuard = c.Enemies.FirstOrDefault(g => g.Hp > 0 && g.Kind == "guard" && !g.CoverBroken && !g.Stunned);
        if (activeGuard is not null)
        {
            float gx = enemyVisualX.GetValueOrDefault(activeGuard.Id, 760f);
            foreach (var sc in c.Enemies)
            {
                if (sc.Hp <= 0 || sc.Kind != "scout") continue;
                float sx = enemyVisualX.GetValueOrDefault(sc.Id, 960f);
                DrawArc(new Vector2((gx + sx) * 0.5f, GroundY - 34f), Mathf.Abs(sx - gx) * 0.5f, Mathf.Pi, Mathf.Tau, 26, new Color(0.56f, 0.78f, 0.96f, 0.48f), 2.6f);
            }
        }

        foreach (var tr in c.Enemies)
        {
            if (tr.Hp <= 0 || tr.Kind != "torch" || tr.Extinguished || tr.Slipped || tr.Silenced || tr.Stunned) continue;
            float tx = enemyVisualX.GetValueOrDefault(tr.Id, 900f) - 48f;
            Vector2[] cone = [new(tx, GroundY - 122f), new(90f, GroundY - 175f), new(90f, GroundY - 4f)];
            DrawColoredPolygon(cone, new Color(1.0f, 0.62f, 0.22f, 0.09f));
        }
    }

    private void DrawAlleyProp(StillwachtEngine eng, CombatState c, HoverImpactForecast? forecast)
    {
        var prop = c.Prop;
        bool lantern = prop.Id == "prop_lantern";
        float cx = 598f;
        float sway = lantern && !prop.Triggered ? Mathf.Sin(time * (2.2f + c.Noise * 1.5f)) * (3f + c.Noise * 5.0f) : 0f;
        Vector2 anchor = lantern ? new Vector2(cx + sway, 278f) : new Vector2(cx, GroundY);

        Rect2 hit = lantern ? new Rect2(cx - 48f, 162f, 96f, 128f) : new Rect2(cx - 52f, GroundY - 116f, 104f, 124f);
        propHit = hit;
        bool hovered = hit.HasPoint(MousePos);
        if (hovered)
        {
            TooltipTitle = $"Gassen-Requisit: {prop.Name}" + (prop.Triggered ? " (Ausgelöst)" : " (Klickbar)");
            TooltipBody = prop.Desc;
        }

        if (lantern && !prop.Triggered)
        {
            DrawLine(new Vector2(cx, 64f), anchor + new Vector2(0f, -104f), new Color(0.38f, 0.36f, 0.38f, 0.90f), 2.5f);
            DrawCircle(anchor + new Vector2(0f, -45f), 46f, new Color(1.0f, 0.68f, 0.24f, 0.16f + 0.04f * Mathf.Sin(time * 7f)));
            DrawDashedLine(anchor + new Vector2(22f, -18f), new Vector2(745f, GroundY - 112f), new Color(1.0f, 0.78f, 0.34f, 0.50f), 1.8f, 6f);
        }
        else if (!lantern)
        {
            DrawEllipse(new Vector2(cx, GroundY + 3f), 40f, 10f, new Color(0.02f, 0.02f, 0.03f, 0.70f));
        }

        // Selection or hover highlight
        if (!prop.Triggered && (c.SelectedProp || forecast?.WillHitProp == true || hovered))
        {
            float pulse = 0.72f + 0.28f * Mathf.Sin(time * 7f);
            Color rc = c.SelectedProp || forecast?.WillHitProp == true ? new Color(1.0f, 0.80f, 0.34f, pulse) : new Color(0.95f, 0.82f, 0.48f, 0.55f);
            DrawRect(hit.Grow(3f), rc with { A = rc.A * 0.14f });
            DrawRect(hit.Grow(3f), rc, false, c.SelectedProp ? 2.4f : 1.5f);
        }

        var tex = Art?.TryGetProp(prop.Id);
        if (tex is not null)
        {
            float targetH = prop.Id switch
            {
                "prop_tar" => 96f,
                "prop_lantern" => 116f,
                "prop_rats" => 84f,
                _ => 112f
            };
            float s = targetH / tex.GetHeight();
            float dw = tex.GetWidth() * s;
            float dh = targetH;
            Color mod = prop.Triggered ? new Color(0.42f, 0.40f, 0.44f, 0.45f) : Colors.White;
            if (prop.Id == "prop_tar" && prop.Triggered)
            {
                // Broken tar barrel -> wide shimmering dark-violet oil slick
                DrawEllipse(new Vector2(cx, GroundY + 2f), 58f, 13f, new Color(0.36f, 0.18f, 0.48f, 0.72f));
                DrawTextureRect(tex, new Rect2(anchor.X - dw * 0.5f, anchor.Y - dh * 0.45f, dw, dh * 0.45f), false, mod);
            }
            else if (!prop.Triggered || prop.Id is "prop_steam" or "prop_rats")
            {
                DrawTextureRect(tex, new Rect2(anchor.X - dw * 0.5f, anchor.Y - dh, dw, dh), false, mod);
            }
        }

        if (prop.Id == "prop_steam" && prop.Triggered)
        {
            for (int p = 0; p < 5; p++)
            {
                float py = GroundY - 35f - ((time * 32f + p * 26f) % 110f);
                float px = cx - 40f + p * 20f + Mathf.Sin(time * 2f + p) * 14f;
                DrawCircle(new Vector2(px, py), 24f, new Color(0.76f, 0.88f, 0.82f, 0.16f));
            }
        }

        string lbl = prop.Released ? "RATTEN FREI!" : prop.Triggered ? $"{prop.Code} (AUS)" : c.SelectedProp ? $"ZIEL: {prop.Code}" : prop.Code;
        Color lblCol = prop.Released ? new Color(0.96f, 0.42f, 0.38f) : prop.Triggered ? new Color(0.55f, 0.54f, 0.52f) : c.SelectedProp ? new Color(1.0f, 0.84f, 0.38f) : new Color(0.90f, 0.82f, 0.64f);
        DrawOutlinedText(boldFont, new Vector2(cx - 68f, lantern ? anchor.Y + 18f : GroundY + 20f), lbl, 11, lblCol, HorizontalAlignment.Center, 136f);
    }

    private void DrawHeroSlot(StillwachtEngine eng, CombatState c, int hi, float x)
    {
        var h = eng.State.Party[hi];
        bool isSel = hi == c.SelectedHero && h.Hp > 0;
        bool isSwapSrc = hi == swapPickIdx;
        float lunge = unitLungeX.GetValueOrDefault($"h_{h.Id}", 0f);
        float flash = unitFlash.GetValueOrDefault($"h_{h.Id}", 0f);
        float breath = h.Hp > 0 ? Mathf.Sin(time * 2.5f + hi * 1.4f) : 0f;
        float drawX = x + lunge;

        Rect2 hit = new(x - 68f, 180f, 136f, 296f);
        heroHits.Add((hit, hi));
        bool hovered = hit.HasPoint(MousePos);

        if (hovered)
        {
            var qDef = StillwachtCatalog.FindQuirk(h.QuirkId);
            TooltipTitle = $"{StillwachtCatalog.PositionNames[hi]}: {h.Name} ({h.Def.Role})";
            TooltipBody = $"Passiv ({StillwachtCatalog.PositionPassives[hi].Name}): {StillwachtCatalog.PositionPassives[hi].Desc}\nHelden-Vorteil: {h.Def.Upside}" +
                (qDef is not null ? $"\nMacke ({qDef.Name}): + {qDef.Upside} | - {qDef.Downside}" : "");
        }

        // Ground shadow & brass selection pedestal
        DrawEllipse(new Vector2(drawX, GroundY + 3f), 50f, 12f, new Color(0.02f, 0.02f, 0.03f, 0.78f));
        if (isSel || isSwapSrc || (hovered && h.Hp > 0))
        {
            Color ring = isSwapSrc ? new Color(0.54f, 0.78f, 0.98f, 0.92f)
                : isSel ? new Color(0.96f, 0.76f, 0.34f, 0.95f)
                : new Color(0.90f, 0.80f, 0.58f, 0.50f);
            DrawEllipseOutline(new Vector2(drawX, GroundY + 3f), 56f, 15f, ring, isSel || isSwapSrc ? 2.8f : 1.6f);
        }

        // Passive Front Schildwall protective arc
        if (hi == 0 && h.Hp > 0 && !h.Acted)
            DrawArc(new Vector2(drawX + 26f, GroundY - 94f), 82f, -1.10f, 1.10f, 22, new Color(0.52f, 0.78f, 0.98f, 0.44f), 3.6f);

        // Hand-painted 2D Hero Sprite grounded at feet with subtle breathing squash-and-stretch!
        var tex = Art?.TryGetHero(h.Id);
        if (tex is not null)
        {
            float baseH = h.Id == "bellringer" ? 210f : h.Id is "ashwitch" or "reaper" ? 204f : 196f;
            float scY = 1f + breath * 0.015f;
            float scX = 1f - breath * 0.008f;
            float dh = baseH * scY;
            float dw = (tex.GetWidth() / (float)tex.GetHeight()) * baseH * scX;
            Color mod = h.Hp <= 0 ? new Color(0.35f, 0.34f, 0.36f, 0.38f)
                : flash > 0f ? new Color(1.65f, 1.55f, 1.35f, 1f)
                : isSel ? new Color(1.06f, 1.04f, 1.00f, 1f)
                : new Color(0.94f, 0.93f, 0.95f, 1f);
            DrawTextureRect(tex, new Rect2(drawX - dw * 0.5f, GroundY - dh + 6f, dw, dh), false, mod);
        }

        // Compact Overhead Hero Plate (y = 178 .. 252)
        float bw = 136f;
        float px = x - bw * 0.5f;
        float py = 176f;
        DrawRect(new Rect2(px + 2f, py + 2f, bw, 74f), new Color(0f, 0f, 0f, 0.48f));
        DrawRect(new Rect2(px, py, bw, 74f), new Color(0.065f, 0.06f, 0.072f, 0.90f));
        DrawRect(new Rect2(px, py, bw, 74f), isSel ? new Color(0.96f, 0.76f, 0.34f) : new Color(0.38f, 0.32f, 0.25f, 0.82f), false, isSel ? 2.0f : 1.1f);

        DrawOutlinedText(boldFont, new Vector2(px + 6f, py + 15f), $"{StillwachtCatalog.PositionNames[hi].ToUpperInvariant()} · {h.Name}", 10, h.Hp > 0 ? new Color(0.95f, 0.92f, 0.84f) : new Color(0.55f, 0.52f, 0.50f), HorizontalAlignment.Left, bw - 10f);

        float hpPct = Mathf.Clamp(h.Hp / (float)Math.Max(1, h.MaxHp), 0f, 1f);
        DrawRect(new Rect2(px + 6f, py + 21f, bw - 12f, 13f), new Color(0.18f, 0.07f, 0.07f));
        DrawRect(new Rect2(px + 6f, py + 21f, (bw - 12f) * hpPct, 13f), new Color(0.76f, 0.28f, 0.26f));
        DrawOutlinedText(boldFont, new Vector2(px + 6f, py + 32f), $"{h.Hp}/{h.MaxHp} HP", 10, Colors.White, HorizontalAlignment.Center, bw - 12f);

        string statLine = $"Block {h.Block}  ·  Rüst {eng.EffectiveArmor(hi)}  ·  Ausw {h.Dodge}";
        DrawOutlinedText(font, new Vector2(px + 5f, py + 48f), statLine, 9, new Color(0.74f, 0.84f, 0.94f), HorizontalAlignment.Center, bw - 10f);

        bool losesPassiveOnHover = isSel && !h.Acted && HoveredWeaponIdx >= 0;
        string footer = h.Hp <= 0 ? "GEFALLEN"
            : h.ChargedHeavy ? "WUCHT +5 (0 LÄRM)"
            : losesPassiveOnHover ? "Aktion -> Passiv verfällt"
            : !h.Acted ? $"Passiv: {StillwachtCatalog.PositionPassives[hi].Name}"
            : h.Bleed > 0 ? $"BLUTUNG {h.Bleed}" : "Bereits aktiv";
        Color fCol = h.Hp <= 0 ? new Color(0.65f, 0.42f, 0.40f)
            : h.ChargedHeavy ? new Color(1.0f, 0.84f, 0.36f)
            : losesPassiveOnHover ? new Color(0.96f, 0.62f, 0.28f)
            : !h.Acted ? new Color(0.54f, 0.86f, 0.58f)
            : new Color(0.68f, 0.64f, 0.60f);
        DrawOutlinedText(boldFont, new Vector2(px + 5f, py + 63f), footer, 9, fCol, HorizontalAlignment.Center, bw - 10f);

        if (h.QuirkId is not null)
        {
            var qDef = StillwachtCatalog.FindQuirk(h.QuirkId);
            if (qDef is not null)
            {
                DrawRect(new Rect2(px + 6f, py - 18f, bw - 12f, 16f), new Color(0.24f, 0.13f, 0.34f, 0.94f));
                DrawRect(new Rect2(px + 6f, py - 18f, bw - 12f, 16f), new Color(0.78f, 0.58f, 0.94f, 0.85f), false, 1f);
                DrawOutlinedText(boldFont, new Vector2(px + 6f, py - 6f), $"MACKE: {qDef.Name}", 9, new Color(0.90f, 0.78f, 1.0f), HorizontalAlignment.Center, bw - 12f);
            }
        }
    }

    private void DrawEnemySlot(StillwachtEngine eng, CombatState c, int ei, float x, HoverImpactForecast? forecast)
    {
        var e = c.Enemies[ei];
        bool covered = eng.IsEnemyCovered(e);
        bool isSel = !c.SelectedProp && ei == c.SelectedEnemy && e.Hp > 0 && !covered;
        float lunge = unitLungeX.GetValueOrDefault(e.Id, 0f);
        float flash = unitFlash.GetValueOrDefault(e.Id, 0f);
        float breath = e.Hp > 0 ? Mathf.Sin(time * 2.3f + ei * 1.6f) : 0f;
        float drawX = x + lunge;

        Rect2 hit = new(x - 70f, 108f, 140f, 366f);
        enemyHits.Add((hit, ei));
        bool hovered = hit.HasPoint(MousePos);

        if (hovered && e.Hp > 0)
            SetEnemyTooltip(eng, e, covered);

        // Ground shadow, oil puddle & crimson target ring
        DrawEllipse(new Vector2(drawX, GroundY + 3f), e.IsBoss ? 64f : 48f, 12f, new Color(0.02f, 0.02f, 0.03f, 0.80f));
        if (e.Hp > 0 && e.Oil)
            DrawEllipse(new Vector2(drawX, GroundY + 4f), 46f, 11f, new Color(0.46f, 0.22f, 0.66f, 0.72f));

        int previewLoss = forecast?.HpLossByEnemyId.GetValueOrDefault(e.Id, 0) ?? 0;
        if (e.Hp > 0 && (isSel || (hovered && !covered) || previewLoss > 0))
        {
            Color ring = previewLoss > 0 ? new Color(1.0f, 0.76f, 0.28f, 0.92f)
                : isSel ? new Color(0.96f, 0.38f, 0.34f, 0.95f)
                : new Color(0.95f, 0.76f, 0.38f, 0.55f);
            DrawEllipseOutline(new Vector2(drawX, GroundY + 3f), e.IsBoss ? 70f : 54f, 15f, ring, isSel || previewLoss > 0 ? 3.0f : 1.6f);
        }

        // Hand-painted 2D Enemy Sprite grounded at feet
        var tex = Art?.TryGetEnemy(e.Kind);
        if (tex is not null)
        {
            float baseH = e.Kind switch
            {
                "boss2" => 256f,
                "boss1" => 238f,
                "hound" => 126f,
                "guard" => 214f,
                "ringer" => 212f,
                "torch" => 206f,
                _ => 196f
            };
            float scY = 1f + breath * 0.014f;
            float scX = 1f - breath * 0.007f;
            float dh = baseH * scY;
            float dw = (tex.GetWidth() / (float)tex.GetHeight()) * baseH * scX;
            Color mod = e.Hp <= 0 ? new Color(0.32f, 0.30f, 0.34f, 0.24f)
                : flash > 0f ? new Color(1.75f, 1.50f, 1.35f, 1f)
                : e.Extinguished ? new Color(0.68f, 0.72f, 0.78f, 1f)
                : covered ? new Color(0.84f, 0.88f, 0.96f, 0.92f)
                : Colors.White;
            DrawTextureRect(tex, new Rect2(drawX - dw * 0.5f, GroundY - dh + 6f, dw, dh), false, mod);
        }

        // Subtle animated burn embers / bleed drips over painted sprite
        if (e.Hp > 0 && e.Burn > 0)
        {
            for (int f = 0; f < 3; f++)
            {
                float fx = drawX - 18f + f * 18f;
                float fy = GroundY - 46f - ((time * 46f + f * 22f) % 62f);
                DrawCircle(new Vector2(fx, fy), 5.2f, new Color(1.0f, 0.54f, 0.14f, 0.72f));
            }
        }
        if (e.Hp > 0 && e.Bleed > 0)
        {
            float dy = (time * 54f) % 44f;
            DrawCircle(new Vector2(drawX + 16f, GroundY - 82f + dy), 3.4f, new Color(0.92f, 0.20f, 0.22f, 0.86f));
        }

        if (e.Hp <= 0)
        {
            DrawOutlinedText(boldFont, new Vector2(x - 52f, GroundY - 14f), "BESIEGT", 11, new Color(0.58f, 0.54f, 0.52f, 0.78f), HorizontalAlignment.Center, 104f);
            return;
        }

        // Overhead Intent Box (y = 104 .. 150)
        float bw = 142f;
        float bx = x - bw * 0.5f;
        float iy = 104f;
        var it = e.Intent;
        var ffTarget = it is not null && it.Kind == EnemyIntentKind.Single ? eng.FindFriendlyFireTarget(e) : null;
        int ffDmg = ffTarget is not null && it is not null ? (int)Math.Round(it.Dmg * (e.Slipped ? 0.5 : 1.0), MidpointRounding.AwayFromZero) : 0;
        bool cancelled = e.Stunned || (e.Silenced && it?.IsAlarm == true);

        Color intentBg = ffTarget is not null ? new Color(0.11f, 0.28f, 0.15f, 0.95f)
            : cancelled ? new Color(0.16f, 0.15f, 0.17f, 0.90f)
            : it?.IsAlarm == true ? new Color(0.38f, 0.10f, 0.10f, 0.95f)
            : new Color(0.15f, 0.09f, 0.09f, 0.93f);
        Color intentBorder = ffTarget is not null ? new Color(0.48f, 0.88f, 0.56f)
            : cancelled ? new Color(0.46f, 0.45f, 0.48f)
            : it?.IsAlarm == true ? new Color(1.0f, 0.36f, 0.30f)
            : new Color(0.86f, 0.46f, 0.36f);

        DrawRect(new Rect2(bx + 2f, iy + 2f, bw, 44f), new Color(0f, 0f, 0f, 0.45f));
        DrawRect(new Rect2(bx, iy, bw, 44f), intentBg);
        DrawRect(new Rect2(bx, iy, bw, 44f), intentBorder, false, 1.5f);

        string intentLbl = ffTarget is not null && it is not null
            ? $"FREMD-FEUER -> {ShortName(ffTarget.Name)} ({ffDmg}{(it.BloodTrail && ffTarget.Bleed > 1 ? "+6" : "")})"
            : cancelled ? $"[GESTOPPT] {it?.Label ?? ""}"
            : it?.Label ?? "";
        DrawOutlinedText(boldFont, new Vector2(bx + 4f, iy + 16f), intentLbl, 10, ffTarget is not null ? new Color(0.70f, 0.98f, 0.74f) : new Color(1.0f, 0.93f, 0.84f), HorizontalAlignment.Center, bw - 8f);
        DrawOutlinedText(font, new Vector2(bx + 4f, iy + 34f), e.NextIntent is not null ? $"Danach: {e.NextIntent.Label}" : "", 9, new Color(0.78f, 0.74f, 0.68f), HorizontalAlignment.Center, bw - 8f);

        // Enemy Name + Live Preview HP Bar + Status Chips (y = 152 .. 236)
        float py = 152f;
        DrawRect(new Rect2(bx + 2f, py + 2f, bw, 84f), new Color(0f, 0f, 0f, 0.45f));
        DrawRect(new Rect2(bx, py, bw, 84f), new Color(0.065f, 0.06f, 0.072f, 0.91f));
        DrawRect(new Rect2(bx, py, bw, 84f), isSel ? new Color(0.96f, 0.42f, 0.36f) : covered ? new Color(0.56f, 0.78f, 0.96f, 0.80f) : new Color(0.36f, 0.28f, 0.25f, 0.85f), false, isSel ? 2.2f : 1.1f);

        DrawOutlinedText(boldFont, new Vector2(bx + 4f, py + 15f), e.Name, 11, e.IsBoss ? new Color(1.0f, 0.84f, 0.42f) : new Color(0.95f, 0.91f, 0.83f), HorizontalAlignment.Center, bw - 8f);

        // HP bar with LIVE pulsing damage preview segment!
        float barW = bw - 12f;
        float hpPct = Mathf.Clamp(e.Hp / (float)Math.Max(1, e.MaxHp), 0f, 1f);
        int afterHp = Math.Max(0, e.Hp - previewLoss);
        float afterPct = Mathf.Clamp(afterHp / (float)Math.Max(1, e.MaxHp), 0f, 1f);

        DrawRect(new Rect2(bx + 6f, py + 21f, barW, 14f), new Color(0.18f, 0.07f, 0.07f));
        DrawRect(new Rect2(bx + 6f, py + 21f, barW * afterPct, 14f), new Color(0.84f, 0.26f, 0.24f));
        if (previewLoss > 0)
        {
            float pulse = 0.58f + 0.42f * Mathf.Sin(time * 9.5f);
            DrawRect(new Rect2(bx + 6f + barW * afterPct, py + 21f, barW * (hpPct - afterPct), 14f), new Color(1.0f, 0.82f, 0.32f, pulse));
        }

        string hpText = previewLoss > 0
            ? (afterHp == 0 ? $"BESIEGT! (-{previewLoss})" : $"{e.Hp} -> {afterHp} (-{previewLoss})")
            : $"{e.Hp}/{e.MaxHp} HP";
        DrawOutlinedText(boldFont, new Vector2(bx + 6f, py + 32f), hpText, 10, previewLoss > 0 && afterHp == 0 ? new Color(1.0f, 0.92f, 0.45f) : Colors.White, HorizontalAlignment.Center, barW);

        string defLine = $"Rüst {e.Armor}  ·  Block {e.Block}" + (e.Riposte > 0 && !e.Slipped && !e.Silenced && !e.Stunned ? $"  ·  Geg {e.Riposte}" : "");
        DrawOutlinedText(font, new Vector2(bx + 5f, py + 47f), defLine, 9, new Color(0.76f, 0.84f, 0.90f), HorizontalAlignment.Center, bw - 10f);

        // Status chips
        var chips = new List<(string Text, Color Col)>();
        if (covered) chips.Add(("GEDECKT", new Color(0.56f, 0.78f, 0.96f)));
        if (e.Oil) chips.Add(("ÖL", new Color(0.82f, 0.58f, 0.98f)));
        if (e.Mark) chips.Add(("MARK", new Color(1.0f, 0.84f, 0.36f)));
        if (e.Bleed > 0) chips.Add(($"BLUT {e.Bleed}", new Color(0.96f, 0.44f, 0.42f)));
        if (e.Burn > 0) chips.Add(($"BRAND {e.Burn}", new Color(1.0f, 0.60f, 0.24f)));
        if (e.Silenced) chips.Add(("STUMM", new Color(0.78f, 0.62f, 0.96f)));
        if (e.Slipped) chips.Add(("RUTSCH", new Color(0.98f, 0.82f, 0.38f)));
        if (e.Stunned) chips.Add(("STUN", new Color(1.0f, 0.86f, 0.44f)));
        if (e.Kind == "torch" && !e.Extinguished && !e.Slipped && !e.Silenced && !e.Stunned) chips.Add(("LICHT -1A", new Color(0.98f, 0.64f, 0.30f)));
        if (e.Kind == "ringer" && !e.Silenced && !e.Stunned) chips.Add(("RESONANZ", new Color(0.78f, 0.62f, 0.96f)));
        if (e.ImmuneReaction is not null) chips.Add(("IMMUN", new Color(1.0f, 0.40f, 0.38f)));

        float cx = bx + 5f;
        float cy = py + 53f;
        for (int ci = 0; ci < Math.Min(chips.Count, 4); ci++)
        {
            var (txt, col) = chips[ci];
            float tw = Math.Max(30f, font.GetStringSize(txt, HorizontalAlignment.Left, -1, 9).X + 8f);
            if (cx + tw > bx + bw - 4f) { cx = bx + 5f; cy += 15f; }
            DrawRect(new Rect2(cx, cy, tw, 13f), new Color(col.R * 0.24f, col.G * 0.24f, col.B * 0.24f, 0.96f));
            DrawRect(new Rect2(cx, cy, tw, 13f), col with { A = 0.82f }, false, 1f);
            DrawString(boldFont, new Vector2(cx + 3f, cy + 10f), txt, HorizontalAlignment.Left, tw - 4f, 9, col);
            cx += tw + 3f;
        }
    }

    private void SetEnemyTooltip(StillwachtEngine eng, EnemyUnit e, bool covered)
    {
        TooltipTitle = $"{e.Name} ({e.Hp}/{e.MaxHp} HP · Rüst {e.Armor} · Block {e.Block})";
        var lines = new List<string>();
        if (covered) lines.Add("GEDECKT: Vom Stadtwächter geschützt — erst Wächter ausrutschen lassen oder besiegen.");
        if (e.Oil) lines.Add("ÖL: Wucht -> Ausgerutscht (Rückstoß & Markiert) | Feuer -> Stichflamme!");
        if (e.Mark) lines.Add("MARKIERT: Präzise -> Meuchelschlag (2x + Blutung) | Knebel -> Verstummt!");
        if (e.Bleed > 0) lines.Add($"BLUTUNG {e.Bleed}: Schaden am Beginn der Gegner-Phase; ermöglicht Knebeln.");
        if (e.Burn > 0) lines.Add($"BRAND {e.Burn}: Feuerschaden pro Runde; Rutsch in eingeölten Nachbarn zündet 0-Lärm-Stichflamme!");
        if (e.Slipped) lines.Add("AUSGERUTSCHT: -50% Angriff & stolpert in die Schusslinie von Armbrustschützen (FREMD-FEUER)!");
        if (e.Silenced) lines.Add("VERSTUMMT: Alarm/Sammelruf gestoppt & -50% Angriff.");
        if (e.Kind == "torch" && !e.Extinguished) lines.Add("LICHTKEGEL: Streicht 1 Ausweichen zu Beginn der Gegner-Phase.");
        if (e.Kind == "ringer") lines.Add("RESONANZ: Jede laute Aktion (>= 2 Lärm) macht +1 Extra-Lärm.");
        if (e.Kind == "crossbow") lines.Add("BLUTSPUR: +6 Schaden gegen blutende Ziele — trifft aber ausgerutschte Verbündete!");
        if (e.Riposte > 0) lines.Add($"WACHSAM: {e.Riposte} Gegenschaden bei direktem Treffer (außer Rutsch/Stumm/Stun).");
        if (e.ImmuneReaction is not null) lines.Add($"BOSS-IMMUNITÄT: Diese Runde immun gegen {e.ImmuneReaction}!");
        if (lines.Count == 0) lines.Add("Klicken zum Anvisieren. Bei Tod schwappen Öl, halber Brand & halbe Blutung auf den Nachbarn über.");
        TooltipBody = string.Join("\n", lines.Take(4));
    }

    private void DrawTrajectoryOverlays(StillwachtEngine eng, CombatState c, HoverImpactForecast? forecast)
    {
        // 1. Live Hover Knockback Preview Arrow!
        if (forecast?.KnockbackFrom is not null && forecast.KnockbackTo is not null)
        {
            Vector2 from = GetUnitCenter(forecast.KnockbackFrom.Id) + new Vector2(18f, -12f);
            Vector2 to = GetUnitCenter(forecast.KnockbackTo.Id) + new Vector2(-18f, -12f);
            Color kc = forecast.ChainIgniteOnKnockback ? new Color(1.0f, 0.56f, 0.18f, 0.95f) : new Color(1.0f, 0.84f, 0.36f, 0.92f);
            DrawArc(new Vector2((from.X + to.X) * 0.5f, from.Y - 12f), Mathf.Abs(to.X - from.X) * 0.5f, Mathf.Pi, Mathf.Tau, 24, kc, 3.0f);
            string kLbl = forecast.ChainIgniteOnKnockback ? "KETTEN-STICHFLAMME (0 LÄRM)!" : "RÜCKSTOSS (je -5)";
            DrawOutlinedText(boldFont, new Vector2((from.X + to.X) * 0.5f - 105f, from.Y - 62f), kLbl, 11, kc, HorizontalAlignment.Center, 210f);
        }

        // 2. Live Crossbow Friendly-Fire green trajectory
        foreach (var e in c.Enemies)
        {
            if (e.Hp <= 0 || e.Intent?.Kind != EnemyIntentKind.Single) continue;
            var ff = eng.FindFriendlyFireTarget(e);
            if (ff is null) continue;
            Vector2 from = GetUnitCenter(e.Id) + new Vector2(-18f, -14f);
            Vector2 to = GetUnitCenter(ff.Id) + new Vector2(0f, -14f);
            DrawDashedLine(from, to, new Color(0.50f, 0.94f, 0.56f, 0.88f), 2.8f, 8f);
            DrawCircle(to, 8f, new Color(0.50f, 0.94f, 0.56f, 0.45f));
        }

        // 3. Released Rat Swarm visual mice scurrying at lowest-HP target
        if (c.Prop.Id == "prop_rats" && c.Prop.Released)
        {
            var rt = eng.GetRatSwarmTarget();
            if (rt is not null)
            {
                Vector2 targetPos = GetUnitCenter(rt.UnitId);
                for (int r = 0; r < 4; r++)
                {
                    float rx = targetPos.X - 28f + r * 18f + Mathf.Sin(time * 9.5f + r * 2.1f) * 7f;
                    float ry = GroundY - 2f + Mathf.Cos(time * 11.5f + r) * 2.5f;
                    DrawEllipse(new Vector2(rx, ry), 7.5f, 3.8f, new Color(0.11f, 0.09f, 0.10f));
                    DrawCircle(new Vector2(rx + 4f, ry - 1f), 1.6f, new Color(0.98f, 0.24f, 0.20f));
                }
                DrawOutlinedText(boldFont, new Vector2(targetPos.X - 65f, GroundY + 21f), "RATTEN-ZIEL (-6 +3 Blut)", 10, new Color(0.98f, 0.46f, 0.40f), HorizontalAlignment.Center, 130f);
            }
        }
    }

    private void DrawComboBanner()
    {
        float inT = Mathf.Clamp(bannerAge / 0.18f, 0f, 1f);
        float outT = Mathf.Clamp((BannerLife - bannerAge) / 0.30f, 0f, 1f);
        float alpha = Mathf.Min(inT, outT);
        float slideY = 66f - (1f - inT) * 24f;
        Rect2 br = new(440f, slideY, 400f, 40f);
        DrawRect(br, new Color(0.05f, 0.045f, 0.055f, 0.90f * alpha));
        DrawRect(br, bannerColor with { A = 0.92f * alpha }, false, 2.0f);
        DrawOutlinedText(boldFont, new Vector2(br.Position.X, br.Position.Y + 18f), bannerText, 15, bannerColor with { A = alpha }, HorizontalAlignment.Center, br.Size.X);
        if (!string.IsNullOrEmpty(bannerSub))
            DrawOutlinedText(font, new Vector2(br.Position.X, br.Position.Y + 34f), bannerSub, 10, new Color(0.94f, 0.90f, 0.82f, alpha), HorizontalAlignment.Center, br.Size.X);
    }

    private void DrawEllipse(Vector2 center, float rx, float ry, Color color)
    {
        const int seg = 22;
        var pts = new Vector2[seg];
        for (int i = 0; i < seg; i++)
        {
            float a = i / (float)seg * Mathf.Tau;
            pts[i] = center + new Vector2(Mathf.Cos(a) * rx, Mathf.Sin(a) * ry);
        }
        DrawColoredPolygon(pts, color);
    }

    private void DrawEllipseOutline(Vector2 center, float rx, float ry, Color color, float width)
    {
        const int seg = 26;
        var pts = new Vector2[seg + 1];
        for (int i = 0; i <= seg; i++)
        {
            float a = i / (float)seg * Mathf.Tau;
            pts[i] = center + new Vector2(Mathf.Cos(a) * rx, Mathf.Sin(a) * ry);
        }
        DrawPolyline(pts, color, width);
    }

    private void DrawOutlinedText(Font f, Vector2 at, string text, int size, Color color, HorizontalAlignment align, float width)
    {
        DrawStringOutline(f, at, text, align, width, size, 4, new Color(0.02f, 0.02f, 0.03f, 0.90f * color.A));
        DrawString(f, at, text, align, width, size, color);
    }

    private static float EnemyTargetX(int count, int idx)
    {
        if (count <= 1) return 875f;
        if (count == 2) return idx == 0 ? 795f : 1005f;
        if (count == 3) return 758f + idx * 182f;
        if (count == 4) return 732f + idx * 150f;
        return 718f + idx * (472f / Math.Max(1, count - 1));
    }

    private static string ShortName(string name)
        => name.Replace("Verstärkung: ", "V.", StringComparison.Ordinal);

    public static Color ParseHex(string hex, Color fallback)
        => !string.IsNullOrEmpty(hex) && Color.HtmlIsValid(hex) ? Color.FromHtml(hex) : fallback;
}
