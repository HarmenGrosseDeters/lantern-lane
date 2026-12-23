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
        Assert.Equal(DuelAction.Parry, k.For("Mouse:Right"));
        Assert.Equal(DuelAction.Parry, k.For("E"));
        Assert.Equal(DuelAction.Up, k.For("Up"));
        Assert.Null(k.For("Z"));
        Assert.Equal("W A S D", k.Fill("{move}", n => n));
        Assert.Equal(new[] { "Mouse:Right", "E" }, k.All(DuelAction.Parry));
    }

    [Fact]
    public void ATakenKeyNeedsASecondYesAndThenSwaps()
    {
        var k = new DuelKeys();
        Assert.Equal(DuelAction.Dodge, k.TakenBy("Space", DuelAction.Salt));
        Assert.Null(k.TakenBy("Space", DuelAction.Dodge));
        Assert.False(k.Set(DuelAction.Salt, "Space"));
        Assert.Equal("Shift", k[DuelAction.Salt]);
        Assert.True(k.Set(DuelAction.Salt, "Space", swap: true));
        Assert.Equal(("Space", "Shift"), (k[DuelAction.Salt], k[DuelAction.Dodge]));
        Assert.Equal(DuelAction.Dodge, k.For("Shift"));
    }

    [Fact]
    public void AnExtraKeyGivesWayToThePlayersChoice()
    {
        var k = new DuelKeys();
        Assert.True(k.Set(DuelAction.Salt, "E"));
        Assert.Equal(DuelAction.Salt, k.For("E"));
        Assert.Equal(new[] { "Mouse:Right" }, k.All(DuelAction.Parry));
        k.Reset();
        Assert.Equal(DuelAction.Parry, k.For("E"));
        Assert.Equal("Shift", k[DuelAction.Salt]);
    }

    [Theory, InlineData("Escape"), InlineData("F11"), InlineData("None"), InlineData(""), InlineData(null), InlineData("Mouse:WheelUp")]
    public void SomeKeysAreKept(string? key) => Assert.False(DuelKeys.CanUse(key) || new DuelKeys().Set(DuelAction.Parry, key!));

    [Fact]
    public void EverythingComesBackFromTheFile()
    {
        var p = new DuelProfile { Room = 3, Farthest = 5, Fine = false };
        p.Keys.Set(DuelAction.Parry, "F");
        p.Keys.Set(DuelAction.Dodge, "Shift", swap: true);
        var q = DuelProfile.FromJson(p.ToJson());
        Assert.Equal((3, 5, false), (q.Room, q.Farthest, q.Fine));
        foreach (var (a, _, _) in DuelKeys.Defaults) Assert.Equal(p.Keys[a], q.Keys[a]);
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
