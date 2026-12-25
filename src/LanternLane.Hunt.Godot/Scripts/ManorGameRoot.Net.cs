using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using Godot;
using LanternLane.Hunt.Core;

namespace LanternLane.Hunt.Godot;

/// <summary>
/// Two PCs in the own network. One hosts: it runs the game as always and player 2's input comes from the other PC.
/// The other one joins: it sends what its player wants to do and shows the host's game from player 2's side.
/// Nothing listens before somebody clicks "Spiel eröffnen".
/// </summary>
public sealed partial class ManorGameRoot
{
    private NetHost? netHost;
    private NetGuest? netGuest;    // set as soon as joining starts
    private NetFinder? netFinder;  // only while the list of games is shown
    private bool guestPlaying;     // connected: the screen belongs to the host's game
    private bool hostPaused, hostHalted; // halted: paused, or the host is on a page
    private bool giftDismissed;    // the guest closed the letter for themselves
    private int round;             // counts the nights begun, so that the guest notices a fresh start
    private int guestRound = -1;
    private double netAccumulator;
    private ManorSaveData ownSave = new();
    private string ownGiftText = "";
    private string netMessage = "";

    private VBoxContainer netBox = null!;
    private Label? netStatus;
    private VBoxContainer? netGameList;
    private string netGameListShown = "";
    private LineEdit? netAddress;
    private Button netMenuButton = null!;
    private readonly List<Control> hostOnlyMenu = new();

    private static bool Web => OS.HasFeature("web");

    private static double Now => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;

    /// <summary>Both PCs need the same build: the two module ids change with every change of the code.</summary>
    private static string GameVersion =>
        $"{typeof(ManorSimulation).Assembly.ManifestModule.ModuleVersionId:N}{typeof(ManorGameRoot).Assembly.ManifestModule.ModuleVersionId:N}";

    /// <summary>The child this screen shows: 0 = both (one PC), 1 = host with a guest, 2 = guest.</summary>
    private int LocalPlayer => guestPlaying ? 2 : netHost is { HasGuest: true } ? 1 : 0;
    private ManorChildState LocalChild => guestPlaying ? sim.Player2 : sim.Player1;
    private bool GiftPage => sim.GiftLetterRequested && !(guestPlaying && giftDismissed);

    // ---------------------------------------------------------------- menu

    private void BuildNetMenu(VBoxContainer root)
    {
        netBox = new VBoxContainer { Visible = false };
        netBox.AddThemeConstantOverride("separation", 14);
        root.AddChild(netBox);
    }

    private static Label MakeText(string text, int size)
    {
        var l = new Label { Text = text, HorizontalAlignment = HorizontalAlignment.Center, AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(760, 0) };
        l.AddThemeFontSizeOverride("font_size", size);
        return l;
    }

    private void ShowNetMenu()
    {
        pauseMainBox.Visible = false;
        quitConfirmBox.Visible = false;
        netBox.Visible = true;
        foreach (var child in netBox.GetChildren()) { netBox.RemoveChild(child); child.QueueFree(); }
        netStatus = null; netGameList = null; netAddress = null; netGameListShown = "-";

        var head = MakeText("Zu zweit über das Netzwerk", 44);
        head.AddThemeColorOverride("font_color", ManorUi.Gold);
        netBox.AddChild(head);

        if (netHost != null && Web)
        {
            netBox.AddChild(MakeText("Das Spiel ist offen. Öffnet auf dem zweiten Gerät diese Adresse und wählt: Mitspielen.", 24));

            netBox.AddChild(netStatus = MakeText("", 22));
            netBox.AddChild(MakeText("Lasst diese Seite offen und sichtbar, sonst bleibt das Spiel stehen.", 18));
            netBox.AddChild(MakeBigButton("Weiterspielen", () => SetPaused(false)));
            netBox.AddChild(MakeBigButton("Netzwerkspiel schließen", () => { StopHosting(); ShowNetMenu(); }));
        }
        else if (netGuest != null && Web)
        {
            netBox.AddChild(netStatus = MakeText(netMessage, 24));
            netBox.AddChild(MakeBigButton("Zurück", () => { CancelJoining(); ShowNetMenu(); }));
        }
        else if (netHost != null)
        {
            var own = NetFinder.OwnAddresses();
            netBox.AddChild(MakeText("Das Spiel ist offen. Wählt auf dem anderen PC: Mitspielen.", 24));
            netBox.AddChild(MakeText(own.Length == 0 ? "Dieser PC ist in keinem Netzwerk." : "Adresse dieses PCs: " + string.Join("  oder  ", own.Take(3)), 28));
            netBox.AddChild(netStatus = MakeText("", 22));
            netBox.AddChild(MakeText("Fragt Windows nach der Firewall, erlaubt den Zugriff für private Netzwerke.", 18));
            netBox.AddChild(MakeBigButton("Weiterspielen", () => SetPaused(false)));
            netBox.AddChild(MakeBigButton("Netzwerkspiel schließen", () => { StopHosting(); ShowNetMenu(); }));
        }
        else if (netFinder != null || netGuest != null)
        {
            netBox.AddChild(MakeText("Gefundene Spiele:", 24));
            netBox.AddChild(netGameList = new VBoxContainer());
            netBox.AddChild(MakeText("Nichts gefunden? Tippt die Adresse ein, die der andere PC anzeigt.", 22));
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 10);
            netAddress = new LineEdit { PlaceholderText = "192.168.…", MaxLength = 40, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 60) };
            netAddress.AddThemeFontSizeOverride("font_size", 28);
            netAddress.TextSubmitted += _ => JoinTyped();
            row.AddChild(netAddress);
            row.AddChild(MakeBigButton("Verbinden", JoinTyped));
            netBox.AddChild(row);
            netBox.AddChild(netStatus = MakeText(netMessage, 22));
            netBox.AddChild(MakeBigButton("Zurück", () => { CancelJoining(); ShowNetMenu(); }));
        }
        else
        {
            netBox.AddChild(MakeText(Web ? "Erst auf einem Gerät das Spiel eröffnen, dann auf dem anderen mitspielen." : "Beide PCs brauchen dasselbe Spiel und müssen im selben Netzwerk (WLAN) sein.", 22));
            netBox.AddChild(MakeBigButton(Web ? "Spiel eröffnen" : "Spiel eröffnen (auf diesem PC)", StartHosting));
            netBox.AddChild(MakeBigButton(Web ? "Mitspielen" : "Mitspielen (beim anderen PC)", () => { netMessage = ""; if (Web) Join(WebLink.Host); else StartSearching(); ShowNetMenu(); }));
            if (netMessage.Length > 0) netBox.AddChild(MakeText(netMessage, 22));
            netBox.AddChild(MakeBigButton("Zurück", () => { netBox.Visible = false; pauseMainBox.Visible = true; }));
        }
    }

    // ---------------------------------------------------------------- hosting

    private void StartHosting()
    {
        try { netHost = new NetHost(Web ? new WebLink(hosting: true) : new UdpLink(NetHost.DefaultPort), GameVersion, System.Environment.MachineName, giftText); }
        catch (SocketException)
        {
            netMessage = "Das hat nicht geklappt: Auf diesem PC ist wohl schon ein Spiel offen.";
            ShowNetMenu();
            return;
        }
        netMessage = "";
        netAccumulator = 0;
        // The guest joins the hunt inside the house; nobody waits in front of the door.
        if (inExterior) StartNight(currentNightNumber, keepHints: true, goToExterior: false);
        sim.Player1.RoomFadeTimer = 0; // the house shows behind the menu, also to a guest who joins now
        SetPaused(true);
        ShowNetMenu();
    }

    private void StopHosting()
    {
        if (netHost == null) return;
        if (netHost.HasGuest) GuestLeft();
        netHost.Dispose();
        netHost = null;
    }

    private void GuestLeft()
    {
        inputLayer.LeavePlayer2();
        sim.LeavePlayer2(); // says so while the game still knows that it was the other PC
        sim.RemoteSecondPlayer = false;
    }

    private void PollHost()
    {
        if (netHost == null) return;
        netHost.Poll(Now);
        if (netHost.HasGuest && !sim.RemoteSecondPlayer)
        {
            inputLayer.LeavePlayer2(); // somebody at the arrow keys hands player 2 over to the other PC
            sim.RemoteSecondPlayer = true;
        }
        else if (!netHost.HasGuest && sim.RemoteSecondPlayer) GuestLeft();
    }

    private NetHostView HostView(bool halted)
    {
        int done = saveData.CompletedNights.Where(n => n is >= 1 and <= 16).Aggregate(0, (m, n) => m | 1 << (n - 1));
        return new NetHostView(inExterior, paused, victoryOverlayDismissed, nightCardAge, outcomeAge, round, done, Math.Clamp(saveData.HighestUnlockedNight, 0, 99), halted);
    }

    /// <summary>Replaces player 2's keys of this PC by what the other PC asks for.</summary>
    private VillaV2FrameInput WithGuest(VillaV2FrameInput local)
    {
        if (netHost is not { HasGuest: true }) return local;
        // With a page open on this PC the game goes on for the guest; the own child stands still.
        return new VillaV2FrameInput(PageOpen ? default : local.Player1, netHost.TakeInput(Now), Player2Active: true);
    }

    /// <summary>While the game stands still (pause, end of a night) the guest still has to hear from the host.</summary>
    private void SendWhileHalted(double delta)
    {
        if (netHost is not { HasGuest: true }) return;
        netAccumulator = Math.Min(netAccumulator + delta, 0.1);
        for (; netAccumulator >= sim.Settings.FixedDt; netAccumulator -= sim.Settings.FixedDt)
            netHost.SendSnapshot(sim, HostView(halted: true), Now);
    }

    // ---------------------------------------------------------------- joining

    private void StartSearching()
    {
        netFinder?.Dispose();
        netFinder = new NetFinder(new UdpLink(0), GameVersion);
    }

    private void JoinTyped()
    {
        var address = NetFinder.ParseAddress(netAddress?.Text ?? "");
        if (address == null) SetNetMessage("Das ist keine Adresse aus dem eigenen Netzwerk. Sie sieht zum Beispiel so aus: 192.168.1.20");
        else Join(address);
    }

    private void Join(System.Net.IPEndPoint address)
    {
        netGuest?.Dispose();
        netGuest = new NetGuest(Web ? new WebLink(hosting: false) : new UdpLink(0), GameVersion, address, Now);
        SetNetMessage("Verbinde …");
    }

    private void CancelJoining()
    {
        netFinder?.Dispose(); netFinder = null;
        if (!guestPlaying) { netGuest?.Dispose(); netGuest = null; }
        netMessage = "";
    }

    private void SetNetMessage(string text)
    {
        netMessage = text;
        if (netStatus != null) netStatus.Text = text;
    }

    private void UpdateNetMenu()
    {
        if (!pauseLayer.Visible || !netBox.Visible) return;
        if (netHost != null && netStatus != null)
            netStatus.Text = netHost.HasGuest ? "Verbunden! Ihr jagt jetzt zu zweit."
                : netHost.RefusedOtherVersion != null ? Web ? "Das andere Gerät hat eine andere Version. Bitte auf beiden die Seite neu laden." : "Ein PC wollte mitspielen, hat aber eine andere Version. Bitte auf beiden PCs dieselbe Zip-Datei entpacken."
                : Web ? "Wartet auf das zweite Gerät …\n" + WebLink.Address : "Wartet auf den zweiten PC …";
        if (netFinder == null || netGameList == null) return;
        netFinder.Poll(Now);
        string now = string.Join("|", netFinder.Games.Select(g => $"{g.Name} {g.Address} {g.SameVersion} {g.Full}"));
        if (now == netGameListShown) return;
        netGameListShown = now;
        foreach (var child in netGameList.GetChildren()) { netGameList.RemoveChild(child); child.QueueFree(); }
        if (netFinder.Games.Count == 0) netGameList.AddChild(MakeText("Suche läuft …", 22));
        foreach (var g in netFinder.Games)
        {
            var address = g.Address;
            string note = !g.SameVersion ? " (andere Version)" : g.Full ? " (schon besetzt)" : "";
            netGameList.AddChild(MakeBigButton($"Bei {g.Name} mitspielen  ({address.Address}){note}", () => Join(address)));
        }
    }

    private void PollJoining()
    {
        if (netGuest == null || guestPlaying) return;
        netGuest.Poll(Now);
        switch (netGuest.State)
        {
            case NetGuestState.Connected:
                StartGuest();
                return;
            case NetGuestState.Refused:
                SetNetMessage(netGuest.Refusal == NetRefusal.Full ? "Dort spielt schon jemand mit."
                    : "Die beiden PCs haben verschiedene Versionen des Spiels. Bitte auf beiden dieselbe Zip-Datei entpacken.");
                break;
            case NetGuestState.NoAnswer:
                SetNetMessage(Web ? "Keine Antwort. Ist auf dem anderen Gerät „Spiel eröffnen“ gewählt und seine Seite sichtbar?" : "Keine Antwort. Stimmt die Adresse, und hat der andere PC „Spiel eröffnen“ gewählt? Fragt Windows dort nach der Firewall, erlaubt den Zugriff.");
                break;
            default:
                return;
        }
        netGuest.Dispose();
        netGuest = null;
    }

    private void StartGuest()
    {
        guestPlaying = true;
        netFinder?.Dispose(); netFinder = null;
        netMessage = "";
        StopHosting();
        // The host's album and nights are shown; the own save file stays as it is.
        ownSave = saveData;
        saveData = new ManorSaveData { TapToPlay = ownSave.TapToPlay, MasterVolume = ownSave.MasterVolume, GhostVolume = ownSave.GhostVolume, RoomVolume = ownSave.RoomVolume, MusicVolume = ownSave.MusicVolume };
        ownGiftText = giftText;
        if (netGuest!.GiftText.Length > 0) giftText = netGuest.GiftText;
        inputLayer.LeavePlayer2();
        showTitle = showGreetingLetter = showHelp = showMap = showAlbum = false;
        inExterior = true; // until the first picture of the host's game is here
        guestRound = -1;
        hostPaused = hostHalted = giftDismissed = false;
        netAccumulator = 0;
        SetPaused(false);
    }

    private void StopGuest(string message)
    {
        if (netGuest == null) return;
        netGuest.Dispose();
        netGuest = null;
        if (!guestPlaying) return;
        guestPlaying = false;
        saveData = ownSave;
        giftText = ownGiftText;
        sim.LeaveRemoteGame();
        currentNightNumber = Math.Clamp(saveData.HighestUnlockedNight, 1, sim.Layout.Nights.Length);
        StartNight(currentNightNumber, keepHints: false, goToExterior: true);
        showTitle = true;
        netMessage = message;
        if (message.Length > 0) { SetPaused(true); ShowNetMenu(); }
    }

    private void ProcessGuest(double delta)
    {
        netGuest!.Poll(Now);
        if (netGuest.State != NetGuestState.Connected)
        {
            StopGuest(netGuest.State == NetGuestState.HostClosed ? (Web ? "Das andere Gerät hat das Spiel beendet." : "Der andere PC hat das Spiel beendet.") : (Web ? "Die Verbindung zum anderen Gerät ist weg." : "Die Verbindung zum anderen PC ist weg."));
            return;
        }

        uiTime += delta;
        overlayAge += delta;
        if (inputLayer.HasMouseMoved && !inExterior) mouseWorld = mainView.ScreenToRoom(inputLayer.MouseScreenPos);

        double fixedDt = sim.Settings.FixedDt;
        netAccumulator = Math.Min(netAccumulator + delta, 0.1);
        for (; netAccumulator >= fixedDt; netAccumulator -= fixedDt)
        {
            var keys = inputLayer.ConsumeFixedStepInput(mouseWorld.X, mouseWorld.Y);
            netGuest.SendInput(GuestIntent(keys));
            if (netGuest.Step(sim)) FollowHost(netGuest.View);
            if (netGuest.HasState && !hostHalted) audio.StepSimulationAudio(sim.BuildSoundFrameState(forPlayer2: true));
            else audio.Engine.Hold();
        }
        interpAlpha = hostHalted ? 1.0 : Math.Clamp(netAccumulator / fixedDt, 0.0, 1.0); // a standing picture stands

        // The own lantern follows the own mouse at once, without the way to the host and back.
        if (netGuest.HasState && !TapMode && !inExterior && !paused && !hostHalted && !PageOpen && inputLayer.HasMouseMoved)
        {
            var me = sim.Player2;
            double dx = mouseWorld.X - me.X, dy = mouseWorld.Y - (me.Y + 1.05);
            if (dx * dx + dy * dy > 0.01) me.AimAngleRad = me.PrevAim = Math.Atan2(dy, dx);
        }

        UpdateMusicTrack();
        int page = OpenPageNumber;
        if (page != lastPageNumber) audio.Engine.PlayPageTurn();
        lastPageNumber = page;
        var mouse = paused || TapMode || (PageOpen && !inExterior) ? Input.MouseModeEnum.Visible : Input.MouseModeEnum.Hidden;
        if (Input.MouseMode != mouse) Input.MouseMode = mouse;
        RedrawAll(hostHalted ? 0.0 : Math.Clamp(delta, 0.0, 0.1));
    }

    private NetIntent GuestIntent(in VillaV2FrameInput keys)
    {
        if (netBot) return BotIntent();
        if (paused || hostHalted || PageOpen) return new NetIntent(); // nothing is stored up for later
        // the same keys and mouse, or the same taps, as for a single player
        var p = TapMode ? tap.Step(sim, sim.Player2, sim.Settings.FixedDt) : keys.Player1;
        var arrows = keys.Player2;
        return new NetIntent(
            MoveX: p.MoveX != 0 ? p.MoveX : arrows.MoveX,
            UpHeld: p.UpHeld, DownHeld: p.DownHeld, JumpHeld: p.JumpHeld, Beam: p.BeamHeld, Instrument: p.InstrumentHeld,
            HasAim: p.HasAim, AimX: p.AimX, AimY: p.AimY,
            Up: p.UpPressed || arrows.UpPressed, Down: p.DownPressed || arrows.DownPressed, Jump: p.JumpPressed,
            Use: p.UsePressed, Trap: p.TrapPressed, Poke: p.PokePressed);
    }

    private void FollowHost(in NetHostView view)
    {
        hostPaused = view.Paused;
        hostHalted = view.Paused || view.Halted;
        inExterior = view.Outside;
        nightCardAge = view.NightCardAge;
        outcomeAge = view.OutcomeAge;
        victoryOverlayDismissed = view.VictoryDismissed;
        currentNightNumber = sim.CurrentNight.NightNumber;
        int done = view.CompletedNights;
        saveData.CompletedNights = Enumerable.Range(1, 16).Where(n => (done & 1 << (n - 1)) != 0).ToArray();
        saveData.HighestUnlockedNight = view.HighestUnlockedNight;
        if (!sim.GiftLetterRequested) giftDismissed = false;
        if (view.Round == guestRound) return;
        guestRound = view.Round;
        audio.ResetAudio(currentSeed);
        mainView.ResetEffects();
        tap.Reset(); // a door chosen last night is forgotten
        showMap = showAlbum = showHelp = false;
        outcomeAge = view.OutcomeAge;
    }

    /// <summary>The guest turns only their own pages; the host turns the ones about the night.</summary>
    private void HandleGuestPage(Key key, bool next, bool close)
    {
        if (showHelp) { if (close || key == Key.H) showHelp = false; }
        else if (showMap) { if (close || key == Key.Tab) showMap = false; }
        else if (showAlbum) { if (close || key == Key.B) showAlbum = false; }
        else if (GiftPage) { if (close) giftDismissed = true; }
        else if (key == Key.Escape) SetPaused(true);
    }

    public override void _ExitTree()
    {
        netFinder?.Dispose();
        netGuest?.Dispose();
        netHost?.Dispose();
    }
}
