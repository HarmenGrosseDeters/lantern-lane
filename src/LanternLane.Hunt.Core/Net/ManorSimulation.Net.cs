namespace LanternLane.Hunt.Core;

/// <summary>
/// The state that a second PC needs to show and hear the game. The rules run on the hosting PC only; the other one
/// copies this state into its own simulation and draws it. A test compares every public property after the copy,
/// so that a new one cannot be forgotten here.
/// </summary>
public sealed partial class ManorSimulation
{
    private const int MaxFootprints = 400;

    /// <summary>A guest goes back to their own game: drops what a reset would keep of the host's.</summary>
    public void LeaveRemoteGame()
    {
        RemoteSecondPlayer = false;
        Array.Clear(CollectedStars); // the own stars come back from the own save
    }

    public void SyncState(NetSync s)
    {
        int night = s.I(CurrentNight.NightNumber);
        if (s.Reading && night != CurrentNight.NightNumber)
        {
            CurrentNight = Layout.Nights.FirstOrDefault(n => n.NightNumber == night)
                           ?? throw new InvalidDataException("unknown night " + night);
            openRoomsThisNight = new HashSet<int>(CurrentNight.OpenRoomIds);
        }

        int rooms = Rooms.Length, spots = Spots.Length, links = Links.Length;

        Tick = s.I(Tick);
        Time = s.D(Time);
        RemoteSecondPlayer = s.B(RemoteSecondPlayer);
        Player2Active = s.B(Player2Active);
        PartnerWaiting = s.B(PartnerWaiting);
        Flames = s.Range(Flames, 0, 99);
        TrapsCarried = s.Range(TrapsCarried, 0, 99);
        ExtraHints = s.I(ExtraHints);
        CaughtGhostCount = s.I(CaughtGhostCount);
        FunnyHatUnlocked = s.B(FunnyHatUnlocked);
        Outcome = s.E(Outcome);
        BelfryLeverHeldTimer = s.D(BelfryLeverHeldTimer);
        BelfryGateBolted = s.B(BelfryGateBolted);
        BelfryTrapCollected = s.B(BelfryTrapCollected);
        BelfryGiftOpened = s.B(BelfryGiftOpened);
        GiftLetterRequested = s.B(GiftLetterRequested);
        FireworksAge = s.D(FireworksAge);
        ActiveToy = s.Range(ActiveToy, -1, Toys.Length);
        ToyAge = s.D(ToyAge);
        ToyLine = s.Range(ToyLine, 0, 9);
        TeaserAge = s.D(TeaserAge);
        FreeRoam = s.B(FreeRoam);
        HoldsDone = s.Range(HoldsDone, 0, 99);
        RecentColdStep = s.Range(RecentColdStep, -1, 3);
        PartnerGoingToLever = s.B(PartnerGoingToLever);
        DumbwaiterRopeSwing = s.D(DumbwaiterRopeSwing);
        ActiveCritterKind = s.Range(ActiveCritterKind, 0, 3);
        CritterRoomId = s.Range(CritterRoomId, -1, rooms - 1);
        CritterX = s.D(CritterX);
        CritterDir = s.D(CritterDir);
        CritterTimer = s.D(CritterTimer);
        SettingTrapSpotId = s.Range(SettingTrapSpotId, -1, spots - 1);
        SettingTrapTimer = s.D(SettingTrapTimer);
        SlidingLinkId = s.Range(SlidingLinkId, -1, links - 1);
        SlidingLinkTimer = s.D(SlidingLinkTimer);

        GhostPhase = s.E(GhostPhase);
        GhostRoomId = s.Range(GhostRoomId, 0, rooms - 1);
        GhostX = s.D(GhostX);
        GhostY = s.D(GhostY);
        PrevGhostX = s.D(PrevGhostX);
        PrevGhostY = s.D(PrevGhostY);
        CurrentSpotId = s.Range(CurrentSpotId, 0, spots - 1);
        var favorites = new int[s.Range(FavoriteSpotIds.Length, 0, spots)];
        for (int i = 0; i < favorites.Length; i++) favorites[i] = s.Range(s.Reading ? 0 : FavoriteSpotIds[i], 0, spots - 1);
        FavoriteSpotIds = favorites;
        GhostRevealFlashTimer = s.D(GhostRevealFlashTimer);
        GhostInBeam = s.B(GhostInBeam);
        FrightCooldown = s.D(FrightCooldown);
        HuntTimer = s.D(HuntTimer);
        PostHuntBreakTimer = s.D(PostHuntBreakTimer);
        bool moving = s.B(GhostIsMovingCalm);
        if (s.Reading)
        {
            // Only the fact that it is under way matters for drawing and sound; the way itself stays with the host.
            ghostPath.Clear();
            ghostPathStep = 0;
            if (moving) ghostPath.Add(CurrentSpotId);
        }
        DollInLight = s.B(DollInLight);
        BroomSpotId = s.Range(BroomSpotId, -1, spots - 1);
        BroomDirX = s.Range(BroomDirX, -1, 1);
        BroomDirY = s.Range(BroomDirY, -1, 1);
        BroomAge = s.D(BroomAge);
        DollSlipCount = s.I(DollSlipCount);
        TrappedSpotId = s.Range(TrappedSpotId, -1, spots - 1);
        TugProgressSec = s.D(TugProgressSec);
        TugBeamLostTimer = s.D(TugBeamLostTimer);
        TugArrivalTimer = s.D(TugArrivalTimer);
        TugEngaged = s.B(TugEngaged);
        TugLungeState = s.Range(TugLungeState, 0, 2);
        TugLungeDir = s.Range(TugLungeDir, -1, 1);
        HitStopTimer = s.D(HitStopTimer);
        ScreenShakeTimer = s.D(ScreenShakeTimer);
        SparkBurstTimer = s.D(SparkBurstTimer);
        SparkBurstRoomId = s.Range(SparkBurstRoomId, 0, rooms - 1);
        SparkBurstX = s.D(SparkBurstX);
        SparkBurstY = s.D(SparkBurstY);

        ThermometerStep = s.Range(ThermometerStep, 0, 3);
        EarReading = s.E(EarReading);
        EarReady = s.B(EarReady);
        var kind = s.E(LastSound.Kind);
        double pan = s.D(LastSound.Pan), loud = s.D(LastSound.Loudness), at = s.D(LastSound.Time);
        int soundRoom = s.Range(LastSound.RoomIndex, -1, rooms - 1);
        LastSound = new(kind, pan, loud, at, soundRoom);
        LastSoundVertical = s.Range(LastSoundVertical, -1, 1);
        LastSoundLabelDe = s.S(LastSoundLabelDe);
        LastSoundMood = s.E(LastSoundMood);
        PartnerSpeechDe = s.S(PartnerSpeechDe);
        PartnerSpeechTimer = s.D(PartnerSpeechTimer);
        feedback = s.S(feedback);
        GentleRope = s.B(GentleRope);
        LastFeedbackTimer = s.D(LastFeedbackTimer);
        LastFeedbackWarning = s.B(LastFeedbackWarning);

        FrightCount = s.I(FrightCount);
        TrapSnapCount = s.I(TrapSnapCount);
        DoorSlamCount = s.I(DoorSlamCount);
        SecretUseCount = s.I(SecretUseCount);
        MaxSignGapSec = s.D(MaxSignGapSec);
        GhostPeekRoomId = s.Range(GhostPeekRoomId, -1, rooms - 1);
        GhostPeekX = s.D(GhostPeekX);
        GhostPeekCount = s.I(GhostPeekCount);
        GhostRerouteCount = s.I(GhostRerouteCount);
        GhostAnswerCount = s.I(GhostAnswerCount);
        GhostLightFleeCount = s.I(GhostLightFleeCount);
        GhostLureCount = s.I(GhostLureCount);

        SyncChild(s, Player1, rooms);
        SyncChild(s, Player2, rooms);

        foreach (var l in Lamps) l.Lit = s.B(l.Lit);
        foreach (var l in Links)
        {
            l.IsOpen = s.B(l.IsOpen);
            l.IsUnlocked = s.B(l.IsUnlocked);
            l.SlideFraction = s.D(l.SlideFraction);
            l.DoorAnim = s.D(l.DoorAnim);
            l.SlamTimer = s.D(l.SlamTimer);
        }
        foreach (var p in Spots)
        {
            p.HasTrap = s.B(p.HasTrap);
            p.TraceTimer = s.D(p.TraceTimer);
            p.ColdTimer = s.D(p.ColdTimer);
        }
        for (int i = 0; i < rooms; i++) VisitedRooms[i] = s.B(VisitedRooms[i]);
        for (int i = 0; i < rooms; i++) CollectedStars[i] = s.B(CollectedStars[i]);

        int count = s.Range(Math.Min(Footprints.Count, MaxFootprints), 0, MaxFootprints);
        var prints = new ManorFootprint[count];
        for (int i = 0; i < count; i++)
        {
            var f = s.Reading ? null : Footprints[i];
            int room = s.Range(f?.RoomId ?? 0, 0, rooms - 1);
            double x = s.D(f?.X ?? 0), y = s.D(f?.Y ?? 0), dir = s.D(f?.DirX ?? 0);
            bool left = s.B(f?.IsLeft ?? false);
            double age = s.D(f?.Age ?? 0), max = s.D(f?.MaxAge ?? 0);
            prints[i] = f ?? new ManorFootprint { RoomId = room, X = x, Y = y, DirX = dir, IsLeft = left, Age = age, MaxAge = max };
        }
        if (s.Reading)
        {
            Footprints.Clear();
            Footprints.AddRange(prints);
        }
    }

    /// <summary>For a second PC in a step without news: the ghost stays where it is shown.</summary>
    public void HoldGhost() { PrevGhostX = GhostX; PrevGhostY = GhostY; }

    private static void SyncChild(NetSync s, ManorChildState c, int rooms)
    {
        c.RoomId = s.Range(c.RoomId, 0, rooms - 1);
        c.X = s.D(c.X);
        c.Y = s.D(c.Y);
        c.Vx = s.D(c.Vx);
        c.Vy = s.D(c.Vy);
        c.Facing = s.Range(c.Facing, -1, 1);
        c.AimAngleRad = s.D(c.AimAngleRad);
        c.Grounded = s.B(c.Grounded);
        c.BeamHeld = s.B(c.BeamHeld);
        c.InstrumentHeld = s.B(c.InstrumentHeld);
        c.PortalCooldown = s.D(c.PortalCooldown);
        c.StillTimer = s.D(c.StillTimer);
        c.RoomFadeTimer = s.D(c.RoomFadeTimer);
        c.FrightPoseTimer = s.D(c.FrightPoseTimer);
        c.CheerTimer = s.D(c.CheerTimer);
        c.DoorPushTimer = s.D(c.DoorPushTimer);
        c.IdleTimer = s.D(c.IdleTimer);
        c.StepPhase = s.D(c.StepPhase);
        c.PrevRoomId = s.Range(c.PrevRoomId, 0, rooms - 1);
        c.PrevX = s.D(c.PrevX);
        c.PrevY = s.D(c.PrevY);
        c.PrevAim = s.D(c.PrevAim);
    }
}
