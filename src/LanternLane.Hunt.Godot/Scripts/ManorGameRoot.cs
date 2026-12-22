using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Godot;
using LanternLane.Hunt.Core;

namespace LanternLane.Hunt.Godot;

/// <summary>
/// Main Godot 4.8 .NET host for the Full Illustrated Haunted Villa (9 rooms, 5 nights, Blocks A-G).
/// Features:
/// - Block A: All 9 rooms, Belfry 2P/Partner lever puzzle + reward, kitchen trapdoor, 3-floor dumbwaiter,
///   2 secret passages, and 9-room hand-drawn Tab blueprint map (never showing the ghost).
/// - Block B: 5 nights with distinct ghosts & habits, persistent save/load (manor_save.json), night replay,
///   and full 5-page Geister-Album [B].
/// - Block C/D: Hit-stop, screen shake, Rope of Light, living rooms, true ghost traces, harmless critters,
///   automatic 2P split-screen when children are in different rooms.
/// - Block E: 32-voice CC0 spatial audio, per-room ambience with ducking, soft procedural music ONLY in
///   menu/exterior, during Tug-of-War catch, and at ending/album, plus 3 separate volume sliders.
/// - Block F: Snowy villa exterior + gruss.txt letter, Foyer Christmas tree, Belfry gift box + geschenk.txt,
///   Night 5 all-ghost Foyer celebration, 9 golden stars unlocking funny hats, custom icon & fullscreen start.
/// - Block G: Mild loss ("Fast geschafft!"), Esc pause menu with large buttons, visual keys, night picker,
///   quit confirmation, high-contrast German text, [H] help, and instant 2P join/leave.
/// </summary>
public sealed partial class ManorGameRoot : Node2D
{
    private const float BaseW = 1920f;
    private const float BaseH = 1080f;
    private const float TopBarH = 68f;

    private ManorSimulation sim = null!;
    private ManorSaveData saveData = new();
    private VillaExteriorState exterior = null!;
    private readonly VillaExteriorRenderer exteriorRenderer = new();
    private readonly ManorArtLibrary art = new();
    private readonly ManorRoomRenderer roomRenderer = new();
    private VillaV2ControlsConfig controls = null!;
    private VillaV2InputLayer inputLayer = null!;
    private VillaAudio audio = null!;

    // Clipped split-screen canvas panes (zero extra SubViewport cost, 60+ fps on integrated GPUs)
    private CanvasLayer viewLayer = null!;
    private PaneCanvas fullPane = null!;
    private PaneCanvas splitLeftPane = null!;
    private PaneCanvas splitRightPane = null!;
    private HudOverlayCanvas hudCanvas = null!;
    private CanvasLayer pauseLayer = null!;
    private VBoxContainer pauseMainBox = null!;
    private VBoxContainer quitConfirmBox = null!;
    private Button leaveP2Btn = null!;
    private readonly Button[] nightButtons = new Button[5];

    private int currentNightNumber = 1;
    private bool inExterior = true;
    private bool showGreetingLetter = true;
    private string greetingText = "";
    private string giftText = "";
    private bool showMap;
    private bool showAlbum;
    private bool showHelpCard = true;
    private bool victoryOverlayDismissed;
    private bool paused;
    private bool showDebug;
    private int currentSeed = 4012;
    private double accumulator;
    private double interpAlpha = 1.0;
    private Vector2 mouseWorld = new(14f, 2f);
    private VillaRoundOutcome lastObservedOutcome = VillaRoundOutcome.InProgress;
    private int lastObservedStarCount;
    private bool lastObservedGiftOpened;

    // Performance, capture & offline 2-minute recording modes
    private double frameMsAvg = 16.67;
    private double frameMsWorst;
    private long lastFrameTicks;
    private double fpsDisplay = 60.0;
    private bool smokeTest;
    private string? smokeOutputPath;
    private string? captureDir;
    private int capturePhase;
    private readonly List<string> captureLog = new();
    private string? recordDir;
    private int recordFrame;
    private int recordTotalFrames = 2400; // 120 s @ 20 fps (encoded smooth 20/30 fps H.264 + 44.1 kHz stereo WAV!)
    private FileStream? recordWavStream;
    private BinaryWriter? recordWavWriter;
    private long recordAudioSamplesWritten;
    private readonly float[] recordMixBuf = new float[2048 * 2];
    private readonly byte[] recordPcmBuf = new byte[2048 * 4];
    private bool exitPending;

    public override void _Ready()
    {
        controls = VillaV2ControlsConfig.Load();
        inputLayer = new VillaV2InputLayer(controls);
        audio = new VillaAudio();
        AddChild(audio);

        ParseArgs();
        art.LoadAll();
        exteriorRenderer.LoadAssets();
        greetingText = LoadTextFile("gruss.txt",
            "Willkommen in der Spukvilla im Wald!\n\nSchnappt euch Laterne, Thermometer und Hörrohr,\nstellt schlaue Fallen mit [T] — und fangt alle 5 Geister!\n\nFrohe Weihnachten!");
        giftText = LoadTextFile("geschenk.txt",
            "Überraschung im Glockenturm!\n\nIhr habt das Geheimnis des Glockenturms gelüftet\nund die zweite Geisterfalle gefunden!\n\nFrohe Weihnachten und viel Spaß beim Weiterjagen!");

        if (!smokeTest && captureDir == null && recordDir == null)
            saveData = ManorSaveData.LoadFromFile(GetSavePath());
        else
            saveData = new ManorSaveData();

        ApplySavedAudioVolumes();
        if (currentNightNumber <= 0)
            currentNightNumber = Math.Clamp(saveData.HighestUnlockedNight, 1, 5);

        sim = new ManorSimulation(seed: currentSeed, nightNumber: currentNightNumber);
        sim.ApplySaveData(saveData);
        SyncObservedSaveState();

        exterior = new VillaExteriorState(seed: currentSeed);
        audio.ResetAudio(currentSeed);
        UpdateMusicTrack();

        BuildViewportPanes();
        BuildPauseMenu();

        lastFrameTicks = Stopwatch.GetTimestamp();
        DisplayServer.WindowSetTitle("Lantern Lane — Die Spukvilla");

        // Fullscreen at start for normal desktop play (skip in headless/capture/smoke/record runs)
        if (!smokeTest && captureDir == null && recordDir == null && DisplayServer.GetName() != "headless")
            DisplayServer.WindowSetMode(DisplayServer.WindowMode.Fullscreen);
    }

    private void ParseArgs()
    {
        currentNightNumber = 0;
        foreach (string arg in OS.GetCmdlineUserArgs())
        {
            if (arg == "--debug") showDebug = true;
            else if (arg == "--smoke-test") smokeTest = true;
            else if (arg.StartsWith("--smoke-test=", StringComparison.Ordinal)) { smokeTest = true; smokeOutputPath = arg[13..]; }
            else if (arg.StartsWith("--seed=", StringComparison.Ordinal) && int.TryParse(arg[7..], out int s)) currentSeed = s;
            else if (arg.StartsWith("--night=", StringComparison.Ordinal) && int.TryParse(arg[8..], out int n)) currentNightNumber = Math.Clamp(n, 1, 5);
            else if (arg.StartsWith("--capture-manor=", StringComparison.Ordinal)) captureDir = arg[16..];
            else if (arg.StartsWith("--record-manor=", StringComparison.Ordinal)) recordDir = arg[15..];
        }
    }

    private static string GetSavePath() => ProjectSettings.GlobalizePath("user://manor_save.json");

    private void ApplySavedAudioVolumes()
    {
        audio.Engine.MasterVolume = Math.Clamp(saveData.MasterVolume, 0.0, 1.0);
        audio.Engine.GhostVolume = Math.Clamp(saveData.GhostVolume, 0.0, 1.0);
        audio.Engine.RoomVolume = Math.Clamp(saveData.RoomVolume, 0.0, 1.0);
        audio.Engine.MusicVolume = Math.Clamp(saveData.MusicVolume, 0.0, 1.0);
    }

    private void PersistSave()
    {
        if (smokeTest || captureDir != null || recordDir != null) return;
        try
        {
            saveData.MasterVolume = audio.Engine.MasterVolume;
            saveData.GhostVolume = audio.Engine.GhostVolume;
            saveData.RoomVolume = audio.Engine.RoomVolume;
            saveData.MusicVolume = audio.Engine.MusicVolume;
            saveData.SaveToFile(GetSavePath());
        }
        catch
        {
            // Never crash gameplay on restricted filesystems.
        }
    }

    private void SyncObservedSaveState()
    {
        lastObservedOutcome = sim.Outcome;
        lastObservedStarCount = sim.CollectedStars.Count(x => x);
        lastObservedGiftOpened = sim.BelfryGiftOpened;
    }

    private void CheckSaveProgressTriggers()
    {
        bool dirty = false;

        int starsNow = sim.CollectedStars.Count(x => x);
        if (starsNow > lastObservedStarCount)
        {
            for (int i = 0; i < sim.CollectedStars.Length; i++)
                if (sim.CollectedStars[i]) saveData.MarkStarCollected(i, sim.Rooms.Length);
            sim.FunnyHatUnlocked = saveData.FunnyHatUnlocked;
            lastObservedStarCount = starsNow;
            dirty = true;
        }

        if (sim.BelfryGiftOpened && !lastObservedGiftOpened)
        {
            saveData.BelfryGiftOpened = true;
            lastObservedGiftOpened = true;
            dirty = true;
        }

        if (sim.Outcome == VillaRoundOutcome.Won && lastObservedOutcome != VillaRoundOutcome.Won)
        {
            saveData.MarkNightCompleted(sim.CurrentNight.NightNumber, sim.Layout.Nights.Length);
            sim.CaughtGhostCount = saveData.CaughtGhostCount;
            lastObservedOutcome = VillaRoundOutcome.Won;
            victoryOverlayDismissed = false;
            RefreshNightButtons();
            dirty = true;
        }
        else if (sim.Outcome != lastObservedOutcome)
        {
            lastObservedOutcome = sim.Outcome;
        }

        if (dirty) PersistSave();
    }

    private void UpdateMusicTrack()
    {
        // Block E #23: Soft music ONLY in the menu/exterior, during Tug-of-War catch, and at the ending/album!
        string track = (inExterior || paused) ? "music_menu.wav"
            : (sim.Outcome == VillaRoundOutcome.Won || showAlbum) ? "music_ending.wav"
            : (sim.GhostPhase == VillaGhostPhase.TrappedTugOfWar) ? "music_catch.wav"
            : "";
        audio.Engine.ActiveMusicClip = track;
    }

    private static string LoadTextFile(string fileName, string fallback)
    {
        string[] candidates =
        [
            Path.Combine(Path.GetDirectoryName(OS.GetExecutablePath()) ?? "", fileName),
            Path.Combine(AppContext.BaseDirectory, fileName),
            ProjectSettings.GlobalizePath($"res://Data/{fileName}")
        ];
        foreach (string p in candidates)
        {
            if (!string.IsNullOrEmpty(p) && File.Exists(p))
            {
                string txt = File.ReadAllText(p).Trim();
                if (!string.IsNullOrEmpty(txt)) return txt;
            }
        }
        return fallback;
    }

    private void BuildViewportPanes()
    {
        viewLayer = new CanvasLayer { Layer = 1 };
        AddChild(viewLayer);

        fullPane = new PaneCanvas { Position = Vector2.Zero, Size = new Vector2(BaseW, BaseH), ClipContents = true };
        fullPane.OnDraw += DrawFullView;
        viewLayer.AddChild(fullPane);

        splitLeftPane = new PaneCanvas { Position = new Vector2(0, TopBarH), Size = new Vector2(BaseW * 0.5f - 3f, BaseH - TopBarH), ClipContents = true, Visible = false };
        splitLeftPane.OnDraw += DrawSplitLeft;
        viewLayer.AddChild(splitLeftPane);

        splitRightPane = new PaneCanvas { Position = new Vector2(BaseW * 0.5f + 3f, TopBarH), Size = new Vector2(BaseW * 0.5f - 3f, BaseH - TopBarH), ClipContents = true, Visible = false };
        splitRightPane.OnDraw += DrawSplitRight;
        viewLayer.AddChild(splitRightPane);

        hudCanvas = new HudOverlayCanvas { Position = Vector2.Zero, Size = new Vector2(BaseW, BaseH), MouseFilter = Control.MouseFilterEnum.Ignore };
        hudCanvas.OnDraw += DrawHudOverlay;
        viewLayer.AddChild(hudCanvas);
    }

    private void BuildPauseMenu()
    {
        pauseLayer = new CanvasLayer { Layer = 10, Visible = false };
        AddChild(pauseLayer);
        pauseLayer.AddChild(new ColorRect { Color = new Color(0.02f, 0.025f, 0.045f, 0.80f), AnchorRight = 1f, AnchorBottom = 1f });

        var center = new CenterContainer { AnchorRight = 1f, AnchorBottom = 1f };
        pauseLayer.AddChild(center);

        var card = new PanelContainer { CustomMinimumSize = new Vector2(680, 0) };
        card.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.09f, 0.10f, 0.14f, 0.97f),
            BorderColor = new Color(0.86f, 0.76f, 0.44f, 1f),
            BorderWidthLeft = 2, BorderWidthRight = 2, BorderWidthTop = 2, BorderWidthBottom = 2,
            CornerRadiusTopLeft = 12, CornerRadiusTopRight = 12, CornerRadiusBottomLeft = 12, CornerRadiusBottomRight = 12,
            ContentMarginLeft = 30, ContentMarginRight = 30, ContentMarginTop = 22, ContentMarginBottom = 22
        });
        center.AddChild(card);

        var rootBox = new VBoxContainer();
        rootBox.AddThemeConstantOverride("separation", 10);
        card.AddChild(rootBox);

        pauseMainBox = new VBoxContainer();
        pauseMainBox.AddThemeConstantOverride("separation", 9);
        rootBox.AddChild(pauseMainBox);

        var title = new Label { Text = "PAUSE — DIE SPUKVILLA", HorizontalAlignment = HorizontalAlignment.Center };
        title.AddThemeFontSizeOverride("font_size", 28);
        pauseMainBox.AddChild(title);

        pauseMainBox.AddChild(MakeBigButton("Weiterspielen (Esc)", () => SetPaused(false)));

        var actionRow = new HBoxContainer();
        actionRow.AddThemeConstantOverride("separation", 10);
        var bRestart = MakeBigButton("Nacht neu starten (R)", () => StartNight(currentNightNumber, keepHints: false, goToExterior: false));
        bRestart.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        var bAlbum = MakeBigButton("Geister-Album (B)", () => { SetPaused(false); showAlbum = true; showMap = false; });
        bAlbum.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        actionRow.AddChild(bRestart);
        actionRow.AddChild(bAlbum);
        pauseMainBox.AddChild(actionRow);

        // Night selector (replay any unlocked night 1..5 — Block B #7!)
        var nightHdr = new Label { Text = "Nacht wählen (wiederholbar)", HorizontalAlignment = HorizontalAlignment.Center };
        nightHdr.AddThemeFontSizeOverride("font_size", 18);
        pauseMainBox.AddChild(nightHdr);

        var nightRow = new HBoxContainer();
        nightRow.AddThemeConstantOverride("separation", 8);
        for (int i = 0; i < 5; i++)
        {
            int n = i + 1;
            var nb = new Button { Text = $"Nacht {n}", CustomMinimumSize = new Vector2(0, 42), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            nb.AddThemeFontSizeOverride("font_size", 16);
            nb.Pressed += () => StartNight(n, keepHints: false, goToExterior: false);
            nightButtons[i] = nb;
            nightRow.AddChild(nb);
        }
        pauseMainBox.AddChild(nightRow);
        RefreshNightButtons();

        leaveP2Btn = MakeBigButton("Spieler 2 abmelden (Computer übernimmt)", () => { sim.LeavePlayer2(); SetPaused(false); });
        leaveP2Btn.Visible = false;
        pauseMainBox.AddChild(leaveP2Btn);

        // 3 Volume Sliders: Sounds, Hintergrund, Musik (Block E #24)
        var volHdr = new Label { Text = "Lautstärke", HorizontalAlignment = HorizontalAlignment.Center };
        volHdr.AddThemeFontSizeOverride("font_size", 19);
        pauseMainBox.AddChild(volHdr);
        pauseMainBox.AddChild(MakeSlider("Sounds", audio.Engine.MasterVolume, v =>
        {
            audio.Engine.MasterVolume = v;
            audio.Engine.GhostVolume = v;
            PersistSave();
        }));
        pauseMainBox.AddChild(MakeSlider("Hintergrund", audio.Engine.RoomVolume, v =>
        {
            audio.Engine.RoomVolume = v;
            PersistSave();
        }));
        pauseMainBox.AddChild(MakeSlider("Musik", audio.Engine.MusicVolume, v =>
        {
            audio.Engine.MusicVolume = v;
            PersistSave();
        }));

        // Visual German key guide (Block G #31)
        var keysPanel = new PanelContainer();
        keysPanel.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.055f, 0.065f, 0.095f, 0.92f),
            BorderColor = new Color(0.45f, 0.52f, 0.64f, 0.7f),
            BorderWidthLeft = 1, BorderWidthRight = 1, BorderWidthTop = 1, BorderWidthBottom = 1,
            CornerRadiusTopLeft = 8, CornerRadiusTopRight = 8, CornerRadiusBottomLeft = 8, CornerRadiusBottomRight = 8,
            ContentMarginLeft = 14, ContentMarginRight = 14, ContentMarginTop = 10, ContentMarginBottom = 10
        });
        var keys = new Label
        {
            Text = "[A/D] Laufen   [W/S] Treppen & Aufzug   [T] Falle stellen/aufheben   [E] Türen, Lampen & Geheim\n[Linksklick] Strahl   [Rechtsklick] Horchen   [Q] Partner   [Tab] Karte   [B] Album   [H] Hilfe\nSpieler 2: [Pfeiltasten] mitspielen   [N] Falle   [Rechts-Shift] Benutzen   [Enter] Haken",
            HorizontalAlignment = HorizontalAlignment.Center
        };
        keys.AddThemeFontSizeOverride("font_size", 14);
        keysPanel.AddChild(keys);
        pauseMainBox.AddChild(keysPanel);

        var bottomRow = new HBoxContainer();
        bottomRow.AddThemeConstantOverride("separation", 10);
        var bFs = MakeBigButton("Vollbild (F11)", ToggleFullscreen);
        bFs.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        var bV2 = MakeBigButton("Hörtest / Grautest", () => GetTree().ChangeSceneToFile("res://Scenes/VillaV2Main.tscn"));
        bV2.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        var bQuit = MakeBigButton("Beenden", () => { pauseMainBox.Visible = false; quitConfirmBox.Visible = true; });
        bQuit.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        bottomRow.AddChild(bFs);
        bottomRow.AddChild(bV2);
        bottomRow.AddChild(bQuit);
        pauseMainBox.AddChild(bottomRow);

        // Quit confirmation (Block G #31: Quitting always asks first!)
        quitConfirmBox = new VBoxContainer { Visible = false };
        quitConfirmBox.AddThemeConstantOverride("separation", 14);
        rootBox.AddChild(quitConfirmBox);

        var qLbl = new Label { Text = "Möchtest du das Spiel wirklich beenden?", HorizontalAlignment = HorizontalAlignment.Center };
        qLbl.AddThemeFontSizeOverride("font_size", 24);
        quitConfirmBox.AddChild(qLbl);
        var qSub = new Label { Text = "Dein Fortschritt und dein Geister-Album sind automatisch gespeichert.", HorizontalAlignment = HorizontalAlignment.Center };
        qSub.AddThemeFontSizeOverride("font_size", 16);
        quitConfirmBox.AddChild(qSub);
        quitConfirmBox.AddChild(MakeBigButton("Nein, weiterspielen", () => { quitConfirmBox.Visible = false; pauseMainBox.Visible = true; }));
        quitConfirmBox.AddChild(MakeBigButton("Ja, Spiel beenden", () => { PersistSave(); GetTree().Quit(); }));
    }

    private void RefreshNightButtons()
    {
        for (int i = 0; i < nightButtons.Length; i++)
        {
            if (nightButtons[i] == null) continue;
            int n = i + 1;
            bool unlocked = n <= Math.Max(1, saveData.HighestUnlockedNight);
            bool done = saveData.IsNightCompleted(n);
            nightButtons[i].Disabled = !unlocked;
            nightButtons[i].Text = done ? $"Nacht {n} ✓" : unlocked ? $"Nacht {n}" : $"🔒 {n}";
        }
    }

    private static Button MakeBigButton(string text, Action onClick)
    {
        var b = new Button { Text = text, CustomMinimumSize = new Vector2(0, 44) };
        b.AddThemeFontSizeOverride("font_size", 18);
        b.Pressed += onClick;
        return b;
    }

    private static HBoxContainer MakeSlider(string label, double init, Action<double> onChanged)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 10);
        var l = new Label { Text = label, CustomMinimumSize = new Vector2(130, 0) };
        l.AddThemeFontSizeOverride("font_size", 17);
        var v = new Label { Text = $"{Math.Round(init * 100)}%", CustomMinimumSize = new Vector2(54, 0), HorizontalAlignment = HorizontalAlignment.Right };
        v.AddThemeFontSizeOverride("font_size", 16);
        var sl = new HSlider { MinValue = 0.0, MaxValue = 1.0, Step = 0.05, Value = init, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        sl.ValueChanged += nv => { onChanged(nv); v.Text = $"{Math.Round(nv * 100)}%"; };
        row.AddChild(l); row.AddChild(sl); row.AddChild(v);
        return row;
    }

    private void SetPaused(bool value)
    {
        paused = value;
        pauseLayer.Visible = paused;
        pauseMainBox.Visible = true;
        quitConfirmBox.Visible = false;
        leaveP2Btn.Visible = sim.Player2Active;
        RefreshNightButtons();
        UpdateMusicTrack();
        if (paused) inputLayer.ClearLatches();
    }

    private void StartNight(int nightNumber, bool keepHints, bool goToExterior)
    {
        currentNightNumber = Math.Clamp(nightNumber, 1, sim.Layout.Nights.Length);
        if (!keepHints) currentSeed = (currentSeed + 17) & 0x7FFF;
        sim.Reset(currentSeed, nightNumber: currentNightNumber, keepExtraHints: keepHints);
        sim.ApplySaveData(saveData);
        SyncObservedSaveState();
        victoryOverlayDismissed = false;
        if (goToExterior)
        {
            exterior.Reset(currentSeed);
            inExterior = true;
            showGreetingLetter = false;
        }
        else
        {
            inExterior = false;
            sim.Player1.RoomFadeTimer = 0.30;
            sim.RecomputeVisibility();
        }
        showMap = false;
        showAlbum = false;
        audio.ResetAudio(currentSeed);
        UpdateMusicTrack();
        inputLayer.ResetMatchState();
        accumulator = 0;
        interpAlpha = 1.0;
        SetPaused(false);
    }

    private void ToggleFullscreen()
    {
        var m = DisplayServer.WindowGetMode();
        DisplayServer.WindowSetMode(m is DisplayServer.WindowMode.Fullscreen or DisplayServer.WindowMode.ExclusiveFullscreen
            ? DisplayServer.WindowMode.Windowed
            : DisplayServer.WindowMode.Fullscreen);
    }

    public override void _Input(InputEvent @event)
    {
        if (smokeTest || captureDir != null || recordDir != null) return;

        // Dismiss greeting letter (exterior) or Belfry gift letter (interior)
        if (inExterior && showGreetingLetter)
        {
            if ((@event is InputEventKey lk && lk.Pressed && !lk.Echo && lk.Keycode is Key.Space or Key.Enter or Key.E or Key.Escape)
                || (@event is InputEventMouseButton lmb && lmb.Pressed))
            {
                showGreetingLetter = false;
                return;
            }
        }

        if (!inExterior && sim.GiftLetterRequested)
        {
            if ((@event is InputEventKey gk && gk.Pressed && !gk.Echo && gk.Keycode is Key.Space or Key.Enter or Key.E or Key.Escape)
                || (@event is InputEventMouseButton gmb && gmb.Pressed))
            {
                sim.GiftLetterRequested = false;
                return;
            }
        }

        if (!inExterior && !paused && @event is InputEventKey ke && ke.Pressed && !ke.Echo)
        {
            if (ke.Keycode == Key.Tab) { showMap = !showMap; if (showMap) showAlbum = false; return; }
            if (ke.Keycode == Key.B) { showAlbum = !showAlbum; if (showAlbum) showMap = false; UpdateMusicTrack(); return; }
            if (ke.Keycode == Key.H) { showHelpCard = !showHelpCard; return; }
            if (ke.Keycode == Key.Backspace && sim.Player2Active) { sim.LeavePlayer2(); return; }
            if (showAlbum && ke.Keycode is Key.Escape or Key.Space or Key.Enter)
            {
                showAlbum = false;
                UpdateMusicTrack();
                return;
            }
            if (sim.Outcome == VillaRoundOutcome.Won && !victoryOverlayDismissed && ke.Keycode is Key.Space or Key.Enter)
            {
                if (currentNightNumber < sim.Layout.Nights.Length)
                    StartNight(currentNightNumber + 1, keepHints: false, goToExterior: false);
                else
                {
                    // Night 5 Finale: let children walk into the Foyer celebration with all 5 ghosts!
                    victoryOverlayDismissed = true;
                    sim.Player1.RoomId = 0; sim.Player1.X = 14.0;
                    sim.Player2.RoomId = 0; sim.Player2.X = 11.4;
                }
                return;
            }
            if (sim.Outcome == VillaRoundOutcome.Lost && ke.Keycode is Key.Space or Key.Enter or Key.R)
            {
                StartNight(currentNightNumber, keepHints: true, goToExterior: false);
                return;
            }
        }

        inputLayer.HandleEvent(@event);
        if (inputLayer.FullscreenRequested) { inputLayer.FullscreenRequested = false; ToggleFullscreen(); }
        if (inputLayer.PauseRequested) { inputLayer.PauseRequested = false; SetPaused(!paused); }
        if (inputLayer.RestartRequested) { inputLayer.RestartRequested = false; StartNight(currentNightNumber, keepHints: sim.Outcome == VillaRoundOutcome.Lost, goToExterior: false); }
        if (inputLayer.DebugToggleRequested) { inputLayer.DebugToggleRequested = false; showDebug = !showDebug; }
    }

    public override void _Process(double delta)
    {
        if (exitPending) return;

        long now = Stopwatch.GetTimestamp();
        double frameMs = (now - lastFrameTicks) * 1000.0 / Stopwatch.Frequency;
        lastFrameTicks = now;
        if (frameMs > 0.05 && frameMs < 2000.0)
        {
            frameMsAvg = frameMsAvg * 0.92 + frameMs * 0.08;
            if (frameMs > frameMsWorst) frameMsWorst = frameMs;
            fpsDisplay = 1000.0 / Math.Max(0.1, frameMsAvg);
        }

        if (smokeTest) { RunSmokeTest(); return; }
        if (captureDir != null) { StepCaptureMode(); RedrawAll(); return; }
        if (recordDir != null) { StepRecordMode(); RedrawAll(); return; }

        if (inputLayer.HasMouseMoved)
        {
            if (inExterior)
            {
                mouseWorld = VillaExteriorRenderer.ToWorld(inputLayer.MouseScreenPos);
            }
            else
            {
                var p1Vp = sim.IsSplitScreen
                    ? new Rect2(0, TopBarH, BaseW * 0.5f - 3f, BaseH - TopBarH)
                    : new Rect2(0, TopBarH, BaseW, BaseH - TopBarH);
                float panX = ManorRoomRenderer.ComputeCamPanX(p1Vp, sim.Layout.RoomWidth, sim.Player1.X);
                mouseWorld = ManorRoomRenderer.ScreenToRoom(p1Vp, sim.Layout.RoomWidth, inputLayer.MouseScreenPos, panX);
            }
        }

        bool modalOpen = paused || (inExterior && showGreetingLetter) || (!inExterior && (sim.GiftLetterRequested || showAlbum));
        if (!modalOpen)
        {
            double clamped = Math.Clamp(delta, 0.0, 0.1);
            accumulator += clamped;
            double fixedDt = sim.Settings.FixedDt;
            int safety = 0;
            while (accumulator >= fixedDt && safety < 8)
            {
                var frameInput = inputLayer.ConsumeFixedStepInput(mouseWorld.X, mouseWorld.Y);
                if (inExterior)
                {
                    exterior.StepFixed(frameInput);
                    UpdateMusicTrack();
                    audio.StepSimulationAudio(exterior.BuildSoundFrameState());
                    if (exterior.EnteredVilla)
                    {
                        inExterior = false;
                        sim.Player1.RoomFadeTimer = 0.35;
                        sim.RecomputeVisibility();
                        UpdateMusicTrack();
                    }
                }
                else
                {
                    sim.StepFixed(frameInput, computeRenderVisibility: false);
                    CheckSaveProgressTriggers();
                    UpdateMusicTrack();
                    audio.StepSimulationAudio(sim.BuildSoundFrameState());
                }
                accumulator -= fixedDt;
                safety++;
            }
            if (!inExterior) sim.RecomputeVisibility();
            interpAlpha = Math.Clamp(accumulator / fixedDt, 0.0, 1.0);
        }

        bool split = !inExterior && sim.IsSplitScreen;
        fullPane.Visible = !split;
        splitLeftPane.Visible = split;
        splitRightPane.Visible = split;
        RedrawAll();
    }

    private void RedrawAll()
    {
        if (fullPane.Visible) fullPane.QueueRedraw();
        if (splitLeftPane.Visible) splitLeftPane.QueueRedraw();
        if (splitRightPane.Visible) splitRightPane.QueueRedraw();
        hudCanvas.QueueRedraw();
    }

    // -------------------------------------------------------------------------
    // Headless Smoke Test, 9-Room Capture Suite & 2-Minute With-Sound Recording
    // -------------------------------------------------------------------------

    private void RunSmokeTest()
    {
        for (int i = 0; i < 400 && !exterior.EnteredVilla; i++)
        {
            exterior.StepFixed(new VillaV2FrameInput(
                new VillaV2PlayerInput(MoveX: exterior.NearDoor ? 0.0 : 1.0, UsePressed: exterior.NearDoor && !exterior.EnteringDoor),
                default));
            UpdateMusicTrack();
            audio.StepSimulationAudio(exterior.BuildSoundFrameState());
        }

        // Verify all 5 nights construct cleanly and 2P split-screen activates
        bool nightsOk = true;
        for (int n = 1; n <= 5; n++)
        {
            sim.Reset(currentSeed + n, nightNumber: n);
            if (sim.CurrentNight.NightNumber != n) nightsOk = false;
        }
        sim.Reset(currentSeed, nightNumber: 5);

        sim.StepFixed(new VillaV2FrameInput(default, new VillaV2PlayerInput(MoveX: 1.0)), computeRenderVisibility: false);
        for (int i = 0; i < 240 && !sim.IsSplitScreen; i++)
        {
            var p2In = sim.SteerChildTo(sim.Player2, 2, 12.0, allowSecrets: false);
            if (i % 2 == 1) p2In = p2In with { UpPressed = false, DownPressed = false, UsePressed = false };
            sim.StepFixed(new VillaV2FrameInput(default, p2In), computeRenderVisibility: false);
            audio.StepSimulationAudio(sim.BuildSoundFrameState());
        }
        bool splitOk = sim.IsSplitScreen;
        sim.LeavePlayer2();

        // Verify save round-trip
        var testSave = new ManorSaveData();
        testSave.MarkNightCompleted(1, 5);
        testSave.MarkStarCollected(0, 9);
        var rt = ManorSaveData.FromJson(testSave.ToJson());
        bool saveOk = rt.HighestUnlockedNight == 2 && rt.IsNightCompleted(1) && rt.CollectedStarRooms.Contains(0);

        double stepSum = 0;
        for (int i = 0; i < 30; i++)
        {
            sim.StepFixed(new VillaV2FrameInput(
                new VillaV2PlayerInput(MoveX: 1.0, AimX: 18.0, AimY: 2.0, HasAim: true, BeamHeld: true, InstrumentHeld: true),
                default));
            audio.StepSimulationAudio(sim.BuildSoundFrameState());
            stepSum += sim.LastStepMs;
        }

        string msg = $"SMOKE_OK manor rooms={sim.Rooms.Length} spots={sim.Spots.Length} links={sim.Links.Length} nights={sim.Layout.Nights.Length} nightsOk={(nightsOk ? 1 : 0)} loadedClips={audio.LoadedClips} maxVoices={VillaSoundEngine.MaxVoices} loadedArt={art.LoadedCount} exteriorArtLoaded={(exteriorRenderer.BackdropLoaded ? 1 : 0)} exteriorEntered={(exterior.EnteredVilla ? 1 : 0)} splitScreen={(splitOk ? 1 : 0)} saveOk={(saveOk ? 1 : 0)} avgStepMs={stepSum / 30.0:F3}";
        Console.WriteLine(msg);
        if (!string.IsNullOrEmpty(smokeOutputPath))
            File.WriteAllText(smokeOutputPath, msg + System.Environment.NewLine);
        exitPending = true;
        GetTree().Quit(0);
    }

    private void StepCaptureMode()
    {
        Directory.CreateDirectory(captureDir!);
        capturePhase++;

        // Prepare Night 5 (all 9 rooms open!) so we can inspect EVERY single room cleanly.
        if (capturePhase == 2)
        {
            inExterior = true; showGreetingLetter = true; showMap = false; showAlbum = false;
            exterior.Reset(4012);
            for (int i = 0; i < 30; i++) exterior.StepFixed(default);
            fullPane.Visible = true; splitLeftPane.Visible = false; splitRightPane.Visible = false;
        }
        else if (capturePhase == 4)
        {
            SaveShot("10_exterior_snow_letter.png");
            inExterior = false; showGreetingLetter = false; showMap = false; showAlbum = false;
            sim.Reset(4012, nightNumber: 5);
            sim.CaughtGhostCount = 4;
            sim.FunnyHatUnlocked = true; // Showcase festive funny hats!
            sim.Spots[1].HasTrap = true;
            PrepRoomShot(0, 11.2, 8.4, 19.0, litLamp: true, instrumentHeld: true);
        }
        else if (capturePhase == 6) { SaveShot("01_room_eingangshalle.png"); PrepRoomShot(1, 12.0, 8.6, 20.0, litLamp: true); }
        else if (capturePhase == 8) { SaveShot("02_room_kueche.png"); PrepRoomShot(2, 12.2, 8.8, 20.5, litLamp: true); }
        else if (capturePhase == 10) { SaveShot("03_room_galerie.png"); PrepRoomShot(3, 12.2, 8.8, 20.5, litLamp: true); }
        else if (capturePhase == 12) { SaveShot("04_room_bibliothek.png"); PrepRoomShot(4, 12.4, 9.0, 21.0, litLamp: true); }
        else if (capturePhase == 14) { SaveShot("05_room_wintergarten.png"); PrepRoomShot(5, 12.0, 8.6, 20.5, litLamp: true); }
        else if (capturePhase == 16) { SaveShot("06_room_schlafzimmer.png"); PrepRoomShot(6, 12.4, 9.0, 21.0, litLamp: true); }
        else if (capturePhase == 18) { SaveShot("07_room_keller.png"); PrepRoomShot(7, 13.0, 9.6, 21.5, litLamp: true); }
        else if (capturePhase == 20)
        {
            SaveShot("08_room_uhrenboden.png");
            sim.Links[sim.Layout.BelfryGateLinkId].IsUnlocked = true;
            sim.Links[sim.Layout.BelfryGateLinkId].IsOpen = true;
            PrepRoomShot(8, 12.6, 9.2, 18.0, litLamp: true);
        }
        else if (capturePhase == 22)
        {
            SaveShot("09_room_glockenturm.png");
            sim.GiftLetterRequested = true;
        }
        else if (capturePhase == 24)
        {
            SaveShot("16_belfry_gift_letter.png");
            sim.GiftLetterRequested = false;
            // Visit all 9 rooms & open secrets so the 9-room Tab blueprint map shines
            for (int r = 0; r < sim.Rooms.Length; r++) sim.VisitedRooms[r] = true;
            foreach (var l in sim.Links) if (l.Kind is "SecretPassage" or "Trapdoor") l.IsOpen = true;
            showMap = true;
        }
        else if (capturePhase == 26)
        {
            SaveShot("11_tab_hauskarte_9rooms.png");
            showMap = false;
            // 2P Split-Screen (P1 in Eingangshalle, P2 in Wintergarten!)
            sim.StepFixed(new VillaV2FrameInput(default, new VillaV2PlayerInput(MoveX: 1.0)), computeRenderVisibility: false);
            sim.Player1.RoomId = 0; sim.Player1.X = 13.0;
            sim.Player2.RoomId = 4; sim.Player2.X = 14.0;
            sim.StepFixed(new VillaV2FrameInput(new VillaV2PlayerInput(AimX: 21.0, AimY: 2.2, HasAim: true, BeamHeld: true), default));
            fullPane.Visible = false; splitLeftPane.Visible = true; splitRightPane.Visible = true;
        }
        else if (capturePhase == 28)
        {
            SaveShot("12_split_screen_2p.png");
            // Rope of Light Tug-of-War catch!
            sim.LeavePlayer2();
            fullPane.Visible = true; splitLeftPane.Visible = false; splitRightPane.Visible = false;
            sim.Reset(4012, nightNumber: 1);
            var gs = sim.Spots[sim.CurrentSpotId];
            int trapId = gs.Neighbors.First(n => sim.Spots[n].RoomId == gs.RoomId);
            var trapSpot = sim.Spots[trapId];
            trapSpot.HasTrap = true;
            double awayDir = gs.X >= trapSpot.X ? 1.0 : -1.0;
            sim.Player1.RoomId = gs.RoomId;
            sim.Player1.X = Math.Clamp(gs.X + awayDir * 4.8, 1.8, 26.2);
            sim.Player2.RoomId = gs.RoomId;
            sim.Player2.X = Math.Clamp(sim.Player1.X + awayDir * 2.0, 1.5, 26.5);
            for (int i = 0; i < 240; i++)
            {
                bool tug = sim.GhostPhase == VillaGhostPhase.TrappedTugOfWar;
                if (tug)
                {
                    sim.Player1.RoomId = sim.GhostRoomId;
                    sim.Player1.X = Math.Clamp(sim.GhostX + awayDir * 5.0, 1.8, 26.2);
                }
                sim.StepFixed(new VillaV2FrameInput(new VillaV2PlayerInput(AimX: tug ? sim.GhostX : gs.X, AimY: tug ? sim.GhostY : 1.3, HasAim: true, BeamHeld: true), default));
                if (tug && sim.TugEngaged && sim.TugProgressSec > 1.8) break;
            }
        }
        else if (capturePhase == 30)
        {
            SaveShot("13_rope_of_light_tug.png");
            // Full 5-page Geister-Album with all 5 ghosts caught!
            for (int n = 1; n <= 5; n++) saveData.MarkNightCompleted(n, 5);
            for (int r = 0; r < 9; r++) saveData.MarkStarCollected(r, 9);
            sim.ApplySaveData(saveData);
            showAlbum = true;
        }
        else if (capturePhase == 32)
        {
            SaveShot("14_geister_album_finale.png");
            showAlbum = false;
            SetPaused(true);
        }
        else if (capturePhase == 34)
        {
            SaveShot("15_pause_menu_keys.png");
            SetPaused(false);
            File.WriteAllLines(Path.Combine(captureDir!, "capture_log.txt"), captureLog);
            Console.WriteLine("CAPTURE_MANOR_OK");
            exitPending = true;
            GetTree().Quit(0);
        }
    }

    private void PrepRoomShot(int roomId, double p1x, double p2x, double aimX, bool litLamp = true, bool instrumentHeld = false)
    {
        sim.Player1.RoomId = roomId; sim.Player1.X = p1x; sim.Player1.PrevRoomId = roomId; sim.Player1.PrevX = p1x;
        sim.Player2.RoomId = roomId; sim.Player2.X = p2x; sim.Player2.PrevRoomId = roomId; sim.Player2.PrevX = p2x;
        sim.VisitedRooms[roomId] = true;
        if (litLamp)
        {
            var l = sim.Lamps.FirstOrDefault(x => x.RoomId == roomId);
            if (l != null) l.Lit = true;
        }
        int steps = instrumentHeld ? 40 : 4;
        for (int i = 0; i < steps; i++)
            sim.StepFixed(new VillaV2FrameInput(new VillaV2PlayerInput(AimX: aimX, AimY: 2.4, HasAim: true, BeamHeld: true, InstrumentHeld: instrumentHeld), default));
        fullPane.Visible = true; splitLeftPane.Visible = false; splitRightPane.Visible = false;
    }

    private void SaveShot(string filename)
    {
        var img = GetViewport().GetTexture().GetImage();
        img.SavePng(Path.Combine(captureDir!, filename));
        captureLog.Add($"saved {filename} roomP1={sim.Player1.RoomId} split={sim.IsSplitScreen} art={art.LoadedCount}");
    }

    // -------------------------------------------------------------------------
    // Offline 2-Minute With-Sound Recording (--record-manor=<dir>)
    // 120 seconds @ 20 fps (3 sim ticks per video frame) + exact 44100 Hz stereo WAV!
    // -------------------------------------------------------------------------

    private void StepRecordMode()
    {
        const int videoFps = 20;
        const int ticksPerFrame = 3; // 60 Hz sim / 20 fps video
        const int samplesPerTick = VillaSoundMixer.SampleRate / 60; // 735 stereo samples/tick

        if (recordFrame == 0)
        {
            Directory.CreateDirectory(recordDir!);
            Directory.CreateDirectory(Path.Combine(recordDir!, "frames"));
            recordTotalFrames = 120 * videoFps; // 2400 frames = exact 2:00!

            string wavPath = Path.Combine(recordDir!, "audio.wav");
            recordWavStream = new FileStream(wavPath, FileMode.Create, System.IO.FileAccess.Write);
            recordWavWriter = new BinaryWriter(recordWavStream);
            WriteWavHeader(recordWavWriter, 0);

            inExterior = true;
            showGreetingLetter = true;
            showMap = false;
            showAlbum = false;
            showHelpCard = true;
            exterior.Reset(4012);
            sim.Reset(4012, nightNumber: 1);
            audio.ResetAudio(4012);
            audio.Engine.MasterVolume = 0.95;
            audio.Engine.GhostVolume = 1.0;
            audio.Engine.RoomVolume = 0.80;
            audio.Engine.MusicVolume = 0.70;
            UpdateMusicTrack();
            fullPane.Visible = true; splitLeftPane.Visible = false; splitRightPane.Visible = false;
            recordFrame = 1;
            return;
        }

        // Save the frame rendered on the previous Godot tick
        int saveIdx = recordFrame - 1;
        if (saveIdx >= 1 && saveIdx <= recordTotalFrames)
        {
            var img = GetViewport().GetTexture().GetImage();
            img.Resize(1280, 720, Image.Interpolation.Bilinear);
            img.SaveJpg(Path.Combine(recordDir!, "frames", $"f_{saveIdx:D5}.jpg"), 0.86f);
        }

        if (saveIdx >= recordTotalFrames)
        {
            // Finalize WAV header & exit cleanly
            if (recordWavWriter != null && recordWavStream != null)
            {
                recordWavStream.Seek(0, SeekOrigin.Begin);
                WriteWavHeader(recordWavWriter, (int)(recordAudioSamplesWritten * 4));
                recordWavWriter.Dispose();
                recordWavStream.Dispose();
            }
            Console.WriteLine($"RECORD_MANOR_OK frames={recordTotalFrames} fps={videoFps} samples={recordAudioSamplesWritten}");
            exitPending = true;
            GetTree().Quit(0);
            return;
        }

        double sec = (recordFrame - 1) / (double)videoFps;
        for (int t = 0; t < ticksPerFrame; t++)
        {
            double tSec = sec + t / 60.0;
            StepRecordScriptTick(tSec);
            audio.MixFramesOffline(recordMixBuf.AsSpan(0, samplesPerTick * 2), samplesPerTick);
            WritePcm16(recordWavWriter!, recordMixBuf, samplesPerTick);
            recordAudioSamplesWritten += samplesPerTick;
        }
        if (!inExterior) sim.RecomputeVisibility();
        bool split = !inExterior && sim.IsSplitScreen;
        fullPane.Visible = !split;
        splitLeftPane.Visible = split;
        splitRightPane.Visible = split;
        recordFrame++;
    }

    private void StepRecordScriptTick(double tSec)
    {
        // Act 1 (0..12 s): Snowy forest villa exterior + greeting letter -> walk to door & enter!
        if (inExterior)
        {
            if (tSec >= 4.0) showGreetingLetter = false;
            VillaV2FrameInput extIn = default;
            if (!showGreetingLetter)
                extIn = new VillaV2FrameInput(new VillaV2PlayerInput(MoveX: exterior.NearDoor ? 0.0 : 1.0, UsePressed: exterior.NearDoor && !exterior.EnteringDoor), default);
            exterior.StepFixed(extIn);
            UpdateMusicTrack();
            audio.StepSimulationAudio(exterior.BuildSoundFrameState());
            if (exterior.EnteredVilla)
            {
                inExterior = false;
                sim.Player1.RoomFadeTimer = 0.35;
                sim.RecomputeVisibility();
            }
            return;
        }

        // Act 5 (104..120 s): Geister-Album & Christmas Celebration finale!
        if (sim.Outcome == VillaRoundOutcome.Won)
        {
            if (tSec >= 111.0 && !showAlbum)
            {
                for (int n = 1; n <= 5; n++) saveData.MarkNightCompleted(n, 5);
                sim.ApplySaveData(saveData);
                showAlbum = true;
            }
            sim.StepFixed(default, computeRenderVisibility: false);
            UpdateMusicTrack();
            audio.StepSimulationAudio(sim.BuildSoundFrameState());
            return;
        }

        // Act 2 (12..34 s): Explore rooms, listen with Thermometer & Ear Trumpet, glance at Tab map (24..28 s)
        showMap = tSec >= 24.0 && tSec < 28.0;

        VillaV2FrameInput input = default;
        var gs = sim.Spots[sim.CurrentSpotId];

        if (sim.GhostPhase == VillaGhostPhase.TrappedTugOfWar)
        {
            // Act 4: Catch the ghost with the glowing Rope of Light!
            if (sim.Player1.RoomId != sim.GhostRoomId)
            {
                var p1 = sim.SteerChildTo(sim.Player1, sim.GhostRoomId, sim.GhostX, allowSecrets: true);
                input = new VillaV2FrameInput(p1, default);
            }
            else
            {
                double move = sim.TugLungeState >= 1 ? -sim.TugLungeDir : 0.0;
                input = new VillaV2FrameInput(new VillaV2PlayerInput(MoveX: move, AimX: sim.GhostX, AimY: sim.GhostY, HasAim: true, BeamHeld: true), default);
            }
        }
        else if (tSec < 36.0)
        {
            // Patrol Eingangshalle -> Küche -> Galerie while listening with Right-Click!
            int targetRoom = tSec < 18.0 ? 0 : tSec < 29.0 ? 1 : 2;
            double targetX = tSec < 18.0 ? 16.0 : tSec < 29.0 ? 13.0 : 14.0;
            bool listen = (tSec >= 15.0 && tSec < 18.0) || (tSec >= 20.5 && tSec < 23.5) || (tSec >= 31.5 && tSec < 35.0);
            if (listen)
                input = new VillaV2FrameInput(new VillaV2PlayerInput(InstrumentHeld: true, AimX: sim.Player1.X + 6.0, AimY: 2.2, HasAim: true), default);
            else
                input = new VillaV2FrameInput(sim.SteerChildTo(sim.Player1, targetRoom, targetX, allowSecrets: true), default);
        }
        else
        {
            // Act 3 (36..95 s): Real hunt — locate ghost room, place trap with [T] at neighbor spot, flank & scare!
            int trapSpotId = gs.Neighbors.FirstOrDefault(n => sim.Spots[n].RoomId == gs.RoomId);
            if (trapSpotId == 0 && !gs.Neighbors.Contains(0)) trapSpotId = gs.Neighbors[0];
            var trapSpot = sim.Spots[trapSpotId];

            if (!trapSpot.HasTrap && sim.TrapsCarried > 0)
            {
                if (sim.Player1.RoomId != trapSpot.RoomId || Math.Abs(sim.Player1.X - trapSpot.X) > 1.3)
                {
                    var p1 = sim.SteerChildTo(sim.Player1, trapSpot.RoomId, trapSpot.X, allowSecrets: true);
                    input = new VillaV2FrameInput(p1, default);
                }
                else
                {
                    // Place trap using dedicated [T] key!
                    input = new VillaV2FrameInput(new VillaV2PlayerInput(TrapPressed: sim.SettingTrapSpotId < 0), default);
                }
            }
            else if (trapSpot.HasTrap)
            {
                // Move to the OPPOSITE side of the ghost spot so it flees straight into the trap!
                double awayDir = gs.X >= trapSpot.X ? 1.0 : -1.0;
                double flankX = Math.Clamp(gs.X + awayDir * 4.5, 2.0, 26.0);
                if (sim.Player1.RoomId != gs.RoomId || Math.Abs(sim.Player1.X - flankX) > 1.6)
                {
                    var p1 = sim.SteerChildTo(sim.Player1, gs.RoomId, flankX, allowSecrets: true);
                    input = new VillaV2FrameInput(p1, default);
                }
                else
                {
                    input = new VillaV2FrameInput(new VillaV2PlayerInput(AimX: gs.X, AimY: 1.4, HasAim: true, BeamHeld: true), default);
                }
            }
            else
            {
                // Pick up old trap with [T]
                var old = sim.Spots.FirstOrDefault(s => s.HasTrap);
                if (old != null)
                {
                    if (sim.Player1.RoomId != old.RoomId || Math.Abs(sim.Player1.X - old.X) > 1.3)
                        input = new VillaV2FrameInput(sim.SteerChildTo(sim.Player1, old.RoomId, old.X, allowSecrets: true), default);
                    else
                        input = new VillaV2FrameInput(new VillaV2PlayerInput(TrapPressed: true), default);
                }
            }
        }

        sim.StepFixed(input, computeRenderVisibility: false);
        CheckSaveProgressTriggers();
        UpdateMusicTrack();
        audio.StepSimulationAudio(sim.BuildSoundFrameState());
    }

    private void WritePcm16(BinaryWriter bw, float[] interleaved, int frames)
    {
        int bi = 0;
        for (int i = 0; i < frames * 2; i++)
        {
            short s = (short)Math.Clamp((int)Math.Round(interleaved[i] * 32767f), -32768, 32767);
            recordPcmBuf[bi++] = (byte)(s & 0xFF);
            recordPcmBuf[bi++] = (byte)((s >> 8) & 0xFF);
        }
        bw.Write(recordPcmBuf, 0, bi);
    }

    private static void WriteWavHeader(BinaryWriter bw, int dataBytes)
    {
        const int sr = VillaSoundMixer.SampleRate;
        bw.Write("RIFF"u8);
        bw.Write(36 + dataBytes);
        bw.Write("WAVE"u8);
        bw.Write("fmt "u8);
        bw.Write(16);
        bw.Write((short)1); // PCM
        bw.Write((short)2); // Stereo
        bw.Write(sr);
        bw.Write(sr * 4);
        bw.Write((short)4);
        bw.Write((short)16);
        bw.Write("data"u8);
        bw.Write(dataBytes);
    }

    // -------------------------------------------------------------------------
    // Drawing: Exterior, Rooms, Split-Screen, 9-Room Map, Geister-Album & HUD
    // -------------------------------------------------------------------------

    private Vector2 ComputeShakeOffset()
    {
        if (sim.ScreenShakeTimer <= 0.001) return Vector2.Zero;
        float mag = (float)(sim.ScreenShakeTimer / 0.38) * 10f;
        return new Vector2((float)Math.Sin(sim.Time * 75.0) * mag, (float)Math.Cos(sim.Time * 61.0) * mag * 0.7f);
    }

    private void DrawFullView(CanvasItem canvas)
    {
        if (inExterior)
        {
            exteriorRenderer.Draw(canvas, exterior, interpAlpha, showDebug, fpsDisplay);
            DrawSnowfall(canvas, exterior.Time);
            if (showGreetingLetter) DrawParchmentLetterOverlay(canvas, greetingText, "Los geht's!  [Leertaste / Klick]", isGift: false);
            return;
        }

        var vp = new Rect2(0, TopBarH, BaseW, BaseH - TopBarH);
        roomRenderer.DrawRoomViewport(canvas, sim, art, sim.Player1.RoomId, vp, interpAlpha, isSplitPane: false, "", sim.Player1.X, ComputeShakeOffset());
    }

    private void DrawSplitLeft(CanvasItem canvas)
    {
        var vp = new Rect2(0, 0, splitLeftPane.Size.X, splitLeftPane.Size.Y);
        roomRenderer.DrawRoomViewport(canvas, sim, art, sim.Player1.RoomId, vp, interpAlpha, isSplitPane: true, "Spieler 1 (Leuchter)", sim.Player1.X, ComputeShakeOffset());
    }

    private void DrawSplitRight(CanvasItem canvas)
    {
        var vp = new Rect2(0, 0, splitRightPane.Size.X, splitRightPane.Size.Y);
        roomRenderer.DrawRoomViewport(canvas, sim, art, sim.Player2.RoomId, vp, interpAlpha, isSplitPane: true, "Spieler 2 (Tüftler)", sim.Player2.X, ComputeShakeOffset());
    }

    private static void DrawSnowfall(CanvasItem canvas, double t)
    {
        for (int i = 0; i < 64; i++)
        {
            float sx = (((i * 197f) + (float)Math.Sin(t * (0.7 + (i % 5) * 0.2) + i) * 38f + (float)t * (12f + (i % 3) * 8f)) % (BaseW + 60f)) - 30f;
            if (sx < 0) sx += BaseW;
            float sy = (((i * 93f) + (float)t * (48f + (i % 4) * 18f)) % (BaseH + 40f)) - 20f;
            float r = 2.0f + (i % 3) * 1.1f;
            canvas.DrawCircle(new Vector2(sx, sy), r, new Color(0.92f, 0.96f, 1.0f, 0.55f + (i % 3) * 0.14f));
        }
    }

    private static void DrawParchmentLetterOverlay(CanvasItem canvas, string bodyText, string buttonLabel, bool isGift)
    {
        canvas.DrawRect(new Rect2(0, 0, BaseW, BaseH), new Color(0.02f, 0.03f, 0.06f, 0.56f), true);
        var card = new Rect2(BaseW * 0.5f - 410f, BaseH * 0.5f - 230f, 820f, 460f);
        canvas.DrawRect(card, new Color(0.95f, 0.90f, 0.78f, 0.98f), true);
        canvas.DrawRect(card, isGift ? new Color(0.76f, 0.18f, 0.20f) : new Color(0.56f, 0.36f, 0.20f), false, 4f);
        canvas.DrawRect(new Rect2(card.Position.X + 12f, card.Position.Y + 12f, card.Size.X - 24f, card.Size.Y - 24f), new Color(0.74f, 0.58f, 0.36f, 0.78f), false, 1.5f);

        // Wax seal / gift ribbon accent
        var seal = new Vector2(card.End.X - 58f, card.Position.Y + 52f);
        canvas.DrawCircle(seal, 24f, isGift ? new Color(0.18f, 0.46f, 0.24f) : new Color(0.72f, 0.16f, 0.14f));
        canvas.DrawArc(seal, 24f, 0, (float)(Math.PI * 2.0), 20, new Color(0.96f, 0.80f, 0.40f), 2.2f);
        canvas.DrawString(ThemeDB.FallbackFont, seal + new Vector2(-8f, 8f), isGift ? "★" : "✦", HorizontalAlignment.Left, -1, 22, new Color(1.0f, 0.92f, 0.54f));

        string[] lines = bodyText.Split('\n');
        float y = card.Position.Y + 72f;
        for (int i = 0; i < lines.Length && i < 10; i++)
        {
            int sz = i == 0 ? 28 : 21;
            canvas.DrawString(ThemeDB.FallbackFont, new Vector2(card.Position.X + 44f, y), lines[i].TrimEnd('\r'),
                HorizontalAlignment.Left, -1, sz, new Color(0.16f, 0.11f, 0.08f));
            y += i == 0 ? 44f : 31f;
        }

        var btn = new Rect2(BaseW * 0.5f - 190f, card.End.Y - 68f, 380f, 44f);
        canvas.DrawRect(btn, new Color(0.20f, 0.32f, 0.24f), true);
        canvas.DrawRect(btn, new Color(0.92f, 0.80f, 0.42f), false, 2f);
        canvas.DrawString(ThemeDB.FallbackFont, btn.Position + new Vector2(28f, 30f), buttonLabel,
            HorizontalAlignment.Left, -1, 20, new Color(1.0f, 0.96f, 0.84f));
    }

    private void DrawHudOverlay(CanvasItem canvas)
    {
        if (inExterior) return;

        // Brass center divider when Split-Screen is active
        if (sim.IsSplitScreen)
            canvas.DrawRect(new Rect2(BaseW * 0.5f - 3f, TopBarH, 6f, BaseH - TopBarH), new Color(0.84f, 0.74f, 0.42f, 0.95f), true);

        // Top HUD bar (high contrast, large text — Block G #32!)
        canvas.DrawRect(new Rect2(0, 0, BaseW, TopBarH), new Color(0.055f, 0.064f, 0.090f, 0.96f), true);
        canvas.DrawLine(new Vector2(0, TopBarH), new Vector2(BaseW, TopBarH), new Color(0.82f, 0.72f, 0.42f, 0.85f), 2f);

        // 5 Lantern Flames
        for (int i = 0; i < sim.Settings.MaxFlames; i++)
        {
            var fp = new Vector2(30f + i * 30f, 34f);
            bool alive = i < sim.Flames;
            canvas.DrawCircle(fp, 10.5f, alive ? new Color(1.0f, 0.80f, 0.32f) : new Color(0.20f, 0.22f, 0.28f));
            if (alive) canvas.DrawCircle(fp + new Vector2(0, -3f), 5.0f, new Color(1.0f, 0.96f, 0.78f));
        }

        int trapsSet = sim.Spots.Count(s => s.HasTrap);
        int stars = sim.CollectedStars.Count(x => x);
        string roomName = sim.Rooms[sim.Player1.RoomId].NameDe;
        canvas.DrawString(ThemeDB.FallbackFont, new Vector2(186f, 42f),
            $"Nacht {sim.CurrentNight.NightNumber}/5 · {roomName}  |  [T] Fallen: {sim.TrapsCarried} ({trapsSet} scharf)  |  ★ {stars}/{sim.Rooms.Length}",
            HorizontalAlignment.Left, -1, 18, new Color(0.92f, 0.92f, 0.96f));

        // Goal line
        string goal = sim.GetGoalLineDe();
        var gCol = sim.Outcome == VillaRoundOutcome.Won ? new Color(0.62f, 0.96f, 0.68f)
                 : sim.Outcome == VillaRoundOutcome.Lost ? new Color(1.0f, 0.68f, 0.56f)
                 : sim.GhostPhase == VillaGhostPhase.Hunting ? new Color(1.0f, 0.58f, 0.50f)
                 : new Color(0.98f, 0.94f, 0.78f);
        canvas.DrawString(ThemeDB.FallbackFont, new Vector2(825f, 42f), goal, HorizontalAlignment.Left, -1, 18, gCol);

        string mode = sim.IsSplitScreen ? "2S · Geteilt" : sim.Player2Active ? "2S · Gemeinsam" : (sim.PartnerWaiting ? "1S · Partner WARTET" : "1S · Partner FOLGT");
        canvas.DrawString(ThemeDB.FallbackFont, new Vector2(BaseW - 224f, 42f), mode, HorizontalAlignment.Left, -1, 16, new Color(0.74f, 0.82f, 0.94f));

        // Stereo sound-edge visual ripple + direction symbol (Block E #22)
        DrawSoundDirectionRipple(canvas);

        // Feedback toast (sits below split-pane titles when split-screen is active)
        if (sim.LastFeedbackTimer > 0.05 && !string.IsNullOrEmpty(sim.LastFeedbackDe))
        {
            float a = (float)Math.Clamp(sim.LastFeedbackTimer / 0.6, 0, 1);
            float w = Math.Clamp(sim.LastFeedbackDe.Length * 9.6f + 44f, 420f, 1180f);
            float toastY = sim.IsSplitScreen ? TopBarH + 56f : TopBarH + 14f;
            var r = new Rect2((BaseW - w) * 0.5f, toastY, w, 40f);
            canvas.DrawRect(r, sim.LastFeedbackWarning ? new Color(0.24f, 0.10f, 0.09f, 0.92f * a) : new Color(0.08f, 0.11f, 0.16f, 0.92f * a), true);
            canvas.DrawRect(r, sim.LastFeedbackWarning ? new Color(1.0f, 0.56f, 0.44f, a) : new Color(0.98f, 0.88f, 0.46f, a), false, 2f);
            canvas.DrawString(ThemeDB.FallbackFont, r.Position + new Vector2(18f, 27f), sim.LastFeedbackDe, HorizontalAlignment.Left, -1, 18, new Color(1.0f, 0.95f, 0.82f, a));
        }

        // Toggleable German Help Card [H]
        if (!paused && !showMap && !showAlbum && !sim.GiftLetterRequested && sim.Outcome == VillaRoundOutcome.InProgress)
            DrawGermanHelpCard(canvas);

        // Old-House Hand-Drawn 9-Room Map [Tab] (NEVER shows the ghost!)
        if (showMap) DrawOldHouseMap(canvas);

        // Full 5-Page Geister-Album [B]
        if (showAlbum) DrawFullGhostAlbum(canvas);

        // Belfry Christmas Gift Letter (geschenk.txt — Block F #26!)
        if (sim.GiftLetterRequested)
            DrawParchmentLetterOverlay(canvas, giftText, "Schließen  [Leertaste / Klick]", isGift: true);

        // Catch Album Page OR Mild Loss Screen ("Fast geschafft!")
        if (sim.Outcome == VillaRoundOutcome.Won && !victoryOverlayDismissed && !showAlbum) DrawGhostAlbumVictory(canvas);
        else if (sim.Outcome == VillaRoundOutcome.Lost) DrawMildLossOverlay(canvas);

        // Pointer reticle
        if (!smokeTest && captureDir == null && recordDir == null && !paused && !showMap && !showAlbum)
        {
            var mp = inputLayer.MouseScreenPos;
            canvas.DrawArc(mp, sim.Player1.BeamHeld ? 9f : 6f, 0, (float)(Math.PI * 2.0), 16,
                sim.Player1.BeamHeld ? new Color(1.0f, 0.90f, 0.52f, 0.92f) : new Color(0.90f, 0.92f, 0.96f, 0.65f), 2f);
        }

        if (showDebug)
        {
            canvas.DrawString(ThemeDB.FallbackFont, new Vector2(18f, BaseH - 18f),
                $"MANOR | Nacht {sim.CurrentNight.NightNumber}/5 | FPS {fpsDisplay:F0} | C# {sim.LastStepMs:F3}ms | Art {art.LoadedCount} | Clips {audio.LoadedClips} | Split {sim.IsSplitScreen}",
                HorizontalAlignment.Left, -1, 16, new Color(0.76f, 0.96f, 0.80f));
        }
    }

    private void DrawSoundDirectionRipple(CanvasItem canvas)
    {
        var snd = sim.LastSound;
        if (snd.Kind == VillaSignKind.None) return;
        double age = sim.Time - snd.Time;
        if (age < 0 || age > 3.2) return;
        float alpha = (float)Math.Clamp(1.0 - age / 3.2, 0.0, 1.0) * (float)Math.Clamp(snd.Loudness + 0.25, 0.45, 1.0);
        var col = snd.Kind == VillaSignKind.DoorSlam ? new Color(1.0f, 0.56f, 0.44f, alpha)
                : snd.Kind == VillaSignKind.LampBlowout ? new Color(1.0f, 0.80f, 0.42f, alpha)
                : new Color(0.68f, 0.92f, 1.0f, alpha);

        int vert = sim.LastSoundVertical;
        float rx = snd.Pan < -0.10 ? 72f : snd.Pan > 0.10 ? BaseW - 72f : BaseW * 0.5f;
        float ry = vert > 0 ? TopBarH + 54f : vert < 0 ? BaseH - 58f : BaseH * 0.52f;
        if (vert != 0 && Math.Abs(snd.Pan) > 0.14)
            rx = snd.Pan < 0 ? BaseW * 0.26f : BaseW * 0.74f;

        float r = 22f + (float)age * 36f;
        canvas.DrawArc(new Vector2(rx, ry), r, 0, (float)(Math.PI * 2.0), 24, col, 3.0f);
        canvas.DrawArc(new Vector2(rx, ry), r * 0.58f, 0, (float)(Math.PI * 2.0), 20, new Color(col.R, col.G, col.B, col.A * 0.65f), 2.0f);

        string sym = (vert, snd.Pan < -0.10, snd.Pan > 0.10) switch
        {
            (> 0, true, false) => "↖ ♪",
            (> 0, false, true) => "♪ ↗",
            (> 0, _, _) => "▲ ♪",
            (< 0, true, false) => "↙ ♪",
            (< 0, false, true) => "♪ ↘",
            (< 0, _, _) => "▼ ♪",
            (0, true, false) => "◄ ♪",
            (0, false, true) => "♪ ►",
            _ => "● ♪"
        };
        canvas.DrawString(ThemeDB.FallbackFont, new Vector2(rx - 20f, ry + 7f), sym, HorizontalAlignment.Left, -1, 20, col);

        if (!string.IsNullOrEmpty(sim.LastSoundLabelDe))
        {
            string lbl = sim.LastSoundLabelDe;
            float w = Math.Clamp(lbl.Length * 9.2f + 32f, 240f, 540f);
            var pill = new Rect2((BaseW - w) * 0.5f, BaseH - 50f, w, 34f);
            canvas.DrawRect(pill, new Color(0.05f, 0.07f, 0.11f, 0.88f * alpha), true);
            canvas.DrawRect(pill, col, false, 1.8f);
            canvas.DrawString(ThemeDB.FallbackFont, pill.Position + new Vector2(14f, 23f), lbl, HorizontalAlignment.Left, -1, 16, new Color(0.95f, 0.96f, 1.0f, alpha));
        }
    }

    private void DrawGermanHelpCard(CanvasItem canvas)
    {
        if (!showHelpCard)
        {
            var pill = new Rect2(BaseW - 296f, TopBarH + 14f, 276f, 32f);
            canvas.DrawRect(pill, new Color(0.06f, 0.07f, 0.11f, 0.82f), true);
            canvas.DrawRect(pill, new Color(0.55f, 0.60f, 0.68f, 0.85f), false, 1.5f);
            canvas.DrawString(ThemeDB.FallbackFont, pill.Position + new Vector2(12f, 22f), "[H] Hilfe  [Tab] Karte  [B] Album", HorizontalAlignment.Left, -1, 15, new Color(0.90f, 0.92f, 0.96f));
            return;
        }

        int active = sim.GhostPhase == VillaGhostPhase.TrappedTugOfWar ? 4
            : sim.Spots.Any(s => s.HasTrap) ? 3
            : (sim.Player1.InstrumentHeld && sim.ThermometerStep >= 3) ? 2 : 1;

        var card = new Rect2(BaseW - 456f, TopBarH + 14f, 436f, 180f);
        canvas.DrawRect(card, new Color(0.055f, 0.065f, 0.10f, 0.86f), true);
        canvas.DrawRect(card, new Color(0.84f, 0.74f, 0.44f, 0.88f), false, 1.8f);
        canvas.DrawString(ThemeDB.FallbackFont, card.Position + new Vector2(14f, 24f), $"NACHT {sim.CurrentNight.NightNumber}: {sim.CurrentNight.GhostNameDe.ToUpperInvariant()}", HorizontalAlignment.Left, -1, 15, new Color(1.0f, 0.90f, 0.54f));
        canvas.DrawString(ThemeDB.FallbackFont, card.Position + new Vector2(card.Size.X - 82f, 24f), "[H] zu", HorizontalAlignment.Left, -1, 14, new Color(0.68f, 0.72f, 0.80f));

        string[] steps =
        [
            "1. Rechtsklick halten — Geist horchen & finden",
            "2. [T] am NACHBAR-Versteck — Falle stellen",
            "3. Auf ANDERE Seite gehen — Linksklick scheucht",
            "4. Zugeschnappt! Linksklick halten & gegenhalten"
        ];
        for (int i = 0; i < steps.Length; i++)
        {
            bool cur = (i + 1) == active;
            float y = card.Position.Y + 52f + i * 24f;
            if (cur) canvas.DrawRect(new Rect2(card.Position.X + 8f, y - 16f, card.Size.X - 16f, 22f), new Color(1.0f, 0.86f, 0.36f, 0.18f), true);
            canvas.DrawString(ThemeDB.FallbackFont, new Vector2(card.Position.X + 14f, y), (cur ? "▸ " : "  ") + steps[i],
                HorizontalAlignment.Left, -1, 15, cur ? new Color(1.0f, 0.96f, 0.76f) : new Color(0.80f, 0.84f, 0.90f));
        }

        canvas.DrawString(ThemeDB.FallbackFont, new Vector2(card.Position.X + 14f, card.End.Y - 14f),
            "[E] Türen/Lampen/Geheim  ·  [Tab] Karte  ·  [B] Album",
            HorizontalAlignment.Left, -1, 14, new Color(0.74f, 0.84f, 0.96f));
    }

    private void DrawOldHouseMap(CanvasItem canvas)
    {
        canvas.DrawRect(new Rect2(0, TopBarH, BaseW, BaseH - TopBarH), new Color(0.02f, 0.03f, 0.05f, 0.70f), true);
        var paper = new Rect2(BaseW * 0.5f - 630f, TopBarH + 54f, 1260f, 890f);
        canvas.DrawRect(paper, new Color(0.92f, 0.86f, 0.72f, 0.98f), true);
        canvas.DrawRect(paper, new Color(0.42f, 0.28f, 0.16f), false, 4f);
        canvas.DrawRect(new Rect2(paper.Position.X + 10f, paper.Position.Y + 10f, paper.Size.X - 20f, paper.Size.Y - 20f), new Color(0.62f, 0.48f, 0.30f, 0.70f), false, 1.5f);
        canvas.DrawString(ThemeDB.FallbackFont, paper.Position + new Vector2(34f, 46f),
            $"BAUPLAN DER SPUKVILLA — ALLE 9 RÄUME  (Nacht {sim.CurrentNight.NightNumber}/5 · Tab zum Schließen)",
            HorizontalAlignment.Left, -1, 24, new Color(0.18f, 0.12f, 0.08f));

        // 3 columns (MapX 0..2) x 4 floors (MapY 3=Dach/Turm down to 0=Keller) — NEVER shows the ghost!
        float cellW = 340f, cellH = 148f;
        float gapX = 48f, gapY = 44f;
        float ox = paper.Position.X + 72f;
        float oyTop = paper.Position.Y + 84f;

        Vector2 RoomCenter(int id)
        {
            var r = sim.Rooms[id];
            float rx = ox + r.MapX * (cellW + gapX) + cellW * 0.5f;
            float ry = oyTop + (3 - r.MapY) * (cellH + gapY) + cellH * 0.5f;
            return new Vector2(rx, ry);
        }

        // Draw floor level labels on left margin
        string[] floorLabels = ["Dach", "OG", "EG", "Keller"];
        for (int row = 0; row < 4; row++)
        {
            float fy = oyTop + row * (cellH + gapY) + cellH * 0.5f + 6f;
            canvas.DrawString(ThemeDB.FallbackFont, new Vector2(paper.Position.X + 16f, fy), floorLabels[row], HorizontalAlignment.Left, -1, 14, new Color(0.38f, 0.28f, 0.18f));
        }

        // Draw links between rooms
        foreach (var l in sim.Links)
        {
            if (l.Kind == "SecretPassage" && !l.IsOpen) continue;
            if (!sim.IsRoomOpenThisNight(l.RoomA) || !sim.IsRoomOpenThisNight(l.RoomB)) continue;
            var a = RoomCenter(l.RoomA);
            var b = RoomCenter(l.RoomB);
            if (l.Kind == "Dumbwaiter") { a += new Vector2(56f, 0); b += new Vector2(56f, 0); }
            else if (l.Kind == "Trapdoor") { a += new Vector2(-42f, 0); b += new Vector2(-42f, 0); }
            else if (l.Kind == "SecretPassage") { a += new Vector2(0, 26f); b += new Vector2(0, 26f); }

            var col = l.Kind == "SecretPassage" ? new Color(0.14f, 0.54f, 0.30f)
                    : l.Kind == "Trapdoor" ? new Color(0.16f, 0.44f, 0.62f)
                    : l.Kind == "Dumbwaiter" ? new Color(0.70f, 0.48f, 0.14f)
                    : l.Kind == "BelfryGate" ? (l.IsUnlocked ? new Color(0.20f, 0.58f, 0.28f) : new Color(0.54f, 0.24f, 0.62f))
                    : l.Kind == "Stairs" ? new Color(0.40f, 0.26f, 0.16f)
                    : (l.IsOpen ? new Color(0.22f, 0.55f, 0.24f) : new Color(0.68f, 0.24f, 0.20f));
            canvas.DrawLine(a, b, col, l.Kind is "SecretPassage" or "Dumbwaiter" or "Trapdoor" ? 4.5f : 6.0f);
        }

        foreach (var r in sim.Rooms)
        {
            var c = RoomCenter(r.Id);
            var box = new Rect2(c.X - cellW * 0.5f, c.Y - cellH * 0.5f, cellW, cellH);
            bool openNight = sim.IsRoomOpenThisNight(r.Id);
            bool visited = openNight && sim.VisitedRooms[r.Id];

            var fill = !openNight ? new Color(0.74f, 0.69f, 0.58f, 0.85f)
                     : visited ? new Color(0.97f, 0.93f, 0.84f)
                     : new Color(0.84f, 0.78f, 0.66f);
            canvas.DrawRect(box, fill, true);
            canvas.DrawRect(box, openNight ? new Color(0.24f, 0.16f, 0.10f) : new Color(0.46f, 0.38f, 0.30f), false, openNight ? 3f : 2f);

            string title = !openNight ? $"{r.NameDe} (🔒 später)"
                         : visited ? r.NameDe
                         : "??? (noch unentdeckt)";
            canvas.DrawString(ThemeDB.FallbackFont, box.Position + new Vector2(12f, 28f), title, HorizontalAlignment.Left, -1, 18, new Color(0.16f, 0.11f, 0.08f));

            if (visited)
            {
                int lit = sim.Lamps.Count(l => l.RoomId == r.Id && l.Lit);
                int traps = sim.Spots.Count(s => s.RoomId == r.Id && s.HasTrap);
                string info = $"Lampen: {lit}/{r.Lamps.Length}   Fallen: {traps}" + (sim.CollectedStars[r.Id] ? "   ★" : "");
                canvas.DrawString(ThemeDB.FallbackFont, box.Position + new Vector2(12f, 54f), info, HorizontalAlignment.Left, -1, 14, new Color(0.32f, 0.24f, 0.16f));

                foreach (var s in sim.Spots.Where(sp => sp.RoomId == r.Id && sp.HasTrap))
                {
                    float tx = box.Position.X + (float)(s.X / sim.Layout.RoomWidth) * box.Size.X;
                    canvas.DrawCircle(new Vector2(tx, box.End.Y - 22f), 9.5f, new Color(0.88f, 0.64f, 0.10f));
                    canvas.DrawString(ThemeDB.FallbackFont, new Vector2(tx - 5f, box.End.Y - 17f), "F", HorizontalAlignment.Left, -1, 13, new Color(0.12f, 0.08f, 0.04f));
                }
            }

            if (sim.Player1.RoomId == r.Id)
            {
                float px = box.Position.X + (float)(sim.Player1.X / sim.Layout.RoomWidth) * box.Size.X;
                canvas.DrawCircle(new Vector2(px, box.End.Y - 46f), 12f, new Color(0.86f, 0.56f, 0.16f));
                canvas.DrawString(ThemeDB.FallbackFont, new Vector2(px - 5f, box.End.Y - 41f), "1", HorizontalAlignment.Left, -1, 15, Colors.White);
            }
            if (sim.Player2.RoomId == r.Id)
            {
                float px = box.Position.X + (float)(sim.Player2.X / sim.Layout.RoomWidth) * box.Size.X;
                canvas.DrawCircle(new Vector2(px, box.End.Y - 46f), 12f, new Color(0.22f, 0.48f, 0.66f));
                canvas.DrawString(ThemeDB.FallbackFont, new Vector2(px - 5f, box.End.Y - 41f), "2", HorizontalAlignment.Left, -1, 15, Colors.White);
            }
        }

        canvas.DrawString(ThemeDB.FallbackFont, new Vector2(paper.Position.X + 34f, paper.End.Y - 22f),
            "Legende:  1/2 = Kinder   F = Falle   Grün = offene Tür/Geheimgang   Rot = zu   Blau = Falltür   Gold = Speiseaufzug   (Geist unsichtbar!)",
            HorizontalAlignment.Left, -1, 14, new Color(0.28f, 0.20f, 0.14f));
    }

    private void DrawFullGhostAlbum(CanvasItem canvas)
    {
        canvas.DrawRect(new Rect2(0, TopBarH, BaseW, BaseH - TopBarH), new Color(0.02f, 0.03f, 0.06f, 0.74f), true);
        var book = new Rect2(BaseW * 0.5f - 620f, TopBarH + 54f, 1240f, 890f);
        canvas.DrawRect(book, new Color(0.95f, 0.90f, 0.78f, 0.98f), true);
        canvas.DrawRect(book, new Color(0.56f, 0.36f, 0.18f), false, 4f);
        canvas.DrawRect(new Rect2(book.Position.X + 12f, book.Position.Y + 12f, book.Size.X - 24f, book.Size.Y - 24f), new Color(0.76f, 0.60f, 0.34f, 0.75f), false, 1.5f);

        int caught = saveData.CaughtGhostCount;
        int stars = sim.CollectedStars.Count(x => x);
        string title = caught >= 5
            ? "GEISTER-ALBUM KOMPLETT! — ALLE 5 GEISTER FEIERN IN DER EINGANGSHALLE!"
            : $"GEISTER-ALBUM DER SPUKVILLA  ({caught}/5 gefangen · ★ {stars}/{sim.Rooms.Length} Sterne)";
        canvas.DrawString(ThemeDB.FallbackFont, book.Position + new Vector2(36f, 48f), title, HorizontalAlignment.Left, -1, 24, new Color(0.18f, 0.12f, 0.08f));

        // 5 ghost cards: 3 on top row, 2 centered on bottom row
        float cardW = 365f, cardH = 340f;
        for (int i = 0; i < sim.Layout.Nights.Length && i < 5; i++)
        {
            var nd = sim.Layout.Nights[i];
            bool isCaught = saveData.IsNightCompleted(nd.NightNumber);
            float cx = i < 3
                ? book.Position.X + 44f + i * (cardW + 28f)
                : book.Position.X + 238f + (i - 3) * (cardW + 34f);
            float cy = i < 3 ? book.Position.Y + 84f : book.Position.Y + 452f;
            var r = new Rect2(cx, cy, cardW, cardH);

            canvas.DrawRect(r, isCaught ? new Color(0.98f, 0.95f, 0.87f) : new Color(0.84f, 0.79f, 0.69f), true);
            canvas.DrawRect(r, isCaught ? new Color(0.78f, 0.58f, 0.22f) : new Color(0.46f, 0.38f, 0.30f), false, 2.5f);

            canvas.DrawString(ThemeDB.FallbackFont, r.Position + new Vector2(14f, 28f),
                isCaught ? $"Nacht {nd.NightNumber}: {nd.GhostNameDe} ✓" : $"Nacht {nd.NightNumber}: ???",
                HorizontalAlignment.Left, -1, 19, new Color(0.16f, 0.12f, 0.09f));

            var gTex = art.Get("ghost_" + nd.GhostKey);
            if (gTex != null)
            {
                var tint = isCaught ? Colors.White : new Color(0.16f, 0.14f, 0.18f, 0.65f);
                canvas.DrawTextureRect(gTex, new Rect2(r.Position.X + 106f, r.Position.Y + 42f, 152f, 174f), false, tint);
            }

            string desc = isCaught ? nd.AlbumQuoteDe : $"Noch geheim! Schalte Nacht {nd.NightNumber} frei und fang diesen frechen Hausgeist.";
            canvas.DrawMultilineString(ThemeDB.FallbackFont, r.Position + new Vector2(16f, 240f), desc, HorizontalAlignment.Left, cardW - 32f, 15, 4, new Color(0.24f, 0.18f, 0.14f));
        }

        string footer = sim.FunnyHatUnlocked
            ? "★ ALLE 9 STERNE GESAMMELT! Eure Geisterjäger tragen jetzt den lustigen Weihnachtshut!   [B / Esc schließen]"
            : "Tipp: In jedem der 9 Räume versteckt sich ein goldener Stern (★) für eine lustige Überraschung!   [B / Esc schließen]";
        canvas.DrawString(ThemeDB.FallbackFont, new Vector2(book.Position.X + 36f, book.End.Y - 26f), footer, HorizontalAlignment.Left, -1, 16, new Color(0.22f, 0.36f, 0.20f));
    }

    private void DrawGhostAlbumVictory(CanvasItem canvas)
    {
        canvas.DrawRect(new Rect2(0, TopBarH, BaseW, BaseH - TopBarH), new Color(0.02f, 0.03f, 0.06f, 0.66f), true);
        var page = new Rect2(BaseW * 0.5f - 400f, BaseH * 0.5f - 245f, 800f, 490f);
        canvas.DrawRect(page, new Color(0.95f, 0.90f, 0.78f, 0.98f), true);
        canvas.DrawRect(page, new Color(0.76f, 0.58f, 0.24f), false, 4f);

        bool finale = currentNightNumber >= sim.Layout.Nights.Length;
        string hdr = finale
            ? "GROSSES FINALE · ALLE 5 GEISTER GEFANGEN!"
            : $"GEISTER-ALBUM · NACHT {sim.CurrentNight.NightNumber} GESCHAFFT!";
        canvas.DrawString(ThemeDB.FallbackFont, page.Position + new Vector2(36f, 52f), hdr, HorizontalAlignment.Left, -1, 26, new Color(0.22f, 0.14f, 0.08f));

        var gTex = art.Get("ghost_" + sim.CurrentNight.GhostKey) ?? art.Get("ghost_dustwick");
        if (gTex != null)
            canvas.DrawTextureRect(gTex, new Rect2(page.Position.X + 52f, page.Position.Y + 95f, 184f, 214f), false);

        canvas.DrawString(ThemeDB.FallbackFont, page.Position + new Vector2(272f, 145f), sim.CurrentNight.GhostNameDe, HorizontalAlignment.Left, -1, 32, new Color(0.16f, 0.22f, 0.34f));
        canvas.DrawMultilineString(ThemeDB.FallbackFont, page.Position + new Vector2(272f, 195f), sim.CurrentNight.AlbumQuoteDe, HorizontalAlignment.Left, 480f, 20, 4, new Color(0.24f, 0.18f, 0.14f));
        int stars = sim.CollectedStars.Count(x => x);
        canvas.DrawString(ThemeDB.FallbackFont, page.Position + new Vector2(272f, 290f), $"Zeit: {sim.Time:F0} s   ·   Sterne: ★ {stars}/{sim.Rooms.Length}", HorizontalAlignment.Left, -1, 20, new Color(0.46f, 0.32f, 0.12f));
        string treeLine = finale
            ? "Alle 5 Geister feiern jetzt fröhlich in der Eingangshalle!"
            : $"Der Weihnachtsbaum leuchtet heller! ({saveData.CaughtGhostCount}/5 Lichter)";
        canvas.DrawString(ThemeDB.FallbackFont, page.Position + new Vector2(272f, 345f), treeLine, HorizontalAlignment.Left, -1, 18, new Color(0.18f, 0.44f, 0.24f));

        var btn = new Rect2(BaseW * 0.5f - 230f, page.End.Y - 72f, 460f, 46f);
        canvas.DrawRect(btn, new Color(0.18f, 0.36f, 0.24f), true);
        canvas.DrawRect(btn, new Color(0.94f, 0.82f, 0.42f), false, 2f);
        string btnTxt = finale
            ? "Zum Fest in die Eingangshalle  [Leertaste]"
            : $"Weiter zu Nacht {currentNightNumber + 1}  [Leertaste / Enter]";
        canvas.DrawString(ThemeDB.FallbackFont, btn.Position + new Vector2(32f, 30f), btnTxt, HorizontalAlignment.Left, -1, 20, Colors.White);
    }

    private void DrawMildLossOverlay(CanvasItem canvas)
    {
        canvas.DrawRect(new Rect2(0, TopBarH, BaseW, BaseH - TopBarH), new Color(0.02f, 0.03f, 0.07f, 0.72f), true);
        var card = new Rect2(BaseW * 0.5f - 340f, BaseH * 0.5f - 140f, 680f, 280f);
        canvas.DrawRect(card, new Color(0.09f, 0.11f, 0.16f, 0.96f), true);
        canvas.DrawRect(card, new Color(0.92f, 0.78f, 0.42f), false, 3f);

        canvas.DrawString(ThemeDB.FallbackFont, card.Position + new Vector2(40f, 68f), "Fast geschafft!", HorizontalAlignment.Left, -1, 34, new Color(1.0f, 0.90f, 0.54f));
        canvas.DrawString(ThemeDB.FallbackFont, card.Position + new Vector2(40f, 122f), "Die Laternen sind ausgegangen — aber beim nächsten Versuch\nbekommt ihr einen Extra-Tipp von eurem Partner!", HorizontalAlignment.Left, -1, 20, new Color(0.88f, 0.90f, 0.96f));
        canvas.DrawString(ThemeDB.FallbackFont, card.Position + new Vector2(40f, 224f), "Drücke [R] oder [Leertaste] für den nächsten Versuch!", HorizontalAlignment.Left, -1, 22, new Color(0.70f, 0.94f, 0.76f));
    }

    private sealed partial class PaneCanvas : Control
    {
        public event Action<CanvasItem>? OnDraw;
        public override void _Draw() => OnDraw?.Invoke(this);
    }

    private sealed partial class HudOverlayCanvas : Control
    {
        public event Action<CanvasItem>? OnDraw;
        public override void _Draw() => OnDraw?.Invoke(this);
    }
}
