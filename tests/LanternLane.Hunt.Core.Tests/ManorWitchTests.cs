using System.Text.RegularExpressions;
using LanternLane.Hunt.Core;
using Xunit;

namespace LanternLane.Hunt.Core.Tests;

/// <summary>The sixth night: the witch sits like a doll in the light and is gone when it leaves her.</summary>
public sealed class ManorWitchTests
{
    private const int Night = 6;

    /// <summary>A round in which she sits in a dark room of three hiding places, the children far away.</summary>
    private static ManorSimulation Dark(int seed)
    {
        var sim = new ManorSimulation(seed, Night);
        foreach (var l in sim.Lamps) l.Lit = false;
        Put(sim, 8, 3.0);
        return sim;
    }

    private static void Put(ManorSimulation sim, int room, double x1, double? x2 = null)
    {
        sim.Player1.RoomId = sim.Player2.RoomId = room;
        sim.Player1.X = x1; sim.Player2.X = x2 ?? x1;
        sim.Player1.Vx = sim.Player2.Vx = 0;
    }

    private static void PutBesideHer(ManorSimulation sim)
    {
        var s = sim.Spots[sim.CurrentSpotId];
        Put(sim, s.RoomId, s.PerchX + (s.PerchX > 14 ? -4.0 : 4.0));
    }

    private static void Step(ManorSimulation sim, double sec, VillaV2PlayerInput p1 = default)
    {
        for (int t = 0; t < sec * 60; t++) sim.StepFixed(new VillaV2FrameInput(p1, default), computeRenderVisibility: false);
    }

    [Fact]
    public void InTheLight_SheSitsStill_IsSeen_AndMakesNoSound()
    {
        for (int seed = 0; seed < 25; seed++)
        {
            var sim = Dark(seed);
            Step(sim, 0.1);
            Assert.False(sim.GetSensorView().GhostVisibleNow); // nobody lights her: nothing gives her away
            Assert.Equal(-1, sim.GetSensorView().VisibleGhostRoomId);
            int spot = sim.CurrentSpotId;
            PutBesideHer(sim);
            Step(sim, 0.1);
            double x = sim.GhostX, y = sim.GhostY;
            int cries = 0;
            for (int t = 0; t < 60 * 90; t++) // three times as long as she would stay in the dark
            {
                sim.StepFixed(default, computeRenderVisibility: false);
                cries += sim.TickAudioEvents.Count(e => e.EventBit is VillaSoundEngine.EventGhostVoice or VillaV2Simulation.EventGhostSound or VillaV2Simulation.EventDoorSlam);
                Assert.True(sim.DollInLight);
                Assert.Equal((x, y), (sim.GhostX, sim.GhostY));
            }
            Assert.Equal(0, cries);
            Assert.Equal(spot, sim.CurrentSpotId);
            Assert.Equal(-1, sim.BroomSpotId);
            var view = sim.GetSensorView();
            Assert.True(view.GhostVisibleNow);
            Assert.Equal(sim.Spots[spot].PerchX, view.VisibleGhostX, 6);
        }
    }

    [Fact]
    public void WhenTheLightLeavesHer_SheIsGone_AndTheBroomPointsToWhereSheWent()
    {
        var ways = new HashSet<(int, int)>();
        for (int seed = 0; seed < 60; seed++)
        {
            var sim = Dark(seed);
            PutBesideHer(sim);
            Step(sim, 1.0);
            Assert.True(sim.DollInLight);
            var from = sim.Spots[sim.CurrentSpotId];
            Put(sim, 8, 3.0);
            Step(sim, 0.5);
            Assert.False(sim.DollInLight);
            Assert.True(sim.GhostIsMovingCalm);
            Assert.False(sim.GetSensorView().GhostVisibleNow);
            Assert.Equal(from.Id, sim.BroomSpotId);

            for (int t = 0; t < 600 && sim.GhostIsMovingCalm; t++) Step(sim, 0.017);
            var to = sim.Spots[sim.CurrentSpotId];
            Assert.Contains(to.Id, from.Neighbors); // one place further, so that the trail can be followed
            var (fx, fy) = sim.ToGlobalPos(from.RoomId, from.X, 0);
            var (tx, ty) = sim.ToGlobalPos(to.RoomId, to.X, 0);
            if (sim.BroomDirY != 0) Assert.True((ty - fy) * sim.BroomDirY > 3.0);
            else { Assert.True(Math.Abs(ty - fy) <= 3.0); Assert.True((tx - fx) * sim.BroomDirX > 0); }
            ways.Add((sim.BroomDirX, sim.BroomDirY));

            // The broom stays until she leaves the next place, and she is found where it pointed.
            Assert.Equal(from.Id, sim.BroomSpotId);
            PutBesideHer(sim);
            Step(sim, 0.1);
            Assert.True(sim.DollInLight);
            Assert.Equal(-1, sim.BroomSpotId);
        }
        Assert.Equal(4, ways.Count); // left, right, up and down all happen
    }

    [Fact]
    public void ALampOrThePartner_HoldsHer_WhileTheTrapIsSet_AndTheBeamDrivesHerIn()
    {
        int caught = 0;
        for (int seed = 0; seed < 60; seed++)
        {
            var sim = Dark(seed);
            var her = sim.Spots[sim.CurrentSpotId];
            var trap = her.Neighbors.Select(n => sim.Spots[n]).FirstOrDefault(n => n.RoomId == her.RoomId && Math.Abs(n.X - her.PerchX) > 5.8);
            if (trap == null) continue;
            var lamp = sim.Lamps.FirstOrDefault(l => l.RoomId == her.RoomId && Math.Abs(l.X - her.PerchX) < sim.Settings.LampSafeRadius);
            bool useLamp = seed % 2 == 0 && lamp != null;
            if (useLamp) lamp!.Lit = true;
            Put(sim, her.RoomId, trap.X, her.PerchX);
            sim.StepFixed(new VillaV2FrameInput(new VillaV2PlayerInput(PartnerTogglePressed: true), default));
            if (useLamp) sim.Player2.RoomId = 8;
            Step(sim, 1.0 / 60, new VillaV2PlayerInput(TrapPressed: true));
            Step(sim, 1.5);
            Assert.True(trap.HasTrap);
            Assert.True(sim.DollInLight);
            Assert.Equal(her.Id, sim.CurrentSpotId);

            sim.Player1.X = Math.Clamp(her.PerchX + Math.Sign(her.X - trap.X) * 4.0, 1.5, 26.5);
            for (int t = 0; t < 240 && sim.GhostPhase != VillaGhostPhase.TrappedTugOfWar; t++)
                Step(sim, 1.0 / 60, new VillaV2PlayerInput(AimX: her.PerchX, AimY: her.PerchY + 1.0, HasAim: true, BeamHeld: true));
            Assert.Equal(VillaGhostPhase.TrappedTugOfWar, sim.GhostPhase);
            Assert.Equal(sim.Settings.MaxFlames, sim.Flames);
            caught++;
        }
        Assert.True(caught >= 15, $"only {caught} cases");
    }

    [Fact]
    public void SheSlipsIntoTheDark_NotToTheOtherChild()
    {
        int cases = 0;
        for (int seed = 0; seed < 60; seed++)
        {
            var sim = Dark(seed);
            PutBesideHer(sim);
            Step(sim, 0.5);
            var her = sim.Spots[sim.CurrentSpotId];
            // The other child waits at one of the places where she could go.
            var guarded = her.Neighbors.Select(n => sim.Spots[n]).FirstOrDefault(n => n.RoomId != her.RoomId || Math.Abs(n.PerchX - her.PerchX) > 6.0);
            if (guarded == null) continue;
            Put(sim, guarded.RoomId, guarded.PerchX);
            sim.StepFixed(new VillaV2FrameInput(new VillaV2PlayerInput(PartnerTogglePressed: true), default));
            sim.Player1.RoomId = 8;
            for (int t = 0; t < 600 && (t < 40 || sim.GhostIsMovingCalm); t++) Step(sim, 1.0 / 60);
            Assert.NotEqual(her.Id, sim.CurrentSpotId);
            Assert.NotEqual(guarded.Id, sim.CurrentSpotId);
            cases++;
        }
        Assert.True(cases >= 20, $"only {cases} cases");
    }

    [Fact]
    public void ATrapRightUnderHer_DrivesHerAway_AndLeavesTheBroom()
    {
        for (int seed = 0; seed < 20; seed++)
        {
            var sim = Dark(seed);
            var her = sim.Spots[sim.CurrentSpotId];
            Put(sim, her.RoomId, her.X);
            Step(sim, 0.3);
            Step(sim, 1.0 / 60, new VillaV2PlayerInput(TrapPressed: true));
            Step(sim, 1.2);
            Assert.True(her.HasTrap);
            Assert.False(sim.DollInLight && sim.CurrentSpotId == her.Id);
            if (!sim.DollInLight) Assert.Equal(her.Id, sim.BroomSpotId);
        }
    }

    [Fact]
    public void TrapsOnEverySide_ShePrefersToStay()
    {
        var sim = Dark(3);
        PutBesideHer(sim);
        Step(sim, 0.5);
        int spot = sim.CurrentSpotId;
        foreach (int n in sim.Spots[spot].Neighbors) sim.Spots[n].HasTrap = true;
        Put(sim, 8, 3.0);
        Step(sim, 30);
        Assert.Equal(spot, sim.CurrentSpotId);
        Assert.Equal(-1, sim.BroomSpotId);
    }

    /// <summary>Every place where she sits lies in the room, near the hiding place it belongs to, and low enough for a lantern.</summary>
    [Fact]
    public void EveryHidingPlace_HasASeat()
    {
        var sim = new ManorSimulation(1, Night);
        foreach (var s in sim.Spots)
        {
            Assert.InRange(s.PerchX, 6.0, 24.5);
            Assert.InRange(s.PerchY, 0.3, 4.0);
            Assert.True(Math.Abs(s.PerchX - s.X) <= 2.6, $"{s.NameDe}: seat {s.PerchX}, hiding place {s.X}");
            Assert.All(sim.Spots.Where(o => o.RoomId == s.RoomId && o != s), o => Assert.True(Math.Abs(o.X - s.PerchX) > Math.Abs(s.X - s.PerchX), $"{s.NameDe} sits closer to {o.NameDe}"));
        }
    }

    [Fact]
    public void TextsOfHerNight_SaySheAndNeverHe()
    {
        var he = new Regex(@"\b(er|ihn|ihm|Geist)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        var seen = new HashSet<string>();
        for (int seed = 0; seed < 40; seed++)
        {
            var sim = new ManorSimulation(seed, Night);
            var rnd = new Random(seed);
            var held = default(VillaV2PlayerInput);
            for (int t = 0; t < 60 * 90 && sim.Outcome == VillaRoundOutcome.InProgress; t++)
            {
                if (t % 600 == 0) PutBesideHer(sim);
                if (t % 25 == 0) held = new VillaV2PlayerInput(MoveX: rnd.Next(3) - 1, AimX: sim.GhostX, AimY: sim.GhostY, HasAim: true, BeamHeld: rnd.Next(3) == 0, InstrumentHeld: rnd.Next(3) == 0, TrapPressed: rnd.Next(3) == 0, UsePressed: rnd.Next(3) == 0);
                sim.StepFixed(new VillaV2FrameInput(held, default), computeRenderVisibility: false);
                held = held with { TrapPressed = false, UsePressed = false };
                seen.Add(sim.LastFeedbackDe); seen.Add(sim.PartnerSpeechDe); seen.Add(sim.GetGoalLineDe());
            }
        }
        seen.Remove("Ein Geheimgang! Hier passt kein Geist durch."); // true for every ghost
        Assert.All(seen, s => Assert.False(he.IsMatch(s), s));
        Assert.True(seen.Count > 25, $"only {seen.Count} texts");
        Assert.Contains("Gut! Im Lampenlicht bleibt sie sitzen, auch wenn du weggehst.", seen);
        Assert.Contains("Im Lampenlicht bist du vor der Hexe sicher.", seen);
        Assert.Contains(seen, s => s.StartsWith("Nur der Besen", StringComparison.Ordinal));
        // The other nights keep their words.
        Assert.Equal("Er mag den Geist", new ManorSimulation(1, 5).ForGhost("Er mag den Geist"));
    }

    [Fact]
    public void SavesFromBeforeHerNight_OpenIt_OnlyWhenTheFifthGhostIsCaught()
    {
        var old = new ManorSaveData();
        for (int n = 1; n <= 5; n++) old.MarkNightCompleted(n, totalNights: 5);
        Assert.Equal(5, old.HighestUnlockedNight);
        var loaded = ManorSaveData.FromJson(old.ToJson());
        loaded.UnlockNewNights(6);
        Assert.Equal(6, loaded.HighestUnlockedNight);

        var half = new ManorSaveData();
        half.MarkNightCompleted(1); half.MarkNightCompleted(2);
        half.UnlockNewNights(6);
        Assert.Equal(3, half.HighestUnlockedNight);
        var fresh = new ManorSaveData();
        fresh.UnlockNewNights(6);
        Assert.Equal(1, fresh.HighestUnlockedNight);
        loaded.MarkNightCompleted(6);
        loaded.UnlockNewNights(6);
        Assert.Equal(6, loaded.HighestUnlockedNight);
    }

    [Fact]
    public void HerNight_RunsTheSameEveryTime()
    {
        ulong Run()
        {
            var sim = new ManorSimulation(77, Night);
            ulong h = 0;
            for (int t = 0; t < 60 * 60; t++)
            {
                if (t % 420 == 0) PutBesideHer(sim);
                Step(sim, 1.0 / 60, new VillaV2PlayerInput(MoveX: t / 90 % 3 - 1));
                h = h * 31 + sim.ComputeDeterminismHash();
            }
            Assert.True(sim.DollSlipCount > 1);
            return h;
        }
        Assert.Equal(Run(), Run());
    }
}
