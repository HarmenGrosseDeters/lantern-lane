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

    [Fact]
    public void CrashBetweenRoomAndProfileWrite_LoadProfileMergesWins_ContinueOpensLastSavedRoom_AndNextSavePreservesWin()
    {
        var store = new VigilSaveStore(tempDir);

        // 1. Save Chapel progress (not won) and snapshot pre-crash vigil_profile.json
        var chapel = new VigilSimulation(LevelLoader.LoadEmbedded("chapel"));
        chapel.Player.CollectRelic(RelicKind.SaltStepCharm);
        Assert.True(store.SaveLevel("chapel", chapel.ExportSaveJson()));
        string staleProfileJson = File.ReadAllText(store.GetProfilePath());

        // 2. Win Crypt Trial and save it, then restore the stale profile to simulate a crash
        //    after vigil_save_crypt_trial.json was written but before vigil_profile.json was updated.
        var crypt = new VigilSimulation(LevelLoader.LoadEmbedded("crypt_trial"));
        var cryptBoss = crypt.Ghosts.Single(g => g.IsBoss);
        cryptBoss.Hp = 0;
        cryptBoss.State = GhostAiState.Banished;
        crypt.Player.Position = crypt.Exits[0].Position;
        crypt.Step(new VigilInput(Vector2d.Zero, new Vector2d(1, 0)));
        Assert.True(crypt.VictoryAchieved);
        Assert.True(store.SaveLevel("crypt_trial", crypt.ExportSaveJson()));

        // Restore pre-crash profile (still points to chapel with zero wins)
        File.WriteAllText(store.GetProfilePath(), staleProfileJson);

        // 3. LoadProfile MUST merge crypt_trial's win from its room save and point to last saved room
        var recoveredProfile = store.LoadProfile(out bool corrupt);
        Assert.False(corrupt);
        Assert.Contains("crypt_trial", recoveredProfile.CompletedLevelIds);
        Assert.Equal("crypt_trial", recoveredProfile.LastLevelId);

        // 4. Continue MUST open crypt_trial (saved last) and carry the merged win
        Assert.True(store.TryGetContinueSave(out string continueLevel, out var continueSave, out var continueProfile));
        Assert.Equal("crypt_trial", continueLevel);
        Assert.NotNull(continueSave);
        Assert.True(continueSave!.VictoryAchieved);
        Assert.Contains("crypt_trial", continueProfile.CompletedLevelIds);

        // 5. Next save of Chapel MUST NOT lose Crypt Trial's win, and Continue now opens Chapel
        chapel.Levers[0].Pulled = true;
        Assert.True(store.SaveLevel("chapel", chapel.ExportSaveJson()));

        var profileAfterChapelSave = store.LoadProfile(out _);
        Assert.Contains("crypt_trial", profileAfterChapelSave.CompletedLevelIds);
        Assert.Equal("chapel", profileAfterChapelSave.LastLevelId);

        Assert.True(store.TryGetContinueSave(out string nextContinue, out _, out var nextProfile));
        Assert.Equal("chapel", nextContinue);
        Assert.Contains("crypt_trial", nextProfile.CompletedLevelIds);
    }

    [Fact]
    public void Continue_OpensMostRecentlySavedRoom_EvenWithoutProfile()
    {
        var store = new VigilSaveStore(tempDir);

        var chapel = new VigilSimulation(LevelLoader.LoadEmbedded("chapel"));
        var crypt = new VigilSimulation(LevelLoader.LoadEmbedded("crypt_trial"));

        string chapelPath = store.GetLevelSavePath("chapel");
        string cryptPath = store.GetLevelSavePath("crypt_trial");
        File.WriteAllText(chapelPath, chapel.ExportSaveJson());
        File.WriteAllText(cryptPath, crypt.ExportSaveJson());

        var t0 = new DateTime(2026, 6, 1, 12, 0, 0, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(chapelPath, t0);
        File.SetLastWriteTimeUtc(cryptPath, t0.AddSeconds(30));

        Assert.True(store.TryGetContinueSave(out string firstContinue, out _, out _));
        Assert.Equal("crypt_trial", firstContinue);

        // Now make chapel newer than crypt_trial
        File.SetLastWriteTimeUtc(chapelPath, t0.AddSeconds(60));
        Assert.True(store.TryGetContinueSave(out string secondContinue, out _, out _));
        Assert.Equal("chapel", secondContinue);
    }

    [Fact]
    public void LockedSaveFile_RetriesAndSucceedsWhenLockReleases_WithoutRenaming()
    {
        FileStream? lockStream = null;
        int retriesObserved = 0;

        var store = new VigilSaveStore(
            tempDir,
            readRetryAttempts: 5,
            readRetryDelayMs: 1,
            onReadRetry: retryIndex =>
            {
                retriesObserved = retryIndex;
                if (retryIndex == 2)
                {
                    lockStream?.Dispose();
                    lockStream = null;
                }
            });

        var chapel = new VigilSimulation(LevelLoader.LoadEmbedded("chapel"));
        chapel.Player.CollectRelic(RelicKind.EchoLens);
        Assert.True(store.SaveLevel("chapel", chapel.ExportSaveJson()));

        string chapelPath = store.GetLevelSavePath("chapel");
        lockStream = new FileStream(chapelPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        try
        {
            var status = store.LoadLevelSave("chapel", out var loaded, out _);

            Assert.Equal(SaveLoadStatus.Loaded, status);
            Assert.Equal(2, retriesObserved);
            Assert.NotNull(loaded);
            Assert.Contains(RelicKind.EchoLens, loaded!.CollectedRelics!);
            Assert.True(File.Exists(chapelPath));
            Assert.Empty(Directory.GetFiles(tempDir, "*.bak*"));
        }
        finally
        {
            lockStream?.Dispose();
        }
    }

    [Fact]
    public void PersistentlyLockedSaveFile_ReturnsReadError_AndNeverRenamesToBak()
    {
        var store = new VigilSaveStore(tempDir, readRetryAttempts: 3, readRetryDelayMs: 5);
        var chapel = new VigilSimulation(LevelLoader.LoadEmbedded("chapel"));
        chapel.Player.CollectRelic(RelicKind.SaltStepCharm);
        Assert.True(store.SaveLevel("chapel", chapel.ExportSaveJson()));

        string chapelPath = store.GetLevelSavePath("chapel");
        string profilePath = store.GetProfilePath();
        string originalJson = File.ReadAllText(chapelPath);
        string originalProfile = File.ReadAllText(profilePath);

        using (new FileStream(chapelPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        using (new FileStream(profilePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            var status = store.LoadLevelSave("chapel", out var save, out _);
            Assert.Equal(SaveLoadStatus.ReadError, status);
            Assert.Null(save);

            Assert.False(store.TryLoadLevelSave("chapel", out _, out _, out bool backedUp));
            Assert.False(backedUp);

            // Profile load and Continue scan must also never rename a locked save or profile file
            store.LoadProfile(out bool profileBackedUp);
            Assert.False(profileBackedUp);
            store.TryGetContinueSave(out _, out _, out _);

            Assert.True(File.Exists(chapelPath));
            Assert.True(File.Exists(profilePath));
            Assert.Empty(Directory.GetFiles(tempDir, "*.bak*"));
        }

        // Once unlocked, both intact files load cleanly!
        Assert.Equal(originalJson, File.ReadAllText(chapelPath));
        Assert.Equal(originalProfile, File.ReadAllText(profilePath));
        Assert.True(store.TryLoadLevelSave("chapel", out var reloaded, out _, out bool corruptAfter));
        Assert.False(corruptAfter);
        Assert.Contains(RelicKind.SaltStepCharm, reloaded!.CollectedRelics!);
    }

    [Fact]
    public void SecondCorruptSave_NeverOverwritesExistingBak()
    {
        var store = new VigilSaveStore(tempDir);
        string chapelPath = store.GetLevelSavePath("chapel");

        File.WriteAllText(chapelPath, "{ corrupt save #1");
        Assert.False(store.TryLoadLevelSave("chapel", out _, out _, out bool backedUp1));
        Assert.True(backedUp1);
        Assert.True(File.Exists(chapelPath + ".bak"));
        Assert.Equal("{ corrupt save #1", File.ReadAllText(chapelPath + ".bak"));

        File.WriteAllText(chapelPath, "{ corrupt save #2");
        Assert.False(store.TryLoadLevelSave("chapel", out _, out _, out bool backedUp2));
        Assert.True(backedUp2);

        // First .bak MUST remain intact; second corrupt file gets a distinct backup name
        Assert.Equal("{ corrupt save #1", File.ReadAllText(chapelPath + ".bak"));
        Assert.True(File.Exists(chapelPath + ".bak.1"));
        Assert.Equal("{ corrupt save #2", File.ReadAllText(chapelPath + ".bak.1"));

        File.WriteAllText(chapelPath, "{ corrupt save #3");
        Assert.False(store.TryLoadLevelSave("chapel", out _, out _, out bool backedUp3));
        Assert.True(backedUp3);
        Assert.Equal("{ corrupt save #1", File.ReadAllText(chapelPath + ".bak"));
        Assert.Equal("{ corrupt save #2", File.ReadAllText(chapelPath + ".bak.1"));
        Assert.True(File.Exists(chapelPath + ".bak.2"));
        Assert.Equal("{ corrupt save #3", File.ReadAllText(chapelPath + ".bak.2"));
    }

    [Fact]
    public void NewerVersionSaveAndProfile_AreLeftUntouched_NeverTreatedAsCorrupt()
    {
        var store = new VigilSaveStore(tempDir);
        string chapelPath = store.GetLevelSavePath("chapel");
        string profilePath = store.GetProfilePath();

        // Future save version with schema changes that v2 deserialization cannot parse directly
        const string futureSaveJson = """
        {
          "version": 3,
          "levelId": "chapel",
          "difficulty": "FutureNightmareString",
          "futureNestedPayload": { "lanternTier": 5 }
        }
        """;
        const string futureProfileJson = """
        {
          "version": 2,
          "lastLevelId": "chapel",
          "completedLevelIds": ["chapel"],
          "futureBadges": [1, 2, 3]
        }
        """;

        File.WriteAllText(chapelPath, futureSaveJson);
        File.WriteAllText(profilePath, futureProfileJson);

        var status = store.LoadLevelSave("chapel", out var save, out _);
        Assert.Equal(SaveLoadStatus.NewerVersion, status);
        Assert.Null(save);

        Assert.False(store.TryLoadLevelSave("chapel", out _, out _, out bool saveBackedUp));
        Assert.False(saveBackedUp);

        store.LoadProfile(out bool profileBackedUp);
        Assert.False(profileBackedUp);

        Assert.False(store.TryGetContinueSave(out _, out _, out _));

        // Both newer-version files MUST remain completely untouched with zero .bak files created
        Assert.True(File.Exists(chapelPath));
        Assert.Equal(futureSaveJson, File.ReadAllText(chapelPath));
        Assert.True(File.Exists(profilePath));
        Assert.Equal(futureProfileJson, File.ReadAllText(profilePath));
        Assert.Empty(Directory.GetFiles(tempDir, "*.bak*"));
    }

    [Fact]
    public void Continue_SkipsRemovedRoom_AndFallsBackToValidExistingRoom()
    {
        var store = new VigilSaveStore(tempDir);

        // Save valid chapel first
        var chapel = new VigilSimulation(LevelLoader.LoadEmbedded("chapel"));
        chapel.Player.CollectRelic(RelicKind.EchoLens);
        Assert.True(store.SaveLevel("chapel", chapel.ExportSaveJson()));

        // Write a newer save for a room that no longer exists and point profile at it
        const string goneRoomJson = """
        {
          "version": 2,
          "levelId": "gone_room",
          "difficulty": 0,
          "unlockedTraps": [0],
          "selectedTrap": 0,
          "collectedRelics": [],
          "equippedRelics": [],
          "destroyedObstacleIds": [],
          "pulledLeverIds": [],
          "collectedPickupIds": [],
          "bossDefeated": false,
          "victoryAchieved": false,
          "completedLevelIds": [],
          "simTimeSec": 42.0
        }
        """;
        Assert.True(store.SaveLevel("gone_room", goneRoomJson));
        string gonePath = store.GetLevelSavePath("gone_room");
        File.SetLastWriteTimeUtc(gonePath, DateTime.UtcNow.AddSeconds(30));

        // Continue MUST skip gone_room and return the existing chapel save
        Assert.True(store.TryGetContinueSave(out string continueLevel, out var continueSave, out var profile));
        Assert.Equal("chapel", continueLevel);
        Assert.NotNull(continueSave);
        Assert.Equal("chapel", continueSave!.LevelId);
        Assert.Equal("chapel", profile.LastLevelId);

        // gone_room file is valid data, just not currently installed, so it must not be turned into .bak
        Assert.True(File.Exists(gonePath));
        Assert.Empty(Directory.GetFiles(tempDir, "*.bak*"));

        // If chapel is deleted so only gone_room remains, Continue must return false
        store.DeleteLevelSave("chapel");
        Assert.False(store.TryGetContinueSave(out _, out _, out _));
    }

    [Fact]
    public void SaveLevel_RejectsPayloadBelongingToAnotherRoom_WithoutModifyingSlotOrProfile()
    {
        var store = new VigilSaveStore(tempDir);

        var chapel = new VigilSimulation(LevelLoader.LoadEmbedded("chapel"));
        chapel.Player.CollectRelic(RelicKind.SaltStepCharm);
        Assert.True(store.SaveLevel("chapel", chapel.ExportSaveJson()));
        string chapelBefore = File.ReadAllText(store.GetLevelSavePath("chapel"));
        string profileBefore = File.ReadAllText(store.GetProfilePath());

        var crypt = new VigilSimulation(LevelLoader.LoadEmbedded("crypt_trial"));
        var cryptBoss = crypt.Ghosts.Single(g => g.IsBoss);
        cryptBoss.Hp = 0;
        cryptBoss.State = GhostAiState.Banished;
        crypt.Player.Position = crypt.Exits[0].Position;
        crypt.Step(new VigilInput(Vector2d.Zero, new Vector2d(1, 0)));
        Assert.True(crypt.VictoryAchieved);
        string cryptWonJson = crypt.ExportSaveJson();

        // Attempting to save crypt_trial's payload into the chapel slot MUST fail
        Assert.False(store.SaveLevel("chapel", cryptWonJson));
        Assert.Equal(chapelBefore, File.ReadAllText(store.GetLevelSavePath("chapel")));
        Assert.Equal(profileBefore, File.ReadAllText(store.GetProfilePath()));

        // Attempting to save chapel's payload into the empty crypt_trial slot MUST also fail
        Assert.False(store.SaveLevel("crypt_trial", chapel.ExportSaveJson()));
        Assert.False(File.Exists(store.GetLevelSavePath("crypt_trial")));
    }

    [Fact]
    public void DeleteLevelSave_RemovesMatchingLegacyVigilSave_AndKeepsOtherRoomsLegacySave()
    {
        const string legacyChapelV1 = """
        {
          "version": 1,
          "difficulty": 0,
          "unlockedTraps": [0, 1],
          "selectedTrap": 1,
          "collectedRelics": [0],
          "equippedRelics": [0],
          "destroyedObstacleIds": [200],
          "pulledLeverIds": [1],
          "collectedPickupIds": [1],
          "bossDefeated": false
        }
        """;

        var store = new VigilSaveStore(tempDir);
        string legacyPath = store.GetLegacySavePath();
        File.WriteAllText(legacyPath, legacyChapelV1);

        Assert.True(store.HasLevelSave("chapel"));

        // Resetting a DIFFERENT room MUST leave Chapel's legacy vigil_save.json intact
        store.DeleteLevelSave("crypt_trial");
        Assert.True(File.Exists(legacyPath));
        Assert.True(store.HasLevelSave("chapel"));

        // Even when a per-room chapel save also exists, resetting Chapel MUST remove BOTH
        var chapel = new VigilSimulation(LevelLoader.LoadEmbedded("chapel"));
        Assert.True(store.SaveLevel("chapel", chapel.ExportSaveJson()));
        Assert.True(File.Exists(store.GetLevelSavePath("chapel")));
        Assert.True(File.Exists(legacyPath));

        store.DeleteLevelSave("chapel");
        Assert.False(File.Exists(store.GetLevelSavePath("chapel")));
        Assert.False(File.Exists(legacyPath));
        Assert.False(store.HasLevelSave("chapel"));
        Assert.False(store.TryLoadLevelSave("chapel", out _, out _, out _));
    }

    [Fact]
    public void SaveAndDelete_NeverOverwriteOrDeleteNewerVersionRoomFile_AndReportBlocked()
    {
        var store = new VigilSaveStore(tempDir);
        string chapelPath = store.GetLevelSavePath("chapel");
        const string futureChapelJson = """
        {
          "version": 3,
          "levelId": "chapel",
          "difficulty": "FutureMode",
          "relicSlots": ["SolarBell"]
        }
        """;
        File.WriteAllText(chapelPath, futureChapelJson);

        // UI inspection reports NewerVersion instead of NotFound so no plain new game starts silently
        Assert.Equal(SaveLoadStatus.NewerVersion, store.InspectLevelSave("chapel"));

        var chapel = new VigilSimulation(LevelLoader.LoadEmbedded("chapel"));
        Assert.False(store.SaveLevel("chapel", chapel.ExportSaveJson(), out var saveStatus));
        Assert.Equal(SaveMutationStatus.BlockedByNewerVersion, saveStatus);
        Assert.True(File.Exists(chapelPath));
        Assert.Equal(futureChapelJson, File.ReadAllText(chapelPath));

        var deleteStatus = store.DeleteLevelSave("chapel");
        Assert.Equal(SaveMutationStatus.BlockedByNewerVersion, deleteStatus);
        Assert.True(File.Exists(chapelPath));
        Assert.Equal(futureChapelJson, File.ReadAllText(chapelPath));
        Assert.Empty(Directory.GetFiles(tempDir, "*.bak*"));
    }

    [Fact]
    public void SaveAndDelete_NeverOverwriteOrDeleteLockedRoomFile_AndReportBlocked()
    {
        var store = new VigilSaveStore(tempDir, readRetryAttempts: 3, readRetryDelayMs: 5);
        var wonChapel = new VigilSimulation(LevelLoader.LoadEmbedded("chapel"));
        wonChapel.Player.CollectRelic(RelicKind.SaltStepCharm);
        wonChapel.Player.CollectRelic(RelicKind.EchoLens);
        var boss = wonChapel.Ghosts.Single(g => g.IsBoss);
        boss.Hp = 0;
        boss.State = GhostAiState.Banished;
        wonChapel.Player.Position = wonChapel.Exits[0].Position;
        wonChapel.Step(new VigilInput(Vector2d.Zero, new Vector2d(1, 0)));
        Assert.True(wonChapel.VictoryAchieved);
        Assert.True(store.SaveLevel("chapel", wonChapel.ExportSaveJson()));

        string chapelPath = store.GetLevelSavePath("chapel");
        string originalJson = File.ReadAllText(chapelPath);
        var emptyChapel = new VigilSimulation(LevelLoader.LoadEmbedded("chapel"));

        using (new FileStream(chapelPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.Equal(SaveLoadStatus.ReadError, store.InspectLevelSave("chapel"));

            Assert.False(store.SaveLevel("chapel", emptyChapel.ExportSaveJson(), out var saveStatus));
            Assert.Equal(SaveMutationStatus.BlockedByLockedFile, saveStatus);

            var deleteStatus = store.DeleteLevelSave("chapel");
            Assert.Equal(SaveMutationStatus.BlockedByLockedFile, deleteStatus);
        }

        // Original won save MUST remain completely intact on disk with zero .bak files
        Assert.True(File.Exists(chapelPath));
        Assert.Equal(originalJson, File.ReadAllText(chapelPath));
        Assert.Empty(Directory.GetFiles(tempDir, "*.bak*"));
    }

    [Fact]
    public void SaveAndDelete_DoNotOverwriteUnreadableLockedProfile_PreservingProfileOnlyWins()
    {
        var store = new VigilSaveStore(tempDir, readRetryAttempts: 3, readRetryDelayMs: 5);

        // Record wins for both rooms, then delete both room saves so the wins stand ONLY in vigil_profile.json
        var chapel = new VigilSimulation(LevelLoader.LoadEmbedded("chapel"));
        var chapelBoss = chapel.Ghosts.Single(g => g.IsBoss);
        chapelBoss.Hp = 0;
        chapelBoss.State = GhostAiState.Banished;
        chapel.Player.Position = chapel.Exits[0].Position;
        chapel.Step(new VigilInput(Vector2d.Zero, new Vector2d(1, 0)));
        Assert.True(chapel.VictoryAchieved);
        Assert.True(store.SaveLevel("chapel", chapel.ExportSaveJson()));

        var crypt = new VigilSimulation(LevelLoader.LoadEmbedded("crypt_trial"));
        var cryptBoss = crypt.Ghosts.Single(g => g.IsBoss);
        cryptBoss.Hp = 0;
        cryptBoss.State = GhostAiState.Banished;
        crypt.Player.Position = crypt.Exits[0].Position;
        crypt.Step(new VigilInput(Vector2d.Zero, new Vector2d(1, 0)));
        Assert.True(store.SaveLevel("crypt_trial", crypt.ExportSaveJson()));

        Assert.Equal(SaveMutationStatus.Succeeded, store.DeleteLevelSave("chapel"));
        Assert.Equal(SaveMutationStatus.Succeeded, store.DeleteLevelSave("crypt_trial"));

        string profilePath = store.GetProfilePath();
        string originalProfileJson = File.ReadAllText(profilePath);
        Assert.Contains("chapel", originalProfileJson);
        Assert.Contains("crypt_trial", originalProfileJson);

        // Lock vigil_profile.json while saving a fresh unwon chapel run and then deleting it
        using (new FileStream(profilePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            var freshChapel = new VigilSimulation(LevelLoader.LoadEmbedded("chapel"));
            Assert.True(store.SaveLevel("chapel", freshChapel.ExportSaveJson(), out var saveStatus));
            Assert.Equal(SaveMutationStatus.Succeeded, saveStatus);

            Assert.Equal(SaveMutationStatus.Succeeded, store.DeleteLevelSave("chapel"));
        }

        // Profile MUST remain untouched with both profile-only wins preserved!
        Assert.Equal(originalProfileJson, File.ReadAllText(profilePath));
        var loadedProfile = store.LoadProfile(out bool corrupt);
        Assert.False(corrupt);
        Assert.Contains("chapel", loadedProfile.CompletedLevelIds);
        Assert.Contains("crypt_trial", loadedProfile.CompletedLevelIds);
    }

    [Fact]
    public void SaveAndDelete_LeaveNewerVersionProfileUntouched()
    {
        var store = new VigilSaveStore(tempDir);
        string profilePath = store.GetProfilePath();
        const string futureProfileJson = """
        {
          "version": 2,
          "lastLevelId": "chapel",
          "completedLevelIds": ["chapel", "crypt_trial"],
          "futureSeasonRank": "Gold"
        }
        """;
        File.WriteAllText(profilePath, futureProfileJson);

        var chapel = new VigilSimulation(LevelLoader.LoadEmbedded("chapel"));
        Assert.True(store.SaveLevel("chapel", chapel.ExportSaveJson(), out var saveStatus));
        Assert.Equal(SaveMutationStatus.Succeeded, saveStatus);
        Assert.Equal(futureProfileJson, File.ReadAllText(profilePath));

        Assert.Equal(SaveMutationStatus.Succeeded, store.DeleteLevelSave("chapel"));
        Assert.Equal(futureProfileJson, File.ReadAllText(profilePath));
        Assert.Empty(Directory.GetFiles(tempDir, "*.bak*"));
    }

    [Fact]
    public void Continue_SortsBySavedAtUtcTicksFirst_WithEqualFileTimes_AndAfterCopyOrClockRollback()
    {
        var store = new VigilSaveStore(tempDir);

        // Save chapel first, then crypt_trial (crypt_trial receives a strictly higher SavedAtUtcTicks stamp)
        var chapel = new VigilSimulation(LevelLoader.LoadEmbedded("chapel"));
        var crypt = new VigilSimulation(LevelLoader.LoadEmbedded("crypt_trial"));
        Assert.True(store.SaveLevel("chapel", chapel.ExportSaveJson()));
        Assert.True(store.SaveLevel("crypt_trial", crypt.ExportSaveJson()));

        string chapelPath = store.GetLevelSavePath("chapel");
        string cryptPath = store.GetLevelSavePath("crypt_trial");

        // Delete profile so ordering comes purely from the room saves
        File.Delete(store.GetProfilePath());

        // Case A: Equal filesystem last-write times (e.g. coarse tick or batch copy)
        var sameTime = new DateTime(2026, 7, 1, 10, 0, 0, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(chapelPath, sameTime);
        File.SetLastWriteTimeUtc(cryptPath, sameTime);

        Assert.True(store.TryGetContinueSave(out string equalTimeContinue, out _, out _));
        Assert.Equal("crypt_trial", equalTimeContinue);
        Assert.Equal("crypt_trial", store.EnumerateValidSaves()[0].LevelId);

        // Case B: Folder copy or system clock set back by 1 hour (chapel file time is 1 hour newer!)
        File.SetLastWriteTimeUtc(chapelPath, sameTime.AddHours(1));
        File.SetLastWriteTimeUtc(cryptPath, sameTime);

        Assert.True(store.TryGetContinueSave(out string rolledBackContinue, out _, out _));
        Assert.Equal("crypt_trial", rolledBackContinue);
        Assert.Equal("crypt_trial", store.EnumerateValidSaves()[0].LevelId);
    }

    [Fact]
    public void WriteFileAtomic_RetriesOnUnauthorizedAccessException_AndSucceeds()
    {
        var store = new VigilSaveStore(tempDir, readRetryAttempts: 4, readRetryDelayMs: 1);
        int moveAttempts = 0;
        store.AtomicMoveFile = (src, dst) =>
        {
            moveAttempts++;
            if (moveAttempts <= 2)
                throw new UnauthorizedAccessException("Simulated Windows rename lock.");
            File.Move(src, dst, overwrite: true);
        };

        var chapel = new VigilSimulation(LevelLoader.LoadEmbedded("chapel"));
        chapel.Player.CollectRelic(RelicKind.EchoLens);

        Assert.True(store.SaveLevel("chapel", chapel.ExportSaveJson(), out var status));
        Assert.Equal(SaveMutationStatus.Succeeded, status);
        Assert.True(moveAttempts >= 3, $"Expected retries after UnauthorizedAccessException, got {moveAttempts} attempts.");
        Assert.True(File.Exists(store.GetLevelSavePath("chapel")));
        Assert.False(File.Exists(store.GetLevelSavePath("chapel") + ".tmp"));
        Assert.True(store.TryLoadLevelSave("chapel", out var reloaded, out _, out _));
        Assert.Contains(RelicKind.EchoLens, reloaded!.CollectedRelics!);
    }

    [Fact]
    public void PlayerBackupCopies_SuchAsKopieFile_AreSkippedWithoutRenaming()
    {
        var store = new VigilSaveStore(tempDir);
        var chapel = new VigilSimulation(LevelLoader.LoadEmbedded("chapel"));
        string chapelJson = chapel.ExportSaveJson();
        Assert.True(store.SaveLevel("chapel", chapelJson));

        // Player-made copies in the save directory (Windows Explorer German copy, numbered copy, manual copy)
        string kopiePath = Path.Combine(tempDir, "vigil_save_chapel - Kopie.json");
        string numberedCopyPath = Path.Combine(tempDir, "vigil_save_chapel (1).json");
        string manualBackupPath = Path.Combine(tempDir, "vigil_save_chapel_backup.json");
        File.WriteAllText(kopiePath, chapelJson);
        File.WriteAllText(numberedCopyPath, "{ edited notes by player");
        File.WriteAllText(manualBackupPath, chapelJson);

        var profile = store.LoadProfile(out bool profileCorrupt);
        Assert.False(profileCorrupt);
        Assert.True(store.TryGetContinueSave(out string continueLevel, out _, out _));
        Assert.Equal("chapel", continueLevel);
        Assert.Single(store.EnumerateValidSaves());

        var crypt = new VigilSimulation(LevelLoader.LoadEmbedded("crypt_trial"));
        Assert.True(store.SaveLevel("crypt_trial", crypt.ExportSaveJson()));

        // All player copy files MUST remain completely untouched with zero .bak files created
        Assert.True(File.Exists(kopiePath));
        Assert.Equal(chapelJson, File.ReadAllText(kopiePath));
        Assert.True(File.Exists(numberedCopyPath));
        Assert.Equal("{ edited notes by player", File.ReadAllText(numberedCopyPath));
        Assert.True(File.Exists(manualBackupPath));
        Assert.Equal(chapelJson, File.ReadAllText(manualBackupPath));
        Assert.Empty(Directory.GetFiles(tempDir, "*.bak*"));
    }
}
