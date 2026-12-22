using Godot;
using LanternLane.Hunt.Core;

namespace LanternLane.Hunt.Godot;

/// <summary>
/// Headphone Listening Test (F4) for Villa Hunt v2:
/// - Part A: 10 tries, black screen, player stands still. After each ghost sound: Left or Right? Then Near (1 spot) or Far (3 spots)?
/// - Part B: 5 rounds, black screen, all doors open, no hunting. Ghost stays at one random spot.
///           Player walks and uses Thermometer / Partner Ear Trumpet strictly by ear, then presses F where they think it is.
/// - Summary screen displays Part A & Part B hits, distances, and times, and saves listening_test_results.txt.
/// </summary>
public sealed class VillaListeningTest
{
    public enum Stage { Inactive, PartAIntro, PartASide, PartADist, PartANextDelay, PartBIntro, PartBPlay, PartBFeedback, Summary }

    public sealed record PartATry(int Side, double DistUnits, bool TrueRight, bool TrueNear, bool? AnswerRight = null, bool? AnswerNear = null);
    public sealed record PartBRound(int RoundNum, int Seed, int TrueSpotId, double TrueX, double TrueY, double GuessX, double GuessY, double Distance, bool SameFloor, bool Hit, double TimeSec);

    public Stage CurrentStage { get; private set; } = Stage.Inactive;
    public bool IsActive => CurrentStage != Stage.Inactive;
    public string SavedReportPath { get; private set; } = "";

    private readonly List<PartATry> partATries = new();
    private readonly List<PartBRound> partBRounds = new();
    private int partAIndex;
    private int partBIndex;
    private double delayTimer;
    private double partBRoundTime;
    private bool currentAnswerRight;
    private string lastFeedback = "";

    private const double ListenerBaseX = 67.5;
    private const double ListenerBaseY = 0.0;

    public void Start(VillaV2Simulation sim, VillaAudio audio)
    {
        partATries.Clear();
        partBRounds.Clear();
        partAIndex = 0;
        partBIndex = 0;
        SavedReportPath = "";
        lastFeedback = "";

        // 10 balanced deterministic tries: 5 Left / 5 Right, 5 Near (15 u = 1 spot) / 5 Far (45 u = 3 spots)
        (int Side, double Dist)[] spec =
        [
            (-1, 15.0), (1, 45.0), (1, 15.0), (-1, 45.0), (1, 15.0),
            (-1, 15.0), (1, 45.0), (-1, 45.0), (-1, 15.0), (1, 45.0)
        ];
        foreach (var (side, dist) in spec)
            partATries.Add(new PartATry(side, dist, TrueRight: side > 0, TrueNear: dist < 25.0));

        audio.ResetAudio(9001);
        sim.SetupListeningTestPartB(9001);
        CurrentStage = Stage.PartAIntro;
    }

    public void Cancel()
    {
        CurrentStage = Stage.Inactive;
    }

    public void HandleKey(InputEventKey ke, VillaV2Simulation sim, VillaAudio audio)
    {
        if (!IsActive || !ke.Pressed || ke.Echo) return;
        Key k = ke.Keycode;

        if (k == Key.Escape || k == Key.F4)
        {
            Cancel();
            return;
        }

        if (CurrentStage == Stage.PartAIntro && (k == Key.Space || k == Key.Enter))
        {
            StartPartATry(audio);
            return;
        }

        if (CurrentStage == Stage.PartASide)
        {
            if (k == Key.Space) { ReplayCurrentPartA(audio); return; }
            if (k == Key.A || k == Key.Left)
            {
                currentAnswerRight = false;
                CurrentStage = Stage.PartADist;
            }
            else if (k == Key.D || k == Key.Right)
            {
                currentAnswerRight = true;
                CurrentStage = Stage.PartADist;
            }
            return;
        }

        if (CurrentStage == Stage.PartADist)
        {
            if (k == Key.Space) { ReplayCurrentPartA(audio); return; }
            bool? ansNear = k is Key.Key1 or Key.N ? true : (k is Key.Key2 or Key.F ? false : null);
            if (ansNear.HasValue)
            {
                var cur = partATries[partAIndex];
                partATries[partAIndex] = cur with { AnswerRight = currentAnswerRight, AnswerNear = ansNear.Value };
                partAIndex++;
                delayTimer = 0.45;
                CurrentStage = Stage.PartANextDelay;
            }
            return;
        }

        if (CurrentStage == Stage.PartBIntro && (k == Key.Space || k == Key.Enter))
        {
            StartPartBRound(sim, audio);
            return;
        }

        if (CurrentStage == Stage.PartBPlay && k == Key.F)
        {
            var effP1 = sim.GetEffectiveMainPos(sim.Player1);
            double dx = effP1.X - sim.GhostX;
            double dy = (effP1.Y + 0.9) - sim.GhostY;
            double dist = Math.Sqrt(dx * dx + dy * dy);
            bool sameFloor = Math.Abs(effP1.Y - sim.Spots[sim.CurrentSpotId].Y) < 1.8 && sim.Player1.Layer == 0;
            bool hit = sameFloor && dist <= 7.5;
            var r = new PartBRound(partBIndex + 1, sim.Seed, sim.CurrentSpotId, sim.GhostX, sim.GhostY,
                effP1.X, effP1.Y, dist, sameFloor, hit, partBRoundTime);
            partBRounds.Add(r);
            lastFeedback = hit
                ? $"Round {r.RoundNum}: HIT! Distance {r.Distance:F1} u in {r.TimeSec:F1} s."
                : $"Round {r.RoundNum}: Distance {r.Distance:F1} u ({(sameFloor ? "same floor" : "other floor")}) in {r.TimeSec:F1} s.";
            partBIndex++;
            delayTimer = 1.6;
            CurrentStage = Stage.PartBFeedback;
        }
    }

    public void StepFixed(double dt, VillaV2Simulation sim, VillaAudio audio, VillaV2FrameInput input)
    {
        if (!IsActive) return;

        if (CurrentStage is Stage.PartAIntro or Stage.PartASide or Stage.PartADist or Stage.PartANextDelay)
        {
            // Keep listener silent & stationary in black room while playing Part A ghost cues!
            var silentState = new VillaSoundFrameState(
                Time: sim.Time, Dt: dt, ListenerLayer: 0, ListenerX: ListenerBaseX, ListenerY: ListenerBaseY,
                ListenerRoomIndex: 1, ListenerMoving: false, ListenerOnStair: false, ListenerStairDir: 0, ListenerGrounded: true,
                PartnerLayer: 0, PartnerX: ListenerBaseX, PartnerY: ListenerBaseY, PartnerMoving: false, PartnerOnStair: false, PartnerStairDir: 0, PartnerGrounded: true,
                Player2Active: false, InstrumentHeld: false, ThermometerStep: 0, EarReady: false,
                IsSettingTrap: false, TrapSetProgress: 0, SettingTrapX: 0, SettingTrapY: 0,
                GhostPhase: VillaGhostPhase.Calm, GhostIsMovingCalm: false, GhostX: ListenerBaseX, GhostY: ListenerBaseY, TugLungeDir: 0,
                IsMuffledFn: (_, _, _, _, _, _) => false,
                TickEvents: Array.Empty<VillaAudioEvent>());
            audio.StepSimulationAudio(silentState);
            audio.Engine.RoomVolume = 0.0; // silence room ambience during pure Part A localization tries

            if (CurrentStage == Stage.PartANextDelay)
            {
                delayTimer -= dt;
                if (delayTimer <= 0)
                {
                    if (partAIndex < partATries.Count) StartPartATry(audio);
                    else CurrentStage = Stage.PartBIntro;
                }
            }
            return;
        }

        if (CurrentStage == Stage.PartBPlay)
        {
            partBRoundTime += dt;
            sim.StepFixed(input, computeRenderVisibility: false);
            audio.StepSimulationAudio(sim.BuildSoundFrameState());
            return;
        }

        if (CurrentStage == Stage.PartBFeedback)
        {
            delayTimer -= dt;
            if (delayTimer <= 0)
            {
                if (partBIndex < 5) StartPartBRound(sim, audio);
                else FinishAndSaveReport();
            }
        }
    }

    private void StartPartATry(VillaAudio audio)
    {
        CurrentStage = Stage.PartASide;
        ReplayCurrentPartA(audio);
    }

    private void ReplayCurrentPartA(VillaAudio audio)
    {
        var t = partATries[partAIndex];
        audio.TriggerListeningCue(ListenerBaseX, ListenerBaseY, ListenerBaseX + t.Side * t.DistUnits, 1.15, muffled: false);
    }

    private void StartPartBRound(VillaV2Simulation sim, VillaAudio audio)
    {
        int seed = 9100 + partBIndex * 17;
        sim.SetupListeningTestPartB(seed);
        audio.ResetAudio(seed);
        audio.Engine.RoomVolume = 1.0;
        partBRoundTime = 0.0;
        CurrentStage = Stage.PartBPlay;
    }

    private void FinishAndSaveReport()
    {
        CurrentStage = Stage.Summary;
        int sideHits = partATries.Count(t => t.AnswerRight == t.TrueRight);
        int distHits = partATries.Count(t => t.AnswerNear == t.TrueNear);
        int partBHits = partBRounds.Count(r => r.Hit);

        var lines = new List<string>
        {
            $"Lantern Lane — Villa Hunt Listening Test Results ({DateTime.Now:yyyy-MM-dd HH:mm:ss})",
            "==========================================================================",
            $"Part A (10 tries, black screen, standing still):",
            $"  Left / Right hits : {sideHits} / {partATries.Count}",
            $"  Near / Far hits   : {distHits} / {partATries.Count}",
            ""
        };
        for (int i = 0; i < partATries.Count; i++)
        {
            var t = partATries[i];
            lines.Add($"  Try {i + 1,2}: true={(t.TrueRight ? "Right" : "Left "),-5} {(t.TrueNear ? "Near(15u)" : "Far(45u) "),-9} | ans={(t.AnswerRight == true ? "Right" : "Left "),-5} {(t.AnswerNear == true ? "Near" : "Far "),-4}");
        }
        lines.Add("");
        lines.Add($"Part B (5 rounds, black screen, all doors open, no hunting, by ear only):");
        lines.Add($"  Total hits (same floor & <= 7.5 u): {partBHits} / {partBRounds.Count}");
        foreach (var r in partBRounds)
            lines.Add($"  Round {r.RoundNum}: {(r.Hit ? "HIT " : "MISS")} | dist={r.Distance:F1} u | floor={(r.SameFloor ? "same " : "other")} | time={r.TimeSec:F1} s | spot={r.TrueSpotId}");

        string exeDir = System.IO.Path.GetDirectoryName(OS.GetExecutablePath()) ?? "";
        string target = System.IO.Path.Combine(exeDir, "listening_test_results.txt");
        try
        {
            System.IO.File.WriteAllLines(target, lines);
            SavedReportPath = target;
        }
        catch
        {
            string fallback = System.IO.Path.Combine(OS.GetUserDataDir(), "listening_test_results.txt");
            System.IO.File.WriteAllLines(fallback, lines);
            SavedReportPath = fallback;
        }
    }

    public void Draw(CanvasItem canvas, float baseW, float baseH)
    {
        // Strictly black screen for headphones-only listening test!
        canvas.DrawRect(new Rect2(0, 0, baseW, baseH), new Color(0.01f, 0.01f, 0.015f), true);
        var font = ThemeDB.FallbackFont;
        var muted = new Color(0.68f, 0.72f, 0.78f);
        var accent = new Color(0.96f, 0.88f, 0.52f);

        if (CurrentStage == Stage.PartAIntro)
        {
            canvas.DrawString(font, new Vector2(180, 340), "HEADPHONE LISTENING TEST (F4) — PART A (10 TRIES)", HorizontalAlignment.Left, -1, 34, accent);
            canvas.DrawString(font, new Vector2(180, 410), "Black screen. Stand still and listen to each ghost sigh:", HorizontalAlignment.Left, -1, 24, muted);
            canvas.DrawString(font, new Vector2(180, 455), "1) Left or Right?   (A / Left  or  D / Right)", HorizontalAlignment.Left, -1, 24, muted);
            canvas.DrawString(font, new Vector2(180, 495), "2) Near (1 spot = 15 u) or Far (3 spots = 45 u)?   (1 / N = Near,  2 / F = Far)", HorizontalAlignment.Left, -1, 24, muted);
            canvas.DrawString(font, new Vector2(180, 565), "Press SPACE or ENTER to begin  (Esc / F4 exits)", HorizontalAlignment.Left, -1, 26, new Color(0.70f, 0.92f, 1.0f));
        }
        else if (CurrentStage is Stage.PartASide or Stage.PartADist or Stage.PartANextDelay)
        {
            canvas.DrawString(font, new Vector2(180, 260), $"PART A — Try {Math.Min(partAIndex + 1, partATries.Count)} / {partATries.Count}", HorizontalAlignment.Left, -1, 28, muted);
            if (CurrentStage == Stage.PartASide)
            {
                canvas.DrawString(font, new Vector2(180, 440), "Was the ghost LEFT or RIGHT?", HorizontalAlignment.Left, -1, 36, accent);
                canvas.DrawString(font, new Vector2(180, 505), "[A / Left Arrow] = Left      [D / Right Arrow] = Right      [Space] = Replay sound", HorizontalAlignment.Left, -1, 22, muted);
            }
            else if (CurrentStage == Stage.PartADist)
            {
                canvas.DrawString(font, new Vector2(180, 440), "Was it NEAR (1 spot) or FAR (3 spots)?", HorizontalAlignment.Left, -1, 36, accent);
                canvas.DrawString(font, new Vector2(180, 505), "[1 / N] = Near (1 spot)      [2 / F] = Far (3 spots)      [Space] = Replay sound", HorizontalAlignment.Left, -1, 22, muted);
            }
            else
            {
                canvas.DrawString(font, new Vector2(180, 440), "Recorded...", HorizontalAlignment.Left, -1, 28, muted);
            }
        }
        else if (CurrentStage == Stage.PartBIntro)
        {
            int sideHits = partATries.Count(t => t.AnswerRight == t.TrueRight);
            int distHits = partATries.Count(t => t.AnswerNear == t.TrueNear);
            canvas.DrawString(font, new Vector2(180, 310), $"PART A COMPLETE  (Left/Right: {sideHits}/10,  Near/Far: {distHits}/10)", HorizontalAlignment.Left, -1, 28, new Color(0.60f, 0.94f, 0.68f));
            canvas.DrawString(font, new Vector2(180, 390), "PART B (5 ROUNDS) — FIND THE GHOST BY EAR ONLY", HorizontalAlignment.Left, -1, 34, accent);
            canvas.DrawString(font, new Vector2(180, 455), "Black screen, all doors open, no hunting. The ghost stays at one random spot.", HorizontalAlignment.Left, -1, 24, muted);
            canvas.DrawString(font, new Vector2(180, 495), "Walk (A/D, W/S stairs) & hold RMB for Thermometer ticks + Partner Ear Trumpet.", HorizontalAlignment.Left, -1, 24, muted);
            canvas.DrawString(font, new Vector2(180, 535), "Press F when you think you are standing at the ghost!", HorizontalAlignment.Left, -1, 24, accent);
            canvas.DrawString(font, new Vector2(180, 605), "Press SPACE or ENTER to start Round 1", HorizontalAlignment.Left, -1, 26, new Color(0.70f, 0.92f, 1.0f));
        }
        else if (CurrentStage == Stage.PartBPlay)
        {
            canvas.DrawString(font, new Vector2(36, 46),
                $"LISTENING TEST · Part B Round {partBIndex + 1}/5 · {partBRoundTime:F1}s · Walk (A/D, W/S) + Hold RMB (instruments) · Press F at ghost · Esc exits",
                HorizontalAlignment.Left, -1, 20, new Color(0.45f, 0.48f, 0.54f));
        }
        else if (CurrentStage == Stage.PartBFeedback)
        {
            canvas.DrawString(font, new Vector2(180, 460), lastFeedback, HorizontalAlignment.Left, -1, 32, accent);
        }
        else if (CurrentStage == Stage.Summary)
        {
            int sideHits = partATries.Count(t => t.AnswerRight == t.TrueRight);
            int distHits = partATries.Count(t => t.AnswerNear == t.TrueNear);
            int partBHits = partBRounds.Count(r => r.Hit);

            canvas.DrawString(font, new Vector2(160, 140), "LISTENING TEST SUMMARY", HorizontalAlignment.Left, -1, 38, accent);
            canvas.DrawString(font, new Vector2(160, 210), $"Part A (10 tries):   Left/Right {sideHits}/10   |   Near/Far {distHits}/10", HorizontalAlignment.Left, -1, 26, new Color(0.72f, 0.92f, 1.0f));
            canvas.DrawString(font, new Vector2(160, 275), $"Part B (5 rounds):   Hits {partBHits}/5", HorizontalAlignment.Left, -1, 26, new Color(0.62f, 0.94f, 0.68f));

            float y = 330f;
            foreach (var r in partBRounds)
            {
                var col = r.Hit ? new Color(0.62f, 0.94f, 0.68f) : muted;
                canvas.DrawString(font, new Vector2(180, y),
                    $"Round {r.RoundNum}: {(r.Hit ? "HIT " : "MISS")}  |  Distance: {r.Distance:F1} u  |  Floor: {(r.SameFloor ? "same " : "other")}  |  Time: {r.TimeSec:F1} s",
                    HorizontalAlignment.Left, -1, 24, col);
                y += 42f;
            }

            canvas.DrawString(font, new Vector2(160, y + 36), $"Saved to: {SavedReportPath}", HorizontalAlignment.Left, -1, 20, muted);
            canvas.DrawString(font, new Vector2(160, y + 86), "Press ESC or F4 to return to Villa Hunt", HorizontalAlignment.Left, -1, 24, accent);
        }
    }
}
