using LanternLane.Vigil.Core.World;
using Xunit;

namespace LanternLane.Vigil.Core.Tests;

public sealed class VigilKeyBindingsTests
{
    [Fact]
    public void BindingKeyUsedByAnotherAction_SwapsBothKeysAndExplainsSwap()
    {
        var bindings = VigilKeyBindings.CreateDefaultBindings();
        Assert.Equal("J", bindings["LightAttack"]);
        Assert.Equal("K", bindings["HeavyAttack"]);

        // Rebind LightAttack to K -> HeavyAttack must automatically swap to J (never duplicate!)
        var res = VigilKeyBindings.TryRebind(bindings, "LightAttack", "K");

        Assert.True(res.Accepted);
        Assert.False(res.RejectedReserved);
        Assert.Equal("HeavyAttack", res.SwappedWithActionId);
        Assert.Equal("J", res.SwappedOldKey);
        Assert.Contains("Schwerer Hieb", res.Message);
        Assert.Equal("K", bindings["LightAttack"]);
        Assert.Equal("J", bindings["HeavyAttack"]);
        Assert.Equal(bindings.Count, bindings.Values.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Theory]
    [InlineData("Dodge", "R")]
    [InlineData("CycleTrap", "F4")]
    [InlineData("Parry", "Escape")]
    [InlineData("Interact", "F3")]
    [InlineData("UseTrap", "H")]
    [InlineData("LanternFlash", "Key1")]
    public void ReservedFixedKeys_AreRejectedWithoutChangingBindings(string actionId, string reservedKey)
    {
        var bindings = VigilKeyBindings.CreateDefaultBindings();
        string before = bindings[actionId];

        var res = VigilKeyBindings.TryRebind(bindings, actionId, reservedKey);

        Assert.False(res.Accepted);
        Assert.True(res.RejectedReserved);
        Assert.Equal(before, bindings[actionId]);
        Assert.Contains("reserviert", res.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void KeyEdgeTracker_EvaluatesEachKeyEdgeOncePerFrame()
    {
        var tracker = new KeyEdgeTracker<string>();

        // Frame 1: K goes down -> multiple reads in the same frame MUST all see the rising edge!
        tracker.BeginFrame();
        bool firstRead = tracker.IsJustPressed("K", isDownNow: true);
        bool secondRead = tracker.IsJustPressed("K", isDownNow: true);
        tracker.EndFrame();

        Assert.True(firstRead);
        Assert.True(secondRead);

        // Frame 2: K still held -> no rising edge
        tracker.BeginFrame();
        Assert.False(tracker.IsJustPressed("K", isDownNow: true));
        tracker.EndFrame();

        // Frame 3: K released -> no edge; Frame 4: pressed again -> rising edge!
        tracker.BeginFrame();
        Assert.False(tracker.IsJustPressed("K", isDownNow: false));
        tracker.EndFrame();

        tracker.BeginFrame();
        Assert.True(tracker.IsJustPressed("K", isDownNow: true));
        tracker.EndFrame();
    }

    [Fact]
    public void ResilientSettingsParser_OneBadValueDoesNotResetValidSettingsOrBindings()
    {
        const string json = """
        {
          "masterVolume": "not-a-number",
          "sfxVolume": 0.45,
          "ambienceVolume": 0.30,
          "fullscreen": true,
          "keyBindings": {
            "LightAttack": "U",
            "Dodge": "R",
            "HeavyAttack": "U"
          }
        }
        """;

        var (master, sfx, amb, fs, bindings) = VigilKeyBindings.ParseSettingsResilient(json);

        // Only bad masterVolume fell back to default; all other valid settings survived!
        Assert.Equal(0.85f, master, 3);
        Assert.Equal(0.45f, sfx, 3);
        Assert.Equal(0.30f, amb, 3);
        Assert.True(fs);
        Assert.Equal("U", bindings["LightAttack"]);
        // Reserved 'R' on Dodge and duplicate 'U' on HeavyAttack were repaired to unique non-reserved keys
        Assert.False(VigilKeyBindings.IsReservedKey(bindings["Dodge"]));
        Assert.NotEqual(bindings["LightAttack"], bindings["HeavyAttack"]);
        Assert.Equal(bindings.Count, bindings.Values.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }
}
