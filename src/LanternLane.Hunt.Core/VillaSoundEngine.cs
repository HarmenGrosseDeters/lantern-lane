namespace LanternLane.Hunt.Core;

public enum VillaSoundBus
{
    Sfx,
    Ghost,
    Room,
    Instrument
}

public enum VillaSoundKind
{
    GhostCalmSigh,
    GhostMoveSwish,
    GhostFrightShriek,
    GhostAngryChain,
    GhostHuntOverSigh,
    GhostBreathLoop,
    LampOutPuff,
    LampOutGlass,
    LampLit,
    DoorChildOpen,
    DoorChildClose,
    DoorChildCreak,
    DoorGhostSlam,
    TrapSetRatchet,
    TrapSnapClap,
    TrapSnapBell,
    TrapPickup,
    TugRopeCreak,
    FlameLost,
    FootstepWood,
    FootstepCarpet,
    FootstepStair,
    BookcaseScrape,
    TrapdoorBolt,
    TrapdoorBang,
    LeverWheel,
    GateBolt,
    PartnerHop,
    ThermoTick,
    RoomAmbClock,
    RoomAmbWind,
    RoomAmbRain,
    BackRoomCreak,
    CritterCat,
    CritterMouse,
    CritterOwl,
    StarChime,
    Firework,
    CatchFanfare,
    PageTurn,
    GhostVoice,
    GhostTouch,
    GhostTiptoe
}

/// <summary>What the ghost of the nine-room villa has to say. The numbers travel in <see cref="VillaAudioEvent.Aux"/>.</summary>
public enum GhostMood
{
    None, Sigh, Hum, Giggle, Curious, Startled, Whisper, Tease, Yawn, Sneeze, Knock, Grumble, Struggle, Aww, Boo,
    Cackle, Sweep, Swish, Doll // only the witch
}

/// <summary>What the children walk on.</summary>
public enum VillaFloor { ByPosition, Wood, Carpet, Stone }

/// <summary>
/// Read-only event emitted by VillaSimulation / VillaV2Simulation during a fixed tick
/// with its exact world position so simultaneous events in the same tick all play accurately.
/// </summary>
public readonly record struct VillaAudioEvent(
    int EventBit,
    double X,
    double Y,
    int Layer = 0,
    int Aux = 0);

/// <summary>
/// A scheduled or live sound voice planned by VillaSoundEngine.
/// </summary>
public sealed class VillaActiveVoice
{
    public int VoiceId { get; init; }
    public VillaSoundKind Kind { get; init; }
    public string ClipName { get; init; } = "";
    public VillaSoundBus Bus { get; init; }
    public bool Spatial { get; init; } = true;
    public bool TrackGhost { get; init; }
    public double SourceX { get; set; }
    public double SourceY { get; set; }
    public int SourceLayer { get; set; }
    public double BaseGainDb { get; init; }
    public double Pitch { get; set; } = 1.0;
    public double DelaySec { get; set; }
    public double Pan { get; set; }
    public double DistanceDb { get; set; }
    public bool Muffled { get; set; }
    public bool Active { get; set; } = true;

    // Runtime mixer cursor & 900 Hz biquad low-pass filter state
    public double SamplePos { get; set; }
    public double LpX1 { get; set; }
    public double LpX2 { get; set; }
    public double LpY1 { get; set; }
    public double LpY2 { get; set; }
}

/// <summary>
/// Read-only listener & world snapshot fed to VillaSoundEngine every fixed tick (1/60 s).
/// Contains zero write-back paths to gameplay, visuals, or goal lines.
/// </summary>
public readonly record struct VillaSoundFrameState(
    double Time,
    double Dt,
    int ListenerLayer,
    double ListenerX,
    double ListenerY,
    int ListenerRoomIndex,
    bool ListenerMoving,
    bool ListenerOnStair,
    double ListenerStairDir,
    bool ListenerGrounded,
    int PartnerLayer,
    double PartnerX,
    double PartnerY,
    bool PartnerMoving,
    bool PartnerOnStair,
    double PartnerStairDir,
    bool PartnerGrounded,
    bool Player2Active,
    bool InstrumentHeld,
    int ThermometerStep,
    bool EarReady,
    bool IsSettingTrap,
    double TrapSetProgress,
    double SettingTrapX,
    double SettingTrapY,
    VillaGhostPhase GhostPhase,
    bool GhostIsMovingCalm,
    double GhostX,
    double GhostY,
    int TugLungeDir,
    Func<int, double, double, int, double, double, bool> IsMuffledFn,
    IReadOnlyList<VillaAudioEvent> TickEvents,
    string? AmbienceClip = null,
    VillaFloor ListenerFloor = VillaFloor.ByPosition,
    VillaFloor PartnerFloor = VillaFloor.ByPosition,
    double GhostVoicePitch = 1.0,
    bool ManorVoices = false);

/// <summary>
/// Deterministic spatial sound planner for Villa Hunt v1 & v2.
/// Supports 32 simultaneous voices (never cutting off an active voice), exact distance dB curve,
/// 28-unit full stereo pan, 900 Hz muffling for other floor or closed door (identical sound),
/// -6 dB room ducking while ghost is audible, -12 dB Ear Trumpet ducking + floor-pitched breathing,
/// 1/2/4/8 Hz Thermometer glass ticks, and non-repeating 3+ variant selection.
/// </summary>
public sealed class VillaSoundEngine
{
    public const int MaxVoices = 32;
    public const double FullPanDistance = 28.0;
    public const double MuffleCutoffHz = 900.0;
    public const double RoomDuckOnGhostDb = -6.0;
    public const double EarTrumpetDuckOtherDb = -12.0;

    public const int EventCritterCat = 1 << 24;
    public const int EventCritterMouse = 1 << 25;
    public const int EventCritterOwl = 1 << 26;
    public const int EventStar = 1 << 27;
    /// <summary>The ghost says something; Aux is a <see cref="GhostMood"/>.</summary>
    public const int EventGhostVoice = 1 << 28;
    /// <summary>The ghost touches its hiding place; Aux is an index into <see cref="TouchKinds"/>.</summary>
    public const int EventGhostTouch = 1 << 29;
    /// <summary>A rocket bursts over the town, far away.</summary>
    public const int EventFirework = 1 << 30;

    public static readonly IReadOnlyList<string> TouchKinds = ["wood", "pans", "glass", "book", "chain", "leaves", "cloth", "steam", "gears", "metal"];

    private static string[] Takes(string name, int n) => Enumerable.Range(1, n).Select(k => $"{name}_{k}.wav").ToArray();

    // Clips and loudness for each mood. Near and far is done by the distance curve.
    private static readonly Dictionary<GhostMood, (string[] Clips, double GainDb)> MoodClips = new()
    {
        [GhostMood.Hum] = (Takes("ghost_hum", 5), -2.0),
        [GhostMood.Giggle] = (Takes("ghost_giggle", 6), 0.5),
        [GhostMood.Curious] = (Takes("ghost_curious", 4), 0.0),
        [GhostMood.Startled] = (Takes("ghost_startled", 4), 1.0),
        [GhostMood.Whisper] = (Takes("ghost_whisper", 4), 1.5),
        [GhostMood.Tease] = (Takes("ghost_tease", 4), -1.0),
        [GhostMood.Yawn] = (Takes("ghost_yawn", 3), 0.0),
        [GhostMood.Sneeze] = (Takes("ghost_sneeze", 3), 0.5),
        [GhostMood.Knock] = (Takes("ghost_knock", 4), 1.0),
        [GhostMood.Grumble] = (Takes("ghost_grumble", 4), 0.0),
        [GhostMood.Struggle] = (Takes("ghost_struggle", 4), -4.0),
        [GhostMood.Aww] = (Takes("ghost_aww", 3), 0.0),
        [GhostMood.Boo] = (Takes("ghost_boo", 3), 1.0),
        [GhostMood.Cackle] = (Takes("witch_cackle", 4), 0.0),
        [GhostMood.Sweep] = (Takes("witch_sweep", 3), 1.0),
        [GhostMood.Swish] = (Takes("witch_swish", 3), 1.0),
        [GhostMood.Doll] = (Takes("witch_doll", 2), -1.0)
    };
    private static readonly string[][] TouchClips = TouchKinds.Select(k => Takes("touch_" + k, 2)).ToArray();
    private static readonly string[] FireworkClips = Takes("firework", 4);
    private static readonly string[] TiptoeClips = Takes("ghost_tiptoe", 4);
    private static readonly string[] FrightClips = ["ghost_fright.wav", .. Takes("ghost_fright_more", 3)];

    /// <summary>Clips of the nine-room villa on top of <see cref="GetAllReferencedClipFiles"/>. The game also runs without them.</summary>
    public static readonly IReadOnlyList<string> ManorClipFiles =
    [
        "amb_hearth.wav", "amb_boiler.wav", "amb_library.wav", "amb_clockloft.wav", "amb_tower.wav",
        "star_chime.wav", "catch_fanfare.wav", "page_turn.wav",
        .. MoodClips.Values.SelectMany(m => m.Clips), .. TouchClips.SelectMany(c => c), .. TiptoeClips, .. FrightClips.Skip(1), .. FireworkClips
    ];

    /// <summary>Room sound for the word in the layout file.</summary>
    public static string AmbienceClipFor(string word) => word switch
    {
        "clock" => "amb_room1_clock.wav",
        "wind" => "amb_room2_wind.wav",
        "drip" or "rain" => "amb_room3_rain.wav",
        "hearth" => "amb_hearth.wav",
        "boiler" => "amb_boiler.wav",
        "gears" => "amb_clockloft.wav",
        "tower" => "amb_tower.wav",
        _ => "amb_library.wav"
    };

    private static readonly string[] GhostSighClips = ["ghost_sigh_1.wav", "ghost_sigh_2.wav", "ghost_sigh_3.wav"];
    private static readonly string[] GhostMoveClips = ["ghost_move_1.wav", "ghost_move_2.wav", "ghost_move_3.wav", "ghost_move_4.wav"];
    private static readonly string[] GhostAngryClips = ["ghost_angry_1.wav", "ghost_angry_2.wav", "ghost_angry_3.wav"];
    private static readonly string[] DoorOpenClips = ["door_child_open_1.wav", "door_child_open_2.wav"];
    private static readonly string[] DoorCloseClips = ["door_child_close_1.wav", "door_child_close_2.wav"];
    private static readonly string[] CreakClips = ["creak_1.wav", "creak_2.wav", "creak_3.wav"];
    private static readonly string[] GhostSlamClips = ["door_ghost_slam_1.wav", "door_ghost_slam_2.wav", "door_ghost_slam_3.wav"];
    private static readonly string[] ThermoClips = ["thermo_tick_1.wav", "thermo_tick_2.wav", "thermo_tick_3.wav"];
    private static readonly string[] StepWoodClips = ["step_wood_1.wav", "step_wood_2.wav", "step_wood_3.wav", "step_wood_4.wav"];
    private static readonly string[] StepCarpetClips = ["step_carpet_1.wav", "step_carpet_2.wav", "step_carpet_3.wav", "step_carpet_4.wav"];
    private static readonly string[] StepStairClips = ["step_stair_1.wav", "step_stair_2.wav", "step_stair_3.wav", "step_stair_4.wav"];

    public List<VillaActiveVoice> Voices { get; } = new(MaxVoices);
    public int TotalStartedCount { get; private set; }
    public int LastTickStartedCount { get; private set; }

    // Continuous state for mixer
    public bool EarTrumpetActive { get; private set; }
    public double EarBreathPan { get; private set; }
    public double EarBreathDistanceDb { get; private set; }
    public double EarBreathPitch { get; private set; } = 1.0;
    public bool GhostAudibleNow { get; private set; }
    public double RoomDuckDb { get; private set; }
    public double OtherDuckDb { get; private set; }
    public string ActiveRoomAmbienceClip { get; private set; } = "amb_room1_clock.wav";
    public double RoomAmbienceBaseDb { get; private set; } = -22.0;
    public string ActiveMusicClip { get; set; } = "";

    // Volume controls (0..1 linear, wired to pause menu sliders)
    public double MasterVolume { get; set; } = 1.0;
    public double GhostVolume { get; set; } = 1.0;
    public double RoomVolume { get; set; } = 1.0;
    public double MusicVolume { get; set; } = 0.72;

    // Every set of takes is a pack of cards: all are played before one comes again.
    private readonly Dictionary<string, (int[] Order, int Next)> decks = new();
    private double ghostGrumbleTimer, ghostStruggleTimer, ghostSpeaksUntil;
    private ulong rng = 0x517CC1B727220A95UL;
    private int nextVoiceId = 1;

    private double p1StepAccum, p2StepAccum;
    private double thermoTimer;
    private double ratchetTimer;
    private double ghostSwishTimer;
    private double ghostAngryTimer;
    private double backRoomCreakTimer = 7.5;
    private int p1StairStepCount, p2StairStepCount;

    public void Reset(int seed = 1)
    {
        Voices.Clear();
        decks.Clear();
        ghostGrumbleTimer = ghostStruggleTimer = ghostSpeaksUntil = 0.0;
        rng = 0x9E3779B97F4A7C15UL ^ (ulong)(uint)seed;
        if (rng == 0) rng = 1;
        nextVoiceId = 1;
        TotalStartedCount = 0;
        LastTickStartedCount = 0;
        EarTrumpetActive = false;
        GhostAudibleNow = false;
        RoomDuckDb = 0.0;
        OtherDuckDb = 0.0;
        p1StepAccum = p2StepAccum = 0.0;
        thermoTimer = ratchetTimer = ghostSwishTimer = ghostAngryTimer = 0.0;
        backRoomCreakTimer = 7.5;
        p1StairStepCount = p2StairStepCount = 0;
    }

    /// <summary>
    /// Exact loudness curve by distance:
    /// <= 3 u: 0 dB, 15 u: -9 dB, 30 u: -16 dB, 45 u: -22 dB, >= 60 u: -28 dB.
    /// Guarantees one spot (15 u) is 7 dB louder than two spots (30 u) (>= 6 dB).
    /// </summary>
    public static double DistanceToDb(double distance)
    {
        if (distance <= 3.0) return 0.0;
        if (distance <= 15.0) return Lerp(0.0, -9.0, (distance - 3.0) / 12.0);
        if (distance <= 30.0) return Lerp(-9.0, -16.0, (distance - 15.0) / 15.0);
        if (distance <= 45.0) return Lerp(-16.0, -22.0, (distance - 30.0) / 15.0);
        if (distance <= 60.0) return Lerp(-22.0, -28.0, (distance - 45.0) / 15.0);
        return -28.0;
    }

    public static double DbToLinear(double db) => Math.Pow(10.0, db / 20.0);

    /// <summary>Left/right pan relative to Player 1, fully to one side (+/-1.0) at 28 units.</summary>
    public static double ComputePan(double listenerX, double sourceX) =>
        Math.Clamp((sourceX - listenerX) / FullPanDistance, -1.0, 1.0);

    /// <summary>Thermometer tick rate in Hz for steps 0..3: 1, 2, 4, or 8 ticks/second.</summary>
    public static double ThermometerTicksPerSecond(int step) => step switch
    {
        <= 0 => 1.0,
        1 => 2.0,
        2 => 4.0,
        _ => 8.0
    };

    /// <summary>Ear trumpet pitch encodes ghost floor: higher = above, lower = below, 1.0 = same floor.</summary>
    public static double ComputeEarTrumpetFloorPitch(double listenerY, double ghostY)
    {
        double dy = ghostY - (listenerY + 0.9);
        if (dy > 2.4) return 1.32;
        if (dy < -2.4) return 0.74;
        return 1.0;
    }

    public static IReadOnlyList<string> GetAllReferencedClipFiles()
    {
        var list = new List<string>();
        list.AddRange(GhostSighClips);
        list.AddRange(GhostMoveClips);
        list.Add("ghost_fright.wav");
        list.AddRange(GhostAngryClips);
        list.Add("ghost_hunt_over.wav");
        list.Add("ghost_breath.wav");
        list.Add("lamp_out_puff.wav");
        list.Add("lamp_out_glass.wav");
        list.Add("lamp_lit.wav");
        list.AddRange(DoorOpenClips);
        list.AddRange(DoorCloseClips);
        list.AddRange(CreakClips);
        list.AddRange(GhostSlamClips);
        list.Add("trap_ratchet.wav");
        list.Add("trap_snap_clap.wav");
        list.Add("trap_snap_bell.wav");
        list.Add("trap_pickup.wav");
        list.Add("flame_lost.wav");
        list.AddRange(StepWoodClips);
        list.AddRange(StepCarpetClips);
        list.AddRange(StepStairClips);
        list.Add("bookcase_scrape.wav");
        list.Add("trapdoor_bolt.wav");
        list.Add("trapdoor_bang.wav");
        list.Add("lever_wheel.wav");
        list.Add("gate_bolt.wav");
        list.Add("partner_hop.wav");
        list.AddRange(ThermoClips);
        list.Add("amb_room1_clock.wav");
        list.Add("amb_room2_wind.wav");
        list.Add("amb_room3_rain.wav");
        list.Add("music_menu.wav");
        list.Add("music_catch.wav");
        list.Add("music_ending.wav");
        list.Add("critter_cat.wav");
        list.Add("critter_mouse.wav");
        list.Add("critter_owl.wav");
        return list;
    }

    public string PickVariant(VillaSoundKind kind, string[] clips)
    {
        if (clips.Length <= 1) return clips[0];
        string key = kind + clips[0];
        if (!decks.TryGetValue(key, out var deck) || deck.Next >= clips.Length)
        {
            int last = deck.Order?[^1] ?? -1;
            var order = Enumerable.Range(0, clips.Length).ToArray();
            for (int i = order.Length - 1; i > 0; i--)
            {
                int j = NextInt(i + 1);
                (order[i], order[j]) = (order[j], order[i]);
            }
            if (order[0] == last) (order[0], order[^1]) = (order[^1], order[0]);
            deck = (order, 0);
        }
        decks[key] = (deck.Order, deck.Next + 1);
        return clips[deck.Order[deck.Next]];
    }

    /// <summary>The ghost has one throat: a new word waits for the old one, except for fright and surprise.</summary>
    private void Speak(GhostMood mood, double x, double y, int layer, in VillaSoundFrameState st, double delaySec = 0.0)
    {
        bool urgent = mood is GhostMood.Startled or GhostMood.Boo or GhostMood.Aww or GhostMood.Doll or GhostMood.Swish;
        if (!urgent && st.Time < ghostSpeaksUntil && st.Time > ghostSpeaksUntil - 4.0) return;
        double pitch = st.GhostVoicePitch * (0.95 + NextDouble() * 0.10);
        if (mood is GhostMood.None or GhostMood.Sigh || !MoodClips.TryGetValue(mood, out var set))
            SpawnVoice(VillaSoundKind.GhostCalmSigh, PickVariant(VillaSoundKind.GhostCalmSigh, GhostSighClips),
                VillaSoundBus.Ghost, x, y, layer, baseGainDb: 0.0, spatial: true, trackGhost: true, pitch: pitch, delaySec: delaySec);
        else
            SpawnVoice(VillaSoundKind.GhostVoice, PickVariant(VillaSoundKind.GhostVoice, set.Clips),
                VillaSoundBus.Ghost, x, y, layer, baseGainDb: set.GainDb, spatial: true, trackGhost: true,
                pitch: mood is GhostMood.Knock or GhostMood.Doll ? 0.94 + NextDouble() * 0.12 : pitch, delaySec: delaySec);
        ghostSpeaksUntil = st.Time + delaySec + (mood is GhostMood.Hum or GhostMood.Sweep ? 2.6 : 1.3);
    }

    /// <summary>Updates all active voices, processes every event in this tick, and updates instruments & ambience.</summary>
    public void Update(in VillaSoundFrameState st)
    {
        int startedBefore = TotalStartedCount;

        // 1. Process EVERY event that occurred in this tick (multiple events in the same tick all start!).
        for (int i = 0; i < st.TickEvents.Count; i++)
            DispatchEvent(st.TickEvents[i], st);

        // 2. Ghost moving calm: travelling cloth swish!
        if (st.GhostIsMovingCalm)
        {
            ghostSwishTimer -= st.Dt;
            if (ghostSwishTimer <= 0)
            {
                // Close by one hears bare feet as well as the sheet.
                bool close = st.ManorVoices && Dist(st.ListenerX, st.ListenerY + 0.9, st.GhostX, st.GhostY) < 14.0;
                if (close && NextDouble() < 0.6)
                    SpawnVoice(VillaSoundKind.GhostTiptoe, PickVariant(VillaSoundKind.GhostTiptoe, TiptoeClips),
                        VillaSoundBus.Ghost, st.GhostX, st.GhostY, 0, baseGainDb: 0.0, spatial: true, trackGhost: true, pitch: 0.92 + NextDouble() * 0.16);
                else
                    SpawnVoice(VillaSoundKind.GhostMoveSwish, PickVariant(VillaSoundKind.GhostMoveSwish, GhostMoveClips),
                        VillaSoundBus.Ghost, st.GhostX, st.GhostY, 0, baseGainDb: -4.0, spatial: true, trackGhost: true, pitch: st.ManorVoices ? 0.92 + NextDouble() * 0.16 : 1.0);
                ghostSwishTimer = st.ManorVoices ? 0.6 + NextDouble() * 0.3 : 0.72;
            }
        }
        else
        {
            ghostSwishTimer = 0.0;
        }

        // 3. Ghost angry (Hunting): metallic chain rattle, faster when close!
        if (st.GhostPhase == VillaGhostPhase.Hunting)
        {
            double gDist = Dist(st.ListenerX, st.ListenerY + 0.9, st.GhostX, st.GhostY);
            double rattleInterval = Math.Clamp(0.15 + (gDist / 45.0) * 0.42, 0.15, 0.58);
            ghostAngryTimer -= st.Dt;
            if (ghostAngryTimer <= 0)
            {
                SpawnVoice(VillaSoundKind.GhostAngryChain, PickVariant(VillaSoundKind.GhostAngryChain, GhostAngryClips),
                    VillaSoundBus.Ghost, st.GhostX, st.GhostY, 0, baseGainDb: -1.5, spatial: true, trackGhost: true,
                    pitch: 0.92 + NextDouble() * 0.18);
                ghostAngryTimer = rattleInterval;
            }
        }
        else
        {
            ghostAngryTimer = 0.0;
        }

        // Between the chains he grumbles; on the rope of light he groans.
        if (st.ManorVoices)
        {
            if (st.GhostPhase == VillaGhostPhase.Hunting && (ghostGrumbleTimer -= st.Dt) <= 0)
            {
                Speak(GhostMood.Grumble, st.GhostX, st.GhostY, 0, st);
                ghostGrumbleTimer = 1.6 + NextDouble() * 1.2;
            }
            if (st.GhostPhase == VillaGhostPhase.TrappedTugOfWar && (ghostStruggleTimer -= st.Dt) <= 0)
            {
                Speak(GhostMood.Struggle, st.GhostX, st.GhostY, 0, st);
                ghostStruggleTimer = 1.4 + NextDouble() * 1.4;
            }
        }

        // 4. Trap being set: ratchet clicks rising in pitch over 2 seconds!
        if (st.IsSettingTrap)
        {
            ratchetTimer -= st.Dt;
            if (ratchetTimer <= 0)
            {
                double pitch = 0.85 + Math.Clamp(st.TrapSetProgress, 0.0, 1.0) * 0.65;
                SpawnVoice(VillaSoundKind.TrapSetRatchet, "trap_ratchet.wav", VillaSoundBus.Sfx,
                    st.SettingTrapX, st.SettingTrapY, 0, baseGainDb: -5.5, spatial: true, pitch: pitch);
                ratchetTimer = 0.28;
            }
        }
        else
        {
            ratchetTimer = 0.0;
        }

        // 5. Footsteps for Child 1 & Child 2 (wood, stairs rising/falling pitch, carpet, two shoe types!)
        StepFootsteps(ref p1StepAccum, ref p1StairStepCount, st.ListenerMoving, st.ListenerOnStair, st.ListenerStairDir,
            st.ListenerGrounded, st.ListenerLayer, st.ListenerX, st.ListenerY, isChild2: false, st.Dt, st.ListenerFloor);
        StepFootsteps(ref p2StepAccum, ref p2StairStepCount, st.PartnerMoving, st.PartnerOnStair, st.PartnerStairDir,
            st.PartnerGrounded, st.PartnerLayer, st.PartnerX, st.PartnerY, isChild2: true, st.Dt, st.PartnerFloor);

        // 6. Thermometer glass ticks: 1, 2, 4, or 8 ticks/second, centred (no direction)!
        if (st.InstrumentHeld)
        {
            double rate = ThermometerTicksPerSecond(st.ThermometerStep);
            double interval = 1.0 / rate;
            thermoTimer -= st.Dt;
            if (thermoTimer <= 0)
            {
                SpawnVoice(VillaSoundKind.ThermoTick, PickVariant(VillaSoundKind.ThermoTick, ThermoClips),
                    VillaSoundBus.Instrument, st.ListenerX, st.ListenerY, st.ListenerLayer,
                    baseGainDb: -7.5, spatial: false, pitch: 0.96 + st.ThermometerStep * 0.06);
                thermoTimer = interval;
            }
        }
        else
        {
            thermoTimer = 0.0;
        }

        // 7. Ear Trumpet: after 1 s still (+ RMB held in solo), all other sounds drop -12 dB
        //    and continuous ghost breathing is heard from its side with pitch giving its floor!
        EarTrumpetActive = st.EarReady && (st.Player2Active || st.InstrumentHeld);
        if (EarTrumpetActive)
        {
            double d = Dist(st.ListenerX, st.ListenerY + 0.9, st.GhostX, st.GhostY);
            EarBreathPan = ComputePan(st.ListenerX, st.GhostX);
            EarBreathDistanceDb = DistanceToDb(d);
            EarBreathPitch = ComputeEarTrumpetFloorPitch(st.ListenerY, st.GhostY);
        }

        // 8. Room ambience selection (Room 1 clock, Room 2 wind, Room 3 rain, Back rooms almost silent + rare creak!)
        if (st.ListenerLayer != 0)
        {
            ActiveRoomAmbienceClip = "";
            RoomAmbienceBaseDb = -40.0;
            backRoomCreakTimer -= st.Dt;
            if (backRoomCreakTimer <= 0)
            {
                double creakSide = (NextDouble() < 0.5 ? -1.0 : 1.0) * (6.0 + NextDouble() * 8.0);
                SpawnVoice(VillaSoundKind.BackRoomCreak, PickVariant(VillaSoundKind.BackRoomCreak, CreakClips),
                    VillaSoundBus.Room, st.ListenerX + creakSide, 1.5, st.ListenerLayer, baseGainDb: -16.0, spatial: true);
                backRoomCreakTimer = 8.0 + NextDouble() * 7.0;
            }
        }
        else
        {
            backRoomCreakTimer = 7.5;
            ActiveRoomAmbienceClip = st.AmbienceClip ?? st.ListenerRoomIndex switch
            {
                0 => "amb_room1_clock.wav",
                1 => "amb_room2_wind.wav",
                _ => "amb_room3_rain.wav"
            };
            RoomAmbienceBaseDb = -11.0;
        }

        // 9. Update live position/pan/distance/muffling on all active voices (especially moving ghost sounds!)
        bool anyGhostAudible = EarTrumpetActive;
        for (int i = Voices.Count - 1; i >= 0; i--)
        {
            var v = Voices[i];
            if (!v.Active) { Voices.RemoveAt(i); continue; }
            if (v.DelaySec > 0) v.DelaySec = Math.Max(0.0, v.DelaySec - st.Dt);

            if (v.TrackGhost)
            {
                v.SourceX = st.GhostX;
                v.SourceY = st.GhostY;
                v.SourceLayer = 0;
            }

            if (v.Spatial)
            {
                double d = Dist(st.ListenerX, st.ListenerY + 0.9, v.SourceX, v.SourceY);
                v.Pan = ComputePan(st.ListenerX, v.SourceX);
                v.DistanceDb = DistanceToDb(d);
                v.Muffled = st.IsMuffledFn(st.ListenerLayer, st.ListenerX, st.ListenerY, v.SourceLayer, v.SourceX, v.SourceY);
            }
            else
            {
                v.Pan = 0.0;
                v.DistanceDb = 0.0;
                v.Muffled = false;
            }

            if (v.Bus == VillaSoundBus.Ghost && v.DelaySec <= 0 && (v.BaseGainDb + v.DistanceDb) > -34.0)
                anyGhostAudible = true;
        }

        GhostAudibleNow = anyGhostAudible;
        double targetRoomDuck = GhostAudibleNow ? RoomDuckOnGhostDb : 0.0;
        double targetOtherDuck = EarTrumpetActive ? EarTrumpetDuckOtherDb : 0.0;
        double duckLerp = Math.Clamp(st.Dt * 10.0, 0.0, 1.0);
        RoomDuckDb += (targetRoomDuck - RoomDuckDb) * duckLerp;
        OtherDuckDb += (targetOtherDuck - OtherDuckDb) * duckLerp;

        LastTickStartedCount = TotalStartedCount - startedBefore;
    }

    /// <summary>Trigger a standalone spatial test cue (used by the F4 headphone listening test).</summary>
    public VillaActiveVoice TriggerTestGhostCue(double listenerX, double listenerY, double sourceX, double sourceY, bool muffled = false)
    {
        var v = SpawnVoice(VillaSoundKind.GhostCalmSigh, PickVariant(VillaSoundKind.GhostCalmSigh, GhostSighClips),
            VillaSoundBus.Ghost, sourceX, sourceY, 0, baseGainDb: 0.0, spatial: true, trackGhost: false);
        double d = Dist(listenerX, listenerY + 0.9, sourceX, sourceY);
        v.Pan = ComputePan(listenerX, sourceX);
        v.DistanceDb = DistanceToDb(d);
        v.Muffled = muffled;
        return v;
    }

    private void StepFootsteps(
        ref double accum,
        ref int stairCount,
        bool moving,
        bool onStair,
        double stairDir,
        bool grounded,
        int layer,
        double x,
        double y,
        bool isChild2,
        double dt,
        VillaFloor floor)
    {
        if (!moving || (!grounded && !onStair))
        {
            accum = Math.Min(accum, 0.14);
            if (!onStair) stairCount = 0;
            return;
        }

        accum += dt;
        double stepPeriod = onStair ? 0.25 : 0.30;
        if (accum < stepPeriod) return;
        accum -= stepPeriod;

        // Surface by area:
        // - Diagonal stairs: stair steps rising in pitch going up, falling going down!
        // - Room 2 ground/upper center (45..90) & Back rooms: carpet!
        // - Room 1 & Room 3: wood planks!
        // - Two shoe types: Child 1 uses crisp leather/wood shoes, Child 2 uses softer heavier boots (slightly lower pitch + distinct bank)!
        double shoePitch = isChild2 ? 0.87 : 1.04;
        double gainDb = isChild2 ? -12.5 : -10.5;

        if (onStair)
        {
            stairCount = Math.Clamp(stairCount + (stairDir >= 0 ? 1 : -1), -4, 6);
            double pitch = shoePitch * Math.Clamp(1.0 + stairCount * 0.055, 0.78, 1.34);
            SpawnVoice(VillaSoundKind.FootstepStair, PickVariant(VillaSoundKind.FootstepStair, StepStairClips),
                VillaSoundBus.Sfx, x, y, layer, baseGainDb: gainDb, spatial: true, pitch: pitch);
        }
        else if (floor == VillaFloor.Stone)
        {
            SpawnVoice(VillaSoundKind.FootstepStair, PickVariant(VillaSoundKind.FootstepStair, StepStairClips),
                VillaSoundBus.Sfx, x, y, layer, baseGainDb: gainDb, spatial: true, pitch: shoePitch * (1.02 + NextDouble() * 0.08));
        }
        else if (layer != 0 || floor == VillaFloor.Carpet || (floor == VillaFloor.ByPosition && x >= 45.0 && x <= 90.0))
        {
            var bank = isChild2 ? StepStairClips : StepCarpetClips;
            SpawnVoice(VillaSoundKind.FootstepCarpet, PickVariant(VillaSoundKind.FootstepCarpet, bank),
                VillaSoundBus.Sfx, x, y, layer, baseGainDb: gainDb - 1.5, spatial: true, pitch: shoePitch * (0.96 + NextDouble() * 0.08));
        }
        else
        {
            var bank = isChild2 ? StepStairClips : StepWoodClips;
            SpawnVoice(VillaSoundKind.FootstepWood, PickVariant(VillaSoundKind.FootstepWood, bank),
                VillaSoundBus.Sfx, x, y, layer, baseGainDb: gainDb, spatial: true, pitch: shoePitch * (0.96 + NextDouble() * 0.08));
        }
    }

    private void DispatchEvent(VillaAudioEvent ev, in VillaSoundFrameState st)
    {
        switch (ev.EventBit)
        {
            case EventGhostVoice:
                Speak((GhostMood)ev.Aux, ev.X, ev.Y, ev.Layer, st);
                break;

            case EventGhostTouch:
                // Aux past the kinds: a child poked it. Higher, softer and not on the ghost's bus, so it is no clue.
                bool poked = ev.Aux >= TouchClips.Length;
                SpawnVoice(VillaSoundKind.GhostTouch, PickVariant(VillaSoundKind.GhostTouch, TouchClips[Math.Clamp(ev.Aux - (poked ? TouchClips.Length : 0), 0, TouchClips.Length - 1)]),
                    poked ? VillaSoundBus.Sfx : VillaSoundBus.Ghost, ev.X, ev.Y, ev.Layer, baseGainDb: poked ? -4.0 : 1.0, spatial: true,
                    pitch: (poked ? 1.4 : 0.94) + NextDouble() * 0.12);
                break;

            case VillaV2Simulation.EventGhostSound when ev.Aux > 0:
                Speak((GhostMood)ev.Aux, ev.X, ev.Y, ev.Layer, st);
                break;

            case VillaV2Simulation.EventGhostSound:
                SpawnVoice(VillaSoundKind.GhostCalmSigh, PickVariant(VillaSoundKind.GhostCalmSigh, GhostSighClips),
                    VillaSoundBus.Ghost, ev.X, ev.Y, ev.Layer, baseGainDb: 0.0, spatial: true, trackGhost: true, pitch: st.GhostVoicePitch * (0.97 + NextDouble() * 0.06));
                break;

            case VillaV2Simulation.EventGhostFright:
                SpawnVoice(VillaSoundKind.GhostFrightShriek, st.ManorVoices ? PickVariant(VillaSoundKind.GhostFrightShriek, FrightClips) : "ghost_fright.wav",
                    VillaSoundBus.Ghost, ev.X, ev.Y, ev.Layer, baseGainDb: 1.0, spatial: true, trackGhost: true, pitch: st.GhostVoicePitch);
                break;

            case VillaV2Simulation.EventHuntOver:
                SpawnVoice(VillaSoundKind.GhostHuntOverSigh, "ghost_hunt_over.wav",
                    VillaSoundBus.Ghost, ev.X, ev.Y, ev.Layer, baseGainDb: -1.0, spatial: true, trackGhost: true, pitch: st.GhostVoicePitch);
                break;

            case VillaV2Simulation.EventLampBlowout:
                SpawnVoice(VillaSoundKind.LampOutPuff, "lamp_out_puff.wav",
                    VillaSoundBus.Sfx, ev.X, ev.Y, ev.Layer, baseGainDb: -1.0, spatial: true);
                SpawnVoice(VillaSoundKind.LampOutGlass, "lamp_out_glass.wav",
                    VillaSoundBus.Sfx, ev.X, ev.Y, ev.Layer, baseGainDb: -2.5, spatial: true, delaySec: 0.16);
                break;

            case VillaV2Simulation.EventLampLit:
                SpawnVoice(VillaSoundKind.LampLit, "lamp_lit.wav",
                    VillaSoundBus.Sfx, ev.X, ev.Y, ev.Layer, baseGainDb: -3.0, spatial: true);
                break;

            case VillaV2Simulation.EventDoorToggle:
            case VillaV2Simulation.EventBackDoor:
            {
                bool opening = ev.Aux != 0;
                var kind = opening ? VillaSoundKind.DoorChildOpen : VillaSoundKind.DoorChildClose;
                SpawnVoice(kind, PickVariant(kind, opening ? DoorOpenClips : DoorCloseClips),
                    VillaSoundBus.Sfx, ev.X, ev.Y, ev.Layer, baseGainDb: -7.5, spatial: true);
                SpawnVoice(VillaSoundKind.DoorChildCreak, PickVariant(VillaSoundKind.DoorChildCreak, CreakClips),
                    VillaSoundBus.Sfx, ev.X, ev.Y, ev.Layer, baseGainDb: -10.0, spatial: true, delaySec: 0.07);
                break;
            }

            case VillaV2Simulation.EventDoorSlam:
                // Loudest wooden sound!
                SpawnVoice(VillaSoundKind.DoorGhostSlam, PickVariant(VillaSoundKind.DoorGhostSlam, GhostSlamClips),
                    VillaSoundBus.Ghost, ev.X, ev.Y, ev.Layer, baseGainDb: 3.0, spatial: true);
                break;

            case VillaV2Simulation.EventTrapSet:
                SpawnVoice(VillaSoundKind.TrapSetRatchet, "trap_ratchet.wav",
                    VillaSoundBus.Sfx, ev.X, ev.Y, ev.Layer, baseGainDb: -3.5, spatial: true, pitch: 1.52);
                break;

            case VillaV2Simulation.EventTrapSnap:
                // Heavy metal clap, then the ONLY bell!
                SpawnVoice(VillaSoundKind.TrapSnapClap, "trap_snap_clap.wav",
                    VillaSoundBus.Sfx, ev.X, ev.Y, ev.Layer, baseGainDb: 1.5, spatial: true);
                SpawnVoice(VillaSoundKind.TrapSnapBell, "trap_snap_bell.wav",
                    VillaSoundBus.Sfx, ev.X, ev.Y, ev.Layer, baseGainDb: 0.5, spatial: true, delaySec: 0.10);
                break;

            case VillaV2Simulation.EventTrapPickup:
                SpawnVoice(VillaSoundKind.TrapPickup, "trap_pickup.wav",
                    VillaSoundBus.Sfx, ev.X, ev.Y, ev.Layer, baseGainDb: -5.0, spatial: true);
                break;

            case VillaV2Simulation.EventTugLean:
            {
                // Rope creak 0.6 s before lunge, positioned on the side of the lunge!
                int dir = ev.Aux != 0 ? Math.Sign(ev.Aux) : (st.TugLungeDir != 0 ? Math.Sign(st.TugLungeDir) : 1);
                double sideX = st.ListenerX + dir * 20.0;
                SpawnVoice(VillaSoundKind.TugRopeCreak, PickVariant(VillaSoundKind.TugRopeCreak, CreakClips),
                    VillaSoundBus.Sfx, sideX, st.ListenerY + 1.0, st.ListenerLayer, baseGainDb: -1.5, spatial: true);
                break;
            }

            case VillaV2Simulation.EventFlameLost:
                // Low thud and hiss — always centred!
                SpawnVoice(VillaSoundKind.FlameLost, "flame_lost.wav",
                    VillaSoundBus.Sfx, st.ListenerX, st.ListenerY, st.ListenerLayer, baseGainDb: 0.0, spatial: false);
                break;

            case VillaV2Simulation.EventSecretSlide:
                if (ev.Aux == 0) // start of 1.5 s slide
                    SpawnVoice(VillaSoundKind.BookcaseScrape, "bookcase_scrape.wav",
                        VillaSoundBus.Sfx, ev.X, ev.Y, ev.Layer, baseGainDb: -1.5, spatial: true);
                break;

            case VillaV2Simulation.EventSecretTraverse:
                SpawnVoice(VillaSoundKind.DoorChildCreak, PickVariant(VillaSoundKind.DoorChildCreak, CreakClips),
                    VillaSoundBus.Sfx, ev.X, ev.Y, ev.Layer, baseGainDb: -9.0, spatial: true);
                break;

            case VillaV2Simulation.EventTrapdoorOpen:
                // Two parts: bolt, then wooden bang!
                SpawnVoice(VillaSoundKind.TrapdoorBolt, "trapdoor_bolt.wav",
                    VillaSoundBus.Sfx, ev.X, ev.Y, ev.Layer, baseGainDb: -3.5, spatial: true);
                SpawnVoice(VillaSoundKind.TrapdoorBang, "trapdoor_bang.wav",
                    VillaSoundBus.Sfx, ev.X, ev.Y, ev.Layer, baseGainDb: 0.0, spatial: true, delaySec: 0.14);
                break;

            case VillaV2Simulation.EventLeverPull:
                SpawnVoice(VillaSoundKind.LeverWheel, "lever_wheel.wav",
                    VillaSoundBus.Sfx, ev.X, ev.Y, ev.Layer, baseGainDb: -2.0, spatial: true);
                break;

            case VillaV2Simulation.EventGateBolt:
                SpawnVoice(VillaSoundKind.GateBolt, "gate_bolt.wav",
                    VillaSoundBus.Sfx, ev.X, ev.Y, ev.Layer, baseGainDb: -1.0, spatial: true);
                break;

            case VillaV2Simulation.EventPartnerPuff:
                SpawnVoice(VillaSoundKind.PartnerHop, "partner_hop.wav",
                    VillaSoundBus.Sfx, ev.X, ev.Y, ev.Layer, baseGainDb: -4.0, spatial: true);
                break;

            case VillaV2Simulation.EventGhostCaught:
                SpawnVoice(VillaSoundKind.TrapSnapBell, "trap_snap_bell.wav",
                    VillaSoundBus.Sfx, ev.X, ev.Y, ev.Layer, baseGainDb: 0.5, spatial: true, pitch: 1.18);
                SpawnVoice(VillaSoundKind.CatchFanfare, "catch_fanfare.wav",
                    VillaSoundBus.Sfx, st.ListenerX, st.ListenerY, st.ListenerLayer, baseGainDb: -3.0, spatial: false, delaySec: 0.25);
                if (st.ManorVoices) Speak(GhostMood.Aww, ev.X, ev.Y, ev.Layer, st, delaySec: 0.5);
                break;

            case EventStar:
                SpawnVoice(VillaSoundKind.StarChime, "star_chime.wav",
                    VillaSoundBus.Sfx, ev.X, ev.Y, ev.Layer, baseGainDb: -3.0, spatial: true);
                break;

            case EventFirework:
                SpawnVoice(VillaSoundKind.Firework, PickVariant(VillaSoundKind.Firework, FireworkClips),
                    VillaSoundBus.Room, ev.X, ev.Y, ev.Layer, baseGainDb: -5.0, spatial: true, pitch: 0.94 + NextDouble() * 0.12);
                break;

            case EventCritterCat:
                SpawnVoice(VillaSoundKind.CritterCat, "critter_cat.wav",
                    VillaSoundBus.Room, ev.X, ev.Y, ev.Layer, baseGainDb: -6.0, spatial: true);
                break;

            case EventCritterMouse:
                SpawnVoice(VillaSoundKind.CritterMouse, "critter_mouse.wav",
                    VillaSoundBus.Room, ev.X, ev.Y, ev.Layer, baseGainDb: -8.0, spatial: true);
                break;

            case EventCritterOwl:
                SpawnVoice(VillaSoundKind.CritterOwl, "critter_owl.wav",
                    VillaSoundBus.Room, ev.X, ev.Y, ev.Layer, baseGainDb: -5.5, spatial: true);
                break;
        }
    }

    /// <summary>The game stands still: nobody listens with the ear trumpet, so its breathing stops too.</summary>
    public void Hold()
    {
        EarTrumpetActive = false;
        RoomDuckDb = OtherDuckDb = 0.0;
    }

    /// <summary>A page of the album, map or letter turns. Also works while the game is paused.</summary>
    public void PlayPageTurn() =>
        SpawnVoice(VillaSoundKind.PageTurn, "page_turn.wav", VillaSoundBus.Sfx, 0, 0, 0, baseGainDb: -8.0, spatial: false, pitch: 0.94 + NextDouble() * 0.12);

    private VillaActiveVoice SpawnVoice(
        VillaSoundKind kind,
        string clipName,
        VillaSoundBus bus,
        double x,
        double y,
        int layer,
        double baseGainDb,
        bool spatial,
        bool trackGhost = false,
        double pitch = 1.0,
        double delaySec = 0.0)
    {
        // Pool holds 32 voices (well above the 16-voice guarantee); never cuts off active voices under 32!
        if (Voices.Count >= MaxVoices)
        {
            int finished = Voices.FindIndex(v => !v.Active);
            if (finished >= 0) Voices.RemoveAt(finished);
            else Voices.RemoveAt(0);
        }

        var v = new VillaActiveVoice
        {
            VoiceId = nextVoiceId++,
            Kind = kind,
            ClipName = clipName,
            Bus = bus,
            Spatial = spatial,
            TrackGhost = trackGhost,
            SourceX = x,
            SourceY = y,
            SourceLayer = layer,
            BaseGainDb = baseGainDb,
            Pitch = pitch,
            DelaySec = delaySec,
            Active = true
        };
        Voices.Add(v);
        TotalStartedCount++;
        return v;
    }

    private int NextInt(int maxExclusive)
    {
        rng ^= rng << 13; rng ^= rng >> 7; rng ^= rng << 17;
        return (int)(rng % (ulong)Math.Max(1, maxExclusive));
    }

    private double NextDouble()
    {
        rng ^= rng << 13; rng ^= rng >> 7; rng ^= rng << 17;
        return (rng >> 11) * (1.0 / (1UL << 53));
    }

    private static double Lerp(double a, double b, double t) => a + (b - a) * t;
    private static double Dist(double ax, double ay, double bx, double by)
    {
        double dx = ax - bx, dy = ay - by;
        return Math.Sqrt(dx * dx + dy * dy);
    }
}
