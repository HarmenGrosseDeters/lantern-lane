using g3;
using LanternLane.Vigil.Core.Combat;
using LanternLane.Vigil.Core.World;
using Xunit;

namespace LanternLane.Vigil.Core.Tests;

public sealed class VigilSaveStoreTests : IDisposable
{
    private readonly string tempDir;

    public VigilSaveStoreTests()
    {
        tempDir = Path.Combine(Path.GetTempPath(), "vigil-save-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
    }

    public void Dispose()
    {
        try { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true); }
        catch { /* ignore cleanup errors */ }
    }

    [Fact]
    public void PerRoomSaves_SavingCryptTrialDoesNotOverwriteChapel_AndProfileTracksBothWins()
    {
        var store = new VigilSaveStore(tempDir);

        // 1. Progress & save in Chapel
        var chapel = new VigilSimulation(LevelLoader.LoadEmbedded("chapel"));
        chapel.Player.CollectRelic(RelicKind.SaltStepCharm);
        chapel.Levers[0].Pulled = true;
        chapel.Level.OpenShortcutGate(ChapelLayout.ShortcutGateObstacleId);
        Assert.True(store.SaveLevel("chapel", chapel.ExportSaveJson()));

        // 2. Start Crypt Trial, pull its lever, beat boss & reach exit, and save
        var crypt = new VigilSimulation(LevelLoader.LoadEmbedded("crypt_trial"));
        crypt.Levers[0].Pulled = true;
        crypt.Level.OpenShortcutGate(309);
        var cryptBoss = crypt.Ghosts.Single(g => g.IsBoss);
        cryptBoss.Hp = 0;
        cryptBoss.State = GhostAiState.Banished;
        crypt.Player.Position = crypt.Exits[0].Position;
        crypt.Step(new VigilInput(Vector2d.Zero, new Vector2d(1, 0)));
        Assert.True(crypt.VictoryAchieved);

        string cryptJson = crypt.ExportSaveJson();
        Assert.Contains("\"crypt_trial\"", cryptJson); // Regression: save must record actual levelId, not hardcoded "chapel"!
        Assert.True(store.SaveLevel("crypt_trial", cryptJson));

        // 3. Chapel save MUST still exist with its exact relic and lever intact!
        Assert.True(store.TryLoadLevelSave("chapel", out var chapelSave, out string? chapelJson, out bool corrupt));
        Assert.False(corrupt);
        Assert.NotNull(chapelSave);
        Assert.Equal("chapel", chapelSave!.LevelId);
        Assert.Contains(RelicKind.SaltStepCharm, chapelSave.CollectedRelics!);
        Assert.Contains(1, chapelSave.PulledLeverIds!);

        var reloadedChapel = new VigilSimulation(LevelLoader.LoadEmbedded("chapel"));
        Assert.True(reloadedChapel.ApplySaveJson(chapelJson!));
        Assert.Contains(RelicKind.SaltStepCharm, reloadedChapel.Player.CollectedRelics);
        Assert.True(reloadedChapel.Levers[0].Pulled);
        Assert.False(reloadedChapel.VictoryAchieved); // Crypt win did NOT corrupt Chapel win!

        // 4. Shared profile remembers Crypt Trial win and last played room
        var profile = store.LoadProfile(out _);
        Assert.Equal("crypt_trial", profile.LastLevelId);
        Assert.Contains("crypt_trial", profile.CompletedLevelIds);
    }

    [Fact]
    public void PlainRestart_ReloadsSavedShrineProgress_WhileFullResetClearsOnlyActiveRoom()
    {
        var store = new VigilSaveStore(tempDir);

        // Save both rooms
        var chapel = new VigilSimulation(LevelLoader.LoadEmbedded("chapel"));
        chapel.Player.CollectRelic(RelicKind.EchoLens);
        chapel.Levers[0].Pulled = true;
        chapel.Level.OpenShortcutGate(ChapelLayout.ShortcutGateObstacleId);
        Assert.True(store.SaveLevel("chapel", chapel.ExportSaveJson()));

        var crypt = new VigilSimulation(LevelLoader.LoadEmbedded("crypt_trial"));
        crypt.Player.CollectRelic(RelicKind.ShatterGuardCrest);
        Assert.True(store.SaveLevel("crypt_trial", crypt.ExportSaveJson()));

        // Simulate unsaved progress in Chapel after resting (e.g., picked up another relic)
        chapel.Player.CollectRelic(RelicKind.AnchorConduit);

        // Plain restart reloads the saved Chapel state: EchoLens & lever preserved, unsaved AnchorConduit gone
        Assert.True(store.TryLoadLevelSave("chapel", out _, out string? savedChapelJson, out _));
        var restarted = new VigilSimulation(LevelLoader.LoadEmbedded("chapel"));
        Assert.True(restarted.ApplySaveJson(savedChapelJson!));
        Assert.Contains(RelicKind.EchoLens, restarted.Player.CollectedRelics);
        Assert.DoesNotContain(RelicKind.AnchorConduit, restarted.Player.CollectedRelics);
        Assert.True(restarted.Levers[0].Pulled);

        // Full reset deletes ONLY Chapel save; Crypt Trial save stays intact!
        store.DeleteLevelSave("chapel");
        Assert.False(store.HasLevelSave("chapel"));
        Assert.True(store.HasLevelSave("crypt_trial"));
    }

    [Fact]
    public void DamagedSaves_NullListsAndInvalidTrapEnums_AreCleanedWithoutBreakingShrineOrSave()
    {
        const string damagedJson = """
        {
          "version": 2,
          "levelId": "chapel",
          "difficulty": 999,
          "unlockedTraps": [0, 99, -5],
          "selectedTrap": 99,
          "collectedRelics": null,
          "equippedRelics": [0, 77],
          "destroyedObstacleIds": null,
          "pulledLeverIds": null,
          "collectedPickupIds": null,
          "completedLevelIds": null,
          "bossDefeated": false,
          "victoryAchieved": false,
          "simTimeSec": 12.5
        }
        """;

        var sim = new VigilSimulation(LevelLoader.LoadEmbedded("chapel"));
        Assert.True(sim.ApplySaveJson(damagedJson));

        // Must NOT contain invalid trap 99, and resting at a Shrine must NOT throw!
        Assert.DoesNotContain((TrapKind)99, sim.Player.UnlockedTraps);
        Assert.Contains(TrapKind.SaltSeal, sim.Player.UnlockedTraps);
        Assert.Equal(TrapKind.SaltSeal, sim.Player.SelectedTrap);

        sim.RestAtShrine(sim.Shrines[0]);
        string reExported = sim.ExportSaveJson();
        Assert.True(VigilSaveData.TryParseAndClean(reExported, out var clean, out _));
        Assert.NotNull(clean!.CompletedLevelIds);
    }

    [Fact]
    public void SaveFromUnknownOrDifferentLevel_IsRejectedWithoutMutatingChapel()
    {
        const string wrongLevelWonSave = """
        {
          "version": 2,
          "levelId": "unknown_dungeon",
          "difficulty": 1,
          "unlockedTraps": [0, 1],
          "selectedTrap": 1,
          "collectedRelics": [1],
          "equippedRelics": [1],
          "destroyedObstacleIds": [200],
          "pulledLeverIds": [1],
          "collectedPickupIds": [1],
          "bossDefeated": true,
          "victoryAchieved": true,
          "completedLevelIds": ["unknown_dungeon"],
          "simTimeSec": 55.0
        }
        """;

        var chapel = new VigilSimulation(LevelLoader.LoadEmbedded("chapel"));
        var boss = chapel.Ghosts.Single(g => g.IsBoss);

        Assert.False(chapel.ApplySaveJson(wrongLevelWonSave));

        // Zero state mutations!
        Assert.Equal(DifficultyPreset.Standard, chapel.Difficulty);
        Assert.False(chapel.VictoryAchieved);
        Assert.False(chapel.BossDefeated);
        Assert.True(boss.IsAlive);
        Assert.Empty(chapel.Player.CollectedRelics);
        Assert.False(chapel.Levers[0].Pulled);
        Assert.True(chapel.Level.Obstacles.Single(o => o.Id == 200).Active);
    }

    [Fact]
    public void LegacyV1SaveWithoutLevelId_StillLoadsIntoChapel()
    {
        const string v1Save = """
        {
          "version": 1,
          "difficulty": 1,
          "unlockedTraps": [0, 2],
          "selectedTrap": 2,
          "collectedRelics": [0],
          "equippedRelics": [0],
          "destroyedObstacleIds": [200],
          "pulledLeverIds": [1],
          "collectedPickupIds": [1],
          "bossDefeated": false
        }
        """;

        var store = new VigilSaveStore(tempDir);
        File.WriteAllText(store.GetLegacySavePath(), v1Save);

        Assert.True(store.TryLoadLevelSave("chapel", out var save, out string? cleanJson, out bool corrupt));
        Assert.False(corrupt);
        Assert.Equal("chapel", save!.LevelId);

        var chapel = new VigilSimulation(LevelLoader.LoadEmbedded("chapel"));
        Assert.True(chapel.ApplySaveJson(cleanJson!));
        Assert.Equal(DifficultyPreset.Generous, chapel.Difficulty);
        Assert.True(chapel.Levers[0].Pulled);
    }

    [Fact]
    public void UnreadableSaveFile_IsBackedUpAsBak_AndGameCanStillSaveAtomically()
    {
        var store = new VigilSaveStore(tempDir);
        string chapelPath = store.GetLevelSavePath("chapel");
        File.WriteAllText(chapelPath, "{ truncated broken json !!!");

        Assert.False(store.TryLoadLevelSave("chapel", out _, out _, out bool backedUp));
        Assert.True(backedUp);
        Assert.False(File.Exists(chapelPath));
        Assert.True(File.Exists(chapelPath + ".bak"));
        Assert.Equal("{ truncated broken json !!!", File.ReadAllText(chapelPath + ".bak"));

        // Saving afterwards succeeds atomically with no lingering .tmp file
        var chapel = new VigilSimulation(LevelLoader.LoadEmbedded("chapel"));
        Assert.True(store.SaveLevel("chapel", chapel.ExportSaveJson()));
        Assert.True(File.Exists(chapelPath));
        Assert.False(File.Exists(chapelPath + ".tmp"));
        Assert.True(store.TryLoadLevelSave("chapel", out _, out _, out _));
    }

    [Fact]
    public void ExitStaysLockedWhileBossLives_AndLoadedWinKeepsBossBanishedAcrossRestAndTicks()
    {
        var crypt = new VigilSimulation(LevelLoader.LoadEmbedded("crypt_trial"));
        var exit = crypt.Exits[0];
        var boss = crypt.Ghosts.Single(g => g.IsBoss);

        // Exit MUST be locked while boss is alive
        Assert.True(boss.IsAlive);
        Assert.False(crypt.IsExitUnlocked(exit));
        crypt.Player.Position = exit.Position;
        crypt.Step(new VigilInput(Vector2d.Zero, new Vector2d(1, 0)));
        Assert.False(crypt.VictoryAchieved);

        // Banish boss -> exit unlocks -> stepping on exit completes the room!
        boss.Hp = 0;
        boss.State = GhostAiState.Banished;
        Assert.True(crypt.IsExitUnlocked(exit));
        crypt.Step(new VigilInput(Vector2d.Zero, new Vector2d(1, 0)));
        Assert.True(crypt.VictoryAchieved);

        // Export won save -> reload -> boss MUST stay banished even after resting at Shrine and stepping!
        string wonJson = crypt.ExportSaveJson();
        var reloaded = new VigilSimulation(LevelLoader.LoadEmbedded("crypt_trial"));
        Assert.True(reloaded.ApplySaveJson(wonJson));
        var reloadedBoss = reloaded.Ghosts.Single(g => g.IsBoss);
        Assert.False(reloadedBoss.IsAlive);
        Assert.True(reloaded.VictoryAchieved);

        reloaded.RestAtShrine(reloaded.Shrines[0]);
        for (int i = 0; i < 60; i++)
            reloaded.Step(new VigilInput(Vector2d.Zero, new Vector2d(1, 0)));
        Assert.False(reloadedBoss.IsAlive);
        Assert.True(reloaded.VictoryAchieved);
    }
}
