using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;
using g3;
using LanternLane.Core.Geometry;

namespace LanternLane.Hunt.Core;

public sealed class ManorLampState
{
    public int Id { get; init; }
    public int RoomId { get; init; }
    public double X { get; init; }
    public double Y { get; init; }
    public bool Lit { get; set; }
}

public sealed class ManorLinkState
{
    public int Id { get; init; }
    public string Kind { get; init; } = "SideDoor";
    public int RoomA { get; init; }
    public double XA { get; init; }
    public double YA { get; init; }
    public string LabelADe { get; init; } = "";
    public int RoomB { get; init; }
    public double XB { get; init; }
    public double YB { get; init; }
    public string LabelBDe { get; init; } = "";
    public bool GhostCanUse { get; init; }
    public bool IsOpen { get; set; }
    public bool IsUnlocked { get; set; }
    public double SlideFraction { get; set; }
    public double DoorAnim { get; set; } // 0 = closed, 1 = open (smooth visual swing!)
    public double SlamTimer { get; set; }

    public bool ConnectsRoom(int roomId) => RoomA == roomId || RoomB == roomId;
    public int OtherRoom(int roomId) => roomId == RoomA ? RoomB : RoomA;
    public double EndpointX(int roomId) => roomId == RoomA ? XA : XB;
    public double EndpointY(int roomId) => roomId == RoomA ? YA : YB;
    public string EndpointLabelDe(int roomId) => roomId == RoomA ? LabelADe : LabelBDe;
}

public sealed class ManorSpotState
{
    public int Id { get; init; }
    public int RoomId { get; init; }
    public double X { get; init; }
    public double Y { get; init; }
    public double W { get; init; }
    public double H { get; init; }
    public double PerchX { get; init; } // where the witch sits
    public double PerchY { get; init; }
    public string Shape { get; init; } = "wardrobe";
    public string NameDe { get; init; } = "";
    public string TraceDe { get; init; } = "";
    public int[] Neighbors { get; init; } = Array.Empty<int>();
    public bool HasTrap { get; set; }
    public double TraceTimer { get; set; } // True animated furniture disturbance trace!
    public double ColdTimer { get; set; }  // Lingering Frostglock cold trail for Thermometer!
}

public enum ManorPromptKey { Use, Up, Down, Trap }

/// <summary>One key and what it does at this place, eg (Use, "Lampe anzünden").</summary>
public readonly record struct ManorPrompt(ManorPromptKey Key, string TextDe);

public sealed class ManorFootprint
{
    public int RoomId { get; init; }
    public double X { get; init; }
    public double Y { get; init; }
    public double DirX { get; init; }
    public bool IsLeft { get; init; }
    public double Age { get; set; }
    public double MaxAge { get; init; }
}

public sealed class ManorChildState
{
    public int RoomId { get; set; }
    public double X { get; set; }
    public double Y { get; set; }
    public double Vx { get; set; }
    public double Vy { get; set; }
    public int Facing { get; set; } = 1;
    public double AimAngleRad { get; set; }
    public bool Grounded { get; set; } = true;
    public bool BeamHeld { get; set; }
    public bool InstrumentHeld { get; set; }
    public double PortalCooldown { get; set; }
    public double StillTimer { get; set; }
    public double RoomFadeTimer { get; set; }
    public double FrightPoseTimer { get; set; }
    public double CheerTimer { get; set; }
    public double DoorPushTimer { get; set; } // leaning against a closed door opens it
    public double IdleTimer { get; set; }     // seconds without any input (player 2 hand-back)
    public double StepPhase { get; set; }

    public int PrevRoomId { get; set; }
    public double PrevX { get; set; }
    public double PrevY { get; set; }
    public double PrevAim { get; set; }
}

/// <summary>
/// Strict instrument-only perception snapshot for ManorSimulation (ZERO hidden ghost coordinates leaked).
/// </summary>
public readonly record struct ManorSensorView(
    double Time,
    VillaRoundOutcome Outcome,
    int Flames,
    int TrapsCarried,
    int P1RoomId,
    double P1X,
    double P1Y,
    int P2RoomId,
    double P2X,
    double P2Y,
    bool PartnerWaiting,
    bool IsSettingTrap,
    bool IsSlidingSecret,
    int ThermometerStep,
    EarDirection EarReading,
    bool EarReady,
    VillaSoundCue LastSound,
    bool GhostVisibleNow,
    int VisibleGhostRoomId,
    double VisibleGhostX,
    double VisibleGhostY,
    bool GhostInTugOfWar,
    int TugLungeState,
    int TugLungeDir,
    bool GhostHuntingNow,
    int[] TrappedSpotIds,
    int[] LitLampIds,
    bool[] LinkOpenStates,
    ManorFootprint[] LitFootprints);

/// <summary>
/// Deterministic fixed-timestep (1/60 s) room-graph simulation for the Illustrated Haunted Villa.
/// Full version: all 9 rooms, 6 nights with distinct ghost habits, Belfry 2P/Partner lever puzzle & gift box,
/// kitchen trapdoor, 3-floor dumbwaiter, 2 secret passages, harmless critters, dedicated T-key traps,
/// save/load persistence, split-screen 2P, and 32-voice spatial audio.
/// </summary>
public sealed partial class ManorSimulation
{
    public ManorSettings Settings { get; }
    public ManorLayoutData Layout { get; }
    public ManorNightDef CurrentNight { get; private set; } = new();

    public ManorChildState Player1 { get; } = new();
    public ManorChildState Player2 { get; } = new();
    public bool Player2Active { get; private set; }
    public bool PartnerWaiting { get; private set; }
    /// <summary>
    /// Player 2 sits at a PC of their own (network game). Their lantern has a beam that frightens the ghost like player 1's,
    /// and each PC shows its own child full screen. Holding the ghost on the light rope stays player 1's part.
    /// </summary>
    public bool RemoteSecondPlayer { get; set; }
    /// <summary>Player 1 plays by tapping: the ghost pulls more gently. Stays set over a reset.</summary>
    public bool GentleRope { get; set; }
    /// <summary>The player at this screen taps: texts name the finger, not keys. Not part of the rules.</summary>
    public bool TapWords { get; set; }
    // Both wordings travel together, so that each of two PCs shows its own.
    private static string Say(string keys, string taps) => keys + '\u001f' + taps;
    private string Worded(string s)
    {
        int i = s.IndexOf('\u001f');
        return i < 0 ? s : TapWords ? s[(i + 1)..] : s[..i];
    }
    public double TugDurationSec => GentleRope ? Settings.TapTugDurationSec : Settings.TugDurationSec;
    public bool IsSplitScreen => !RemoteSecondPlayer && Player2Active && Player1.RoomId != Player2.RoomId;

    public ManorRoomDef[] Rooms => Layout.Rooms;
    public ManorLampState[] Lamps { get; private set; } = Array.Empty<ManorLampState>();
    public ManorLinkState[] Links { get; private set; } = Array.Empty<ManorLinkState>();
    public ManorSpotState[] Spots { get; private set; } = Array.Empty<ManorSpotState>();
    public bool[] VisitedRooms { get; private set; } = Array.Empty<bool>();
    public bool[] CollectedStars { get; private set; } = Array.Empty<bool>();
    public List<ManorFootprint> Footprints { get; } = new();
    public List<VillaAudioEvent> TickAudioEvents { get; } = new();

    public int Tick { get; private set; }
    public double Time { get; private set; }
    public double LastStepMs { get; private set; }
    public int Flames { get; private set; }
    public int TrapsCarried { get; private set; }
    public int ExtraHints { get; private set; }
    public int CaughtGhostCount { get; set; }
    public bool FunnyHatUnlocked { get; set; }
    public VillaRoundOutcome Outcome { get; private set; } = VillaRoundOutcome.InProgress;

    // Belfry puzzle & rewards (Block A #4 & Block F #26)
    public double BelfryLeverHeldTimer { get; private set; }
    public bool BelfryGateBolted { get; private set; }
    public bool BelfryTrapCollected { get; private set; }
    /// <summary>The second trap lies in the bell tower. During the party nobody needs it, so it is not there.</summary>
    public bool BelfryTrapWaiting => !BelfryTrapCollected && !FreeRoam;
    public bool BelfryGiftOpened { get; private set; }
    public bool GiftLetterRequested { get; set; }
    /// <summary>Seconds since the gift was opened, or below zero: after that rockets rise over the town for a while.</summary>
    public double FireworksAge { get; private set; } = -1.0;
    public const double FireworksSec = 90.0;
    /// <summary>When rocket <paramref name="k"/> bursts, in seconds after the gift was opened.</summary>
    public static double FireworkBurstAt(int k) => 0.9 + k * 1.25 + 0.45 * (k * 0.618034 % 1.0);

    /// <summary>After the last ghost: the children walk freely through the villa, no ghost, no danger.</summary>
    public bool FreeRoam { get; private set; }
    /// <summary>How often the current ghost has already been held by the light rope this night.</summary>
    public int HoldsDone { get; private set; }
    public int HoldsNeeded => Math.Max(1, CurrentNight.HoldsNeeded);
    /// <summary>Best thermometer reading of the last seconds, so hints stay after the instrument is lowered.</summary>
    public int RecentColdStep { get; private set; } = -1;
    private double recentColdTimer;
    public bool PartnerGoingToLever { get; private set; }
    public double DumbwaiterRopeSwing { get; private set; }

    // Harmless living-house critters (Block D #20: 1=Cat, 2=Mouse, 3=Owl)
    public int ActiveCritterKind { get; private set; }
    public int CritterRoomId { get; private set; } = -1;
    public double CritterX { get; private set; }
    public double CritterDir { get; private set; } = 1.0;
    public double CritterTimer { get; private set; }

    // Trap & secret progress
    public int SettingTrapSpotId { get; private set; } = -1;
    public double SettingTrapTimer { get; private set; }
    public int SlidingLinkId { get; private set; } = -1;
    public double SlidingLinkTimer { get; private set; }

    // Ghost state (NEVER exposed via ManorSensorView while Calm)
    public VillaGhostPhase GhostPhase { get; private set; } = VillaGhostPhase.Calm;
    public int GhostRoomId { get; private set; }
    public double GhostX { get; private set; }
    public double GhostY { get; private set; }
    public double PrevGhostX { get; private set; }
    public double PrevGhostY { get; private set; }
    public int CurrentSpotId { get; private set; }
    public int[] FavoriteSpotIds { get; private set; } = Array.Empty<int>();
    public double GhostRevealFlashTimer { get; private set; }
    public bool GhostInBeam { get; private set; }
    public double FrightCooldown { get; private set; }
    public double HuntTimer { get; private set; }
    public double PostHuntBreakTimer { get; private set; }
    public bool GhostIsMovingCalm => GhostPhase == VillaGhostPhase.Calm && ghostPath.Count > 0 && ghostPathStep < ghostPath.Count;

    // The witch of the last night: a doll while light falls on her, gone as soon as it leaves her.
    public bool GhostIsDoll => CurrentNight.SitsLikeADoll;
    /// <summary>Light falls on her: everybody sees her sit there, and she does not move.</summary>
    public bool DollInLight { get; private set; }
    /// <summary>Where only her broom is left, or -1. The handle points to where she went.</summary>
    public int BroomSpotId { get; private set; } = -1;
    public int BroomDirX { get; private set; }
    public int BroomDirY { get; private set; }
    public double BroomAge { get; private set; }
    public int DollSlipCount { get; private set; }
    private double dollDarkTimer;

    // Tug-of-war & feel feedback
    public int TrappedSpotId { get; private set; } = -1;
    public double TugProgressSec { get; private set; }
    public double TugBeamLostTimer { get; private set; }
    public double TugArrivalTimer { get; private set; }
    public bool TugEngaged { get; private set; }
    public int TugLungeState { get; private set; }
    public int TugLungeDir { get; private set; } = 1;
    public double HitStopTimer { get; private set; }
    public double ScreenShakeTimer { get; private set; }
    public double SparkBurstTimer { get; private set; }
    public int SparkBurstRoomId { get; private set; }
    public double SparkBurstX { get; private set; }
    public double SparkBurstY { get; private set; }

    // Instruments, speech bubbles & German feedback
    public int ThermometerStep { get; private set; }
    public EarDirection EarReading { get; private set; } = EarDirection.None;
    public bool EarReady { get; private set; }
    public VillaSoundCue LastSound { get; private set; } = new(VillaSignKind.None, 0.0, 0.0, -10.0, -1);
    public int LastSoundVertical { get; private set; } // -1 below, 0 same floor, +1 above
    public string LastSoundLabelDe { get; private set; } = "";
    public string PartnerSpeechDe { get; private set; } = "";
    public double PartnerSpeechTimer { get; private set; }
    private string feedback = "";
    public string LastFeedbackDe => Worded(feedback);
    public double LastFeedbackTimer { get; private set; }
    public bool LastFeedbackWarning { get; private set; }

    // Stats & visibility
    public int FrightCount { get; private set; }
    public int TrapSnapCount { get; private set; }
    public int DoorSlamCount { get; private set; }
    public int SecretUseCount { get; private set; }
    public double MaxSignGapSec { get; private set; }
    public Polygon2d P1Visibility { get; private set; } = new();
    public Polygon2d P2Visibility { get; private set; } = new();

    private HashSet<int> openRoomsThisNight = new();
    private uint rngState;
    private double ghostStayTimer;
    private readonly List<int> ghostPath = new();
    private int ghostPathStep;
    private double ghostFootprintAccum;
    private bool ghostFootprintLeft;
    private double ghostSoundTimer;
    private double ghostDisturbanceTimer;
    private double localTracePulseTimer;

    // How the ghost answers to the children (all of it only while he is calm).
    private double ghostPauseTimer, ghostAnswerCooldown, ghostListenedTimer, ghostRerouteCooldown, ghostLitTimer, ghostLightCooldown, ghostHotTimer, ghostHotCooldown;
    private int ghostPausedLinkId = -1;
    private bool ghostLuring;
    private GhostMood lastMood;
    private readonly HashSet<string> partnerRemarks = new();

    /// <summary>While he peeks through a door: the room he looks into, or -1. The children see two eyes in the doorway.</summary>
    public int GhostPeekRoomId { get; private set; } = -1;
    public double GhostPeekX { get; private set; }
    public int GhostPeekCount { get; private set; }
    public GhostMood LastSoundMood { get; private set; }
    public int GhostRerouteCount { get; private set; }
    public int GhostAnswerCount { get; private set; }
    public int GhostLightFleeCount { get; private set; }
    public int GhostLureCount { get; private set; }
    private double critterSpawnTimer;
    private bool freeNoTrapWarningUsed;
    private int fleeTargetSpotId = -1;
    private double tugAnchorX, tugAnchorY, tugLungeTimer;
    private double lastSignTime;
    private double partnerStuckTimer;
    private double partnerLastX;
    private int partnerLastRoomId;
    private readonly List<Polygon2d>[] roomLightOccluders;

    public ManorSimulation(int seed = 4012, int nightNumber = 1, ManorSettings? settings = null, ManorLayoutData? layout = null)
    {
        Settings = settings ?? ManorDataLoader.LoadSettings();
        Layout = layout ?? ManorDataLoader.LoadLayout();
        roomLightOccluders = new List<Polygon2d>[Layout.Rooms.Length];
        for (int i = 0; i < roomLightOccluders.Length; i++)
            roomLightOccluders[i] = new List<Polygon2d>();
        Reset(seed, nightNumber, keepExtraHints: false);
    }

    public bool HasTrapIn(int roomId) => Spots.Any(s => s.HasTrap && s.RoomId == roomId);
    public bool IsRoomOpenThisNight(int roomId) => openRoomsThisNight.Contains(roomId);

    public void ApplySaveData(ManorSaveData save)
    {
        CaughtGhostCount = save.CaughtGhostCount;
        FunnyHatUnlocked = save.FunnyHatUnlocked;
        BelfryGiftOpened = save.BelfryGiftOpened;
        foreach (int r in save.CollectedStarRooms)
            if (r >= 0 && r < CollectedStars.Length) CollectedStars[r] = true;
    }

    public void Reset(int seed, int nightNumber = 1, bool keepExtraHints = false)
    {
        rngState = (uint)(seed * 747796405 + 2891336453);
        if (rngState == 0) rngState = 0x51A7F3C9u;

        CurrentNight = Layout.Nights.FirstOrDefault(n => n.NightNumber == nightNumber)
                       ?? Layout.Nights[0];
        openRoomsThisNight = new HashSet<int>(CurrentNight.OpenRoomIds);

        Tick = 0;
        Time = 0.0;
        LastStepMs = 0.0;
        Flames = Settings.MaxFlames;
        TrapsCarried = Settings.StartingTraps;
        if (!keepExtraHints) ExtraHints = 0;
        Outcome = VillaRoundOutcome.InProgress;

        BelfryLeverHeldTimer = 0.0;
        BelfryGateBolted = false;
        BelfryTrapCollected = false;
        GiftLetterRequested = false;
        FireworksAge = -1.0;
        FreeRoam = false;
        ResetToys();
        HoldsDone = 0;
        RecentColdStep = -1;
        recentColdTimer = 0.0;
        PartnerGoingToLever = false;
        DumbwaiterRopeSwing = 0.0;
        DollInLight = false;
        BroomSpotId = -1;
        DollSlipCount = 0;
        dollDarkTimer = BroomAge = 0.0;

        ActiveCritterKind = 0;
        CritterRoomId = -1;
        CritterTimer = 0.0;
        critterSpawnTimer = NextDouble(11.0, 20.0);

        SettingTrapSpotId = -1;
        SettingTrapTimer = 0.0;
        SlidingLinkId = -1;
        SlidingLinkTimer = 0.0;

        Player2Active = false;
        PartnerWaiting = false;
        InitChild(Player1, Layout.StartRoomId, Layout.StartP1X, 1);
        InitChild(Player2, Layout.StartRoomId, Layout.StartP2X, 1);

        VisitedRooms = new bool[Layout.Rooms.Length];
        if (CollectedStars.Length != Layout.Rooms.Length)
            CollectedStars = new bool[Layout.Rooms.Length];
        VisitedRooms[Layout.StartRoomId] = true;

        var lampsList = new List<ManorLampState>();
        foreach (var r in Layout.Rooms)
        {
            foreach (var l in r.Lamps)
                lampsList.Add(new ManorLampState { Id = l.Id, RoomId = r.Id, X = l.X, Y = l.Y, Lit = l.StartsLit });
        }
        Lamps = lampsList.ToArray();

        Links = Layout.Links.Select(l => new ManorLinkState
        {
            Id = l.Id,
            Kind = l.Kind,
            RoomA = l.RoomA, XA = l.XA, YA = l.YA, LabelADe = l.LabelADe,
            RoomB = l.RoomB, XB = l.XB, YB = l.YB, LabelBDe = l.LabelBDe,
            GhostCanUse = l.GhostCanUse,
            IsOpen = l.StartsOpen,
            IsUnlocked = l.StartsUnlocked,
            SlideFraction = l.StartsOpen ? 1.0 : 0.0,
            DoorAnim = l.StartsOpen ? 1.0 : 0.0
        }).ToArray();

        Spots = Layout.Spots.Select(s => new ManorSpotState
        {
            Id = s.Id,
            RoomId = s.RoomId,
            X = s.X, Y = s.Y, W = s.W, H = s.H,
            PerchX = s.PerchX, PerchY = s.PerchY,
            Shape = s.Shape, NameDe = s.NameDe, TraceDe = s.TraceDe,
            Neighbors = s.Neighbors.ToArray(),
            HasTrap = false
        }).ToArray();

        Footprints.Clear();
        TickAudioEvents.Clear();

        // Pick ghost favorite spots ONLY from hunting rooms open this night
        var validSpotIds = Spots.Where(s => openRoomsThisNight.Contains(s.RoomId)).Select(s => s.Id).ToList();
        for (int i = validSpotIds.Count - 1; i > 0; i--)
        {
            int j = NextInt(i + 1);
            (validSpotIds[i], validSpotIds[j]) = (validSpotIds[j], validSpotIds[i]);
        }
        int favCount = Math.Min(Settings.GhostFavoriteSpotCount, validSpotIds.Count);
        FavoriteSpotIds = validSpotIds.Take(favCount).ToArray();

        // Prefer starting the ghost away from the entry foyer so the first search feels exciting
        int startIdx = FavoriteSpotIds.FirstOrDefault(id => Spots[id].RoomId != Layout.StartRoomId);
        if (startIdx == 0 && Spots[0].RoomId == Layout.StartRoomId && FavoriteSpotIds.Length > 1)
            startIdx = FavoriteSpotIds[1];
        CurrentSpotId = startIdx;
        var gs = Spots[CurrentSpotId];
        GhostRoomId = gs.RoomId;
        GhostX = gs.X;
        GhostY = gs.Y + 1.15;
        PrevGhostX = GhostX;
        PrevGhostY = GhostY;
        GhostPhase = VillaGhostPhase.Calm;
        GhostRevealFlashTimer = 0.0;
        GhostInBeam = false;
        FrightCooldown = 0.0;
        HuntTimer = 0.0;
        PostHuntBreakTimer = 0.0;

        TrappedSpotId = -1;
        TugProgressSec = 0.0;
        TugBeamLostTimer = 0.0;
        TugArrivalTimer = 0.0;
        TugEngaged = false;
        TugLungeState = 0;
        HitStopTimer = 0.0;
        ScreenShakeTimer = 0.0;
        SparkBurstTimer = 0.0;

        ghostPath.Clear();
        ghostPathStep = 0;
        double stayMult = Math.Max(0.4, CurrentNight.StayDurationMult);
        double sndMult = Math.Max(0.4, CurrentNight.SoundIntervalMult);
        ghostStayTimer = NextDouble(Settings.GhostStayMinSec * 0.5 * stayMult, Settings.GhostStayMaxSec * 0.75 * stayMult);
        ghostSoundTimer = NextDouble(1.8 * sndMult, 3.2 * sndMult);
        ghostDisturbanceTimer = NextDouble(Settings.GhostDisturbanceMinSec * sndMult, Settings.GhostDisturbanceMaxSec * sndMult);
        localTracePulseTimer = 1.2;
        ghostPauseTimer = ghostAnswerCooldown = ghostListenedTimer = ghostRerouteCooldown = ghostLitTimer = ghostLightCooldown = ghostHotTimer = ghostHotCooldown = 0.0;
        ghostPausedLinkId = GhostPeekRoomId = -1;
        ghostLuring = false;
        lastMood = GhostMood.None;
        partnerRemarks.Clear();
        GhostPeekCount = GhostRerouteCount = GhostAnswerCount = GhostLightFleeCount = GhostLureCount = 0;
        freeNoTrapWarningUsed = false;
        ghostFootprintAccum = 0.0;

        ThermometerStep = 0;
        EarReading = EarDirection.None;
        EarReady = false;
        LastSound = new(VillaSignKind.None, 0.0, 0.0, -10.0, -1);
        LastSoundVertical = 0;
        LastSoundLabelDe = "";
        PartnerSpeechDe = ExtraHints > 0
            ? "Tipp: Die Falle muss NEBEN den Geist, nicht auf ihn drauf!"
            : $"Nacht {CurrentNight.NightNumber}: {CurrentNight.GhostNameDe}! {CurrentNight.HabitHintDe}";
        PartnerSpeechTimer = ExtraHints > 0 ? 7.0 : 0.0; // the host shows the night title card instead
        feedback = $"Nacht {CurrentNight.NightNumber}: {CurrentNight.GhostNameDe}. {CurrentNight.HabitHintDe}";
        LastFeedbackTimer = 0.0;
        LastFeedbackWarning = false;

        FrightCount = 0;
        TrapSnapCount = 0;
        DoorSlamCount = 0;
        SecretUseCount = 0;
        lastSignTime = 0.0;
        MaxSignGapSec = 0.0;
        partnerStuckTimer = 0.0;
        partnerLastX = Player2.X;
        partnerLastRoomId = Player2.RoomId;

        RebuildRoomOccluders();
        RecomputeVisibility();
    }

    /// <summary>Starts the party after the last night: everybody meets in the entrance hall and may walk around.</summary>
    public void BeginCelebration()
    {
        if (Outcome != VillaRoundOutcome.Won || FreeRoam) return;
        FreeRoam = true;
        SettingTrapSpotId = -1;
        SlidingLinkId = -1;
        Footprints.Clear();
        foreach (var l in Lamps)
            if (l.RoomId == Layout.StartRoomId) l.Lit = true;
        foreach (var (c, x, f) in new[] { (Player1, 15.2, -1), (Player2, 12.6, 1) })
        {
            c.RoomId = Layout.StartRoomId; c.X = x; c.Y = 0; c.Vx = 0; c.Vy = 0; c.Facing = f; c.Grounded = true;
            c.PrevRoomId = c.RoomId; c.PrevX = c.X; c.PrevY = 0;
            c.RoomFadeTimer = Settings.RoomFadeSec;
            c.CheerTimer = 4.0;
        }
        SetFeedback("Frohe Weihnachten! Alle Geister feiern mit euch.", 6.0);
        SetPartnerSpeech("Guck mal, sie tanzen!", 5.0);
    }

    public void LeavePlayer2()
    {
        Player2Active = false;
        PartnerWaiting = false;
        Player2.BeamHeld = false;
        SetPartnerSpeech("Ich folge dir wieder!", 2.5);
        SetFeedback(RemoteSecondPlayer ? "Spieler 2 ist weg. Der Computer hilft dir wieder." : "Spieler 2 macht Pause. Eine Pfeiltaste holt Spieler 2 zurück.", 4.0);
    }

    private static void InitChild(ManorChildState c, int roomId, double x, int facing)
    {
        c.RoomId = roomId; c.X = x; c.Y = 0.0; c.Vx = 0.0; c.Vy = 0.0;
        c.Facing = facing; c.Grounded = true; c.AimAngleRad = 0.0;
        c.BeamHeld = false; c.InstrumentHeld = false;
        c.PortalCooldown = 0; c.StillTimer = 0;
        c.RoomFadeTimer = 0; c.DoorPushTimer = 0; c.IdleTimer = 0; c.FrightPoseTimer = 0; c.CheerTimer = 0; c.StepPhase = 0;
        c.PrevRoomId = roomId; c.PrevX = x; c.PrevY = 0.0; c.PrevAim = 0.0;
    }

    private uint NextUInt()
    {
        uint x = rngState;
        x ^= x << 13;
        x ^= x >> 17;
        x ^= x << 5;
        rngState = x;
        return x;
    }

    private int NextInt(int max) => max <= 1 ? 0 : (int)(NextUInt() % (uint)max);
    private double NextDouble01() => (NextUInt() & 0x00FFFFFFu) / 16777216.0;
    private double NextDouble(double a, double b) => a + (b - a) * NextDouble01();

    private void EmitAudioEvent(int bit, int roomId, double localX, double localY, int aux = 0)
    {
        var r = Rooms[roomId];
        TickAudioEvents.Add(new VillaAudioEvent(bit, r.WorldX + localX, r.WorldY + localY, 0, aux));
    }

    private static readonly (Regex From, string To)[] SheWords = new (string, string)[]
    {
        ("Er", "Sie"), ("er", "sie"), ("ihn", "sie"), ("ihm", "ihr"), ("sein", "ihr"), ("dem Geist", "der Hexe"), ("(der|den) Geist", "die Hexe"), ("(Der|Den) Geist", "Die Hexe")
    }.Select(w => (new Regex($@"\b{w.Item1}\b", RegexOptions.CultureInvariant), w.Item2)).ToArray();

    /// <summary>The texts speak of "him"; tonight's ghost may be a "her".</summary>
    public string ForGhost(string textDe)
    {
        if (!GhostIsDoll) return textDe;
        foreach (var (from, to) in SheWords) textDe = from.Replace(textDe, to);
        return textDe;
    }

    private void SetFeedback(string msgDe, double sec = 4.5, bool warning = false)
    {
        feedback = ForGhost(msgDe);
        LastFeedbackTimer = sec;
        LastFeedbackWarning = warning;
    }

    private void SetPartnerSpeech(string msgDe, double sec = 3.2)
    {
        PartnerSpeechDe = ForGhost(msgDe);
        PartnerSpeechTimer = sec;
    }

    public (double wx, double wy) ToGlobalPos(int roomId, double localX, double localY)
    {
        var r = Rooms[roomId];
        return (r.WorldX + localX, r.WorldY + localY);
    }

    public void StepFixed(in VillaV2FrameInput input, bool computeRenderVisibility = true)
    {
        long t0 = Stopwatch.GetTimestamp();
        double dt = Settings.FixedDt;
        TickAudioEvents.Clear();

        Player1.PrevRoomId = Player1.RoomId; Player1.PrevX = Player1.X; Player1.PrevY = Player1.Y; Player1.PrevAim = Player1.AimAngleRad;
        Player2.PrevRoomId = Player2.RoomId; Player2.PrevX = Player2.X; Player2.PrevY = Player2.Y; Player2.PrevAim = Player2.AimAngleRad;
        PrevGhostX = GhostX; PrevGhostY = GhostY;

        Tick++;
        Time += dt;

        // Visual feedback timers always tick
        if (ScreenShakeTimer > 0) ScreenShakeTimer = Math.Max(0, ScreenShakeTimer - dt);
        if (SparkBurstTimer > 0) SparkBurstTimer = Math.Max(0, SparkBurstTimer - dt);
        if (PartnerSpeechTimer > 0) PartnerSpeechTimer = Math.Max(0, PartnerSpeechTimer - dt);
        if (LastFeedbackTimer > 0) LastFeedbackTimer = Math.Max(0, LastFeedbackTimer - dt);
        if (Player1.RoomFadeTimer > 0) Player1.RoomFadeTimer = Math.Max(0, Player1.RoomFadeTimer - dt);
        if (Player2.RoomFadeTimer > 0) Player2.RoomFadeTimer = Math.Max(0, Player2.RoomFadeTimer - dt);
        if (Player1.FrightPoseTimer > 0) Player1.FrightPoseTimer = Math.Max(0, Player1.FrightPoseTimer - dt);
        if (Player2.FrightPoseTimer > 0) Player2.FrightPoseTimer = Math.Max(0, Player2.FrightPoseTimer - dt);
        if (Player1.CheerTimer > 0) Player1.CheerTimer = Math.Max(0, Player1.CheerTimer - dt);
        if (Player2.CheerTimer > 0) Player2.CheerTimer = Math.Max(0, Player2.CheerTimer - dt);
        foreach (var l in Links)
        {
            if (l.SlamTimer > 0) l.SlamTimer = Math.Max(0, l.SlamTimer - dt);
            double targetAnim = l.IsOpen ? 1.0 : 0.0;
            l.DoorAnim = MoveToward(l.DoorAnim, targetAnim, dt * 4.5);
        }
        foreach (var s in Spots)
        {
            if (s.TraceTimer > 0) s.TraceTimer = Math.Max(0, s.TraceTimer - dt);
            if (s.ColdTimer > 0) s.ColdTimer = Math.Max(0, s.ColdTimer - dt);
        }
        if (DumbwaiterRopeSwing > 0) DumbwaiterRopeSwing = Math.Max(0, DumbwaiterRopeSwing - dt);

        // Belfry lever countdown & gate state (stays permanently open once bolted!)
        if (BelfryLeverHeldTimer > 0)
            BelfryLeverHeldTimer = Math.Max(0, BelfryLeverHeldTimer - dt);
        if (Layout.BelfryGateLinkId >= 0 && Layout.BelfryGateLinkId < Links.Length)
        {
            var gate = Links[Layout.BelfryGateLinkId];
            bool openNow = BelfryGateBolted || BelfryLeverHeldTimer > 0.01;
            gate.IsOpen = openNow;
            gate.IsUnlocked = openNow;
        }

        if (Outcome != VillaRoundOutcome.InProgress && !FreeRoam)
        {
            if (computeRenderVisibility) RecomputeVisibility();
            LastStepMs = (Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency;
            return;
        }

        // Brief dramatic hit-stop freeze when the trap snaps shut (Block C #10!)
        if (HitStopTimer > 0)
        {
            HitStopTimer = Math.Max(0, HitStopTimer - dt);
            if (computeRenderVisibility) RecomputeVisibility();
            LastStepMs = (Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency;
            return;
        }

        var p1In = input.Player1;
        var p2In = input.Player2;

        // Drop-in 2P join
        if (!Player2Active && (input.Player2Active || Math.Abs(p2In.MoveX) > 0.1 || p2In.UsePressed || p2In.PokePressed || p2In.TrapPressed || p2In.UpPressed || p2In.DownPressed || p2In.HookPressed))
        {
            Player2Active = true;
            Player2.IdleTimer = 0.0;
            PartnerWaiting = false;
            PartnerGoingToLever = false;
            if (Time > 1.0) // not again when a signed-on player 2 enters the next night
            {
                SetFeedback(RemoteSecondPlayer ? "Spieler 2 ist dabei! Jetzt jagt ihr zu zweit."
                    : "Spieler 2 ist dabei! Laufen mit den Pfeiltasten, [Enter] benutzt, [N] stellt die Falle.", 6.0);
                // The first key only signs on. It must not send the second child up a staircase at once.
                p2In = p2In with { UsePressed = false, PokePressed = false, TrapPressed = false, UpPressed = false, DownPressed = false, HookPressed = false };
            }
        }

        if (p1In.PartnerTogglePressed && !Player2Active)
        {
            PartnerWaiting = !PartnerWaiting;
            PartnerGoingToLever = false;
            SetPartnerSpeech(PartnerWaiting ? "Ich warte hier und passe auf!" : "Ich komme mit!", 2.5);
        }

        // A player 2 who walked away from the keyboard hands the figure back to the computer partner.
        if (Player2Active)
        {
            bool any = p2In.InstrumentHeld || Math.Abs(p2In.MoveX) > 0.1 || p2In.UsePressed || p2In.PokePressed || p2In.TrapPressed || p2In.UpPressed || p2In.DownPressed || p2In.HookPressed;
            Player2.IdleTimer = any ? 0.0 : Player2.IdleTimer + dt;
        }

        // Step Player 1
        StepChild(Player1, p1In, dt, isPlayer1: true);

        // Step Player 2 (human or smart computer partner)
        VillaV2PlayerInput effP2 = Player2Active ? p2In : ComputePartnerInput(dt);
        StepChild(Player2, effP2, dt, isPlayer1: false);

        // Collect hidden golden star per room!
        CheckStarPickup(Player1);
        CheckStarPickup(Player2);

        // Progress timed trap setting (0.85 s) and secret bookcase/wardrobe sliding (1.3 s)
        StepTimedActions(dt);

        // Harmless living-house critters (cat, mouse, owl with clearly distinct sounds!)
        StepCritters(dt);
        StepFireworks(dt);

        // Update footprints fade
        for (int i = Footprints.Count - 1; i >= 0; i--)
        {
            Footprints[i].Age += dt;
            if (Footprints[i].Age >= Footprints[i].MaxAge)
                Footprints.RemoveAt(i);
        }

        // Update Ghost AI
        if (!FreeRoam) StepGhost(p1In, dt);

        StepToys(dt);
        StepTeaser(dt);

        // Update Instruments (Thermometer + Partner Ear Trumpet)
        if (!FreeRoam) UpdateInstruments();
        else { ThermometerStep = 0; EarReading = EarDirection.None; EarReady = false; }
        if (Player1.InstrumentHeld) { RecentColdStep = ThermometerStep; recentColdTimer = 7.0; }
        else if (recentColdTimer > 0 && (recentColdTimer -= dt) <= 0) RecentColdStep = -1;

        // Update sign gap metric
        double gap = Time - lastSignTime;
        if (gap > MaxSignGapSec) MaxSignGapSec = gap;

        if (computeRenderVisibility) RecomputeVisibility();
        LastStepMs = (Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency;
    }

    private void StepFireworks(double dt)
    {
        if (FireworksAge < 0) return;
        double before = FireworksAge;
        FireworksAge += dt;
        int k = Math.Max(0, (int)((before - 1.5) / 1.25));
        for (; FireworkBurstAt(k) <= FireworksAge; k++)
            if (FireworkBurstAt(k) > before) EmitAudioEvent(VillaSoundEngine.EventFirework, Layout.BelfryGiftRoomId, 21.0, 9.0, k);
        if (FireworksAge > FireworksSec) FireworksAge = -1.0;
    }

    private void StepCritters(double dt)
    {
        if (ActiveCritterKind > 0)
        {
            CritterTimer -= dt;
            if (ActiveCritterKind == 2) // Mouse scurries quickly across floorboards
                CritterX = Math.Clamp(CritterX + CritterDir * 5.2 * dt, 1.5, Layout.RoomWidth - 1.5);
            if (CritterTimer <= 0)
            {
                ActiveCritterKind = 0;
                CritterRoomId = -1;
                critterSpawnTimer = NextDouble(18.0, 32.0);
            }
            return;
        }

        critterSpawnTimer -= dt;
        if (critterSpawnTimer <= 0 && (GhostPhase == VillaGhostPhase.Calm || FreeRoam))
        {
            int r = Player1.RoomId;
            string key = Rooms[r].Key;
            int kind = key is "kitchen" or "cellar" ? 2
                     : key is "library" or "clockloft" or "conservatory" or "belfry" ? 3
                     : 1;
            ActiveCritterKind = kind;
            CritterRoomId = r;
            CritterDir = NextInt(2) == 0 ? 1.0 : -1.0;
            CritterX = kind == 3 ? 14.0 : (CritterDir > 0 ? 4.5 : Layout.RoomWidth - 4.5);
            CritterTimer = kind == 2 ? 3.2 : 4.6;
            int evBit = kind == 1 ? VillaSoundEngine.EventCritterCat
                      : kind == 2 ? VillaSoundEngine.EventCritterMouse
                      : VillaSoundEngine.EventCritterOwl;
            EmitAudioEvent(evBit, r, CritterX, kind == 3 ? 4.5 : 0.4);
        }
    }

    private void StepChild(ManorChildState c, in VillaV2PlayerInput inp, double dt, bool isPlayer1)
    {
        if (c.PortalCooldown > 0) c.PortalCooldown = Math.Max(0, c.PortalCooldown - dt);
        c.BeamHeld = isPlayer1 && inp.BeamHeld;
        c.InstrumentHeld = inp.InstrumentHeld;

        double maxSpd = c.BeamHeld ? Settings.FocusMoveSpeed : Settings.MoveSpeed;
        double targetVx = Math.Clamp(inp.MoveX, -1.0, 1.0) * maxSpd;
        double accel = c.Grounded ? Settings.GroundAccel : Settings.AirAccel;

        if (c.Vx < targetVx) c.Vx = Math.Min(targetVx, c.Vx + accel * dt);
        else if (c.Vx > targetVx) c.Vx = Math.Max(targetVx, c.Vx - accel * dt);

        if (Math.Abs(inp.MoveX) > 0.1) c.Facing = inp.MoveX > 0 ? 1 : -1;

        if (inp.HasAim)
        {
            double dx = inp.AimX - c.X;
            double dy = inp.AimY - (c.Y + 1.05);
            if (dx * dx + dy * dy > 0.01)
            {
                c.AimAngleRad = Math.Atan2(dy, dx);
                if (Math.Abs(inp.MoveX) < 0.1 && Math.Abs(dx) > 0.25)
                    c.Facing = dx >= 0 ? 1 : -1;
            }
        }
        else
        {
            c.AimAngleRad = c.Facing >= 0 ? 0.08 : Math.PI - 0.08;
        }

        c.Vy = Math.Max(-Settings.MaxFallSpeed, c.Vy - Settings.Gravity * dt);

        double prevX = c.X;
        c.X += c.Vx * dt;
        c.Y += c.Vy * dt;
        if (c.Y <= 0.0) { c.Y = 0.0; c.Vy = 0.0; c.Grounded = true; }

        // Check walking straight through an OPEN SideDoor or open BelfryGate at the left/right room edge!
        bool pushingDoor = false;
        if (c.PortalCooldown <= 0)
        {
            foreach (var link in Links)
            {
                if (link.Kind is not ("SideDoor" or "BelfryGate") || !link.IsUnlocked || !link.ConnectsRoom(c.RoomId)) continue;
                int dstR = link.OtherRoom(c.RoomId);
                if (!IsRoomOpenThisNight(dstR)) continue;
                double ex = link.EndpointX(c.RoomId);
                bool rightEdge = ex > Layout.RoomWidth * 0.5;
                if (!link.IsOpen)
                {
                    // Keep walking against a closed door and it swings open: nobody has to search for a key first.
                    if (link.Kind != "SideDoor") continue;
                    bool pushing = rightEdge ? c.X >= Layout.RoomWidth - 1.15 && inp.MoveX > 0.1 : c.X <= 1.15 && inp.MoveX < -0.1;
                    if (!pushing) continue;
                    pushingDoor = true;
                    c.DoorPushTimer += dt;
                    if (c.DoorPushTimer < Settings.DoorPushSec) continue;
                    link.IsOpen = true;
                    RebuildRoomOccluders();
                    EmitAudioEvent(VillaV2Simulation.EventDoorToggle, c.RoomId, ex, 1.2, 1);
                }
                if ((rightEdge && c.X >= Layout.RoomWidth - 1.15 && inp.MoveX > 0.1) ||
                    (!rightEdge && c.X <= 1.15 && inp.MoveX < -0.1))
                {
                    if (link.Kind == "BelfryGate" && !BelfryGateBolted)
                        BoltBelfryGateOpen();
                    TraverseLink(c, link);
                    return;
                }
            }
        }

        if (!pushingDoor) c.DoorPushTimer = 0.0;
        c.X = Math.Clamp(c.X, 1.0, Layout.RoomWidth - 1.0);

        double moved = Math.Abs(c.X - prevX);
        if (c.Grounded && moved > 1e-4)
        {
            c.StillTimer = 0.0;
            c.StepPhase += moved * 2.2;
        }
        else
        {
            c.StillTimer += dt;
        }

        // Stairs, Dumbwaiter (W up / S down), Trapdoor, BackDoors, Open SecretPassages & Open SideDoors via W / S
        if (c.PortalCooldown <= 0 && (inp.UpPressed || inp.DownPressed))
        {
            // Check Dumbwaiter first (Küche x=18.2 connects BOTH down to Keller and up to Uhrenboden!)
            var dw = FindDirectionalLink(c.RoomId, c.X, Settings.InteractRange, "Dumbwaiter", preferUp: inp.UpPressed && !inp.DownPressed);
            if (dw != null && IsRoomOpenThisNight(dw.OtherRoom(c.RoomId)))
            {
                DumbwaiterRopeSwing = 1.6;
                SecretUseCount++;
                TraverseLink(c, dw);
                return;
            }

            var nearLink = FindNearestLink(c.RoomId, c.X, Settings.InteractRange, onlyOpenRooms: true);
            if (nearLink != null && nearLink.IsUnlocked)
            {
                if (nearLink.Kind is "Stairs" or "Trapdoor" && nearLink.IsOpen)
                {
                    int otherRoom = nearLink.OtherRoom(c.RoomId);
                    bool goesUp = Rooms[otherRoom].FloorLevel > Rooms[c.RoomId].FloorLevel;
                    if ((goesUp && inp.UpPressed) || (!goesUp && inp.DownPressed) || inp.UpPressed)
                    {
                        if (nearLink.Kind == "Trapdoor") SecretUseCount++;
                        TraverseLink(c, nearLink);
                        return;
                    }
                }
                else if (nearLink.Kind == "SideDoor" && inp.UpPressed)
                {
                    if (!nearLink.IsOpen)
                    {
                        nearLink.IsOpen = true;
                        RebuildRoomOccluders();
                        EmitAudioEvent(VillaV2Simulation.EventDoorToggle, c.RoomId, nearLink.EndpointX(c.RoomId), 1.2, 1);
                    }
                    TraverseLink(c, nearLink);
                    return;
                }
                else if (nearLink.Kind == "BelfryGate" && nearLink.IsOpen && inp.UpPressed)
                {
                    if (!BelfryGateBolted) BoltBelfryGateOpen();
                    TraverseLink(c, nearLink);
                    return;
                }
                else if (nearLink.Kind is "BackDoor" or "SecretPassage" && nearLink.IsOpen && inp.UpPressed)
                {
                    if (nearLink.Kind == "SecretPassage") SecretUseCount++;
                    TraverseLink(c, nearLink);
                    return;
                }
            }
        }

        // Dedicated T (P1) / N (P2): Set or pick up trap at nearest hiding spot! (Zero conflict with E!)
        if (inp.TrapPressed)
            HandleTrapAction(c);

        // Hook (Enter for P2): pulls Belfry lever!
        // Everywhere else Enter means "use", so player 2 needs only one key (and no Shift, which opens a Windows dialog
        // when it is pressed five times).
        if (inp.HookPressed && !TryPullBelfryLever(c) && !inp.UsePressed)
            HandleUseAction(c);

        // Context-sensitive E (Use): Belfry gift/trap/lever -> Trapdoor unlatch -> Secret slide -> SideDoor -> Lamp -> open link
        if (inp.UsePressed)
            HandleUseAction(c);

        // a tap on a playful thing: never a door, a secret, a lamp or the lever
        if (inp.PokePressed)
            PokeToy(c);
    }

    /// <summary>
    /// Two children share the work: the lighter child has the lantern and the thermometer, the tinkerer the ear trumpet
    /// and the traps. Whoever plays alone does everything, the computer partner listens.
    /// </summary>
    public bool MaySetTraps(ManorChildState c) => !Player2Active || c == Player2;

    private void HandleTrapAction(ManorChildState c)
    {
        if (FreeRoam) return;
        if (GhostPhase == VillaGhostPhase.TrappedTugOfWar) return;
        if (!MaySetTraps(c))
        {
            SetFeedback("Die Falle stellt das Tüftlerkind.", 2.5);
            return;
        }
        ManorSpotState? bestSpot = null;
        double bestSpotDist = Settings.InteractRange;
        foreach (var s in Spots)
        {
            if (s.RoomId != c.RoomId) continue;
            double d = Math.Abs(c.X - s.X);
            if (d <= bestSpotDist) { bestSpotDist = d; bestSpot = s; }
        }
        if (bestSpot == null)
        {
            SetFeedback(Say("Hier ist kein Versteck. Geh ein Stück weiter, dann [T].", "Hier ist kein Versteck. Geh in einen Raum weiter."), 2.5);
            return;
        }
        ToggleOrStartTrapAtSpot(bestSpot);
    }

    private bool TryPullBelfryLever(ManorChildState c)
    {
        if (c.RoomId != Layout.BelfryLeverRoomId || !IsRoomOpenThisNight(Layout.BelfryGiftRoomId)) return false;
        if (Math.Abs(c.X - Layout.BelfryLeverX) > Settings.InteractRange + 0.4) return false;
        BelfryLeverHeldTimer = 6.0;
        EmitAudioEvent(VillaV2Simulation.EventLeverPull, c.RoomId, Layout.BelfryLeverX, 1.5);
        if (!BelfryGateBolted)
            SetFeedback("Das Tor zum Glockenturm geht auf. Schnell hindurch!", 4.5);
        return true;
    }

    private void BoltBelfryGateOpen()
    {
        BelfryGateBolted = true;
        PartnerGoingToLever = false;
        if (Layout.BelfryGateLinkId >= 0 && Layout.BelfryGateLinkId < Links.Length)
        {
            Links[Layout.BelfryGateLinkId].IsOpen = true;
            Links[Layout.BelfryGateLinkId].IsUnlocked = true;
        }
        EmitAudioEvent(VillaV2Simulation.EventGateBolt, Layout.BelfryLeverRoomId, 26.2, 1.4);
        SetFeedback("Geschafft, das Tor bleibt jetzt offen. Was glitzert da oben?", 5.0);
        SetPartnerSpeech("Das Tor bleibt offen!", 3.0);
    }

    private void HandleUseAction(ManorChildState c)
    {
        // 1. Belfry rewards inside Glockenturm (Room 8): Christmas Gift Box & 2nd Trap!
        if (c.RoomId == Layout.BelfryGiftRoomId)
        {
            if (BelfryTrapWaiting && Math.Abs(c.X - Layout.BelfryRewardTrapX) <= Settings.InteractRange)
            {
                BelfryTrapCollected = true;
                TrapsCarried = Math.Min(Settings.MaxTraps, TrapsCarried + 1);
                EmitAudioEvent(VillaV2Simulation.EventTrapPickup, c.RoomId, Layout.BelfryRewardTrapX, 0.8);
                SetFeedback("Eine zweite Falle! Jetzt könnt ihr zwei Fluchtwege sperren.", 5.0);
                return;
            }
            if (Math.Abs(c.X - Layout.BelfryGiftX) <= Settings.InteractRange)
            {
                BelfryGiftOpened = true;
                GiftLetterRequested = true;
                FireworksAge = 0.0;
                EmitAudioEvent(VillaV2Simulation.EventGhostCaught, c.RoomId, Layout.BelfryGiftX, 1.0);
                SetFeedback("Ein Geschenk für euch!", 4.5);
                return;
            }
        }

        // 2. Belfry lever in Uhrenboden (Room 7)
        if (TryPullBelfryLever(c))
            return;

        // 3. Locked BelfryGate: in solo mode, tell Computer Partner to pull the lever automatically!
        var nearLink = FindNearestLink(c.RoomId, c.X, Settings.InteractRange, onlyOpenRooms: true);
        if (nearLink != null && nearLink.Kind == "BelfryGate")
        {
            if (BelfryGateBolted || BelfryLeverHeldTimer > 0.01)
            {
                if (!BelfryGateBolted) BoltBelfryGateOpen();
                TraverseLink(c, nearLink);
            }
            else if (!Player2Active)
            {
                PartnerGoingToLever = true;
                PartnerWaiting = false;
                SetPartnerSpeech("Ich ziehe den Hebel für dich!", 3.2);
                SetFeedback("Warte am Tor, gleich geht es auf.", 3.5);
            }
            else
            {
                SetFeedback("Einer muss am Hebel ziehen, der andere läuft durchs Tor.", 4.0);
            }
            return;
        }

        // 4. Kitchen Trapdoor (unlatch from above in Küche with E, then stays open!)
        if (nearLink != null && nearLink.Kind == "Trapdoor" && !nearLink.IsOpen)
        {
            if (c.RoomId == nearLink.RoomA)
            {
                nearLink.IsOpen = true;
                EmitAudioEvent(VillaV2Simulation.EventTrapdoorOpen, c.RoomId, nearLink.EndpointX(c.RoomId), 0.2);
                SetFeedback("Die Falltür ist offen, eine Abkürzung in den Keller!", 4.5);
                SetPartnerSpeech("Falltür offen!", 2.5);
            }
            else
            {
                SetFeedback("Der Riegel ist oben in der Küche.", 3.5);
            }
            return;
        }

        // 5. Closed SecretPassage (revolving bookcase or bedroom wardrobe): start 1.3 s slide
        double nearLinkDist = nearLink != null ? Math.Abs(c.X - nearLink.EndpointX(c.RoomId)) : double.MaxValue;
        if (nearLink != null && nearLink.Kind == "SecretPassage" && !nearLink.IsOpen && nearLinkDist <= 2.2)
        {
            if (SlidingLinkId < 0)
            {
                SlidingLinkId = nearLink.Id;
                SlidingLinkTimer = 0.0;
                EmitAudioEvent(VillaV2Simulation.EventSecretSlide, c.RoomId, nearLink.EndpointX(c.RoomId), 1.2);
            }
            return;
        }

        // 6. SideDoor: open or close
        if (nearLink != null && nearLink.Kind == "SideDoor")
        {
            nearLink.IsOpen = !nearLink.IsOpen;
            RebuildRoomOccluders();
            EmitAudioEvent(VillaV2Simulation.EventDoorToggle, c.RoomId, nearLink.EndpointX(c.RoomId), 1.2, nearLink.IsOpen ? 1 : 0);
            SetFeedback(nearLink.IsOpen ? "Tür auf." : "Tür zu.", 1.6);
            return;
        }

        // 7. Unlit lamp in range: light it!
        int toy = (c == Player1 || Player2Active) ? ToyFor(c, nearLink) : -1; // never the computer partner
        foreach (var l in Lamps)
        {
            if (l.RoomId == c.RoomId && !l.Lit && Math.Abs(c.X - l.X) <= Settings.InteractRange)
            {
                l.Lit = true;
                EmitAudioEvent(VillaV2Simulation.EventLampLit, l.RoomId, l.X, l.Y);
                bool holdsHer = GhostIsDoll && GhostPhase == VillaGhostPhase.Calm && !GhostIsMovingCalm && l.RoomId == GhostRoomId && Math.Abs(GhostX - l.X) <= Settings.LampSafeRadius;
                SetFeedback(holdsHer ? "Gut! Im Lampenlicht bleibt sie sitzen, auch wenn du weggehst." : "Im Lampenlicht bist du vor dem Geist sicher.", 3.5);
                return;
            }
        }

        // 8. Something to poke, for the fun of it (never for the computer partner)
        if (toy >= 0)
        {
            PokeToy(c);
            return;
        }

        // 9. Open link fallback via E (Dumbwaiter, Trapdoor, SecretPassage, Stairs, BackDoor)
        if (nearLink != null && nearLink.IsOpen && nearLink.IsUnlocked && c.PortalCooldown <= 0)
        {
            if (nearLink.Kind is "SecretPassage" or "Trapdoor" or "Dumbwaiter") SecretUseCount++;
            if (nearLink.Kind == "Dumbwaiter") DumbwaiterRopeSwing = 1.6;
            TraverseLink(c, nearLink);
        }
    }

    private void ToggleOrStartTrapAtSpot(ManorSpotState spot)
    {
        if (spot.HasTrap)
        {
            spot.HasTrap = false;
            TrapsCarried++;
            EmitAudioEvent(VillaV2Simulation.EventTrapPickup, spot.RoomId, spot.X, 0.2);
            SetFeedback("Falle wieder eingesteckt.", 2.5);
            return;
        }
        if (TrapsCarried > 0 && SettingTrapSpotId < 0)
        {
            SettingTrapSpotId = spot.Id;
            SettingTrapTimer = 0.0;
        }
    }

    private void TraverseLink(ManorChildState c, ManorLinkState link)
    {
        int dstRoom = link.OtherRoom(c.RoomId);
        if (!IsRoomOpenThisNight(dstRoom)) return;
        double dstX = link.EndpointX(dstRoom);
        if (link.Kind is "SideDoor" or "BelfryGate")
            dstX = dstX < Layout.RoomWidth * 0.5 ? dstX + 1.0 : dstX - 1.0;

        c.RoomId = dstRoom;
        c.X = Math.Clamp(dstX, 1.4, Layout.RoomWidth - 1.4);
        c.Y = 0.0;
        c.Vx = 0.0;
        c.Vy = 0.0;
        c.PortalCooldown = 0.35;
        c.RoomFadeTimer = Settings.RoomFadeSec;
        VisitedRooms[dstRoom] = true;

        int evBit = link.Kind == "SecretPassage" ? VillaV2Simulation.EventSecretTraverse
                  : link.Kind == "Dumbwaiter" ? VillaV2Simulation.EventLeverPull
                  : VillaV2Simulation.EventBackDoor;
        EmitAudioEvent(evBit, dstRoom, c.X, 1.0);
    }

    private ManorLinkState? FindDirectionalLink(int roomId, double x, double maxRange, string kind, bool preferUp)
    {
        ManorLinkState? best = null;
        double bestD = maxRange;
        foreach (var l in Links)
        {
            if (l.Kind != kind || !l.ConnectsRoom(roomId)) continue;
            int other = l.OtherRoom(roomId);
            if (!IsRoomOpenThisNight(other)) continue;
            bool goesUp = Rooms[other].FloorLevel > Rooms[roomId].FloorLevel;
            if (goesUp != preferUp) continue;
            double d = Math.Abs(x - l.EndpointX(roomId));
            if (d <= bestD) { bestD = d; best = l; }
        }
        return best;
    }

    private ManorLinkState? FindNearestLink(int roomId, double x, double maxRange, bool onlyOpenRooms = true)
    {
        ManorLinkState? best = null;
        double bestD = maxRange;
        foreach (var l in Links)
        {
            if (!l.ConnectsRoom(roomId)) continue;
            if (onlyOpenRooms && !IsRoomOpenThisNight(l.OtherRoom(roomId))) continue;
            double d = Math.Abs(x - l.EndpointX(roomId));
            if (d <= bestD) { bestD = d; best = l; }
        }
        return best;
    }

    private void CheckStarPickup(ManorChildState c)
    {
        if (CollectedStars[c.RoomId]) return;
        var r = Rooms[c.RoomId];
        if (Math.Abs(c.X - r.StarX) <= 1.0)
        {
            CollectedStars[c.RoomId] = true;
            EmitAudioEvent(VillaSoundEngine.EventStar, c.RoomId, r.StarX, r.StarY);
            int total = CollectedStars.Count(x => x);
            if (total >= Rooms.Length)
            {
                FunnyHatUnlocked = true;
                SetFeedback($"Alle {Rooms.Length} Sterne gefunden! Ihr bekommt lustige Hüte!", 6.0);
            }
            else
            {
                SetFeedback($"Ein goldener Stern! Das sind {total} von {Rooms.Length}.", 3.5);
            }
        }
    }

    private void StepTimedActions(double dt)
    {
        if (SettingTrapSpotId >= 0)
        {
            var s = Spots[SettingTrapSpotId];
            bool p1Near = Player1.RoomId == s.RoomId && Math.Abs(Player1.X - s.X) <= Settings.InteractRange + 0.5;
            bool p2Near = Player2Active && Player2.RoomId == s.RoomId && Math.Abs(Player2.X - s.X) <= Settings.InteractRange + 0.5;
            if ((!p1Near && !p2Near) || TrapsCarried <= 0 || s.HasTrap)
            {
                SettingTrapSpotId = -1;
                SettingTrapTimer = 0.0;
            }
            else
            {
                SettingTrapTimer += dt;
                if (SettingTrapTimer >= Settings.TrapSetSec)
                {
                    s.HasTrap = true;
                    TrapsCarried--;
                    SettingTrapSpotId = -1;
                    SettingTrapTimer = 0.0;
                    EmitAudioEvent(VillaV2Simulation.EventTrapSet, s.RoomId, s.X, 0.2);

                    // If the player just placed a trap directly on the spot where the Calm ghost was hiding,
                    // startle the ghost so it slips 1 spot over (leaving bright footprints!) — turning the #1
                    // beginner confusion into an immediate "AHA! Flush it back into my trap!" moment!
                    if (GhostPhase == VillaGhostPhase.Calm && CurrentSpotId == s.Id)
                    {
                        var sameRoomNbs = s.Neighbors.Where(id => Spots[id].RoomId == s.RoomId && !Spots[id].HasTrap).ToList();
                        var fallbackNbs = s.Neighbors.Where(id => !Spots[id].HasTrap).ToList();
                        int slipTarget = sameRoomNbs.Count > 0 ? sameRoomNbs[NextInt(sameRoomNbs.Count)]
                                       : fallbackNbs.Count > 0 ? fallbackNbs[0] : -1;
                        if (slipTarget >= 0)
                        {
                            ghostPath.Clear();
                            ghostPath.Add(slipTarget);
                            ghostPathStep = 0;
                            if (GhostIsDoll) LeaveBroom();
                            GhostRevealFlashTimer = 1.1;
                            EmitAudioEvent(VillaV2Simulation.EventGhostSound, GhostRoomId, GhostX, GhostY);
                            string sideHint = Spots[slipTarget].RoomId != s.RoomId ? "nebenan" : Spots[slipTarget].X > s.X ? "rechts" : "links";
                            SetFeedback($"Huch! Der Geist saß genau hier und huscht nach {sideHint}. Geh hinter ihn und leuchte ihn zurück in die Falle!", 6.0);
                            SetPartnerSpeech($"Da ist er! Zum Versteck: {Spots[slipTarget].NameDe}!", 4.0);
                        }
                    }
                    else
                    {
                        SetFeedback(Say("Die Falle steht! Jetzt den Geist von der anderen Seite mit [Linksklick] anleuchten.", "Die Falle steht! Jetzt von der anderen Seite: Finger auf den Geist halten."), 5.0);
                        SetPartnerSpeech("Die Falle steht!", 2.5);
                    }
                }
            }
        }

        if (SlidingLinkId >= 0)
        {
            var l = Links[SlidingLinkId];
            bool p1Near = l.ConnectsRoom(Player1.RoomId) && Math.Abs(Player1.X - l.EndpointX(Player1.RoomId)) <= Settings.InteractRange + 0.6;
            bool p2Near = Player2Active && l.ConnectsRoom(Player2.RoomId) && Math.Abs(Player2.X - l.EndpointX(Player2.RoomId)) <= Settings.InteractRange + 0.6;
            if ((!p1Near && !p2Near) || l.IsOpen)
            {
                SlidingLinkId = -1;
                SlidingLinkTimer = 0.0;
            }
            else
            {
                SlidingLinkTimer += dt;
                l.SlideFraction = Math.Clamp(SlidingLinkTimer / Math.Max(0.1, Settings.SecretSlideSec), 0.0, 1.0);
                if (SlidingLinkTimer >= Settings.SecretSlideSec)
                {
                    l.IsOpen = true;
                    l.SlideFraction = 1.0;
                    SlidingLinkId = -1;
                    SlidingLinkTimer = 0.0;
                    SetFeedback("Ein Geheimgang! Hier passt kein Geist durch.", 4.8);
                    SetPartnerSpeech("Geheimgang offen!", 3.0);
                }
            }
        }
    }

    // -------------------------------------------------------------------------
    // Smart Computer Partner & Multi-Room Pathing (SteerChildTo)
    // -------------------------------------------------------------------------

    private VillaV2PlayerInput ComputePartnerInput(double dt)
    {
        // Solo Belfry puzzle: partner walks to Uhrenboden lever and pulls/holds it with the hook until gate is bolted!
        if (PartnerGoingToLever && !BelfryGateBolted && IsRoomOpenThisNight(Layout.BelfryGiftRoomId))
        {
            if (Player2.RoomId == Layout.BelfryLeverRoomId && Math.Abs(Player2.X - Layout.BelfryLeverX) <= 1.4)
            {
                partnerStuckTimer = 0.0;
                return new VillaV2PlayerInput(HookPressed: BelfryLeverHeldTimer < 3.0);
            }
            return SteerChildTo(Player2, Layout.BelfryLeverRoomId, Layout.BelfryLeverX, allowSecrets: true);
        }

        if (PartnerWaiting)
            return new VillaV2PlayerInput(InstrumentHeld: true);

        // Immediately stop walking and listen with the Ear Trumpet when Player 1 raises instruments in the same room!
        if (Player1.InstrumentHeld && Player2.RoomId == Player1.RoomId)
        {
            partnerStuckTimer = 0.0;
            return new VillaV2PlayerInput(InstrumentHeld: true);
        }

        double desiredX = Math.Clamp(Player1.X - Player1.Facing * Settings.PartnerFollowDistance, 1.8, Layout.RoomWidth - 1.8);
        if (Player2.RoomId == Player1.RoomId && Math.Abs(Player2.X - desiredX) <= 0.7)
        {
            partnerStuckTimer = 0.0;
            return new VillaV2PlayerInput(InstrumentHeld: true);
        }

        // Stuck safety hop (matches v1/v2 spec!)
        if (Player2.RoomId == partnerLastRoomId && Math.Abs(Player2.X - partnerLastX) < 0.05)
        {
            partnerStuckTimer += dt;
            if (partnerStuckTimer >= Settings.PartnerStuckHopSec)
            {
                partnerStuckTimer = 0.0;
                Player2.RoomId = Player1.RoomId;
                Player2.X = desiredX;
                Player2.Y = 0.0;
                EmitAudioEvent(VillaV2Simulation.EventPartnerPuff, Player2.RoomId, Player2.X, 1.0);
                return new VillaV2PlayerInput(InstrumentHeld: true);
            }
        }
        else
        {
            partnerStuckTimer = 0.0;
            partnerLastX = Player2.X;
            partnerLastRoomId = Player2.RoomId;
        }

        return SteerChildTo(Player2, Player1.RoomId, desiredX, allowSecrets: true);
    }

    /// <summary>
    /// Navigates a child cleanly across any open room, SideDoor, Staircase, Dumbwaiter, Trapdoor, or SecretPassage
    /// using BFS on the room graph (never reads hidden ghost data!).
    /// </summary>
    public VillaV2PlayerInput SteerChildTo(ManorChildState c, int targetRoomId, double targetX, bool allowSecrets)
    {
        if (c.RoomId == targetRoomId)
        {
            double dx = targetX - c.X;
            return Math.Abs(dx) > 0.45
                ? new VillaV2PlayerInput(MoveX: Math.Sign(dx))
                : new VillaV2PlayerInput();
        }

        var first = FirstLinkTowards(c.RoomId, targetRoomId, allowSecrets);
        return first == null ? default : SteerThroughLink(c, first);
    }

    /// <summary>The first door or stair of the shortest way between two rooms, or null.</summary>
    public ManorLinkState? FirstLinkTowards(int fromRoom, int targetRoomId, bool allowSecrets)
    {
        // BFS to find first link toward targetRoomId
        int nRooms = Rooms.Length;
        var prevRoom = new int[nRooms];
        var prevLink = new int[nRooms];
        Array.Fill(prevRoom, -1);
        Array.Fill(prevLink, -1);
        var q = new Queue<int>();
        prevRoom[fromRoom] = fromRoom;
        q.Enqueue(fromRoom);

        while (q.Count > 0)
        {
            int cur = q.Dequeue();
            if (cur == targetRoomId) break;
            foreach (var l in Links)
            {
                if (!l.ConnectsRoom(cur) || !l.IsUnlocked) continue;
                int nxt = l.OtherRoom(cur);
                if (!IsRoomOpenThisNight(nxt)) continue;
                if (l.Kind is "SecretPassage" or "Trapdoor" && (!allowSecrets || !l.IsOpen)) continue;
                if (l.Kind == "Dumbwaiter" && !allowSecrets) continue;
                if (l.Kind == "BelfryGate" && !l.IsOpen) continue;
                if (prevRoom[nxt] != -1) continue;
                prevRoom[nxt] = cur;
                prevLink[nxt] = l.Id;
                q.Enqueue(nxt);
            }
        }

        if (prevRoom[targetRoomId] == -1) return null;

        // Backtrack to the link leaving fromRoom
        int stepRoom = targetRoomId;
        int firstLinkId = -1;
        while (stepRoom != fromRoom)
        {
            firstLinkId = prevLink[stepRoom];
            stepRoom = prevRoom[stepRoom];
        }
        if (firstLinkId < 0) return null;

        return Links[firstLinkId];
    }

    /// <summary>Walks to this end of the link in the child's room and goes through it.</summary>
    public VillaV2PlayerInput SteerThroughLink(ManorChildState c, ManorLinkState link)
    {
        double ex = link.EndpointX(c.RoomId);
        double dist = Math.Abs(ex - c.X);
        if (dist <= 1.25)
        {
            if (link.Kind == "SideDoor" && !link.IsOpen)
                return new VillaV2PlayerInput(UsePressed: true);
            int dstRoom = link.OtherRoom(c.RoomId);
            // Doors and secret passages are entered with "up", also when they lead to a lower floor.
            bool goesUp = link.Kind is "SecretPassage" or "BackDoor" || Rooms[dstRoom].FloorLevel >= Rooms[c.RoomId].FloorLevel;
            return new VillaV2PlayerInput(UpPressed: goesUp, DownPressed: !goesUp);
        }
        return new VillaV2PlayerInput(MoveX: Math.Sign(ex - c.X));
    }

    // -------------------------------------------------------------------------
    // Ghost AI, Frightening, Footprints & Tug-of-War
    // -------------------------------------------------------------------------

    private void StepGhost(in VillaV2PlayerInput p1In, double dt)
    {
        if (FrightCooldown > 0) FrightCooldown = Math.Max(0, FrightCooldown - dt);
        if (GhostRevealFlashTimer > 0) GhostRevealFlashTimer = Math.Max(0, GhostRevealFlashTimer - dt);
        if (PostHuntBreakTimer > 0) PostHuntBreakTimer = Math.Max(0, PostHuntBreakTimer - dt);

        // Check if Player 1's focused narrow beam hits the ghost in the same room
        // During Tug-of-War, use a generous Rope-of-Light lock cone so holding on feels fair & exciting!
        GhostInBeam = Player1.RoomId == GhostRoomId && Player1.BeamHeld &&
                      (GhostPhase == VillaGhostPhase.TrappedTugOfWar
                          ? IsPointInTugBeam(Player1, GhostX, GhostY)
                          : IsPointInNarrowBeam(Player1, GhostX, GhostY, Settings.GhostRadius + 0.65));

        if (GhostPhase == VillaGhostPhase.Calm && GhostInBeam && FrightCooldown <= 0)
        {
            TriggerFright(Player1);
            return;
        }

        if (GhostIsDoll && StepDoll(dt)) return;

        // Frostglock (Night 3) & Stillmoor (Night 5) chill their current spot continuously for the Thermometer!
        if (CurrentNight.ColdTrailSec > 0.1 && GhostPhase == VillaGhostPhase.Calm)
            Spots[CurrentSpotId].ColdTimer = Math.Max(Spots[CurrentSpotId].ColdTimer, CurrentNight.ColdTrailSec);

        // Subtle diegetic furniture shiver / cold mist wisp when Player 1 is in the ghost's room (never reveals ghost sprite!)
        if (GhostPhase == VillaGhostPhase.Calm && Player1.RoomId == GhostRoomId && Math.Abs(Player1.X - GhostX) <= 10.5)
        {
            localTracePulseTimer -= dt;
            if (localTracePulseTimer <= 0)
            {
                Spots[CurrentSpotId].TraceTimer = Math.Max(Spots[CurrentSpotId].TraceTimer, 2.4);
                localTracePulseTimer = 2.6;
            }
        }

        // Periodic calm ghost sigh (scaled by current night's habit!)
        double sndMult = Math.Max(0.4, CurrentNight.SoundIntervalMult);
        ghostSoundTimer -= dt;
        if (ghostSoundTimer <= 0 && GhostPhase == VillaGhostPhase.Calm)
        {
            EmitGhostSoundSign(VillaSignKind.GhostSound, VillaV2Simulation.EventGhostSound, PickMood());
            ghostSoundTimer = NextDouble(Settings.GhostSoundMinSec * sndMult, Settings.GhostSoundMaxSec * sndMult);
        }

        // Periodic disturbance (Glutfunke blows out lamps; Klapperknirps knocks & slams doors!)
        ghostDisturbanceTimer -= dt;
        if (ghostDisturbanceTimer <= 0 && GhostPhase == VillaGhostPhase.Calm)
        {
            TriggerDisturbance();
            ghostDisturbanceTimer = NextDouble(Settings.GhostDisturbanceMinSec * sndMult, Settings.GhostDisturbanceMaxSec * sndMult);
        }

        if (GhostPhase != VillaGhostPhase.Calm) { GhostPeekRoomId = -1; ghostPauseTimer = 0.0; ghostPausedLinkId = -1; }

        switch (GhostPhase)
        {
            case VillaGhostPhase.Calm:
                bool sat = !GhostIsMovingCalm;
                StepGhostSenses(dt);
                StepGhostCalm(dt);
                if (GhostIsDoll && sat && GhostIsMovingCalm) LeaveBroom();
                break;

            case VillaGhostPhase.Fleeing:
                StepGhostFleeing(dt);
                break;

            case VillaGhostPhase.Hunting:
                StepGhostHunting(dt);
                break;

            case VillaGhostPhase.TrappedTugOfWar:
                StepGhostTugOfWar(p1In, dt);
                break;
        }
    }

    /// <summary>
    /// The witch sits like a doll while light falls on her: she neither moves nor makes a sound. When the light leaves
    /// her she slips to a hiding place next door, and her broom stays behind. Returns true while she sits in the light.
    /// </summary>
    private bool StepDoll(double dt)
    {
        BroomAge += dt;
        if (GhostPhase != VillaGhostPhase.Calm || GhostIsMovingCalm) { DollInLight = false; return false; }
        var spot = Spots[CurrentSpotId];
        if (GhostRoomId != spot.RoomId) return false;
        if (LightOnDoll(spot))
        {
            GhostX = spot.PerchX;
            GhostY = spot.PerchY + DollMiddle;
            dollDarkTimer = 0.0;
            RecordSign();
            if (DollInLight) return true;
            DollInLight = true;
            BroomSpotId = -1;
            GhostRevealFlashTimer = 0.0;
            EmitAudioEvent(VillaSoundEngine.EventGhostVoice, GhostRoomId, GhostX, GhostY, (int)GhostMood.Doll);
            Remark("doll", "Eine Puppe? Solange Licht auf sie fällt, sitzt sie still!");
            return true;
        }
        if (!DollInLight) return false;
        dollDarkTimer += dt;
        if (dollDarkTimer < 0.35) return true;
        DollInLight = false;
        PlanNextCalmGhostPath();
        if (ghostPath.Count == 0) return false; // traps on every side: she stays
        DollSlipCount++;
        LeaveBroom();
        EmitGhostSoundSign(VillaSignKind.GhostSound, VillaV2Simulation.EventGhostSound, GhostMood.Swish);
        Remark("broom", "Weg ist sie! Aber der Besen zeigt, wohin.");
        return false;
    }

    /// <summary>From where she sits to the middle of her body.</summary>
    private const double DollMiddle = 1.0;

    /// <summary>Lamps, the beam, and the glow around each child, also around the partner whom the computer plays.</summary>
    private bool LightOnDoll(ManorSpotState s) =>
        IsPointLitInRoom(s.RoomId, s.PerchX, s.PerchY + DollMiddle) ||
        (Player2.RoomId == s.RoomId && Math.Abs(s.PerchX - Player2.X) <= Settings.WideGlowRadius);

    private void LeaveBroom()
    {
        var goal = Spots[ghostPath[^1]];
        BroomSpotId = CurrentSpotId;
        BroomAge = 0.0;
        var (fx, fy) = ToGlobalPos(GhostRoomId, Spots[CurrentSpotId].X, 0);
        var (gx, gy) = ToGlobalPos(goal.RoomId, goal.X, 0);
        BroomDirY = gy > fy + 3.0 ? 1 : gy < fy - 3.0 ? -1 : 0;
        BroomDirX = BroomDirY != 0 ? 0 : gx >= fx ? 1 : -1;
    }

    /// <summary>What the children can see of her right now, as a hint, or null.</summary>
    private string? DollGoalLineDe()
    {
        if (!GhostIsDoll || GhostPhase != VillaGhostPhase.Calm) return null;
        if (DollInLight && (Player1.RoomId == GhostRoomId || (Player2Active && Player2.RoomId == GhostRoomId)))
        {
            if (Spots[CurrentSpotId].Neighbors.Any(n => Spots[n].HasTrap)) return Say("Da sitzt sie! Geh auf die andere Seite und leuchte sie mit [Linksklick] in die Falle.", "Da sitzt sie! Geh auf die andere Seite und halte den Finger auf sie.");
            if (Spots.Any(s => s.HasTrap)) return Player2Active ? "Da sitzt sie! Das Tüftlerkind muss die Falle näher an sie stellen." : Say("Da sitzt sie! Aber die Falle steht zu weit weg. Hol sie mit [T] und stell sie daneben.", "Da sitzt sie! Aber die Falle steht zu weit weg. Tippe auf die Falle und stell sie daneben.");
            return Player2Active
                ? "Im Licht sitzt sie still. Das Tüftlerkind stellt die Falle daneben."
                : Say("Im Licht sitzt sie still. Zünde mit [E] eine Lampe bei ihr an, dann stell mit [T] die Falle daneben.", "Im Licht sitzt sie still. Tippe auf eine Lampe bei ihr, dann stell die Falle daneben.");
        }
        if (BroomSpotId < 0 || BroomAge > 25.0 || Spots[BroomSpotId].RoomId != Player1.RoomId || SettingTrapSpotId >= 0) return null;
        return "Nur der Besen ist noch da. Der Stiel zeigt nach " + (BroomDirY > 0 ? "oben." : BroomDirY < 0 ? "unten." : BroomDirX > 0 ? "rechts." : "links.");
    }

    private void StepGhostCalm(double dt)
    {
        if (ghostPath.Count > 0 && ghostPathStep < ghostPath.Count)
        {
            int dstId = ghostPath[ghostPathStep];
            var dst = Spots[dstId];
            if (dst.HasTrap || !IsRoomOpenThisNight(dst.RoomId)) { ghostPath.Clear(); ghostStayTimer = 2.0; return; }
            if (!GhostIsDoll && WaitsOrTurnsBack(dst, dt)) return; // the witch flies over their heads

            if (MoveGhostTowardSpot(dst, dt, (GhostIsDoll ? 1.7 : Settings.GhostTravelSecPerSpot) * (ChildIn(GhostRoomId) ? 1.3 : 1.0)))
            {
                CurrentSpotId = dstId;
                Spots[dstId].TraceTimer = 5.0; // True animated furniture trace!
                EmitAudioEvent(VillaSoundEngine.EventGhostTouch, dst.RoomId, dst.X, 1.0, TouchOfSpot[dstId % TouchOfSpot.Length]);
                if (CurrentNight.ColdTrailSec > 0.1)
                    Spots[dstId].ColdTimer = CurrentNight.ColdTrailSec;
                ghostPathStep++;
                if (ghostPathStep >= ghostPath.Count)
                {
                    ghostPath.Clear();
                    double stayMult = Math.Max(0.4, CurrentNight.StayDurationMult);
                    ghostStayTimer = NextDouble(Settings.GhostStayMinSec * stayMult, Settings.GhostStayMaxSec * stayMult);
                    if (ghostLuring)
                    {
                        ghostLuring = false;
                        GhostLureCount++;
                        EmitGhostSoundSign(VillaSignKind.GhostSound, VillaV2Simulation.EventGhostSound, GhostMood.Tease);
                        Remark("lure", "Hörst du? Er will, dass wir ihn suchen!");
                    }
                }
            }
        }
        else
        {
            ghostStayTimer -= dt;
            var cur = Spots[CurrentSpotId];
            GhostRoomId = cur.RoomId;
            GhostX = cur.X + Math.Sin(Time * 1.4) * 0.25;
            GhostY = cur.Y + 1.15 + Math.Sin(Time * 2.1) * 0.14;
            if (GhostIsDoll) (GhostX, GhostY) = (cur.PerchX, cur.PerchY + DollMiddle);
            if (ghostStayTimer <= 0)
                PlanNextCalmGhostPath();
        }
    }

    // What stands at each hiding place, as an index into VillaSoundEngine.TouchKinds.
    private static readonly int[] TouchOfSpot =
        [0, 0, 8,  1, 2, 2,  6, 2, 0,  3, 3, 3,  5, 5, 5,  6, 0, 0,  7, 4, 9,  8, 0, 0];

    // What each ghost likes to do when nobody bothers him.
    private static readonly Dictionary<string, GhostMood[]> Habits = new()
    {
        ["dustwick"] = [GhostMood.Sneeze, GhostMood.Yawn, GhostMood.Hum],
        ["clatterkin"] = [GhostMood.Knock, GhostMood.Giggle, GhostMood.Tease],
        ["frostbell"] = [GhostMood.Hum, GhostMood.Whisper, GhostMood.Sigh],
        ["emberwisp"] = [GhostMood.Tease, GhostMood.Giggle, GhostMood.Whisper],
        ["hushmire"] = [GhostMood.Whisper, GhostMood.Yawn, GhostMood.Hum],
        ["witch"] = [GhostMood.Cackle, GhostMood.Sweep, GhostMood.Cackle, GhostMood.Sweep, GhostMood.Sweep, GhostMood.Cackle]
    };

    /// <summary>Far away he sighs, hums and yawns; next door he gets curious; with a child in the room he can hardly keep quiet.</summary>
    private GhostMood PickMood()
    {
        bool same = Player1.RoomId == GhostRoomId;
        bool nextDoor = !same && Links.Any(l => l.GhostCanUse && l.ConnectsRoom(GhostRoomId) && l.ConnectsRoom(Player1.RoomId));
        var list = new List<GhostMood>(8);
        if (same) list.AddRange([GhostMood.Whisper, GhostMood.Giggle, GhostMood.Giggle, GhostMood.Curious]);
        else if (nextDoor) list.AddRange([GhostMood.Curious, GhostMood.Giggle, GhostMood.Tease, GhostMood.Knock, GhostMood.Hum]);
        else list.AddRange([GhostMood.Sigh, GhostMood.Hum, GhostMood.Yawn, GhostMood.Knock]);
        if (Habits.TryGetValue(CurrentNight.GhostKey, out var habit)) list.AddRange(habit);
        list.RemoveAll(m => m == lastMood);
        lastMood = list[NextInt(list.Count)];
        return lastMood;
    }

    private bool ChildIn(int roomId) => Player1.RoomId == roomId || Player2.RoomId == roomId;

    /// <summary>The partner says once per night what there is to learn from the ghost's behaviour; two players read it at the top.</summary>
    private void Remark(string key, string textDe)
    {
        if (!partnerRemarks.Add(key)) return;
        if (Player2Active) SetFeedback(textDe, 4.0); else SetPartnerSpeech(textDe, 4.0);
    }

    /// <summary>He notices what the children do while he hides: listening, a fresh light beside him, a child right in front of him.</summary>
    private void StepGhostSenses(double dt)
    {
        ghostAnswerCooldown = Math.Max(0, ghostAnswerCooldown - dt);
        ghostRerouteCooldown = Math.Max(0, ghostRerouteCooldown - dt);
        ghostLightCooldown = Math.Max(0, ghostLightCooldown - dt);
        ghostHotCooldown = Math.Max(0, ghostHotCooldown - dt);
        bool hiding = !GhostIsMovingCalm;

        // Who listens quietly gets an answer.
        bool listening = Player1.InstrumentHeld && Math.Abs(Player1.Vx) < 0.5
            || Player2Active && Player2.InstrumentHeld && Math.Abs(Player2.Vx) < 0.5;
        ghostListenedTimer = listening ? ghostListenedTimer + dt : 0.0;
        if (hiding && ghostListenedTimer > 1.8 && ghostAnswerCooldown <= 0)
        {
            ghostAnswerCooldown = 11.0;
            GhostAnswerCount++;
            EmitGhostSoundSign(VillaSignKind.GhostSound, VillaV2Simulation.EventGhostSound, PickMood());
            ghostSoundTimer = Math.Max(ghostSoundTimer, 2.5);
        }

        // He holds his breath when a child stands right in front of him, and squeaks.
        bool hot = hiding && Player1.RoomId == GhostRoomId && Math.Abs(Player1.X - GhostX) < 2.4;
        ghostHotTimer = hot ? ghostHotTimer + dt : 0.0;
        if (ghostHotTimer > 0.7 && ghostHotCooldown <= 0)
        {
            ghostHotCooldown = 14.0;
            EmitAudioEvent(VillaSoundEngine.EventGhostVoice, GhostRoomId, GhostX, GhostY, (int)GhostMood.Startled);
            Spots[CurrentSpotId].TraceTimer = Math.Max(Spots[CurrentSpotId].TraceTimer, 2.0);
        }

        // A burning lamp beside his hiding place drives him away, if there is a dark place left. The lamp blower likes lamps.
        bool lit = hiding && !GhostIsDoll && CurrentNight.LampBlowoutBias < 0.9 && LitByLamp(Spots[CurrentSpotId]);
        ghostLitTimer = lit ? ghostLitTimer + dt : 0.0;
        if (ghostLitTimer > 4.0 && ghostLightCooldown <= 0 && Spots.Any(s => IsRoomOpenThisNight(s.RoomId) && !s.HasTrap && !LitByLamp(s)))
        {
            ghostLightCooldown = 25.0;
            ghostLitTimer = 0.0;
            PlanNextCalmGhostPath(preferDark: true);
            if (ghostPath.Count > 0)
            {
                GhostLightFleeCount++;
                EmitAudioEvent(VillaSoundEngine.EventGhostVoice, GhostRoomId, GhostX, GhostY, (int)GhostMood.Startled);
                Remark("light", "Er mag kein Licht! Jetzt schleicht er ins Dunkle.");
            }
        }
    }

    private bool LitByLamp(ManorSpotState s) => Lamps.Any(l => l.Lit && l.RoomId == s.RoomId && Math.Abs(l.X - s.X) <= Settings.LampSafeRadius * 0.7);

    /// <summary>
    /// On his way: he peeks through the door before he enters a room with children, rattles at a closed door, and turns back
    /// when a child stands in his way or lights up the doorway. Returns true while he stands still.
    /// </summary>
    private bool WaitsOrTurnsBack(ManorSpotState dst, double dt)
    {
        bool changesRoom = GhostRoomId != dst.RoomId;
        var link = changesRoom ? Links.FirstOrDefault(l => l.GhostCanUse && l.ConnectsRoom(GhostRoomId) && l.ConnectsRoom(dst.RoomId)) : null;
        double aimX = link != null ? link.EndpointX(GhostRoomId) : dst.X;

        // A child between him and where he wants to go.
        foreach (var c in new[] { Player1, Player2 })
        {
            double ahead = (c.X - GhostX) * Math.Sign(aimX - GhostX);
            if (c.RoomId == GhostRoomId && ahead > 0.3 && ahead < 3.6 && ahead < Math.Abs(aimX - GhostX) + 1.0) return TurnBack("Er traut sich nicht an uns vorbei!");
        }
        if (link == null) return false;

        double there = link.EndpointX(dst.RoomId);
        bool atDoor = Math.Abs(aimX - GhostX) <= 0.4;
        if (!atDoor) return false;
        if (ghostPausedLinkId != link.Id)
        {
            ghostPausedLinkId = link.Id;
            if (ChildIn(dst.RoomId))
            {
                ghostPauseTimer = 1.9;
                GhostPeekRoomId = dst.RoomId;
                GhostPeekX = there;
                GhostPeekCount++;
                EmitAudioEvent(VillaSoundEngine.EventGhostVoice, dst.RoomId, there, 1.5, (int)(NextInt(2) == 0 ? GhostMood.Curious : GhostMood.Giggle));
                Remark("peek", "Da guckt er um die Ecke!");
            }
            else if (link.Kind == "SideDoor" && !link.IsOpen)
            {
                ghostPauseTimer = 0.9;
                link.SlamTimer = 0.9;
                EmitAudioEvent(VillaSoundEngine.EventGhostVoice, GhostRoomId, GhostX, GhostY, (int)GhostMood.Knock);
            }
        }
        if (ghostPauseTimer <= 0) { GhostPeekRoomId = -1; return false; }
        ghostPauseTimer -= dt;
        if (GhostPeekRoomId >= 0)
        {
            bool seen = new[] { Player1, Player2 }.Any(c => c.RoomId == GhostPeekRoomId && c.BeamHeld && IsPointInNarrowBeam(c, there, 1.5, 0.9));
            bool blocked = new[] { Player1, Player2 }.Any(c => c.RoomId == GhostPeekRoomId && Math.Abs(c.X - there) < 2.6);
            if (seen || blocked) return TurnBack(seen ? "Dein Licht hat ihn verjagt! Er nimmt einen anderen Weg." : "Du stehst ihm im Weg! Er kehrt um.");
        }
        return true;
    }

    /// <summary>He squeaks, runs back to the nearest hiding place and tries another way.</summary>
    private bool TurnBack(string remarkDe)
    {
        if (ghostRerouteCooldown > 0) return false;
        int back = FindNearestSpotInRoom(GhostRoomId, GhostX);
        if (Spots[back].HasTrap) return false; // behind him stands the trap: he has to go on
        ghostRerouteCooldown = 7.0;
        GhostRerouteCount++;
        int refused = ghostPath[ghostPathStep];
        ghostPauseTimer = 0.0;
        ghostPausedLinkId = GhostPeekRoomId = -1;
        ghostLuring = false;
        EmitAudioEvent(VillaSoundEngine.EventGhostVoice, GhostRoomId, GhostX, GhostY, (int)GhostMood.Startled);
        CurrentSpotId = back;
        PlanNextCalmGhostPath(refusedSpotId: refused);
        ghostPath.Insert(0, CurrentSpotId); // he walks back, he does not jump
        ghostPathStep = 0;
        Remark("turn", remarkDe);
        return true;
    }

    private bool MoveGhostTowardSpot(ManorSpotState dst, double dt, double secPerSpot)
    {
        double speed = 15.0 / Math.Max(0.5, secPerSpot);
        if (GhostRoomId != dst.RoomId)
        {
            // Find the link between GhostRoomId and dst.RoomId
            var link = Links.FirstOrDefault(l => l.GhostCanUse && l.ConnectsRoom(GhostRoomId) && l.ConnectsRoom(dst.RoomId));
            double exitX = link != null ? link.EndpointX(GhostRoomId) : Layout.RoomWidth * 0.5;
            double dx = exitX - GhostX;
            double step = speed * dt;
            if (Math.Abs(dx) <= step + 0.15)
            {
                if (link != null && link.Kind == "SideDoor")
                {
                    link.SlamTimer = 1.5;
                    DoorSlamCount++;
                    EmitGhostSoundSign(VillaSignKind.DoorSlam, VillaV2Simulation.EventDoorSlam);
                }
                GhostRoomId = dst.RoomId;
                GhostX = link != null ? link.EndpointX(dst.RoomId) : dst.X;
                GhostY = 1.15;
                ghostPausedLinkId = -1;
                ghostFootprintAccum = 0;
            }
            else
            {
                GhostX += Math.Sign(dx) * step;
                DropGhostFootprint(Math.Sign(dx), step);
            }
            return false;
        }
        else
        {
            double dx = dst.X - GhostX;
            double step = speed * dt;
            if (Math.Abs(dx) <= step + 0.12)
            {
                GhostX = dst.X;
                GhostY = dst.Y + 1.15;
                return true;
            }
            GhostX += Math.Sign(dx) * step;
            double hover = dst.Y + 1.15 + Math.Sin(Time * 4.5) * 0.12;
            GhostY = GhostIsDoll ? MoveToward(GhostY, hover, dt * 9.0) : hover; // she comes down from where she sat
            DropGhostFootprint(Math.Sign(dx), step);
            return false;
        }
    }

    private void DropGhostFootprint(double dirX, double moved)
    {
        if (GhostIsDoll) return; // she flies; her broom is the trail
        ghostFootprintAccum += moved;
        if (ghostFootprintAccum >= Settings.FootprintStrideUnits)
        {
            ghostFootprintAccum -= Settings.FootprintStrideUnits;
            ghostFootprintLeft = !ghostFootprintLeft;
            Footprints.Add(new ManorFootprint
            {
                RoomId = GhostRoomId,
                X = GhostX,
                Y = 0.0,
                DirX = dirX,
                IsLeft = ghostFootprintLeft,
                Age = 0.0,
                MaxAge = Settings.FootprintFadeSec * Math.Max(0.5, CurrentNight.FootprintFadeMult)
            });
        }
    }

    private void PlanNextCalmGhostPath(bool preferOtherRoom = false, bool preferDark = false, int refusedSpotId = -1)
    {
        ghostPath.Clear();
        ghostPausedLinkId = GhostPeekRoomId = -1;
        var candidates = FavoriteSpotIds.Where(id => id != CurrentSpotId && !Spots[id].HasTrap && IsRoomOpenThisNight(Spots[id].RoomId)).ToList();
        if (candidates.Count == 0)
            candidates = Spots.Where(s => s.Id != CurrentSpotId && !s.HasTrap && IsRoomOpenThisNight(s.RoomId)).Select(s => s.Id).ToList();
        if (candidates.Count == 0) { ghostStayTimer = 4.0; return; }
        if (GhostIsDoll && !preferOtherRoom)
        {
            // She only ever goes one hiding place further, so that who follows the broom finds her.
            candidates = Spots[CurrentSpotId].Neighbors.Where(id => !Spots[id].HasTrap && IsRoomOpenThisNight(Spots[id].RoomId)).ToList();
            if (candidates.Count == 0) { ghostStayTimer = 4.0; return; }
        }

        if (preferOtherRoom && candidates.Any(id => Spots[id].RoomId != GhostRoomId))
            candidates = candidates.Where(id => Spots[id].RoomId != GhostRoomId).ToList();
        void Prefer(Func<int, bool> wish)
        {
            var better = candidates.Where(wish).ToList();
            if (better.Count > 0) candidates = better;
        }
        if (refusedSpotId >= 0) Prefer(id => id != refusedSpotId);
        if (preferDark)
        {
            candidates = Spots.Where(s => s.Id != CurrentSpotId && !s.HasTrap && IsRoomOpenThisNight(s.RoomId)).Select(s => s.Id).ToList();
            Prefer(id => !LitByLamp(Spots[id]));
        }
        else if (CurrentNight.LampBlowoutBias < 0.9) Prefer(id => !LitByLamp(Spots[id]));

        // When nobody comes near him for a while he gets bored and hides next door to the children.
        if (GhostIsDoll) Prefer(id => !LightOnDoll(Spots[id]));
        ghostLuring = false;
        if (!GhostIsDoll && !preferOtherRoom && !preferDark && refusedSpotId < 0 && GhostRoomId != Player1.RoomId && NextInt(5) < 2)
        {
            var near = candidates.Where(id => Spots[id].RoomId != Player1.RoomId &&
                Links.Any(l => l.GhostCanUse && l.ConnectsRoom(Spots[id].RoomId) && l.ConnectsRoom(Player1.RoomId))).ToList();
            if (near.Count > 0) { candidates = near; ghostLuring = true; }
        }
        int goal = candidates[NextInt(candidates.Count)];
        var prev = new int[Spots.Length];
        Array.Fill(prev, -1);
        var q = new Queue<int>();
        prev[CurrentSpotId] = CurrentSpotId;
        q.Enqueue(CurrentSpotId);

        while (q.Count > 0)
        {
            int cur = q.Dequeue();
            if (cur == goal) break;
            foreach (int nb in Spots[cur].Neighbors)
            {
                if (prev[nb] != -1 || nb == refusedSpotId || Spots[nb].HasTrap || !IsRoomOpenThisNight(Spots[nb].RoomId)) continue;
                prev[nb] = cur;
                q.Enqueue(nb);
            }
        }
        if (prev[goal] == -1) { ghostStayTimer = 4.0; ghostLuring = false; return; }

        ghostPath.Clear();
        int step = goal;
        while (step != CurrentSpotId) { ghostPath.Add(step); step = prev[step]; }
        ghostPath.Reverse();
        ghostPathStep = 0;
    }

    private void TriggerFright(ManorChildState by)
    {
        FrightCount++;
        FrightCooldown = Settings.GhostFrightCooldownSec;
        GhostRevealFlashTimer = 1.4;
        EmitAudioEvent(VillaV2Simulation.EventGhostFright, GhostRoomId, GhostX, GhostY);
        RecordSign();

        int anchorId = FindNearestSpotInRoom(GhostRoomId, GhostX);
        var anchor = Spots[anchorId];
        var (p1gx, p1gy) = ToGlobalPos(by.RoomId, by.X, by.Y);
        var (agx, agy) = ToGlobalPos(anchor.RoomId, anchor.X, anchor.Y);
        double awayX = agx - p1gx;
        double awayY = agy - p1gy;

        var openNeighbors = anchor.Neighbors.Where(nid => IsRoomOpenThisNight(Spots[nid].RoomId)).ToList();
        var unblocked = new List<int>();
        var unblockedAway = new List<int>();
        foreach (int nid in openNeighbors)
        {
            var nb = Spots[nid];
            bool blocked = IsNeighborBlockedByChild(anchor, nb, Player1) || IsNeighborBlockedByChild(anchor, nb, Player2);
            if (blocked) continue;
            unblocked.Add(nid);
            var (ngx, ngy) = ToGlobalPos(nb.RoomId, nb.X, nb.Y);
            double dot = (ngx - agx) * awayX + (ngy - agy) * awayY;
            if (dot > 0.1) unblockedAway.Add(nid);
        }

        // In Easy Mode, reward trapping a neighboring escape spot cleanly — even near room edges!
        // Only refuse a trapped neighbor if the child with the light is standing directly on top of that trapped spot.
        var trappedAway = unblockedAway.Where(id => Spots[id].HasTrap).ToList();
        var trappedUnblocked = unblocked.Where(id => Spots[id].HasTrap &&
            !(by.RoomId == Spots[id].RoomId && Math.Abs(by.X - Spots[id].X) < 2.2)).ToList();
        if (Settings.EasyMode && trappedAway.Count > 0)
            fleeTargetSpotId = trappedAway[0];
        else if (Settings.EasyMode && trappedUnblocked.Count > 0)
            fleeTargetSpotId = trappedUnblocked[0];
        else if (unblockedAway.Count > 0)
            fleeTargetSpotId = unblockedAway[NextInt(unblockedAway.Count)];
        else if (unblocked.Count > 0)
            fleeTargetSpotId = unblocked[NextInt(unblocked.Count)];
        else
            fleeTargetSpotId = openNeighbors.Count > 0 ? openNeighbors[0] : anchor.Neighbors[0];

        GhostPhase = VillaGhostPhase.Fleeing;
        PartnerSpeechTimer = Math.Min(PartnerSpeechTimer, 0.3); // where they heard him is no longer true
    }

    private bool IsNeighborBlockedByChild(ManorSpotState from, ManorSpotState to, ManorChildState c)
    {
        if (to.HasTrap) return false; // Never accidentally bounce a frightened ghost away from an armed trap!
        if (c.RoomId == to.RoomId && Math.Abs(c.X - to.X) <= Settings.ChildBlockRadius) return true;
        if (from.RoomId == to.RoomId && c.RoomId == from.RoomId)
        {
            double minX = Math.Min(from.X, to.X) - 1.2;
            double maxX = Math.Max(from.X, to.X) + 1.2;
            if (c.X >= minX && c.X <= maxX && (c.X - from.X) * Math.Sign(to.X - from.X) > -0.8)
                return true;
        }
        return false;
    }

    private void StepGhostFleeing(double dt)
    {
        var dst = Spots[fleeTargetSpotId];
        if (MoveGhostTowardSpot(dst, dt, 15.0 / Settings.GhostFleeSpeed))
        {
            CurrentSpotId = dst.Id;
            if (dst.HasTrap)
            {
                dst.HasTrap = false;
                TrappedSpotId = dst.Id;
                TrapSnapCount++;
                GhostPhase = VillaGhostPhase.TrappedTugOfWar;
                TugProgressSec = 0.0;
                TugBeamLostTimer = 0.0;
                TugArrivalTimer = Settings.TugArrivalGraceSec;
                TugEngaged = false;
                TugLungeState = 0;
                tugAnchorX = dst.X;
                tugAnchorY = dst.Y + 1.2;
                tugLungeTimer = NextDouble(Settings.TugLungeIntervalMinSec, Settings.TugLungeIntervalMaxSec);

                // Feel juice: short freeze, screen shake, sparks, bell!
                HitStopTimer = 0.12;
                ScreenShakeTimer = 0.38;
                SparkBurstTimer = 0.75;
                SparkBurstRoomId = dst.RoomId;
                SparkBurstX = dst.X;
                SparkBurstY = 1.0;

                EmitAudioEvent(VillaV2Simulation.EventTrapSnap, dst.RoomId, dst.X, 1.0);
                string rName = Rooms[dst.RoomId].NameDe;
                SetFeedback(Player1.RoomId == dst.RoomId ? Say("Zugeschnappt! Halte ihn mit [Linksklick] fest!", "Zugeschnappt! Halte den Finger auf ihn!") : $"Zugeschnappt! Schnell, Raum: {rName}!", 5.0);
                SetPartnerSpeech("Er sitzt in der Falle!", 3.5);
            }
            else
            {
                // First time in Easy Mode if the player accidentally shines before placing ANY trap:
                // show a friendly guiding message instead of immediately taking a flame & hunting!
                bool anyTrapArmed = Spots.Any(s => s.HasTrap);
                if (Settings.EasyMode && !anyTrapArmed && !freeNoTrapWarningUsed)
                {
                    freeNoTrapWarningUsed = true;
                    GhostPhase = VillaGhostPhase.Calm;
                    ghostStayTimer = NextDouble(Settings.GhostStayMinSec * 0.8, Settings.GhostStayMaxSec);
                    SetFeedback(Say("Aufgescheucht! Aber es steht noch keine Falle. Stell sie zuerst mit [T] ans Versteck daneben.", "Aufgescheucht! Aber es steht noch keine Falle. Stell sie zuerst ans Versteck daneben."), 6.0);
                    SetPartnerSpeech("Wir brauchen zuerst die Falle!", 3.5);
                    return;
                }

                LoseFlame();
                SetFeedback(anyTrapArmed ? "Entwischt! Er ist an der Falle vorbei. Gleich ist er wütend!" : "Entwischt! Ohne Falle läuft er nur davon. Gleich ist er wütend!", 5.5, warning: true);
                Player1.FrightPoseTimer = 0.75;
                if (Outcome == VillaRoundOutcome.InProgress)
                {
                    if (PostHuntBreakTimer <= 0)
                    {
                        GhostPhase = VillaGhostPhase.Hunting;
                        HuntTimer = Settings.GhostHuntDurationSec;
                    }
                    else
                    {
                        GhostPhase = VillaGhostPhase.Calm;
                        ghostStayTimer = NextDouble(Settings.GhostStayMinSec * 0.6, Settings.GhostStayMaxSec * 0.8);
                    }
                }
            }
        }
    }

    private void StepGhostHunting(double dt)
    {
        RecordSign();
        HuntTimer -= dt;
        if (HuntTimer <= 0)
        {
            GhostPhase = VillaGhostPhase.Calm;
            PostHuntBreakTimer = Settings.GhostPostHuntBreakSec;
            EmitAudioEvent(VillaV2Simulation.EventHuntOver, GhostRoomId, GhostX, GhostY);
            SetFeedback("Der Geist hat sich wieder beruhigt.", 3.0);
            return;
        }

        // If Player 1 is safe under a lit lamp, ghost paces outside the light pool
        bool p1Safe = IsChildInLitLamp(Player1);
        if (GhostRoomId != Player1.RoomId)
        {
            var targetSpot = Spots.FirstOrDefault(s => s.RoomId == Player1.RoomId) ?? Spots[CurrentSpotId];
            MoveGhostTowardSpot(targetSpot, dt, 15.0 / Settings.GhostHuntSpeed);
            return;
        }

        double dx = Player1.X - GhostX;
        double dist = Math.Abs(dx);
        if (!p1Safe && dist <= 1.15)
        {
            LoseFlame();
            Player1.FrightPoseTimer = 0.9;
            if (Outcome == VillaRoundOutcome.InProgress)
            {
                GhostPhase = VillaGhostPhase.Calm;
                PostHuntBreakTimer = Settings.GhostPostHuntBreakSec;
                EmitAudioEvent(VillaV2Simulation.EventHuntOver, GhostRoomId, GhostX, GhostY);
                EmitAudioEvent(VillaSoundEngine.EventGhostVoice, GhostRoomId, GhostX, GhostY, (int)GhostMood.Boo);
                SetFeedback("Buh! Eine Flamme ist aus. Unter einer brennenden Lampe bist du sicher.", 4.5, warning: true);
            }
            return;
        }

        if (!p1Safe)
            GhostX = Math.Clamp(GhostX + Math.Sign(dx) * Settings.GhostHuntSpeed * dt, 1.2, Layout.RoomWidth - 1.2);
        else
            GhostX = Math.Clamp(GhostX - Math.Sign(dx == 0 ? 1 : dx) * Settings.GhostHuntSpeed * 0.45 * dt, 1.2, Layout.RoomWidth - 1.2);
        GhostY = 1.2 + Math.Sin(Time * 8.0) * 0.18;
    }

    private void StepGhostTugOfWar(in VillaV2PlayerInput p1In, double dt)
    {
        RecordSign();
        if (!TugEngaged)
        {
            if (GhostInBeam)
            {
                TugEngaged = true;
                TugBeamLostTimer = 0.0;
            }
            else
            {
                TugArrivalTimer -= dt;
                GhostX = tugAnchorX + Math.Sin(Time * 15.0) * 0.25;
                GhostY = tugAnchorY + Math.Cos(Time * 12.0) * 0.14;
                if (TugArrivalTimer <= 0) BreakFreeFromTug();
                return;
            }
        }

        tugLungeTimer -= dt;
        if (TugLungeState == 0)
        {
            GhostX = MoveToward(GhostX, tugAnchorX + Math.Sin(Time * 6.0) * 0.35, dt * 4.5);
            GhostY = MoveToward(GhostY, tugAnchorY + Math.Sin(Time * 4.5) * 0.18, dt * 3.5);
            if (tugLungeTimer <= 0)
            {
                TugLungeState = 1;
                TugLungeDir = NextInt(2) == 0 ? -1 : 1;
                tugLungeTimer = Settings.TugLeanSec;
                EmitAudioEvent(VillaV2Simulation.EventTugLean, GhostRoomId, GhostX, GhostY, aux: TugLungeDir);
            }
        }
        else if (TugLungeState == 1)
        {
            GhostX = MoveToward(GhostX, tugAnchorX + TugLungeDir * 0.75, dt * 4.0);
            GhostY = MoveToward(GhostY, tugAnchorY + 0.20, dt * 3.0);
            if (tugLungeTimer <= 0) { TugLungeState = 2; tugLungeTimer = Settings.TugLungeSec; }
        }
        else
        {
            bool countering = (p1In.MoveX * TugLungeDir) < -0.2;
            double shiftUnits = GentleRope ? Settings.TapTugLungeShiftUnits : Settings.TugLungeShiftUnits;
            double shift = countering ? shiftUnits * 0.55 : shiftUnits;
            GhostX = MoveToward(GhostX, Math.Clamp(tugAnchorX + TugLungeDir * shift, 1.4, Layout.RoomWidth - 1.4), dt * 8.0);
            GhostY = MoveToward(GhostY, tugAnchorY + Math.Sin(Time * 18.0) * 0.22, dt * 5.0);
            if (Player1.RoomId == GhostRoomId)
            {
                double pull = (countering ? 0.35 : 1.0) * (GentleRope ? Settings.TapTugPullStrength : Settings.TugPullStrength) * TugLungeDir * dt;
                Player1.X = Math.Clamp(Player1.X + pull, 1.2, Layout.RoomWidth - 1.2);
            }
            if (tugLungeTimer <= 0)
            {
                TugLungeState = 0;
                tugLungeTimer = NextDouble(Settings.TugLungeIntervalMinSec, Settings.TugLungeIntervalMaxSec);
            }
        }

        if (GhostInBeam)
        {
            TugBeamLostTimer = 0.0;
            bool countering = TugLungeState == 2 && (p1In.MoveX * TugLungeDir) < -0.2;
            TugProgressSec += dt * (countering ? Settings.TugCounterBonus : 1.0);
            if (TugProgressSec >= TugDurationSec && HoldsDone + 1 < HoldsNeeded)
            {
                SlipOutOfTrap();
            }
            else if (TugProgressSec >= TugDurationSec)
            {
                HoldsDone++;
                GhostPhase = VillaGhostPhase.Caught;
                Outcome = VillaRoundOutcome.Won;
                Player1.CheerTimer = 4.0;
                Player2.CheerTimer = 4.0;
                SparkBurstTimer = 2.0;
                SparkBurstRoomId = GhostRoomId;
                SparkBurstX = GhostX;
                SparkBurstY = GhostY;
                EmitAudioEvent(VillaV2Simulation.EventGhostCaught, GhostRoomId, GhostX, GhostY);
                SetFeedback($"Hurra! {CurrentNight.GhostNameDe} gefangen!", 8.0);
                SetPartnerSpeech("Geschafft! Super Teamarbeit!", 6.0);
            }
        }
        else
        {
            TugBeamLostTimer += dt;
            if (TugBeamLostTimer >= (GentleRope ? Settings.TapTugBeamGraceSec : Settings.TugBeamGraceSec)) BreakFreeFromTug();
        }
    }

    /// <summary>
    /// Stronger ghosts of the later nights wriggle out after a finished hold: no flame is lost, the trap comes back,
    /// and the ghost runs to a hiding place away from the children. The hunt goes on with one hold fewer to do.
    /// </summary>
    private void SlipOutOfTrap()
    {
        HoldsDone++;
        TugEngaged = false;
        TugLungeState = 0;
        TugProgressSec = 0.0;
        TrappedSpotId = -1;
        TrapsCarried = Math.Min(Settings.MaxTraps, TrapsCarried + 1);
        FrightCooldown = Settings.GhostFrightCooldownSec;
        GhostRevealFlashTimer = 2.2;
        SparkBurstTimer = 0.75;
        SparkBurstRoomId = GhostRoomId;
        SparkBurstX = GhostX;
        SparkBurstY = GhostY;
        GhostPhase = VillaGhostPhase.Calm;
        CurrentSpotId = FindNearestSpotInRoom(GhostRoomId, GhostX);
        ghostStayTimer = NextDouble(Settings.GhostStayMinSec, Settings.GhostStayMaxSec);
        PlanNextCalmGhostPath(preferOtherRoom: true);
        EmitAudioEvent(VillaV2Simulation.EventGhostFright, GhostRoomId, GhostX, GhostY);
        int left = HoldsNeeded - HoldsDone;
        SetFeedback(left == 1 ? "Er zappelt sich heraus, aber er wird müde. Noch einmal fangen!" : $"Er zappelt sich heraus! Noch {left} Mal fangen.", 5.5);
        SetPartnerSpeech("Hinterher! Die Falle haben wir wieder.", 4.0);
    }

    private void BreakFreeFromTug()
    {
        LoseFlame();
        if (Outcome == VillaRoundOutcome.InProgress)
        {
            GhostPhase = VillaGhostPhase.Calm;
            FrightCooldown = Settings.GhostFrightCooldownSec;
            TugEngaged = false;
            TugLungeState = 0;
            TrappedSpotId = -1;
            TrapsCarried = Math.Min(Settings.MaxTraps, TrapsCarried + 1);
            SetFeedback(Say("Losgerissen! Halte [Linksklick] fest und folge ihm mit der Maus.", "Losgerissen! Lass den Finger auf ihm und folge ihm."), 5.0, warning: true);
        }
    }

    private void LoseFlame()
    {
        Flames = Math.Max(0, Flames - 1);
        EmitAudioEvent(VillaV2Simulation.EventFlameLost, Player1.RoomId, Player1.X, 1.0);
        if (Flames <= 0)
        {
            GhostPhase = VillaGhostPhase.Lost;
            Outcome = VillaRoundOutcome.Lost;
            ExtraHints++;
            foreach (var l in Lamps) l.Lit = false; // Gentle lights-out on mild loss!
            SetFeedback("Alle Flammen sind aus.", 10.0, warning: true);
        }
    }

    private void TriggerDisturbance()
    {
        var litNear = Lamps.Where(l => l.Lit && l.RoomId == GhostRoomId).ToList();
        var roomDoors = Links.Where(l => l.Kind == "SideDoor" && l.ConnectsRoom(GhostRoomId) && IsRoomOpenThisNight(l.OtherRoom(GhostRoomId))).ToList();
        bool preferLamp = NextDouble01() < CurrentNight.LampBlowoutBias;

        if (preferLamp && litNear.Count > 0)
        {
            var l = litNear[NextInt(litNear.Count)];
            l.Lit = false;
            EmitGhostSoundSign(VillaSignKind.LampBlowout, VillaV2Simulation.EventLampBlowout);
            return;
        }
        if (roomDoors.Count > 0)
        {
            var d = roomDoors[NextInt(roomDoors.Count)];
            d.SlamTimer = 1.5;
            DoorSlamCount++;
            EmitGhostSoundSign(VillaSignKind.DoorSlam, VillaV2Simulation.EventDoorSlam);
            return;
        }
        if (litNear.Count > 0)
        {
            var l = litNear[NextInt(litNear.Count)];
            l.Lit = false;
            EmitGhostSoundSign(VillaSignKind.LampBlowout, VillaV2Simulation.EventLampBlowout);
            return;
        }
        EmitGhostSoundSign(VillaSignKind.GhostSound, VillaV2Simulation.EventGhostSound, PickMood());
    }

    private void EmitGhostSoundSign(VillaSignKind kind, int eventBit, GhostMood mood = GhostMood.None)
    {
        var (p1gx, p1gy) = ToGlobalPos(Player1.RoomId, Player1.X, Player1.Y);
        var (ggx, ggy) = ToGlobalPos(GhostRoomId, GhostX, GhostY);
        double dx = ggx - p1gx, dy = ggy - p1gy;
        double dist = Math.Sqrt(dx * dx + dy * dy);
        double pan = Math.Clamp(dx / 28.0, -1.0, 1.0);
        double loud = Math.Clamp((1.0 - dist / 65.0) * CurrentNight.SoundLoudnessMult, 0.20, 1.0);
        LastSoundMood = mood;
        LastSound = new(kind, pan, loud, Time, GhostRoomId);
        LastSoundVertical = dy > 3.0 ? 1 : dy < -3.0 ? -1 : 0;

        string verb = kind switch
        {
            VillaSignKind.DoorSlam => "Tür knallt",
            VillaSignKind.LampBlowout => "Lampe erlischt",
            _ => mood switch
            {
                GhostMood.Hum => "Summen", GhostMood.Giggle => "Kichern", GhostMood.Curious => "Fragendes Hm", GhostMood.Startled => "Leises Quieken",
                GhostMood.Whisper => "Flüstern", GhostMood.Tease => "Nä-nä-nä", GhostMood.Yawn => "Gähnen", GhostMood.Sneeze => "Niesen", GhostMood.Knock => "Klopfen",
                GhostMood.Cackle => "Hexenkichern", GhostMood.Sweep => "Besenfegen", GhostMood.Swish => "Besensausen",
                _ => Player1.RoomId == GhostRoomId ? "Leises Rascheln" : "Leises Seufzen"
            }
        };
        string where;
        if (Player1.RoomId == GhostRoomId)
            where = dx < -2.2 ? "hier im Raum (links)" : dx > 2.2 ? "hier im Raum (rechts)" : "direkt hier im Raum!";
        else if (LastSoundVertical > 0)
            where = dx < -4.0 ? "von oben links" : dx > 4.0 ? "von oben rechts" : "von oben";
        else if (LastSoundVertical < 0)
            where = dx < -4.0 ? "von unten links" : dx > 4.0 ? "von unten rechts" : "von unten";
        else
            where = dx < 0 ? "von links (Nachbarraum)" : "von rechts (Nachbarraum)";

        LastSoundLabelDe = $"♪ {verb} {where}";
        RecordSign();
        EmitAudioEvent(eventBit, GhostRoomId, GhostX, GhostY, (int)mood);
    }

    private void RecordSign() => lastSignTime = Time;

    public bool IsChildInLitLamp(ManorChildState c)
    {
        foreach (var l in Lamps)
            if (l.Lit && l.RoomId == c.RoomId && Math.Abs(c.X - l.X) <= Settings.LampSafeRadius)
                return true;
        return false;
    }

    public bool IsPointLitInRoom(int roomId, double x, double y)
    {
        foreach (var l in Lamps)
            if (l.Lit && l.RoomId == roomId && Math.Abs(x - l.X) <= Settings.LampSafeRadius)
                return true;
        if (Player1.RoomId == roomId)
        {
            if (Math.Abs(x - Player1.X) <= Settings.WideGlowRadius) return true;
            if (Player1.BeamHeld && IsPointInNarrowBeam(Player1, x, y, 0.9)) return true;
        }
        if (Player2Active && Player2.RoomId == roomId && Math.Abs(x - Player2.X) <= Settings.WideGlowRadius)
            return true;
        if (Player2.BeamHeld && Player2.RoomId == roomId && IsPointInNarrowBeam(Player2, x, y, 0.9))
            return true;
        return false;
    }

    private bool IsPointInNarrowBeam(ManorChildState c, double tx, double ty, double tol)
    {
        double ox = c.X, oy = c.Y + 1.05;
        double dx = tx - ox, dy = ty - oy;
        double dist = Math.Sqrt(dx * dx + dy * dy);
        if (dist > Settings.BeamRange + tol) return false;
        if (dist <= Settings.BeamFocusAuraRadius + tol) return true;
        double ang = Math.Atan2(dy, dx);
        double diff = Math.Abs(Math.Atan2(Math.Sin(ang - c.AimAngleRad), Math.Cos(ang - c.AimAngleRad)));
        double half = Settings.BeamHalfAngleRad + Math.Atan2(tol, Math.Max(0.5, dist));
        return diff <= half;
    }

    /// <summary>Generous Rope-of-Light lock cone during Tug-of-War so tracking a lunging ghost feels responsive and fair.</summary>
    private bool IsPointInTugBeam(ManorChildState c, double tx, double ty)
    {
        double ox = c.X, oy = c.Y + 1.05;
        double dx = tx - ox, dy = ty - oy;
        double dist = Math.Sqrt(dx * dx + dy * dy);
        if (dist > 17.5) return false;
        if (dist <= 3.0) return true;
        double ang = Math.Atan2(dy, dx);
        double diff = Math.Abs(Math.Atan2(Math.Sin(ang - c.AimAngleRad), Math.Cos(ang - c.AimAngleRad)));
        double half = 0.48 + Math.Atan2(Settings.GhostRadius + 1.35, Math.Max(0.5, dist));
        return diff <= half;
    }

    private void UpdateInstruments()
    {
        var (p1gx, p1gy) = ToGlobalPos(Player1.RoomId, Player1.X, Player1.Y + 0.9);
        var (ggx, ggy) = ToGlobalPos(GhostRoomId, GhostX, GhostY);
        double dy = (ggy - p1gy) * Settings.ThermoFloorPenalty;
        double d = Math.Sqrt((ggx - p1gx) * (ggx - p1gx) + dy * dy);

        // Frostglock (Night 3) leaves icy cold spots behind so the Thermometer guides you along its trail!
        if (CurrentNight.ColdTrailSec > 0.1)
        {
            foreach (var s in Spots)
            {
                if (s.ColdTimer <= 0.1) continue;
                var (sgx, sgy) = ToGlobalPos(s.RoomId, s.X, 1.0);
                double cdy = (sgy - p1gy) * Settings.ThermoFloorPenalty;
                double cd = Math.Sqrt((sgx - p1gx) * (sgx - p1gx) + cdy * cdy) + 3.2;
                if (cd < d) d = cd;
            }
        }

        ThermometerStep = d <= Settings.ThermoStep3MaxDist ? 3
                        : d <= Settings.ThermoStep2MaxDist ? 2
                        : d <= Settings.ThermoStep1MaxDist ? 1 : 0;

        EarReady = Player2.StillTimer >= Settings.EarTrumpetStillSec;
        if (EarReady)
        {
            var (p2gx, p2gy) = ToGlobalPos(Player2.RoomId, Player2.X, Player2.Y + 0.9);
            double edx = ggx - p2gx;
            double edy = ggy - p2gy;
            if (Player2.RoomId == GhostRoomId && Math.Abs(edx) <= 3.4)
                EarReading = EarDirection.Here;
            else
            {
                int sx = Math.Abs(edx) > 2.8 ? Math.Sign(edx) : 0;
                int sy = Math.Abs(edy) > 3.0 ? Math.Sign(edy) : 0;
                EarReading = (sx, sy) switch
                {
                    (0, > 0) => EarDirection.Up, (0, < 0) => EarDirection.Down,
                    (> 0, 0) => EarDirection.Right, (< 0, 0) => EarDirection.Left,
                    (> 0, > 0) => EarDirection.UpRight, (< 0, > 0) => EarDirection.UpLeft,
                    (> 0, < 0) => EarDirection.DownRight, (< 0, < 0) => EarDirection.DownLeft,
                    _ => EarDirection.Here
                };
            }

            // Helpful, room-aware German partner speech bubble when Player 1 raises instruments!
            if (Player1.InstrumentHeld && !Player2Active && PartnerSpeechTimer <= 0.1)
            {
                bool sameRoom = Player2.RoomId == GhostRoomId;
                string line = EarReading switch
                {
                    EarDirection.Here => "Psst! Er ist genau hier!",
                    EarDirection.Left => sameRoom ? "Hier im Raum, weiter links!" : "Ich höre ihn links nebenan!",
                    EarDirection.Right => sameRoom ? "Hier im Raum, weiter rechts!" : "Ich höre ihn rechts nebenan!",
                    EarDirection.Up => "Er ist direkt über uns (oben)!",
                    EarDirection.UpLeft => "Es kommt von oben links!",
                    EarDirection.UpRight => "Es kommt von oben rechts!",
                    EarDirection.Down => "Er ist direkt unter uns (unten)!",
                    EarDirection.DownLeft => "Es kommt von unten links!",
                    EarDirection.DownRight => "Es kommt von unten rechts!",
                    _ => "Ganz still..."
                };
                SetPartnerSpeech(line, 2.2);
            }
        }
        else
        {
            EarReading = EarDirection.None;
        }
    }

    private int FindNearestSpotInRoom(int roomId, double x)
    {
        int best = CurrentSpotId;
        double bestD = double.MaxValue;
        foreach (var s in Spots)
        {
            if (s.RoomId != roomId) continue;
            double d = Math.Abs(s.X - x);
            if (d < bestD) { bestD = d; best = s.Id; }
        }
        return best;
    }

    private static double MoveToward(double a, double b, double maxDelta) =>
        Math.Abs(b - a) <= maxDelta ? b : a + Math.Sign(b - a) * maxDelta;

    // -------------------------------------------------------------------------
    // Per-room geometry3Sharp visibility polygons & spatial sound snapshot
    // -------------------------------------------------------------------------

    private void RebuildRoomOccluders()
    {
        double w = Layout.RoomWidth, h = Layout.RoomHeight;
        for (int r = 0; r < Rooms.Length; r++)
        {
            var polys = roomLightOccluders[r];
            polys.Clear();
            polys.Add(Polygon2d.MakeRectangle(new Vector2d(w * 0.5, -0.25), w + 1.0, 0.5));
            polys.Add(Polygon2d.MakeRectangle(new Vector2d(w * 0.5, h + 0.25), w + 1.0, 0.5));
            polys.Add(Polygon2d.MakeRectangle(new Vector2d(-0.25, h * 0.5), 0.5, h + 1.0));
            polys.Add(Polygon2d.MakeRectangle(new Vector2d(w + 0.25, h * 0.5), 0.5, h + 1.0));
        }
    }

    public void RecomputeVisibility()
    {
        P1Visibility = ComputeChildVisibility(Player1);
        if (Player2Active)
            P2Visibility = ComputeChildVisibility(Player2);
    }

    private Polygon2d ComputeChildVisibility(ManorChildState c)
    {
        var origin = new Vector2d(c.X, c.Y + 1.05);
        double radius = c.BeamHeld ? Settings.BeamRange : Settings.WideGlowRadius;
        return VisibilityPolygon2d.Compute(origin, roomLightOccluders[c.RoomId], radius);
    }

    public bool IsMuffledBetween(int roomA, int roomB)
    {
        if (roomA == roomB) return false;
        if (Rooms[roomA].FloorLevel != Rooms[roomB].FloorLevel) return true;
        var direct = Links.FirstOrDefault(l => l.ConnectsRoom(roomA) && l.ConnectsRoom(roomB));
        return direct == null || !direct.IsOpen;
    }

    /// <param name="forPlayer2">The second PC of a network game hears from where player 2 stands.</param>
    public VillaSoundFrameState BuildSoundFrameState(bool forPlayer2 = false)
    {
        var me = forPlayer2 ? Player2 : Player1;
        var other = forPlayer2 ? Player1 : Player2;
        var (p1gx, p1gy) = ToGlobalPos(me.RoomId, me.X, me.Y);
        var (p2gx, p2gy) = ToGlobalPos(other.RoomId, other.X, other.Y);
        var (ggx, ggy) = ToGlobalPos(GhostRoomId, GhostX, GhostY);
        var r1 = Rooms[me.RoomId];
        int ambIdx = r1.Ambience switch
        {
            "clock" => 0,
            "wind" => 1,
            "rain" => 2,
            _ => 3
        };
        static VillaFloor FloorOf(ManorRoomDef r) => r.Key switch
        {
            "foyer" or "gallery" => VillaFloor.Carpet,
            "kitchen" or "conservatory" => VillaFloor.Stone,
            _ => VillaFloor.Wood
        };
        double sx = SettingTrapSpotId >= 0 ? ToGlobalPos(Spots[SettingTrapSpotId].RoomId, Spots[SettingTrapSpotId].X, 0).wx : 0;
        double sy = SettingTrapSpotId >= 0 ? ToGlobalPos(Spots[SettingTrapSpotId].RoomId, Spots[SettingTrapSpotId].X, 0).wy : 0;
        int ghostRoomSnapshot = GhostRoomId;
        int p1RoomSnapshot = me.RoomId;

        return new VillaSoundFrameState(
            Time: Time,
            Dt: Settings.FixedDt,
            ListenerLayer: 0,
            ListenerX: p1gx,
            ListenerY: p1gy,
            ListenerRoomIndex: ambIdx,
            ListenerMoving: me.Grounded && Math.Abs(me.Vx) > 0.35,
            ListenerOnStair: false,
            ListenerStairDir: 0,
            ListenerGrounded: me.Grounded,
            PartnerLayer: 0,
            PartnerX: p2gx,
            PartnerY: p2gy,
            PartnerMoving: other.Grounded && Math.Abs(other.Vx) > 0.35,
            PartnerOnStair: false,
            PartnerStairDir: 0,
            PartnerGrounded: other.Grounded,
            Player2Active: Player2Active,
            InstrumentHeld: !forPlayer2 && me.InstrumentHeld, // only player 1 carries the thermometer
            ThermometerStep: !forPlayer2 && me.InstrumentHeld ? ThermometerStep : -1,
            EarReady: EarReady,
            IsSettingTrap: SettingTrapSpotId >= 0,
            TrapSetProgress: SettingTrapSpotId >= 0 ? Math.Clamp(SettingTrapTimer / Math.Max(0.1, Settings.TrapSetSec), 0.0, 1.0) : 0.0,
            SettingTrapX: sx,
            SettingTrapY: sy,
            GhostPhase: GhostPhase,
            GhostIsMovingCalm: GhostIsMovingCalm,
            GhostX: ggx,
            GhostY: ggy,
            TugLungeDir: TugLungeDir,
            IsMuffledFn: (_, _, ly, _, sx2, sy2) => Math.Abs(sy2 - ly) > 3.5 || (Math.Abs(sx2 - ggx) < 1.5 && IsMuffledBetween(p1RoomSnapshot, ghostRoomSnapshot)),
            TickEvents: TickAudioEvents,
            AmbienceClip: VillaSoundEngine.AmbienceClipFor(r1.Ambience),
            ListenerFloor: FloorOf(r1),
            PartnerFloor: FloorOf(Rooms[other.RoomId]),
            GhostVoicePitch: CurrentNight.VoicePitch,
            ManorVoices: true);
    }

    public ManorSensorView GetSensorView()
    {
        bool ghostVis = GhostPhase is VillaGhostPhase.Fleeing or VillaGhostPhase.Hunting or VillaGhostPhase.TrappedTugOfWar or VillaGhostPhase.Caught || GhostRevealFlashTimer > 0 || DollInLight;
        return new ManorSensorView(
            Time: Time,
            Outcome: Outcome,
            Flames: Flames,
            TrapsCarried: TrapsCarried,
            P1RoomId: Player1.RoomId,
            P1X: Player1.X,
            P1Y: Player1.Y,
            P2RoomId: Player2.RoomId,
            P2X: Player2.X,
            P2Y: Player2.Y,
            PartnerWaiting: PartnerWaiting,
            IsSettingTrap: SettingTrapSpotId >= 0,
            IsSlidingSecret: SlidingLinkId >= 0,
            ThermometerStep: Player1.InstrumentHeld ? ThermometerStep : -1,
            EarReading: EarReady ? EarReading : EarDirection.None,
            EarReady: EarReady,
            LastSound: LastSound,
            GhostVisibleNow: ghostVis,
            VisibleGhostRoomId: ghostVis ? GhostRoomId : -1,
            VisibleGhostX: ghostVis ? GhostX : double.NaN,
            VisibleGhostY: ghostVis ? GhostY : double.NaN,
            GhostInTugOfWar: GhostPhase == VillaGhostPhase.TrappedTugOfWar,
            TugLungeState: TugLungeState,
            TugLungeDir: TugLungeDir,
            GhostHuntingNow: GhostPhase == VillaGhostPhase.Hunting,
            TrappedSpotIds: Spots.Where(s => s.HasTrap).Select(s => s.Id).ToArray(),
            LitLampIds: Lamps.Where(l => l.Lit).Select(l => l.Id).ToArray(),
            LinkOpenStates: Links.Select(l => l.IsOpen).ToArray(),
            LitFootprints: Footprints.Where(f => IsPointLitInRoom(f.RoomId, f.X, f.Y)).ToArray());
    }

    /// <summary>
    /// The one next step, in plain German. Uses only what the players have seen or measured, never the hidden ghost.
    /// Keys are written in square brackets; the host draws them as key caps.
    /// </summary>
    /// <param name="me">The child in front of this screen; null when one screen is shared, then the line names who is meant.</param>
    public string GetGoalLineDe(ManorChildState? me = null) =>
        Worded(DollGoalLineDe() ?? ForGhost(Player2Active && SharedWorkLineDe(me) is { } line ? line : GoalLineDe()));

    /// <summary>Two play: the next step belongs to one of them, and the other hears what to wait for.</summary>
    private string? SharedWorkLineDe(ManorChildState? me)
    {
        if (FreeRoam || Outcome != VillaRoundOutcome.InProgress) return null;
        bool lantern = me == Player1, tinker = me == Player2;
        if (GhostPhase == VillaGhostPhase.TrappedTugOfWar)
            return tinker ? "Er sitzt in der Falle! Das Laternenkind muss ihn festhalten." : null;
        if (GhostPhase is VillaGhostPhase.Fleeing or VillaGhostPhase.Hunting || SettingTrapSpotId >= 0) return null;
        if (Spots.Any(s => s.HasTrap))
            return lantern ? Say("Die Falle steht. Leuchte ihn mit [Linksklick] an, sodass er hineinflieht.", "Die Falle steht. Halte den Finger auf ihn, sodass er hineinflieht.")
                : tinker ? "Die Falle steht. Jetzt muss das Laternenkind ihn anleuchten."
                : "Die Falle steht. Laternenkind, leuchte ihn hinein!";
        if (RecentColdStep >= 3)
            return lantern ? "Eiskalt! Sag dem Tüftlerkind: Falle daneben stellen!"
                : tinker ? "Eiskalt! Stell die Falle an ein Versteck daneben."
                : "Eiskalt! Tüftlerkind, stell die Falle daneben.";
        if (lantern)
            return RecentColdStep < 0
                ? Say("Miss mit [Rechtsklick], wie nah er ist. Wohin, hört das Tüftlerkind.", "Tippe auf das Thermometer. Wohin ihr müsst, hört das Tüftlerkind.")
                : "Noch nicht eiskalt. Frag das Tüftlerkind, wohin ihr müsst.";
        if (tinker) return Say("Horche mit [Rechtsklick] und sag dem Laternenkind, wohin.", "Tippe auf das Ohr und sag dem Laternenkind, wohin.");
        return "Tüftlerkind, horche wohin. Laternenkind, miss wie nah.";
    }

    private string GoalLineDe()
    {
        if (FreeRoam)
            return BelfryGiftOpened
                ? Say("Frohe Weihnachten! Lauft herum, so lange ihr wollt. [Esc] Menü", "Frohe Weihnachten! Lauft herum, so lange ihr wollt.")
                : "Frohe Weihnachten! Oben im Glockenturm wartet noch etwas auf euch.";
        if (Outcome == VillaRoundOutcome.Won) return $"{CurrentNight.GhostNameDe} ist gefangen!";
        if (Outcome == VillaRoundOutcome.Lost) return "Fast geschafft!";
        if (GhostPhase == VillaGhostPhase.TrappedTugOfWar)
        {
            if (Player1.RoomId != GhostRoomId) return $"Er sitzt in der Falle! Schnell zum Raum: {Rooms[GhostRoomId].NameDe}";
            if (!GhostInBeam) return Say("[Linksklick] halten und auf den Geist zielen!", "Halte den Finger auf den Geist!");
            return TugLungeState >= 1 ? (TugLungeDir > 0 ? Say("Er zieht nach rechts. Halte dagegen: [A]", "Er zieht! Bleib mit dem Finger auf ihm.") : Say("Er zieht nach links. Halte dagegen: [D]", "Er zieht! Bleib mit dem Finger auf ihm.")) : "Gut so, weiter festhalten!";
        }
        if (GhostPhase == VillaGhostPhase.Fleeing) return "Er flieht!";
        if (GhostPhase == VillaGhostPhase.Hunting) return Say("Er ist wütend! Stell dich unter eine brennende Lampe, [E] zündet sie an.", "Er ist wütend! Stell dich unter eine brennende Lampe. Antippen zündet sie an.");
        if (SettingTrapSpotId >= 0) return "Die Falle wird aufgestellt ...";
        if (Spots.Any(s => s.HasTrap)) return Say("Leuchte den Geist mit [Linksklick] an, sodass er in die Falle flieht.", "Halte den Finger auf den Geist, sodass er in die Falle flieht.");
        return RecentColdStep switch
        {
            >= 3 => Say("Eiskalt, er steckt hier! Stell die Falle mit [T] an ein Versteck daneben.", "Eiskalt, er steckt hier! Stell die Falle an ein Versteck daneben."),
            2 => Say("Kalt, er ist ganz in der Nähe. Such weiter mit [Rechtsklick].", "Kalt, er ist ganz in der Nähe. Such weiter mit dem Ohr."),
            1 => "Nur kühl. Geh dorthin, wo das Hörrohr hinzeigt.",
            0 => "Hier ist es warm, der Geist ist weit weg. Folge dem Hörrohr.",
            _ => Say("Wo steckt der Geist? Halte [Rechtsklick] und horche.", "Wo steckt der Geist? Tippe auf das Ohr und horche.")
        };
    }

    // -------------------------------------------------------------------------
    // Prompts: what each key does right here (same order of checks as the actions themselves)
    // -------------------------------------------------------------------------

    public IReadOnlyList<ManorPrompt> BuildPrompts(ManorChildState c)
    {
        var list = new List<ManorPrompt>(4);
        if (GhostPhase == VillaGhostPhase.TrappedTugOfWar && c.RoomId == GhostRoomId) return list;
        var near = FindNearestLink(c.RoomId, c.X, Settings.InteractRange, onlyOpenRooms: true);

        string? use = DescribeUse(c, near);
        if (use != null) list.Add(new ManorPrompt(ManorPromptKey.Use, use));

        foreach (bool up in new[] { true, false })
        {
            string? go = DescribeUpDown(c, near, up);
            if (go != null) list.Add(new ManorPrompt(up ? ManorPromptKey.Up : ManorPromptKey.Down, go));
        }

        if (!FreeRoam && SettingTrapSpotId < 0 && MaySetTraps(c))
        {
            var spot = Spots.Where(s => s.RoomId == c.RoomId && Math.Abs(c.X - s.X) <= Settings.InteractRange)
                .OrderBy(s => Math.Abs(c.X - s.X)).FirstOrDefault();
            if (spot is { HasTrap: true }) list.Add(new ManorPrompt(ManorPromptKey.Trap, "Falle einstecken"));
            else if (spot != null && TrapsCarried > 0) list.Add(new ManorPrompt(ManorPromptKey.Trap, "Falle stellen"));
        }
        return list;
    }

    private string? DescribeUse(ManorChildState c, ManorLinkState? near)
    {
        if (c.RoomId == Layout.BelfryGiftRoomId)
        {
            if (BelfryTrapWaiting && Math.Abs(c.X - Layout.BelfryRewardTrapX) <= Settings.InteractRange) return "Zweite Falle nehmen";
            if (Math.Abs(c.X - Layout.BelfryGiftX) <= Settings.InteractRange) return BelfryGiftOpened ? "Brief noch einmal lesen" : "Geschenk öffnen";
        }
        if (c.RoomId == Layout.BelfryLeverRoomId && IsRoomOpenThisNight(Layout.BelfryGiftRoomId)
            && Math.Abs(c.X - Layout.BelfryLeverX) <= Settings.InteractRange + 0.4)
            return BelfryGateBolted ? null : "Hebel ziehen";
        if (near is { Kind: "BelfryGate" }) return near.IsOpen ? "Zum Glockenturm" : Player2Active ? null : "Partner zum Hebel schicken";
        if (near is { Kind: "Trapdoor", IsOpen: false }) return c.RoomId == near.RoomA ? "Falltür entriegeln" : null;
        if (near is { Kind: "SecretPassage", IsOpen: false } && Math.Abs(c.X - near.EndpointX(c.RoomId)) <= 2.2)
            return SlidingLinkId >= 0 ? null : "Hier ist etwas locker ...";
        if (near is { Kind: "SideDoor" }) return near.IsOpen ? "Tür zumachen" : "Tür aufmachen";
        int toy = ToyFor(c, near);
        if (Lamps.Any(l => l.RoomId == c.RoomId && !l.Lit && Math.Abs(c.X - l.X) <= Settings.InteractRange)) return "Lampe anzünden";
        return toy >= 0 ? "Anstupsen" : null;
    }

    private string? DescribeUpDown(ManorChildState c, ManorLinkState? near, bool up)
    {
        var dw = FindDirectionalLink(c.RoomId, c.X, Settings.InteractRange, "Dumbwaiter", preferUp: up);
        if (dw != null) return $"Aufzug: {Rooms[dw.OtherRoom(c.RoomId)].NameDe}";
        if (near == null || !near.IsUnlocked) return null;
        string target = Rooms[near.OtherRoom(c.RoomId)].NameDe;
        bool goesUp = Rooms[near.OtherRoom(c.RoomId)].FloorLevel > Rooms[c.RoomId].FloorLevel;
        return near.Kind switch
        {
            "Stairs" => goesUp == up ? $"Treppe: {target}" : null,
            "Trapdoor" => near.IsOpen && goesUp == up ? $"Falltür: {target}" : null,
            "BackDoor" => near.IsOpen && up ? target : null,
            "SecretPassage" => near.IsOpen && up ? $"Geheimgang: {target}" : null,
            "SideDoor" or "BelfryGate" => up && near.IsOpen ? target : null,
            _ => null
        };
    }

    public ulong ComputeDeterminismHash()
    {
        ulong h = 14695981039346656037UL;
        void Mix(long v) { h ^= (ulong)v; h *= 1099511628211UL; }
        void MixD(double d) => Mix(BitConverter.DoubleToInt64Bits(Math.Round(d, 5)));
        Mix(Tick); Mix(Flames); Mix(TrapsCarried); Mix((long)GhostPhase);
        Mix(Player1.RoomId); MixD(Player1.X); Mix(Player2.RoomId); MixD(Player2.X);
        Mix(GhostRoomId); MixD(GhostX); Mix(CurrentSpotId);
        if (GhostIsDoll) { Mix(DollInLight ? 1 : 0); Mix(BroomSpotId); Mix(BroomDirX + 3 * BroomDirY); }
        foreach (var s in Spots) Mix(s.HasTrap ? 1 : 0);
        foreach (var l in Links) Mix(l.IsOpen ? 1 : 0);
        return h;
    }
}
