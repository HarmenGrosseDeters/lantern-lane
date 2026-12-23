using LanternLane.Vigil.Core.Duel;
using Xunit;

namespace LanternLane.Vigil.Core.Tests;

public class DuelKeysTests
{
    [Fact]
    public void TheUsualLayoutIsTheStart()
    {
        var k = new DuelKeys();
        Assert.Equal(DuelAction.Blade, k.For("Mouse:Left"));
        Assert.Equal(DuelAction.Glare, k.For("Mouse:Right"));
        Assert.Equal(DuelAction.Salt, k.For("E"));
        Assert.Equal(DuelAction.Up, k.For("Up"));
        Assert.Null(k.For("Z"));
        Assert.Equal("W A S D", k.Fill("{move}", n => n));
        Assert.Equal(new[] { "E", "Shift" }, k.All(DuelAction.Salt));
    }

    [Fact]
    public void ATakenKeyNeedsASecondYesAndThenSwaps()
    {
        var k = new DuelKeys();
        Assert.Equal(DuelAction.Dodge, k.TakenBy("Space", DuelAction.Salt));
        Assert.Null(k.TakenBy("Space", DuelAction.Dodge));
        Assert.False(k.Set(DuelAction.Salt, "Space"));
        Assert.Equal("E", k[DuelAction.Salt]);
        Assert.True(k.Set(DuelAction.Salt, "Space", swap: true));
        Assert.Equal(("Space", "E"), (k[DuelAction.Salt], k[DuelAction.Dodge]));
        Assert.Equal(DuelAction.Dodge, k.For("E"));
    }

    [Fact]
    public void AnExtraKeyGivesWayToThePlayersChoice()
    {
        var k = new DuelKeys();
        Assert.True(k.Set(DuelAction.Dodge, "Shift"));
        Assert.Equal(DuelAction.Dodge, k.For("Shift"));
        Assert.Equal(new[] { "E" }, k.All(DuelAction.Salt));
        k.Reset();
        Assert.Equal(DuelAction.Salt, k.For("Shift"));
        Assert.Equal("Space", k[DuelAction.Dodge]);
    }

    [Theory, InlineData("Escape"), InlineData("F11"), InlineData("None"), InlineData(""), InlineData(null), InlineData("Mouse:WheelUp")]
    public void SomeKeysAreKept(string? key) => Assert.False(DuelKeys.CanUse(key) || new DuelKeys().Set(DuelAction.Glare, key!));

    [Fact]
    public void EverythingComesBackFromTheFile()
    {
        var p = new DuelProfile { Room = 3, Farthest = 5, Fine = false };
        p.Keys.Set(DuelAction.Glare, "F");
        p.Keys.Set(DuelAction.Dodge, "Shift", swap: true);
        var q = DuelProfile.FromJson(p.ToJson());
        Assert.Equal((3, 5, false), (q.Room, q.Farthest, q.Fine));
        foreach (var (a, _, _) in DuelKeys.Defaults) Assert.Equal(p.Keys[a], q.Keys[a]);
    }

    /// <summary>A file from before salt moved to E: what the player chose stays, only an untouched Shift moves.</summary>
    [Theory]
    [InlineData("Mouse:Right", "Shift", "E")]
    [InlineData("E", "Shift", "Shift")]
    [InlineData("F", "C", "C")]
    public void OwnKeysSurviveTheMoveOfTheSalt(string parry, string salt, string after)
    {
        string old = "{\"Keys\":{\"Up\":\"W\",\"Parry\":\"" + parry + "\",\"Dodge\":\"Mouse:Middle\",\"Salt\":\"" + salt + "\",\"Lantern\":\"Q\"},\"Room\":4,\"Farthest\":6,\"Fine\":false}";
        var p = DuelProfile.FromJson(old);
        Assert.Equal((parry, "Mouse:Middle", after), (p.Keys[DuelAction.Glare], p.Keys[DuelAction.Dodge], p.Keys[DuelAction.Salt]));
        Assert.Equal((4, 6, false, false), (p.Room, p.Farthest, p.Fine, p.Keys.Hold));
        // whoever then puts it back on Shift keeps it there
        p.Keys.Set(DuelAction.Salt, "Shift", swap: true);
        p.Keys.Hold = true;
        var q = DuelProfile.FromJson(p.ToJson());
        Assert.Equal(("Shift", true), (q.Keys[DuelAction.Salt], q.Keys.Hold));
    }

    [Fact]
    public void HintsSayWhetherAKeyIsHeld()
    {
        var k = new DuelKeys();
        Assert.Equal("E und laufen", k.Fill("{salt}{hold} und laufen", n => n));
        Assert.Equal("Q", k.Fill("{lantern}{release}", n => n));
        k.Hold = true;
        Assert.Equal("E halten und laufen", k.Fill("{salt}{hold} und laufen", n => n));
        Assert.Equal("Q loslassen", k.Fill("{lantern}{release}", n => n));
    }

    [Theory]
    [InlineData(null), InlineData(""), InlineData("{"), InlineData("[1]"), InlineData("{\"Keys\":7,\"Room\":\"x\",\"Fine\":3}"), InlineData("{\"Keys\":{\"Parry\":null,\"Dodge\":\"Escape\"},\"Room\":-4}")]
    [InlineData("{\"Keys\":{\"Parry\":\"F\",\"Dodge\":\"F\"},\"Room\":1e99}")]
    public void ADamagedFileMeansTheStart(string? json)
    {
        var p = DuelProfile.FromJson(json);
        Assert.Equal((0, 0, true), (p.Room, p.Farthest, p.Fine));
        foreach (var (a, _, k) in DuelKeys.Defaults) Assert.Equal(k, p.Keys[a]);
    }

    [Fact]
    public void ARoomThatDoesNotExistIsNotEntered() => Assert.Equal(DuelRooms.All.Count, DuelProfile.FromJson("{\"Room\":99}").Room);
}
