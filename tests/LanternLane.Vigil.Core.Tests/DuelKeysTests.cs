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
        var p = new DuelProfile { Room = 3, Farthest = 5, Picture = PictureLevel.Medium };
        p.Keys.Set(DuelAction.Glare, "F");
        p.Keys.Set(DuelAction.Dodge, "Shift", swap: true);
        var q = DuelProfile.FromJson(p.ToJson());
        Assert.Equal((3, 5, PictureLevel.Medium), (q.Room, q.Farthest, q.Picture));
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
        Assert.Equal((4, 6, PictureLevel.Low, false), (p.Room, p.Farthest, p.Picture, p.Keys.Hold));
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
    [InlineData(null), InlineData(""), InlineData("{"), InlineData("[1]"), InlineData("{\"Picture\":\"7\"}"), InlineData("{\"Picture\":2}"), InlineData("{\"Keys\":7,\"Room\":\"x\",\"Fine\":3}"), InlineData("{\"Keys\":{\"Parry\":null,\"Dodge\":\"Escape\"},\"Room\":-4}")]
    [InlineData("{\"Keys\":{\"Parry\":\"F\",\"Dodge\":\"F\"},\"Room\":1e99}")]
    public void ADamagedFileMeansTheStart(string? json)
    {
        var p = DuelProfile.FromJson(json);
        Assert.Equal((0, 0, (PictureLevel?)null), (p.Room, p.Farthest, p.Picture));
        foreach (var (a, _, k) in DuelKeys.Defaults) Assert.Equal(k, p.Keys[a]);
    }

    [Fact]
    public void ARoomThatDoesNotExistIsNotEntered() => Assert.Equal(DuelRooms.All.Count, DuelProfile.FromJson("{\"Room\":99}").Room);

    [Theory]
    [InlineData(CardKind.Discrete, "NVIDIA RTX 2000 Ada Generation Laptop GPU", PictureLevel.High)]
    [InlineData(CardKind.Discrete, "NVIDIA GeForce RTX 4060 Laptop GPU", PictureLevel.High)]
    [InlineData(CardKind.Discrete, "NVIDIA RTX A500 Laptop GPU", PictureLevel.Medium)]
    [InlineData(CardKind.Discrete, "NVIDIA RTX A5000 Laptop GPU", PictureLevel.High)]
    [InlineData(CardKind.Discrete, "NVIDIA GeForce GTX 1050", PictureLevel.Medium)]
    [InlineData(CardKind.Integrated, "Intel(R) Iris(R) Xe Graphics", PictureLevel.Low)]
    [InlineData(CardKind.Processor, "llvmpipe", PictureLevel.Low)]
    [InlineData(CardKind.Other, "", PictureLevel.Medium)]
    public void TheCardSuggestsAPicture(CardKind kind, string card, PictureLevel level) => Assert.Equal(level, PictureLevels.Suggest(kind, card));

    [Fact]
    public void ThePictureRunsThroughAllThree() =>
        Assert.Equal(new[] { PictureLevel.Medium, PictureLevel.High, PictureLevel.Low }, new[] { PictureLevel.Low, PictureLevel.Medium, PictureLevel.High }.Select(l => l.Next()));

    [Fact]
    public void TheVillaFollowsTheSmallRooms_UnlessThePlayerChoseOtherwise()
    {
        Assert.False(new DuelProfile().StartsInVilla);
        Assert.False(new DuelProfile { Farthest = DuelRooms.All.Count - 1 }.StartsInVilla);
        Assert.True(DuelProfile.FromJson("{\"Version\":2,\"Farthest\":" + DuelRooms.All.Count + "}").StartsInVilla);
        Assert.False(DuelProfile.FromJson(new DuelProfile { Farthest = DuelRooms.All.Count, Villa = false }.ToJson()).StartsInVilla);
        Assert.True(DuelProfile.FromJson(new DuelProfile { Villa = true }.ToJson()).StartsInVilla);
        // a small room chosen while still learning: the villa follows after the last one all the same
        var learns = new DuelProfile { Farthest = 3 };
        learns.LeaveVilla();
        learns.Farthest = DuelRooms.All.Count;
        Assert.True(learns.StartsInVilla);
        learns.LeaveVilla();
        Assert.False(learns.StartsInVilla);
        // written by hand and wrong: as if nobody had chosen
        Assert.Null(DuelProfile.FromJson("{\"Villa\":\"ja\"}").Villa);
    }
}
