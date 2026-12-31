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
    ConfirmNewGame,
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
/// Full game frame UI layer providing keyboard-navigable Title Screen, Pause Menu (Esc),
/// accurate "Really restart?" / "Overwrite save?" modals, Settings (volumes, fullscreen,
/// conflict-swapping keybindings), and the Real Ending Screen.
/// </summary>
public partial class VigilFrameUi : CanvasLayer
{
    public event Action? ContinueRequested;
    public event Action<string>? StartNewLevelRequested;
    public event Action? ResumeRequested;
    public event Action? OpenSettingsRequested;
    public event Action? CloseSettingsRequested;
    public event Action? RequestRestartConfirm;
    public event Action? RequestFullResetConfirm;
    public event Action? ConfirmRestartYes;
    public event Action? ConfirmRestartNo;
    public event Action? ConfirmNewGameYes;
    public event Action? ConfirmNewGameNo;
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

    // Title Panel
    private PanelContainer titlePanel = null!;
    private Label titleSaveStatusLabel = null!;
    private Button continueBtn = null!;
    private Button newChapelBtn = null!;

    // Pause Panel
    private PanelContainer pausePanel = null!;
    private Label pauseSubtitleLabel = null!;
    private Button pauseResumeBtn = null!;

    // Confirm Restart / Full Reset Panel
    private PanelContainer confirmPanel = null!;
    private Label confirmTitleLabel = null!;
    private Label confirmBodyLabel = null!;
    private Button confirmNoBtn = null!;
    private Button confirmYesBtn = null!;

    // Confirm New Game Overwrite / Save Blocked Panel
    private PanelContainer overwritePanel = null!;
    private Label overwriteTitleLabel = null!;
    private Label overwriteBodyLabel = null!;
    private Button overwriteNoBtn = null!;
    private Button overwriteYesBtn = null!;

    // Settings Panel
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
    private Button settingsBackBtn = null!;
    private bool suppressSettingSignals;

    // Ending Panel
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
        BuildConfirmNewGamePanel();
        BuildSettingsPanel();
        BuildEndingPanel();

        SetMode(GameScreenMode.Title);
    }

    public void BindSettings(VigilSettings activeSettings)
    {
        settings = activeSettings;
        RefreshSettingsControls();
    }

    public void UpdateTitleSaveSummary(string? continueLevelId, VigilSaveData? save, VigilProfileData? profile, string? blockedNote = null)
    {
        var completed = profile?.CompletedLevelIds ?? new List<string>();
        if (save == null || string.IsNullOrWhiteSpace(continueLevelId))
        {
            continueBtn.Visible = false;
            if (!string.IsNullOrWhiteSpace(blockedNote))
            {
                titleSaveStatusLabel.Text = blockedNote;
                titleSaveStatusLabel.AddThemeColorOverride("font_color", new Color(1.0f, 0.62f, 0.42f));
            }
            else if (completed.Count > 0)
            {
                titleSaveStatusLabel.Text = $"Abgeschlossene Räume: {string.Join(", ", completed.Select(LevelDisplayName))}";
                titleSaveStatusLabel.AddThemeColorOverride("font_color", new Color(1.0f, 0.88f, 0.44f));
            }
            else
            {
                titleSaveStatusLabel.Text = "Kein gespeicherter Spielstand vorhanden";
                titleSaveStatusLabel.AddThemeColorOverride("font_color", new Color(0.64f, 0.70f, 0.80f));
            }
            if (Mode == GameScreenMode.Title) FocusActivePanel();
            return;
        }

        string levelName = LevelDisplayName(continueLevelId);
        continueBtn.Visible = true;
        continueBtn.Text = $"Fortsetzen — {levelName}";

        bool won = save.VictoryAchieved || save.BossDefeated || completed.Contains(continueLevelId, StringComparer.OrdinalIgnoreCase);
        string badge = won ? "✦ Sieg gespeichert" : "Fortschritt aktiv";
        int mins = (int)(Math.Max(0.0, save.SimTimeSec) / 60.0);
        int secs = (int)(Math.Max(0.0, save.SimTimeSec) % 60.0);
        string extraWins = completed.Count > 1 ? $" · {completed.Count} Räume befreit" : "";
        string blockedSuffix = string.IsNullOrWhiteSpace(blockedNote) ? "" : $"\n{blockedNote}";
        titleSaveStatusLabel.Text = $"Spielstand: {levelName} · {badge} ({mins:D2}:{secs:D2}){extraWins}{blockedSuffix}";
        titleSaveStatusLabel.AddThemeColorOverride("font_color",
            won ? new Color(1.0f, 0.88f, 0.44f) : new Color(0.62f, 0.90f, 0.96f));

        if (Mode == GameScreenMode.Title) FocusActivePanel();
    }

    public void UpdatePauseContext(string levelTitle, string roomTitle)
    {
        pauseSubtitleLabel.Text = $"{levelTitle}  ·  {roomTitle}";
    }

    public void UpdateConfirmContext(string levelTitle, bool fullReset, bool hasSavedState)
    {
        if (fullReset)
        {
            confirmTitleLabel.Text = "RAUM KOMPLETT ZURÜCKSETZEN?";
            confirmBodyLabel.Text =
                $"Der gespeicherte Spielstand von „{levelTitle}“ wird dauerhaft gelöscht " +
                "(Relikte, Fallen, geöffnete Tore und Sieg in diesem Raum gehen verloren). Andere Räume bleiben erhalten.";
            confirmYesBtn.Text = "Ja, komplett zurücksetzen";
        }
        else if (hasSavedState)
        {
            confirmTitleLabel.Text = "ZUM LETZTEN SCHREIN ZURÜCK?";
            confirmBodyLabel.Text =
                $"Lädt den gespeicherten Spielstand von „{levelTitle}“ " +
                "(Relikte, Hebel und Fortschritt bis zum letzten Speichern bleiben erhalten). " +
                "Nur ungesicherter Fortschritt seit dem letzten Speichern geht verloren.";
            confirmYesBtn.Text = "Ja, Spielstand laden";
        }
        else
        {
            confirmTitleLabel.Text = "WIRKLICH NEU STARTEN?";
            confirmBodyLabel.Text =
                $"Für „{levelTitle}“ gibt es noch keinen Speicherstand. " +
                "Der Raum startet komplett von vorn und der gesamte Fortschritt dieses Laufs geht verloren.";
            confirmYesBtn.Text = "Ja, von vorn starten";
        }
    }

    public void UpdateOverwriteContext(string levelTitle)
    {
        overwriteTitleLabel.Text = "SPIELSTAND ÜBERSCHREIBEN?";
        overwriteBodyLabel.Text =
            $"Für „{levelTitle}“ existiert bereits ein gespeicherter Spielstand. " +
            "Ein neues Spiel löscht den bisherigen Spielstand dieses Raums (andere Räume bleiben erhalten).";
        overwriteNoBtn.Text = "Abbrechen  [Esc]";
        overwriteYesBtn.Text = "Ja, neu beginnen";
        overwriteYesBtn.Visible = true;
    }

    public void UpdateSaveBlockedContext(string levelTitle, SaveMutationStatus reason)
    {
        if (reason == SaveMutationStatus.BlockedByNewerVersion)
        {
            overwriteTitleLabel.Text = "SPIELSTAND AUS NEUERER VERSION";
            overwriteBodyLabel.Text =
                $"Der Spielstand von „{levelTitle}“ stammt aus einer neueren Version von Vigil. " +
                "Er wird weder überschrieben noch gelöscht. Bitte aktualisiere das Spiel oder sichere/entferne die Datei manuell.";
        }
        else
        {
            overwriteTitleLabel.Text = "SPIELSTAND GESPERRT";
            overwriteBodyLabel.Text =
                $"Der Spielstand von „{levelTitle}“ ist derzeit nicht lesbar (z. B. durch ein anderes Programm gesperrt). " +
                "Die Datei bleibt unverändert — bitte versuche es gleich erneut.";
        }
        overwriteNoBtn.Text = "Zurück  [Esc]";
        overwriteYesBtn.Visible = false;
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
        SetKeyHint("Klicke auf eine Taste, um sie neu zu belegen.", new Color(0.96f, 0.84f, 0.44f));

        bool showOverlay = mode != GameScreenMode.Playing;
        Visible = showOverlay;
        backdrop.Visible = showOverlay;
        backdrop.Color = mode == GameScreenMode.Ending
            ? new Color(0.02f, 0.03f, 0.07f, 0.80f)
            : new Color(0.02f, 0.03f, 0.06f, 0.70f);

        titlePanel.Visible = mode == GameScreenMode.Title;
        pausePanel.Visible = mode == GameScreenMode.Paused;
        confirmPanel.Visible = mode == GameScreenMode.ConfirmRestart;
        overwritePanel.Visible = mode == GameScreenMode.ConfirmNewGame;
        settingsPanel.Visible = mode == GameScreenMode.Settings;
        endingPanel.Visible = mode == GameScreenMode.Ending;

        if (mode == GameScreenMode.Settings)
            RefreshSettingsControls();

        if (showOverlay)
        {
            FocusActivePanel();
            CallDeferred(MethodName.FocusActivePanel);
        }
    }

    public void FocusActivePanel()
    {
        Control? target = Mode switch
        {
            GameScreenMode.Title => continueBtn.Visible ? continueBtn : newChapelBtn,
            GameScreenMode.Paused => pauseResumeBtn,
            GameScreenMode.ConfirmRestart => confirmNoBtn,
            GameScreenMode.ConfirmNewGame => overwriteNoBtn,
            GameScreenMode.Settings => settingsBackBtn,
            GameScreenMode.Ending => endingNextRoomBtn,
            _ => null
        };
        if (target != null && target.IsVisibleInTree())
            target.GrabFocus();
    }

    public bool TryHandleKeyCapture(InputEvent @event)
    {
        if (Mode != GameScreenMode.Settings || capturingActionId == null) return false;
        if (@event is not InputEventKey ke || !ke.Pressed || ke.Echo) return false;

        if (ke.Keycode == Key.Escape)
        {
            capturingActionId = null;
            RefreshSettingsControls();
            SetKeyHint("Belegung abgebrochen.", new Color(0.75f, 0.80f, 0.88f));
            return true;
        }

        if (ke.Keycode != Key.None)
        {
            var result = settings.TrySetKey(capturingActionId, ke.Keycode);
            if (result.Accepted)
            {
                settings.Save();
                capturingActionId = null;
                RefreshSettingsControls();
                var col = result.SwappedWithActionId != null
                    ? new Color(0.48f, 0.92f, 1.0f)
                    : new Color(0.96f, 0.88f, 0.44f);
                SetKeyHint(result.Message, col);
                SettingsChanged?.Invoke();
            }
            else
            {
                SetKeyHint(result.Message, new Color(1.0f, 0.50f, 0.46f));
            }
            return true;
        }
        return false;
    }

    private void SetKeyHint(string text, Color color)
    {
        if (keyCaptureHintLabel == null) return;
        keyCaptureHintLabel.Text = text;
        keyCaptureHintLabel.AddThemeColorOverride("font_color", color);
    }

    private static string LevelDisplayName(string levelId) => levelId.ToLowerInvariant() switch
    {
        "chapel" => "Die Alte Kapelle",
        "crypt_trial" => "Das Beinhaus",
        "combat_test_arena" => "Kampf-Arena",
        _ => levelId
    };

    private void BuildTitlePanel()
    {
        titlePanel = CreateCardPanel(minWidth: 540, borderColor: new Color(0.94f, 0.78f, 0.36f, 0.90f));
        var box = new VBoxContainer { CustomMinimumSize = new Vector2(480, 0) };
        box.AddThemeConstantOverride("separation", 12);
        titlePanel.AddChild(box);

        box.AddChild(CreateLabel("✦   POLYGONGESTÜTZTE GEISTERJAGD   ✦", 12, new Color(0.54f, 0.86f, 0.94f), HorizontalAlignment.Center));
        box.AddChild(CreateLabel("LANTERN LANE — VIGIL", 30, new Color(1.0f, 0.90f, 0.56f), HorizontalAlignment.Center));
        box.AddChild(CreateLabel("Top-Down Soulslite · Parieren, Laternenlicht & spärliche Fallen", 14, new Color(0.80f, 0.84f, 0.92f), HorizontalAlignment.Center));
        box.AddChild(CreateDivider());

        titleSaveStatusLabel = CreateLabel("Kein gespeicherter Spielstand vorhanden", 13, new Color(0.64f, 0.70f, 0.80f), HorizontalAlignment.Center);
        box.AddChild(titleSaveStatusLabel);

        continueBtn = CreateMenuButton("Fortsetzen", primary: true);
        continueBtn.Pressed += () => ContinueRequested?.Invoke();
        box.AddChild(continueBtn);

        newChapelBtn = CreateMenuButton("Neues Spiel — Die Alte Kapelle", primary: true);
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
        box.AddChild(CreateLabel("[Pfeile/Tab + Enter] Menü  ·  [Esc] Pause  ·  [R] Neustart", 12, new Color(0.62f, 0.68f, 0.78f), HorizontalAlignment.Center));

        center.AddChild(titlePanel);
    }

    private void BuildPausePanel()
    {
        pausePanel = CreateCardPanel(minWidth: 440, borderColor: new Color(0.70f, 0.80f, 0.94f, 0.85f));
        var box = new VBoxContainer { CustomMinimumSize = new Vector2(380, 0) };
        box.AddThemeConstantOverride("separation", 10);
        pausePanel.AddChild(box);

        box.AddChild(CreateLabel("PAUSE", 26, new Color(1.0f, 0.90f, 0.56f), HorizontalAlignment.Center));
        pauseSubtitleLabel = CreateLabel("Die Alte Kapelle", 13, new Color(0.68f, 0.84f, 0.94f), HorizontalAlignment.Center);
        box.AddChild(pauseSubtitleLabel);
        box.AddChild(CreateDivider());

        pauseResumeBtn = CreateMenuButton("Fortsetzen  [Esc]", primary: true);
        pauseResumeBtn.Pressed += () => ResumeRequested?.Invoke();
        box.AddChild(pauseResumeBtn);

        var settingsBtn = CreateMenuButton("Einstellungen");
        settingsBtn.Pressed += () => OpenSettingsRequested?.Invoke();
        box.AddChild(settingsBtn);

        var restartBtn = CreateMenuButton("Neu starten / Letzter Schrein  [R]");
        restartBtn.Pressed += () => RequestRestartConfirm?.Invoke();
        box.AddChild(restartBtn);

        var fullResetBtn = CreateMenuButton("Raum komplett zurücksetzen  [Shift+R]", danger: true);
        fullResetBtn.Pressed += () => RequestFullResetConfirm?.Invoke();
        box.AddChild(fullResetBtn);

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
        confirmPanel = CreateCardPanel(minWidth: 520, borderColor: new Color(0.92f, 0.42f, 0.36f, 0.92f));
        var box = new VBoxContainer { CustomMinimumSize = new Vector2(460, 0) };
        box.AddThemeConstantOverride("separation", 14);
        confirmPanel.AddChild(box);

        confirmTitleLabel = CreateLabel("WIRKLICH NEU STARTEN?", 22, new Color(1.0f, 0.72f, 0.56f), HorizontalAlignment.Center);
        box.AddChild(confirmTitleLabel);
        box.AddChild(CreateDivider());

        confirmBodyLabel = CreateLabel(
            "Möchtest du den aktuellen Raum wirklich neu starten?",
            14, new Color(0.90f, 0.90f, 0.92f), HorizontalAlignment.Center);
        confirmBodyLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        box.AddChild(confirmBodyLabel);

        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 12);
        row.Alignment = BoxContainer.AlignmentMode.Center;

        // First button receives focus by default; Enter activates whichever button has focus!
        confirmNoBtn = CreateMenuButton("Abbrechen  [Esc]", primary: true);
        confirmNoBtn.CustomMinimumSize = new Vector2(215, 40);
        confirmNoBtn.Pressed += () => ConfirmRestartNo?.Invoke();
        row.AddChild(confirmNoBtn);

        confirmYesBtn = CreateMenuButton("Ja, neu starten", danger: true);
        confirmYesBtn.CustomMinimumSize = new Vector2(215, 40);
        confirmYesBtn.Pressed += () => ConfirmRestartYes?.Invoke();
        row.AddChild(confirmYesBtn);

        box.AddChild(row);
        center.AddChild(confirmPanel);
    }

    private void BuildConfirmNewGamePanel()
    {
        overwritePanel = CreateCardPanel(minWidth: 520, borderColor: new Color(0.96f, 0.72f, 0.32f, 0.92f));
        var box = new VBoxContainer { CustomMinimumSize = new Vector2(460, 0) };
        box.AddThemeConstantOverride("separation", 14);
        overwritePanel.AddChild(box);

        overwriteTitleLabel = CreateLabel("SPIELSTAND ÜBERSCHREIBEN?", 22, new Color(1.0f, 0.84f, 0.44f), HorizontalAlignment.Center);
        box.AddChild(overwriteTitleLabel);
        box.AddChild(CreateDivider());

        overwriteBodyLabel = CreateLabel("", 14, new Color(0.90f, 0.90f, 0.92f), HorizontalAlignment.Center);
        overwriteBodyLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        box.AddChild(overwriteBodyLabel);

        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 12);
        row.Alignment = BoxContainer.AlignmentMode.Center;

        overwriteNoBtn = CreateMenuButton("Abbrechen  [Esc]", primary: true);
        overwriteNoBtn.CustomMinimumSize = new Vector2(215, 40);
        overwriteNoBtn.Pressed += () => ConfirmNewGameNo?.Invoke();
        row.AddChild(overwriteNoBtn);

        overwriteYesBtn = CreateMenuButton("Ja, neu beginnen", danger: true);
        overwriteYesBtn.CustomMinimumSize = new Vector2(215, 40);
        overwriteYesBtn.Pressed += () => ConfirmNewGameYes?.Invoke();
        row.AddChild(overwriteYesBtn);

        box.AddChild(row);
        center.AddChild(overwritePanel);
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
            "Hinweis: Bei Doppelbelegung werden Tasten getauscht; Esc, R, H, F2-F4 und 1-4 sind reserviert.",
            12, new Color(0.65f, 0.72f, 0.82f), HorizontalAlignment.Left);
        audioNote.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        leftCol.AddChild(audioNote);

        // Right Column: Keybindings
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
                SetKeyHint($"Neue Taste für „{label}“ drücken (Esc = Abbruch)...", new Color(0.96f, 0.84f, 0.44f));
            };
            keyButtons[actionId] = btn;
            row.AddChild(btn);

            grid.AddChild(row);
        }

        keyCaptureHintLabel = CreateLabel("Klicke auf eine Taste, um sie neu zu belegen.", 12, new Color(0.96f, 0.84f, 0.44f), HorizontalAlignment.Left);
        keyCaptureHintLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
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
            SetKeyHint("Standardeinstellungen wiederhergestellt.", new Color(0.54f, 0.88f, 0.96f));
            SettingsChanged?.Invoke();
        };
        footer.AddChild(resetBtn);

        settingsBackBtn = CreateMenuButton("Speichern & Zurück  [Esc]", primary: true);
        settingsBackBtn.CustomMinimumSize = new Vector2(220, 38);
        settingsBackBtn.Pressed += () => CloseSettingsRequested?.Invoke();
        footer.AddChild(settingsBackBtn);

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
        btn.AddThemeColorOverride("font_focus_color", new Color(1.0f, 0.96f, 0.72f));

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

        btn.AddThemeStyleboxOverride("normal", MakeButtonStyle(bg, border, borderWidth: 1));
        btn.AddThemeStyleboxOverride("hover", MakeButtonStyle(bg.Lightened(0.14f), border.Lightened(0.18f), borderWidth: 2));
        btn.AddThemeStyleboxOverride("pressed", MakeButtonStyle(bg.Darkened(0.12f), border, borderWidth: 2));
        btn.AddThemeStyleboxOverride("focus", MakeButtonStyle(bg.Lightened(0.12f), new Color(1.0f, 0.92f, 0.48f), borderWidth: 2));
        return btn;
    }

    private static StyleBoxFlat MakeButtonStyle(Color bg, Color border, int borderWidth) => new()
    {
        BgColor = bg,
        BorderColor = border,
        BorderWidthLeft = borderWidth,
        BorderWidthRight = borderWidth,
        BorderWidthTop = borderWidth,
        BorderWidthBottom = borderWidth,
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
