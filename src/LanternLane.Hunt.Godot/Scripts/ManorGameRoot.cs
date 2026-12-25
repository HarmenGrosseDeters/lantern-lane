using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Godot;
using LanternLane.Hunt.Core;

namespace LanternLane.Hunt.Godot;

/// <summary>
/// Host of the haunted villa: title and letter outside, five nights inside, menus, saving, music.
/// The game rules live in <see cref="ManorSimulation"/>, rooms are drawn by <see cref="ManorRoomView"/>,
/// everything on top of them by ManorGameRoot.Hud.cs. Smoke test, pictures and recording: ManorGameRoot.Capture.cs.
/// </summary>
public sealed partial class ManorGameRoot : Node2D
{
    private const float BaseW = 1920f;
    private const float BaseH = 1080f;

    private ManorSimulation sim = null!;
    private ManorSaveData saveData = new();
    private VillaExteriorState exterior = null!;
    private readonly VillaExteriorRenderer exteriorRenderer = new();
    private readonly ManorArtLibrary art = new();
    private VillaV2ControlsConfig controls = null!;
    private VillaV2InputLayer inputLayer = null!;
    private VillaAudio audio = null!;

    private CanvasLayer viewLayer = null!;
    private PaneCanvas exteriorCanvas = null!;
    private ManorRoomView mainView = null!;
    private ManorRoomView leftView = null!;
    private ManorRoomView secondView = null!;
    private PaneCanvas hudCanvas = null!;
    private CanvasLayer pauseLayer = null!;
    private VBoxContainer pauseMainBox = null!;
    private VBoxContainer quitConfirmBox = null!;
    private Button leaveP2Btn = null!;
    private readonly Button[] nightButtons = new Button[6];

    private int currentNightNumber = 1;
    private bool inExterior = true;
    private bool showTitle = true;
    private bool showGreetingLetter;
    private double uiTime;            // keeps running while the game is paused
    private double overlayAge;        // seconds since a page (letter, album, loss) opened, so that a held key does not skip it
    private double nightCardAge = 99; // title card at the start of a night
    private double restartHold;       // R must be held; it sits next to E and T
    private string greetingText = "";
    private string giftText = "";
    private bool showMap;
    private bool showAlbum;
    private bool showHelp;
    private bool helpSeen;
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
        ManorUi.Init();
        art.LoadAll();
        exteriorRenderer.LoadAssets(art);
        greetingText = LoadTextFile("gruss.txt",
            "Willkommen in der Spukvilla im Wald!\n\nSchnappt euch Laterne, Thermometer und Hörrohr,\nstellt schlaue Fallen und fangt alle Geister!\n\nFrohe Weihnachten!");
        giftText = LoadTextFile("geschenk.txt",
            "Überraschung im Glockenturm!\n\nIhr habt das Geheimnis des Glockenturms gelüftet\nund die zweite Geisterfalle gefunden!\n\nFrohe Weihnachten und viel Spaß beim Weiterjagen!");

        if (!smokeTest && captureDir == null && recordDir == null)
            saveData = ManorSaveData.LoadFromFile(GetSavePath());
        else
            saveData = new ManorSaveData();

        ApplySavedAudioVolumes();
        var layout = ManorDataLoader.LoadLayout();
        saveData.UnlockNewNights(layout.Nights.Length);
        if (OS.HasFeature("web") && DisplayServer.IsTouchscreenAvailable()) saveData.TapToPlay = true; // spike: an iPad has no keyboard
        if (currentNightNumber <= 0)
            currentNightNumber = Math.Clamp(saveData.HighestUnlockedNight, 1, layout.Nights.Length);

        sim = new ManorSimulation(seed: currentSeed, nightNumber: currentNightNumber, layout: layout);
        sim.ApplySaveData(saveData);
        SyncObservedSaveState();

        exterior = new VillaExteriorState(seed: currentSeed);
        audio.ResetAudio(currentSeed);
        UpdateMusicTrack();

        BuildViewportPanes();
        BuildPauseMenu();

        lastFrameTicks = Stopwatch.GetTimestamp();
        DisplayServer.WindowSetTitle("Die Spukvilla");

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
            else if (arg.StartsWith("--night=", StringComparison.Ordinal) && int.TryParse(arg[8..], out int n)) currentNightNumber = Math.Clamp(n, 1, 6);
            else if (arg.StartsWith("--capture-manor=", StringComparison.Ordinal)) captureDir = arg[16..];
            else if (arg.StartsWith("--record-manor=", StringComparison.Ordinal)) recordDir = arg[15..];
            else if (arg == "--record-two-players") recordTwoPlayers = true;
            else if (arg == "--net-bot") netBot = true;
            else if (arg == "--net-host") netAutoHost = true;
            else if (arg.StartsWith("--net-join=", StringComparison.Ordinal)) netAutoJoin = arg[11..];
            else if (arg.StartsWith("--net-shots=", StringComparison.Ordinal)) netShotDir = arg[12..];
            else if (arg.StartsWith("--record-seconds=", StringComparison.Ordinal) && int.TryParse(arg[17..], out int rs)) recordSeconds = Math.Clamp(rs, 15, 600);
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
            var mine = guestPlaying ? ownSave : saveData;
            mine.MasterVolume = audio.Engine.MasterVolume;
            mine.GhostVolume = audio.Engine.GhostVolume;
            mine.RoomVolume = audio.Engine.RoomVolume;
            mine.MusicVolume = audio.Engine.MusicVolume;
            mine.SaveToFile(GetSavePath());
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
        // The Christmas song belongs to the last night; it waits until the fanfare of the catch is over.
        bool allCaught = sim.Outcome == VillaRoundOutcome.Won && currentNightNumber >= sim.Layout.Nights.Length;
        string track = (inExterior || paused) ? "music_menu.wav"
            : allCaught ? (outcomeAge > 2.6 || victoryOverlayDismissed ? "music_ending.wav" : "")
            : sim.Outcome == VillaRoundOutcome.Won ? (outcomeAge > 3.2 ? "music_menu.wav" : "")
            : showAlbum ? "music_menu.wav"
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

        exteriorCanvas = new PaneCanvas { Size = new Vector2(BaseW, BaseH), ClipContents = true, MouseFilter = Control.MouseFilterEnum.Ignore };
        exteriorCanvas.OnDraw += c => exteriorRenderer.Draw(c, exterior, interpAlpha, showHints: !showTitle && !showGreetingLetter && !paused && !TapMode);
        viewLayer.AddChild(exteriorCanvas);

        mainView = new ManorRoomView { Visible = false };
        viewLayer.AddChild(mainView);
        mainView.Setup(sim, art, Vector2.Zero, new Vector2(BaseW, BaseH));

        // Two half views for children in different rooms; the first child's is on the left.
        leftView = new ManorRoomView { Visible = false };
        viewLayer.AddChild(leftView);
        leftView.Setup(sim, art, Vector2.Zero, new Vector2(BaseW * 0.5f - 4f, BaseH));
        secondView = new ManorRoomView { Visible = false };
        viewLayer.AddChild(secondView);
        secondView.Setup(sim, art, new Vector2(BaseW * 0.5f + 4f, 0), new Vector2(BaseW * 0.5f - 4f, BaseH));

        hudCanvas = new PaneCanvas { Size = new Vector2(BaseW, BaseH), MouseFilter = Control.MouseFilterEnum.Ignore };
        hudCanvas.OnDraw += DrawHud;
        viewLayer.AddChild(hudCanvas);
    }

    private void BuildPauseMenu()
    {
        pauseLayer = new CanvasLayer { Layer = 10, Visible = false };
        AddChild(pauseLayer);
        pauseLayer.AddChild(new ColorRect { Color = new Color(0.02f, 0.025f, 0.045f, 0.72f), AnchorRight = 1f, AnchorBottom = 1f });

        var center = new CenterContainer { AnchorRight = 1f, AnchorBottom = 1f, Theme = BuildMenuTheme() };
        pauseLayer.AddChild(center);

        var card = new PanelContainer { CustomMinimumSize = new Vector2(860, 0) };
        card.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.075f, 0.08f, 0.13f, 0.98f),
            BorderColor = new Color(0.86f, 0.76f, 0.44f, 1f),
            BorderWidthLeft = 2, BorderWidthRight = 2, BorderWidthTop = 2, BorderWidthBottom = 2,
            CornerRadiusTopLeft = 12, CornerRadiusTopRight = 12, CornerRadiusBottomLeft = 12, CornerRadiusBottomRight = 12,
            ContentMarginLeft = 44, ContentMarginRight = 44, ContentMarginTop = 26, ContentMarginBottom = 34
        });
        center.AddChild(card);

        var rootBox = new VBoxContainer();
        rootBox.AddThemeConstantOverride("separation", 10);
        card.AddChild(rootBox);

        pauseMainBox = new VBoxContainer();
        pauseMainBox.AddThemeConstantOverride("separation", 14);
        rootBox.AddChild(pauseMainBox);

        var title = new Label { Text = "Die Spukvilla", HorizontalAlignment = HorizontalAlignment.Center };
        title.AddThemeFontOverride("font", ManorUi.Title);
        title.AddThemeFontSizeOverride("font_size", 64);
        title.AddThemeColorOverride("font_color", ManorUi.Gold);
        pauseMainBox.AddChild(title);

        pauseMainBox.AddChild(MakeBigButton("Weiterspielen", () => SetPaused(false)));

        netMenuButton = MakeBigButton("Zu zweit über das Netzwerk", () =>
        {
            if (guestPlaying) StopGuest("");
            else ShowNetMenu();
        });
        pauseMainBox.AddChild(netMenuButton);
        pauseMainBox.AddChild(BuildTapButton());

        var actionRow = new HBoxContainer();
        actionRow.AddThemeConstantOverride("separation", 10);
        var bRestart = MakeBigButton("Nacht neu beginnen", () => StartNight(currentNightNumber, keepHints: false, goToExterior: false));
        bRestart.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        var bAlbum = MakeBigButton("Geister-Album", () => { SetPaused(false); OpenAlbum(); });
        bAlbum.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        actionRow.AddChild(bRestart);
        actionRow.AddChild(bAlbum);
        pauseMainBox.AddChild(actionRow);

        // Night selector (replay any unlocked night — Block B #7!)
        var nightHdr = new Label { Text = "Nacht aussuchen", HorizontalAlignment = HorizontalAlignment.Center };
        nightHdr.AddThemeFontSizeOverride("font_size", 23);
        pauseMainBox.AddChild(nightHdr);

        var nightRow = new HBoxContainer();
        nightRow.AddThemeConstantOverride("separation", 8);
        for (int i = 0; i < nightButtons.Length; i++)
        {
            int n = i + 1;
            var nb = new Button { Text = $"Nacht {n}", CustomMinimumSize = new Vector2(0, 56), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            nb.AddThemeFontSizeOverride("font_size", 21);
            nb.Pressed += () => StartNight(n, keepHints: false, goToExterior: false);
            nightButtons[i] = nb;
            nightRow.AddChild(nb);
        }
        pauseMainBox.AddChild(nightRow);
        hostOnlyMenu.AddRange([actionRow, nightHdr, nightRow]);
        RefreshNightButtons();

        leaveP2Btn = MakeBigButton("Spieler 2 hört auf (der Computer übernimmt)", () => { LeavePlayer2(); SetPaused(false); });
        leaveP2Btn.Visible = false;
        pauseMainBox.AddChild(leaveP2Btn);

        // 3 Volume Sliders: Sounds, Hintergrund, Musik (Block E #24)
        var volHdr = new Label { Text = "Lautstärke", HorizontalAlignment = HorizontalAlignment.Center };
        volHdr.AddThemeFontSizeOverride("font_size", 23);
        pauseMainBox.AddChild(volHdr);
        pauseMainBox.AddChild(MakeSlider("Geräusche", audio.Engine.MasterVolume, v =>
        {
            audio.Engine.MasterVolume = v;
            audio.Engine.GhostVolume = v;
            PersistSave();
        }));
        pauseMainBox.AddChild(MakeSlider("Haus und Wind", audio.Engine.RoomVolume, v =>
        {
            audio.Engine.RoomVolume = v;
            PersistSave();
        }));
        pauseMainBox.AddChild(MakeSlider("Musik", audio.Engine.MusicVolume, v =>
        {
            audio.Engine.MusicVolume = v;
            PersistSave();
        }));

        var bottomRow = new HBoxContainer();
        bottomRow.AddThemeConstantOverride("separation", 10);
        var bFs = MakeBigButton("Vollbild", ToggleFullscreen);
        bFs.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        var bHelp = MakeBigButton("Hilfe und Tasten", () => { SetPaused(false); OpenHelp(); });
        bHelp.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        var bQuit = MakeBigButton("Beenden", () => { pauseMainBox.Visible = false; quitConfirmBox.Visible = true; });
        bQuit.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        bottomRow.AddChild(bFs);
        bottomRow.AddChild(bHelp);
        bottomRow.AddChild(bQuit);
        pauseMainBox.AddChild(bottomRow);
        if (showDebug) // the old grey test rooms and the listening test are for grown-ups
            pauseMainBox.AddChild(MakeBigButton("Hörtest / Grautest", () => GetTree().ChangeSceneToFile("res://Scenes/VillaV2Main.tscn")));

        BuildNetMenu(rootBox);

        // Quit confirmation (Block G #31: Quitting always asks first!)
        quitConfirmBox = new VBoxContainer { Visible = false };
        quitConfirmBox.AddThemeConstantOverride("separation", 14);
        rootBox.AddChild(quitConfirmBox);

        var qLbl = new Label { Text = "Wirklich aufhören?", HorizontalAlignment = HorizontalAlignment.Center };
        qLbl.AddThemeFontSizeOverride("font_size", 34);
        quitConfirmBox.AddChild(qLbl);
        var qSub = new Label { Text = "Alles ist gespeichert, auch das Geister-Album.", HorizontalAlignment = HorizontalAlignment.Center };
        qSub.AddThemeFontSizeOverride("font_size", 22);
        quitConfirmBox.AddChild(qSub);
        quitConfirmBox.AddChild(MakeBigButton("Nein, weiterspielen", () => { quitConfirmBox.Visible = false; pauseMainBox.Visible = true; }));
        quitConfirmBox.AddChild(MakeBigButton("Ja, aufhören", () => { PersistSave(); GetTree().Quit(); }));
    }

    /// <summary>The witch is a surprise: nobody hears of a sixth night before the fifth ghost is caught.</summary>
    private int KnownNights => saveData.HighestUnlockedNight > 5 || currentNightNumber > 5 ? sim.Layout.Nights.Length : 5;

    private void RefreshNightButtons()
    {
        for (int i = 0; i < nightButtons.Length; i++)
        {
            if (nightButtons[i] == null) continue;
            int n = i + 1;
            bool unlocked = n <= Math.Max(1, saveData.HighestUnlockedNight);
            bool done = saveData.IsNightCompleted(n);
            nightButtons[i].Disabled = !unlocked;
            nightButtons[i].Visible = n <= KnownNights;
            nightButtons[i].Text = done ? $"Nacht {n} ✓" : $"Nacht {n}";
        }
    }

    private static Button MakeBigButton(string text, Action onClick)
    {
        var b = new Button { Text = text, CustomMinimumSize = new Vector2(0, 60) };
        b.AddThemeFontSizeOverride("font_size", 24);
        b.FocusMode = Control.FocusModeEnum.None; // Enter and the arrow keys belong to player 2
        b.Pressed += onClick;
        return b;
    }

    private static HBoxContainer MakeSlider(string label, double init, Action<double> onChanged)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 10);
        var l = new Label { Text = label, CustomMinimumSize = new Vector2(210, 0) };
        l.AddThemeFontSizeOverride("font_size", 22);
        var v = new Label { Text = $"{Math.Round(init * 100)}%", CustomMinimumSize = new Vector2(76, 0), HorizontalAlignment = HorizontalAlignment.Right };
        v.AddThemeFontSizeOverride("font_size", 21);
        var sl = new HSlider { MinValue = 0.0, MaxValue = 1.0, Step = 0.05, Value = init, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, CustomMinimumSize = new Vector2(0, 34), FocusMode = Control.FocusModeEnum.None };
        sl.ValueChanged += nv => { onChanged(nv); v.Text = $"{Math.Round(nv * 100)}%"; };
        row.AddChild(l); row.AddChild(sl); row.AddChild(v);
        return row;
    }

    private static Theme BuildMenuTheme()
    {
        StyleBoxFlat Box(Color fill, Color border)
        {
            var b = new StyleBoxFlat { BgColor = fill, BorderColor = border, ContentMarginLeft = 18, ContentMarginRight = 18, ContentMarginTop = 8, ContentMarginBottom = 8 };
            b.SetBorderWidthAll(2);
            b.SetCornerRadiusAll(12);
            return b;
        }
        var th = new Theme { DefaultFont = ManorUi.Body, DefaultFontSize = 22 };
        th.SetStylebox("normal", "Button", Box(new Color(0.17f, 0.17f, 0.25f), new Color(0.52f, 0.44f, 0.30f)));
        th.SetStylebox("hover", "Button", Box(new Color(0.30f, 0.25f, 0.20f), ManorUi.Gold));
        th.SetStylebox("pressed", "Button", Box(new Color(0.42f, 0.31f, 0.16f), ManorUi.Gold));
        th.SetStylebox("disabled", "Button", Box(new Color(0.11f, 0.11f, 0.15f), new Color(0.24f, 0.24f, 0.30f)));
        th.SetColor("font_color", "Button", ManorUi.Cream);
        th.SetColor("font_hover_color", "Button", Colors.White);
        th.SetColor("font_disabled_color", "Button", new Color(0.45f, 0.46f, 0.54f));
        th.SetColor("font_color", "Label", ManorUi.Cream);
        var rail = new StyleBoxFlat { BgColor = new Color(0.20f, 0.20f, 0.28f), ContentMarginTop = 7, ContentMarginBottom = 7 };
        rail.SetCornerRadiusAll(7);
        var fill = new StyleBoxFlat { BgColor = new Color(0.86f, 0.64f, 0.28f), ContentMarginTop = 7, ContentMarginBottom = 7 };
        fill.SetCornerRadiusAll(7);
        th.SetStylebox("slider", "HSlider", rail);
        th.SetStylebox("grabber_area", "HSlider", fill);
        th.SetStylebox("grabber_area_highlight", "HSlider", fill);
        return th;
    }

    private void LeavePlayer2()
    {
        // The input layer must forget the second player too, otherwise it would sign on again with the next step.
        inputLayer.LeavePlayer2();
        sim.LeavePlayer2();
    }

    private bool PageOpen => showTitle || showGreetingLetter || showHelp || showAlbum || showMap || (!inExterior && (GiftPage || VictoryPageOpen || LossPageOpen));
    private bool VictoryPageOpen => sim.Outcome == VillaRoundOutcome.Won && !victoryOverlayDismissed && outcomeAge > 2.8;
    private bool LossPageOpen => sim.Outcome == VillaRoundOutcome.Lost && outcomeAge > 1.2;
    private double outcomeAge;
    private int lastPageNumber;
    private int OpenPageNumber => showGreetingLetter ? 1 : showHelp ? 2 : showAlbum ? 3 : showMap ? 4 : inExterior ? 0 : GiftPage ? 5 : VictoryPageOpen ? 6 : LossPageOpen ? 7 : 0;

    private void OpenAlbum() { showAlbum = true; showMap = showHelp = false; overlayAge = 0; UpdateMusicTrack(); }
    private void OpenHelp() { showHelp = true; showMap = showAlbum = false; overlayAge = 0; helpSeen = true; }

    private void EnterVilla()
    {
        inExterior = false;
        nightCardAge = 0;
        sim.Player1.RoomFadeTimer = 0.35;
        sim.RecomputeVisibility();
        UpdateMusicTrack();
        // The very first time, four pictures explain how a ghost is caught.
        if (!helpSeen && !saveData.IsNightCompleted(1) && !IsScripted && netHost == null) OpenHelp();
    }

    private bool IsScripted => smokeTest || captureDir != null || recordDir != null;

    private void SetPaused(bool value)
    {
        paused = value;
        pauseLayer.Visible = paused;
        pauseMainBox.Visible = true;
        quitConfirmBox.Visible = false;
        leaveP2Btn.Visible = sim.Player2Active && !sim.RemoteSecondPlayer && !guestPlaying;
        netBox.Visible = false;
        if (netGuest == null || guestPlaying) { netFinder?.Dispose(); netFinder = null; }
        else CancelJoining();
        netMenuButton.Text = guestPlaying ? "Netzwerkspiel verlassen" : "Zu zweit über das Netzwerk";
        foreach (var c in hostOnlyMenu) c.Visible = !guestPlaying;
        RefreshNightButtons();
        UpdateMusicTrack();
        if (paused) inputLayer.ClearLatches();
    }

    private void StartNight(int nightNumber, bool keepHints, bool goToExterior)
    {
        currentNightNumber = Math.Clamp(nightNumber, 1, sim.Layout.Nights.Length);
        round++;
        if (!keepHints) currentSeed = (currentSeed + 17) & 0x7FFF;
        sim.Reset(currentSeed, nightNumber: currentNightNumber, keepExtraHints: keepHints);
        sim.ApplySaveData(saveData);
        SyncObservedSaveState();
        victoryOverlayDismissed = false;
        tap.Reset();
        exteriorGoal = double.NaN;
        if (goToExterior)
        {
            exterior.Reset(currentSeed);
            inExterior = true;
            showTitle = false;
            showGreetingLetter = false;
        }
        else
        {
            inExterior = false;
            showTitle = showGreetingLetter = false;
            nightCardAge = 0;
            sim.Player1.RoomFadeTimer = 0.30;
            sim.RecomputeVisibility();
        }
        showMap = false;
        showAlbum = false;
        showHelp = false;
        audio.ResetAudio(currentSeed);
        UpdateMusicTrack();
        inputLayer.ClearLatches(); // a second player stays signed on from night to night
        outcomeAge = 0;
        restartHold = 0;
        mainView.ResetEffects(); leftView.ResetEffects(); secondView.ResetEffects();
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

    public override void _Notification(int what)
    {
        // Somebody clicked beside the window or Windows opened a dialog: wait for them.
        // With a second PC nothing pauses by itself: somebody else is playing.
        if (what == NotificationWMWindowFocusOut && !IsScripted && pauseLayer != null && !inExterior && !paused && !PageOpen && LocalPlayer == 0)
            SetPaused(true);
    }

    public override void _Input(InputEvent @event)
    {
        if (IsScripted) return;

        var key = @event is InputEventKey { Pressed: true, Echo: false } k ? k.Keycode : Key.None;
        bool click = @event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left };
        bool next = overlayAge > 0.35 && (click || key is Key.Space or Key.Enter or Key.KpEnter or Key.E);
        bool close = next || key == Key.Escape;

        // While the address is typed, keys belong to the text field.
        if (netAddress != null && IsInstanceValid(netAddress) && netAddress.IsVisibleInTree() && netAddress.HasFocus() && key != Key.Escape) return;

        var at = @event is InputEventMouseButton mouseButton ? mouseButton.Position : Vector2.Zero;
        if (!paused && PageOpen && key != Key.F11)
        {
            // the title's menu line can be clicked; on the house plan a click on a room sends the figure there
            if (click && showTitle && TitleMenuLine.HasPoint(at)) { SetPaused(true); return; }
            if (click && TapMode && showMap && next) TapOnPlan(at);
            if (guestPlaying) HandleGuestPage(key, next, close);
            else HandlePageInput(key, next, close);
            if (@event is not InputEventMouseMotion) return;
        }

        if (!inExterior && !paused)
        {
            if (key == Key.Tab) { showMap = true; overlayAge = 0; return; }
            if (key == Key.B) { OpenAlbum(); return; }
            if (key == Key.H) { OpenHelp(); return; }
            if (key == Key.Backspace && sim.Player2Active && !sim.RemoteSecondPlayer && !guestPlaying) { LeavePlayer2(); return; }
            if (key is Key.Space or Key.E or Key.Enter) nightCardAge = Math.Max(nightCardAge, 4.6);
        }

        if (TapMode && !paused && !PageOpen) HandleTap(@event);
        inputLayer.HandleEvent(@event);
        if (inputLayer.FullscreenRequested) { inputLayer.FullscreenRequested = false; ToggleFullscreen(); }
        if (inputLayer.PauseRequested) { inputLayer.PauseRequested = false; SetPaused(!paused); }
        inputLayer.RestartRequested = false; // see restartHold
        if (inputLayer.DebugToggleRequested) { inputLayer.DebugToggleRequested = false; showDebug = !showDebug; }
    }

    private void HandlePageInput(Key key, bool next, bool close)
    {
        if (showTitle)
        {
            if (key == Key.Escape) { SetPaused(true); return; }
            if (!next) return;
            showTitle = false;
            showGreetingLetter = true;
            overlayAge = 0;
        }
        else if (showGreetingLetter) { if (close) showGreetingLetter = false; }
        else if (showHelp) { if (close || key == Key.H) showHelp = false; }
        else if (showMap) { if (close || key == Key.Tab) showMap = false; }
        else if (showAlbum) { if (close || key == Key.B) { showAlbum = false; UpdateMusicTrack(); } }
        else if (sim.GiftLetterRequested) { if (close) sim.GiftLetterRequested = false; }
        else if (VictoryPageOpen)
        {
            if (key == Key.Escape) { SetPaused(true); return; }
            if (!next || outcomeAge < 3.4) return;
            if (currentNightNumber < sim.Layout.Nights.Length) StartNight(currentNightNumber + 1, keepHints: false, goToExterior: false);
            else { victoryOverlayDismissed = true; sim.BeginCelebration(); }
        }
        else if (LossPageOpen)
        {
            if (key == Key.Escape) { SetPaused(true); return; }
            if ((next && outcomeAge > 1.8) || key == Key.R) StartNight(currentNightNumber, keepHints: true, goToExterior: false);
        }
        inputLayer.ClearLatches();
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

        if (netBot || netShotDir != null) StepNetRun(delta);
        sim.TapWords = TapMode;
        if (!guestPlaying) sim.GentleRope = TapMode; // the guest gets the host's rules with the picture
        if (PageOpen || paused) tap.Reset();
        PollHost();
        PollJoining();
        UpdateNetMenu();
        if (guestPlaying) { ProcessGuest(delta); return; }

        if (smokeTest) { RunSmokeTest(); return; }
        if (captureDir != null) { StepCaptureMode(); return; }
        if (recordDir != null) { StepRecordMode(); RedrawAll(0.05); return; }

        uiTime += delta;
        overlayAge += delta;
        // With a guest, map, album and help do not stop the other one's game.
        bool halt = paused || (netHost is { HasGuest: true } ? showTitle || showGreetingLetter || (!inExterior && (GiftPage || VictoryPageOpen || LossPageOpen)) : PageOpen);
        if (!inExterior && !paused)
        {
            if (!PageOpen) nightCardAge += delta;
            if (sim.Outcome != VillaRoundOutcome.InProgress) outcomeAge += delta;
        }
        UpdateMusicTrack();
        if (halt) audio.Engine.Hold();
        int page = OpenPageNumber;
        if (page != lastPageNumber && !showTitle) audio.Engine.PlayPageTurn();
        lastPageNumber = page;

        if (inputLayer.HasMouseMoved)
        {
            if (inExterior) mouseWorld = VillaExteriorRenderer.ToWorld(inputLayer.MouseScreenPos);
            else
            {
                var view = sim.IsSplitScreen ? leftView : mainView;
                mouseWorld = view.ScreenToRoom(inputLayer.MouseScreenPos - view.Position);
            }
        }

        // R begins the night again, but only when it is held for a second.
        bool holdR = !inExterior && !halt && sim.Outcome == VillaRoundOutcome.InProgress && Input.IsKeyPressed(Key.R);
        restartHold = holdR ? restartHold + delta : 0;
        if (restartHold > 1.1) StartNight(currentNightNumber, keepHints: false, goToExterior: false);

        if (sim.Player2Active && !sim.RemoteSecondPlayer && !sim.FreeRoam && sim.Player2.IdleTimer > 60.0) LeavePlayer2();

        // The system pointer would hide the lantern's aiming ring.
        var mouse = paused || TapMode || (PageOpen && !inExterior) ? Input.MouseModeEnum.Visible : Input.MouseModeEnum.Hidden;
        if (Input.MouseMode != mouse) Input.MouseMode = mouse;

        if (!halt || (inExterior && showTitle && !paused))
        {
            double clamped = Math.Clamp(delta, 0.0, 0.1);
            accumulator += clamped;
            double fixedDt = sim.Settings.FixedDt;
            int safety = 0;
            while (accumulator >= fixedDt && safety < 8)
            {
                var frameInput = inputLayer.ConsumeFixedStepInput(mouseWorld.X, mouseWorld.Y);
                if (TapMode) frameInput = WithTaps(frameInput);
                if (showTitle) frameInput = default; // snow falls and the window glows behind the title
                if (inExterior)
                {
                    exterior.StepFixed(frameInput);
                    UpdateMusicTrack();
                    audio.StepSimulationAudio(exterior.BuildSoundFrameState());
                    if (exterior.EnteredVilla) { EnterVilla(); accumulator = 0; break; }
                }
                else
                {
                    sim.StepFixed(netBot ? WithGuest(BotPlays(100.0)) : WithGuest(frameInput), computeRenderVisibility: false);
                    CheckSaveProgressTriggers();
                    UpdateMusicTrack();
                    audio.StepSimulationAudio(sim.BuildSoundFrameState());
                    netHost?.AddEvents(sim.TickAudioEvents, Now);
                    netHost?.SendSnapshot(sim, HostView(halted: false), Now);
                }
                accumulator -= fixedDt;
                safety++;
            }
            if (!inExterior) sim.RecomputeVisibility();
            interpAlpha = Math.Clamp(accumulator / fixedDt, 0.0, 1.0);
        }
        else SendWhileHalted(delta);

        RedrawAll(halt ? 0.0 : Math.Clamp(delta, 0.0, 0.1));
    }

    /// <summary>Shows the outside, one room, or two half views, and moves their effects on by <paramref name="dt"/>.</summary>
    private void RedrawAll(double dt)
    {
        bool split = !inExterior && sim.IsSplitScreen;
        exteriorCanvas.Visible = inExterior;
        mainView.Visible = !inExterior && !split;
        leftView.Visible = secondView.Visible = split;
        bool hints = !paused && !PageOpen;
        mainView.ShowHints = leftView.ShowHints = secondView.ShowHints = hints;
        if (inExterior) exteriorCanvas.QueueRedraw();
        else
        {
            mainView.LocalPlayer = leftView.LocalPlayer = secondView.LocalPlayer = LocalPlayer;
            mainView.Frame(LocalChild, dt, interpAlpha);
            leftView.Frame(sim.Player1, dt, interpAlpha);
            secondView.Frame(sim.Player2, dt, interpAlpha);
        }
        hudCanvas.QueueRedraw();
    }

    private sealed partial class PaneCanvas : Control
    {
        public event Action<CanvasItem>? OnDraw;
        public override void _Draw() => OnDraw?.Invoke(this);
    }
}
