using Godot;
using g3;
using LanternLane.Core.Simulation;
using LanternLane.Core.Snapshots;
using LanternLane.Core.World;

namespace LanternLane.Godot;

/// <summary>
/// Full 8-room Godot 4.8 host for Game I (Lantern Lane Villa Mystery).
/// Uses real Nano Banana painted floor textures &amp; character/ghost sprites, Godot PointLight2D lantern glow,
/// clipped Clipper2 flashlight/UV/mirror cones, hiding cutouts, latched dual-gamepad + keyboard input,
/// DE/EN toggle, and an interactive Clue Notebook showing all 3 clues per ghost.
/// </summary>
public partial class VillaHost : Node2D
{
    private const double FixedDt = 1.0 / 60.0;
    private GameSimulation sim = null!;
    private AudioSynth audio = null!;
    private Action? onBackToLauncher;

    private PointLight2D p0Light = null!;
    private PointLight2D p1Light = null!;
    private PointLight2D ghostLight = null!;

    private double accumulator;
    private bool showNavDebug;
    private bool showNotebook;
    private bool germanUi = true;
    private int lastEventIdCount;

    // Edge-triggered latched inputs (120 Hz safe!)
    private bool qP0Interact, qP0Flash, qP0Uv, qP1Interact, qP1Flash, qP1Salt, qP1Cycle, qP1Music, qP1Trap;
    private readonly Dictionary<Key, bool> prevKeys = new();

    private float worldScale = 44f;
    private Vector2 worldOrigin = new(40, 56);
    private WorldSnapshot? snap;

    public void Init(AudioSynth sharedAudio, Action backToLauncher)
    {
        audio = sharedAudio;
        onBackToLauncher = backToLauncher;
    }

    public override void _Ready()
    {
        TextureRepeat = TextureRepeatEnum.Enabled;
        sim = new GameSimulation(VillaLayout.CreateFullVilla(), seed: 2026, shuffleGhost: true);
        sim.SetLanguage(germanUi ? GameLanguage.De : GameLanguage.En);

        p0Light = MakeLight(new Color(1.0f, 0.86f, 0.54f), 0.44f, 1.85f);
        p1Light = MakeLight(new Color(0.68f, 0.88f, 1.0f), 0.34f, 1.35f);
        ghostLight = MakeLight(new Color(0.55f, 0.90f, 0.88f), 0.32f, 1.25f);
        AddChild(p0Light); AddChild(p1Light); AddChild(ghostLight);

        snap = sim.BuildSnapshot();
        QueueRedraw();
    }

    public void SetupCapturePose()
    {
        showNotebook = true;
        showNavDebug = false;
        sim.Reset();
        sim.SetGhostPoseForScenario(new Vector2d(10.5, 9.6), new Vector2d(-0.9, -0.3));
        sim.SetPlayerPoseForScenario(0, new Vector2d(5.2, 10.6), new Vector2d(0.95, -0.15), true);
        sim.SetPlayerPoseForScenario(1, new Vector2d(15.2, 5.2), new Vector2d(-0.6, 0.8), true);
        sim.SetDoorBarred("door_hs", true);
        for (int i = 0; i < 40; i++) sim.Step(FixedDt, PlayerInput.Empty, PlayerInput.Empty);
        snap = sim.BuildSnapshot();
        UpdateLights();
        QueueRedraw();
    }

    private PointLight2D MakeLight(Color color, float energy, float scale)
    {
        var l = new PointLight2D
        {
            Texture = ArtCache.GetRadialLight(),
            Color = color,
            Energy = energy,
            TextureScale = scale,
            BlendMode = Light2D.BlendModeEnum.Add
        };
        return l;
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
        if (Pressed(Key.Tab)) showNavDebug = !showNavDebug;
        if (Pressed(Key.N)) showNotebook = !showNotebook;
        if (Pressed(Key.L)) { germanUi = !germanUi; sim.SetLanguage(germanUi ? GameLanguage.De : GameLanguage.En); }
        if (Pressed(Key.R)) { sim.Reset(); lastEventIdCount = 0; }

        qP0Interact |= Pressed(Key.E);
        qP0Flash |= Pressed(Key.Q);
        qP0Uv |= Pressed(Key.F);
        qP1Interact |= Pressed(Key.Enter) || Pressed(Key.KpEnter);
        qP1Flash |= Pressed(Key.Slash);
        qP1Salt |= Pressed(Key.X);
        qP1Cycle |= Pressed(Key.G);
        qP1Music |= Pressed(Key.M);
        qP1Trap |= Pressed(Key.T);

        var p0Move = ReadMove(Key.A, Key.D, Key.W, Key.S, 0);
        var p1Move = ReadMove(Key.Left, Key.Right, Key.Up, Key.Down, 1);
        bool sneak = Input.IsKeyPressed(Key.C);
        bool run = Input.IsKeyPressed(Key.Shift);

        accumulator = Math.Min(0.1, accumulator + Math.Min(delta, 0.05));
        while (accumulator >= FixedDt)
        {
            var i0 = new PlayerInput(p0Move, Vector2d.Zero, qP0Interact, qP0Flash, qP0Uv, sneak, run);
            var i1 = new PlayerInput(p1Move, Vector2d.Zero, qP1Interact, qP1Flash, false, false, false, qP1Salt, qP1Cycle, qP1Music, qP1Trap);
            qP0Interact = qP0Flash = qP0Uv = qP1Interact = qP1Flash = qP1Salt = qP1Cycle = qP1Music = qP1Trap = false;
            sim.Step(FixedDt, i0, i1);
            accumulator -= FixedDt;
        }

        snap = sim.BuildSnapshot();
        if (snap.RecentEvents.Count > lastEventIdCount && snap.RecentEvents.Count > 0)
            audio?.PlayForEvent(snap.RecentEvents[^1].Kind);
        lastEventIdCount = snap.RecentEvents.Count;
        UpdateLights();
        QueueRedraw();
    }

    private void UpdateLights()
    {
        if (snap == null) return;
        var vp = GetViewportRect().Size;
        float hudTop = 48f, padBottom = 18f, rightReserve = showNotebook ? 268f : 16f;
        worldScale = (float)Math.Min((vp.X - 16f - rightReserve) / snap.Width, (vp.Y - hudTop - padBottom - 8f) / snap.Height);
        float wPx = (float)snap.Width * worldScale;
        float hPx = (float)snap.Height * worldScale;
        worldOrigin = new Vector2(16f + (vp.X - 16f - rightReserve - wPx) * 0.5f, hudTop + (vp.Y - hudTop - padBottom - hPx) * 0.5f);

        p0Light.Position = ToPx(snap.Players[0].Position);
        p0Light.Color = snap.Players[0].LampMode == LampMode.UvLamp ? new Color(0.66f, 0.36f, 1.0f) : new Color(1.0f, 0.85f, 0.52f);
        p0Light.Energy = snap.Players[0].FlashlightOn ? 0.9f : 0.25f;

        p1Light.Position = ToPx(snap.Players[1].Position);
        p1Light.Energy = snap.Players[1].FlashlightOn ? 0.65f : 0.22f;

        ghostLight.Position = ToPx(snap.Ghost.Position);
        ghostLight.Color = snap.Ghost.State == GhostState.Spotted ? new Color(1.0f, 0.35f, 0.45f) : new Color(0.45f, 0.92f, 0.88f);
    }

    private static Vector2d ReadMove(Key l, Key r, Key u, Key d, int padIdx)
    {
        double x = 0, y = 0;
        var pads = Input.GetConnectedJoypads();
        if (padIdx < pads.Count)
        {
            float ax = Input.GetJoyAxis(pads[padIdx], JoyAxis.LeftX);
            float ay = Input.GetJoyAxis(pads[padIdx], JoyAxis.LeftY);
            if (MathF.Abs(ax) > 0.22f) x += ax;
            if (MathF.Abs(ay) > 0.22f) y -= ay;
        }
        if (Input.IsKeyPressed(l)) x -= 1;
        if (Input.IsKeyPressed(r)) x += 1;
        if (Input.IsKeyPressed(u)) y += 1;
        if (Input.IsKeyPressed(d)) y -= 1;
        var v = new Vector2d(x, y);
        return v.LengthSquared > 1.0 ? v.Normalized : v;
    }

    private Vector2 ToPx(Vector2d w) => new(worldOrigin.X + (float)w.x * worldScale, worldOrigin.Y + (float)(snap!.Height - w.y) * worldScale);
    private Rect2 ToRect(RectBox b)
    {
        Vector2 tl = ToPx(new Vector2d(b.MinX, b.MaxY));
        Vector2 br = ToPx(new Vector2d(b.MaxX, b.MinY));
        return new Rect2(tl, br - tl);
    }

    public override void _Draw()
    {
        if (snap == null) return;
        var vp = GetViewportRect().Size;
        var font = ArtCache.GetFont();

        // Cozy midnight outer frame
        DrawRect(new Rect2(0, 0, vp.X, vp.Y), new Color(0.055f, 0.065f, 0.12f));

        // 1. Rooms with painted Nano Banana floor textures
        foreach (var room in snap.Rooms)
        {
            var rect = ToRect(room.Bounds);
            string texName = room.Theme switch
            {
                "kitchen" => "floor_kitchen.jpg",
                "library" => "floor_library.jpg",
                "conservatory" => "floor_conservatory.jpg",
                "basement" => "floor_stone.jpg",
                "hall" => "floor_stone.jpg",
                _ => "floor_wood.jpg"
            };
            var tex = ArtCache.Get(texName);
            if (tex != null)
                DrawTextureRect(tex, rect, true, new Color(0.76f, 0.78f, 0.88f));
            else
                DrawRect(rect, new Color(0.18f, 0.17f, 0.23f));
            DrawRect(rect, new Color(0.08f, 0.07f, 0.12f, 0.30f));
        }

        // Hallway ornate rug (Safe Zone)
        var rug = ArtCache.Get("rug_hallway.jpg");
        if (rug != null) DrawTextureRect(rug, ToRect(snap.SafeZone), false, new Color(0.95f, 0.92f, 0.88f, 0.88f));

        // Flour patches & footprints
        foreach (var fp in snap.FlourPatches)
        {
            var pts = fp.Vertices.Select(ToPx).ToArray();
            if (pts.Length >= 3) DrawColoredPolygon(pts, new Color(0.96f, 0.95f, 0.90f, 0.35f));
        }
        foreach (var ft in snap.Footprints)
        {
            var c = ToPx(ft.Position);
            DrawCircle(c, 4.5f, new Color(0.98f, 0.98f, 1.0f, 0.72f));
        }

        // Optional CDT NavMesh debug overlay (Tab)
        if (showNavDebug)
        {
            var col = new Color(0.32f, 0.85f, 0.78f, 0.26f);
            foreach (var t in snap.NavTriangles)
            {
                var a = ToPx(t.A); var b = ToPx(t.B); var c = ToPx(t.C);
                DrawLine(a, b, col, 1f); DrawLine(b, c, col, 1f); DrawLine(c, a, col, 1f);
            }
        }

        // Ghost visibility cutouts (soft crimson/teal mist)
        var visCol = snap.Ghost.State == GhostState.Spotted
            ? new Color(1.0f, 0.28f, 0.38f, 0.16f)
            : new Color(0.45f, 0.88f, 0.86f, 0.10f);
        foreach (var gp in snap.Ghost.VisibilityPolygons)
        {
            var pts = gp.Outer.Vertices.Select(ToPx).ToArray();
            if (pts.Length >= 3) DrawColoredPolygon(pts, visCol);
        }

        // Clipped player flashlight & UV cones + mirror reflections!
        foreach (var p in snap.Players)
        {
            var coneCol = p.LampMode == LampMode.UvLamp
                ? new Color(0.68f, 0.42f, 1.0f, 0.24f)
                : new Color(1.0f, 0.88f, 0.48f, 0.22f);
            foreach (var gp in p.LightCone)
            {
                var pts = gp.Outer.Vertices.Select(ToPx).ToArray();
                if (pts.Length >= 3) DrawColoredPolygon(pts, coneCol);
            }
            foreach (var gp in p.ReflectedCones)
            {
                var pts = gp.Outer.Vertices.Select(ToPx).ToArray();
                if (pts.Length >= 3) DrawColoredPolygon(pts, new Color(1.0f, 0.94f, 0.65f, 0.19f));
            }
        }

        // Hiding spots
        foreach (var hs in snap.HidingSpots)
        {
            var r = ToRect(hs.Bounds);
            DrawRect(r, new Color(0.24f, 0.19f, 0.30f, 0.82f));
            DrawRect(r, new Color(0.75f, 0.65f, 0.95f, 0.55f), false, 1.5f);
        }

        // Furniture (real Nano Banana sprites + soft contact shadows!)
        foreach (var f in snap.Furniture)
        {
            var r = ToRect(f.Bounds);
            DrawRect(new Rect2(r.Position + new Vector2(4, 5), r.Size), new Color(0.02f, 0.02f, 0.05f, 0.36f));
            string key = $"{f.Kind} {f.Id}".ToLowerInvariant();
            string? file = key switch
            {
                var k when k.Contains("stove") => "furn_kitchen_stove.png",
                var k when k.Contains("island") || k.Contains("counter") => "furn_kitchen_island.png",
                var k when k.Contains("boiler") => "furn_boiler.png",
                var k when k.Contains("sofa") => "furn_sofa.png",
                var k when k.Contains("armchair") || k.Contains("chair") => "furn_armchair.png",
                var k when k.Contains("bed") => "furn_bed.png",
                var k when k.Contains("wardrobe") => "furn_wardrobe.png",
                var k when k.Contains("shelf") || k.Contains("book") || k.Contains("pantry") || k.Contains("cabinet") => "furn_bookshelf.png",
                var k when k.Contains("desk") => "furn_desk.png",
                var k when k.Contains("workbench") => "furn_workbench.png",
                var k when k.Contains("bench") => "furn_bench.png",
                var k when k.Contains("table") => "furn_table.png",
                var k when k.Contains("barrel") => "furn_barrels.png",
                var k when k.Contains("crate") => "furn_crate.png",
                var k when k.Contains("trunk") || k.Contains("chest") => "furn_trunk.png",
                var k when k.Contains("globe") => "furn_globe.png",
                var k when k.Contains("fern") || k.Contains("plant") || k.Contains("pillar") => "furn_fern.png",
                _ => null
            };
            var tex = file != null ? ArtCache.Get(file) : null;
            if (tex != null) DrawTextureRect(tex, r, false);
            else DrawRect(r, new Color(0.32f, 0.23f, 0.18f, 0.95f));
        }

        // Pushable crates + contact shadow
        foreach (var c in snap.Crates)
        {
            var r = ToRect(c.Bounds);
            DrawRect(new Rect2(r.Position + new Vector2(3, 4), r.Size), new Color(0.02f, 0.02f, 0.05f, 0.36f));
            var tex = ArtCache.Get("furn_crate.png");
            if (tex != null) DrawTextureRect(tex, r, false);
            else DrawRect(r, new Color(0.56f, 0.39f, 0.20f));
        }

        // Walls
        foreach (var w in snap.Walls)
        {
            var r = ToRect(w.Bounds);
            DrawRect(r, w.IsExterior ? new Color(0.11f, 0.10f, 0.16f) : new Color(0.19f, 0.17f, 0.25f));
            DrawRect(r, new Color(0.38f, 0.35f, 0.48f, 0.65f), false, 1.2f);
        }

        // Doors (show barred / UV lock / frozen clearly)
        foreach (var d in snap.Doors)
        {
            var r = ToRect(d.Bounds);
            bool barred = snap.BarredDoorIds.Contains(d.Id);
            bool frozen = snap.FrozenDoorIds?.Contains(d.Id) == true;
            var col = frozen ? new Color(0.45f, 0.85f, 1.0f, 0.88f)
                : barred ? new Color(0.76f, 0.26f, 0.22f, 0.92f)
                : d.RequiresUvUnlock ? new Color(0.58f, 0.34f, 0.92f, 0.72f)
                : new Color(0.52f, 0.36f, 0.22f, 0.55f);
            DrawRect(r, col);
        }

        // Mirrors (dark back + cyan reflective edge)
        foreach (var m in snap.Mirrors)
        {
            var a = ToPx(m.A); var b = ToPx(m.B);
            DrawLine(a, b, new Color(0.42f, 0.92f, 1.0f), 4.0f);
            var n = new Vector2((float)m.Normal.x, -(float)m.Normal.y);
            DrawLine((a + b) * 0.5f, (a + b) * 0.5f + n * 10f, new Color(0.85f, 0.98f, 1f), 2.0f);
        }

        // Trap
        if (snap.Trap.State != TrapState.Carried)
        {
            var tp = ToPx(snap.Trap.Position);
            DrawArc(tp, (float)snap.Trap.TriggerRadius * worldScale, 0, MathF.Tau, 28, new Color(1.0f, 0.82f, 0.28f, 0.65f), 2.0f);
            string trapFile = snap.Trap.Kind switch
            {
                TrapKind.PrismLight => "trap_prism.png",
                TrapKind.ChimeJar => "trap_chimejar.png",
                _ => "trap_bellnet.png"
            };
            var tTex = ArtCache.Get(trapFile);
            if (tTex != null) DrawTextureRect(tTex, new Rect2(tp - new Vector2(18, 18), new Vector2(36, 36)), false);
            else DrawCircle(tp, 12f, new Color(1f, 0.82f, 0.24f));
        }

        // Players (Nano Banana sprites + battery arc!)
        foreach (var p in snap.Players)
        {
            var pp = ToPx(p.Position);
            var sprite = ArtCache.Get(p.Role == PlayerRole.Lighter ? "char_lighter.png" : "char_tinkerer.png");
            if (sprite != null)
                DrawTextureRect(sprite, new Rect2(pp - new Vector2(19, 24), new Vector2(38, 46)), false);
            else
                DrawCircle(pp, 13f, p.Role == PlayerRole.Lighter ? new Color(1f, 0.82f, 0.30f) : new Color(0.45f, 0.82f, 1f));
            DrawArc(pp, 20f, -MathF.PI * 0.5f, -MathF.PI * 0.5f + MathF.Tau * (float)p.Battery, 24,
                p.Battery < 0.25 ? new Color(1f, 0.35f, 0.45f) : new Color(0.42f, 0.96f, 0.78f), 2.5f);
        }

        // Ghost (Nano Banana sprite + soft floor shadow!)
        var gpPx = ToPx(snap.Ghost.Position);
        DrawCircle(gpPx + new Vector2(0, 22), 16f, new Color(0.02f, 0.02f, 0.06f, 0.35f));
        var gTex = ArtCache.Get($"ghost_{snap.Ghost.Id}.png") ?? ArtCache.Get("ghost_dustwick.png");
        if (gTex != null)
            DrawTextureRect(gTex, new Rect2(gpPx - new Vector2(22, 26), new Vector2(44, 50)), false, new Color(1, 1, 1, 0.94f));
        else
            DrawCircle(gpPx, 17f, new Color(0.55f, 0.95f, 0.90f, 0.85f));

        // Crisp room-name corner chips drawn on top so zero headers clip behind sprites/walls!
        foreach (var room in snap.Rooms)
        {
            var rect = ToRect(room.Bounds);
            string label = room.DisplayName.ToUpperInvariant();
            float cw = Math.Min(rect.Size.X - 10f, label.Length * 7.2f + 12f);
            var chip = new Rect2(rect.Position + new Vector2(6, 6), new Vector2(cw, 17f));
            DrawRect(chip, new Color(0.04f, 0.05f, 0.11f, 0.72f));
            DrawString(font, chip.Position + new Vector2(6, 12.5f), label, fontSize: 10, modulate: new Color(1f, 0.94f, 0.78f, 0.92f));
        }

        // Top HUD bar
        DrawRect(new Rect2(0, 0, vp.X, 46), new Color(0.065f, 0.085f, 0.16f, 0.96f));
        DrawLine(new Vector2(0, 46), new Vector2(vp.X, 46), new Color(0.24f, 0.30f, 0.48f), 1.5f);
        string title = germanUi ? "I · Villa Mystery (8 Räume)" : "I · Villa Mystery (8 Rooms)";
        DrawString(font, new Vector2(16, 28), title, fontSize: 15, modulate: new Color(1f, 0.94f, 0.75f));

        int maxEmf = Math.Max(snap.Players[0].EmfLevel, snap.Players[1].EmfLevel);
        double minTemp = Math.Min(snap.Players[0].TemperatureC, snap.Players[1].TemperatureC);
        string hud = $"EMF {maxEmf}/5  ·  {minTemp:F1}°C  ·  Salz {snap.SaltCharges}  ·  Falle: {snap.Trap.Name}  ·  Beweise {snap.Notebook.DiscoveredClues.Count}/3  ·  Schreck {(int)(snap.ScareMeter * 100)}%";
        DrawString(font, new Vector2(275, 28), hud, fontSize: 13, modulate: new Color(0.84f, 0.92f, 0.98f));
        DrawString(font, new Vector2(vp.X - 315, 28), "[N] Notizbuch  [Tab] Nav  [R] Reset  [Esc] Hub", fontSize: 12, modulate: new Color(0.62f, 0.72f, 0.88f));

        // Notebook overlay showing all 6 ghosts WITH their 3 clues!
        if (showNotebook)
        {
            var panel = new Rect2(vp.X - 264, 56, 252, 462);
            DrawRect(panel, new Color(0.08f, 0.095f, 0.17f, 0.90f));
            DrawRect(panel, new Color(0.96f, 0.78f, 0.30f, 0.80f), false, 2f);
            DrawString(font, panel.Position + new Vector2(12, 24), germanUi ? "GEISTER-NOTIZBUCH" : "GHOST NOTEBOOK", fontSize: 13, modulate: new Color(1f, 0.88f, 0.45f));
            float y = panel.Position.Y + 42;
            foreach (var g in GhostCatalog.All)
            {
                bool cand = snap.Notebook.CandidateGhostIds.Contains(g.Id);
                var card = new Rect2(panel.Position.X + 8, y, panel.Size.X - 16, 62);
                DrawRect(card, cand ? new Color(0.14f, 0.22f, 0.34f, 0.95f) : new Color(0.10f, 0.11f, 0.16f, 0.55f));
                DrawRect(card, cand ? new Color(0.36f, 0.92f, 0.82f, 0.75f) : new Color(0.28f, 0.30f, 0.38f, 0.4f), false, 1f);
                DrawString(font, card.Position + new Vector2(10, 20), $"{g.Name} ({g.MatchingTrap})", fontSize: 12,
                    modulate: cand ? new Color(1f, 0.95f, 0.78f) : new Color(0.55f, 0.58f, 0.65f));
                string clueLine = string.Join(" · ", g.Clues.Select(c => ShortClue(c, snap.Notebook.DiscoveredClues.Contains(c))));
                DrawString(font, card.Position + new Vector2(10, 42), clueLine, fontSize: 10, modulate: new Color(0.75f, 0.88f, 0.96f));
                y += 68;
            }
        }
    }

    private static string ShortClue(ClueType c, bool found)
    {
        string s = c switch
        {
            ClueType.UvRunes => "UV",
            ClueType.FreezingBreath => "Frost",
            ClueType.EmfSpike => "EMF5",
            ClueType.FlourTrail => "Flour",
            ClueType.AcousticEcho => "Echo",
            _ => c.ToString()
        };
        return found ? $"✓{s}" : s;
    }
}
