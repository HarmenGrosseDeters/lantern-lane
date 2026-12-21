using Godot;
using g3;
using LanternLane.Platformer.Core.Simulation;

namespace LanternLane.Godot;

/// <summary>
/// Godot 4.8 host for Game II (Action Platformer — 7 scrolling biome-matched bosses).
/// Uses GameCamera2d (smooth look-ahead + trauma shake), real Godot PointLight2D illumination,
/// biome-matched foreground architecture &amp; painted backdrops, Nano Banana sprites, slopes,
/// telegraphed boss attack warning rings, grapple bells, glass shattering, and ectoplasm carving.
/// </summary>
public partial class PlatformerHost : Node2D
{
    private const double FixedDt = 1.0 / 60.0;
    private const float Ppu = 45.7f; // 28m -> 1280px!
    private const float ViewH = 720f;

    private PlatformerSimulation sim = null!;
    private GameCamera2d cam = null!;
    private AudioSynth audio = null!;
    private PointLight2D heroLight = null!;
    private PointLight2D bossLight = null!;
    private Action? onBackToLauncher;

    private int bossIndex;
    private double accumulator;
    private readonly Dictionary<Key, bool> prevKeys = new();
    private bool qJump, qDash, qPulse, qGrapple, qTrap, qMusic, qSeal;

    public void Init(AudioSynth sharedAudio, Action backToLauncher)
    {
        audio = sharedAudio;
        onBackToLauncher = backToLauncher;
    }

    public override void _Ready()
    {
        TextureRepeat = TextureRepeatEnum.Enabled;
        sim = new PlatformerSimulation(seed: 14, worldScale: 1.0);
        sim.LoadBoss(BossCatalog.All[bossIndex].Id, enableCoop: true, scrollingApproach: true);

        cam = new GameCamera2d { TargetPos = new Vector2(640, 360) };
        AddChild(cam);
        cam.MakeCurrent();

        heroLight = new PointLight2D
        {
            Texture = ArtCache.GetRadialLight(),
            Color = new Color(1.0f, 0.88f, 0.54f),
            Energy = 0.42f,
            TextureScale = 2.0f,
            BlendMode = Light2D.BlendModeEnum.Add
        };
        bossLight = new PointLight2D
        {
            Texture = ArtCache.GetRadialLight(),
            Color = new Color(0.75f, 0.55f, 1.0f),
            Energy = 0.34f,
            TextureScale = 2.2f,
            BlendMode = Light2D.BlendModeEnum.Add
        };
        AddChild(heroLight); AddChild(bossLight);
        UpdateCamera(snapNow: true);
    }

    public void SetupCapturePose()
    {
        bossIndex = 3; // Hushmire in Glass Conservatory (rich biome-matched architecture!)
        sim.LoadBoss(BossCatalog.All[bossIndex].Id, enableCoop: true, scrollingApproach: true);
        sim.Hero.X = 12.5;
        sim.Hero.Y = 3.2;
        for (int i = 0; i < 65; i++)
            sim.Step(new PlatformerInput(0.75, false, i == 15, i == 30, i % 18 == 0));
        sim.Boss.ChargeTelegraph = true;
        UpdateCamera(snapNow: true);
        QueueRedraw();
    }

    private bool Pressed(Key k)
    {
        bool now = Input.IsKeyPressed(k);
        prevKeys.TryGetValue(k, out bool prev);
        prevKeys[k] = now;
        return now && !prev;
    }

    public override void _Process(double delta)
    {
        if (Pressed(Key.Escape)) { onBackToLauncher?.Invoke(); return; }
        if (Pressed(Key.R)) sim.LoadBoss(BossCatalog.All[bossIndex].Id, true, true);
        if (Pressed(Key.Bracketleft)) { bossIndex = (bossIndex + BossCatalog.All.Count - 1) % BossCatalog.All.Count; sim.LoadBoss(BossCatalog.All[bossIndex].Id, true, true); }
        if (Pressed(Key.Bracketright)) { bossIndex = (bossIndex + 1) % BossCatalog.All.Count; sim.LoadBoss(BossCatalog.All[bossIndex].Id, true, true); }

        for (int i = 0; i < 7; i++)
        {
            if (Pressed((Key)((int)Key.Key1 + i)))
            {
                bossIndex = i;
                sim.LoadBoss(BossCatalog.All[bossIndex].Id, true, true);
            }
        }

        qJump |= Pressed(Key.Space) || Pressed(Key.W) || Pressed(Key.Up);
        qDash |= Pressed(Key.Shift);
        qPulse |= Pressed(Key.F);
        qGrapple |= Pressed(Key.G);
        qTrap |= Pressed(Key.T);
        qMusic |= Pressed(Key.M);
        qSeal |= Pressed(Key.E);

        double mv = (Input.IsKeyPressed(Key.D) || Input.IsKeyPressed(Key.Right) ? 1.0 : 0.0)
                  - (Input.IsKeyPressed(Key.A) || Input.IsKeyPressed(Key.Left) ? 1.0 : 0.0);
        bool jumpHeld = Input.IsKeyPressed(Key.Space) || Input.IsKeyPressed(Key.W) || Input.IsKeyPressed(Key.Up);
        bool parryHeld = Input.IsKeyPressed(Key.Q);

        accumulator = Math.Min(0.1, accumulator + Math.Min(delta, 0.05));
        while (accumulator >= FixedDt)
        {
            sim.Step(new PlatformerInput(mv, jumpHeld, qJump, qDash, qPulse, parryHeld, qGrapple, qTrap, qMusic, qSeal));
            qJump = qDash = qPulse = qGrapple = qTrap = qMusic = qSeal = false;
            accumulator -= FixedDt;
        }

        while (sim.SfxQueue.Count > 0) audio?.PlayForEvent(sim.SfxQueue.Dequeue());
        if (sim.ScreenShake > 0.02) cam.AddTrauma((float)Math.Min(0.45, sim.ScreenShake * 0.6));

        UpdateCamera(snapNow: false);
        QueueRedraw();
    }

    private void UpdateCamera(bool snapNow)
    {
        float levelPxW = (float)(sim.LevelWidth / sim.WorldScale) * Ppu;
        float lookAhead = (float)sim.Hero.Facing * 110f;
        float tx = Math.Clamp((float)(sim.Hero.X / sim.WorldScale) * Ppu + lookAhead, 640f, Math.Max(640f, levelPxW - 640f));
        cam.TargetPos = new Vector2(tx, 360f);
        cam.TargetZoom = sim.BossEngaged ? new Vector2(1.02f, 1.02f) : Vector2.One;
        if (snapNow) cam.SnapToTarget();

        heroLight.Position = ToPx(sim.Hero.X, sim.Hero.Y);
        bossLight.Position = ToPx(sim.Boss.X, sim.Boss.Y);
        bossLight.Color = Color.FromHtml(sim.CurrentBossSpec.AccentHex);
    }

    private Vector2 ToPx(double wx, double wy) =>
        new((float)(wx / sim.WorldScale) * Ppu, ViewH - 42f - (float)(wy / sim.WorldScale) * Ppu);

    private Rect2 ToRect(Rect2d b)
    {
        var tl = ToPx(b.MinX, b.MaxY);
        var br = ToPx(b.MaxX, b.MinY);
        return new Rect2(tl, br - tl);
    }

    public override void _Draw()
    {
        var spec = sim.CurrentBossSpec;
        var accent = Color.FromHtml(spec.AccentHex);
        var font = ArtCache.GetFont();
        float camLeft = cam.GlobalPosition.X - 640f;
        float levelPxW = (float)(sim.LevelWidth / sim.WorldScale) * Ppu;

        // 1. Parallax painted backdrop matching the biome!
        var bg = ArtCache.Get(spec.BackdropImg);
        if (bg != null)
        {
            float pxShift = -camLeft * 0.22f;
            float tileW = 1480f;
            for (float x = pxShift - tileW; x < levelPxW + tileW; x += tileW)
                DrawTextureRect(bg, new Rect2(x, 0, tileW, ViewH), false, new Color(0.76f, 0.78f, 0.90f));
        }
        else
        {
            DrawRect(new Rect2(0, 0, levelPxW, ViewH), Color.FromHtml(spec.SkyTopHex));
        }
        // Subtle atmospheric horizon tint blending foreground into backdrop
        DrawRect(new Rect2(0, 0, levelPxW, ViewH), new Color(0.04f, 0.055f, 0.12f, 0.34f));

        // 2. Biome-matched foreground architectural pillars & arches!
        Color trimCol = accent.Darkened(0.45f);
        for (float px = 140f; px < levelPxW; px += 380f)
        {
            DrawRect(new Rect2(px, 90, 26, ViewH - 120), new Color(trimCol.R, trimCol.G, trimCol.B, 0.16f));
            DrawRect(new Rect2(px - 6, 86, 38, 10), new Color(trimCol.R, trimCol.G, trimCol.B, 0.24f));
        }

        // 3. Grounded carved stone support pillars + ornate mossy stone ledges!
        var floorTex = ArtCache.Get(spec.FloorTex);
        var ledgeTex = ArtCache.Get("fg_stone_ledge.png");
        var pillarTex = ArtCache.Get("fg_stone_pillar.png");
        float groundY = ToPx(0, 1.5).Y;
        foreach (var p in sim.Platforms)
        {
            var r = ToRect(p.Bounds);
            bool isMainFloor = p.Bounds.Height >= 1.2 && p.Bounds.Width > 16.0;
            if (!isMainFloor && r.Position.Y < groundY - 24f && pillarTex != null)
            {
                float h = groundY - (r.Position.Y + r.Size.Y) + 8f;
                if (h > 20f)
                {
                    DrawTextureRect(pillarTex, new Rect2(r.Position.X + 12f, r.Position.Y + r.Size.Y - 4f, 28f, h), false, new Color(0.64f, 0.72f, 0.82f, 0.88f));
                    DrawTextureRect(pillarTex, new Rect2(r.End.X - 40f, r.Position.Y + r.Size.Y - 4f, 28f, h), false, new Color(0.64f, 0.72f, 0.82f, 0.88f));
                }
            }
            if (!isMainFloor && ledgeTex != null && r.Size.X > r.Size.Y * 1.4f)
            {
                DrawTextureRect(ledgeTex, new Rect2(r.Position - new Vector2(10, 10), new Vector2(r.Size.X + 20, Math.Max(r.Size.Y + 42f, 58f))), false, Colors.White);
            }
            else if (floorTex != null)
            {
                DrawTextureRect(floorTex, r, true, new Color(0.76f, 0.80f, 0.90f));
                DrawRect(new Rect2(r.Position, new Vector2(r.Size.X, 4f)), new Color(accent.R, accent.G, accent.B, 0.55f));
                DrawRect(r, new Color(0.05f, 0.06f, 0.12f, 0.85f), false, 1.5f);
            }
            else DrawRect(r, new Color(0.20f, 0.22f, 0.30f));
        }

        // 4. Sloped ramps
        foreach (var ramp in sim.SlopeRamps)
        {
            var a = ToPx(ramp.A.x, ramp.A.y);
            var b = ToPx(ramp.B.x, ramp.B.y);
            DrawLine(a, b, accent.Darkened(0.25f), 14f);
            DrawLine(a, b, accent.Lightened(0.35f), 3f);
        }

        // 5. Moving books (Library / Collector)
        foreach (var mb in sim.MovingBooks)
        {
            var r = ToRect(mb.Bounds);
            DrawRect(r, mb.ColorName == "Ruby" ? new Color(0.75f, 0.22f, 0.32f) : new Color(0.22f, 0.58f, 0.44f));
            DrawRect(r, new Color(1f, 0.9f, 0.55f, 0.7f), false, 1.5f);
        }

        // 6. Grapple hooks / hanging bells
        foreach (var gh in sim.GrappleHooks)
        {
            var hp = ToPx(gh.X, gh.Y);
            DrawLine(new Vector2(hp.X, 0), hp, new Color(0.72f, 0.58f, 0.30f, 0.85f), 2.5f);
            DrawCircle(hp, 11f, new Color(0.98f, 0.82f, 0.30f));
            DrawCircle(hp, 5f, Colors.White);
        }

        // 7. Destructible Ectoplasm barrier (Clipper2 carved polygons!)
        if (sim.Barrier != null)
        {
            foreach (var gp in sim.Barrier.Barrier)
            {
                var pts = gp.Outer.Vertices.Select(v => ToPx(v.x, v.y)).ToArray();
                if (pts.Length >= 3)
                {
                    DrawColoredPolygon(pts, new Color(0.18f, 0.78f, 0.72f, 0.76f));
                    DrawPolyline(pts.Append(pts[0]).ToArray(), new Color(0.72f, 1.0f, 0.94f), 2.5f);
                }
            }
        }

        // 8. Gothic arched stained-glass window frame (no bare floating glass square!)
        if (spec.HasGlassPane)
        {
            var r = ToRect(sim.StainedGlassPane);
            var winTex = ArtCache.Get("prop_gothic_window.png");
            if (winTex != null)
                DrawTextureRect(winTex, new Rect2(r.Position - new Vector2(18, 56), r.Size + new Vector2(36, 62)), false,
                    sim.WindowShattered ? new Color(0.32f, 0.38f, 0.48f, 0.50f) : Colors.White);
            else if (!sim.WindowShattered)
                DrawRect(r, new Color(0.50f, 0.78f, 0.98f, 0.65f));
        }
        foreach (var sh in sim.Shards)
        {
            var pts = sh.LocalVerts.Select(v =>
            {
                double cs = Math.Cos(sh.Angle), sn = Math.Sin(sh.Angle);
                return ToPx(sh.Position.x + v.x * cs - v.y * sn, sh.Position.y + v.x * sn + v.y * cs);
            }).ToArray();
            if (pts.Length >= 3)
            {
                DrawColoredPolygon(pts, new Color(0.62f, 0.88f, 1.0f, 0.78f));
                DrawPolyline(pts.Append(pts[0]).ToArray(), new Color(1.0f, 0.96f, 0.72f), 2f);
            }
        }

        // 9. Clue lanterns
        foreach (var cl in sim.ClueLanterns)
        {
            if (cl.Collected) continue;
            var cp = ToPx(cl.X, cl.Y);
            DrawCircle(cp, 14f, new Color(1f, 0.86f, 0.34f, 0.25f));
            DrawCircle(cp, 7f, new Color(1f, 0.94f, 0.60f));
        }

        // 10. Boss + Telegraphed Attack Warning Ring!
        var bp = ToPx(sim.Boss.X, sim.Boss.Y);
        float br = (float)(sim.Boss.Radius / sim.WorldScale) * Ppu;
        if (sim.Boss.ChargeTelegraph)
        {
            DrawArc(bp, br + 22f + MathF.Sin((float)sim.Time * 16f) * 8f, 0, MathF.Tau, 32, new Color(1.0f, 0.28f, 0.42f, 0.90f), 4f);
            DrawLine(bp, bp + new Vector2(sim.Boss.ChargeDir * 240f, 0), new Color(1.0f, 0.35f, 0.45f, 0.45f), 6f);
        }
        if (sim.Boss.ShieldActive && sim.ShieldHull.Count >= 3)
        {
            var shPts = sim.ShieldHull.Select(v => ToPx(v.x, v.y)).ToArray();
            DrawColoredPolygon(shPts, new Color(accent.R, accent.G, accent.B, 0.18f));
            DrawPolyline(shPts.Append(shPts[0]).ToArray(), accent, 2.5f);
        }
        var bTex = ArtCache.Get($"ghost_{spec.Id}.png") ?? ArtCache.Get("ghost_dustwick.png");
        if (bTex != null)
        {
            var mod = sim.Boss.HitFlashTimer > 0 ? new Color(1.6f, 1.4f, 1.1f) : Colors.White;
            DrawTextureRect(bTex, new Rect2(bp - new Vector2(br * 1.15f, br * 1.25f), new Vector2(br * 2.3f, br * 2.45f)), false, mod);
        }
        else DrawCircle(bp, br, accent);

        // 11. Hero sprites (Lighter + Tinkerer!)
        DrawHero(sim.Hero, "hero_lighter_idle.png", new Color(1f, 0.85f, 0.35f));
        if (sim.CoopEnabled)
            DrawHero(sim.Tinkerer, "hero_tinkerer_idle.png", new Color(0.45f, 0.85f, 1f));

        // 12. Projectiles
        foreach (var pr in sim.Projectiles)
        {
            if (!pr.Active) continue;
            var pp = ToPx(pr.X, pr.Y);
            DrawCircle(pp, 7.5f, pr.FromPlayer ? new Color(1f, 0.90f, 0.32f) : new Color(1f, 0.32f, 0.46f));
            DrawCircle(pp, 3.5f, Colors.White);
        }

        // 13. Camera-anchored HUD bar
        float hx = camLeft;
        DrawRect(new Rect2(hx, 0, 1280, 44), new Color(0.055f, 0.075f, 0.145f, 0.92f));
        DrawString(font, new Vector2(hx + 16, 27), $"II · {spec.NameEn} — {spec.ArenaEn}", fontSize: 15, modulate: accent.Lightened(0.3f));
        DrawRect(new Rect2(hx + 340, 15, 160, 14), new Color(0.08f, 0.10f, 0.18f));
        float hpPct = Math.Clamp(sim.Boss.Hp / (float)Math.Max(1, sim.Boss.MaxHp), 0f, 1f);
        DrawRect(new Rect2(hx + 340, 15, 160 * hpPct, 14), accent);
        DrawString(font, new Vector2(hx + 515, 27), $"{sim.Boss.Hp}/{sim.Boss.MaxHp} HP  ·  Hearts {sim.Hero.Hearts}/{sim.Hero.MaxHearts}  ·  [1–7] Boss  [R] Reset  [Esc] Hub",
            fontSize: 12, modulate: new Color(0.88f, 0.92f, 0.98f));
    }

    private void DrawHero(HeroState h, string imgName, Color fallback)
    {
        var pp = ToPx(h.X, h.Y);
        var tex = ArtCache.Get(imgName);
        if (tex != null)
        {
            var r = new Rect2(pp - new Vector2(28, 42), new Vector2(56, 76));
            DrawTextureRect(tex, h.Facing < 0 ? new Rect2(r.Position + new Vector2(r.Size.X, 0), new Vector2(-r.Size.X, r.Size.Y)) : r, false);
        }
        else DrawCircle(pp, 18f, fallback);
    }
}
