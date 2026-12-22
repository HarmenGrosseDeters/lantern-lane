using Godot;
using LanternLane.Vigil.Core.Combat;
using LanternLane.Vigil.Core.World;

namespace LanternLane.Vigil.Godot;

public enum GameScreenMode
{
    Title,
    Playing,
    Paused,
    ConfirmRestart,
    Settings,
    Ending
}

public sealed record EndingSummary(
    string LevelId,
    string LevelTitle,
    string Epilogue,
    double ElapsedSec,
    int GhostsBanished,
    int TotalGhosts,
    int PerfectParries,
    int RelicsCollected,
    int TotalRelics,
    DifficultyPreset Difficulty,
    bool WinSaved);

/// <summary>
/// Full game frame UI layer providing the Title Screen, Pause Menu (Esc),
/// "Really restart?" confirmation modal (R), Settings (volumes, fullscreen, remappable keys),
/// and the Real Ending Screen after defeating the boss or reaching a level exit.
/// </summary>
public partial class VigilFrameUi : CanvasLayer
{
    public event Action? ContinueRequested;
    public event Action<string>? StartNewLevelRequested;
    public event Action? ResumeRequested;
    public event Action? OpenSettingsRequested;
    public event Action? CloseSettingsRequested;
    public event Action? RequestRestartConfirm;
    public event Action? ConfirmRestartYes;
    public event Action? ConfirmRestartNo;
    public event Action? ReturnToTitleRequested;
    public event Action? ContinueExploringRequested;
    public event Action? QuitRequested;
    public event Action? SettingsChanged;
    public event Action? PreviewSoundRequested;

    public GameScreenMode Mode { get; private set; } = GameScreenMode.Title;
    public bool IsCapturingKey => capturingActionId != null;

    private VigilSettings settings = new();
    private string? capturingActionId;

    private ColorRect backdrop = null!;
    private CenterContainer center = null!;

    // Panels
    private PanelContainer titlePanel = null!;
    private Label titleSaveStatusLabel = null!;
    private Button continueBtn = null!;

    private PanelContainer pausePanel = null!;
    private Label pauseSubtitleLabel = null!;

    private PanelContainer confirmPanel = null!;
    private Label confirmBodyLabel = null!;

    private PanelContainer settingsPanel = null!;
    private HSlider masterSlider = null!;
    private HSlider sfxSlider = null!;
    private HSlider ambSlider = null!;
    private Label masterValueLabel = null!;
    private Label sfxValueLabel = null!;
    private Label ambValueLabel = null!;
    private CheckButton fullscreenCheck = null!;
    private readonly Dictionary<string, Button> keyButtons = new(StringComparer.OrdinalIgnoreCase);
    private Label keyCaptureHintLabel = null!;
    private bool suppressSettingSignals;

    private PanelContainer endingPanel = null!;
    private Label endingLevelLabel = null!;
    private Label endingEpilogueLabel = null!;
    private Label endingStatsLeftLabel = null!;
    private Label endingStatsRightLabel = null!;
    private Button endingNextRoomBtn = null!;
    private string endingNextRoomId = "crypt_trial";

    public override void _Ready()
    {
        Layer = 20;

        backdrop = new ColorRect
        {
            Color = new Color(0.02f, 0.03f, 0.06f, 0.72f),
            MouseFilter = Control.MouseFilterEnum.Stop
        };
        backdrop.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(backdrop);

        center = new CenterContainer
        {
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(center);

        BuildTitlePanel();
        BuildPausePanel();
        BuildConfirmRestartPanel();
        BuildSettingsPanel();
        BuildEndingPanel();

        SetMode(GameScreenMode.Title);
    }

    public void BindSettings(VigilSettings activeSettings)
    {
        settings = activeSettings;
        RefreshSettingsControls();
    }

    public void UpdateTitleSaveSummary(VigilSaveData? save)
    {
        if (save == null)
        {
            continueBtn.Visible = false;
            titleSaveStatusLabel.Text = "Kein gespeicherter Spielstand vorhanden";
            titleSaveStatusLabel.AddThemeColorOverride("font_color", new Color(0.64f, 0.70f, 0.80f));
            return;
        }

        continueBtn.Visible = true;
        string levelName = save.LevelId switch
        {
            "crypt_trial" => "Das Beinhaus",
            _ => "Die Alte Kapelle"
        };
        bool won = save.VictoryAchieved || save.BossDefeated || save.CompletedLevelIds.Count > 0;
        string badge = won ? "✦ Sieg gespeichert" : "Fortschritt aktiv";
        int mins = (int)(save.SimTimeSec / 60.0);
        int secs = (int)(save.SimTimeSec % 60.0);
        titleSaveStatusLabel.Text = $"Spielstand: {levelName} · {badge} ({mins:D2}:{secs:D2})";
        titleSaveStatusLabel.AddThemeColorOverride("font_color",
            won ? new Color(1.0f, 0.88f, 0.44f) : new Color(0.62f, 0.90f, 0.96f));
    }

    public void UpdatePauseContext(string levelTitle, string roomTitle)
    {
        pauseSubtitleLabel.Text = $"{levelTitle}  ·  {roomTitle}";
    }

    public void UpdateConfirmContext(string levelTitle, bool resetSave)
    {
        confirmBodyLabel.Text = resetSave
            ? $"Soll „{levelTitle}“ komplett neu begonnen werden? Der gespeicherte Fortschritt wird zurückgesetzt."
            : $"Möchtest du „{levelTitle}“ wirklich neu starten? Fortschritt seit dem letzten Schrein geht verloren.";
    }

    public void UpdateEnding(EndingSummary summary)
    {
        endingLevelLabel.Text = summary.LevelTitle;
        endingEpilogueLabel.Text = summary.Epilogue;

        int mins = (int)(summary.ElapsedSec / 60.0);
        int secs = (int)(summary.ElapsedSec % 60.0);
        string diff = summary.Difficulty == DifficultyPreset.Generous ? "Großzügig (240 ms)" : "Standard (170 ms)";

        endingStatsLeftLabel.Text =
            $"Schauplatz: {summary.LevelTitle}\n" +
            $"Spielzeit: {mins:D2}:{secs:D2}\n" +
            $"Schwierigkeit: {diff}\n" +
            $"Spielstand: {(summary.WinSaved ? "✓ Sieg gespeichert" : "Übungslauf")}";

        endingStatsRightLabel.Text =
            $"Gebannte Geister: {summary.GhostsBanished} / {summary.TotalGhosts}\n" +
            $"Perfekte Parries: {summary.PerfectParries}\n" +
            $"Relikte gefunden: {summary.RelicsCollected} / {summary.TotalRelics}\n" +
            $"Status: Befreit";

        if (summary.LevelId.Equals("chapel", StringComparison.OrdinalIgnoreCase))
        {
            endingNextRoomId = "crypt_trial";
            endingNextRoomBtn.Text = "Weiter zum Testraum: Das Beinhaus";
        }
        else
        {
            endingNextRoomId = "chapel";
            endingNextRoomBtn.Text = "Die Alte Kapelle spielen";
        }
    }

    public void SetMode(GameScreenMode mode)
    {
        Mode = mode;
        capturingActionId = null;
        keyCaptureHintLabel.Text = "Klicke auf eine Taste, um sie neu zu belegen.";

        bool showOverlay = mode != GameScreenMode.Playing;
        Visible = showOverlay;
        backdrop.Visible = showOverlay;
        backdrop.Color = mode == GameScreenMode.Ending
            ? new Color(0.02f, 0.03f, 0.07f, 0.80f)
            : new Color(0.02f, 0.03f, 0.06f, 0.70f);

        titlePanel.Visible = mode == GameScreenMode.Title;
        pausePanel.Visible = mode == GameScreenMode.Paused;
        confirmPanel.Visible = mode == GameScreenMode.ConfirmRestart;
        settingsPanel.Visible = mode == GameScreenMode.Settings;
        endingPanel.Visible = mode == GameScreenMode.Ending;

        if (mode == GameScreenMode.Settings)
            RefreshSettingsControls();
    }

    public bool TryHandleKeyCapture(InputEvent @event)
    {
        if (Mode != GameScreenMode.Settings || capturingActionId == null) return false;
        if (@event is not InputEventKey ke || !ke.Pressed || ke.Echo) return false;

        if (ke.Keycode == Key.Escape)
        {
            capturingActionId = null;
            RefreshSettingsControls();
            keyCaptureHintLabel.Text = "Belegung abgebrochen.";
            return true;
        }

        if (ke.Keycode != Key.None)
        {
            settings.SetKey(capturingActionId, ke.Keycode);
            settings.Save();
            capturingActionId = null;
            RefreshSettingsControls();
            keyCaptureHintLabel.Text = $"Taste gespeichert: [{OS.GetKeycodeString(ke.Keycode)}]";
            SettingsChanged?.Invoke();
            return true;
        }
        return false;
    }

    private void BuildTitlePanel()
    {
        titlePanel = CreateCardPanel(minWidth: 540, borderColor: new Color(0.94f, 0.78f, 0.36f, 0.90f));
        var box = new VBoxContainer { CustomMinimumSize = new Vector2(480, 0) };
        box.AddThemeConstantOverride("separation", 12);
        titlePanel.AddChild(box);

        var eyebrow = CreateLabel("✦   POLYGONGESTÜTZTE GEISTERJAGD   ✦", 12, new Color(0.54f, 0.86f, 0.94f), HorizontalAlignment.Center);
        box.AddChild(eyebrow);

        var title = CreateLabel("LANTERN LANE — VIGIL", 30, new Color(1.0f, 0.90f, 0.56f), HorizontalAlignment.Center);
        box.AddChild(title);

        var subtitle = CreateLabel("Top-Down Soulslite · Parieren, Laternenlicht & spärliche Fallen", 14, new Color(0.80f, 0.84f, 0.92f), HorizontalAlignment.Center);
        box.AddChild(subtitle);

        box.AddChild(CreateDivider());

        titleSaveStatusLabel = CreateLabel("Kein gespeicherter Spielstand vorhanden", 13, new Color(0.64f, 0.70f, 0.80f), HorizontalAlignment.Center);
        box.AddChild(titleSaveStatusLabel);

        continueBtn = CreateMenuButton("Fortsetzen", primary: true);
        continueBtn.Pressed += () => ContinueRequested?.Invoke();
        box.AddChild(continueBtn);

        var newChapelBtn = CreateMenuButton("Neues Spiel — Die Alte Kapelle", primary: true);
        newChapelBtn.Pressed += () => StartNewLevelRequested?.Invoke("chapel");
        box.AddChild(newChapelBtn);

        var testRoomBtn = CreateMenuButton("Testraum — Das Beinhaus (2–3 Min)", accentTeal: true);
        testRoomBtn.Pressed += () => StartNewLevelRequested?.Invoke("crypt_trial");
        box.AddChild(testRoomBtn);

        var settingsBtn = CreateMenuButton("Einstellungen");
        settingsBtn.Pressed += () => OpenSettingsRequested?.Invoke();
        box.AddChild(settingsBtn);

        var quitBtn = CreateMenuButton("Beenden", danger: true);
        quitBtn.Pressed += () => QuitRequested?.Invoke();
        box.AddChild(quitBtn);

        box.AddChild(CreateDivider());
        box.AddChild(CreateLabel("[Esc] Pause  ·  [R] Neustart-Bestätigung  ·  [H] Steuerung", 12, new Color(0.62f, 0.68f, 0.78f), HorizontalAlignment.Center));

        center.AddChild(titlePanel);
    }

    private void BuildPausePanel()
    {
        pausePanel = CreateCardPanel(minWidth: 420, borderColor: new Color(0.70f, 0.80f, 0.94f, 0.85f));
        var box = new VBoxContainer { CustomMinimumSize = new Vector2(360, 0) };
        box.AddThemeConstantOverride("separation", 11);
        pausePanel.AddChild(box);

        box.AddChild(CreateLabel("PAUSE", 26, new Color(1.0f, 0.90f, 0.56f), HorizontalAlignment.Center));
        pauseSubtitleLabel = CreateLabel("Die Alte Kapelle", 13, new Color(0.68f, 0.84f, 0.94f), HorizontalAlignment.Center);
        box.AddChild(pauseSubtitleLabel);
        box.AddChild(CreateDivider());

        var resumeBtn = CreateMenuButton("Fortsetzen  [Esc]", primary: true);
        resumeBtn.Pressed += () => ResumeRequested?.Invoke();
        box.AddChild(resumeBtn);

        var settingsBtn = CreateMenuButton("Einstellungen");
        settingsBtn.Pressed += () => OpenSettingsRequested?.Invoke();
        box.AddChild(settingsBtn);

        var restartBtn = CreateMenuButton("Neu starten  [R]");
        restartBtn.Pressed += () => RequestRestartConfirm?.Invoke();
        box.AddChild(restartBtn);

        var titleBtn = CreateMenuButton("Zum Titelbildschirm");
        titleBtn.Pressed += () => ReturnToTitleRequested?.Invoke();
        box.AddChild(titleBtn);

        var quitBtn = CreateMenuButton("Beenden", danger: true);
        quitBtn.Pressed += () => QuitRequested?.Invoke();
        box.AddChild(quitBtn);

        center.AddChild(pausePanel);
    }

    private void BuildConfirmRestartPanel()
    {
        confirmPanel = CreateCardPanel(minWidth: 480, borderColor: new Color(0.92f, 0.42f, 0.36f, 0.92f));
        var box = new VBoxContainer { CustomMinimumSize = new Vector2(420, 0) };
        box.AddThemeConstantOverride("separation", 14);
        confirmPanel.AddChild(box);

        box.AddChild(CreateLabel("WIRKLICH NEU STARTEN?", 24, new Color(1.0f, 0.72f, 0.56f), HorizontalAlignment.Center));
        box.AddChild(CreateDivider());

        confirmBodyLabel = CreateLabel(
            "Möchtest du den aktuellen Raum wirklich neu starten?",
            14, new Color(0.90f, 0.90f, 0.92f), HorizontalAlignment.Center);
        confirmBodyLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        box.AddChild(confirmBodyLabel);

        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 12);
        row.Alignment = BoxContainer.AlignmentMode.Center;

        var yesBtn = CreateMenuButton("Ja, neu starten  [Enter]", danger: true);
        yesBtn.CustomMinimumSize = new Vector2(198, 40);
        yesBtn.Pressed += () => ConfirmRestartYes?.Invoke();
        row.AddChild(yesBtn);

        var noBtn = CreateMenuButton("Abbrechen  [Esc]", primary: true);
        noBtn.CustomMinimumSize = new Vector2(198, 40);
        noBtn.Pressed += () => ConfirmRestartNo?.Invoke();
        row.AddChild(noBtn);

        box.AddChild(row);
        center.AddChild(confirmPanel);
    }

    private void BuildSettingsPanel()
    {
        settingsPanel = CreateCardPanel(minWidth: 820, borderColor: new Color(0.92f, 0.78f, 0.40f, 0.88f));
        var root = new VBoxContainer { CustomMinimumSize = new Vector2(760, 0) };
        root.AddThemeConstantOverride("separation", 12);
        settingsPanel.AddChild(root);

        root.AddChild(CreateLabel("EINSTELLUNGEN", 24, new Color(1.0f, 0.90f, 0.56f), HorizontalAlignment.Center));
        root.AddChild(CreateDivider());

        var cols = new HBoxContainer();
        cols.AddThemeConstantOverride("separation", 26);
        root.AddChild(cols);

        // Left Column: Audio & Display
        var leftCol = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(310, 0) };
        leftCol.AddThemeConstantOverride("separation", 10);
        cols.AddChild(leftCol);

        leftCol.AddChild(CreateLabel("AUDIO & ANZEIGE", 14, new Color(0.56f, 0.88f, 0.96f), HorizontalAlignment.Left));

        (masterSlider, masterValueLabel) = AddVolumeRow(leftCol, "Gesamtlautstärke", v =>
        {
            if (suppressSettingSignals) return;
            settings.MasterVolume = v;
            masterValueLabel.Text = $"{(int)MathF.Round(v * 100f)}%";
            settings.Save();
            SettingsChanged?.Invoke();
        });
        (sfxSlider, sfxValueLabel) = AddVolumeRow(leftCol, "Effekte (SFX)", v =>
        {
            if (suppressSettingSignals) return;
            settings.SfxVolume = v;
            sfxValueLabel.Text = $"{(int)MathF.Round(v * 100f)}%";
            settings.Save();
            SettingsChanged?.Invoke();
        });
        (ambSlider, ambValueLabel) = AddVolumeRow(leftCol, "Atmosphäre & Flüstern", v =>
        {
            if (suppressSettingSignals) return;
            settings.AmbienceVolume = v;
            ambValueLabel.Text = $"{(int)MathF.Round(v * 100f)}%";
            settings.Save();
            SettingsChanged?.Invoke();
        });

        var testAudioBtn = CreateMenuButton("Testklang abspielen (Mehrstimmig)", accentTeal: true);
        testAudioBtn.CustomMinimumSize = new Vector2(0, 34);
        testAudioBtn.Pressed += () => PreviewSoundRequested?.Invoke();
        leftCol.AddChild(testAudioBtn);

        leftCol.AddChild(CreateDivider());

        fullscreenCheck = new CheckButton
        {
            Text = "Vollbildmodus",
            CustomMinimumSize = new Vector2(0, 34)
        };
        fullscreenCheck.AddThemeFontSizeOverride("font_size", 14);
        fullscreenCheck.AddThemeColorOverride("font_color", new Color(0.95f, 0.92f, 0.86f));
        fullscreenCheck.Toggled += pressed =>
        {
            if (suppressSettingSignals) return;
            settings.Fullscreen = pressed;
            settings.Save();
            SettingsChanged?.Invoke();
        };
        leftCol.AddChild(fullscreenCheck);

        var audioNote = CreateLabel(
            "Hinweis: Maus (LMB/RMB) und Gamepad bleiben zusätzlich aktiv.",
            12, new Color(0.65f, 0.72f, 0.82f), HorizontalAlignment.Left);
        audioNote.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        leftCol.AddChild(audioNote);

        // Right Column: Keybindings (2 compact sub-columns x 6 rows = fits cleanly without scrolling!)
        var rightCol = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(420, 0) };
        rightCol.AddThemeConstantOverride("separation", 8);
        cols.AddChild(rightCol);

        rightCol.AddChild(CreateLabel("TASTENBELEGUNG", 14, new Color(0.56f, 0.88f, 0.96f), HorizontalAlignment.Left));

        var grid = new GridContainer { Columns = 2 };
        grid.AddThemeConstantOverride("h_separation", 14);
        grid.AddThemeConstantOverride("v_separation", 6);
        rightCol.AddChild(grid);

        foreach (var (actionId, label, _) in VigilSettings.BindableActions)
        {
            var row = new HBoxContainer { CustomMinimumSize = new Vector2(204, 30) };
            row.AddThemeConstantOverride("separation", 6);

            var lbl = CreateLabel(label, 12, new Color(0.88f, 0.90f, 0.94f), HorizontalAlignment.Left);
            lbl.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            row.AddChild(lbl);

            string capturedId = actionId;
            var btn = CreateMenuButton("?", compact: true);
            btn.CustomMinimumSize = new Vector2(82, 28);
            btn.Pressed += () =>
            {
                capturingActionId = capturedId;
                RefreshSettingsControls();
                keyCaptureHintLabel.Text = $"Neue Taste für „{label}“ drücken (Esc = Abbruch)...";
            };
            keyButtons[actionId] = btn;
            row.AddChild(btn);

            grid.AddChild(row);
        }

        keyCaptureHintLabel = CreateLabel("Klicke auf eine Taste, um sie neu zu belegen.", 12, new Color(0.96f, 0.84f, 0.44f), HorizontalAlignment.Left);
        rightCol.AddChild(keyCaptureHintLabel);

        root.AddChild(CreateDivider());

        var footer = new HBoxContainer();
        footer.AddThemeConstantOverride("separation", 12);
        footer.Alignment = BoxContainer.AlignmentMode.End;

        var resetBtn = CreateMenuButton("Standard wiederherstellen");
        resetBtn.CustomMinimumSize = new Vector2(220, 38);
        resetBtn.Pressed += () =>
        {
            capturingActionId = null;
            settings.ResetDefaults();
            settings.Save();
            RefreshSettingsControls();
            keyCaptureHintLabel.Text = "Standardeinstellungen wiederhergestellt.";
            SettingsChanged?.Invoke();
        };
        footer.AddChild(resetBtn);

        var backBtn = CreateMenuButton("Speichern & Zurück  [Esc]", primary: true);
        backBtn.CustomMinimumSize = new Vector2(220, 38);
        backBtn.Pressed += () => CloseSettingsRequested?.Invoke();
        footer.AddChild(backBtn);

        root.AddChild(footer);
        center.AddChild(settingsPanel);
    }

    private void BuildEndingPanel()
    {
        endingPanel = CreateCardPanel(minWidth: 660, borderColor: new Color(1.0f, 0.84f, 0.36f, 0.95f));
        var box = new VBoxContainer { CustomMinimumSize = new Vector2(600, 0) };
        box.AddThemeConstantOverride("separation", 12);
        endingPanel.AddChild(box);

        box.AddChild(CreateLabel("✦   VIGIL VOLLENDET   ✦", 28, new Color(1.0f, 0.90f, 0.50f), HorizontalAlignment.Center));
        endingLevelLabel = CreateLabel("Die Alte Kapelle", 16, new Color(0.64f, 0.90f, 0.98f), HorizontalAlignment.Center);
        box.AddChild(endingLevelLabel);
        box.AddChild(CreateDivider());

        endingEpilogueLabel = CreateLabel("", 14, new Color(0.93f, 0.91f, 0.86f), HorizontalAlignment.Center);
        endingEpilogueLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        box.AddChild(endingEpilogueLabel);

        var statsPanel = CreateCardPanel(minWidth: 0, borderColor: new Color(0.45f, 0.52f, 0.66f, 0.65f), innerBg: new Color(0.04f, 0.05f, 0.09f, 0.90f), pad: 14);
        var statsRow = new HBoxContainer();
        statsRow.AddThemeConstantOverride("separation", 24);
        endingStatsLeftLabel = CreateLabel("", 13, new Color(0.86f, 0.90f, 0.95f), HorizontalAlignment.Left);
        endingStatsLeftLabel.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        endingStatsRightLabel = CreateLabel("", 13, new Color(0.98f, 0.86f, 0.48f), HorizontalAlignment.Left);
        endingStatsRightLabel.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        statsRow.AddChild(endingStatsLeftLabel);
        statsRow.AddChild(endingStatsRightLabel);
        statsPanel.AddChild(statsRow);
        box.AddChild(statsPanel);

        var actions = new HBoxContainer();
        actions.AddThemeConstantOverride("separation", 10);
        actions.Alignment = BoxContainer.AlignmentMode.Center;

        endingNextRoomBtn = CreateMenuButton("Weiter zum Testraum: Das Beinhaus", primary: true);
        endingNextRoomBtn.CustomMinimumSize = new Vector2(250, 40);
        endingNextRoomBtn.Pressed += () => StartNewLevelRequested?.Invoke(endingNextRoomId);
        actions.AddChild(endingNextRoomBtn);

        var exploreBtn = CreateMenuButton("Weiter erkunden", accentTeal: true);
        exploreBtn.CustomMinimumSize = new Vector2(160, 40);
        exploreBtn.Pressed += () => ContinueExploringRequested?.Invoke();
        actions.AddChild(exploreBtn);

        var titleBtn = CreateMenuButton("Titelbildschirm");
        titleBtn.CustomMinimumSize = new Vector2(150, 40);
        titleBtn.Pressed += () => ReturnToTitleRequested?.Invoke();
        actions.AddChild(titleBtn);

        box.AddChild(actions);
        center.AddChild(endingPanel);
    }

    private void RefreshSettingsControls()
    {
        if (masterSlider == null) return;
        suppressSettingSignals = true;
        masterSlider.Value = settings.MasterVolume;
        sfxSlider.Value = settings.SfxVolume;
        ambSlider.Value = settings.AmbienceVolume;
        masterValueLabel.Text = $"{(int)MathF.Round(settings.MasterVolume * 100f)}%";
        sfxValueLabel.Text = $"{(int)MathF.Round(settings.SfxVolume * 100f)}%";
        ambValueLabel.Text = $"{(int)MathF.Round(settings.AmbienceVolume * 100f)}%";
        fullscreenCheck.ButtonPressed = settings.Fullscreen;

        foreach (var (actionId, btn) in keyButtons)
        {
            btn.Text = capturingActionId == actionId ? "[ ... ]" : $"[{settings.FormatKey(actionId)}]";
        }
        suppressSettingSignals = false;
    }

    private static (HSlider Slider, Label ValueLabel) AddVolumeRow(VBoxContainer parent, string label, Action<float> onChanged)
    {
        var wrap = new VBoxContainer();
        wrap.AddThemeConstantOverride("separation", 3);

        var header = new HBoxContainer();
        var title = CreateLabel(label, 13, new Color(0.90f, 0.90f, 0.92f), HorizontalAlignment.Left);
        title.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        var valLbl = CreateLabel("85%", 13, new Color(1.0f, 0.88f, 0.48f), HorizontalAlignment.Right);
        header.AddChild(title);
        header.AddChild(valLbl);
        wrap.AddChild(header);

        var slider = new HSlider
        {
            MinValue = 0.0,
            MaxValue = 1.0,
            Step = 0.05,
            Value = 0.85,
            CustomMinimumSize = new Vector2(280, 20)
        };
        slider.ValueChanged += v => onChanged((float)v);
        wrap.AddChild(slider);

        parent.AddChild(wrap);
        return (slider, valLbl);
    }

    private static PanelContainer CreateCardPanel(float minWidth, Color borderColor, Color? innerBg = null, int pad = 24)
    {
        var panel = new PanelContainer
        {
            CustomMinimumSize = new Vector2(minWidth, 0),
            MouseFilter = Control.MouseFilterEnum.Stop
        };
        var sb = new StyleBoxFlat
        {
            BgColor = innerBg ?? new Color(0.055f, 0.065f, 0.115f, 0.96f),
            BorderColor = borderColor,
            BorderWidthLeft = 2,
            BorderWidthRight = 2,
            BorderWidthTop = 2,
            BorderWidthBottom = 2,
            CornerRadiusTopLeft = 7,
            CornerRadiusTopRight = 7,
            CornerRadiusBottomLeft = 7,
            CornerRadiusBottomRight = 7,
            ContentMarginLeft = pad,
            ContentMarginRight = pad,
            ContentMarginTop = pad - 4,
            ContentMarginBottom = pad - 4,
            ShadowColor = new Color(0f, 0f, 0f, 0.55f),
            ShadowSize = 14
        };
        panel.AddThemeStyleboxOverride("panel", sb);
        return panel;
    }

    private static Button CreateMenuButton(string text, bool primary = false, bool accentTeal = false, bool danger = false, bool compact = false)
    {
        var btn = new Button
        {
            Text = text,
            CustomMinimumSize = new Vector2(0, compact ? 28 : 40),
            FocusMode = Control.FocusModeEnum.All
        };
        btn.AddThemeFontSizeOverride("font_size", compact ? 12 : 15);
        btn.AddThemeColorOverride("font_color", new Color(0.96f, 0.94f, 0.88f));
        btn.AddThemeColorOverride("font_hover_color", new Color(1.0f, 0.96f, 0.78f));

        Color bg = primary
            ? new Color(0.18f, 0.14f, 0.08f, 0.96f)
            : accentTeal
                ? new Color(0.08f, 0.17f, 0.22f, 0.96f)
                : danger
                    ? new Color(0.22f, 0.08f, 0.10f, 0.96f)
                    : new Color(0.09f, 0.11f, 0.18f, 0.96f);

        Color border = primary
            ? new Color(0.96f, 0.80f, 0.36f, 0.92f)
            : accentTeal
                ? new Color(0.42f, 0.84f, 0.94f, 0.88f)
                : danger
                    ? new Color(0.90f, 0.36f, 0.36f, 0.88f)
                    : new Color(0.48f, 0.54f, 0.68f, 0.78f);

        btn.AddThemeStyleboxOverride("normal", MakeButtonStyle(bg, border));
        btn.AddThemeStyleboxOverride("hover", MakeButtonStyle(bg.Lightened(0.14f), border.Lightened(0.18f)));
        btn.AddThemeStyleboxOverride("pressed", MakeButtonStyle(bg.Darkened(0.12f), border));
        btn.AddThemeStyleboxOverride("focus", MakeButtonStyle(bg.Lightened(0.10f), new Color(1.0f, 0.92f, 0.56f)));
        return btn;
    }

    private static StyleBoxFlat MakeButtonStyle(Color bg, Color border) => new()
    {
        BgColor = bg,
        BorderColor = border,
        BorderWidthLeft = 1,
        BorderWidthRight = 1,
        BorderWidthTop = 1,
        BorderWidthBottom = 1,
        CornerRadiusTopLeft = 5,
        CornerRadiusTopRight = 5,
        CornerRadiusBottomLeft = 5,
        CornerRadiusBottomRight = 5,
        ContentMarginLeft = 12,
        ContentMarginRight = 12,
        ContentMarginTop = 5,
        ContentMarginBottom = 5
    };

    private static Label CreateLabel(string text, int size, Color color, HorizontalAlignment align)
    {
        var lbl = new Label
        {
            Text = text,
            HorizontalAlignment = align
        };
        lbl.AddThemeFontSizeOverride("font_size", size);
        lbl.AddThemeColorOverride("font_color", color);
        return lbl;
    }

    private static ColorRect CreateDivider() => new()
    {
        CustomMinimumSize = new Vector2(0, 1.5f),
        Color = new Color(0.54f, 0.56f, 0.68f, 0.35f)
    };
}
